<#
.SYNOPSIS
Validates Microsoft Store packaging files and workflow integration.

.DESCRIPTION
Statically checks the Store manifest template, packager, workflows, version mapping, documentation, and listing for required identity placeholders, capabilities, languages, update policy, and release automation controls.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path

function Read-RequiredFile {
    param([Parameter(Mandatory)][string]$RelativePath)
    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Microsoft Store file is missing: $RelativePath"
    }
    return [IO.File]::ReadAllText($path)
}

$manifest = Read-RequiredFile 'platforms/windows/packaging/msix/AppxManifest.xml.template'
$packager = Read-RequiredFile 'platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1'
$currentSourcePackager = Read-RequiredFile 'platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1'
$workflow = Read-RequiredFile '.github/workflows/store-msix.yml'
$workflow += Read-RequiredFile '.github/workflows/readme-releases.yml'
$sharedStore = Read-RequiredFile '.github/actions/package-store/action.yml'
$releaseWorkflow = Read-RequiredFile '.github/workflows/ci.yml'
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-desktop-package.yml'))
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-validation.yml'))
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/actions/validate-application/action.yml'))
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-android-package.yml'))
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'build/scripts/release/Prepare-DesktopReleaseMetadata.ps1'))
$releaseWorkflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1'))
$versionResolver = Join-Path $repositoryRoot 'platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1'
$publicVersionUpdater = Join-Path $repositoryRoot 'platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1'
$documentation = Read-RequiredFile 'platforms/windows/distribution/microsoft-store/RUNBOOK.md'
$listing = Read-RequiredFile 'platforms/windows/distribution/microsoft-store/metadata/STORE_LISTING.md'
$readme = Read-RequiredFile 'readme.md'
$publicVersionJson = Read-RequiredFile 'platforms/windows/distribution/microsoft-store/metadata/public-version.json'
$publicVersion = $publicVersionJson | ConvertFrom-Json

function Assert-PngDimensions {
    param(
        [Parameter(Mandatory)][string]$RelativePath,
        [Parameter(Mandatory)][int]$ExpectedWidth,
        [Parameter(Mandatory)][int]$ExpectedHeight
    )

    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Microsoft Store image is missing: $RelativePath"
    }

    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -lt 24 -or
        [Convert]::ToHexString($bytes[0..7]) -cne '89504E470D0A1A0A') {
        throw "Microsoft Store image is not a valid PNG: $RelativePath"
    }

    $width = [BitConverter]::ToInt32([byte[]]($bytes[19], $bytes[18], $bytes[17], $bytes[16]), 0)
    $height = [BitConverter]::ToInt32([byte[]]($bytes[23], $bytes[22], $bytes[21], $bytes[20]), 0)
    if ($width -ne $ExpectedWidth -or $height -ne $ExpectedHeight) {
        throw "Microsoft Store image has incorrect dimensions: $RelativePath is ${width}x${height}; expected ${ExpectedWidth}x${ExpectedHeight}."
    }
}

function Assert-PngMinimumDimensions {
    param(
        [Parameter(Mandatory)][string]$RelativePath,
        [int]$MinimumWidth = 1366,
        [int]$MinimumHeight = 768
    )

    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Microsoft Store screenshot is missing: $RelativePath"
    }

    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -lt 24 -or [Convert]::ToHexString($bytes[0..7]) -cne '89504E470D0A1A0A') {
        throw "Microsoft Store screenshot is not a valid PNG: $RelativePath"
    }

    $width = [BitConverter]::ToInt32([byte[]]($bytes[19], $bytes[18], $bytes[17], $bytes[16]), 0)
    $height = [BitConverter]::ToInt32([byte[]]($bytes[23], $bytes[22], $bytes[21], $bytes[20]), 0)
    if ($width -lt $MinimumWidth -or $height -lt $MinimumHeight) {
        throw "Microsoft Store screenshot is too small: $RelativePath is ${width}x${height}."
    }
    if ((Get-Item -LiteralPath $path).Length -ge 50MB) {
        throw "Microsoft Store screenshot exceeds 50 MB: $RelativePath"
    }
}

foreach ($placeholder in @(
    '__IDENTITY_NAME__',
    '__PUBLISHER__',
    '__PUBLISHER_DISPLAY_NAME__',
    '__VERSION__'
)) {
    if (-not $manifest.Contains($placeholder, [StringComparison]::Ordinal)) {
        throw "The Store manifest is missing the Partner Center placeholder: $placeholder"
    }
}

