#requires -Version 7.0
<#
.SYNOPSIS
Builds the desktop application on its native host or builds the Android application locally.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Linux', 'macOS', 'Android')][string]$Platform,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Force,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$global:LASTEXITCODE = 0
. (Join-Path $PSScriptRoot 'build/scripts/common/LocalBuild.Common.ps1')
trap { exit (Write-OtpHarborLocalCommandFailure $_ $LASTEXITCODE) }

$project = 'src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj'
if ($Platform -eq 'Android') {
    $project = 'src/ui/OtpHarbor.UI.Avalonia.Android/OtpHarbor.UI.Avalonia.Android.csproj'
}
elseif ($Platform -ne (Get-OtpHarborDesktopPlatform)) {
    if ($IsWindows -and $Platform -eq 'Linux') {
        throw 'Use PowerShell on a Linux host to build the Linux desktop app. From this Windows checkout, the Ubuntu VM launcher builds and starts it: ./platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1'
    }
    throw "Run the $Platform desktop build on a $Platform host."
}

Push-Location -LiteralPath $PSScriptRoot
try {
    if ($Platform -eq 'Android') { & ./platforms/android/scripts/validation/Test-AndroidToolchain.ps1 }
    Invoke-OtpHarborLocalBuild -RepositoryRoot $PSScriptRoot -Project $project `
        -Configuration $Configuration -Android:($Platform -eq 'Android') -Force:$Force -Clean:$Clean
}
finally { Pop-Location }
