<!-- TOC-START (DO NOT REMOVE OR CHANGE COMMENT!) -->
**Table of Contents**
- [PowerShell script catalog](#powershell-script-catalog)
  - [Platforms](#platforms)
  - [WSL](#wsl)
  - [Android](#android)
    - [Capture-Android.ps1](#capture-androidps1)
    - [Sync-AndroidSubmissionAssets.ps1](#sync-androidsubmissionassetsps1)
    - [Get-AndroidReleaseVersion.ps1](#get-androidreleaseversionps1)
    - [Get-AndroidSigningCertificateFingerprint.ps1](#get-androidsigningcertificatefingerprintps1)
    - [Initialize-FDroidRepositorySigning.ps1](#initialize-fdroidrepositorysigningps1)
    - [New-AndroidRelease.ps1](#new-androidreleaseps1)
    - [Set-FDroidRepositorySecrets.ps1](#set-fdroidrepositorysecretsps1)
    - [Test-AndroidRuntimePayload.ps1](#test-androidruntimepayloadps1)
    - [Prepare-AndroidReleaseMetadata.ps1](#prepare-androidreleasemetadataps1)
    - [Install-AndroidNativeAotPhone.ps1](#install-androidnativeaotphoneps1)
    - [Test-AndroidNativeAotPhone.ps1](#test-androidnativeaotphoneps1)
    - [Build-AndroidAotExperiment.ps1](#build-androidaotexperimentps1)
    - [Clear-AndroidDevelopmentAccounts.ps1](#clear-androiddevelopmentaccountsps1)
    - [Copy-AuthenticatorImportTestKitToAndroid.ps1](#copy-authenticatorimporttestkittoandroidps1)
    - [Copy-FileToAndroidDownloads.ps1](#copy-filetoandroiddownloadsps1)
    - [Copy-MixedAccountConflictScenarioToAndroid.ps1](#copy-mixedaccountconflictscenariotoandroidps1)
    - [Copy-V3ReleasePhysicalTestKitToAndroid.ps1](#copy-v3releasephysicaltestkittoandroidps1)
    - [Copy-DesktopBackupToAndroid.ps1](#copy-desktop_backup-to-android-downloads_folderps1)
    - [Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1](#fill-androiddevelopmentaccountsfromdesktopsnapshotps1)
    - [Get-AndroidRuntimeIdentifier.ps1](#get-androidruntimeidentifierps1)
    - [Install-AndroidDevelopmentBuild.ps1](#install-androiddevelopmentbuildps1)
    - [Install-AndroidNativeAotToolchain.ps1](#install-androidnativeaottoolchainps1)
    - [Install-AndroidReleasePhone.ps1](#install-androidreleasephoneps1)
    - [Move-EmulatorToScreenCenter.ps1](#move-emulatortoscreencenterps1)
    - [Test-AndroidAppLaunch.ps1](#test-androidapplaunchps1)
    - [Test-AndroidReleaseInstaller.ps1](#test-androidreleaseinstallerps1)
    - [Compare-AndroidApkPayload.ps1](#compare-androidapkpayloadps1)
    - [Test-AndroidApkPayloadComparison.ps1](#test-androidapkpayloadcomparisonps1)
    - [Test-AndroidDependencyLicenses.ps1](#test-androiddependencylicensesps1)
    - [Test-AndroidDistributionChannels.ps1](#test-androiddistributionchannelsps1)
    - [Test-AndroidFossBuild.ps1](#test-androidfossbuildps1)
    - [Test-AndroidMarketingAssets.ps1](#test-androidmarketingassetsps1)
    - [Test-AndroidReleasePackaging.ps1](#test-androidreleasepackagingps1)
    - [Test-AndroidRuntimePayload.ps1](#test-androidruntimepayloadps1)
    - [Test-AndroidToolchain.ps1](#test-androidtoolchainps1)
    - [Test-FDroidRepositorySigning.ps1](#test-fdroidrepositorysigningps1)
  - [Linux](#linux)
    - [Package-AvaloniaLinux.ps1](#package-avalonialinuxps1)
    - [Install-OtpHarborDeb.ps1](#install-otpharbordebps1)
  - [Windows](#windows)
    - [Capture-WindowsStoreScreenshot.ps1](#capture-windowsstorescreenshotps1)
    - [New-WindowsStoreMarketingAssets.ps1](#new-windowsstoremarketingassetsps1)
    - [Start-WindowsDevelopmentBuild.ps1](#publish-and-run-avaloniawindowsps1)
    - [Capture-Desktop.ps1](#capture-desktopps1)
    - [Refresh-DesktopMarketing.ps1](#refresh-desktopmarketingps1)
    - [Sync-WindowsStoreSubmissionAssets.ps1](#sync-windowsstoresubmissionassetsps1)
    - [Apply-SignPathSignedPayload.ps1](#apply-signpathsignedpayloadps1)
    - [Get-MicrosoftStoreVersion.ps1](#get-microsoftstoreversionps1)
    - [New-CurrentSourceMicrosoftStoreMsix.ps1](#new-currentsourcemicrosoftstoremsixps1)
    - [New-MicrosoftStoreMsix.ps1](#new-microsoftstoremsixps1)
    - [New-WindowsMsi.ps1](#new-windowsmsips1)
    - [New-WindowsSetup.ps1](#new-windowssetupps1)
    - [Restore-StoreSubmissionState.ps1](#restore-storesubmissionstateps1)
    - [Save-StoreReleaseArtifact.ps1](#save-storereleaseartifactps1)
    - [Set-PublicMicrosoftStoreVersion.ps1](#set-publicmicrosoftstoreversionps1)
    - [Clear-DesktopDevelopmentAccounts.ps1](#clear-desktopdevelopmentaccountsps1)
    - [DevelopmentAccountSnapshot.Common.ps1](#developmentaccountsnapshotcommonps1)
    - [Fill-DesktopDevelopmentAccountsFromSnapshot.ps1](#fill-desktopdevelopmentaccountsfromsnapshotps1)
    - [Generate-BrandAccountFixture.ps1](#generate-brandaccountfixtureps1)
    - [Generate-ProminentPlatformAccountFixture.ps1](#generate-prominentplatformaccountfixtureps1)
    - [Get-LatestIconPackCompatibilityAssets.ps1](#get-latesticonpackcompatibilityassetsps1)
    - [Invoke-StoreUpgradeTest.ps1](#invoke-storeupgradetestps1)
    - [Invoke-SyntheticV2UpgradeTest.ps1](#invoke-syntheticv2upgradetestps1)
    - [Prepare-StoreUpgradeTestKit.ps1](#prepare-storeupgradetestkitps1)
    - [Prepare-V3ReleasePhysicalTestKit.ps1](#prepare-v3releasephysicaltestkitps1)
    - [Start-OnboardingPreview.ps1](#start-onboardingpreviewps1)
    - [StoreUpgrade.Preflight.ps1](#storeupgradepreflightps1)
    - [StoreUpgrade.Testing.ps1](#storeupgradetestingps1)
    - [Test-StoreUpgradeTestKit.ps1](#test-storeupgradetestkitps1)
    - [Test-MicrosoftStorePackaging.ps1](#test-microsoftstorepackagingps1)
    - [Test-SignPathFoundationReadiness.ps1](#test-signpathfoundationreadinessps1)
    - [Test-StoreReleaseArtifact.ps1](#test-storereleaseartifactps1)
    - [Test-WindowsMsiPackaging.ps1](#test-windowsmsipackagingps1)
  - [Windows → Linux](#windows-→-linux)
    - [Copy-IconPackToLinuxVm.ps1](#copy-iconpack-to-avalonialinuxvmps1)
    - [Copy-FileToUbuntu.ps1](#copyfiletoubuntups1)
    - [Ensure-UbuntuHyperVNetwork.ps1](#ensure-ubuntuhypervnetworkps1)
    - [Install-OtpHarborFlatpakOnUbuntuVm.ps1](#install-otpharborflatpakonubuntuvmps1)
    - [Invoke-HyperVCamera.ps1](#invoke-hypervcameraps1)
    - [New-OtpHarborLocalFlatpak.ps1](#new-otpharborlocalflatpakps1)
    - [Start-DeployedAvaloniaLinuxVm.ps1](#start-deployedavalonialinuxvmps1)
    - [Start-LinuxVmDevelopmentBuild.ps1](#sync-restore-run-avalonialinuxvmps1)
    - [Test-LinuxVmSourceArchive.ps1](#test-linuxvmsourcearchiveps1)
  - [macOS](#macos)
    - [Package-AvaloniaMacOS.ps1](#package-avaloniamacosps1)
  - [Shared](#shared)
    - [Start-OTP-Harbor.ps1](#start-otp-harborps1)
    - [Get-PowerShellScriptCatalog.ps1](#get-powershellscriptcatalogps1)
    - [Generate-AdditionalLanguageFlags.ps1](#generate-additionallanguageflagsps1)
    - [Generate-AppIcon.ps1](#generate-appiconps1)
    - [Create-RequestedComposites.ps1](#create-requestedcompositesps1)
    - [Generate-MarketingAssets.ps1](#generate-marketingassetsps1)
    - [Import-MarketingCapture.ps1](#import-marketingcaptureps1)
    - [Prepare-DemoData.ps1](#prepare-demodataps1)
    - [Publish-LocalPreview.ps1](#publish-localpreviewps1)
    - [Validate-MarketingAssets.ps1](#validate-marketingassetsps1)
    - [Generate-AvaloniaAppcast.ps1](#generate-avaloniaappcastps1)
    - [Get-NetSparkleBridgeFeed.ps1](#get-netsparklebridgefeedps1)
    - [Get-NetSparkleReleasePolicy.ps1](#get-netsparklereleasepolicyps1)
    - [New-ReleaseArtifactManifest.ps1](#new-releaseartifactmanifestps1)
    - [New-ReleaseCandidate.ps1](#new-releasecandidateps1)
    - [Prepare-AvaloniaReleasePayload.ps1](#prepare-avaloniareleasepayloadps1)
    - [Prepare-DesktopReleaseMetadata.ps1](#prepare-desktopreleasemetadataps1)
    - [Resolve-ReleasePlan.ps1](#resolve-releaseplanps1)
    - [Select-PublishedUpdateFeed.ps1](#select-publishedupdatefeedps1)
    - [Set-PackageUpdatePolicy.ps1](#set-packageupdatepolicyps1)
    - [Test-AvaloniaAppcast.ps1](#test-avaloniaappcastps1)
    - [Test-CandidateOrigin.ps1](#test-candidateoriginps1)
    - [Test-Ed25519Signature.ps1](#test-ed25519signatureps1)
    - [Test-NetSparkleCustody.ps1](#test-netsparklecustodyps1)
    - [Test-NetSparkleDesktopBundle.ps1](#test-netsparkledesktopbundleps1)
    - [Test-ProductionCandidate.ps1](#test-productioncandidateps1)
    - [Test-ReleaseArtifactManifest.ps1](#test-releaseartifactmanifestps1)
    - [Test-ReleaseEnvironment.ps1](#test-releaseenvironmentps1)
    - [Test-ReleaseGate.ps1](#test-releasegateps1)
    - [Test-ReleaseSource.ps1](#test-releasesourceps1)
    - [Test-ReleaseTagProtection.ps1](#test-releasetagprotectionps1)
    - [Write-TestEvidence.ps1](#write-testevidenceps1)
    - [Remove-BranchProtection.ps1](#remove-branchprotectionps1)
    - [Set-BranchProtection.ps1](#set-branchprotectionps1)
    - [Set-GitHubTokenForCurrentUser.ps1](#set-githubtokenforcurrentuserps1)
    - [Build.Common.ps1](#buildcommonps1)
    - [Testing.Common.ps1](#testingcommonps1)
    - [Measure-M3Target.ps1](#measure-m3targetps1)
    - [Package-M3Target.ps1](#package-m3targetps1)
    - [Test-BrandAssetPolicy.ps1](#test-brandassetpolicyps1)
    - [Test-BuildReuse.ps1](#test-buildreuseps1)
    - [Test-BuildScriptCoverage.ps1](#test-buildscriptcoverageps1)
    - [Test-LocalizationPackaging.ps1](#test-localizationpackagingps1)
    - [Test-LocalizationResources.ps1](#test-localizationresourcesps1)
    - [Test-M3MeasurementBudget.ps1](#test-m3measurementbudgetps1)
    - [Test-NativePackageDependencies.ps1](#test-nativepackagedependenciesps1)
    - [Test-NuGetVulnerabilities.ps1](#test-nugetvulnerabilitiesps1)
    - [Test-PublicWebsite.ps1](#test-publicwebsiteps1)
    - [Test-RepositoryLicensePolicy.ps1](#test-repositorylicensepolicyps1)
    - [Test-SourceLauncher.ps1](#test-sourcelauncherps1)
    - [Test-TestingScriptLayout.ps1](#test-testingscriptlayoutps1)
    - [Test-UnsignedPreviewReleasePolicy.ps1](#test-unsignedpreviewreleasepolicyps1)
    - [Update-NuGetLockProfiles.ps1](#update-nugetlockprofilesps1)
<!-- TOC-END (DO NOT REMOVE OR CHANGE COMMENT!) -->

# PowerShell script catalog

Generated by [Get-PowerShellScriptCatalog.ps1](../tools/documentation/Get-PowerShellScriptCatalog.ps1). 142 matching PowerShell scripts.

Paths are relative to the repository root. CI and release helpers can require an artifact working directory, environment variables, or workflow authorization. See the linked source and release runbook before running them locally.
Examples show one invocation per script. Use the named test device, input file, or workflow artifact from your setup when an example depends on one.
Syntax uses square brackets for optional arguments and angle brackets for values to replace. Enable a switch with its name and override a true switch default with `-Switch:$false`.
Defaults come from parameter declarations. `None declared` means the script may require, discover or compute a value. Environment expressions are shown as source code and are never evaluated.
Platform refers to the target. Execution host and operational requirements are shown when reviewed. Use the [operations runbook](../RUNBOOK.md) for procedures and authorization.

## Platforms

- [Android](#android) (37)
- [Linux](#linux) (11)
- [Windows](#windows) (29)
- [macOS](#macos) (1)
- iOS (0)
- [Shared](#shared) (64)
- [WSL launch commands](#wsl)

## WSL

Run these commands in the Ubuntu WSL terminal. See the [WSL guide](../build/README.md#wsl) to build and install the local Flatpak.

Launch the installed local-validation Flatpak from any directory.

```bash
flatpak run --branch=local-validation io.github.legends.otp-harbor
```

The Windows checkout at `E:\Repos\OTP-Harbor` is available at `/mnt/e/Repos/OTP-Harbor` when WSL mounts the drive. If the drive needs a manual mount, run the following in WSL.

```bash
sudo mkdir -p /mnt/e && sudo mount -t drvfs E: /mnt/e
```

Enter the mounted repository and run the current source.

```bash
cd /mnt/e/Repos/OTP-Harbor && bash platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh
```

From the same directory, run the current source at 100% scale using the local NuGet feed.

```bash
AVALONIA_GLOBAL_SCALE_FACTOR=1 bash platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh --offline
```

## Android

### Initialize-FDroidRepositorySigning.ps1

[platforms/android/distribution/fdroid/scripts/Initialize-FDroidRepositorySigning.ps1](../platforms/android/distribution/fdroid/scripts/Initialize-FDroidRepositorySigning.ps1)

Creates the separate F-Droid repository-index signing identity outside the checkout.

**Category** Distribution · **Channel** FDroid

```powershell
./platforms/android/distribution/fdroid/scripts/Initialize-FDroidRepositorySigning.ps1 [-OutputDirectory <string>] -KeytoolPath <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputDirectory` | `string` | No | `(Join-Path $env:LOCALAPPDATA 'OTP-Harbor/fdroid-repository-signing')` |  |
| `-KeytoolPath` | `string` | Yes | None declared |  |

**Example**

Run on Windows with Java installed. The script creates the local F-Droid repository signing files.

```powershell
./platforms/android/distribution/fdroid/scripts/Initialize-FDroidRepositorySigning.ps1 -KeytoolPath (Get-Command keytool).Source
```

### Set-FDroidRepositorySecrets.ps1

[platforms/android/distribution/fdroid/scripts/Set-FDroidRepositorySecrets.ps1](../platforms/android/distribution/fdroid/scripts/Set-FDroidRepositorySecrets.ps1)

Installs the separate repository-index identity into a master-only GitHub environment using stdin.

**Category** Distribution · **Channel** FDroid

```powershell
./platforms/android/distribution/fdroid/scripts/Set-FDroidRepositorySecrets.ps1 [-SigningDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SigningDirectory` | `string` | No | `(Join-Path $env:LOCALAPPDATA 'OTP-Harbor/fdroid-repository-signing')` |  |

**Example**

Use the protected signing directory from the F-Droid initialization step and an authorized GitHub CLI session. This updates repository secrets.

```powershell
./platforms/android/distribution/fdroid/scripts/Set-FDroidRepositorySecrets.ps1 -SigningDirectory "$env:LOCALAPPDATA/OTP-Harbor/fdroid-repository-signing"
```

### Test-FDroidRepositorySigning.ps1

[platforms/android/distribution/fdroid/scripts/Test-FDroidRepositorySigning.ps1](../platforms/android/distribution/fdroid/scripts/Test-FDroidRepositorySigning.ps1)

Validates Windows signing-key storage using a fresh, disposable test identity.

**Category** Distribution · **Channel** FDroid

```powershell
./platforms/android/distribution/fdroid/scripts/Test-FDroidRepositorySigning.ps1 -TestDirectory <string> -KeytoolPath <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-TestDirectory` | `string` | Yes | None declared |  |
| `-KeytoolPath` | `string` | Yes | None declared |  |

**Example**

```powershell
./platforms/android/distribution/fdroid/scripts/Test-FDroidRepositorySigning.ps1 -TestDirectory 'artifacts/testing/fdroid-repository-signing' -KeytoolPath (Get-Command keytool).Source
```

### Capture-Android.ps1

[platforms/android/marketing/scripts/Capture-Android.ps1](../platforms/android/marketing/scripts/Capture-Android.ps1)

Captures a reviewed OTP Harbor screen from an Android development device after synthetic-data confirmation.

**Category** Marketing · **Channel** None

- Execution host: Windows
- Target environment: Authorized Android demo device or emulator
- Required tools: ADB
- Modifies remote system: Yes, exercises the selected demo device
- Requires signing credentials: No
- CI compatibility: Requires a configured device and synthetic data

```powershell
./platforms/android/marketing/scripts/Capture-Android.ps1 -Device <string> -Theme <string> -Screen <string> [-ConfirmedSyntheticData]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | Yes | None declared |  |
| `-Theme` | `string` | Yes | None declared | Allowed values `'light'`, `'dark'` |
| `-Screen` | `string` | Yes | None declared | Pattern `'^[a-z0-9-]+$'` |
| `-ConfirmedSyntheticData` | `switch` | No | `$false` |  |

**Example**

Open the Debug app on the selected emulator and review the screen for synthetic data before capturing it.

```powershell
./platforms/android/marketing/scripts/Capture-Android.ps1 -Device emulator-5554 -Theme light -Screen account-list -ConfirmedSyntheticData
```

### Sync-AndroidSubmissionAssets.ps1

[platforms/android/marketing/scripts/Sync-AndroidSubmissionAssets.ps1](../platforms/android/marketing/scripts/Sync-AndroidSubmissionAssets.ps1)

Synchronizes reviewed v3 Android marketing derivatives into the committed submission trees.

**Category** Marketing · **Channel** None

```powershell
./platforms/android/marketing/scripts/Sync-AndroidSubmissionAssets.ps1
```

**Example**

```powershell
./platforms/android/marketing/scripts/Sync-AndroidSubmissionAssets.ps1
```

### Test-AndroidMarketingAssets.ps1

[platforms/android/marketing/scripts/Test-AndroidMarketingAssets.ps1](../platforms/android/marketing/scripts/Test-AndroidMarketingAssets.ps1)

Validates the reproducible Android website and shared F-Droid/Google Play store-listing assets.

**Category** Marketing · **Channel** None

```powershell
./platforms/android/marketing/scripts/Test-AndroidMarketingAssets.ps1
```

**Example**

```powershell
./platforms/android/marketing/scripts/Test-AndroidMarketingAssets.ps1
```

### Get-AndroidRuntimeIdentifier.ps1

[platforms/android/scripts/development/Get-AndroidRuntimeIdentifier.ps1](../platforms/android/scripts/development/Get-AndroidRuntimeIdentifier.ps1)

Maps a supported Android ABI to its .NET runtime identifier.

**Category** Development · **Channel** None

```powershell
./platforms/android/scripts/development/Get-AndroidRuntimeIdentifier.ps1 -Abi <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Abi` | `string` | Yes | None declared |  |

**Example**

```powershell
./platforms/android/scripts/development/Get-AndroidRuntimeIdentifier.ps1 -Abi 'arm64-v8a'
```

### Install-AndroidDevelopmentBuild.ps1

[platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1](../platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1)

Builds when needed and deploys the OTP Harbor Android development APK to a specific device.

**Category** Development · **Channel** None

- Execution host: Windows
- Target environment: Authorized ADB phone or emulator
- Required tools: ADB and the pinned Android workload
- Modifies remote system: Yes, installs on the selected test device
- Requires signing credentials: Development key only
- CI compatibility: Requires a configured device

Runs from a Windows build host and targets the selected Android device. It preserves app data and launches the debug app after installation.

```powershell
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1 -Port <int> [-DeviceAddress <string>] [-ForceBuild] [-CleanBuild] [-FastDeploy]
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1 -Emulator [-EmulatorSerial <string>] [-ForceBuild] [-CleanBuild] [-FastDeploy]
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1 [-Device <string>] [-ForceBuild] [-CleanBuild] [-FastDeploy]
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1 -Phone [-PhoneSerial <string>] [-ForceBuild] [-CleanBuild] [-FastDeploy]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared | Wireless IPv4:port. With no selector, discovers the remembered phone and offers interactive recovery. |
| `-Port` | `int` | In Components | None declared | Range `1`, `65535` |
| `-DeviceAddress` | `string` | No | `'192.168.1.13'` |  |
| `-Emulator` | `switch` | In Emulator | `$false` | Selects one authorized emulator without prompts. |
| `-EmulatorSerial` | `string` | No | None declared | Pattern `'^emulator-[0-9]+$'` · Selects an exact emulator serial when several are connected. |
| `-Phone` | `switch` | In Phone | `$false` | Selects one already-authorized physical phone transport without prompts. |
| `-PhoneSerial` | `string` | No | None declared | Selects an exact authorized USB or wireless transport. |
| `-ForceBuild` | `switch` | No | `$false` |  |
| `-CleanBuild` | `switch` | No | `$false` |  |
| `-FastDeploy` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1
```

### Get-AndroidReleaseVersion.ps1

[platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1](../platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1)

Maps an OTP Harbor release tag to Android versionName and monotonic versionCode values.

**Category** Release · **Channel** None

```powershell
./platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1 -ReleaseTag <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |

**Example**

```powershell
./platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1 -ReleaseTag android-v3.0.13
```

### Get-AndroidSigningCertificateFingerprint.ps1

[platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1](../platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1)

Extracts the single APK signing-certificate SHA-256 fingerprint from apksigner PEM output.

**Category** Release · **Channel** None

```powershell
./platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1 -VerificationOutput <string[]>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-VerificationOutput` | `string[]` | Yes | None declared |  |

**Example**

Use the saved output of `apksigner verify --print-certs` for the APK.

```powershell
./platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1 -VerificationOutput (Get-Content 'artifacts/android/apksigner-verify.txt')
```

### New-AndroidRelease.ps1

[platforms/android/scripts/release/New-AndroidRelease.ps1](../platforms/android/scripts/release/New-AndroidRelease.ps1)

Builds and verifies the production-signed OTP Harbor APK for direct distribution.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/release/New-AndroidRelease.ps1 -ReleaseTag <string> -OutputDirectory <string> -KeyStorePath <string> -KeyAlias <string> -StorePasswordFile <string> -KeyPasswordFile <string> [-ExpectedCertificateSha256 <string>] [-UseNativeAot] [-NdkDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |
| `-KeyStorePath` | `string` | Yes | None declared |  |
| `-KeyAlias` | `string` | Yes | None declared |  |
| `-StorePasswordFile` | `string` | Yes | None declared |  |
| `-KeyPasswordFile` | `string` | Yes | None declared |  |
| `-ExpectedCertificateSha256` | `string` | No | None declared |  |
| `-UseNativeAot` | `switch` | No | `$false` |  |
| `-NdkDirectory` | `string` | No | None declared |  |

**Example**

Set the environment variables to the authorized Android signing inputs. The password-file variables contain file paths.

```powershell
./platforms/android/scripts/release/New-AndroidRelease.ps1 -ReleaseTag android-v3.0.13 -OutputDirectory 'artifacts/android/release-example' -KeyStorePath $env:OTP_ANDROID_KEYSTORE -KeyAlias $env:OTP_ANDROID_KEY_ALIAS -StorePasswordFile $env:OTP_ANDROID_STORE_PASSWORD_FILE -KeyPasswordFile $env:OTP_ANDROID_KEY_PASSWORD_FILE
```

### Prepare-AndroidReleaseMetadata.ps1

[platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1](../platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1)

Creates and verifies the Android release artifact manifest and prepares the publication metadata from the packaged APK.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1 -ReleaseTag <string> -SourceCommit <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |
| `-SourceCommit` | `string` | Yes | None declared |  |

**Example**

Run with the Android package artifacts and source SHA from the release job.

```powershell
./platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1 -ReleaseTag android-v3.0.13 -SourceCommit $env:GITHUB_SHA
```

### Test-AndroidRuntimePayload.ps1

[platforms/android/scripts/release/Test-AndroidRuntimePayload.ps1](../platforms/android/scripts/release/Test-AndroidRuntimePayload.ps1)

Validates runtime libraries, ELF architectures, NativeAOT localization and the Java bootstrap class.

**Category** Release · **Channel** None

```powershell
./platforms/android/scripts/release/Test-AndroidRuntimePayload.ps1 -ApkPath <string> -Runtime <string> [-Architectures <string[]>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ApkPath` | `string` | Yes | None declared |  |
| `-Runtime` | `string` | Yes | None declared | Allowed values `'Mono'`, `'NativeAOT'` |
| `-Architectures` | `string[]` | No | `@('arm64-v8a', 'x86_64')` | Allowed values `'arm64-v8a'`, `'x86_64'` |

**Example**

```powershell
./platforms/android/scripts/release/Test-AndroidRuntimePayload.ps1 -ApkPath 'artifacts/android/OTP-Harbor-android.apk' -Runtime NativeAOT
```

### AndroidDevelopmentDevice.Common.ps1

[platforms/android/scripts/testing/AndroidDevelopmentDevice.Common.ps1](../platforms/android/scripts/testing/AndroidDevelopmentDevice.Common.ps1)

Resolves authorized ADB targets and moves encrypted OTP Harbor Debug test snapshots.

**Category** Testing · **Channel** None

- Execution host: Windows
- Required tools: ADB for device operations

```powershell
. ./platforms/android/scripts/testing/AndroidDevelopmentDevice.Common.ps1
```

**Example**

```powershell
. ./platforms/android/scripts/testing/AndroidDevelopmentDevice.Common.ps1
```

### Clear-AndroidDevelopmentAccounts.ps1

[platforms/android/scripts/testing/Clear-AndroidDevelopmentAccounts.ps1](../platforms/android/scripts/testing/Clear-AndroidDevelopmentAccounts.ps1)

Backs up and clears accounts from the selected Android development package using the guarded test-data workflow.

**Category** Testing · **Channel** None

```powershell
./platforms/android/scripts/testing/Clear-AndroidDevelopmentAccounts.ps1 [-Device <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/Clear-AndroidDevelopmentAccounts.ps1
```

### Copy-AuthenticatorImportTestKitToAndroid.ps1

[platforms/android/scripts/testing/Copy-AuthenticatorImportTestKitToAndroid.ps1](../platforms/android/scripts/testing/Copy-AuthenticatorImportTestKitToAndroid.ps1)

Creates production-parser-validated synthetic authenticator imports and copies them to Android Downloads.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./platforms/android/scripts/testing/Copy-AuthenticatorImportTestKitToAndroid.ps1 [-Device <string>] [-AdbPath <string>] [-KitDirectory <string>] [-RemoteRoot <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | `'emulator-5554'` | Pattern `'^[A-Za-z0-9_.:-]+$'` |
| `-AdbPath` | `string` | No | `'adb'` |  |
| `-KitDirectory` | `string` | No | None declared |  |
| `-RemoteRoot` | `string` | No | `'/sdcard/Download/OTP-Harbor-Import-Tests'` | Pattern `'^/sdcard/Download/[A-Za-z0-9._-]+$'` |

**Example**

```powershell
./platforms/android/scripts/testing/Copy-AuthenticatorImportTestKitToAndroid.ps1
```

### Copy-DesktopBackupToAndroid.ps1

[platforms/android/scripts/testing/Copy-DesktopBackupToAndroid.ps1](../platforms/android/scripts/testing/Copy-DesktopBackupToAndroid.ps1)

Copies a Windows OTP Harbor .otphbp backup into Android's public Download folder.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./platforms/android/scripts/testing/Copy-DesktopBackupToAndroid.ps1 -Port <int> [-DeviceAddress <string>] [-Source <string>] [-Force]
./platforms/android/scripts/testing/Copy-DesktopBackupToAndroid.ps1 [-Device <string>] [-Source <string>] [-Force]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared |  |
| `-Port` | `int` | In Components | None declared | Range `1`, `65535` |
| `-DeviceAddress` | `string` | No | `'192.168.1.13'` |  |
| `-Source` | `string` | No | `(Join-Path $env:USERPROFILE 'Downloads\totp-backup-2026-10-21.otphbp')` |  |
| `-Force` | `switch` | No | `$false` |  |

**Example**

Replace the address and port with the endpoint on the phone's Wireless debugging screen. Use an existing dated backup from the test setup.

```powershell
./platforms/android/scripts/testing/Copy-DesktopBackupToAndroid.ps1 -Device '192.0.2.10:37123' -Source './artifacts/testing/synthetic-2026-12-01.otphbp'
```

### Copy-FileToAndroidDownloads.ps1

[platforms/android/scripts/testing/Copy-FileToAndroidDownloads.ps1](../platforms/android/scripts/testing/Copy-FileToAndroidDownloads.ps1)

Copies any local Windows file to a connected Android device's Downloads folder.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./platforms/android/scripts/testing/Copy-FileToAndroidDownloads.ps1 -Port <int> [-DeviceAddress <string>] -FilePath <string> [-Force]
./platforms/android/scripts/testing/Copy-FileToAndroidDownloads.ps1 [-Device <string>] -FilePath <string> [-Force]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared |  |
| `-Port` | `int` | In Components | None declared | Range `1`, `65535` |
| `-DeviceAddress` | `string` | No | `'192.168.1.13'` |  |
| `-FilePath` | `string` | Yes | None declared | Aliases `'Source'`, `'SourceFile'` |
| `-Force` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/android/scripts/testing/Copy-FileToAndroidDownloads.ps1 -Device emulator-5554 -FilePath './artifacts/testing/synthetic-accounts.json'
```

### Copy-MixedAccountConflictScenarioToAndroid.ps1

[platforms/android/scripts/testing/Copy-MixedAccountConflictScenarioToAndroid.ps1](../platforms/android/scripts/testing/Copy-MixedAccountConflictScenarioToAndroid.ps1)

Copies the synthetic mixed-account conflict scenario to Android for import testing.

**Category** Testing · **Channel** None

```powershell
./platforms/android/scripts/testing/Copy-MixedAccountConflictScenarioToAndroid.ps1 [-Device <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/Copy-MixedAccountConflictScenarioToAndroid.ps1
```

### Copy-V3ReleasePhysicalTestKitToAndroid.ps1

[platforms/android/scripts/testing/Copy-V3ReleasePhysicalTestKitToAndroid.ps1](../platforms/android/scripts/testing/Copy-V3ReleasePhysicalTestKitToAndroid.ps1)

Copies the OTP Harbor v3 physical-device release test kit to the selected Android device.

**Category** Testing · **Channel** None

```powershell
./platforms/android/scripts/testing/Copy-V3ReleasePhysicalTestKitToAndroid.ps1 [-Device <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/Copy-V3ReleasePhysicalTestKitToAndroid.ps1
```

### Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1

[platforms/android/scripts/testing/Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1](../platforms/android/scripts/testing/Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1)

Transfers a development desktop account snapshot to the selected Android development app after preserving its current test data.

**Category** Testing · **Channel** None

```powershell
./platforms/android/scripts/testing/Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1 [-Snapshot <string>] [-Device <string>] [-NoLaunch]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Snapshot` | `string` | No | None declared |  |
| `-Device` | `string` | No | None declared |  |
| `-NoLaunch` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/android/scripts/testing/Fill-AndroidDevelopmentAccountsFromDesktopSnapshot.ps1
```

### Install-AndroidReleasePhone.ps1

[platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1](../platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1)

Builds current source and installs the isolated ARM64 Release Test app without clearing app data.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

Use BuildOnly to build and verify without connecting to a device. A normal run installs the isolated Release Test app and launches it once.

```powershell
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 [-Device <string>] [-BuildOnly] [-TestStartup] [-AdbPath <string>] [-BuildToolsPath <string>] [-AaptPath <string>] [-JavaPath <string>] [-VersionCode <int>] [-ArtifactDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | No | None declared | Defaults to the single physical USB phone when one is connected. Emulators are skipped during automatic selection. |
| `-BuildOnly` | `switch` | No | `$false` |  |
| `-TestStartup` | `switch` | No | `$false` |  |
| `-AdbPath` | `string` | No | None declared |  |
| `-BuildToolsPath` | `string` | No | None declared |  |
| `-AaptPath` | `string` | No | None declared |  |
| `-JavaPath` | `string` | No | None declared |  |
| `-VersionCode` | `int` | No | `3` | Range `3`, `2100000000` |
| `-ArtifactDirectory` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 -BuildOnly
```

### Move-EmulatorToScreenCenter.ps1

[platforms/android/scripts/testing/Move-EmulatorToScreenCenter.ps1](../platforms/android/scripts/testing/Move-EmulatorToScreenCenter.ps1)

Positions the Android emulator window on the Windows host, optionally waiting for its AVD to become ready.

**Category** Testing · **Channel** None

```powershell
./platforms/android/scripts/testing/Move-EmulatorToScreenCenter.ps1 [-AvdName <string>] [-WaitSeconds <int>] [-Margin <int>] [-StabilizeSeconds <int>] [-RunInBackground] [-IgnoreMissing]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-AvdName` | `string` | No | None declared |  |
| `-WaitSeconds` | `int` | No | `30` | Range `0`, `300` |
| `-Margin` | `int` | No | `16` | Range `0`, `200` |
| `-StabilizeSeconds` | `int` | No | `0` | Range `0`, `60` |
| `-RunInBackground` | `switch` | No | `$false` |  |
| `-IgnoreMissing` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/android/scripts/testing/Move-EmulatorToScreenCenter.ps1
```

### Test-AndroidAppLaunch.ps1

[platforms/android/scripts/testing/Test-AndroidAppLaunch.ps1](../platforms/android/scripts/testing/Test-AndroidAppLaunch.ps1)

Checks that an Android app survives repeated process-cold launches.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./platforms/android/scripts/testing/Test-AndroidAppLaunch.ps1 -Device <string> -PackageName <string> [-AdbPath <string>] [-LaunchCount <int>] [-ObservationSeconds <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Device` | `string` | Yes | None declared |  |
| `-PackageName` | `string` | Yes | None declared | Pattern `'^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z0-9_]+)+$'` |
| `-AdbPath` | `string` | No | None declared |  |
| `-LaunchCount` | `int` | No | `3` | Range `1`, `10` |
| `-ObservationSeconds` | `int` | No | `20` | Range `10`, `60` |

**Example**

```powershell
./platforms/android/scripts/testing/Test-AndroidAppLaunch.ps1 -Device emulator-5554 -PackageName 'io.github.legends.otpharbor.debug' -LaunchCount 3
```

### Test-AndroidReleaseInstaller.ps1

[platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1](../platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1)

Tests Release Test installer behavior with fake build, signing and device tools.

**Category** Testing · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1
```

**Example**

```powershell
./platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1
```

### Build-AndroidAotExperiment.ps1

[platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1](../platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1)

Builds an isolated Release APK for a Mono AOT versus NativeAOT phone comparison.

**Category** Testing · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1 [-Runtime <string>] [-Architecture <string>] [-NdkDirectory <string>] [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Runtime` | `string` | No | `'NativeAOT'` | Allowed values `'Mono'`, `'NativeAOT'` |
| `-Architecture` | `string` | No | `'arm64'` | Allowed values `'arm64'`, `'x64'`, `'universal'` |
| `-NdkDirectory` | `string` | No | None declared |  |
| `-OutputDirectory` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1
```

### Install-AndroidNativeAotPhone.ps1

[platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotPhone.ps1](../platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotPhone.ps1)

Builds current source in NativeAOT Release mode and updates the USB phone's AOT Test app.

**Category** Testing · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotPhone.ps1
```

**Example**

```powershell
./platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotPhone.ps1
```

### Install-AndroidNativeAotToolchain.ps1

[platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotToolchain.ps1](../platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotToolchain.ps1)

Installs the pinned Android NDK needed for NativeAOT compilation.

**Category** Testing · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotToolchain.ps1 [-SdkDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SdkDirectory` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/testing/native-aot/Install-AndroidNativeAotToolchain.ps1
```

### Test-AndroidNativeAotPhone.ps1

[platforms/android/scripts/testing/native-aot/Test-AndroidNativeAotPhone.ps1](../platforms/android/scripts/testing/native-aot/Test-AndroidNativeAotPhone.ps1)

Checks the no-argument NativeAOT installer using fake build/device tools only.

**Category** Testing · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/testing/native-aot/Test-AndroidNativeAotPhone.ps1
```

**Example**

```powershell
./platforms/android/scripts/testing/native-aot/Test-AndroidNativeAotPhone.ps1
```

### Compare-AndroidApkPayload.ps1

[platforms/android/scripts/validation/Compare-AndroidApkPayload.ps1](../platforms/android/scripts/validation/Compare-AndroidApkPayload.ps1)

Compares the non-signature payload of two Android APK files.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Compare-AndroidApkPayload.ps1 -ReferenceApk <string> -CandidateApk <string> [-ReportPath <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReferenceApk` | `string` | Yes | None declared |  |
| `-CandidateApk` | `string` | Yes | None declared |  |
| `-ReportPath` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/android/scripts/validation/Compare-AndroidApkPayload.ps1 -ReferenceApk 'artifacts/android/reference.apk' -CandidateApk 'artifacts/android/candidate.apk'
```

### Test-AndroidApkPayloadComparison.ps1

[platforms/android/scripts/validation/Test-AndroidApkPayloadComparison.ps1](../platforms/android/scripts/validation/Test-AndroidApkPayloadComparison.ps1)

Regression-tests the Android APK payload comparator with deterministic synthetic archives.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Test-AndroidApkPayloadComparison.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidApkPayloadComparison.ps1
```

### Test-AndroidDependencyLicenses.ps1

[platforms/android/scripts/validation/Test-AndroidDependencyLicenses.ps1](../platforms/android/scripts/validation/Test-AndroidDependencyLicenses.ps1)

Validates licenses and cached package hashes for the locked Android NuGet graph.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Test-AndroidDependencyLicenses.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidDependencyLicenses.ps1
```

### Test-AndroidDistributionChannels.ps1

[platforms/android/scripts/validation/Test-AndroidDistributionChannels.ps1](../platforms/android/scripts/validation/Test-AndroidDistributionChannels.ps1)

Validates the Android distribution-channel signing and migration policy.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Test-AndroidDistributionChannels.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidDistributionChannels.ps1
```

### Test-AndroidFossBuild.ps1

[platforms/android/scripts/validation/Test-AndroidFossBuild.ps1](../platforms/android/scripts/validation/Test-AndroidFossBuild.ps1)

Validates deterministic and FOSS-oriented Android build inputs.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Test-AndroidFossBuild.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidFossBuild.ps1
```

### Test-AndroidReleasePackaging.ps1

[platforms/android/scripts/validation/Test-AndroidReleasePackaging.ps1](../platforms/android/scripts/validation/Test-AndroidReleasePackaging.ps1)

Regression-checks the permanent Android identity, version mapping, and release controls.

**Category** Validation · **Channel** None

```powershell
./platforms/android/scripts/validation/Test-AndroidReleasePackaging.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidReleasePackaging.ps1
```

### Test-AndroidRuntimePayload.ps1

[platforms/android/scripts/validation/Test-AndroidRuntimePayload.ps1](../platforms/android/scripts/validation/Test-AndroidRuntimePayload.ps1)

Exercises Android runtime payload validation with synthetic DEX and package fixtures.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/validation/Test-AndroidRuntimePayload.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidRuntimePayload.ps1
```

### Test-AndroidToolchain.ps1

[platforms/android/scripts/validation/Test-AndroidToolchain.ps1](../platforms/android/scripts/validation/Test-AndroidToolchain.ps1)

Rejects a stale runner Android workload before restoring or publishing release assets.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./platforms/android/scripts/validation/Test-AndroidToolchain.ps1
```

**Example**

```powershell
./platforms/android/scripts/validation/Test-AndroidToolchain.ps1
```

## Linux

### Test-LinuxVmSourceArchive.ps1

[build/scripts/validation/Test-LinuxVmSourceArchive.ps1](../build/scripts/validation/Test-LinuxVmSourceArchive.ps1)

Verifies Linux VM source archives with a synthetic Git checkout and local tar.

**Category** Validation · **Channel** None

- Execution host: Windows

```powershell
./build/scripts/validation/Test-LinuxVmSourceArchive.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-LinuxVmSourceArchive.ps1
```

### New-OtpHarborLocalFlatpak.ps1

[platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1](../platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1)

Builds a local OTP Harbor Flatpak and prints its absolute file path.

**Category** Packaging · **Channel** Flathub

- Execution host: Windows

Requires PowerShell 5.1 or later.

Runs the [local Flatpak builder](../platforms/linux/packaging/flatpak/README.md#local-validation) in WSL on Windows or directly on Linux. It prints the absolute path under `artifacts/flatpak` after verifying the bundle. Copy the file to the target Linux machine and install it with `flatpak install --user --or-update --bundle /path/to/bundle.flatpak`. Run it with `flatpak run --branch=local-validation io.github.legends.otp-harbor`. The target needs the matching architecture and the Freedesktop runtime, which it can download from Flathub when needed.

```powershell
./platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1 [-WslDistribution <string>] [-Offline] [-Rebuild] [-Tag <string>] [-SystemAuthentication] [-PassThru]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-WslDistribution` | `string` | No | None declared | Uses the default WSL distribution when omitted on Windows. |
| `-Offline` | `switch` | No | `$false` | Requires all inputs to be available in the builder cache. |
| `-Rebuild` | `switch` | No | `$false` | Runs Flatpak Builder even when a verified bundle exists. |
| `-Tag` | `string` | No | None declared | Pattern `'^v(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*)$'` · Uses the current working tree when omitted. |
| `-SystemAuthentication` | `switch` | No | `$false` | Adds optional host PolicyKit access to a local test bundle. Install the host policy separately. |
| `-PassThru` | `switch` | No | `$false` | Returns the verified path, SHA-256, and OSTree commit. |

**Example**

```powershell
./platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1
```

### Package-AvaloniaLinux.ps1

[platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1](../platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1)

Packages an Avalonia Linux publish as OTP Harbor release artifacts.

**Category** Packaging · **Channel** None

```powershell
./platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1 -PublishDirectory <string> -OutputDirectory <string> -ReleaseVersion <string> [-AppcastUrl <string>] [-UpdatePublicKey <string>] [-FrameworkDependent] [-DisableUpdates]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |
| `-ReleaseVersion` | `string` | Yes | None declared |  |
| `-AppcastUrl` | `string` | No | None declared |  |
| `-UpdatePublicKey` | `string` | No | None declared |  |
| `-FrameworkDependent` | `switch` | No | `$false` |  |
| `-DisableUpdates` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1 -PublishDirectory 'artifacts/linux/publish' -OutputDirectory 'artifacts/linux/package-example' -ReleaseVersion 3.0.13 -FrameworkDependent -DisableUpdates
```

### Install-OtpHarborDeb.ps1

[platforms/linux/scripts/testing/antix/Install-OtpHarborDeb.ps1](../platforms/linux/scripts/testing/antix/Install-OtpHarborDeb.ps1)

Replaces an installed native OTP Harbor package on antiX or Debian.

**Category** Testing · **Channel** None

- Execution host: Linux
- Target environment: Debian-compatible x64 test machine
- Required tools: PowerShell, dpkg and apt
- Modifies remote system: No
- Requires signing credentials: No
- CI compatibility: Use a disposable native host for installation

Requires PowerShell 7.2 or later.

```powershell
./platforms/linux/scripts/testing/antix/Install-OtpHarborDeb.ps1 -FileName <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-FileName` | `string` | Yes | None declared | Pattern `'^[^/\\]+\.deb$'` |

**Example**

On the Debian test machine, place the package beside the script before invoking it.

```powershell
./platforms/linux/scripts/testing/antix/Install-OtpHarborDeb.ps1 -FileName 'otp-harbor_3.0.13_amd64.deb'
```

### Copy-FileToUbuntu.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Copy-FileToUbuntu.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Copy-FileToUbuntu.ps1)

Copies any file from Windows to the Ubuntu VM Downloads folder.

**Category** Testing · **Channel** None

- Execution host: Windows

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Copy-FileToUbuntu.ps1 -SourceFile <string> [-VmHost <string>] [-VmUser <string>] [-SshIdentityFile <string>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SourceFile` | `string` | Yes | None declared |  |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` |  |
| `-VmUser` | `string` | No | None declared |  |
| `-SshIdentityFile` | `string` | No | None declared | When omitted, uses normal OpenSSH identity selection. |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Copy-FileToUbuntu.ps1 -SourceFile './readme.md'
```

### Copy-IconPackToLinuxVm.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Copy-IconPackToLinuxVm.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Copy-IconPackToLinuxVm.ps1)

Copies the OTP Harbor icon pack from Windows to the Ubuntu test VM Downloads folder.

**Category** Testing · **Channel** None

- Execution host: Windows

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Copy-IconPackToLinuxVm.ps1 [-SourceFile <string>] [-VmHost <string>] [-VmUser <string>] [-SshIdentityFile <string>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SourceFile` | `string` | No | `( Join-Path $env:USERPROFILE "Downloads\otp-harbor-icons.otphicons")` |  |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` |  |
| `-VmUser` | `string` | No | None declared |  |
| `-SshIdentityFile` | `string` | No | None declared |  |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Copy-IconPackToLinuxVm.ps1
```

### Ensure-UbuntuHyperVNetwork.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Ensure-UbuntuHyperVNetwork.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Ensure-UbuntuHyperVNetwork.ps1)

Creates or repairs the persistent host-side Hyper-V network used by the Ubuntu test VM.

**Category** Testing · **Channel** None

- Execution host: Windows

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Ensure-UbuntuHyperVNetwork.ps1 [-VmName <string>] [-SwitchName <string>] [-AdapterName <string>] [-AdapterMacAddress <string>] [-HostAddress <string>] [-PrefixLength <int>] [-NatName <string>] [-LegacyNatName <string>] [-LegacyNatPrefix <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-VmName` | `string` | No | `'Ubuntu 26.04'` |  |
| `-SwitchName` | `string` | No | `'Ubuntu Host-Only'` |  |
| `-AdapterName` | `string` | No | `'Stable RDP'` |  |
| `-AdapterMacAddress` | `string` | No | `'02155D260410'` | Pattern `'^[0-9A-Fa-f]{12}$'` |
| `-HostAddress` | `string` | No | `'192.168.250.1'` | Pattern `'^\d{1,3}(?:\.\d{1,3}){3}$'` |
| `-PrefixLength` | `int` | No | `24` | Range `1`, `30` |
| `-NatName` | `string` | No | `'UbuntuNAT'` |  |
| `-LegacyNatName` | `string` | No | `'VMNAT'` |  |
| `-LegacyNatPrefix` | `string` | No | `'192.168.100.0/24'` |  |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Ensure-UbuntuHyperVNetwork.ps1
```

### Install-OtpHarborFlatpakOnUbuntuVm.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1)

Copies, verifies, and installs an OTP Harbor local-validation Flatpak on the Ubuntu VM.

**Category** Testing · **Channel** None

- Execution host: Windows

Targets an Ubuntu VM over SSH. The host can also run PowerShell on Linux. On Windows, the default local build runs through WSL.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1 [-BundlePath <string>] [-ExpectedSha256 <string>] [-ExpectedCommit <string>] [-VmHost <string>] [-VmUser <string>] [-SshIdentityFile <string>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-BundlePath` | `string` | No | None declared | When omitted, builds or reuses the tracked working tree bundle under artifacts/flatpak. |
| `-ExpectedSha256` | `string` | No | None declared | Pattern `'^[0-9a-fA-F]{64}$'` · Uses the checksum reported by the local builder when building automatically. |
| `-ExpectedCommit` | `string` | No | None declared | Pattern `'^[0-9a-fA-F]{64}$'` · Uses the commit reported by the local builder when building automatically. |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` |  |
| `-VmUser` | `string` | No | None declared |  |
| `-SshIdentityFile` | `string` | No | None declared | Uses the existing profile SSH identity when present, otherwise falls back to normal OpenSSH identity selection. |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1
```

### Invoke-HyperVCamera.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1)

Streams a Windows webcam to the Ubuntu Hyper-V desktop for local camera testing.

**Category** Testing · **Channel** None

- Execution host: Windows

Requires PowerShell 7.0 or later.

Start the bridge in Windows PowerShell 7. The Ubuntu loopback setup is documented in [Desktop test commands](testing/DESKTOP_APP_TEST_COMMANDS.md#windows-webcam-in-ubuntu-camera).

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1 [-Action <string>] [-VmHost <string>] [-VmUser <string>] [-SshIdentityFile <string>] [-CameraName <string>] [-FfmpegExecutable <string>] [-Port <int>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Action` | `string` | No | `'Start'` | Allowed values `'Start'`, `'Stop'` |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` | Pattern `'^[A-Za-z0-9][A-Za-z0-9.-]*$'` |
| `-VmUser` | `string` | No | None declared | Pattern `'^[A-Za-z0-9_][A-Za-z0-9_.-]*$'` |
| `-SshIdentityFile` | `string` | No | None declared |  |
| `-CameraName` | `string` | No | `'BisonCam,NB Pro'` |  |
| `-FfmpegExecutable` | `string` | No | None declared | When omitted, uses FFmpeg from PATH or the user's OTP Harbor tools directory. |
| `-Port` | `int` | No | None declared | Range `1024`, `65535` |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1 -Action Start
```

### Start-DeployedAvaloniaLinuxVm.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1)

Opens the Avalonia desktop app previously deployed to the Ubuntu VM.

**Category** Testing · **Channel** None

- Execution host: Windows

Opens the deployed build in the signed-in desktop session. To deploy a fresh build, use Start-LinuxVmDevelopmentBuild.ps1.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1 [-VmHost <string>] [-VmUser <string>] [-SshIdentityFile <string>] [-VmRepository <string>] [-Configuration <string>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` |  |
| `-VmUser` | `string` | No | None declared |  |
| `-SshIdentityFile` | `string` | No | None declared |  |
| `-VmRepository` | `string` | No | `'~/source/OTP-Harbor'` |  |
| `-Configuration` | `string` | No | `'Release'` | Allowed values `'Debug'`, `'Release'` |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1
```

### Start-LinuxVmDevelopmentBuild.ps1

[platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1](../platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1)

Synchronizes the Windows working tree into an Ubuntu VM-local directory, restores it, and starts the Avalonia desktop application in the VM's active desktop session.

**Category** Testing · **Channel** None

- Execution host: Windows
- Target environment: Ubuntu Hyper-V VM
- Required tools: SSH and the pinned .NET SDK on the VM
- Modifies remote system: Yes
- Requires signing credentials: No
- CI compatibility: Requires a configured graphical VM

**Run the synced checkout in the Ubuntu VM.** Open a terminal in the VM's desktop session. Select the SDK pinned by the checkout in each new terminal.

```bash
cd ~/source/OTP-Harbor
DOTNET_ROOT="$(bash build/scripts/common/resolve-linux-sdk.sh)" || exit
export DOTNET_ROOT
export PATH="$DOTNET_ROOT:$PATH"

dotnet run \
  --project src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj \
  --configuration Release \
  --no-restore
```

`--no-restore` reuses dependencies already restored by the VM launcher for this checkout. Run a fresh restore if the dependencies change.

**Run from a mounted Windows checkout.** To run directly from a Windows checkout mounted at `/mnt/otp-harbor`, use the pinned .NET SDK in the Ubuntu VM's desktop terminal. The artifact path keeps Linux build outputs on the VM's disk.

```bash
cd /mnt/otp-harbor &&
  DOTNET_ROOT="$(bash build/scripts/common/resolve-linux-sdk.sh)" &&
  export DOTNET_ROOT PATH="$DOTNET_ROOT:$PATH" &&
  dotnet run --project src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj \
    --configuration Release \
    --artifacts-path "$HOME/.cache/otp-harbor/vm-build"
```

The PowerShell sync script's `-MountedRepository` option copies the mounted checkout into `-VmRepository` before building and launching it.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1 [-VmHost <string>] [-VmName <string>] [-VmUser <string>] [-PreferredNetworkAdapter <string>] [-SshIdentityFile <string>] [-GitExecutable <string>] [-LocalRepository <string>] [-MountedRepository <string>] [-VmRepository <string>] [-Configuration <string>] [-SshPort <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-VmHost` | `string` | No | `'otp-harbor-vm'` |  |
| `-VmName` | `string` | No | `"Ubuntu 26.04"` |  |
| `-VmUser` | `string` | No | None declared |  |
| `-PreferredNetworkAdapter` | `string` | No | `"Stable RDP"` |  |
| `-SshIdentityFile` | `string` | No | None declared |  |
| `-GitExecutable` | `string` | No | None declared |  |
| `-LocalRepository` | `string` | No | None declared |  |
| `-MountedRepository` | `string` | No | None declared |  |
| `-VmRepository` | `string` | No | `"~/source/OTP-Harbor"` |  |
| `-Configuration` | `string` | No | `"Release"` | Allowed values `"Debug"`, `"Release"` |
| `-SshPort` | `int` | No | None declared | Range `1`, `65535` |

**Example**

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1
```

## Windows

### Test-MicrosoftStorePackaging.ps1

[build/scripts/validation/Test-MicrosoftStorePackaging.ps1](../build/scripts/validation/Test-MicrosoftStorePackaging.ps1)

Validates Microsoft Store packaging files and workflow integration.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-MicrosoftStorePackaging.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-MicrosoftStorePackaging.ps1
```

### Test-SignPathFoundationReadiness.ps1

[build/scripts/validation/Test-SignPathFoundationReadiness.ps1](../build/scripts/validation/Test-SignPathFoundationReadiness.ps1)

Validates the repository's SignPath and code-signing readiness controls.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-SignPathFoundationReadiness.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-SignPathFoundationReadiness.ps1
```

### Test-StoreReleaseArtifact.ps1

[build/scripts/validation/Test-StoreReleaseArtifact.ps1](../build/scripts/validation/Test-StoreReleaseArtifact.ps1)

Tests the Windows Store release artifact saving and verification contract with fixtures.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-StoreReleaseArtifact.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-StoreReleaseArtifact.ps1
```

### Test-WindowsMsiPackaging.ps1

[build/scripts/validation/Test-WindowsMsiPackaging.ps1](../build/scripts/validation/Test-WindowsMsiPackaging.ps1)

Validates the Windows MSI packaging implementation and workflow.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-WindowsMsiPackaging.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-WindowsMsiPackaging.ps1
```

### Capture-Desktop.ps1

[marketing/scripts/Capture-Desktop.ps1](../marketing/scripts/Capture-Desktop.ps1)

Captures a reviewed OTP Harbor desktop screen on Windows after synthetic-data confirmation.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Capture-Desktop.ps1 -Theme <string> -Screen <string> [-ConfirmedSyntheticData]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Theme` | `string` | Yes | None declared | Allowed values `'light'`, `'dark'` |
| `-Screen` | `string` | Yes | None declared | Pattern `'^[a-z0-9-]+$'` |
| `-ConfirmedSyntheticData` | `switch` | No | `$false` |  |

**Example**

Run one published Debug app and review the visible data before capturing it.

```powershell
./marketing/scripts/Capture-Desktop.ps1 -Theme light -Screen account-list -ConfirmedSyntheticData
```

### Refresh-DesktopMarketing.ps1

[marketing/scripts/Refresh-DesktopMarketing.ps1](../marketing/scripts/Refresh-DesktopMarketing.ps1)

Refreshes desktop marketing derivatives from the canonical live-app captures.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Refresh-DesktopMarketing.ps1 [-SettingsCornerRadius <int>] [-PythonExecutable <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SettingsCornerRadius` | `int` | No | None declared | Range `1`, `300` |
| `-PythonExecutable` | `string` | No | `'python'` |  |

**Example**

```powershell
./marketing/scripts/Refresh-DesktopMarketing.ps1
```

### Sync-WindowsStoreSubmissionAssets.ps1

[marketing/scripts/Sync-WindowsStoreSubmissionAssets.ps1](../marketing/scripts/Sync-WindowsStoreSubmissionAssets.ps1)

Synchronizes the localized Windows Store campaign into the local submission tree.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Sync-WindowsStoreSubmissionAssets.ps1
```

**Example**

```powershell
./marketing/scripts/Sync-WindowsStoreSubmissionAssets.ps1
```

### Capture-WindowsStoreScreenshot.ps1

[marketing/scripts/assets/Capture-WindowsStoreScreenshot.ps1](../marketing/scripts/assets/Capture-WindowsStoreScreenshot.ps1)

Captures the running OTP Harbor window for a Microsoft Store listing.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/assets/Capture-WindowsStoreScreenshot.ps1 -OutputPath <string> [-WindowName <string>] [-Scale <int>] [-WindowWidth <int>] [-WindowHeight <int>] [-ConfirmSyntheticData]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputPath` | `string` | Yes | None declared |  |
| `-WindowName` | `string` | No | None declared |  |
| `-Scale` | `int` | No | `2` | Range `1`, `4` |
| `-WindowWidth` | `int` | No | `0` |  |
| `-WindowHeight` | `int` | No | `0` |  |
| `-ConfirmSyntheticData` | `switch` | No | `$false` |  |

**Example**

Review the visible app data before confirming a synthetic capture.

```powershell
./marketing/scripts/assets/Capture-WindowsStoreScreenshot.ps1 -OutputPath 'marketing/store-capture.png' -ConfirmSyntheticData
```

### New-WindowsStoreMarketingAssets.ps1

[marketing/scripts/assets/New-WindowsStoreMarketingAssets.ps1](../marketing/scripts/assets/New-WindowsStoreMarketingAssets.ps1)

Builds exact-size Partner Center marketing images from the reviewed abstract background and official icon.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/assets/New-WindowsStoreMarketingAssets.ps1 [-BackgroundPath <string>] [-IconPath <string>] [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-BackgroundPath` | `string` | No | `'platforms/windows/distribution/microsoft-store/assets/source/store-abstract-background.png'` |  |
| `-IconPath` | `string` | No | `'src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png'` |  |
| `-OutputDirectory` | `string` | No | `'platforms/windows/distribution/microsoft-store/assets'` |  |

**Example**

```powershell
./marketing/scripts/assets/New-WindowsStoreMarketingAssets.ps1
```

### Get-MicrosoftStoreVersion.ps1

[platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1](../platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1)

Converts an OTP Harbor release tag into a Microsoft Store package version.

**Category** Distribution · **Channel** MicrosoftStore

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1 -ReleaseTag <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |

**Example**

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1 -ReleaseTag v3.0.13
```

### New-CurrentSourceMicrosoftStoreMsix.ps1

[platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1](../platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1)

Builds a Partner Center MSIX from the current OTP Harbor source tree.

**Category** Distribution · **Channel** MicrosoftStore

- Execution host: Windows
- Target environment: Local MSIX diagnostic build
- Required tools: Windows SDK packaging tools and the pinned .NET SDK
- Modifies remote system: No
- Requires signing credentials: No
- CI compatibility: Windows host with the required SDK

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1 [-ReleaseTag <string>] [-OutputDirectory <string>] [-AllowDirtySource]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | No | None declared | Pattern `'^v\d+\.\d+\.\d+$'` |
| `-OutputDirectory` | `string` | No | None declared |  |
| `-AllowDirtySource` | `switch` | No | `$false` |  |

**Example**

Uses the latest published desktop version on GitHub and writes to `artifacts/windows/release/<tag>`, for example `artifacts/windows/release/v3.0.13`. Add `-AllowDirtySource` for a local test build with uncommitted changes.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1
```

### New-MicrosoftStoreMsix.ps1

[platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1](../platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1)

Builds an unsigned Microsoft Store submission MSIX for OTP Harbor.

**Category** Distribution · **Channel** MicrosoftStore

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1 -IdentityName <string> -Publisher <string> -PublisherDisplayName <string> -Version <string> [-ProductVersion <string>] [-OutputDirectory <string>] [-PublishDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-IdentityName` | `string` | Yes | None declared | Pattern `'^[A-Za-z0-9][A-Za-z0-9.-]{1,48}[A-Za-z0-9]$'` |
| `-Publisher` | `string` | Yes | None declared | Pattern `'^CN=.+'` |
| `-PublisherDisplayName` | `string` | Yes | None declared |  |
| `-Version` | `string` | Yes | None declared | Pattern `'^[0-9]+\.[0-9]+\.[0-9]+\.0$'` |
| `-ProductVersion` | `string` | No | None declared | Pattern `'^\d+\.\d+\.\d+$'` |
| `-OutputDirectory` | `string` | No | None declared |  |
| `-PublishDirectory` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1 -IdentityName 'Legends77.OTPHarbor' -Publisher 'CN=84095A7C-6458-436E-ABF2-DC02311E25F9' -PublisherDisplayName 'Legends77' -Version '3.13.65535.0' -ProductVersion '3.0.13'
```

### Restore-StoreSubmissionState.ps1

[platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1](../platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1)

Restores and validates retained Store submission evidence for a retry without creating another submission.

**Category** Distribution · **Channel** MicrosoftStore

Requires PowerShell 7.0 or later.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1 [-ArtifactId <string>] [-RunId <string>] -CandidateDigest <string> [-StatePath <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ArtifactId` | `string` | No | None declared | When omitted, searches the current workflow run for prior Store state. |
| `-RunId` | `string` | No | None declared |  |
| `-CandidateDigest` | `string` | Yes | None declared |  |
| `-StatePath` | `string` | No | `'store-state.json'` |  |

**Example**

Use the retained state artifact, original run ID, and approved candidate digest.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1 -ArtifactId $env:ORIGINAL_STATE_ARTIFACT_ID -RunId $env:ORIGINAL_RUN -CandidateDigest $env:APPROVED_CANDIDATE_SHA256
```

### Save-StoreReleaseArtifact.ps1

[platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1](../platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1)

Retains the non-public Partner Center output of a successful desktop tag build locally.

**Category** Distribution · **Channel** MicrosoftStore

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1 -ReleaseTag <string> [-RunId <long>] [-VerifyOnly] [-ArtifactDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared | Pattern `'^v\d+\.\d+\.\d+$'` |
| `-RunId` | `long` | No | `0` | Range `0`, `[long]::MaxValue` |
| `-VerifyOnly` | `switch` | No | `$false` |  |
| `-ArtifactDirectory` | `string` | No | None declared |  |

**Example**

Ensure the tag is available locally and the authenticated GitHub CLI can read the original Actions run.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1 -ReleaseTag v3.0.13
```

### Set-PublicMicrosoftStoreVersion.ps1

[platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1](../platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1)

Updates or verifies the Microsoft Store version shown in public project metadata.

**Category** Distribution · **Channel** MicrosoftStore

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1 -PackageVersion <string> [-DisplayVersion <string>] [-RepositoryRoot <string>] [-Check] [-ResolveOnly]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PackageVersion` | `string` | Yes | None declared | Pattern `'^\d+\.\d+\.\d+\.0$'` |
| `-DisplayVersion` | `string` | No | None declared | Pattern `'^\d+\.\d+\.\d+$'` |
| `-RepositoryRoot` | `string` | No | `(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../../..')).Path` |  |
| `-Check` | `switch` | No | `$false` |  |
| `-ResolveOnly` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1 -PackageVersion '3.13.65535.0' -ResolveOnly
```

### Start-WindowsDevelopmentBuild.ps1

[platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1](../platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1)

Publishes and starts a local Windows Avalonia build of OTP Harbor.

**Category** Development · **Channel** None

```powershell
./platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1 [-Configuration <string>] [-Runtime <string>] [-OutputPath <string>] [-SelfContained] [-StopRunningInstance]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Configuration` | `string` | No | `"Release"` | Allowed values `"Debug"`, `"Release"` |
| `-Runtime` | `string` | No | `"win-x64"` |  |
| `-OutputPath` | `string` | No | None declared | Defaults to a configuration-specific folder under artifacts/windows/testing. |
| `-SelfContained` | `switch` | No | `$false` |  |
| `-StopRunningInstance` | `switch` | No | `$true` |  |

**Example**

```powershell
./platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1 -Configuration Debug -SelfContained
```

### New-WindowsMsi.ps1

[platforms/windows/scripts/packaging/New-WindowsMsi.ps1](../platforms/windows/scripts/packaging/New-WindowsMsi.ps1)

Builds the custom WiX Windows MSI installer for OTP Harbor.

**Category** Packaging · **Channel** None

```powershell
./platforms/windows/scripts/packaging/New-WindowsMsi.ps1 -PublishDirectory <string> -OutputDirectory <string> -ReleaseVersion <string> -ProductVersion <string> [-WixExecutable <string>] [-Culture <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |
| `-ReleaseVersion` | `string` | Yes | None declared | Pattern `'^\d+\.\d+\.\d+(?:-rc\d+)?$'` |
| `-ProductVersion` | `string` | Yes | None declared | Pattern `'^\d{1,3}\.\d{1,3}\.\d{1,5}$'` |
| `-WixExecutable` | `string` | No | `'wix'` |  |
| `-Culture` | `string` | No | `'en-us'` | Allowed values `'en-us'`, `'de-de'`, `'fr-fr'`, `'es-es'` |

**Example**

```powershell
./platforms/windows/scripts/packaging/New-WindowsMsi.ps1 -PublishDirectory 'artifacts/windows/publish' -OutputDirectory 'artifacts/windows/installer-test' -ReleaseVersion 3.0.13 -ProductVersion 3.0.13 -Culture en-us
```

### New-WindowsSetup.ps1

[platforms/windows/scripts/packaging/New-WindowsSetup.ps1](../platforms/windows/scripts/packaging/New-WindowsSetup.ps1)

Builds the custom Avalonia OTP Harbor setup around the validated Windows MSI.

**Category** Packaging · **Channel** None

```powershell
./platforms/windows/scripts/packaging/New-WindowsSetup.ps1 -MsiPath <string> -OutputDirectory <string> -ReleaseVersion <string> [-WixExecutable <string>] [-DotNetExecutable <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-MsiPath` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |
| `-ReleaseVersion` | `string` | Yes | None declared | Pattern `'^\d+\.\d+\.\d+(?:-rc\d+)?$'` |
| `-WixExecutable` | `string` | No | `'wix'` |  |
| `-DotNetExecutable` | `string` | No | `'dotnet'` |  |

**Example**

```powershell
./platforms/windows/scripts/packaging/New-WindowsSetup.ps1 -MsiPath 'artifacts/windows/installer-test/OTP-Harbor-windows-x64-3.0.13.msi' -OutputDirectory 'artifacts/windows/setup-test' -ReleaseVersion 3.0.13
```

### Apply-SignPathSignedPayload.ps1

[platforms/windows/scripts/release/Apply-SignPathSignedPayload.ps1](../platforms/windows/scripts/release/Apply-SignPathSignedPayload.ps1)

Applies a SignPath result to prepared Windows release directories.

**Category** Release · **Channel** None

```powershell
./platforms/windows/scripts/release/Apply-SignPathSignedPayload.ps1 -SignedRoot <string> -TargetDirectory <string[]> -ExpectedProductVersion <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SignedRoot` | `string` | Yes | None declared |  |
| `-TargetDirectory` | `string[]` | Yes | None declared |  |
| `-ExpectedProductVersion` | `string` | Yes | None declared | Pattern `'^\d+\.\d+\.\d+(?:-rc\d+)?$'` |

**Example**

Use the returned signed payload and the corresponding staged publish directory.

```powershell
./platforms/windows/scripts/release/Apply-SignPathSignedPayload.ps1 -SignedRoot 'artifacts/signpath/signed' -TargetDirectory 'artifacts/windows/publish' -ExpectedProductVersion 3.0.13
```

### Clear-DesktopDevelopmentAccounts.ps1

[platforms/windows/scripts/testing/Clear-DesktopDevelopmentAccounts.ps1](../platforms/windows/scripts/testing/Clear-DesktopDevelopmentAccounts.ps1)

Preserves a development account snapshot before clearing the Windows desktop development account store.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Clear-DesktopDevelopmentAccounts.ps1
```

**Example**

```powershell
./platforms/windows/scripts/testing/Clear-DesktopDevelopmentAccounts.ps1
```

### Fill-DesktopDevelopmentAccountsFromSnapshot.ps1

[platforms/windows/scripts/testing/Fill-DesktopDevelopmentAccountsFromSnapshot.ps1](../platforms/windows/scripts/testing/Fill-DesktopDevelopmentAccountsFromSnapshot.ps1)

Restores a development account snapshot into the Windows desktop test app after preserving current data.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Fill-DesktopDevelopmentAccountsFromSnapshot.ps1 [-Snapshot <string>] [-DesktopExecutable <string>] [-NoLaunch]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Snapshot` | `string` | No | None declared |  |
| `-DesktopExecutable` | `string` | No | None declared |  |
| `-NoLaunch` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/windows/scripts/testing/Fill-DesktopDevelopmentAccountsFromSnapshot.ps1
```

### Get-LatestIconPackCompatibilityAssets.ps1

[platforms/windows/scripts/testing/Get-LatestIconPackCompatibilityAssets.ps1](../platforms/windows/scripts/testing/Get-LatestIconPackCompatibilityAssets.ps1)

Downloads bounded icon-pack compatibility fixtures and records their versions and SHA-256 hashes.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Get-LatestIconPackCompatibilityAssets.ps1 -OutputDirectory <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputDirectory` | `string` | Yes | None declared |  |

**Example**

```powershell
./platforms/windows/scripts/testing/Get-LatestIconPackCompatibilityAssets.ps1 -OutputDirectory 'artifacts/testing/icon-compatibility'
```

### Invoke-StoreUpgradeTest.ps1

[platforms/windows/scripts/testing/Invoke-StoreUpgradeTest.ps1](../platforms/windows/scripts/testing/Invoke-StoreUpgradeTest.ps1)

Captures and verifies a synthetic Store v2-to-v3 upgrade in a clean test profile.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Invoke-StoreUpgradeTest.ps1 -Phase <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Phase` | `string` | Yes | None declared | Allowed values `'Initialize'`, `'CaptureV2'`, `'VerifyV3'` |

**Example**

Set `$storeTestKit` to the full path of a prepared Store upgrade test kit.

```powershell
& "$storeTestKit/Invoke-StoreUpgradeTest.ps1" -Phase Initialize
```

### Invoke-SyntheticV2UpgradeTest.ps1

[platforms/windows/scripts/testing/Invoke-SyntheticV2UpgradeTest.ps1](../platforms/windows/scripts/testing/Invoke-SyntheticV2UpgradeTest.ps1)

Seeds encrypted synthetic v2 data for migration by the real installed v3 app.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Invoke-SyntheticV2UpgradeTest.ps1 -Phase <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Phase` | `string` | Yes | None declared | Allowed values `'Seed'`, `'Verify'` |

**Example**

Set `$storeTestKit` to the full path of a prepared Store upgrade test kit on the disposable test profile.

```powershell
& "$storeTestKit/Invoke-SyntheticV2UpgradeTest.ps1" -Phase Seed
```

### Prepare-StoreUpgradeTestKit.ps1

[platforms/windows/scripts/testing/Prepare-StoreUpgradeTestKit.ps1](../platforms/windows/scripts/testing/Prepare-StoreUpgradeTestKit.ps1)

Prepares a portable, synthetic Windows Store v2-to-v3 acceptance kit.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Prepare-StoreUpgradeTestKit.ps1 [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputDirectory` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/windows/scripts/testing/Prepare-StoreUpgradeTestKit.ps1
```

### Start-OnboardingPreview.ps1

[platforms/windows/scripts/testing/Start-OnboardingPreview.ps1](../platforms/windows/scripts/testing/Start-OnboardingPreview.ps1)

Starts the desktop or Android debug app with the onboarding preview visible.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Start-OnboardingPreview.ps1 [-Target <string>] [-Theme <string>] [-Device <string>] [-Install]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Target` | `string` | No | `'Desktop'` | Allowed values `'Desktop'`, `'Mobile'` |
| `-Theme` | `string` | No | None declared | Allowed values `'Light'`, `'Dark'` |
| `-Device` | `string` | No | None declared |  |
| `-Install` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/windows/scripts/testing/Start-OnboardingPreview.ps1 -Target Desktop -Theme Light
```

### StoreUpgrade.Preflight.ps1

[platforms/windows/scripts/testing/StoreUpgrade.Preflight.ps1](../platforms/windows/scripts/testing/StoreUpgrade.Preflight.ps1)

Defines prerequisite checks for the Windows Store migration test scripts.

**Category** Testing · **Channel** None

```powershell
. ./platforms/windows/scripts/testing/StoreUpgrade.Preflight.ps1
```

**Example**

```powershell
. ./platforms/windows/scripts/testing/StoreUpgrade.Preflight.ps1
```

### StoreUpgrade.Testing.ps1

[platforms/windows/scripts/testing/StoreUpgrade.Testing.ps1](../platforms/windows/scripts/testing/StoreUpgrade.Testing.ps1)

Defines Windows Store migration test helpers for staging, vault paths, account evidence, and file safety.

**Category** Testing · **Channel** None

```powershell
. ./platforms/windows/scripts/testing/StoreUpgrade.Testing.ps1
```

**Example**

```powershell
. ./platforms/windows/scripts/testing/StoreUpgrade.Testing.ps1
```

### Test-StoreUpgradeTestKit.ps1

[platforms/windows/scripts/testing/Test-StoreUpgradeTestKit.ps1](../platforms/windows/scripts/testing/Test-StoreUpgradeTestKit.ps1)

Runs synthetic verifier regressions and test-kit script safety checks without accessing app data.

**Category** Testing · **Channel** None

```powershell
./platforms/windows/scripts/testing/Test-StoreUpgradeTestKit.ps1 [-ScriptsOnly]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ScriptsOnly` | `switch` | No | `$false` |  |

**Example**

```powershell
./platforms/windows/scripts/testing/Test-StoreUpgradeTestKit.ps1 -ScriptsOnly
```

## macOS

### Package-AvaloniaMacOS.ps1

[platforms/macos/scripts/packaging/Package-AvaloniaMacOS.ps1](../platforms/macos/scripts/packaging/Package-AvaloniaMacOS.ps1)

Packages an Avalonia macOS publish as an OTP Harbor application bundle.

**Category** Packaging · **Channel** None

```powershell
./platforms/macos/scripts/packaging/Package-AvaloniaMacOS.ps1 -PublishDirectory <string> -OutputDirectory <string> -ReleaseVersion <string> [-SigningIdentity <string>] [-NotaryKeychainProfile <string>] [-NotaryKeyPath <string>] [-NotaryKeyId <string>] [-NotaryIssuerId <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |
| `-ReleaseVersion` | `string` | Yes | None declared |  |
| `-SigningIdentity` | `string` | No | None declared |  |
| `-NotaryKeychainProfile` | `string` | No | None declared |  |
| `-NotaryKeyPath` | `string` | No | None declared |  |
| `-NotaryKeyId` | `string` | No | None declared |  |
| `-NotaryIssuerId` | `string` | No | None declared |  |

**Example**

```powershell
./platforms/macos/scripts/packaging/Package-AvaloniaMacOS.ps1 -PublishDirectory 'artifacts/macos/publish' -OutputDirectory 'artifacts/macos/package-example' -ReleaseVersion 3.0.13
```

## Shared

### Start-OTP-Harbor.ps1

[Start-OTP-Harbor.ps1](../Start-OTP-Harbor.ps1)

Updates, builds, and runs the latest safe OTP Harbor source checkout.

**Category** Development · **Channel** None

Requires a clean Git checkout for a fast-forward update. It restores or builds when needed before starting the desktop app.

```powershell
./Start-OTP-Harbor.ps1 [-Configuration <string>] [-Branch <string>] [-Remote <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Configuration` | `string` | No | `'Release'` | Allowed values `'Debug'`, `'Release'` |
| `-Branch` | `string` | No | `'master'` | Pattern `'^[A-Za-z0-9][A-Za-z0-9._/-]*$'` |
| `-Remote` | `string` | No | `'origin'` | Pattern `'^[A-Za-z0-9][A-Za-z0-9._-]*$'` |

**Example**

```powershell
./Start-OTP-Harbor.ps1
```

### build.ps1

[build.ps1](../build.ps1)

Builds the desktop application on its native host or builds the Android application locally.

**Category** Build · **Channel** None

- Execution host: Native Windows, Linux or macOS for desktop, or an Android SDK build host
- Required tools: PowerShell 7, pinned .NET SDK and Android workload when applicable
- CI compatibility: Non-interactive with the pinned toolchain

Requires PowerShell 7.0 or later.

```powershell
./build.ps1 -Platform <string> [-Configuration <string>] [-Force] [-Clean]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | Yes | None declared | Allowed values `'Windows'`, `'Linux'`, `'macOS'`, `'Android'` |
| `-Configuration` | `string` | No | `'Debug'` | Allowed values `'Debug'`, `'Release'` |
| `-Force` | `switch` | No | `$false` |  |
| `-Clean` | `switch` | No | `$false` |  |

**Example**

```powershell
./build.ps1 -Platform Windows
```

### Build.Common.ps1

[build/scripts/common/Build.Common.ps1](../build/scripts/common/Build.Common.ps1)

Defines shared helpers for content-verified build reuse and output validation.

**Category** Build · **Channel** None

```powershell
. ./build/scripts/common/Build.Common.ps1
```

**Example**

```powershell
. ./build/scripts/common/Build.Common.ps1
```

### LocalBuild.Common.ps1

[build/scripts/common/LocalBuild.Common.ps1](../build/scripts/common/LocalBuild.Common.ps1)

Resolves native desktop targets and reuses local development and test builds.

**Category** Build · **Channel** None

```powershell
. ./build/scripts/common/LocalBuild.Common.ps1
```

**Example**

```powershell
. ./build/scripts/common/LocalBuild.Common.ps1
```

### New-ReleaseArtifactManifest.ps1

[build/scripts/release/New-ReleaseArtifactManifest.ps1](../build/scripts/release/New-ReleaseArtifactManifest.ps1)

Creates the release artifact integrity and ownership manifest.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/New-ReleaseArtifactManifest.ps1 -ReleaseVersion <string> -SourceCommit <string> -ArtifactPath <string[]> -OutputPath <string> [-ReleaseProfile <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseVersion` | `string` | Yes | None declared |  |
| `-SourceCommit` | `string` | Yes | None declared |  |
| `-ArtifactPath` | `string[]` | Yes | None declared |  |
| `-OutputPath` | `string` | Yes | None declared |  |
| `-ReleaseProfile` | `string` | No | `"signed"` | Allowed values `"signed"`, `"unsigned-platform-preview"`, `"unsigned-preview"` |

**Example**

```powershell
./build/scripts/release/New-ReleaseArtifactManifest.ps1 -ReleaseVersion 3.0.13 -SourceCommit (git rev-parse HEAD) -ArtifactPath 'artifacts/release/OTP-Harbor-linux-x64-3.0.13.tar.gz','artifacts/release/otp-harbor_3.0.13_amd64.deb' -OutputPath 'artifacts/release/release-artifacts-v2.json'
```

### New-ReleaseCandidate.ps1

[build/scripts/release/New-ReleaseCandidate.ps1](../build/scripts/release/New-ReleaseCandidate.ps1)

Assembles verified release candidate metadata and payload inventory from the resolved plan and preparation job results.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/New-ReleaseCandidate.ps1 -NeedsJson <string> [-PlanPath <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-NeedsJson` | `string` | Yes | None declared |  |
| `-PlanPath` | `string` | No | `'release-plan.json'` |  |

**Example**

Run in the release job with the retained plan, downloaded platform artifacts, and the workflow job results.

```powershell
./build/scripts/release/New-ReleaseCandidate.ps1 -NeedsJson $env:GATE_RESULTS -PlanPath 'release-plan.json'
```

### Prepare-AvaloniaReleasePayload.ps1

[build/scripts/release/Prepare-AvaloniaReleasePayload.ps1](../build/scripts/release/Prepare-AvaloniaReleasePayload.ps1)

Sanitizes an Avalonia publish directory before release packaging.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/Prepare-AvaloniaReleasePayload.ps1 -PublishDirectory <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/release/Prepare-AvaloniaReleasePayload.ps1 -PublishDirectory 'artifacts/windows/publish'
```

### Prepare-DesktopReleaseMetadata.ps1

[build/scripts/release/Prepare-DesktopReleaseMetadata.ps1](../build/scripts/release/Prepare-DesktopReleaseMetadata.ps1)

Creates and verifies the desktop release inventory and prepares publication metadata and update feeds for the authorized release mode.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/Prepare-DesktopReleaseMetadata.ps1 -ReleaseTag <string> -SourceCommit <string> [-ValidateOnly] [-PrepareBridge]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |
| `-SourceCommit` | `string` | Yes | None declared |  |
| `-ValidateOnly` | `switch` | No | `$false` |  |
| `-PrepareBridge` | `switch` | No | `$false` |  |

**Example**

Run with the prepackaged desktop assets from the corresponding validation run.

```powershell
./build/scripts/release/Prepare-DesktopReleaseMetadata.ps1 -ReleaseTag v3.0.13 -SourceCommit $env:GITHUB_SHA -ValidateOnly
```

### Resolve-ReleasePlan.ps1

[build/scripts/release/Resolve-ReleasePlan.ps1](../build/scripts/release/Resolve-ReleasePlan.ps1)

Resolves release scope, versions, immutable source, and execution policy into the release plan used by GitHub Actions.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

Use the release workflow for normal release dispatch. The resolver expects the workflow's repository and ref context.

```powershell
./build/scripts/release/Resolve-ReleasePlan.ps1 -Scope <string> [-DesktopVersion <string>] [-AndroidVersion <string>] [-Mode <string>] [-StoreAction <string>] [-PrepareBridge] [-OutputPath <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Scope` | `string` | Yes | None declared | Allowed values `'desktop'`, `'mobile'`, `'all'` |
| `-DesktopVersion` | `string` | No | `'auto'` |  |
| `-AndroidVersion` | `string` | No | `'auto'` |  |
| `-Mode` | `string` | No | `'approval'` | Allowed values `'validate'`, `'approval'`, `'automatic'` |
| `-StoreAction` | `string` | No | `'prepare'` | Allowed values `'prepare'`, `'submit'` |
| `-PrepareBridge` | `switch` | No | `$false` |  |
| `-OutputPath` | `string` | No | `'release-plan.json'` |  |

**Example**

Run in the GitHub Actions repository and ref context.

```powershell
./build/scripts/release/Resolve-ReleasePlan.ps1 -Scope all -DesktopVersion auto -AndroidVersion auto -Mode validate -StoreAction prepare
```

### Set-PackageUpdatePolicy.ps1

[build/scripts/release/Set-PackageUpdatePolicy.ps1](../build/scripts/release/Set-PackageUpdatePolicy.ps1)

Sets the auto-update policy embedded in a packaged OTP Harbor application.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/Set-PackageUpdatePolicy.ps1 -PackageDirectory <string> -DistributionMode <string> -Channel <string> [-AppcastUrl <string>] [-UpdatePublicKey <string>] [-DisableUpdates]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PackageDirectory` | `string` | Yes | None declared |  |
| `-DistributionMode` | `string` | Yes | None declared | Allowed values `"direct"`, `"package-manager"`, `"store"` |
| `-Channel` | `string` | Yes | None declared | Allowed values `"stable"`, `"rc"` |
| `-AppcastUrl` | `string` | No | None declared |  |
| `-UpdatePublicKey` | `string` | No | None declared |  |
| `-DisableUpdates` | `switch` | No | `$false` |  |

**Example**

```powershell
./build/scripts/release/Set-PackageUpdatePolicy.ps1 -PackageDirectory 'artifacts/windows/publish' -DistributionMode store -Channel stable -DisableUpdates
```

### Test-CandidateOrigin.ps1

[build/scripts/release/Test-CandidateOrigin.ps1](../build/scripts/release/Test-CandidateOrigin.ps1)

Verifies the retained release candidate's trusted GitHub Actions origin and artifact digest.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/Test-CandidateOrigin.ps1 -RunId <string> -ArtifactId <string> -Digest <string> [-ReadOnly]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-RunId` | `string` | Yes | None declared |  |
| `-ArtifactId` | `string` | Yes | None declared |  |
| `-Digest` | `string` | Yes | None declared |  |
| `-ReadOnly` | `switch` | No | `$false` |  |

**Example**

Use the original release run, candidate artifact ID, and approved SHA-256 digest.

```powershell
./build/scripts/release/Test-CandidateOrigin.ps1 -RunId $env:ORIGINAL_RUN -ArtifactId $env:ORIGINAL_ARTIFACT -Digest $env:ORIGINAL_DIGEST -ReadOnly
```

### Test-ProductionCandidate.ps1

[build/scripts/release/Test-ProductionCandidate.ps1](../build/scripts/release/Test-ProductionCandidate.ps1)

Validates the final platform candidate metadata, package identities, and applicable signing or update-feed evidence.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

Expects candidate.json and the candidate-payload directory in the working directory.

```powershell
./build/scripts/release/Test-ProductionCandidate.ps1 -Family <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Family` | `string` | Yes | None declared | Allowed values `'desktop'`, `'android'` |

**Example**

Run with `candidate.json` and `candidate-payload` in the current working directory.

```powershell
./build/scripts/release/Test-ProductionCandidate.ps1 -Family desktop
```

### Test-ReleaseEnvironment.ps1

[build/scripts/release/Test-ReleaseEnvironment.ps1](../build/scripts/release/Test-ReleaseEnvironment.ps1)

Checks that a GitHub deployment environment satisfies the expected ref and approval rules.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/Test-ReleaseEnvironment.ps1 -EnvironmentJson <string> -DeploymentPoliciesJson <string> [-RequireApproval]
./build/scripts/release/Test-ReleaseEnvironment.ps1 -Name <string> [-RequireApproval]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-EnvironmentJson` | `string` | In Data | None declared |  |
| `-DeploymentPoliciesJson` | `string` | In Data | None declared |  |
| `-Name` | `string` | In Remote | None declared | Pattern `'^[a-z][a-z0-9-]*$'` |
| `-RequireApproval` | `switch` | No | `$false` |  |

**Example**

Run from the trusted `master` workflow with read access to deployment policy.

```powershell
./build/scripts/release/Test-ReleaseEnvironment.ps1 -Name release-production -RequireApproval
```

### Test-ReleaseTagProtection.ps1

[build/scripts/release/Test-ReleaseTagProtection.ps1](../build/scripts/release/Test-ReleaseTagProtection.ps1)

Checks whether the selected release tag namespaces have active repository ruleset protection.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/Test-ReleaseTagProtection.ps1 -Scope <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Scope` | `string` | Yes | None declared | Allowed values `'desktop'`, `'mobile'`, `'all'` |

**Example**

Run with `GITHUB_REPOSITORY` set and a GitHub CLI session that can inspect repository rulesets.

```powershell
./build/scripts/release/Test-ReleaseTagProtection.ps1 -Scope all
```

### Generate-AvaloniaAppcast.ps1

[build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1](../build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1)

Generates and signs the Avalonia update appcast for release artifacts.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1 -ManifestPath <string> -ArtifactDirectory <string> -BaseDownloadUrl <string> -PrivateKeyPath <string> -PublicKeyPath <string> -ExpectedPublicKey <string> -OutputDirectory <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ManifestPath` | `string` | Yes | None declared |  |
| `-ArtifactDirectory` | `string` | Yes | None declared |  |
| `-BaseDownloadUrl` | `string` | Yes | None declared |  |
| `-PrivateKeyPath` | `string` | Yes | None declared |  |
| `-PublicKeyPath` | `string` | Yes | None declared |  |
| `-ExpectedPublicKey` | `string` | Yes | None declared |  |
| `-OutputDirectory` | `string` | Yes | None declared |  |

**Example**

Supply the appcast signing key paths and expected public key through the authorized signing setup.

```powershell
./build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1 -ManifestPath 'artifacts/release/release-artifacts-v2.json' -ArtifactDirectory 'artifacts/release' -BaseDownloadUrl 'https://github.com/Legends/otp-harbor/releases/download/v3.0.13/' -PrivateKeyPath $env:OTP_APPCAST_PRIVATE_KEY_FILE -PublicKeyPath $env:OTP_APPCAST_PUBLIC_KEY_FILE -ExpectedPublicKey $env:OTP_APPCAST_EXPECTED_PUBLIC_KEY -OutputDirectory 'artifacts/release/appcast'
```

### Get-NetSparkleBridgeFeed.ps1

[build/scripts/release/netsparkle/Get-NetSparkleBridgeFeed.ps1](../build/scripts/release/netsparkle/Get-NetSparkleBridgeFeed.ps1)

Downloads the immutable NetSparkle bridge feed and manifest from GitHub and verifies their asset identity and integrity.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/netsparkle/Get-NetSparkleBridgeFeed.ps1 -Directory <string> [-Compare]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Directory` | `string` | Yes | None declared |  |
| `-Compare` | `switch` | No | `$false` |  |

**Example**

Run with the trusted GitHub release repository context and a GitHub CLI session.

```powershell
./build/scripts/release/netsparkle/Get-NetSparkleBridgeFeed.ps1 -Directory 'artifacts/release/bridge-feed'
```

### Get-NetSparkleReleasePolicy.ps1

[build/scripts/release/netsparkle/Get-NetSparkleReleasePolicy.ps1](../build/scripts/release/netsparkle/Get-NetSparkleReleasePolicy.ps1)

Loads and validates the repository's NetSparkle transition policy for release jobs.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/netsparkle/Get-NetSparkleReleasePolicy.ps1
```

**Example**

```powershell
./build/scripts/release/netsparkle/Get-NetSparkleReleasePolicy.ps1
```

### Select-PublishedUpdateFeed.ps1

[build/scripts/release/netsparkle/Select-PublishedUpdateFeed.ps1](../build/scripts/release/netsparkle/Select-PublishedUpdateFeed.ps1)

Selects the newest published release that has a complete signed appcast.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/netsparkle/Select-PublishedUpdateFeed.ps1 -ReleasesJsonPath <string> [-BridgeTag <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleasesJsonPath` | `string` | Yes | None declared |  |
| `-BridgeTag` | `string` | No | None declared | Pattern `'^v\d+\.\d+\.\d+$'` |

**Example**

Use a saved GitHub Releases API response.

```powershell
./build/scripts/release/netsparkle/Select-PublishedUpdateFeed.ps1 -ReleasesJsonPath 'artifacts/release/github-releases.json'
```

### Test-AvaloniaAppcast.ps1

[build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1](../build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1)

Validates a generated Avalonia appcast against its release manifest.

**Category** Release · **Channel** None

```powershell
./build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1 -AppcastPath <string> -ManifestPath <string> -BaseDownloadUrl <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-AppcastPath` | `string` | Yes | None declared |  |
| `-ManifestPath` | `string` | Yes | None declared |  |
| `-BaseDownloadUrl` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1 -AppcastPath 'artifacts/release/appcast-v2.xml' -ManifestPath 'artifacts/release/release-artifacts-v2.json' -BaseDownloadUrl 'https://github.com/Legends/otp-harbor/releases/download/v3.0.13/'
```

### Test-NetSparkleCustody.ps1

[build/scripts/release/netsparkle/Test-NetSparkleCustody.ps1](../build/scripts/release/netsparkle/Test-NetSparkleCustody.ps1)

Verifies that a protected signing environment controls the expected NetSparkle key using a challenge signature.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

Runs in the trusted Linux custody workflow on master. It uses protected signing credentials.

```powershell
./build/scripts/release/netsparkle/Test-NetSparkleCustody.ps1 -Identity <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Identity` | `string` | Yes | None declared | Allowed values `'original'`, `'replacement'` |

**Example**

Run in the trusted signing workflow with the original key's protected credentials.

```powershell
./build/scripts/release/netsparkle/Test-NetSparkleCustody.ps1 -Identity original
```

### Test-NetSparkleDesktopBundle.ps1

[build/scripts/release/netsparkle/Test-NetSparkleDesktopBundle.ps1](../build/scripts/release/netsparkle/Test-NetSparkleDesktopBundle.ps1)

Verifies a desktop candidate's signed NetSparkle feed, manifest, and packaged payload against release policy.

**Category** Release · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/release/netsparkle/Test-NetSparkleDesktopBundle.ps1 -Directory <string> -ReleaseTag <string> [-PrepareBridge]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Directory` | `string` | Yes | None declared |  |
| `-ReleaseTag` | `string` | Yes | None declared |  |
| `-PrepareBridge` | `switch` | No | `$false` |  |

**Example**

```powershell
./build/scripts/release/netsparkle/Test-NetSparkleDesktopBundle.ps1 -Directory 'artifacts/release/desktop-candidate' -ReleaseTag v3.0.13
```

### Measure-M3Target.ps1

[build/scripts/validation/Measure-M3Target.ps1](../build/scripts/validation/Measure-M3Target.ps1)

Measures the M3 desktop performance and package-size targets.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Measure-M3Target.ps1 -PackageDirectory <string> -ExecutableName <string> -OutputPath <string> [-Iterations <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PackageDirectory` | `string` | Yes | None declared |  |
| `-ExecutableName` | `string` | Yes | None declared |  |
| `-OutputPath` | `string` | Yes | None declared |  |
| `-Iterations` | `int` | No | `10` | Range `3`, `50` |

**Example**

```powershell
./build/scripts/validation/Measure-M3Target.ps1 -PackageDirectory 'artifacts/windows/m3-package' -ExecutableName 'TOTP.UI.Avalonia.Desktop.exe' -OutputPath 'artifacts/windows/m3-measurement-win-x64.json'
```

### Package-M3Target.ps1

[build/scripts/validation/Package-M3Target.ps1](../build/scripts/validation/Package-M3Target.ps1)

Stages a platform-specific package for M3 performance measurement.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Package-M3Target.ps1 -PublishDirectory <string> -RuntimeIdentifier <string> -OutputDirectory <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | Yes | None declared |  |
| `-RuntimeIdentifier` | `string` | Yes | None declared | Allowed values `"win-x64"`, `"linux-x64"`, `"osx-arm64"` |
| `-OutputDirectory` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/validation/Package-M3Target.ps1 -PublishDirectory 'artifacts/windows/publish' -RuntimeIdentifier win-x64 -OutputDirectory 'artifacts/windows/m3-package'
```

### Test-BrandAssetPolicy.ps1

[build/scripts/validation/Test-BrandAssetPolicy.ps1](../build/scripts/validation/Test-BrandAssetPolicy.ps1)

Fails closed when shipped desktop assets or brand-icon safeguards diverge from policy.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-BrandAssetPolicy.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-BrandAssetPolicy.ps1
```

### Test-BuildReuse.ps1

[build/scripts/validation/Test-BuildReuse.ps1](../build/scripts/validation/Test-BuildReuse.ps1)

Tests the shared PowerShell build cache's input, output, failure, and reuse behavior with fixtures.

**Category** Validation · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./build/scripts/validation/Test-BuildReuse.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-BuildReuse.ps1
```

### Test-BuildScriptCoverage.ps1

[build/scripts/validation/Test-BuildScriptCoverage.ps1](../build/scripts/validation/Test-BuildScriptCoverage.ps1)

Checks that build-capable scripts use the shared build reuse helpers or a documented exception.

**Category** Validation · **Channel** None

Requires PowerShell 5.1 or later.

```powershell
./build/scripts/validation/Test-BuildScriptCoverage.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-BuildScriptCoverage.ps1
```

### Test-Ed25519Signature.ps1

[build/scripts/validation/Test-Ed25519Signature.ps1](../build/scripts/validation/Test-Ed25519Signature.ps1)

Verifies a detached Ed25519 signature against the supplied file and public key.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/validation/Test-Ed25519Signature.ps1 -FilePath <string> -SignaturePath <string> -PublicKey <string>
./build/scripts/validation/Test-Ed25519Signature.ps1 -FilePath <string> -SignatureText <string> -PublicKey <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-FilePath` | `string` | Yes | None declared |  |
| `-SignaturePath` | `string` | In File | None declared |  |
| `-SignatureText` | `string` | In Text | None declared |  |
| `-PublicKey` | `string` | Yes | None declared |  |

**Example**

Set the public key to the trusted verification pin for this feed.

```powershell
./build/scripts/validation/Test-Ed25519Signature.ps1 -FilePath 'artifacts/release/appcast-v2.xml' -SignaturePath 'artifacts/release/appcast-v2.xml.signature' -PublicKey $env:OTP_APPCAST_EXPECTED_PUBLIC_KEY
```

### Test-LocalDeveloperCommands.ps1

[build/scripts/validation/Test-LocalDeveloperCommands.ps1](../build/scripts/validation/Test-LocalDeveloperCommands.ps1)

Checks root developer command dispatch, cache behavior and exit codes with a synthetic SDK.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/validation/Test-LocalDeveloperCommands.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-LocalDeveloperCommands.ps1
```

### Test-LocalizationPackaging.ps1

[build/scripts/validation/Test-LocalizationPackaging.ps1](../build/scripts/validation/Test-LocalizationPackaging.ps1)

Checks shared localization binaries in a published application or Android APK.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-LocalizationPackaging.ps1 [-PublishDirectory <string>] [-AndroidApkPath <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PublishDirectory` | `string` | No | None declared |  |
| `-AndroidApkPath` | `string` | No | None declared |  |

**Example**

```powershell
./build/scripts/validation/Test-LocalizationPackaging.ps1 -PublishDirectory 'artifacts/windows/publish'
```

### Test-LocalizationResources.ps1

[build/scripts/validation/Test-LocalizationResources.ps1](../build/scripts/validation/Test-LocalizationResources.ps1)

Validates completeness and format safety of every localized resource set.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-LocalizationResources.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-LocalizationResources.ps1
```

### Test-M3MeasurementBudget.ps1

[build/scripts/validation/Test-M3MeasurementBudget.ps1](../build/scripts/validation/Test-M3MeasurementBudget.ps1)

Enforces the automated M3 performance budgets.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-M3MeasurementBudget.ps1 -ReportPath <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReportPath` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/validation/Test-M3MeasurementBudget.ps1 -ReportPath 'artifacts/windows/m3-measurement-win-x64.json'
```

### Test-NativePackageDependencies.ps1

[build/scripts/validation/Test-NativePackageDependencies.ps1](../build/scripts/validation/Test-NativePackageDependencies.ps1)

Validates native runtime contents for a platform package.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-NativePackageDependencies.ps1 -PackageDirectory <string> -RuntimeIdentifier <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-PackageDirectory` | `string` | Yes | None declared |  |
| `-RuntimeIdentifier` | `string` | Yes | None declared | Allowed values `"win-x64"`, `"linux-x64"`, `"osx-arm64"` |

**Example**

```powershell
./build/scripts/validation/Test-NativePackageDependencies.ps1 -PackageDirectory 'artifacts/windows/m3-package' -RuntimeIdentifier win-x64
```

### Test-NuGetVulnerabilities.ps1

[build/scripts/validation/Test-NuGetVulnerabilities.ps1](../build/scripts/validation/Test-NuGetVulnerabilities.ps1)

Audits all solution packages for known NuGet vulnerabilities.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-NuGetVulnerabilities.ps1 -SolutionPath <string> -OutputPath <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SolutionPath` | `string` | Yes | None declared |  |
| `-OutputPath` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/validation/Test-NuGetVulnerabilities.ps1 -SolutionPath './OtpHarbor.sln' -OutputPath 'artifacts/nuget-vulnerabilities.json'
```

### Test-ReleaseArtifactManifest.ps1

[build/scripts/validation/Test-ReleaseArtifactManifest.ps1](../build/scripts/validation/Test-ReleaseArtifactManifest.ps1)

Validates a release artifact manifest and the files it describes.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-ReleaseArtifactManifest.ps1 -ManifestPath <string> -ArtifactDirectory <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ManifestPath` | `string` | Yes | None declared |  |
| `-ArtifactDirectory` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/validation/Test-ReleaseArtifactManifest.ps1 -ManifestPath 'artifacts/release/release-artifacts-v2.json' -ArtifactDirectory 'artifacts/release'
```

### Test-ReleaseGate.ps1

[build/scripts/validation/Test-ReleaseGate.ps1](../build/scripts/validation/Test-ReleaseGate.ps1)

Evaluates preparation job results and rejects a mandatory release job that did not succeed.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/validation/Test-ReleaseGate.ps1 -NeedsJson <string> -Required <string[]> [-Optional <string[]>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-NeedsJson` | `string` | Yes | None declared |  |
| `-Required` | `string[]` | Yes | None declared |  |
| `-Optional` | `string[]` | No | `@()` |  |

**Example**

```powershell
./build/scripts/validation/Test-ReleaseGate.ps1 -NeedsJson '{"validation":{"result":"success"},"security":{"result":"success"}}' -Required validation,security
```

### Test-ReleaseSource.ps1

[build/scripts/validation/Test-ReleaseSource.ps1](../build/scripts/validation/Test-ReleaseSource.ps1)

Checks the stable release identifier and trusted source commit before release packaging or publication.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./build/scripts/validation/Test-ReleaseSource.ps1 -ReleaseTag <string> -SourceCommit <string>
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-ReleaseTag` | `string` | Yes | None declared |  |
| `-SourceCommit` | `string` | Yes | None declared |  |

**Example**

```powershell
./build/scripts/validation/Test-ReleaseSource.ps1 -ReleaseTag v3.0.13 -SourceCommit (git rev-parse HEAD)
```

### Test-RepositoryLicensePolicy.ps1

[build/scripts/validation/Test-RepositoryLicensePolicy.ps1](../build/scripts/validation/Test-RepositoryLicensePolicy.ps1)

Fails closed when OTP Harbor's GPL-3.0-only licensing posture drifts.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-RepositoryLicensePolicy.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-RepositoryLicensePolicy.ps1
```

### Test-SourceLauncher.ps1

[build/scripts/validation/Test-SourceLauncher.ps1](../build/scripts/validation/Test-SourceLauncher.ps1)

Regression-tests the source launcher update and build decision rules.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-SourceLauncher.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-SourceLauncher.ps1
```

### Test-UnsignedPreviewReleasePolicy.ps1

[build/scripts/validation/Test-UnsignedPreviewReleasePolicy.ps1](../build/scripts/validation/Test-UnsignedPreviewReleasePolicy.ps1)

Regression-tests update policy and manifests for unsigned preview releases.

**Category** Validation · **Channel** None

```powershell
./build/scripts/validation/Test-UnsignedPreviewReleasePolicy.ps1
```

**Example**

```powershell
./build/scripts/validation/Test-UnsignedPreviewReleasePolicy.ps1
```

### Create-RequestedComposites.ps1

[marketing/scripts/Create-RequestedComposites.ps1](../marketing/scripts/Create-RequestedComposites.ps1)

Creates the requested marketing image composites from the existing capture assets.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Create-RequestedComposites.ps1
```

**Example**

```powershell
./marketing/scripts/Create-RequestedComposites.ps1
```

### Generate-MarketingAssets.ps1

[marketing/scripts/Generate-MarketingAssets.ps1](../marketing/scripts/Generate-MarketingAssets.ps1)

Generates the website and store campaign assets from reviewed synthetic captures.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Generate-MarketingAssets.ps1 [-Platform <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | No | `'all'` | Allowed values `'all'`, `'desktop'`, `'android'` |

**Example**

```powershell
./marketing/scripts/Generate-MarketingAssets.ps1 -Platform desktop
```

### Import-MarketingCapture.ps1

[marketing/scripts/Import-MarketingCapture.ps1](../marketing/scripts/Import-MarketingCapture.ps1)

Imports a reviewed screenshot into the marketing capture set for the selected platform, theme, and screen.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Import-MarketingCapture.ps1 -Source <string> -Platform <string> -Theme <string> -Screen <string> [-Replace]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Source` | `string` | Yes | None declared |  |
| `-Platform` | `string` | Yes | None declared | Allowed values `'desktop'`, `'android'` |
| `-Theme` | `string` | Yes | None declared | Allowed values `'light'`, `'dark'` |
| `-Screen` | `string` | Yes | None declared | Pattern `'^[a-z0-9]+(-[a-z0-9]+)*$'` |
| `-Replace` | `switch` | No | `$false` |  |

**Example**

```powershell
./marketing/scripts/Import-MarketingCapture.ps1 -Source 'marketing/store-capture.png' -Platform desktop -Theme light -Screen account-list
```

### Prepare-DemoData.ps1

[marketing/scripts/Prepare-DemoData.ps1](../marketing/scripts/Prepare-DemoData.ps1)

Generates synthetic marketing data and verifies that the application can import the generated icon pack.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Prepare-DemoData.ps1
```

**Example**

```powershell
./marketing/scripts/Prepare-DemoData.ps1
```

### Validate-MarketingAssets.ps1

[marketing/scripts/Validate-MarketingAssets.ps1](../marketing/scripts/Validate-MarketingAssets.ps1)

Validates marketing assets and optionally requires the capture set to be present.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/Validate-MarketingAssets.ps1 [-RequireCaptures] [-PythonExecutable <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-RequireCaptures` | `switch` | No | `$false` |  |
| `-PythonExecutable` | `string` | No | `'python'` |  |

**Example**

```powershell
./marketing/scripts/Validate-MarketingAssets.ps1
```

### Generate-AdditionalLanguageFlags.ps1

[marketing/scripts/assets/Generate-AdditionalLanguageFlags.ps1](../marketing/scripts/assets/Generate-AdditionalLanguageFlags.ps1)

Generates the additional desktop language-flag PNG assets.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/assets/Generate-AdditionalLanguageFlags.ps1 [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputDirectory` | `string` | No | `'src/ui/OtpHarbor.UI.Avalonia.Shared/Assets/flags'` |  |

**Example**

```powershell
./marketing/scripts/assets/Generate-AdditionalLanguageFlags.ps1
```

### Generate-AppIcon.ps1

[marketing/scripts/assets/Generate-AppIcon.ps1](../marketing/scripts/assets/Generate-AppIcon.ps1)

Builds the Windows and PNG application-icon assets from a source image.

**Category** Marketing · **Channel** None

```powershell
./marketing/scripts/assets/Generate-AppIcon.ps1 [-SourcePath <string>] [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-SourcePath` | `string` | No | `(Join-Path $PSScriptRoot '../../../src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png')` |  |
| `-OutputDirectory` | `string` | No | `(Join-Path $PSScriptRoot '../../../src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons')` |  |

**Example**

```powershell
./marketing/scripts/assets/Generate-AppIcon.ps1
```

### package.ps1

[package.ps1](../package.ps1)

Creates a local diagnostic APK, MSIX, Flatpak, DEB or portable Linux archive.

**Category** Packaging · **Channel** None

- Execution host: Windows for MSIX and APK, Linux x64 for DEB/tar.gz, Linux or WSL for Flatpak
- Modifies remote system: No
- Requires signing credentials: Android local test signing only. The diagnostic MSIX is unsigned.

Requires PowerShell 7.0 or later.

```powershell
./package.ps1 -Platform <string> -Format <string> [-Version <string>] [-Force] [-Offline]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | Yes | None declared | Allowed values `'Windows'`, `'Linux'`, `'Android'` |
| `-Format` | `string` | Yes | None declared | Allowed values `'Msix'`, `'Deb'`, `'Tarball'`, `'Flatpak'`, `'Apk'` · Windows Msix, Linux Deb/Tarball/Flatpak, or Android Apk. |
| `-Version` | `string` | No | `'1.0.0'` | Pattern `'^(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*)$'` · Diagnostic version for DEB and tar.gz only. |
| `-Force` | `switch` | No | `$false` |  |
| `-Offline` | `switch` | No | `$false` | Flatpak only, using prepared caches. |

**Example**

```powershell
./package.ps1 -Platform Linux -Format Deb
```

### release.ps1

[release.ps1](../release.ps1)

Previews the selected release channel and next version from the local Git tags.

**Category** Release · **Channel** None

- Required tools: PowerShell 7, Python 3 and Git
- Modifies remote system: No, reads only HEAD and local tags
- Requires signing credentials: No

Requires PowerShell 7.0 or later.

```powershell
./release.ps1 -Platform <string> -Channel <string> [-Version <string>] [-WhatIf]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | Yes | None declared | Allowed values `'Windows'`, `'Linux'`, `'Android'` |
| `-Channel` | `string` | Yes | None declared | Allowed values `'MicrosoftStore'`, `'GitHub'`, `'FDroid'` · Windows MicrosoftStore, Linux GitHub, or Android GitHub/FDroid. |
| `-Version` | `string` | No | `'auto'` | Pattern `'^(auto\|(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*)\.(0\|[1-9][0-9]*))$'` |
| `-WhatIf` | `switch` | No | `$false` | Required for the local preview. Production execution uses the protected workflow. |

**Example**

```powershell
./release.ps1 -Platform Android -Channel GitHub -WhatIf
```

### run.ps1

[run.ps1](../run.ps1)

Runs the native desktop application or installs and launches Android Debug on a selected test device.

**Category** Development · **Channel** None

- Execution host: Native graphical desktop session, or Windows for Android
- Target environment: Native desktop, authorized emulator or authorized physical phone
- Modifies remote system: Android only, installs and launches the Debug APK on the selected target
- Requires signing credentials: Android development key only

Requires PowerShell 7.0 or later.

```powershell
./run.ps1 -Platform <string> [-Environment <string>] [-Configuration <string>] [-Device <string>] [-Force] [-Clean]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | Yes | None declared | Allowed values `'Windows'`, `'Linux'`, `'macOS'`, `'Android'` |
| `-Environment` | `string` | No | `'Native'` | Allowed values `'Native'`, `'Emulator'`, `'Phone'` |
| `-Configuration` | `string` | No | `'Debug'` | Allowed values `'Debug'`, `'Release'` |
| `-Device` | `string` | No | None declared | An exact authorized ADB transport for the requested target type. Required when multiple matching transports exist. |
| `-Force` | `switch` | No | `$false` |  |
| `-Clean` | `switch` | No | `$false` |  |

**Example**

```powershell
./run.ps1 -Platform Android -Environment Emulator -Device emulator-5554
```

### Publish-LocalPreview.ps1

[site/scripts/Publish-LocalPreview.ps1](../site/scripts/Publish-LocalPreview.ps1)

Stages the marketing website preview and optionally serves it locally.

**Category** Website · **Channel** None

```powershell
./site/scripts/Publish-LocalPreview.ps1 [-Port <int>] [-NoServe] [-PythonExecutable <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Port` | `int` | No | `8765` |  |
| `-NoServe` | `switch` | No | `$false` |  |
| `-PythonExecutable` | `string` | No | `'python'` |  |

**Example**

```powershell
./site/scripts/Publish-LocalPreview.ps1 -NoServe
```

### Test-PublicWebsite.ps1

[site/scripts/Test-PublicWebsite.ps1](../site/scripts/Test-PublicWebsite.ps1)

Validates the public website, SEO metadata, and deployment assets.

**Category** Website · **Channel** None

```powershell
./site/scripts/Test-PublicWebsite.ps1
```

**Example**

```powershell
./site/scripts/Test-PublicWebsite.ps1
```

### test.ps1

[test.ps1](../test.ps1)

Runs host-supported desktop tests or Android headless regression tests, reusing verified builds.

**Category** Testing · **Channel** None

- Execution host: Native Windows, Linux or macOS
- CI compatibility: Non-interactive on supported hosts

Requires PowerShell 7.0 or later.

```powershell
./test.ps1 [-Platform <string>] [-Environment <string>] [-Configuration <string>] [-Filter <string>] [-Force] [-Clean]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Platform` | `string` | No | `'All'` | Allowed values `'All'`, `'Windows'`, `'Linux'`, `'macOS'`, `'Android'` · All runs the host-supported suites. Android runs the Android headless subset. |
| `-Environment` | `string` | No | `'Native'` | Allowed values `'Native'`, `'AntiX'` · AntiX requires a native antiX Linux system. |
| `-Configuration` | `string` | No | `'Debug'` | Allowed values `'Debug'`, `'Release'` |
| `-Filter` | `string` | No | None declared |  |
| `-Force` | `switch` | No | `$false` |  |
| `-Clean` | `switch` | No | `$false` |  |

**Example**

```powershell
./test.ps1 -Platform All
```

### Generate-BrandAccountFixture.ps1

[testing/scripts/accounts/Generate-BrandAccountFixture.ps1](../testing/scripts/accounts/Generate-BrandAccountFixture.ps1)

Generates synthetic test accounts whose issuer names match the supplied icon pack.

**Category** Testing · **Channel** None

```powershell
./testing/scripts/accounts/Generate-BrandAccountFixture.ps1 -IconPackPath <string> [-OutputPath <string>] [-Count <int>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-IconPackPath` | `string` | Yes | None declared |  |
| `-OutputPath` | `string` | No | None declared |  |
| `-Count` | `int` | No | `600` | Range `1`, `5000` |

**Example**

```powershell
./testing/scripts/accounts/Generate-BrandAccountFixture.ps1 -IconPackPath 'artifacts/testing/otp-harbor.icons.otphicons' -Count 20
```

### Generate-ProminentPlatformAccountFixture.ps1

[testing/scripts/accounts/Generate-ProminentPlatformAccountFixture.ps1](../testing/scripts/accounts/Generate-ProminentPlatformAccountFixture.ps1)

Generates a deterministic synthetic account fixture from a pinned Tranco domain ranking.

**Category** Testing · **Channel** None

```powershell
./testing/scripts/accounts/Generate-ProminentPlatformAccountFixture.ps1 [-OutputPath <string>] [-Count <int>] [-TrancoListId <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputPath` | `string` | No | None declared |  |
| `-Count` | `int` | No | `500` | Range `1`, `5000` |
| `-TrancoListId` | `string` | No | `"Y83YG"` |  |

**Example**

```powershell
./testing/scripts/accounts/Generate-ProminentPlatformAccountFixture.ps1
```

### DevelopmentAccountSnapshot.Common.ps1

[testing/scripts/common/DevelopmentAccountSnapshot.Common.ps1](../testing/scripts/common/DevelopmentAccountSnapshot.Common.ps1)

Defines shared routines for encrypted test-account snapshots and guarded desktop and Android transfers.

**Category** Testing · **Channel** None

```powershell
. ./testing/scripts/common/DevelopmentAccountSnapshot.Common.ps1
```

**Example**

```powershell
. ./testing/scripts/common/DevelopmentAccountSnapshot.Common.ps1
```

### Testing.Common.ps1

[testing/scripts/common/Testing.Common.ps1](../testing/scripts/common/Testing.Common.ps1)

Defines shared helpers for locating the checkout, resolving testing-script paths, and creating filtered Linux VM source archives.

**Category** Testing · **Channel** None

```powershell
. ./testing/scripts/common/Testing.Common.ps1
```

**Example**

```powershell
. ./testing/scripts/common/Testing.Common.ps1
```

### Prepare-V3ReleasePhysicalTestKit.ps1

[testing/scripts/scenarios/Prepare-V3ReleasePhysicalTestKit.ps1](../testing/scripts/scenarios/Prepare-V3ReleasePhysicalTestKit.ps1)

Builds a local synthetic-data kit for v3 physical acceptance.

**Category** Testing · **Channel** None

```powershell
./testing/scripts/scenarios/Prepare-V3ReleasePhysicalTestKit.ps1 [-OutputDirectory <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-OutputDirectory` | `string` | No | `'artifacts/shared/testing/v3-release-physical'` |  |

**Example**

```powershell
./testing/scripts/scenarios/Prepare-V3ReleasePhysicalTestKit.ps1
```

### Test-TestingScriptLayout.ps1

[testing/scripts/validation/Test-TestingScriptLayout.ps1](../testing/scripts/validation/Test-TestingScriptLayout.ps1)

Checks PowerShell syntax, script-relative references, and repository root discovery without running the inventoried scripts.

**Category** Validation · **Channel** None

```powershell
./testing/scripts/validation/Test-TestingScriptLayout.ps1
```

**Example**

```powershell
./testing/scripts/validation/Test-TestingScriptLayout.ps1
```

### Write-TestEvidence.ps1

[testing/scripts/validation/Write-TestEvidence.ps1](../testing/scripts/validation/Write-TestEvidence.ps1)

Collects test result counts from runner evidence and writes the workflow test summary.

**Category** Validation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./testing/scripts/validation/Write-TestEvidence.ps1
```

**Example**

Run in the validation job with its TRX reports and GitHub Actions environment.

```powershell
./testing/scripts/validation/Write-TestEvidence.ps1
```

### Remove-BranchProtection.ps1

[tools/administration/github/Remove-BranchProtection.ps1](../tools/administration/github/Remove-BranchProtection.ps1)

Removes GitHub branch protection from a selected repository branch.

**Category** Administration · **Channel** None

```powershell
./tools/administration/github/Remove-BranchProtection.ps1 [-Owner <string>] [-Repo <string>] [-Branch <string>] [-Token <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Owner` | `string` | No | `"Legends"` |  |
| `-Repo` | `string` | No | `"otp-harbor"` |  |
| `-Branch` | `string` | No | `"master"` |  |
| `-Token` | `string` | No | `$env:GITHUB_TOKEN` |  |

**Example**

Use an authorized disposable repository and branch for this example. The command removes protection.

```powershell
./tools/administration/github/Remove-BranchProtection.ps1 -Owner 'example-owner' -Repo 'otp-harbor-sandbox' -Branch 'ci-sandbox'
```

### Set-BranchProtection.ps1

[tools/administration/github/Set-BranchProtection.ps1](../tools/administration/github/Set-BranchProtection.ps1)

Applies the reviewed GitHub branch-protection policy.

**Category** Administration · **Channel** None

```powershell
./tools/administration/github/Set-BranchProtection.ps1 [-Owner <string>] [-Repo <string>] [-Branch <string>] [-RequireLastPushApproval <bool>] [-Token <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Owner` | `string` | No | `"Legends"` |  |
| `-Repo` | `string` | No | `"otp-harbor"` |  |
| `-Branch` | `string` | No | `"master"` |  |
| `-RequireLastPushApproval` | `bool` | No | `$false` |  |
| `-Token` | `string` | No | `$env:GITHUB_TOKEN` |  |

**Example**

Use an authorized disposable repository and branch for this example.

```powershell
./tools/administration/github/Set-BranchProtection.ps1 -Owner 'example-owner' -Repo 'otp-harbor-sandbox' -Branch 'ci-sandbox' -RequireLastPushApproval $true
```

### Set-GitHubTokenForCurrentUser.ps1

[tools/administration/github/Set-GitHubTokenForCurrentUser.ps1](../tools/administration/github/Set-GitHubTokenForCurrentUser.ps1)

Stores a GitHub token securely for the current Windows user.

**Category** Administration · **Channel** None

```powershell
./tools/administration/github/Set-GitHubTokenForCurrentUser.ps1 [-UseSecretStore]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-UseSecretStore` | `switch` | No | `$false` |  |

**Example**

```powershell
./tools/administration/github/Set-GitHubTokenForCurrentUser.ps1
```

### Get-PowerShellScriptCatalog.ps1

[tools/documentation/Get-PowerShellScriptCatalog.ps1](../tools/documentation/Get-PowerShellScriptCatalog.ps1)

Shows or refreshes the repository's platform-organized PowerShell script catalog.

**Category** Documentation · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Check
./tools/documentation/Get-PowerShellScriptCatalog.ps1 [-Name <string>] [-Platform <string>] [-Category <string>] [-Channel <string>]
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Write
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-Name` | `string` | No | `'*'` |  |
| `-Platform` | `string` | No | `'*'` |  |
| `-Category` | `string` | No | `'*'` |  |
| `-Channel` | `string` | No | `'*'` |  |
| `-Write` | `switch` | In Write | `$false` |  |
| `-Check` | `switch` | In Check | `$false` |  |

**Example**

```powershell
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Platform Android
```

### Update-NuGetLockProfiles.ps1

[tools/maintenance/Update-NuGetLockProfiles.ps1](../tools/maintenance/Update-NuGetLockProfiles.ps1)

Regenerates and verifies the Android and Windows Store NuGet lock profiles.

**Category** Maintenance · **Channel** None

Requires PowerShell 7.0 or later.

```powershell
./tools/maintenance/Update-NuGetLockProfiles.ps1 [-RepositoryRoot <string>]
```

| Parameter | Type | Required | Default | Values or notes |
| --- | --- | --- | --- | --- |
| `-RepositoryRoot` | `string` | No | `(Join-Path $PSScriptRoot '../..')` |  |

**Example**

```powershell
./tools/maintenance/Update-NuGetLockProfiles.ps1
```
