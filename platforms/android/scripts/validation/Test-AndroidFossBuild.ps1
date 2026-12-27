<#
.SYNOPSIS
Validates deterministic and FOSS-oriented Android build inputs.

.DESCRIPTION
Checks the pinned .NET SDK, Android NuGet lock graph, configured package source, known proprietary
dependency families, CI locked-restore controls, and the explicit F-Droid readiness disclosure.
This is a repository guardrail, not a substitute for F-Droid's scanner or review.
#>
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))

function Read-RequiredFile([string]$RelativePath) {
    $path = Join-Path $repositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Android FOSS build file is missing: $RelativePath"
    }
    [IO.File]::ReadAllText($path)
}

$sdkConfiguration = Read-RequiredFile 'global.json' | ConvertFrom-Json
if ($sdkConfiguration.sdk.version -cnotmatch '^10\.0\.[1-9][0-9]{2}$' -or
    $sdkConfiguration.sdk.rollForward -cne 'disable' -or
    $sdkConfiguration.sdk.allowPrerelease -ne $false) {
    throw 'global.json must pin a stable .NET 10 SDK with roll-forward disabled.'
}

$nugetConfiguration = [xml](Read-RequiredFile 'NuGet.config')
$packageSources = @($nugetConfiguration.configuration.packageSources.add)
if ($null -eq $nugetConfiguration.configuration.packageSources.clear -or
    $packageSources.Count -ne 1 -or
    [string]$packageSources[0].key -cne 'nuget.org' -or
    [string]$packageSources[0].value -cne 'https://api.nuget.org/v3/index.json') {
    throw 'NuGet.config must clear inherited sources and allow only the canonical nuget.org feed.'
}

$lockFiles = @(
    'src\shared\OtpHarbor.Core\packages.lock.json',
    'src\shared\OtpHarbor.Localization\packages.lock.json',
    'src\shared\OtpHarbor.DAL\packages.lock.json',
    'src\shared\OtpHarbor.Infrastructure\packages.lock.json',
    'src\platforms\OtpHarbor.Platform.Android\packages.lock.json',
    'src\ui\OtpHarbor.UI.Avalonia.Shared\packages.lock.json',
    'src\ui\OtpHarbor.UI.Avalonia.Mobile\packages.lock.json',
    'src\ui\OtpHarbor.UI.Avalonia.Android\packages.lock.json',
    'src\ui\OtpHarbor.UI.Avalonia.Android\packages.nativeaot.lock.json')
$expectedLockTargets = [ordered]@{
    'src\shared\OtpHarbor.Core\packages.lock.json' = @('net10.0')
    'src\shared\OtpHarbor.Localization\packages.lock.json' = @('net10.0')
    'src\shared\OtpHarbor.DAL\packages.lock.json' = @('net10.0')
    'src\shared\OtpHarbor.Infrastructure\packages.lock.json' = @('net10.0')
    'src\platforms\OtpHarbor.Platform.Android\packages.lock.json' = @('net10.0-android36.0')
    'src\ui\OtpHarbor.UI.Avalonia.Shared\packages.lock.json' = @('net10.0')
    'src\ui\OtpHarbor.UI.Avalonia.Mobile\packages.lock.json' = @('net10.0')
    'src\ui\OtpHarbor.UI.Avalonia.Android\packages.lock.json' = @(
        'net10.0-android36.0',
        'net10.0-android36.0/android-arm64',
        'net10.0-android36.0/android-x64')
    'src\ui\OtpHarbor.UI.Avalonia.Android\packages.nativeaot.lock.json' = @(
        'net10.0-android36.0',
        'net10.0-android36.0/android-arm64',
        'net10.0-android36.0/android-x64')
}
$packageIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

