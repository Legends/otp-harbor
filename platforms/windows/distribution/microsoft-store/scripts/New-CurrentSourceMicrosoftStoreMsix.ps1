<#
.SYNOPSIS
Builds a Partner Center MSIX from the current OTP Harbor source tree.

.DESCRIPTION
Uses the latest published desktop tag on GitHub as the version of a local build from the current
checkout. An explicit -ReleaseTag can select another version. If that tag already exists locally,
it must point at HEAD. The default destination is artifacts/windows/release/<tag>.
Use -AllowDirtySource for an intentional local test build with uncommitted changes.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^v\d+\.\d+\.\d+$')]
    [string]$ReleaseTag,

    [string]$OutputDirectory,

    [switch]$AllowDirtySource
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $IsWindows) {
    throw 'Microsoft Store MSIX packages must be built on Windows with the Windows SDK installed.'
}

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../../..')).Path
$gitRoot = (& git -C $repositoryRoot rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($gitRoot)) {
    throw 'The repository root is not a Git worktree.'
}
if ([IO.Path]::GetFullPath($gitRoot.Trim()) -cne [IO.Path]::GetFullPath($repositoryRoot)) {
    throw 'The release helper resolved an unexpected Git worktree.'
}

$headCommit = (& git -C $repositoryRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Unable to resolve the current Git commit.' }

$sourceStatus = @(& git -C $repositoryRoot status --porcelain --untracked-files=all)
if ($LASTEXITCODE -ne 0) { throw 'Unable to inspect the source tree status.' }
$isDirty = $sourceStatus.Count -gt 0
if ($isDirty -and -not $AllowDirtySource) {
    throw 'The source tree has uncommitted changes. Commit them first or pass -AllowDirtySource for an intentional local test build.'
}

if ([string]::IsNullOrWhiteSpace($ReleaseTag)) {
    try {
        $release = Invoke-RestMethod -Uri 'https://api.github.com/repos/Legends/otp-harbor/releases/latest' -TimeoutSec 30
    } catch {
        throw "Could not read the latest OTP Harbor release from GitHub. Try again or supply -ReleaseTag. $($_.Exception.Message)"
    }
    if ($release.draft -ne $false -or $release.prerelease -ne $false -or $release.tag_name -cnotmatch '^v\d+\.\d+\.\d+$') {
        throw 'The latest GitHub release is not a stable OTP Harbor desktop release. Supply -ReleaseTag.'
    }
    $ReleaseTag = $release.tag_name
} else {
    $tagCommit = & git -C $repositoryRoot rev-parse --verify "refs/tags/$ReleaseTag`^{commit}" 2>$null
    if ($LASTEXITCODE -eq 0 -and $tagCommit.Trim() -cne $headCommit) {
        throw "Release tag $ReleaseTag does not point at the current commit $headCommit."
    }
}

$versionResolver = Join-Path $PSScriptRoot 'Get-MicrosoftStoreVersion.ps1'
$storeVersion = (& $versionResolver -ReleaseTag $ReleaseTag).Trim()
$productVersion = $ReleaseTag.Substring(1)
$resolvedOutputDirectory = if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    "artifacts/windows/release/$ReleaseTag"
} else {
    $OutputDirectory
}

$packager = Join-Path $PSScriptRoot 'New-MicrosoftStoreMsix.ps1'
& $packager `
    -IdentityName 'Legends77.OTPHarbor' `
    -Publisher 'CN=84095A7C-6458-436E-ABF2-DC02311E25F9' `
    -PublisherDisplayName 'Legends77' `
    -Version $storeVersion `
    -ProductVersion $productVersion `
    -OutputDirectory $resolvedOutputDirectory

$absoluteOutput = [IO.Path]::GetFullPath($resolvedOutputDirectory, $repositoryRoot)
$metadataPath = Join-Path $absoluteOutput 'store-package.json'
if (-not (Test-Path -LiteralPath $metadataPath -PathType Leaf)) {
    throw 'The Store packager did not produce store-package.json.'
}

$metadata = [IO.File]::ReadAllText($metadataPath) | ConvertFrom-Json
$msixPath = Join-Path $absoluteOutput $metadata.package
if (-not (Test-Path -LiteralPath $msixPath -PathType Leaf)) {
    throw 'The Store packager did not produce the expected MSIX.'
}

$actualHash = (Get-FileHash -LiteralPath $msixPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualHash -cne $metadata.sha256) {
    throw 'The generated MSIX does not match store-package.json.'
}

[pscustomobject]@{
    MsixPath = $msixPath
    ReleaseTag = $ReleaseTag
    StoreVersion = $storeVersion
    SourceCommit = $headCommit
    DirtySource = $isDirty
    Sha256 = $actualHash
}
