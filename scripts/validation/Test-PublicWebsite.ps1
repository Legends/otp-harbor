<#
.SYNOPSIS
Validates the public website, SEO metadata, and deployment assets.

.DESCRIPTION
Checks the canonical page, verification tags, structured data, social metadata, release messaging, robots and sitemap files, required screenshots/icons, and social-preview size so incomplete website changes fail CI.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path

function Read-RequiredFile {
    param([Parameter(Mandatory)][string]$RelativePath)

    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required website file is missing: $RelativePath"
    }
    return [IO.File]::ReadAllText($path)
}

$index = Read-RequiredFile 'site/index.html'
$compactIndex = [Text.RegularExpressions.Regex]::Replace($index, '\s+', ' ')
$androidIndex = Read-RequiredFile 'site/android/index.html'
$compactAndroidIndex = [Text.RegularExpressions.Regex]::Replace($androidIndex, '\s+', ' ')
$androidGuide = Read-RequiredFile 'site/android/guide/index.html'
$compactAndroidGuide = [Text.RegularExpressions.Regex]::Replace($androidGuide, '\s+', ' ')
$styles = Read-RequiredFile 'site/styles.css'
$galleryScript = Read-RequiredFile 'site/gallery.js'
$galleryRuntime = Read-RequiredFile 'site/gallery-runtime.js'
$robots = Read-RequiredFile 'site/robots.txt'
$sitemap = Read-RequiredFile 'site/sitemap.xml'
$pagesWorkflow = Read-RequiredFile '.github/workflows/pages.yml'
$releaseRefreshWorkflow = Read-RequiredFile '.github/workflows/readme-releases.yml'
$storeVersion = (Read-RequiredFile 'platforms/windows/distribution/microsoft-store/metadata/public-version.json' | ConvertFrom-Json).packageVersion
$indexNowVerificationValue = '1b6f7ab9795743588fa8e24157ad1541'
$indexNowVerificationFile = Read-RequiredFile "site/$indexNowVerificationValue.txt"
Read-RequiredFile 'src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png' | Out-Null

