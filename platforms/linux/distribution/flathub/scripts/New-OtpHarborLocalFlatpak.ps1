#requires -Version 5.1
<#
.SYNOPSIS
Builds a local OTP Harbor Flatpak and prints its absolute file path.

.PARAMETER WslDistribution
Selects the WSL distribution on Windows. The default WSL distribution is used when omitted.

.PARAMETER Offline
Uses previously downloaded sources and fails if a required source is missing.

.PARAMETER Rebuild
Runs Flatpak Builder even when a verified bundle exists.

.PARAMETER Tag
Builds an existing stable desktop tag. The default is the current working tree.

.PARAMETER SystemAuthentication
Enables host PolicyKit access in the local test bundle. The host policy is installed separately.

.PARAMETER PassThru
Returns the verified path, SHA-256, and OSTree commit for use by other scripts.
#>
[CmdletBinding()]
param(
    [string]$WslDistribution,
    [switch]$Offline,
    [switch]$Rebuild,
    [ValidatePattern('^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Tag,
    [switch]$SystemAuthentication,
    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../../..')).Path
$buildScript = './platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh'
$buildOptions = @()
if ($Offline) { $buildOptions += '--offline' }
if ($Rebuild) { $buildOptions += '--rebuild' }
if ($Tag) { $buildOptions += @('--tag', $Tag) }
if ($SystemAuthentication) { $buildOptions += '--system-authentication' }

Push-Location -LiteralPath $repositoryRoot
try {
    if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        $wslOptions = @()
        if ($WslDistribution) { $wslOptions += @('--distribution', $WslDistribution) }
        $buildResult = & wsl @wslOptions --exec bash $buildScript @buildOptions
    } else {
        if ($WslDistribution) { throw 'WslDistribution applies only when running from Windows.' }
        $buildResult = & bash $buildScript @buildOptions
    }
    if ($LASTEXITCODE -ne 0) {
        throw "Local Flatpak build failed with exit code $LASTEXITCODE."
    }
} finally {
    Pop-Location
}

$built = $buildResult | ConvertFrom-Json
if ($built.file -cnotmatch '^otp-harbor-local-validation-[0-9a-f]{64}\.flatpak$' -or
    $built.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $built.commit -cnotmatch '^[0-9a-f]{64}$') {
    throw 'The local Flatpak build returned invalid bundle metadata.'
}

$bundlePath = Join-Path (Join-Path $repositoryRoot 'artifacts/flatpak') $built.file
if ((Get-FileHash -LiteralPath $bundlePath -Algorithm SHA256).Hash -ine $built.sha256) {
    throw 'The local Flatpak bundle does not match the SHA-256 reported by the builder.'
}

Write-Host "Flatpak bundle saved to $bundlePath"
if ($PassThru) {
    [pscustomobject]@{
        Path = $bundlePath
        Sha256 = $built.sha256
        Commit = $built.commit
    }
}
