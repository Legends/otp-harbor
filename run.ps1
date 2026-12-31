#requires -Version 7.0
<#
.SYNOPSIS
Runs the native desktop application or installs and launches Android Debug on a selected test device.
.DESCRIPTION
Prompts for the platform when omitted, then prompts for Emulator or Phone when running Android without an environment.
.EXAMPLE
./run.ps1
.EXAMPLE
./run.ps1 -Platform Android -Environment Emulator -Device emulator-5554
#>
[CmdletBinding()]
param(
    [ValidateSet('Windows', 'Linux', 'macOS', 'Android')][string]$Platform,
    [ValidateSet('Native', 'Emulator', 'Phone')][string]$Environment = 'Native',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$Device,
    [switch]$Force,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$global:LASTEXITCODE = 0
. (Join-Path $PSScriptRoot 'build/scripts/common/LocalBuild.Common.ps1')
trap { exit (Write-OtpHarborLocalCommandFailure $_ $LASTEXITCODE) }

function Read-RunChoice([string]$Name, [string[]]$Choices) {
    $prompt = "$Name ($($Choices -join ', '))"
    do {
        $answer = Read-Host -Prompt $prompt
        if ($null -eq $answer) { throw "No $Name was selected. Pass -$Name explicitly." }
        $answer = $answer.Trim()
        if ($answer -in $Choices) { return $answer }
        Write-Warning 'Enter one of the displayed choices.'
    } while ($true)
}

if (-not $PSBoundParameters.ContainsKey('Platform')) {
    $Platform = Read-RunChoice 'Platform' @('Windows', 'Linux', 'macOS', 'Android')
}

Push-Location -LiteralPath $PSScriptRoot
try {
    if ($Platform -eq 'Android') {
        if (-not $IsWindows -or $Configuration -ne 'Debug') {
            throw 'Android launch requires Windows and the Debug configuration.'
        }
        if (-not $PSBoundParameters.ContainsKey('Environment')) {
            $Environment = Read-RunChoice 'Environment' @('Emulator', 'Phone')
        }
        if ($Environment -eq 'Native') {
            throw 'Choose -Environment Emulator or Phone for Android.'
        }
        $options = @{ ForceBuild = $Force; CleanBuild = $Clean }
        if ($Environment -eq 'Emulator') {
            $options.Emulator = $true
            if ($Device) { $options.EmulatorSerial = $Device }
        }
        else {
            $options.Phone = $true
            if ($Device) { $options.PhoneSerial = $Device }
        }
        & ./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1 @options
        return
    }

    if ($Environment -ne 'Native' -or $Device) { throw 'Desktop launch uses the current native graphical session.' }
    & ./build.ps1 -Platform $Platform -Configuration $Configuration -Force:$Force -Clean:$Clean
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $project = 'src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj'
    & dotnet run --project $project --configuration $Configuration --no-build --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'The desktop application exited with an error.' }
}
finally { Pop-Location }