foreach ($control in @(
    'EntryPoint="Windows.FullTrustApplication"',
    '<rescap:Capability Name="runFullTrust" />',
    '<DeviceCapability Name="webcam" />',
    '<Resource Language="en" />',
    '<Resource Language="de" />',
    '<Resource Language="fr" />',
    '<Resource Language="es" />'
)) {
    if (-not $manifest.Contains($control, [StringComparison]::Ordinal)) {
        throw "The Store manifest is missing a required desktop-app control: $control"
    }
}

foreach ($control in @(
    '-DistributionMode store',
    '-DisableUpdates',
    '$packageVersion.Build -eq 65535',
    '-p:AssemblyVersion=$assemblyVersion',
    '-p:IncludeSourceRevisionInInformationalVersion=false',
    "distribution = 'microsoft-store-only'",
    'Do not distribute this unsigned MSIX directly.'
)) {
    if (-not $packager.Contains($control, [StringComparison]::Ordinal)) {
        throw "The Store packager is missing a required distribution control: $control"
    }
}

if (-not $workflow.Contains("if: `${{ github.event_name == 'workflow_dispatch' }}", [StringComparison]::Ordinal)) {
    throw 'The workflow must not upload PR smoke-test packages as distributable artifacts.'
}
foreach ($control in @('package-microsoft-store-msix:', 'uses: ./.github/actions/package-store',
    'publish_directory: store-publish', 'retention-days: 90')) {
    if (-not $releaseWorkflow.Contains($control, [StringComparison]::Ordinal)) {
        throw "The selected desktop workflow is missing shared Store preparation: $control"
    }
}
foreach ($control in @("IdentityName = 'Legends77.OTPHarbor'", "Publisher = 'CN=84095A7C-6458-436E-ABF2-DC02311E25F9'",
    'Get-MicrosoftStoreVersion.ps1', 'Save-StoreReleaseArtifact.ps1', '-VerifyOnly', 'New-MicrosoftStoreMsix.ps1')) {
    if (-not $sharedStore.Contains($control, [StringComparison]::Ordinal)) { throw "Shared Store identity/integrity control missing: $control" }
}
if (-not $packager.Contains('--locked-mode -p:NuGetLockFilePath=packages.store-win-x64.lock.json', [StringComparison]::Ordinal)) {
    throw 'Store source preparation must restore against the reviewed Windows lock profile.'
}

foreach ($control in @(
    'The source tree has uncommitted changes.',
    "-IdentityName 'Legends77.OTPHarbor'",
    "-Publisher 'CN=84095A7C-6458-436E-ABF2-DC02311E25F9'",
    "-PublisherDisplayName 'Legends77'",
    "-Version `$storeVersion",
    "-ProductVersion `$productVersion",
    "-OutputDirectory `$resolvedOutputDirectory",
    'The generated MSIX does not match store-package.json.'
)) {
    if (-not $currentSourcePackager.Contains($control, [StringComparison]::Ordinal)) {
        throw "The current-source Store wrapper is missing: $control"
    }
}

