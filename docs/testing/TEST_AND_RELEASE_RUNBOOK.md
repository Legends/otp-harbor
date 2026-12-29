<!-- TOC-START (DO NOT REMOVE OR CHANGE COMMENT!) -->
**Table of Contents**
- [OTP Harbor testing and release runbook](#otp-harbor-testing-and-release-runbook)
  - [Windows](#windows)
    - [Submit the latest Windows MSIX to MS App Store](#submit-the-latest-windows-msix-to-ms-app-store)
  - [Android](#android)
  - [Native Linux desktop](#native-linux-desktop)
  - [WSL2 and WSLg](#wsl2-and-wslg)
  - [Ubuntu Hyper-V VM](#ubuntu-hyper-v-vm)
    - [Build and test the Flatpak on Ubuntu](#build-and-test-the-flatpak-on-ubuntu)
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
./platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1 -Configuration Release
```

Build a local Store-format diagnostic MSIX with the Windows SDK installed. The wrapper uses the latest published desktop version on GitHub and writes to `artifacts/windows/release/<tag>`. Add `-AllowDirtySource` to test uncommitted changes. Use a separate output directory when you are also retaining the official CI artifact for that version.

```powershell
./platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1 -OutputDirectory artifacts/windows/testing/local-msix
./build/scripts/validation/Test-MicrosoftStorePackaging.ps1
```

For an actual Store install or v2-to-v3 upgrade, use the Store-signed app with the [Store upgrade test kit](STORE_V2_V3_UPGRADE.md). The unsigned local MSIX is a packaging diagnostic. The [Microsoft Store release guide](../../platforms/windows/distribution/microsoft-store/RUNBOOK.md) covers the approved submission artifact.

### Submit the latest Windows MSIX to MS App Store

Follow [Submit a prepared MSIX](../../platforms/windows/distribution/microsoft-store/RUNBOOK.md#submit-a-prepared-msix) for local candidate verification and the approved submission procedure.

## Android

On the Windows build host, build and install Debug onto the phone found by the wireless ADB helper. To choose another phone, pass its IPv4 address and port from the Wireless debugging screen with `-Device`.

```powershell
./platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1
```

For a Release build, build and verify the isolated ARM64 test APK, or run the second command to install and cold-launch it on the connected physical phone. Each command reuses eligible build outputs.

```powershell
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 -BuildOnly
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 -TestStartup
```

The APK is written under `artifacts/android/testing/release-phone`. This helper exercises Mono Release and uses the `.releasetest` application ID. [Test-AndroidReleaseInstaller.ps1](../../platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1) checks installer logic with synthetic APKs. For an isolated NativeAOT check, use [Build-AndroidAotExperiment.ps1](../../platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1) and the [NativeAOT device guide](../performance/ANDROID_NATIVEAOT.md). Use the retained production-signed APK for an in-place production upgrade test. [Android signing and device checks](../release/ANDROID.md#verify-startup-on-a-device)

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
./platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1 -PublishDirectory $publish -OutputDirectory $packages -ReleaseVersion $version -DisableUpdates
```

For a Flatpak build from current source, use [New-OtpHarborLocalFlatpak.sh](../../platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh). [Flatpak prerequisites, installation, and smoke tests](../../platforms/linux/packaging/flatpak/README.md#local-validation)

## WSL2 and WSLg

In the Ubuntu WSL terminal, open the checkout and launch the current Debug desktop build through WSLg. Use your actual mount path if it differs.

```bash
cd /mnt/e/Repos/OTP-Harbor && bash platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh
```

Use the [WSL Flatpak instructions](../../build/README.md#wsl) to build, install, or reopen the `local-validation` Flatpak in WSL. Use WSLg for fast UI checks and the Ubuntu VM or a native Linux desktop for login-session, keyring, and PolicyKit acceptance.

## Ubuntu Hyper-V VM

Run from the Windows host while the Ubuntu VM is running and the desktop user is signed in.

```powershell
# Sync the current working tree, build, and launch the native Release app.
./platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1 -Configuration Release

# Launch the already deployed build without syncing or building.
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1 -Configuration Release
```

The native launchers use the signed-in desktop user's systemd service manager. For a single-instance regression check, leave the first native launch running and invoke the sync-and-run script from a second PowerShell terminal. The running app should receive activation and remain the only instance. [VM setup, SSH options, and webcam bridge](DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test)

### Build and test the Flatpak on Ubuntu

Use the [Flatpak build prerequisites](../../platforms/linux/packaging/flatpak/README.md#local-validation)
in WSL and configure the [Ubuntu VM SSH alias](DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test).
Use a signed-in graphical Ubuntu test account with Flatpak, the matching runtime
and a synthetic vault. Flatpak branches with the same app ID share application data.

1. In Windows PowerShell at the repository root, build the standard Flatpak from
   the working tree and install that exact bundle on the Ubuntu VM. The builder
   can reuse an identical verified bundle. It returns the file path, SHA-256 and
   OSTree commit. The installer verifies the transfer and installed commit.

   ```powershell
   $bundle = ./platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.ps1 -PassThru
   ./platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1 `
       -BundlePath $bundle.Path -ExpectedSha256 $bundle.Sha256 -ExpectedCommit $bundle.Commit
   ```

   Add `-Offline` when the required sources are cached, or `-Rebuild` to rerun
   Flatpak Builder for identical inputs. The installed bundle uses the
   `local-validation` branch.

2. In Ubuntu's graphical terminal, check the installed permissions and the host
   action. Start with the Flatpak-specific action absent. The bundle should show
   `org.freedesktop.PolicyKit1=talk` under `[System Bus Policy]`.

   ```bash
   flatpak info --user --show-permissions io.github.legends.otp-harbor//local-validation
   pkaction --action-id io.github.legends.otp-harbor.flatpak.unlock
   flatpak run --user --branch=local-validation io.github.legends.otp-harbor
   ```

   Open **Settings → Security**. The Linux secure authentication setting should
   identify the missing host PolicyKit action and link to setup.

3. Close OTP Harbor completely. Deny PolicyKit access for a single launch.
   **Settings → Security** should now identify the missing sandbox permission
   and link to setup.

   ```bash
   flatpak run --user --branch=local-validation \
     --system-no-talk-name=org.freedesktop.PolicyKit1 io.github.legends.otp-harbor
   ```

4. To test successful authentication, install the host policy from the
   bundle you just installed. This step requires administrator access on the
   Ubuntu test VM.

   ```bash
   app=io.github.legends.otp-harbor
   policy="$app.flatpak.policy"
   deployment=$(flatpak info --user --show-location "$app//local-validation") &&
     sudo install -o root -g root -m 0644 \
       "$deployment/files/share/otp-harbor/polkit/$policy" \
       "/usr/share/polkit-1/actions/$policy" &&
     pkaction --action-id "$app.flatpak.unlock"
   ```

   After `pkaction` lists the action, close OTP Harbor and repeat the standard
   launch command from step 2. With a working desktop PolicyKit
   agent and Secret portal, enroll **Linux secure authentication** with App Lock
   enabled. Restart and confirm that completing the fresh host prompt opens
   the vault. On another restart, cancel the prompt and check that the vault
   stays locked and master-password unlock is available. Record the bundle
   commit and the outcome of each check.

5. To test removal of the manually installed action from step 4, close
   OTP Harbor and run these commands on the Ubuntu test host.

   ```bash
   sudo rm -- /usr/share/polkit-1/actions/io.github.legends.otp-harbor.flatpak.policy
   pkaction --action-id io.github.legends.otp-harbor.flatpak.unlock
   ```

   Once `pkaction` reports **No action with action id**, reopen OTP Harbor
   with the standard launch command from step 2. **Settings → Security**
   should report that the host PolicyKit action is missing. Repeat step 4
   to restore the action.

If PolicyKit or the keyring is unavailable after setup, use the
[session diagnostics](../../platforms/linux/packaging/flatpak/README.md#optional-policykit-unlock-validation).

## antiX or Debian

On an x64 test machine, put a matching `otp-harbor_*_amd64.deb` beside [Install-OtpHarborDeb.ps1](../../platforms/linux/scripts/testing/antix/Install-OtpHarborDeb.ps1). Use the `.deb` from a local Linux package build for a diagnostic check, or the published `.deb` and its release integrity evidence for shipped-package acceptance. From the directory containing both files, run with PowerShell 7.2 or later.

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
| Resolve versions and preflight | [Resolve-ReleasePlan.ps1](../../build/scripts/release/Resolve-ReleasePlan.ps1) and [release_plan.py](../../build/scripts/release/release_plan.py) resolve source and version reservations. [Test-ReleaseSource.ps1](../../build/scripts/validation/Test-ReleaseSource.ps1), [Test-ReleaseEnvironment.ps1](../../build/scripts/release/Test-ReleaseEnvironment.ps1), and [Test-ReleaseTagProtection.ps1](../../build/scripts/release/Test-ReleaseTagProtection.ps1) check release prerequisites. |
| Collect validation evidence | [Reusable validation](../../.github/workflows/reusable-validation.yml) and [security audit](../../.github/workflows/security-audit.yml) run the required gates. [Write-TestEvidence.ps1](../../testing/scripts/validation/Write-TestEvidence.ps1) records actual test counts and [Test-ReleaseGate.ps1](../../build/scripts/validation/Test-ReleaseGate.ps1) checks required job results. |
| Prepare the desktop payload | [Prepare-AvaloniaReleasePayload.ps1](../../build/scripts/release/Prepare-AvaloniaReleasePayload.ps1) stages the publish. [Set-PackageUpdatePolicy.ps1](../../build/scripts/release/Set-PackageUpdatePolicy.ps1) applies channel settings. [Apply-SignPathSignedPayload.ps1](../../platforms/windows/scripts/release/Apply-SignPathSignedPayload.ps1) verifies and applies returned signing output when that provider is enabled. [Desktop packaging workflow](../../.github/workflows/reusable-desktop-package.yml) |
| Build and verify Windows Store input | [Get-MicrosoftStoreVersion.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1) maps the desktop tag. [New-MicrosoftStoreMsix.ps1](../../platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1) creates the package. [Save-StoreReleaseArtifact.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1) verifies or downloads the retained CI artifact. [Store packaging action](../../.github/actions/package-store/action.yml) |
| Build Linux artifacts | [Package-AvaloniaLinux.ps1](../../platforms/linux/scripts/packaging/Package-AvaloniaLinux.ps1) builds the portable archive and `.deb`. [Prepare-DesktopReleaseMetadata.ps1](../../build/scripts/release/Prepare-DesktopReleaseMetadata.ps1) assembles the publication metadata. |
| Build and verify the Android APK | [Get-AndroidReleaseVersion.ps1](../../platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1) resolves Android version fields. [New-AndroidRelease.ps1](../../platforms/android/scripts/release/New-AndroidRelease.ps1) packages the signed NativeAOT APK. [Test-AndroidRuntimePayload.ps1](../../platforms/android/scripts/release/Test-AndroidRuntimePayload.ps1) and [Get-AndroidSigningCertificateFingerprint.ps1](../../platforms/android/scripts/release/Get-AndroidSigningCertificateFingerprint.ps1) check the runtime and signing evidence. [Prepare-AndroidReleaseMetadata.ps1](../../platforms/android/scripts/release/Prepare-AndroidReleaseMetadata.ps1) prepares publication metadata. [Android packaging workflow](../../.github/workflows/reusable-android-package.yml) |
| Prepare manifests and update feeds | [New-ReleaseArtifactManifest.ps1](../../build/scripts/release/New-ReleaseArtifactManifest.ps1) and [Test-ReleaseArtifactManifest.ps1](../../build/scripts/validation/Test-ReleaseArtifactManifest.ps1) create and verify integrity metadata. [Get-NetSparkleReleasePolicy.ps1](../../build/scripts/release/netsparkle/Get-NetSparkleReleasePolicy.ps1), [Generate-AvaloniaAppcast.ps1](../../build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1), [Test-AvaloniaAppcast.ps1](../../build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1), [Test-NetSparkleDesktopBundle.ps1](../../build/scripts/release/netsparkle/Test-NetSparkleDesktopBundle.ps1), and [Test-Ed25519Signature.ps1](../../build/scripts/validation/Test-Ed25519Signature.ps1) prepare or verify the signed update assets. |
| Retain and promote the candidate | [New-ReleaseCandidate.ps1](../../build/scripts/release/New-ReleaseCandidate.ps1), [release_candidate.py](../../build/scripts/release/release_candidate.py), and [release_notes.py](../../build/scripts/release/release_notes.py) assemble evidence and release notes. [Test-CandidateOrigin.ps1](../../build/scripts/release/Test-CandidateOrigin.ps1) and [Test-ProductionCandidate.ps1](../../build/scripts/release/Test-ProductionCandidate.ps1) verify the candidate before [github_release.py](../../build/scripts/release/github_release.py) publishes the approved GitHub assets. [Promotion workflow](../../.github/workflows/reusable-promote.yml) |
| Submit and reconcile Microsoft Store | [partner_center.py](../../platforms/windows/distribution/microsoft-store/scripts/partner_center.py) communicates with Partner Center. [Restore-StoreSubmissionState.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Restore-StoreSubmissionState.ps1) restores retained retry evidence. [Get-PublicMicrosoftStoreVersion.py](../../platforms/windows/distribution/microsoft-store/scripts/Get-PublicMicrosoftStoreVersion.py), [Sync-PublicMicrosoftStoreVersion.py](../../platforms/windows/distribution/microsoft-store/scripts/Sync-PublicMicrosoftStoreVersion.py), and [Set-PublicMicrosoftStoreVersion.ps1](../../platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1) help verify and record public availability. [Store submission workflow](../../.github/workflows/reusable-store-submission.yml) |
| Update downstream channels | [Update-ReadmeReleases.py](../../build/scripts/release/Update-ReadmeReleases.py) refreshes public release metadata. [Select-PublishedUpdateFeed.ps1](../../build/scripts/release/netsparkle/Select-PublishedUpdateFeed.ps1) selects a published feed for Pages. [Build-FDroidRepository.py](../../platforms/android/distribution/fdroid/scripts/Build-FDroidRepository.py) and [Restore-FDroidRepository.py](../../platforms/android/distribution/fdroid/scripts/Restore-FDroidRepository.py) maintain the separately signed F-Droid repository. [F-Droid channel operations](../android/FDROID_SIGNING_AND_UPDATES.md) · [Flathub packaging](../../platforms/linux/packaging/flatpak/README.md) |

For local Windows installer diagnostics, use [New-WindowsMsi.ps1](../../platforms/windows/scripts/packaging/New-WindowsMsi.ps1) and [New-WindowsSetup.ps1](../../platforms/windows/scripts/packaging/New-WindowsSetup.ps1). The optional macOS package probe uses [Package-AvaloniaMacOS.ps1](../../platforms/macos/scripts/packaging/Package-AvaloniaMacOS.ps1).

For a partial release, use the [recovery procedure](../release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication) with the original run ID, candidate artifact ID, and approved digest. The recovery workflow reuses the retained candidate for the selected channel.