$androidCampaignFiles = @(
    '01-dark-account-list.png',
    '02-dark-settings.png',
    '03-dark-qr-scanning.png',
    '04-dark-backup-restore.png',
    '05-light-account-list.png',
    '06-light-settings.png',
    '07-light-qr-scanning.png',
    '08-light-backup-restore.png'
)
foreach ($file in $androidCampaignFiles) {
    Read-RequiredFile "packaging/android/marketing/en-US/$file" | Out-Null
    if (-not $compactAndroidIndex.Contains("../assets/android/$file", [StringComparison]::Ordinal)) {
        throw "The Android product page does not reference campaign asset $file."
    }
}
if (-not $pagesWorkflow.Contains('cp packaging/android/marketing/en-US/*.png artifacts/website/assets/android/', [StringComparison]::Ordinal)) {
    throw 'The Android campaign assets are not included in the Pages artifact.'
}
if (-not $compactIndex.Contains('id="showcase"', [StringComparison]::Ordinal) -or
    -not $compactIndex.Contains('id="showcase-dialog"', [StringComparison]::Ordinal) -or
    -not $compactIndex.Contains('src="gallery-runtime.js?v=5"', [StringComparison]::Ordinal) -or
    -not $compactAndroidIndex.Contains('src="../gallery-runtime.js?v=5"', [StringComparison]::Ordinal) -or
    -not $galleryScript.Contains("platform: 'desktop'", [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('cp -R artifacts/marketing/website/optimized/. artifacts/website/assets/marketing/', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('Prepare-PublicGallery.py --output artifacts/website', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('approved for website publication', [StringComparison]::Ordinal)) {
    throw 'The shared preview gallery and publication gate must be wired into both product pages.'
}
if (-not $compactIndex.Contains('id="showcase-platform-label">Platform</span>', [StringComparison]::Ordinal) -or
    -not $compactIndex.Contains('id="showcase-theme-label">Theme</span>', [StringComparison]::Ordinal) -or
    -not $compactIndex.Contains('data-gallery-platform="desktop" aria-pressed="true"', [StringComparison]::Ordinal) -or
    -not $compactIndex.Contains('data-gallery-theme-control hidden', [StringComparison]::Ordinal)) {
    throw 'Gallery controls must be labeled and start with the Desktop campaign selected.'
}
foreach ($feature in @('requestIdleCallback', "window.addEventListener('load'", 'image.decode()',
    "image.loading = 'lazy'", "record.status === 'ready'", "connection?.saveData", 'document.hidden',
    'grid.replaceChildren(...group.cards)', 'item.preview', 'item.full', 'token !== revision')) {
    if (-not $galleryRuntime.Contains($feature, [StringComparison]::Ordinal)) {
        throw "The shared gallery is missing required loading behavior: $feature"
    }
}
if ($galleryRuntime -match 'hero\.src\s*=') {
    throw 'Hero selection must happen before navigation, rather than triggering a second download.'
}
Read-RequiredFile 'scripts/validation/test_gallery_browser.py' | Out-Null

$preferredImageRelativePath = 'artifacts/marketing/store/windows/promotional/en-US/01-light-dark.png'
$preferredImageUrl = 'https://legends.github.io/otp-harbor/assets/otp-harbor-totp-authenticator-windows.png'
$preferredImagePath = Join-Path $repositoryRoot $preferredImageRelativePath
if (-not (Test-Path -LiteralPath $preferredImagePath -PathType Leaf)) {
    throw 'The preferred search-preview image is missing.'
}
$preferredImageBytes = [IO.File]::ReadAllBytes($preferredImagePath)
if ($preferredImageBytes.Length -lt 24 -or
    [Convert]::ToHexString($preferredImageBytes[0..7]) -cne '89504E470D0A1A0A') {
    throw 'The preferred search-preview image is not a valid PNG.'
}
$preferredImageWidth = [BitConverter]::ToInt32(
    [byte[]]($preferredImageBytes[19], $preferredImageBytes[18], $preferredImageBytes[17], $preferredImageBytes[16]), 0)
$preferredImageHeight = [BitConverter]::ToInt32(
    [byte[]]($preferredImageBytes[23], $preferredImageBytes[22], $preferredImageBytes[21], $preferredImageBytes[20]), 0)
if ($preferredImageWidth -ne 1672 -or $preferredImageHeight -ne 941) {
    throw "The preferred search-preview image must match the Windows Store artwork at 1672x941; found ${preferredImageWidth}x${preferredImageHeight}."
}

foreach ($requiredText in @(
    '<title>OTP Harbor — Open-Source TOTP & 2FA Authenticator</title>',
    '<meta name="google-site-verification" content="I36j8PWZYmhKsRKKNVM-fmcGW7wXbJ10fmbOe_4Az0U">',
    '<meta name="msvalidate.01" content="EAC868BC10B59CB9E6BFF0CE79DEEBAC">',
    '<link rel="canonical" href="https://legends.github.io/otp-harbor/">',
    '<meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1">',
    "<meta property=`"og:image`" content=`"$preferredImageUrl`">",
    "<meta name=`"twitter:image`" content=`"$preferredImageUrl`">",
    'type="application/ld+json"',
    '"@type": "WebSite"',
    '"@type": "WebPage"',
    '"@type": "ImageObject"',
    '"primaryImageOfPage"',
    '"@type": "SoftwareApplication"',
    '"@type": "Offer"',
    'https://spdx.org/licenses/GPL-3.0-only.html',
    'GPLv3 permits use, modification, commercial redistribution, and forks',
    'https://apps.microsoft.com/detail/9P31KH5L924P',
    'Get it from Microsoft Store',
    'class="store-symbol"',
    "OTP Harbor package <span data-release-channel=`"store`">$storeVersion</span> is publicly available from Microsoft Store, the primary Windows channel.",
    'is the stable desktop GitHub release for Linux and source archives.',
    'is the current APK version; Android updates use dedicated GitHub releases.',
    'Help test OTP Harbor v3 on Windows, Linux and Android',
    'Test only with synthetic accounts',
    'Right-click an existing desktop account to edit it, show its QR code or delete it after confirmation.',
    'Settings &gt; Import / Export'
)) {
    if (-not $compactIndex.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The public website is missing required content: $requiredText"
    }
}

foreach ($releaseStampControl in @(
    'Stamp independent public release versions',
    'Update-ReadmeReleases.py --website artifacts/website/index.html',
    'platforms/windows/distribution/microsoft-store/metadata/public-version.json',
    '--paginate --slurp'
)) {
    if (-not $pagesWorkflow.Contains($releaseStampControl, [StringComparison]::Ordinal)) {
        throw "The Pages workflow is missing automatic release-version stamping: $releaseStampControl"
    }
}

foreach ($channel in @('store', 'desktop', 'android')) {
    $versionPattern = if ($channel -eq 'store') { '\d+(?:\.\d+){3}' } else { '\d+(?:\.\d+){2}' }
    if ([regex]::Matches($index, "<span data-release-channel=`"$channel`">$versionPattern</span>").Count -ne 1) {
        throw "Expected one valid public website version for the $channel channel."
    }
}
if (-not $releaseRefreshWorkflow.Contains('Update-ReadmeReleases.py --website site/index.html') -or
    -not $releaseRefreshWorkflow.Contains('gh workflow run pages.yml')) {
    throw 'The release metadata refresh must update and deploy the public website.'
}

$structuredDataMatch = [Text.RegularExpressions.Regex]::Match(
    $index,
    '<script type="application/ld\+json">\s*(?<json>.*?)\s*</script>',
    [Text.RegularExpressions.RegexOptions]::Singleline,
    [TimeSpan]::FromSeconds(2))
if (-not $structuredDataMatch.Success) {
    throw 'The website does not contain parseable JSON-LD structured data.'
}
$structuredData = $structuredDataMatch.Groups['json'].Value | ConvertFrom-Json
$structuredTypes = @($structuredData.'@graph' | ForEach-Object { $_.'@type' })
foreach ($requiredType in @('WebSite', 'WebPage', 'ImageObject', 'SoftwareApplication')) {
    if ($requiredType -notin $structuredTypes) {
        throw "The website JSON-LD graph is missing $requiredType."
    }
}

if ($index -match 'aggregateRating|reviewCount|downloadCount|google-analytics|googletagmanager') {
    throw 'The website must not publish unverified popularity signals or analytics.'
}
if (-not $styles.Contains('prefers-reduced-motion', [StringComparison]::Ordinal)) {
    throw 'The website is missing its reduced-motion accessibility rule.'
}
if (-not $robots.Contains('Sitemap: https://legends.github.io/otp-harbor/sitemap.xml', [StringComparison]::Ordinal) -or
    -not $sitemap.Contains('<loc>https://legends.github.io/otp-harbor/</loc>', [StringComparison]::Ordinal) -or
    -not $sitemap.Contains('xmlns:image="http://www.google.com/schemas/sitemap-image/1.1"', [StringComparison]::Ordinal) -or
    -not $sitemap.Contains("<image:loc>$preferredImageUrl</image:loc>", [StringComparison]::Ordinal)) {
    throw 'The website crawl metadata does not use the canonical Pages URL.'
}

if ($compactIndex.Contains('class="search-preview-image"', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains("cp $preferredImageRelativePath artifacts/website/assets/otp-harbor-totp-authenticator-windows.png", [StringComparison]::Ordinal)) {
    throw 'The former Windows campaign image must not duplicate the v3 hero on the page.'
}

foreach ($requiredText in @(
    '<title>OTP Harbor for Android — Local TOTP Authenticator</title>',
    '<link rel="canonical" href="https://legends.github.io/otp-harbor/android/">',
    '"MobileApplication"',
    'Android 9 and newer',
    'io.github.legends.otpharbor',
    'Authentic Android experience',
    'Explore desktop editions')) {
    if (-not $compactAndroidIndex.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The Android product page is missing required content: $requiredText"
    }
}
if (-not $compactIndex.Contains('href="android/"', [StringComparison]::Ordinal) -or
    -not $sitemap.Contains('<loc>https://legends.github.io/otp-harbor/android/</loc>', [StringComparison]::Ordinal) -or
    -not $sitemap.Contains('<loc>https://legends.github.io/otp-harbor/android/guide/</loc>', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('cp site/android/index.html site/android/gallery.js artifacts/website/android/', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('cp site/android/guide/index.html artifacts/website/android/guide/index.html', [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains('urlList = @($siteUrl, $androidUrl, $androidGuideUrl)', [StringComparison]::Ordinal)) {
    throw 'The Android product page is not cross-linked, deployable, and discoverable.'
}

foreach ($requiredText in @(
    '<title>OTP Harbor Android Guide — Accounts, QR and Security</title>',
    '<link rel="canonical" href="https://legends.github.io/otp-harbor/android/guide/">',
    'Swipe right',
    'Swipe left',
    'Show QR',
    'Google Authenticator',
    'deactivate app lock')) {
    if (-not $compactAndroidGuide.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The Android user guide is missing required content: $requiredText"
    }
}
if (-not $compactAndroidIndex.Contains('href="guide/"', [StringComparison]::Ordinal)) {
    throw 'The Android product page does not link to its user guide.'
}

if ($indexNowVerificationFile.Trim() -cne $indexNowVerificationValue -or
    -not $pagesWorkflow.Contains("cp site/$indexNowVerificationValue.txt artifacts/website/", [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains("https://www.bing.com/indexnow", [StringComparison]::Ordinal) -or
    -not $pagesWorkflow.Contains("https://www.googleapis.com/webmasters/v3/sites/", [StringComparison]::Ordinal)) {
    throw 'The website search-engine notification configuration is incomplete.'
}

Write-Output 'Public website content, trust disclosure, and crawl metadata are present.'