if ($IsWindows) {
    & {
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        $fixture = Join-Path $tempRoot "otp-store-wrapper-$([Guid]::NewGuid().ToString('N'))"
        $releaseScripts = Join-Path $fixture 'platforms/windows/distribution/microsoft-store/scripts'
        New-Item -ItemType Directory -Path $releaseScripts | Out-Null
        try {
            $wrapperName = 'New-CurrentSourceMicrosoftStoreMsix.ps1'
            Copy-Item -LiteralPath (Join-Path $repositoryRoot "platforms/windows/distribution/microsoft-store/scripts/$wrapperName"), $versionResolver -Destination $releaseScripts
            Set-Content -LiteralPath (Join-Path $fixture '.gitignore') -Value '/artifacts/'
            Set-Content -LiteralPath (Join-Path $releaseScripts 'New-MicrosoftStoreMsix.ps1') -Value @'
param($IdentityName, $Publisher, $PublisherDisplayName, $Version, $ProductVersion, $OutputDirectory)
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory, $root)
New-Item -ItemType Directory -Path $output -Force | Out-Null
$package = Join-Path $output 'test.msix'
Set-Content -LiteralPath $package -Value $Version
@{ package = 'test.msix'; sha256 = (Get-FileHash -LiteralPath $package).Hash.ToLowerInvariant() } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'store-package.json')
'@
            & git -C $fixture init --quiet
            if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the Store wrapper test checkout.' }
            & git -C $fixture add -- .
            if ($LASTEXITCODE -ne 0) { throw 'Could not stage the Store wrapper test checkout.' }
            & git -C $fixture -c user.name=Fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false commit --quiet -m initial
            if ($LASTEXITCODE -ne 0) { throw 'Could not commit the Store wrapper test checkout.' }
            & git -C $fixture tag v3.0.13
            if ($LASTEXITCODE -ne 0) { throw 'Could not tag the Store wrapper test checkout.' }
            & git -C $fixture -c user.name=Fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false commit --quiet --allow-empty -m current
            if ($LASTEXITCODE -ne 0) { throw 'Could not advance the Store wrapper test checkout.' }
            $source = (& git -C $fixture rev-parse HEAD).Trim()

            $lookup = @{ Tag = 'v3.0.13'; Requests = 0 }
            function Invoke-RestMethod([string]$Uri, [int]$TimeoutSec) {
                if ($Uri -cne 'https://api.github.com/repos/Legends/otp-harbor/releases/latest') {
                    throw 'Unexpected release lookup URL.'
                }
                $lookup.Requests++
                [pscustomobject]@{ tag_name = $lookup.Tag; draft = $false; prerelease = $false }
            }

            $wrapper = Join-Path $releaseScripts $wrapperName
            $automatic = & $wrapper
            if ($automatic.ReleaseTag -cne 'v3.0.13' -or $automatic.StoreVersion -cne '3.13.65535.0' -or
                $automatic.SourceCommit -cne $source -or $automatic.MsixPath -cne (Join-Path $fixture 'artifacts/windows/release/v3.0.13/test.msix')) {
                throw 'Default MSIX packaging must use the GitHub version and the current source in the versioned output folder.'
            }
            $overrideDirectory = Join-Path $fixture 'artifacts/windows/override'
            $explicit = & $wrapper -ReleaseTag v3.1.0 -OutputDirectory $overrideDirectory
            if ($lookup.Requests -ne 1 -or $explicit.StoreVersion -cne '3.1000.65535.0' -or
                $explicit.MsixPath -cne (Join-Path $overrideDirectory 'test.msix')) {
                throw 'An explicit version and absolute output override must work without calling GitHub.'
            }
            try {
                & $wrapper -ReleaseTag v3.0.13 | Out-Null
                throw 'An explicit existing release tag must identify the checkout.'
            } catch {
                if ($_.Exception.Message -notlike 'Release tag v3.0.13 does not point at the current commit *') { throw }
            }
            $lookup.Tag = 'android-v3.0.13'
            try {
                & $wrapper | Out-Null
                throw 'An Android release must not supply a Windows package version.'
            } catch {
                if ($_.Exception.Message -notlike 'The latest GitHub release is not a stable OTP Harbor desktop release.*') { throw }
            }
        } finally {
            $resolvedFixture = (Resolve-Path -LiteralPath $fixture).Path
            if (-not $resolvedFixture.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
                $resolvedFixture -cne $fixture) { throw 'Unexpected Store wrapper test checkout.' }
            Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
        }
    }
}

$promoter = Read-RequiredFile 'build/scripts/release/github_release.py'
$release = Read-RequiredFile '.github/workflows/release.yml'
foreach ($control in @('needs: [plan, candidate]', 'uses: ./.github/workflows/reusable-promote.yml')) {
    if (-not $release.Contains($control, [StringComparison]::Ordinal)) { throw "Candidate-based publication control missing: $control" }
}
if (-not $promoter.Contains('OTP-Harbor-linux-x64-', [StringComparison]::Ordinal) -or
    -not $promoter.Contains('_amd64.deb', [StringComparison]::Ordinal) -or
    -not $promoter.Contains('publication_files', [StringComparison]::Ordinal)) {
    throw 'The authoritative publisher must enforce Linux-only GitHub assets and keep Store packages private.'
}

