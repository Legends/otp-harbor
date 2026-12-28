<#
.SYNOPSIS
Regression-checks the permanent Android identity, version mapping, and release controls.
#>
$ErrorActionPreference = "Stop"
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../../../.."))

function Read-RequiredFile([string]$RelativePath) {
    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Android release file is missing: $RelativePath"
    }
    [IO.File]::ReadAllText($path)
}

$project = Read-RequiredFile "src\ui\OtpHarbor.UI.Avalonia.Android\OtpHarbor.UI.Avalonia.Android.csproj"
$manifest = Read-RequiredFile "src\ui\OtpHarbor.UI.Avalonia.Android\Properties\AndroidManifest.xml"
$installer = Read-RequiredFile "platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1"
$workflow = Read-RequiredFile ".github\workflows\ci.yml"
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-desktop-package.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-validation.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/actions/validate-application/action.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-android-package.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'build/scripts/release/Prepare-DesktopReleaseMetadata.ps1'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1'))
$orchestrator = Read-RequiredFile '.github/workflows/release.yml'
$publisher = Read-RequiredFile 'build/scripts/release/github_release.py'
$androidWorkflow = Read-RequiredFile '.github/workflows/reusable-android-package.yml'
$documentation = Read-RequiredFile "docs\release\ANDROID.md"
$releasePackager = Read-RequiredFile "platforms/android/scripts/release/New-AndroidRelease.ps1"
$nativeLock = Read-RequiredFile 'src/ui/OtpHarbor.UI.Avalonia.Android/packages.nativeaot.lock.json' | ConvertFrom-Json
$nativeCompiler = $nativeLock.dependencies.'net10.0-android36.0'.'Microsoft.DotNet.ILCompiler'
if ($nativeCompiler.type -ne 'Direct' -or $nativeCompiler.resolved -cnotmatch '^10\.0\.[0-9]+$' -or [string]::IsNullOrWhiteSpace($nativeCompiler.contentHash)) {
    throw 'The NativeAOT compiler must be locked with its version and package content hash.'
}
foreach ($nativeControl in @('RestorePackagesWithLockFile', 'packages.nativeaot.lock.json', 'SkipUniversalNativeBinaryCopy')) {
    if (-not $project.Contains($nativeControl, [StringComparison]::Ordinal)) { throw "Missing NativeAOT build control: $nativeControl" }
}
foreach ($nativeControl in @('-UseNativeAot', 'Install-AndroidNativeAotToolchain.ps1', 'NativeAotCompatibilitySmoke', 'Test-AndroidRuntimePayload.ps1')) {
    if (-not $workflow.Contains($nativeControl, [StringComparison]::Ordinal)) { throw "Missing NativeAOT CI control: $nativeControl" }
}
if (-not $releasePackager.Contains('Test-AndroidRuntimePayload.ps1', [StringComparison]::Ordinal)) { throw 'Release APK runtime payloads must be validated before publication.' }
$sdkPolicy = (Read-RequiredFile 'global.json' | ConvertFrom-Json).sdk
if ($sdkPolicy.version -cnotmatch '^10\.0\.[1-9][0-9]{2}$') {
    throw 'The Android release must use the stable .NET 10 SDK pinned in global.json.'
}
if ($null -ne $sdkPolicy.PSObject.Properties['workloadVersion']) {
    throw 'Pin the workload set in Android installation steps; global.json must also support SDK-only security and desktop jobs.'
}
if ([regex]::Matches($workflow, '(?m)^\s*dotnet workload install android --version \$androidToolchain\.workload\s*$').Count -ne 2) {
    throw 'Both Android build and production release jobs must install the workload pinned in build/scripts/common/toolchain.json.'
}
foreach ($buildHelper in @($releasePackager, (Read-RequiredFile 'platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1'))) {
    if (-not $buildHelper.Contains('platforms/android/scripts/validation/Test-AndroidToolchain.ps1', [StringComparison]::Ordinal)) {
        throw 'Local Android release and runtime comparison builds must validate the pinned toolchain.'
    }
}
foreach ($manifestOwner in @($project,
        (Read-RequiredFile 'platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1'),
        (Read-RequiredFile 'platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1'))) {
    if (-not $manifestOwner.Contains('<AndroidManifest>$([MSBuild]::MakeRelative(''$(MSBuildProjectDirectory)''', [StringComparison]::Ordinal)) {
        throw 'Diagnostic Android manifests must be relative to the project directory for the Android SDK.'
    }
}
if ($workflow.Contains('dotnet workload install android --skip-manifest-update', [StringComparison]::Ordinal)) {
    throw 'Android CI must install the pinned workload set instead of reusing runner manifests.'
}
if (-not $project.Contains('<RuntimeIdentifiers Condition="''$(RuntimeIdentifier)'' == ''''">android-arm64;android-x64</RuntimeIdentifiers>', [StringComparison]::Ordinal)) {
    throw 'The Android project must declare both universal APK runtime identifiers.'
}
foreach ($runtimeControl in @('-p:RuntimeIdentifier=', '-p:UseCurrentRuntimeIdentifier=false')) {
    if (-not $releasePackager.Contains($runtimeControl, [StringComparison]::Ordinal)) {
        throw "The Android release is missing an explicit runtime control: $runtimeControl"
    }
}
$fingerprintParserPath = Join-Path $repositoryRoot `
    "platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1"

foreach ($required in @(
    '<AndroidProductionApplicationId>io.github.legends.otpharbor</AndroidProductionApplicationId>',
    '<ApplicationId Condition="''$(Configuration)'' == ''Debug''">$(AndroidProductionApplicationId).debug</ApplicationId>',
    '<AndroidPackageFormats Condition="''$(Configuration)'' == ''Release''">apk</AndroidPackageFormats>',
    "'`$(Configuration)' == 'Debug' and '`$(EnableMarketingCapture)' == ''",
    '<EnableMarketingCapture>false</EnableMarketingCapture>',
    "'`$(Configuration)' == 'Debug' and '`$(EnableMarketingCapture)' == 'true'",
    "'`$(Configuration)' == 'Release' and '`$(EnableMarketingCapture)' == 'true'",
    'EnableMarketingCapture is restricted to the isolated Debug package.')) {
    if (-not $project.Contains($required, [StringComparison]::Ordinal)) {
        throw "The Android project is missing a permanent identity or distribution control: $required"
    }
}
$activity = Read-RequiredFile "src\ui\OtpHarbor.UI.Avalonia.Android\MainActivity.cs"
$mobileMainView = Read-RequiredFile "src\ui\OtpHarbor.UI.Avalonia.Mobile\Views\MainView.axaml.cs"
if (-not $activity.Contains('#if OTP_HARBOR_MARKETING_CAPTURE', [StringComparison]::Ordinal)) {
    throw 'The isolated Debug capture mode is not compile-time restricted.'
}
foreach ($requiredBackNavigationControl in @(
    'BackRequested += MainViewBackRequested',
    'BackRequested -= MainViewBackRequested',
    'CanHandleSystemBack',
    'e.Handled = true',
    'TryHandleBackNavigationAsync()',
    '_backNavigationInProgress')) {
    if (-not $mobileMainView.Contains($requiredBackNavigationControl, [StringComparison]::Ordinal)) {
        throw "Android system-back navigation is missing: $requiredBackNavigationControl"
    }
}
if (-not $manifest.Contains('android:enableOnBackInvokedCallback="true"', [StringComparison]::Ordinal)) {
    throw 'Android predictive-back integration is not enabled in the manifest.'
}
foreach ($obsoleteBackNavigationControl in @(
    'override void OnBackPressed()',
    'RegisterOnBackInvokedCallback(')) {
    if ($activity.Contains($obsoleteBackNavigationControl, [StringComparison]::Ordinal)) {
        throw "MainActivity bypasses Avalonia system-back routing: $obsoleteBackNavigationControl"
    }
}
if (-not $manifest.Contains('android:authorities="${applicationId}.fileprovider"', [StringComparison]::Ordinal) -or
    -not $installer.Contains("`$packageName = 'io.github.legends.otpharbor.debug'", [StringComparison]::Ordinal)) {
    throw "The Android manifest or development installer can collide with the production package."
}
foreach ($requiredInstallerControl in @(
    '[int]$Port',
    '[switch]$ForceBuild',
    '[switch]$CleanBuild',
    '[switch]$FastDeploy',
    '[switch]$Emulator',
    '[switch]$Phone',
    'Get-AndroidRuntimeIdentifier.ps1',
    'ro.product.cpu.abi',
    'Invoke-OtpHarborCachedBuild',
    '-OutputPaths @($apkPath)',
    '-OnOutputsReady',
    'Get-AndroidApkAbis $apkPath',
    '--target:Install',
    '-p:EmbedAssembliesIntoApk=false',
    'NuGetLockFilePath',
    '--runtime',
    '--no-incremental',
    '--target:SignAndroidPackage',
    '& $adbPath connect $TargetDevice',
    'Test-AndroidTcpEndpoint $TargetDevice',
    '_adb-tls-pairing\._tcp',
    'Enter the six-digit code when ADB prompts for the pairing code.',
    '& $adbPath pair $pairingEndpoint',
    'Pairing succeeded, but Android device',
    '& $adbPath -s $device install --no-incremental -r $apkPath',
    'shell am force-stop $packageName')) {
    if (-not $installer.Contains($requiredInstallerControl, [StringComparison]::Ordinal)) {
        throw "The Android development installer is missing a build-reuse or targeted-device control: $requiredInstallerControl"
    }
}

$runtimeIdentifierResolver = Join-Path $repositoryRoot `
    'platforms/android/scripts/development/Get-AndroidRuntimeIdentifier.ps1'
foreach ($case in @(
    @{ Abi = 'arm64-v8a'; RuntimeIdentifier = 'android-arm64' },
    @{ Abi = 'x86_64'; RuntimeIdentifier = 'android-x64' })) {
    $actualRuntimeIdentifier = & $runtimeIdentifierResolver -Abi $case.Abi
    if ($actualRuntimeIdentifier -cne $case.RuntimeIdentifier) {
        throw "Android ABI $($case.Abi) mapped to an unexpected runtime identifier."
    }
}
try {
    & $runtimeIdentifierResolver -Abi 'mips64' 2>$null | Out-Null
    throw 'The Android ABI resolver accepted an unsupported ABI.'
}
catch {
    if ($_.Exception.Message -eq 'The Android ABI resolver accepted an unsupported ABI.') { throw }
}

$versionCases = @(
    @{ Tag = "android-v2.0.0"; Code = 20000099L; Name = "2.0.0" },
    @{ Tag = "android-v2.0.17"; Code = 20001799L; Name = "2.0.17" },
    @{ Tag = "android-v2.1.0"; Code = 20100099L; Name = "2.1.0" })
foreach ($case in $versionCases) {
    $actual = & (Join-Path $repositoryRoot "platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1") `
        -ReleaseTag $case.Tag | ConvertFrom-Json
    if ($actual.applicationId -cne "io.github.legends.otpharbor" -or
        [int64]$actual.versionCode -ne $case.Code -or
        $actual.displayVersion -cne $case.Name) {
        throw "Android version mapping failed for $($case.Tag)."
    }
}

foreach ($invalidTag in @(
    "2.0.0",
    "v2.0.0",
    "android-v2.0",
    "android-v2.0.0-rc1",
    "android-v210.0.0")) {
    try {
        & (Join-Path $repositoryRoot "platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1") `
            -ReleaseTag $invalidTag 2>$null | Out-Null
        throw "Android version mapping accepted invalid tag $invalidTag."
    }
    catch {
        if ($_.Exception.Message -eq "Android version mapping accepted invalid tag $invalidTag.") { throw }
    }
}

$rsa = [Security.Cryptography.RSA]::Create(2048)
try {
    $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=OTP Harbor Android release parser test',
        $rsa,
        [Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $testCertificate = $request.CreateSelfSigned(
        [DateTimeOffset]::UtcNow.AddMinutes(-1),
        [DateTimeOffset]::UtcNow.AddMinutes(5))
    try {
        $expectedFingerprint = $testCertificate.GetCertHashString(
            [Security.Cryptography.HashAlgorithmName]::SHA256).ToUpperInvariant()
        $certificatePem = $testCertificate.ExportCertificatePem()
    }
    finally {
        $testCertificate.Dispose()
    }
}
finally {
    $rsa.Dispose()
}

$verificationOutput = @('Verifies', $certificatePem)
$actualFingerprint = & $fingerprintParserPath -VerificationOutput $verificationOutput
if ($actualFingerprint -cne $expectedFingerprint) {
    throw 'The Android signing-certificate fingerprint parser changed the certificate digest.'
}
try {
    & $fingerprintParserPath -VerificationOutput @(
        $certificatePem,
        $certificatePem) |
        Out-Null
    throw 'The Android signing-certificate fingerprint parser accepted multiple signers.'
}
catch {
    if ($_.Exception.Message -eq
        'The Android signing-certificate fingerprint parser accepted multiple signers.') { throw }
}
try {
    & $fingerprintParserPath -VerificationOutput @(
        'Verifies',
        'Signer #1 certificate SHA-256 digest: FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF') |
        Out-Null
    throw 'The Android signing-certificate fingerprint parser accepted digest text without a certificate.'
}
catch {
    if ($_.Exception.Message -eq
        'The Android signing-certificate fingerprint parser accepted digest text without a certificate.') { throw }
}
if (-not $releasePackager.Contains('verify --verbose --print-certs-pem', [StringComparison]::Ordinal) -or
    -not $releasePackager.Contains('2>&1', [StringComparison]::Ordinal) -or
    -not $releasePackager.Contains('Get-AndroidSigningCertificateFingerprint.ps1', [StringComparison]::Ordinal)) {
    throw 'The Android release packager does not verify and parse the apksigner PEM certificate.'
}

foreach ($required in @(
    "android-build-test:",
    "package-android-release:",
    'java-version: ${{ steps.android-toolchain.outputs.java }}',
    "environment: android-release",
    "ANDROID_SIGNING_KEYSTORE_BASE64",
    "ANDROID_SIGNING_CERTIFICATE_SHA256",
    'name: android-release-${{ inputs.source_sha }}',
    "android-release.json",
    "New-AndroidRelease.ps1")) {
    if (-not $workflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "The release workflow is missing an Android control: $required"
    }
}
foreach ($required in @(
    "io.github.legends.otpharbor",
    "Android developer verification",
    "same app-signing key",
    "android-v<major>.<minor>.<patch>")) {
    if (-not $documentation.Contains($required, [StringComparison]::OrdinalIgnoreCase)) {
        throw "The Android release guide is missing required guidance: $required"
    }
}

foreach ($job in @('unix-file-security', 'avalonia-ui-smoke', 'm3-package-probe')) {
    $body = [regex]::Match($workflow, "(?ms)^  ${job}:\r?\n(?<body>.*?)(?=^  [a-z][a-z0-9-]*:|\z)").Groups['body'].Value
    if (-not ($body -match "(?m)^    if: .*inputs\.release_scope != 'mobile'")) {
        throw "Android-only releases must skip desktop validation job $job."
    }
}
foreach ($family in @('desktop', 'android')) {
    $publication = [regex]::Match($orchestrator, "(?ms)^  publish_${family}:\r?\n(?<body>.*?)(?=^  [a-z][a-z0-9_-]*:|\z)").Groups['body'].Value
    if (-not $publication.Contains('needs: [plan, candidate]', [StringComparison]::Ordinal) -or
        -not $publication.Contains('uses: ./.github/workflows/reusable-promote.yml', [StringComparison]::Ordinal) -or
        -not $publication.Contains("family: $family", [StringComparison]::Ordinal) -or
        -not $publication.Contains("inputs.mode != 'validate'", [StringComparison]::Ordinal)) {
        throw 'Independent desktop and Android promotion must depend on the mandatory candidate gate.'
    }
}
if (-not $androidWorkflow.Contains("github.ref == 'refs/heads/master' && inputs.mode != 'validate'", [StringComparison]::Ordinal) -or
    -not $androidWorkflow.Contains('Test-ReleaseEnvironment.ps1', [StringComparison]::Ordinal)) {
    throw 'Production Android signing must require trusted source and live environment policy.'
}
if (-not $publisher.Contains('make_latest = "false"', [StringComparison]::Ordinal) -or
    -not $publisher.Contains('if family == "desktop":', [StringComparison]::Ordinal)) {
    throw 'Android promotion must preserve independent non-latest release discovery.'
}

Write-Output "Android identity, versioning, and release packaging controls are valid."
