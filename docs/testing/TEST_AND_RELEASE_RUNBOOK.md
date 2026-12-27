<!-- TOC-START (DO NOT REMOVE OR CHANGE COMMENT!) -->
**Table of Contents**
- [OTP Harbor testing and release runbook](#otp-harbor-testing-and-release-runbook)
  - [Windows](#windows)
    - [Submit the latest Windows MSIX to MS App Store](#submit-the-latest-windows-msix-to-ms-app-store)
  - [Android](#android)
  - [Native Linux desktop](#native-linux-desktop)
  - [WSL2 and WSLg](#wsl2-and-wslg)
  - [Ubuntu Hyper-V VM](#ubuntu-hyper-v-vm)
- [Sync the current working tree, build, and launch the native Release app.](#sync-the-current-working-tree-build-and-launch-the-native-release-app)
- [Launch the already deployed build without syncing or building.](#launch-the-already-deployed-build-without-syncing-or-building)
- [Build or reuse the local Flatpak and install it on the Ubuntu VM.](#build-or-reuse-the-local-flatpak-and-install-it-on-the-ubuntu-vm)
  - [antiX or Debian](#antix-or-debian)
  - [Flathub PR 11504](#flathub-pr-11504)
  - [Trigger a release validation run](#trigger-a-release-validation-run)
  - [Create a production release for all supported platforms](#create-a-production-release-for-all-supported-platforms)
    - [Production release scripts](#production-release-scripts)
<!-- TOC-END (DO NOT REMOVE OR CHANGE COMMENT!) -->

# OTP Harbor testing and release runbook

Run commands from the repository root unless a section specifies another directory. Use PowerShell 7 for `powershell` blocks and Bash for `bash` blocks. Use a test device or profile with synthetic accounts for installation, upgrade, backup, and import checks. The [PowerShell catalog](../POWERSHELL_SCRIPTS.md) lists parameters and examples for individual scripts.

## Windows

Publish and launch the current desktop source in Release configuration. The launcher stops the running local instance by default so the new window uses the new build.

```powershell
./platforms/windows/scripts/run/Publish-And-Run-AvaloniaWindows.ps1 -Configuration Release
```

Build a local Store-format diagnostic MSIX with the Windows SDK installed. The wrapper uses the latest published desktop version on GitHub and writes to `artifacts/windows/release/<tag>`. Add `-AllowDirtySource` to test uncommitted changes. Use a separate output directory when you are also retaining the official CI artifact for that version.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1 -OutputDirectory artifacts/windows/testing/local-msix
./build/scripts/validation/Test-MicrosoftStorePackaging.ps1
```

For an actual Store install or v2-to-v3 upgrade, use the Store-signed app with the [Store upgrade test kit](STORE_V2_V3_UPGRADE.md). The unsigned local MSIX is a packaging diagnostic. The [Microsoft Store release guide](../release/MICROSOFT_STORE.md) covers the approved submission artifact.

### Submit the latest Windows MSIX to MS App Store

Use Python 3.13, PowerShell 7 and an authenticated GitHub CLI. Run the [Store script](../../platforms/windows/distribution/microsoft-store/scripts/submit_latest_store.py) from the repository root to preview the latest published stable desktop release.

```powershell
python platforms/windows/distribution/microsoft-store/scripts/submit_latest_store.py
```

The script checks the published tag, release fingerprint, original Actions run and successful desktop promotion. It downloads or reuses the retained candidate, verifies its attestation and hashes, then checks the MSIX identity and version. The verified files are under `artifacts/windows/release/<tag>`. A missing or expired candidate stops the operation.

For a new submission, first deploy the [recovery workflow](../../.github/workflows/release-recovery.yml) on `master`. Configure `STORE_TENANT_ID` and `STORE_CLIENT_ID` as variables and `STORE_CLIENT_SECRET` as a secret in the protected `store-release` environment. The GitHub CLI account needs access to the environment configuration and permission to dispatch Actions.

```powershell
python platforms/windows/distribution/microsoft-store/scripts/submit_latest_store.py --submit
```

Use this command only for a release with no manual upload or existing Store submission. It requests `store-latest` for the exact approval-mode candidate, including a release originally prepared with `store_action=prepare`. Review the version and candidate hash in [Actions](https://github.com/Legends/otp-harbor/actions/workflows/release-recovery.yml) before approving `store-release`. The workflow rechecks the release after approval and submits the MSIX for certification. Follow the retained `store-state` record for certification and publication. For an existing submission, use [Store recovery](../release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication).

## Android

On the Windows build host, build and install Debug onto the phone found by the wireless ADB helper. To choose another phone, pass its IPv4 address and port from the Wireless debugging screen with `-Device`.

```powershell
./platforms/android/testing/Install-AndroidDevelopmentBuild.ps1
```

For a Release build, build and verify the isolated ARM64 test APK, or run the second command to install and cold-launch it on the connected physical phone. Each command reuses eligible build outputs.

```powershell
./platforms/android/testing/Install-AndroidReleasePhone.ps1 -BuildOnly
./platforms/android/testing/Install-AndroidReleasePhone.ps1 -TestStartup
```

The APK is written under `artifacts/android/testing/release-phone`. This helper exercises Mono Release and uses the `.releasetest` application ID. [Test-AndroidReleaseInstaller.ps1](../../platforms/android/testing/Test-AndroidReleaseInstaller.ps1) checks installer logic with synthetic APKs. For an isolated NativeAOT check, use [Build-AndroidAotExperiment.ps1](../../platforms/android/testing/Build-AndroidAotExperiment.ps1) and the [NativeAOT device guide](../performance/ANDROID_NATIVEAOT.md). Use the retained production-signed APK for an in-place production upgrade test. [Android signing and device checks](../release/ANDROID.md#verify-startup-on-a-device)

## Native Linux desktop

Run the current source from a graphical Linux session with the SDK pinned by `global.json`.

```bash
DOTNET_ROOT="$(bash build/scripts/common/resolve-linux-sdk.sh)" &&
  export DOTNET_ROOT PATH="$DOTNET_ROOT:$PATH" &&
  dotnet run --project src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj --configuration Release
```

To test the portable archive or Debian package, open PowerShell on the Linux x64 build host with the pinned SDK on `PATH`. Use a fresh or empty output directory. This example disables in-app updates for the local test artifacts.

```powershell
$version = '3.0.13'
$publish = "artifacts/linux/testing/publish-$version"
$packages = "artifacts/linux/testing/packages-$version"
dotnet publish ./src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj -c Release -r linux-x64 --self-contained true "-p:Version=$version" -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Linux publish failed.' }
./platforms/linux/release/scripts/Package-AvaloniaLinux.ps1 -PublishDirectory $publish -OutputDirectory $packages -ReleaseVersion $version -DisableUpdates
```

For a Flatpak build from current source, use [New-OtpHarborLocalFlatpak.sh](../../platforms/linux/testing/New-OtpHarborLocalFlatpak.sh). [Flatpak prerequisites, installation, and smoke tests](../../platforms/linux/packaging/flatpak/README.md#local-validation)

## WSL2 and WSLg

In the Ubuntu WSL terminal, open the checkout and launch the current Debug desktop build through WSLg. Use your actual mount path if it differs.

```bash
cd /mnt/e/Repos/OTP-Harbor && bash platforms/linux/testing/run-avalonia-wsl.sh
```

Use the [WSL Flatpak instructions](../../build/README.md#wsl) to build, install, or reopen the `local-validation` Flatpak in WSL. Use WSLg for fast UI checks and the Ubuntu VM or a native Linux desktop for login-session, keyring, and PolicyKit acceptance.

## Ubuntu Hyper-V VM

Run from the Windows host while the Ubuntu VM is running and the desktop user is signed in.

```powershell
# Sync the current working tree, build, and launch the native Release app.
./platforms/linux/testing/Sync-Restore-Run-AvaloniaLinuxVm.ps1 -Configuration Release

# Launch the already deployed build without syncing or building.
./platforms/linux/testing/Start-DeployedAvaloniaLinuxVm.ps1 -Configuration Release

# Build or reuse the local Flatpak and install it on the Ubuntu VM.
./platforms/linux/testing/Install-OtpHarborFlatpakOnUbuntuVm.ps1
```

The native launchers use the signed-in desktop user's systemd service manager. For a single-instance regression check, leave the first native launch running and invoke the sync-and-run script from a second PowerShell terminal. The running app should receive activation and remain the only instance. [VM setup, SSH options, and webcam bridge](DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test)

## antiX or Debian

On an x64 test machine, put a matching `otp-harbor_*_amd64.deb` beside [Install-OtpHarborDeb.ps1](../../platforms/linux/testing/Install-OtpHarborDeb.ps1). Use the `.deb` from a local Linux package build for a diagnostic check, or the published `.deb` and its release integrity evidence for shipped-package acceptance. From the directory containing both files, run with PowerShell 7.2 or later.

```bash
pwsh -File ./Install-OtpHarborDeb.ps1 -FileName 'otp-harbor_3.0.13_amd64.deb' && otp-harbor
```

Use the actual `.deb` filename. The installer checks the package ID, host architecture, launcher, and dependency resolution before replacing any installed `totp-manager` or `otp-harbor` package. It preserves configuration and verifies the installed version. Run this on a test machine where replacement is intended.

## Flathub PR 11504

Temporary maintainer checklist for [PR #11504](https://github.com/flathub/flathub/pull/11504), checked against head `08800172` on 2026-12-26. Make the edits manually in the `Legends/flathub` fork on `otp-harbor-submission`, following [Flathub's submission rules](https://docs.flathub.org/docs/for-app-authors/requirements#generative-ai-policy).

1. The failed x86_64 build stopped at `dotnet restore` because `global.json` pins SDK `10.0.405` and the Freedesktop 26.08 extension supplies `10.0.401`. Wait for [SDK extension PR #55](https://github.com/flathub/org.freedesktop.Sdk.Extension.dotnet10/pull/55) to merge and the updated extension to reach the builders. Keep the upstream SDK pin.
2. To update the submitted release, open [io.github.legends.otp-harbor.yml](https://github.com/Legends/flathub/blob/0880017276f3a835567121ab7e2516999c94fea9/io.github.legends.otp-harbor.yml#L135-L136) at the root of the fork. In the `otp-harbor` module's Git source, line 135, change the tag from `v3.0.15` to `v3.0.17`. On line 136, change the commit from `c3dad86912ca3f7c69e26999b6b107714d1b525d` to `6fc5ea5784f763181e38176f8a167d8788059f35`. The tag already contains the matching AppStream entry. Both releases use the same SDK pin.
3. Keep the root `nuget-sources.json` because its Git blob matches the one in `v3.0.17`. Keep `flathub.json` scoped to x86_64 for this retry. Address the separate aarch64 review with the maintainer after checking the matching SDK and native build.
4. After the SDK update is available, request a new build by commenting `bot, build` on the existing PR. Check the build log for the installed SDK, successful restore and native probe.

## Trigger a release validation run

Use these commands from PowerShell with authenticated GitHub CLI access. GitHub builds the selected remote branch. To test a PR branch, replace `master` with its pushed branch name.

```powershell
gh workflow run release.yml --repo Legends/otp-harbor --ref master -f scope=all -f mode=validate -f store_action=prepare
gh run list --repo Legends/otp-harbor --workflow release.yml --limit 5
```

In GitHub, open **Actions → Release OTP Harbor → Run workflow**, select the branch, and set `scope=all`, `mode=validate`, and `store_action=prepare`. This runs release validation and diagnostic packaging without publication. It uses unsigned desktop metadata and Android's test-signed NativeAOT probe. A validation run cannot be promoted. Use the platform commands above to build directly from your local working tree. [Validation mode and artifacts](../release/CONTINUOUS_DELIVERY.md#validation-only)

## Create a production release for all supported platforms

`scope=all` prepares Windows, Linux, and Android from the same commit on protected `master`, with independent desktop and Android patch versions. WSL, the Ubuntu VM, and antiX are Linux test environments. macOS ARM64 is covered by manual CI and iOS has no release host.

```powershell
gh workflow run release.yml --repo Legends/otp-harbor --ref master -f scope=all -f desktop_version=auto -f android_version=auto -f mode=approval -f store_action=prepare
```

In GitHub, choose **Actions → Release OTP Harbor → Run workflow** on `master` and use the same inputs. Leave `prepare_bridge` unchecked for an ordinary release. Approve Android signing and production promotion in the protected environments when prompted. On successful promotion, GitHub publishes Linux assets under `vX.Y.Z` and the signed APK under `android-vX.Y.Z`. The Windows MSIX is retained as an Actions artifact for Partner Center. Set `store_action=submit` to submit the MSIX after Store approval when the API is provisioned. Certification and public availability are separate states. [Release workflow](../../.github/workflows/release.yml) · [Approved release procedure](../release/CONTINUOUS_DELIVERY.md#release-commands)

For macOS ARM64 security, UI, and package validation, dispatch application CI with the optional macOS job enabled.

```powershell
gh workflow run ci.yml --repo Legends/otp-harbor --ref master -f include_macos=true
```

### Production release scripts

Run the production workflow to execute these helpers with its source revision, artifacts, and approval context. The listed jobs and scripts are useful when inspecting logs or reproducing a diagnostic locally.

| Stage | Scripts and workflow |
| --- | --- |
| Resolve versions and preflight | [Resolve-ReleasePlan.ps1](../../build/scripts/orchestration/Resolve-ReleasePlan.ps1) and [release_plan.py](../../build/scripts/orchestration/release_plan.py) resolve source and version reservations. [Test-ReleaseSource.ps1](../../build/scripts/orchestration/Test-ReleaseSource.ps1), [Test-ReleaseEnvironment.ps1](../../build/scripts/orchestration/Test-ReleaseEnvironment.ps1), and [Test-ReleaseTagProtection.ps1](../../build/scripts/orchestration/Test-ReleaseTagProtection.ps1) check release prerequisites. |
| Collect validation evidence | [Reusable validation](../../.github/workflows/reusable-validation.yml) and [security audit](../../.github/workflows/security-audit.yml) run the required gates. [Write-TestEvidence.ps1](../../build/scripts/orchestration/Write-TestEvidence.ps1) records actual test counts and [Test-ReleaseGate.ps1](../../build/scripts/orchestration/Test-ReleaseGate.ps1) checks required job results. |
| Prepare the desktop payload | [Prepare-AvaloniaReleasePayload.ps1](../../build/scripts/orchestration/Prepare-AvaloniaReleasePayload.ps1) stages the publish. [Set-PackageUpdatePolicy.ps1](../../build/scripts/orchestration/Set-PackageUpdatePolicy.ps1) applies channel settings. [Apply-SignPathSignedPayload.ps1](../../platforms/windows/release/scripts/Apply-SignPathSignedPayload.ps1) verifies and applies returned signing output when that provider is enabled. [Desktop packaging workflow](../../.github/workflows/reusable-desktop-package.yml) |
| Build and verify Windows Store input | [Get-MicrosoftStoreVersion.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1) maps the desktop tag. [New-MicrosoftStoreMsix.ps1](../../platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1) creates the package. [Save-StoreReleaseArtifact.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1) verifies or downloads the retained CI artifact. [Store packaging action](../../.github/actions/package-store/action.yml) |
| Build Linux artifacts | [Package-AvaloniaLinux.ps1](../../platforms/linux/release/scripts/Package-AvaloniaLinux.ps1) builds the portable archive and `.deb`. [Prepare-DesktopReleaseMetadata.ps1](../../build/scripts/orchestration/Prepare-DesktopReleaseMetadata.ps1) assembles the publication metadata. |
| Build and verify the Android APK | [Get-AndroidReleaseVersion.ps1](../../platforms/android/release/scripts/Get-AndroidReleaseVersion.ps1) resolves Android version fields. [New-AndroidRelease.ps1](../../platforms/android/release/scripts/New-AndroidRelease.ps1) packages the signed NativeAOT APK. [Test-AndroidRuntimePayload.ps1](../../platforms/android/release/scripts/Test-AndroidRuntimePayload.ps1) and [Get-AndroidSigningCertificateFingerprint.ps1](../../platforms/android/release/scripts/Get-AndroidSigningCertificateFingerprint.ps1) check the runtime and signing evidence. [Prepare-AndroidReleaseMetadata.ps1](../../build/scripts/orchestration/Prepare-AndroidReleaseMetadata.ps1) prepares publication metadata. [Android packaging workflow](../../.github/workflows/reusable-android-package.yml) |
| Prepare manifests and update feeds | [New-ReleaseArtifactManifest.ps1](../../build/scripts/orchestration/New-ReleaseArtifactManifest.ps1) and [Test-ReleaseArtifactManifest.ps1](../../build/scripts/orchestration/Test-ReleaseArtifactManifest.ps1) create and verify integrity metadata. [Get-NetSparkleReleasePolicy.ps1](../../build/scripts/orchestration/Get-NetSparkleReleasePolicy.ps1), [Generate-AvaloniaAppcast.ps1](../../build/scripts/orchestration/Generate-AvaloniaAppcast.ps1), [Test-AvaloniaAppcast.ps1](../../build/scripts/orchestration/Test-AvaloniaAppcast.ps1), [Test-NetSparkleDesktopBundle.ps1](../../build/scripts/orchestration/Test-NetSparkleDesktopBundle.ps1), and [Test-Ed25519Signature.ps1](../../build/scripts/orchestration/Test-Ed25519Signature.ps1) prepare or verify the signed update assets. |
| Retain and promote the candidate | [New-ReleaseCandidate.ps1](../../build/scripts/orchestration/New-ReleaseCandidate.ps1), [release_candidate.py](../../build/scripts/orchestration/release_candidate.py), and [release_notes.py](../../build/scripts/orchestration/release_notes.py) assemble evidence and release notes. [Test-CandidateOrigin.ps1](../../build/scripts/orchestration/Test-CandidateOrigin.ps1) and [Test-ProductionCandidate.ps1](../../build/scripts/orchestration/Test-ProductionCandidate.ps1) verify the candidate before [github_release.py](../../build/scripts/orchestration/github_release.py) publishes the approved GitHub assets. [Promotion workflow](../../.github/workflows/reusable-promote.yml) |
| Submit and reconcile Microsoft Store | [partner_center.py](../../platforms/windows/distribution/microsoft-store/scripts/partner_center.py) communicates with Partner Center. [Restore-StoreSubmissionState.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1) restores retained retry evidence. [Get-PublicMicrosoftStoreVersion.py](../../platforms/windows/distribution/microsoft-store/scripts/Get-PublicMicrosoftStoreVersion.py), [Sync-PublicMicrosoftStoreVersion.py](../../platforms/windows/distribution/microsoft-store/scripts/Sync-PublicMicrosoftStoreVersion.py), and [Set-PublicMicrosoftStoreVersion.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1) help verify and record public availability. [Store submission workflow](../../.github/workflows/reusable-store-submission.yml) |
| Update downstream channels | [Update-ReadmeReleases.py](../../build/scripts/orchestration/Update-ReadmeReleases.py) refreshes public release metadata. [Select-PublishedUpdateFeed.ps1](../../build/scripts/orchestration/Select-PublishedUpdateFeed.ps1) selects a published feed for Pages. [Build-FDroidRepository.py](../../platforms/android/distribution/fdroid/scripts/Build-FDroidRepository.py) and [Restore-FDroidRepository.py](../../platforms/android/distribution/fdroid/scripts/Restore-FDroidRepository.py) maintain the separately signed F-Droid repository. [F-Droid channel operations](../android/FDROID_SIGNING_AND_UPDATES.md) · [Flathub packaging](../../platforms/linux/packaging/flatpak/README.md) |

For local Windows installer diagnostics, use [New-WindowsMsi.ps1](../../platforms/windows/release/scripts/New-WindowsMsi.ps1) and [New-WindowsSetup.ps1](../../platforms/windows/release/scripts/New-WindowsSetup.ps1). The optional macOS package probe uses [Package-AvaloniaMacOS.ps1](../../platforms/macos/release/scripts/Package-AvaloniaMacOS.ps1).

For a partial release, use the [recovery procedure](../release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication) with the original run ID, candidate artifact ID, and approved digest. The recovery workflow reuses the retained candidate for the selected channel.