foreach ($lockFile in $lockFiles) {
    $lock = Read-RequiredFile $lockFile | ConvertFrom-Json -AsHashtable
    if ([int]$lock.version -notin @(1, 2) -or $lock.dependencies.Count -eq 0) {
        throw "Android dependency lock file is empty or unsupported: $lockFile"
    }

    $actualTargets = @($lock.dependencies.Keys | Sort-Object)
    $expectedTargets = @($expectedLockTargets[$lockFile] | Sort-Object)
    if ([string]::Join('|', $actualTargets) -cne [string]::Join('|', $expectedTargets)) {
        throw "Android dependency lock file has stale or incomplete runtime targets: $lockFile. Expected '$([string]::Join(', ', $expectedTargets))'; found '$([string]::Join(', ', $actualTargets))'."
    }

    foreach ($framework in $lock.dependencies.Values) {
        foreach ($dependency in $framework.GetEnumerator()) {
            $details = $dependency.Value
            if ([string]$details.type -eq 'Project') { continue }
            if ([string]::IsNullOrWhiteSpace([string]$details.resolved) -or
                [string]::IsNullOrWhiteSpace([string]$details.contentHash)) {
                throw "Locked package '$($dependency.Key)' in '$lockFile' lacks a version or content hash."
            }
            $null = $packageIds.Add([string]$dependency.Key)
        }
    }
}

foreach ($localRidBuildScript in @(
    'platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1',
    'platforms/windows/scripts/development/Publish-And-Run-AvaloniaWindows.ps1')) {
    $localRidBuild = Read-RequiredFile $localRidBuildScript
    foreach ($requiredLockIsolationControl in @(
        'NuGetLockFilePath',
        '$(MSBuildProjectDirectory)/obj/otp-harbor-local-runtime.lock.json')) {
        if (-not $localRidBuild.Contains($requiredLockIsolationControl, [StringComparison]::Ordinal)) {
            throw "RID-specific local build can rewrite canonical dependency locks: $localRidBuildScript"
        }
    }
}

$prohibitedPackagePatterns = @(
    '^Xamarin\.GooglePlayServices(?:\.|$)',
    '^Xamarin\.Firebase(?:\.|$)',
    '^Google\.Android\.Play(?:\.|$)',
    '^Microsoft\.AppCenter(?:\.|$)',
    '^Sentry(?:\.|$)',
    '^Xamarin\.Facebook(?:\.|$)',
    '^Adjust(?:\.|$)',
    '^AppsFlyer(?:\.|$)',
    '^Branch\.Xamarin(?:\.|$)')
foreach ($packageId in $packageIds) {
    foreach ($pattern in $prohibitedPackagePatterns) {
        if ($packageId -match $pattern) {
            throw "Android dependency graph contains prohibited package '$packageId'."
        }
    }
}

$workflow = Read-RequiredFile '.github\workflows\ci.yml'
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-desktop-package.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-validation.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/actions/validate-application/action.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot '.github/workflows/reusable-android-package.yml'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'build/scripts/release/Prepare-DesktopReleaseMetadata.ps1'))
$workflow += [IO.File]::ReadAllText((Join-Path $repositoryRoot 'platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1'))
foreach ($required in @(
    'global-json-file: global.json',
    'dotnet restore OtpHarbor.Android.sln --locked-mode',
    'dotnet restore src/ui/OtpHarbor.UI.Avalonia.Android/OtpHarbor.UI.Avalonia.Android.csproj --locked-mode',
    'dotnet workload install android --version $androidToolchain.workload',
    './platforms/android/scripts/validation/Test-AndroidToolchain.ps1',
    './platforms/android/scripts/validation/Test-AndroidFossBuild.ps1',
    './platforms/android/scripts/validation/Test-AndroidApkPayloadComparison.ps1',
    './platforms/android/scripts/validation/Test-AndroidDistributionChannels.ps1',
    './platforms/android/scripts/validation/Test-AndroidDependencyLicenses.ps1')) {
    if (-not $workflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "Android workflow is missing deterministic build control: $required"
    }
}

$readiness = Read-RequiredFile 'docs\android\FDROID_READINESS.md'
foreach ($required in @(
    'not currently available from the official F-Droid repository',
    'F-Droid build-server-compatible toolchain',
    'Reproducible APK evidence',
    'dotnet restore OtpHarbor.Android.sln --locked-mode')) {
    if (-not $readiness.Contains($required, [StringComparison]::OrdinalIgnoreCase)) {
        throw "F-Droid readiness documentation is missing required disclosure: $required"
    }
}

Write-Output "Android FOSS build inputs are locked across $($lockFiles.Count) project/variant lock files and $($packageIds.Count) packages."
