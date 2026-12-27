#requires -Version 7.0
<#
.SYNOPSIS
Creates a local diagnostic APK, MSIX, Flatpak, DEB or portable Linux archive.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Linux', 'Android')][string]$Platform,
    [Parameter(Mandatory)][ValidateSet('Msix', 'Deb', 'Tarball', 'Flatpak', 'Apk')][string]$Format,
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')][string]$Version = '1.0.0',
    [switch]$Force,
    [switch]$Offline
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$global:LASTEXITCODE = 0
. (Join-Path $PSScriptRoot 'build/scripts/common/LocalBuild.Common.ps1')
trap { exit (Write-OtpHarborLocalCommandFailure $_ $LASTEXITCODE) }

$formats = @{ Windows = 'Msix'; Linux = @('Deb', 'Tarball', 'Flatpak'); Android = 'Apk' }
if ($Format -notin $formats[$Platform]) { throw "$Format is unavailable for $Platform." }
if ($Offline -and $Format -ne 'Flatpak') { throw '-Offline applies to Flatpak.' }
if ($PSBoundParameters.ContainsKey('Version') -and $Format -notin 'Deb', 'Tarball') {
    throw '-Version applies to DEB and tar.gz diagnostic packaging.'
}
if ($Force -and $Format -in 'Msix', 'Apk') {
    throw '-Force applies to Flatpak, DEB and tar.gz. MSIX and APK use their platform build policies.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    switch ($Format) {
        'Flatpak' {
            if (-not ($IsWindows -or $IsLinux)) { throw 'Build the Flatpak on Linux or a Windows host with WSL.' }
            & ./platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1 -Offline:$Offline -Rebuild:$Force
            return
        }
        'Apk' {
            if (-not $IsWindows) { throw 'Build the isolated Release test APK on Windows.' }
            & ./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 -BuildOnly
            return
        }
        'Msix' {
            if (-not $IsWindows) { throw 'Build the local MSIX on Windows with the Windows SDK installed.' }
            $output = Join-Path $PSScriptRoot "artifacts/windows/packages/msix/local-$([Guid]::NewGuid().ToString('N'))"
            & ./platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1 -OutputDirectory $output -AllowDirtySource
            return
        }
    }

    if (-not $IsLinux -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
        throw 'Build the DEB and portable tar.gz in a Linux x64 environment.'
    }
    $project = 'src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj'
    $publish = Join-Path $PSScriptRoot "artifacts/linux/build/local/linux-x64/$Version"
    $output = Join-Path $PSScriptRoot "artifacts/linux/packages/local/$Version/$([Guid]::NewGuid().ToString('N'))"
    # Keep the RID-specific restore in an ignored per-project lock file.
    $command = @('publish', $project, '-c', 'Release', '-r', 'linux-x64', '--self-contained', 'true',
        "-p:Version=$Version", "-p:RestoreConfigFile=$(Join-Path $PSScriptRoot 'NuGet.config')",
        "-p:NuGetLockFilePath=obj/otp-harbor-local-linux-x64-$Version.lock.json")
    Invoke-OtpHarborCachedBuild -RepositoryRoot $PSScriptRoot -CacheName "Local Linux packages $Version" `
        -CommandArguments ($command + @('-o', $publish)) `
        -OutputPaths @($publish, (Join-Path $publish 'TOTP.UI.Avalonia.Desktop')) -Force:$Force `
        -BuildAction {
            # Use fresh intermediates and a fresh publish directory on cache misses.
            $staging = "$publish.$([Guid]::NewGuid().ToString('N'))"
            $stagedPublish = Join-Path $staging 'publish'
            $publishArguments = $command + @('--artifacts-path', (Join-Path $staging 'compile'), '-o', $stagedPublish)
            try {
                & dotnet @publishArguments
                if ($LASTEXITCODE -ne 0) { throw 'Linux application publish failed.' }
                if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
                Move-Item -LiteralPath $stagedPublish -Destination $publish
            }
            finally {
                if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
            }
        } `
        -OnOutputsReady {
            $extension = if ($Format -eq 'Deb') { '.deb' } else { '.tar.gz' }
            & ./platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1 -PublishDirectory $publish `
                -OutputDirectory $output -ReleaseVersion $Version -DisableUpdates |
                Where-Object { "$_".EndsWith($extension, [StringComparison]::Ordinal) }
        }
}
finally { Pop-Location }
