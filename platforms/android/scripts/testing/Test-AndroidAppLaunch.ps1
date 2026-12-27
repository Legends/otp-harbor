#requires -Version 5.1
<#
.SYNOPSIS
Checks that an Android app survives repeated process-cold launches.
.DESCRIPTION
Force-stops only the specified package, starts its launcher activity, and waits
up to 30 seconds for the activity to resume. Verifies that the original process
stays alive for the observation period and the activity remains resumed. No app
data is cleared, no vault is read, and no screenshots or account contents are
collected. Close any unfinished work in the app before running this check.
.EXAMPLE
.\Test-AndroidAppLaunch.ps1 -Device emulator-5554 -PackageName io.github.legends.otpharbor.debug
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$Device,

    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z0-9_]+)+$')]
    [string]$PackageName,

    [string]$AdbPath,

    [ValidateRange(1, 10)]
    [int]$LaunchCount = 3,

    [ValidateRange(10, 60)]
    [int]$ObservationSeconds = 20
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ([string]::IsNullOrWhiteSpace($AdbPath)) {
    $adbCommand = Get-Command adb -ErrorAction SilentlyContinue
    if ($null -ne $adbCommand) {
        $AdbPath = $adbCommand.Source
    }
    else {
        $AdbPath = Join-Path $env:LOCALAPPDATA 'Android/Sdk/platform-tools/adb.exe'
    }
}
if (-not (Test-Path -LiteralPath $AdbPath -PathType Leaf)) {
    throw 'adb was not found. Supply -AdbPath with the Android platform-tools executable.'
}

function Invoke-LaunchAdb {
    param([string[]]$Arguments)
    $output = @(& $AdbPath -s $Device @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Android command failed: $($Arguments -join ' ')"
    }
    return $output
}

function Get-LaunchProcessId {
    $output = @(& $AdbPath -s $Device shell pidof $PackageName 2>$null)
    $processId = ($output -join ' ').Trim()
    if ($LASTEXITCODE -eq 0 -and $processId -cmatch '^\d+$') { return $processId }
}

function Test-LauncherActivityResumed {
    $activities = Invoke-LaunchAdb -Arguments @('shell', 'dumpsys', 'activity', 'activities')
    return [bool]($activities -match $resumedPattern)
}

$resolved = Invoke-LaunchAdb -Arguments @('shell', 'cmd', 'package', 'resolve-activity', '--brief', $PackageName)
$component = @($resolved | ForEach-Object { $_.ToString().Trim() } |
    Where-Object { $_ -match '^[A-Za-z0-9_.$]+/[A-Za-z0-9_.$]+$' } | Select-Object -Last 1)
if ($component.Count -ne 1 -or -not $component[0].StartsWith($PackageName + '/', [StringComparison]::Ordinal)) {
    throw 'No launcher activity resolved for the requested package.'
}
$resumedPattern = '(?:mResumedActivity|topResumedActivity)[:=].*\s' + [regex]::Escape($component[0]) + '(?:\s|\})'

foreach ($launchIndex in 1..$LaunchCount) {
    Invoke-LaunchAdb -Arguments @('shell', 'am', 'force-stop', $PackageName) | Out-Null
    $launch = Invoke-LaunchAdb -Arguments @('shell', 'am', 'start', '-n', $component[0])
    if ($launch -match '^\s*(?:Error\b|Exception\b)') {
        throw "Launch $launchIndex was not accepted by Android."
    }

    $initialProcess = $null
    $resumed = $false
    $startup = [Diagnostics.Stopwatch]::StartNew()
    while ($startup.Elapsed.TotalSeconds -lt 30) {
        $processId = Get-LaunchProcessId
        if ($null -ne $initialProcess -and $processId -cne $initialProcess) {
            throw "Launch $launchIndex failed: app process exited or restarted before the activity resumed."
        }
        if ($processId) {
            $initialProcess = $processId
            if (Test-LauncherActivityResumed) {
                $resumed = $true
                break
            }
        }
        Start-Sleep -Seconds 1
    }
    if (-not $resumed) { throw "Launch $launchIndex failed: launcher activity did not resume within 30 seconds." }

    foreach ($second in 1..$ObservationSeconds) {
        $processId = Get-LaunchProcessId
        if (-not $processId) {
            throw "Launch $launchIndex failed: app process exited during startup observation."
        }
        if ($processId -cne $initialProcess) {
            throw "Launch $launchIndex failed: app process restarted during startup observation."
        }
        Start-Sleep -Seconds 1
    }

    if ((Get-LaunchProcessId) -cne $initialProcess -or -not (Test-LauncherActivityResumed)) {
        throw "Launch $launchIndex failed: launcher activity is not resumed after startup."
    }
    Write-Output "PASS: launch $launchIndex/$LaunchCount remained alive for $ObservationSeconds seconds with its launcher activity resumed."
}

Write-Output 'PASS: repeated process-cold launch health checks. This does not replace visual interaction checks.'
