#requires -Version 7.0
<#
.SYNOPSIS
Runs the native desktop application or installs and launches Android Debug on a selected test device.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Linux', 'macOS', 'Android')][string]$Platform,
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

Push-Location -LiteralPath $PSScriptRoot
try {
    if ($Platform -eq 'Android') {
        if (-not $IsWindows -or $Environment -eq 'Native' -or $Configuration -ne 'Debug') {
            throw 'Run Android Debug on Windows and choose -Environment Emulator or Phone.'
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