$versionCases = @(
    @{ Tag = 'v2.0.0-rc14'; Expected = '2.0.14.0' },
    @{ Tag = 'v2.0.0'; Expected = '2.0.65535.0' },
    @{ Tag = 'v2.0.1-rc1'; Expected = '2.1.1.0' },
    @{ Tag = 'v2.1.0-rc1'; Expected = '2.1000.1.0' }
)
foreach ($case in $versionCases) {
    $actual = & $versionResolver -ReleaseTag $case.Tag
    if ($actual -cne $case.Expected) {
        throw "Store version mapping failed for $($case.Tag): expected $($case.Expected), got $actual."
    }
}
if (-not $documentation.Contains('Microsoft Store is the only packaged Windows distribution channel', [StringComparison]::Ordinal)) {
    throw 'The Store documentation does not identify the only packaged Windows distribution channel.'
}
if (-not $documentation.Contains('must not be attached to a GitHub Release', [StringComparison]::Ordinal)) {
    throw 'The Store documentation does not prohibit direct distribution of the unsigned MSIX.'
}
foreach ($cultureHeading in @(
    '## English (en-US)',
    '## German (de-DE)',
    '## French (fr-FR)',
    '## Spanish (es-ES)'
)) {
    if (-not $listing.Contains($cultureHeading, [StringComparison]::Ordinal)) {
        throw "The Store listing draft is missing: $cultureHeading"
    }
}
if (-not $listing.Contains('Screenshots must use synthetic accounts only.', [StringComparison]::Ordinal)) {
    throw 'The Store listing draft does not enforce synthetic screenshot data.'
}
if ($publicVersion.displayVersion -notmatch '^\d+\.\d+\.\d+$' -or
    $publicVersion.packageVersion -notmatch '^\d+\.\d+\.\d+\.0$' -or
    ([version]$publicVersion.displayVersion).Major -ne ([version]$publicVersion.packageVersion).Major) {
    throw 'The canonical public Microsoft Store version is invalid.'
}
& $publicVersionUpdater `
    -PackageVersion $publicVersion.packageVersion `
    -DisplayVersion $publicVersion.displayVersion `
    -Check

$versionUpdateFixture = Join-Path ([IO.Path]::GetTempPath()) (
    'otp-harbor-store-version-' + [Guid]::NewGuid().ToString('N'))
try {
    foreach ($relativePath in @(
        'readme.md',
        'site/index.html',
        'platforms/windows/distribution/microsoft-store/metadata/STORE_LISTING.md',
        'platforms/windows/distribution/microsoft-store/metadata/public-version.json'
    )) {
        $source = Join-Path $repositoryRoot $relativePath
        $destination = Join-Path $versionUpdateFixture $relativePath
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination
    }
    $lineEndingFixture = Join-Path $versionUpdateFixture 'platforms/windows/distribution/microsoft-store/metadata/public-version.json'
    $lineEndingContent = [IO.File]::ReadAllText($lineEndingFixture).Replace("`r`n", "`n").Replace("`n", "`r`n")
    [IO.File]::WriteAllText($lineEndingFixture, $lineEndingContent)
    & $publicVersionUpdater `
        -RepositoryRoot $versionUpdateFixture `
        -PackageVersion $publicVersion.packageVersion `
        -DisplayVersion $publicVersion.displayVersion `
        -Check
    & $publicVersionUpdater `
        -RepositoryRoot $versionUpdateFixture `
        -PackageVersion "$(([version]$publicVersion.packageVersion).Major + 1).2.65535.0"
    $updatedVersion = Get-Content `
        -LiteralPath (Join-Path $versionUpdateFixture 'platforms/windows/distribution/microsoft-store/metadata/public-version.json') `
        -Raw | ConvertFrom-Json
    $updatedReadme = [IO.File]::ReadAllText((Join-Path $versionUpdateFixture 'readme.md'))
    $updatedWebsite = [IO.File]::ReadAllText((Join-Path $versionUpdateFixture 'site/index.html'))
    $expectedDisplay = "$(([version]$publicVersion.packageVersion).Major + 1).0.2"
    $expectedPackage = "$(([version]$publicVersion.packageVersion).Major + 1).2.65535.0"
    if ($updatedVersion.displayVersion -cne $expectedDisplay -or
        $updatedVersion.packageVersion -cne $expectedPackage -or
        -not $updatedReadme.Contains("Microsoft%20Store-$expectedPackage-", [StringComparison]::Ordinal) -or
        -not $updatedWebsite.Contains("data-release-channel=`"store`">$expectedPackage</span>", [StringComparison]::Ordinal)) {
        throw 'The Store publication updater did not synchronize the public package version.'
    }
}
finally {
    if (Test-Path -LiteralPath $versionUpdateFixture -PathType Container) {
        Remove-Item -LiteralPath $versionUpdateFixture -Recurse -Force
    }
}

