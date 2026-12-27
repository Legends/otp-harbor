<#
.SYNOPSIS
Resolves native desktop targets and reuses local development and test builds.
#>
. (Join-Path $PSScriptRoot 'Build.Common.ps1')

function Get-OtpHarborDesktopPlatform {
    if ($IsWindows) { return 'Windows' }
    if ($IsLinux) { return 'Linux' }
    if ($IsMacOS) { return 'macOS' }
    throw 'The current desktop host is unsupported.'
}

function Write-OtpHarborLocalCommandFailure {
    param([Management.Automation.ErrorRecord]$Failure, [int]$NativeExitCode)

    Write-Error -ErrorRecord $Failure -ErrorAction Continue
    if ($NativeExitCode -ne 0) { return $NativeExitCode }
    return 1
}

function Invoke-OtpHarborLocalBuild {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$Project,
        [Parameter(Mandatory)][string]$Configuration,
        [switch]$Android,
        [switch]$Force,
        [switch]$Clean
    )

    $projectPath = Join-Path $RepositoryRoot $Project
    $target = (& dotnet msbuild $projectPath "-p:Configuration=$Configuration" -getProperty:TargetPath | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not [IO.Path]::IsPathFullyQualified($target)) {
        throw "Cannot resolve the build output for $Project."
    }

    # A cache miss can mean stale or modified binaries. Recompile instead of
    # accepting MSBuild's timestamp-based up-to-date checks for those outputs.
    $command = @('build', $projectPath, '--configuration', $Configuration, '--no-incremental',
        "-p:RestoreConfigFile=$(Join-Path $RepositoryRoot 'NuGet.config')")
    $outputs = @($target, (Split-Path -Parent $target))
    if ($Android) {
        $command += '-p:RestoreLockedMode=true'
        if ($Configuration -eq 'Debug') {
            $packageId = (& dotnet msbuild $projectPath "-p:Configuration=$Configuration" -getProperty:ApplicationId | Out-String).Trim()
            if ($LASTEXITCODE -ne 0 -or $packageId -notmatch '^[a-zA-Z0-9.]+$') {
                throw 'Cannot resolve the Android Debug application ID.'
            }
            $outputs += Join-Path (Split-Path -Parent $target) "$packageId-Signed.apk"
        }
    }

    $cacheName = "Local $Project $Configuration"
    Invoke-OtpHarborCachedBuild -RepositoryRoot $RepositoryRoot -CacheName $cacheName `
        -CommandArguments $command -OutputPaths $outputs -Force:($Force -or $Clean)
}
