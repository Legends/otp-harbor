#requires -Version 7.0
<#
.SYNOPSIS
Runs host-supported desktop tests or Android headless regression tests, reusing verified builds.
#>
[CmdletBinding()]
param(
    [ValidateSet('All', 'Windows', 'Linux', 'macOS', 'Android')][string]$Platform = 'All',
    [ValidateSet('Native', 'AntiX')][string]$Environment = 'Native',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$Filter,
    [switch]$Force,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$global:LASTEXITCODE = 0
. (Join-Path $PSScriptRoot 'build/scripts/common/LocalBuild.Common.ps1')
trap { exit (Write-OtpHarborLocalCommandFailure $_ $LASTEXITCODE) }

$nativePlatform = Get-OtpHarborDesktopPlatform
if ($Platform -notin 'All', 'Android', $nativePlatform) { throw "Run the $Platform tests on a $Platform host." }
if ($Environment -eq 'AntiX' -and ($nativePlatform -ne 'Linux' -or $Platform -notin 'Linux', 'All' -or
    -not (Test-Path -LiteralPath '/etc/antix-version' -PathType Leaf))) {
    throw 'Run this test command on the antiX laptop.'
}

$suites = @('OtpHarbor.Tests.Avalonia.Headless')
if ($Platform -eq 'Android') {
    if (-not $Filter) { $Filter = 'FullyQualifiedName~NativeStartupSplashTests|FullyQualifiedName~FirstRunBackupReview' }
}
else {
    $suites += 'OtpHarbor.Tests.Unix'
    if ($IsWindows) { $suites += 'OtpHarbor.Tests' }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    foreach ($suite in $suites) {
        $project = "tests/$suite/$suite.csproj"
        Invoke-OtpHarborLocalBuild -RepositoryRoot $PSScriptRoot -Project $project `
            -Configuration $Configuration -Force:$Force -Clean:$Clean
        $options = @()
        if ($Filter) { $options += @('--filter', $Filter) }
        & dotnet test $project --configuration $Configuration --no-build --no-restore @options
        if ($LASTEXITCODE -ne 0) { throw "Tests failed in $suite." }
    }
}
finally { Pop-Location }
