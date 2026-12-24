<#
.SYNOPSIS
Fails closed when shipped desktop assets or brand-icon safeguards diverge from policy.

.DESCRIPTION
OTP Harbor permits local, user-initiated icon-pack imports but does not distribute
third-party service logos. This validation keeps packaged application assets on
explicit allowlists, verifies every tracked visual-media file against the reviewed
provenance ledger, rejects tracked archives, and protects the required policy, UI
disclosure, notice preservation, and offline-only import boundary.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path

function Read-RepositoryFile {
    param([Parameter(Mandatory)][string]$RelativePath)

    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required brand-asset policy file is missing: $RelativePath"
    }

    return [IO.File]::ReadAllText($path)
}

$policy = Read-RepositoryFile 'docs/assets/BRAND_ICONS.md'
$assetProvenance = Read-RepositoryFile 'docs/assets/ASSET_PROVENANCE.md'
$brandService = Read-RepositoryFile 'OtpHarbor.Infrastructure/Services/SimpleIconsBrandIconPackService.cs'
$iconArchive = Read-RepositoryFile 'OtpHarbor.Infrastructure/Icons/IconImportArchive.cs'
$iconImporterPaths = @(
    'OtpHarbor.Infrastructure/Icons/OtpHarborIconPackImporter.cs'
)
$iconImporters = ($iconImporterPaths | ForEach-Object { Read-RepositoryFile $_ }) -join "`n"
$resolverDatabaseText = Read-RepositoryFile 'OtpHarbor.Infrastructure/Branding/issuer-resolver.v1.json'
$iconPackContract = Read-RepositoryFile 'docs/security/ICON_PACK_IMPORT_CONTRACT.md'

foreach ($requiredText in @(
    'intentionally does not distribute third-party brand assets',
    'does not bundle, host, provide, or automatically download third-party brand logos or icon packs',
    'does not grant any license or other rights to third-party trademarks',
    'used solely for identification and interoperability purposes',
    'do not imply sponsorship, endorsement, certification, authorization, or affiliation',
    'does not upload issuer names, account names, imported icons, or other icon-matching data',
    'does not publish, mirror, endorse, or designate an official mixed-logo pack',
    'versioned, logo-free resolver database',
    'BrandIcons/account-brand-settings.json',
    'contains no issuer, account name, OTP secret, icon path, or artwork'
)) {
    if (-not $policy.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The brand-asset policy is missing the required safeguard: $requiredText"
    }
}

if ($resolverDatabaseText -match '(?i)https?://|\.svg\b|\.png\b|"(?:artwork|assetUrl|downloadUrl|iconFile)"') {
    throw 'The built-in issuer resolver must contain aliases only, never artwork or asset locations.'
}
$resolverDatabase = $resolverDatabaseText | ConvertFrom-Json
if ($resolverDatabase.schemaVersion -ne 1) {
    throw 'The built-in issuer resolver has an unsupported schema version.'
}
$resolverEntries = @($resolverDatabase.entries)
if ($resolverEntries.Count -eq 0 -or $resolverEntries.Count -gt 512) {
    throw 'The built-in issuer resolver entry count is outside the reviewed bounds.'
}
$resolverBrandIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($entry in $resolverEntries) {
    $brandId = [string]$entry.brandId
    $aliases = @($entry.aliases)
    if ($brandId -cnotmatch '^[a-z0-9_]+$' -or -not $resolverBrandIds.Add($brandId)) {
        throw "The built-in issuer resolver contains an invalid or duplicate brand id: $brandId"
    }
    if ($aliases.Count -eq 0 -or $aliases.Count -gt 32) {
        throw "The built-in issuer resolver has an invalid alias count for: $brandId"
    }
}

$requiredDisclosureText = @(
    'Third-party icon packs and custom icons are imported and stored locally by the user.',
    'OTP Harbor does not provide or distribute these assets.',
    'All trademarks, logos, copyrights, licenses, and usage guidelines remain the responsibility of their respective owners and apply independently of OTP Harbor.',
    'Compatibility with an icon pack does not imply affiliation with, sponsorship by, or endorsement by its provider or any trademark owner.'
)
foreach ($disclosure in @(
    @{ Path = 'OtpHarbor.Localization/Resources/Desktop.resx'; Key = 'BrandIconsHelp' },
    @{ Path = 'OtpHarbor.Localization/Resources/Mobile.resx'; Key = 'BrandIconsDescription' }
)) {
    [xml]$strings = Read-RepositoryFile $disclosure.Path
    $brandHelp = @($strings.root.data | Where-Object name -eq $disclosure.Key)
    if ($brandHelp.Count -ne 1) {
        throw "The invariant $($disclosure.Key) disclosure is missing or duplicated."
    }
    $brandHelpText = [string]$brandHelp[0].value
    foreach ($requiredText in $requiredDisclosureText) {
        if (-not $brandHelpText.Contains($requiredText, [StringComparison]::Ordinal)) {
            throw "The brand-icon import disclosure is missing from $($disclosure.Path): $requiredText"
        }
    }
}

