<#
.SYNOPSIS
Validates the repository's SignPath and code-signing readiness controls.

.DESCRIPTION
Checks policy, privacy, developer documentation, workflow, CODEOWNERS, build metadata, signing validation, and asset provenance for the exact governance and supply-chain statements required by the SignPath foundation process.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "../..")).Path

function Read-RepositoryFile {
    param([Parameter(Mandatory = $true)][string]$RelativePath)

    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required SignPath readiness file is missing: $RelativePath"
    }

    return [IO.File]::ReadAllText($path)
}

$developmentGuide = Read-RepositoryFile "docs/DEVELOPMENT.md"
$policy = Read-RepositoryFile "CODE_SIGNING_POLICY.md"
$privacy = Read-RepositoryFile "PRIVACY.md"
$signPathWorkflows = @(".github/workflows/signing-rehearsal.yml", ".github/workflows/reusable-desktop-package.yml")
$signPathAction = "signpath/github-action-submit-signing-request@a2c5b60d9c75f073142b653c354b632eedce097b"
$workflow = ""
foreach ($workflowPath in $signPathWorkflows) {
    $content = Read-RepositoryFile $workflowPath
    if (-not $content.Contains($signPathAction, [StringComparison]::Ordinal)) {
        throw "The workflow $workflowPath is missing the reviewed SignPath action pin."
    }
    $workflow += $content
}
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-validation.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/actions/validate-application/action.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-android-package.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'scripts/release/shared/Prepare-DesktopReleaseMetadata.ps1'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'scripts/release/shared/Prepare-AndroidReleaseMetadata.ps1'))
$signedPayloadValidation = Read-RepositoryFile "scripts/release/windows/Apply-SignPathSignedPayload.ps1"
$codeOwners = Read-RepositoryFile ".github/CODEOWNERS"
$buildMetadata = Read-RepositoryFile "Directory.Build.props"
$desktopProject = Read-RepositoryFile "OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj"
$assetProvenance = Read-RepositoryFile "docs/assets/ASSET_PROVENANCE.md"

$requiredDevelopmentGuideText = @(
    "[Code-signing policy](../CODE_SIGNING_POLICY.md)",
    "SignPath"
)
foreach ($requiredText in $requiredDevelopmentGuideText) {
    if (-not $developmentGuide.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The developer guide is missing required code-signing guidance: $requiredText"
    }
}

foreach ($requiredText in @(
    "The previous SignPath Foundation application was not approved at this stage.",
    "stable GitHub releases do not attach unsigned Windows binaries.",
    "## Team roles",
    "## Build and signing controls",
    "## Privacy"
)) {
    if (-not $policy.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The code signing policy is missing: $requiredText"
    }
}
if (-not $privacy.Contains("does not contain telemetry", [StringComparison]::Ordinal)) {
    throw "The privacy policy does not state the telemetry posture."
}
if (-not $codeOwners.Contains("/.github/workflows/ @Legends", [StringComparison]::Ordinal)) {
    throw "Release workflows are not covered by CODEOWNERS."
}
if (-not $buildMetadata.Contains("<Product>OTP Harbor</Product>", [StringComparison]::Ordinal)) {
    throw "First-party PE product metadata is not centrally defined."
}
if (($desktopProject.Split('IncludeSourceRevisionInInformationalVersion=$(IncludeSourceRevisionInInformationalVersion)').Count - 1) -lt 2 -or
    ($desktopProject.Split('RemoveProperties="RuntimeIdentifier;SelfContained;PublishSingleFile;PublishTrimmed"').Count - 1) -lt 2) {
    throw "The updater build does not consistently inherit release metadata independently of the desktop runtime identifier."
}

$reviewedAssets = [ordered]@{
    "OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png" = "66748954507b3f9f9cff87dc23c97134c1d7d029e8275de179b9f3872f2d12b4"
    "OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-128.png"  = "26fe7fe9a91c7f2e939c7d794cbade4d1e22090ef3c40a59b8ae9ffb3c9aaf88"
    "OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app.ico"      = "7a71a423982499c438177e3b58126f003c3ece9a66cb2b91c07dc50a812ab81e"
    "OtpHarbor.UI.Avalonia.Shared/Assets/flags/en.png"        = "1c2bcc20e5985e5f03a3a440f198b5d08a4ac609e9cebba00b639b0e50fba8fc"
    "OtpHarbor.UI.Avalonia.Shared/Assets/flags/de.png"        = "2c8f253f3401d18df0a47bd7906102cf78ea7e4a2caac9e4c6f4efebc906de0a"
    "OtpHarbor.UI.Avalonia.Shared/Assets/flags/fr.png"        = "b962887c6a6317b8e60a1c0b33ae5fed16b453a83e9026043480ccfd3cc3a340"
    "OtpHarbor.UI.Avalonia.Shared/Assets/flags/es.png"        = "d45958f491e9cf1d10c0e6de74970c5fed11e826e702c14c9009197842e6d1bd"
    "OtpHarbor.UI.Avalonia.Shared/Assets/flags/zh-hans.png"   = "158c9a3be343371964c0c8f7438e17584f4f57735a1ccaaf1ed27bd9861e4751"
}
foreach ($entry in $reviewedAssets.GetEnumerator()) {
    $assetPath = Join-Path $repositoryRoot $entry.Key
    if (-not (Test-Path -LiteralPath $assetPath -PathType Leaf)) {
        throw "Reviewed project asset is missing: $($entry.Key)"
    }
    $actualHash = (Get-FileHash -LiteralPath $assetPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -cne $entry.Value) {
        throw "Project asset changed without a matching provenance review: $($entry.Key)"
    }
    if (-not $assetProvenance.Contains($entry.Value, [StringComparison]::Ordinal)) {
        throw "The asset provenance record is missing the reviewed hash for $($entry.Key)."
    }
}

$requiredWorkflowText = @(
    "signing-policy-slug: release-signing",
    "artifact-configuration-slug: windows-release-v1",
    "SignPath Windows rehearsal (no release)",
    "vars.SIGNPATH_PRODUCTION_ENABLED == 'true'"
)
foreach ($requiredText in $requiredWorkflowText) {
    if (-not $workflow.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The release workflow is missing the SignPath control: $requiredText"
    }
}
if (-not $signedPayloadValidation.Contains("Get-AuthenticodeSignature", [StringComparison]::Ordinal)) {
    throw "The signed-payload validation script does not verify Authenticode signatures."
}
if ($workflow -match 'SIGNING_CERT_(BASE64|PASSWORD)') {
    throw "The hosted release workflow must not accept exportable Windows certificate material."
}

Write-Output "Code-signing disclosure and dormant SignPath fail-closed controls are present."