$storeBadge = @($readme -split '\r?\n' | Where-Object { $_.StartsWith('[![Microsoft Store version]', [StringComparison]::Ordinal) })
if ($storeBadge.Count -ne 1 -or
    -not $storeBadge[0].Contains('https://apps.microsoft.com/detail/9P31KH5L924P', [StringComparison]::Ordinal) -or
    $storeBadge[0].Contains('img.shields.io/github/v/release/', [StringComparison]::Ordinal) -or
    -not $listing.Contains("## Version $($publicVersion.displayVersion) release notes", [StringComparison]::Ordinal) -or
    -not $readme.Contains("Microsoft%20Store-$($publicVersion.packageVersion)-", [StringComparison]::Ordinal) -or
    -not $readme.Contains("OTP Harbor package ``$($publicVersion.packageVersion)`` is publicly available", [StringComparison]::Ordinal)) {
    throw "The public Microsoft Store package version is not reported consistently as $($publicVersion.packageVersion)."
}
foreach ($control in @(
    'mark_as_published:',
    'display_version:',
    'Set-PublicMicrosoftStoreVersion.ps1',
    'mark-public-version:',
    'gh pr create'
)) {
    if (-not $workflow.Contains($control, [StringComparison]::Ordinal)) {
        throw "The Store workflow is missing the publication-version control: $control"
    }
}

Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-super-hero-1920x1080.png' 1920 1080
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-poster-art-720x1080.png' 720 1080
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-box-art-1080x1080.png' 1080 1080
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-app-tile-300x300.png' 300 300
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-logo-150x150.png' 150 150
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/store-logo-71x71.png' 71 71
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/source/store-abstract-background.png' 1672 941
Assert-PngDimensions 'platforms/windows/distribution/microsoft-store/assets/source/store-marketing-screenshot-background.png' 1672 941

$expectedV3Campaign = @(
    '01-light-dark.png',
    '02-account-import.png',
    '03-backup.png',
    '04-icon-pack-builder.png',
    '05-settings.png',
    '06-groups-favorites.png',
    '07-app-lock.png',
    '08-keyboard-shortcuts.png'
)
foreach ($culture in @('en-US', 'de-DE', 'fr-FR', 'es-ES', 'zh-CN')) {
    $submissionDirectory = Join-Path $repositoryRoot "platforms/windows/distribution/microsoft-store/screenshots/$culture/marketing"
    $actualCampaign = @(Get-ChildItem -LiteralPath $submissionDirectory -Filter '*.png' -File |
        Select-Object -ExpandProperty Name | Sort-Object)
    $expectedSorted = @($expectedV3Campaign | Sort-Object)
    if ([string]::Join('|', $actualCampaign) -cne [string]::Join('|', $expectedSorted)) {
        throw "The committed $culture Store campaign does not contain exactly the reviewed v3 files."
    }
    foreach ($marketingScreenshot in $expectedV3Campaign) {
        $relativeSubmission = "platforms/windows/distribution/microsoft-store/screenshots/$culture/marketing/$marketingScreenshot"
        $generated = Join-Path $repositoryRoot "marketing/store/windows/promotional/$culture/$marketingScreenshot"
        Assert-PngDimensions $relativeSubmission 1672 941
        if (-not (Test-Path -LiteralPath $generated -PathType Leaf)) {
            throw "Canonical generated Store campaign file is missing: $generated"
        }
        $submission = Join-Path $repositoryRoot $relativeSubmission
        if ((Get-FileHash -LiteralPath $submission -Algorithm SHA256).Hash -cne
            (Get-FileHash -LiteralPath $generated -Algorithm SHA256).Hash) {
            throw "Committed Store campaign differs from the canonical generated file: $relativeSubmission"
        }
    }
}

foreach ($obsoleteSource in @(
    'import-export-settings.png',
    'import-qr-camera.png',
    'quick-unlock-screen.png',
    'windows-hello-prompt.png',
    'windows-hello-quick-unlock.png'
)) {
    if (Test-Path -LiteralPath (Join-Path $repositoryRoot "platforms/windows/distribution/microsoft-store/assets/source/$obsoleteSource")) {
        throw "Obsolete v2 Store UI source remains: $obsoleteSource"
    }
}
if (Test-Path -LiteralPath (Join-Path $repositoryRoot 'marketing/scripts/assets/New-WindowsStoreMarketingScreenshots.ps1')) {
    throw 'The obsolete v2 Store screenshot generator must not remain in the release tree.'
}
if (-not $listing.Contains('### Draft version 3.0.0 release notes', [StringComparison]::Ordinal)) {
    throw 'The Store listing is missing localized draft v3.0.0 release notes.'
}

Write-Output 'Microsoft Store packaging controls are present.'