[xml]$desktopStrings = Read-RepositoryFile 'OtpHarbor.Localization/Resources/Desktop.resx'
$brandFormatHelp = @($desktopStrings.root.data | Where-Object name -eq 'BrandIconsFormatHelp')
if ($brandFormatHelp.Count -ne 1) {
    throw 'The invariant BrandIconsFormatHelp disclosure is missing or duplicated.'
}
foreach ($requiredText in @(
    'separate OTP Harbor Icon Pack Builder',
    '.otphicons',
    'supported third-party sources',
    'builder downloads those sources only when you run it',
    'OTP Harbor itself stays offline'
)) {
    if (-not ([string]$brandFormatHelp[0].value).Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The OTP Harbor icon-pack guidance is missing: $requiredText"
    }
}

foreach ($requiredText in @(
    'application does not download or reinterpret',
    'Aegis Icons, Dashboard Icons, or',
    'The standalone builder/importer is a separate product boundary.',
    'Automatic matching uses the mandatory TOTP issuer only.',
    'a lookup miss stays',
    'the app does not apply fuzzy legacy fallback matching.'
)) {
    if (-not $iconPackContract.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The provider-neutral icon-pack contract is missing: $requiredText"
    }
}

$approvedDesktopAssets = @(
    'Fonts/HarborChinese-Regular.ttf',
    'Fonts/OFL-zh-CN.txt',
    'Icons/app-1024.png',
    'Icons/app-128.png',
    'Icons/app.ico',
    'Onboarding/adding-dark.jpg',
    'Onboarding/adding-light.jpg',
    'Onboarding/organizing-dark.png',
    'Onboarding/organizing-light.png',
    'Onboarding/appearance-dark.png',
    'Onboarding/appearance-light.png',
    'Onboarding/security-dark.jpg',
    'Onboarding/security-light.jpg'
)
$desktopAssetsRoot = Join-Path $repositoryRoot 'OtpHarbor.UI.Avalonia.Desktop/Assets'
$actualDesktopAssets = @(Get-ChildItem -LiteralPath $desktopAssetsRoot -Recurse -File |
    ForEach-Object {
        [IO.Path]::GetRelativePath($desktopAssetsRoot, $_.FullName).Replace('\', '/')
    } |
    ForEach-Object {
        $_.Replace([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    } |
    Sort-Object)
$unexpectedAssets = @($actualDesktopAssets | Where-Object { $_ -notin $approvedDesktopAssets })
$missingAssets = @($approvedDesktopAssets | Where-Object { $_ -notin $actualDesktopAssets })
if ($unexpectedAssets.Count -gt 0 -or $missingAssets.Count -gt 0) {
    throw "Shipped desktop assets differ from the reviewed allowlist. Unexpected: $($unexpectedAssets -join ', '); missing: $($missingAssets -join ', ')"
}

$approvedAndroidDrawables = @(
    'import_review_chevron.xml',
    'import_review_info.xml',
    'import_review_switch_track.xml',
    'splash_screen.xml'
)
$androidDrawablesRoot = Join-Path $repositoryRoot 'OtpHarbor.UI.Avalonia.Android/Resources/drawable'
$actualAndroidDrawables = @(Get-ChildItem -LiteralPath $androidDrawablesRoot -Recurse -File |
    ForEach-Object {
        [IO.Path]::GetRelativePath($androidDrawablesRoot, $_.FullName).Replace(
            [IO.Path]::DirectorySeparatorChar,
            [IO.Path]::AltDirectorySeparatorChar)
    } |
    Sort-Object)
$unexpectedAndroidDrawables = @($actualAndroidDrawables | Where-Object { $_ -notin $approvedAndroidDrawables })
$missingAndroidDrawables = @($approvedAndroidDrawables | Where-Object { $_ -notin $actualAndroidDrawables })
if ($unexpectedAndroidDrawables.Count -gt 0 -or $missingAndroidDrawables.Count -gt 0) {
    throw "Shipped Android drawables differ from the reviewed allowlist. Unexpected: $($unexpectedAndroidDrawables -join ', '); missing: $($missingAndroidDrawables -join ', ')"
}

$trackedFiles = @(& git -C $repositoryRoot ls-files)
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to enumerate tracked repository files for brand-asset validation.'
}

$trackedArchives = @($trackedFiles | Where-Object {
    $_ -match '\.(?:7z|rar|tar|tar\.gz|tgz|zip)$' -and
    (Test-Path -LiteralPath (Join-Path $repositoryRoot $_) -PathType Leaf)
})
if ($trackedArchives.Count -gt 0) {
    throw "Tracked archives require removal or an explicit policy exception: $($trackedArchives -join ', ')"
}

$reviewedAssets = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
$reviewedAssetPattern = '(?m)^\| `(?<path>[^`]+)` \| `(?<hash>[0-9a-f]{64})` \|\r?$'
foreach ($match in [Text.RegularExpressions.Regex]::Matches($assetProvenance, $reviewedAssetPattern)) {
    $relativePath = $match.Groups['path'].Value
    if (-not $reviewedAssets.TryAdd($relativePath, $match.Groups['hash'].Value)) {
        throw "The asset provenance ledger contains a duplicate path: $relativePath"
    }
}

$marketingManifestPath = Join-Path $repositoryRoot 'artifacts/marketing/manifest.json'
if (Test-Path -LiteralPath $marketingManifestPath -PathType Leaf) {
    $marketingManifest = [IO.File]::ReadAllText($marketingManifestPath) | ConvertFrom-Json
    $marketingEntries = @($marketingManifest.captures) +
        @($marketingManifest.generated) +
        @($marketingManifest.demoIconMasters)
    foreach ($entry in $marketingEntries) {
        $relativePath = 'artifacts/marketing/' + ([string]$entry.path).Replace('\', '/')
        if (-not $reviewedAssets.TryAdd($relativePath, [string]$entry.sha256)) {
            throw "Marketing manifest duplicates a reviewed asset path: $relativePath"
        }
    }

    $storeCultures = @('en-US', 'de-DE', 'fr-FR', 'es-ES', 'zh-CN')
    foreach ($entry in $marketingManifest.generated | Where-Object kind -eq 'localized-windows-store-campaign') {
        $culture = [string]$entry.locale
        $name = [IO.Path]::GetFileName([string]$entry.path)
        $source = "packaging/windows-store/assets/source/$culture-campaign/$name"
        if ($culture -cnotin $storeCultures -or
            $name -cnotmatch '^0[1-8]-[a-z-]+\.png$' -or
            $entry.artwork.path -cne $source -or $entry.artwork.sha256 -cne $entry.sha256) {
            throw "Unexpected source for reviewed Store campaign artwork: $($entry.path)"
        }
        if (-not $reviewedAssets.TryAdd($source, [string]$entry.sha256)) {
            throw "Store campaign source duplicates a reviewed asset path: $source"
        }
    }

    foreach ($culture in $storeCultures) {
        foreach ($entry in @($marketingManifest.storeCampaignOrder.$culture)) {
            if (-not ([string]$entry.status).StartsWith('branded', [StringComparison]::Ordinal)) {
                continue
            }
            $canonicalPath = Join-Path $repositoryRoot ('artifacts/marketing/' + [string]$entry.path)
            if (-not (Test-Path -LiteralPath $canonicalPath -PathType Leaf)) {
                throw "Canonical Store campaign asset is missing: $canonicalPath"
            }
            $relativePath = "packaging/windows-store/screenshots/$culture/marketing/" +
                [IO.Path]::GetFileName([string]$entry.path)
            $hash = (Get-FileHash -LiteralPath $canonicalPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if (-not $reviewedAssets.TryAdd($relativePath, $hash)) {
                throw "Store campaign mirror duplicates a reviewed asset path: $relativePath"
            }
        }
    }

    foreach ($entry in @($marketingManifest.androidWebsiteCampaignOrder)) {
        $canonicalPath = Join-Path $repositoryRoot ('artifacts/marketing/' + [string]$entry.path)
        if (-not (Test-Path -LiteralPath $canonicalPath -PathType Leaf)) {
            throw "Canonical Android campaign asset is missing: $canonicalPath"
        }
        $relativePath = 'packaging/android/marketing/en-US/' +
            [IO.Path]::GetFileName([string]$entry.path)
        $hash = (Get-FileHash -LiteralPath $canonicalPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if (-not $reviewedAssets.TryAdd($relativePath, $hash)) {
            throw "Android campaign mirror duplicates a reviewed asset path: $relativePath"
        }
    }

    foreach ($entry in @($marketingManifest.androidPhoneScreenshotOrder)) {
        $canonicalPath = Join-Path $repositoryRoot ('artifacts/marketing/' + [string]$entry.path)
        if (-not (Test-Path -LiteralPath $canonicalPath -PathType Leaf)) {
            throw "Canonical Android phone screenshot is missing: $canonicalPath"
        }
        $relativePath = 'fastlane/metadata/android/en-US/images/phoneScreenshots/' +
            [IO.Path]::GetFileName([string]$entry.path)
        $hash = (Get-FileHash -LiteralPath $canonicalPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if (-not $reviewedAssets.TryAdd($relativePath, $hash)) {
            throw "Android phone screenshot mirror duplicates a reviewed asset path: $relativePath"
        }
    }

    foreach ($fileName in @('featureGraphic.png', 'icon.png')) {
        $canonicalPath = Join-Path $repositoryRoot "artifacts/marketing/store/android/$fileName"
        if (-not (Test-Path -LiteralPath $canonicalPath -PathType Leaf)) {
            throw "Canonical Android store asset is missing: $canonicalPath"
        }
        $relativePath = "fastlane/metadata/android/en-US/images/$fileName"
        $hash = (Get-FileHash -LiteralPath $canonicalPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if (-not $reviewedAssets.TryAdd($relativePath, $hash)) {
            throw "Android store mirror duplicates a reviewed asset path: $relativePath"
        }
    }

    $mandarinPaths = @(
        '^artifacts/marketing/(?:website/zh-CN/|store/android/(?:zh-CN/|icon\.png$))'
        '^packaging/(?:android/marketing/zh-CN/|windows-store/assets/source/zh-CN-campaign/)'
        '^fastlane/metadata/android/zh-CN/images/'
    ) -join '|'
    foreach ($entry in @($marketingManifest.mandarinMarketing)) {
        foreach ($relativePath in @($entry.path) + @($entry.mirrors)) {
            if ($entry.locale -cne 'zh-CN' -or $relativePath -cnotmatch $mandarinPaths) {
                throw "Unexpected Mandarin marketing asset path: $relativePath"
            }
            if (-not $reviewedAssets.TryAdd($relativePath, [string]$entry.sha256) -and
                $reviewedAssets[$relativePath] -cne $entry.sha256) {
                throw "Mandarin marketing asset does not match the reviewed hash: $relativePath"
            }
        }
    }
}

$trackedVisualAssets = @($trackedFiles | Where-Object {
    $_ -match '\.(?:avif|bmp|gif|heic|ico|jpe?g|mkv|mov|mp4|pdf|png|svg|ttf|webm|webp)$' -and
    (Test-Path -LiteralPath (Join-Path $repositoryRoot $_) -PathType Leaf)
})
foreach ($relativePath in $trackedVisualAssets) {
    if (-not $reviewedAssets.ContainsKey($relativePath)) {
        throw "Tracked visual media lacks a reviewed provenance hash: $relativePath"
    }

    $assetPath = Join-Path $repositoryRoot $relativePath
    $actualHash = (Get-FileHash -LiteralPath $assetPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -cne $reviewedAssets[$relativePath]) {
        throw "Tracked visual media changed without provenance review: $relativePath"
    }
}

foreach ($requiredText in @(
    'LICENSE|LICENCE|COPYING|NOTICE|DISCLAIMER',
    'ReadBoundedAsync(entry, MaximumNoticeBytes'
)) {
    if (-not $iconArchive.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The icon-import archive boundary no longer preserves an upstream notice: $requiredText"
    }
}
foreach ($requiredText in @(
    'MaximumLicenseBytes',
    'licenses/{source.Provider}/',
    'IconImportArchive.ReadBoundedAsync',
    'new ImportedIconNotice('
)) {
    if (-not $iconImporters.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The OTP Harbor icon-pack importer no longer validates and preserves referenced licenses: $requiredText"
    }
}
foreach ($requiredText in @('parsed.Notices', 'File.WriteAllBytesAsync(noticePath')) {
    if (-not $brandService.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The icon-pack service no longer stores an upstream notice: $requiredText"
    }
}
$iconImportImplementation = $brandService + "`n" + $iconArchive + "`n" + $iconImporters
$usesHttpClient = $iconImportImplementation.Contains('HttpClient', [StringComparison]::Ordinal)
$usesWebRequest = $iconImportImplementation.Contains('WebRequest', [StringComparison]::Ordinal)
if ($usesHttpClient -or $usesWebRequest) {
    throw 'The local icon-pack importer must not download or fetch brand assets.'
}
foreach ($requiredText in @(
    'AccountBrandSettingsFileName = "account-brand-settings.json"',
    'SetAccountBrandIdAsync',
    'new AccountBrandOverride(pair.Key, pair.Value)'
)) {
    if (-not $brandService.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The display-only account icon mapping boundary is missing: $requiredText"
    }
}

Write-Output "Third-party brand assets remain user-supplied and local-only; $($trackedVisualAssets.Count) tracked visual-media files match the reviewed provenance ledger."
