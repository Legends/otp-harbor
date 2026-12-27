#requires -Version 7.0
<#
.SYNOPSIS
Regenerates and verifies the Android and Windows Store NuGet lock profiles.
.DESCRIPTION
Run on Windows with the pinned SDK and Android workload. Restore every profile
in locked mode and regenerate only profiles with a lock mismatch.
#>
[CmdletBinding()]
param([string]$RepositoryRoot = (Join-Path $PSScriptRoot '../../..'))

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Refresh the Windows Store and Android lock profiles on Windows.' }
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path

function Update-LockProfile {
    param([string]$Name, [string[]]$RestoreArguments)

    $PSNativeCommandUseErrorActionPreference = $false
    $restoreOutput = & dotnet restore @RestoreArguments --configfile NuGet.config --locked-mode --nologo --verbosity minimal 2>&1
    $restoreExitCode = $LASTEXITCODE
    if ($restoreExitCode -eq 0) {
        Write-Output "$Name lock profile is current."
        return
    }
    if (($restoreOutput -join "`n") -notmatch '\bNU1004\b') {
        $restoreOutput | ForEach-Object { Write-Output $_.ToString() }
        throw "$Name locked restore failed."
    }

    Write-Output "Refreshing $Name lock profile."
    & dotnet restore @RestoreArguments --configfile NuGet.config --force-evaluate --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "$Name lock refresh failed." }
    & dotnet restore @RestoreArguments --configfile NuGet.config --locked-mode --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "$Name locked restore failed after refresh." }
}

Push-Location $root
try {
    Update-LockProfile 'Android development' @('OtpHarbor.Android.sln')
    Update-LockProfile 'Android release' @(
        'src/ui/OtpHarbor.UI.Avalonia.Android/OtpHarbor.UI.Avalonia.Android.csproj',
        '-p:RuntimeIdentifier=', '-p:UseCurrentRuntimeIdentifier=false',
        '-p:EnableAndroidNativeAot=true', '-p:AndroidAotExperiment=false')
    Update-LockProfile 'Windows Store' @(
        'src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj', '--runtime', 'win-x64',
        '-p:PublishReadyToRun=true', '-p:NuGetLockFilePath=packages.store-win-x64.lock.json')
}
finally { Pop-Location }
