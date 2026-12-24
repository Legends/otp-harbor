# OTP Harbor release and platform playbook

Run commands from the repository root unless a section specifies another directory. Use PowerShell 7 for `powershell` blocks and Bash for `bash` blocks. Use the SDK pinned by [global.json](../../global.json) and the [developer toolchain guide](../DEVELOPMENT.md). Use a dedicated test device or OS account with synthetic accounts for installation, upgrade, backup, and import checks.

## Platform matrix

| Target | Run from source or a local test build | Verify the distribution |
| --- | --- | --- |
| [Windows](#windows) | Avalonia desktop launcher | Microsoft Store install or upgrade |
| [Ubuntu desktop](#native-linux-desktop) | Avalonia source run, native `.deb`, portable archive, or [Flatpak](#linux-flatpak) | Released Linux package and desktop integration |
| [Ubuntu on Hyper-V](#ubuntu-hyper-v-vm) | Deploy native build over SSH or install a Flatpak | Graphical login, keyring, PolicyKit, and single-instance activation |
| [Ubuntu in WSL2](#wsl2-and-wslg) | WSLg source launcher or local Flatpak | Quick Linux UI check from Windows |
| [antiX or Debian via SSH](#antix-or-debian-via-ssh) | Transfer a native `.deb` or Flatpak and launch from the guest desktop | Native and sandboxed desktop behavior on the target distribution |
| [Android](#android) | Debug phone or emulator, isolated Mono Release or NativeAOT | Signed GitHub APK or the matching F-Droid build |
| [macOS ARM64](#macos-arm64) | Native source run and optional CI package probe | Physical acceptance on Apple Silicon |

Use the [release procedure](#create-a-production-release) for publication and [release recovery](#recover-a-failed-release) for an interrupted run. The [PowerShell catalog](../POWERSHELL_SCRIPTS.md) lists script options.

## Windows

Publish and launch the current desktop source in Release configuration. The launcher stops the running local instance by default so the new window uses the new build.

```powershell
./scripts/dev/windows/Publish-And-Run-AvaloniaWindows.ps1 -Configuration Release
```

Build a local Store-format diagnostic MSIX with the Windows SDK installed. The wrapper uses the latest published desktop version on GitHub and writes to `artifacts/windows/release/<tag>` by default. Add `-AllowDirtySource` to test uncommitted changes. Keep local packaging output in its own directory.

```powershell
./scripts/release/windows/New-CurrentSourceMicrosoftStoreMsix.ps1 -OutputDirectory artifacts/windows/testing/local-msix
./scripts/validation/Test-MicrosoftStorePackaging.ps1
```

Use the Store-signed app for a clean install or a v2-to-v3 upgrade with the [Store upgrade test kit](STORE_V2_V3_UPGRADE.md). The unsigned local MSIX serves as a packaging diagnostic. The [Microsoft Store release guide](../release/MICROSOFT_STORE.md) covers the approved submission artifact.

## Android

On the Windows build host, install the pinned Android toolchain and use `adb devices -l` to confirm that the target is present and authorized. The Debug helper can discover the remembered phone over USB or wireless ADB. For an explicit wireless target, pass `-Device 'IP:port'` with the connection port shown on the main Wireless debugging screen. [ADB device selection and pairing](https://developer.android.com/tools/adb)

```powershell
./scripts/testing/android/Install-AndroidDevelopmentBuild.ps1
```

For an x86-64 emulator, start the AVD, take its serial from `adb devices -l`, and target it explicitly. This installs the isolated `.debug` app.

```powershell
$serial = 'emulator-5554'
$project = './OtpHarbor.UI.Avalonia.Android/OtpHarbor.UI.Avalonia.Android.csproj'
dotnet restore OtpHarbor.Android.sln --locked-mode --configfile NuGet.config
if ($LASTEXITCODE -ne 0) { throw 'Android restore failed.' }
dotnet build $project -c Debug -t:SignAndroidPackage --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Android Debug build failed.' }
$apk = './OtpHarbor.UI.Avalonia.Android/bin/Debug/net10.0-android/io.github.legends.otpharbor.debug-Signed.apk'
adb -s $serial install -r $apk
if ($LASTEXITCODE -ne 0) { throw 'Android emulator install failed.' }
./scripts/testing/android/Test-AndroidAppLaunch.ps1 -Device $serial -PackageName 'io.github.legends.otpharbor.debug'
```

For a Release build, build and verify the isolated ARM64 test APK, or run the second command to install and cold-launch it on the connected physical phone. Each command reuses eligible build outputs.

```powershell
./scripts/testing/android/Install-AndroidReleasePhone.ps1 -BuildOnly
./scripts/testing/android/Install-AndroidReleasePhone.ps1 -TestStartup
```

The APK is written under `artifacts/android/testing/release-phone`. This helper exercises Mono Release and uses the `.releasetest` application ID. The installer regression tests exercise the installer with synthetic APKs. [Test-AndroidReleaseInstaller.ps1](../../scripts/testing/android/Test-AndroidReleaseInstaller.ps1)

For an isolated NativeAOT check, connect one physical USB phone and run [Install-AndroidNativeAotPhone.ps1](../../scripts/testing/Android/Install-AndroidNativeAotPhone.ps1). [NativeAOT device guide](../performance/ANDROID_NATIVEAOT.md)

For production acceptance, check the APK and signing evidence from the intended Android release and perform an upgrade with the same application ID and signing channel. Use a separate test profile for an F-Droid build with a different signature. [Android signing and device checks](../release/ANDROID.md#verify-startup-on-a-device)

## Native Linux desktop

Run the current source from a graphical Ubuntu or antiX session with the SDK pinned by `global.json` and the app's native dependencies installed.

```bash
DOTNET_ROOT="$(bash scripts/shared/resolve-linux-sdk.sh)" &&
  export DOTNET_ROOT PATH="$DOTNET_ROOT:$PATH" &&
  dotnet run --project OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj --configuration Release
```

To build a local portable archive and Debian package, open PowerShell on the Linux x64 build host with the pinned SDK on `PATH`. Use fresh output directories. This example disables in-app updates for the local test artifacts.

```powershell
$version = '3.0.14'
$publish = "artifacts/linux/testing/publish-$version"
$packages = "artifacts/linux/testing/packages-$version"
dotnet publish ./OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj -c Release -r linux-x64 --self-contained true "-p:Version=$version" -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Linux publish failed.' }
./scripts/release/linux/Package-AvaloniaLinux.ps1 -PublishDirectory $publish -OutputDirectory $packages -ReleaseVersion $version -DisableUpdates
```

For installed native testing, use the `.deb` matching the host architecture and the version under test. On Ubuntu, install the verified package and launch it as the signed-in desktop user.

```bash
sudo apt install ./otp-harbor_3.0.14_amd64.deb &&
  dpkg-query -W otp-harbor &&
  otp-harbor
```

For a portable run from the Ubuntu or antiX desktop, unpack the verified x64 release archive into a fresh user-owned directory.

```bash
mkdir -p "$HOME/otp-harbor-test/portable-3.0.14" &&
  tar -xzf OTP-Harbor-linux-x64-3.0.14.tar.gz -C "$HOME/otp-harbor-test/portable-3.0.14" &&
  "$HOME/otp-harbor-test/portable-3.0.14/TOTP.UI.Avalonia.Desktop"
```

The package and archive filenames are examples. Use the [release integrity evidence](../security/AUTO_UPDATE.md#trust-model) with published Linux assets.

### Linux Flatpak

Build on Ubuntu or another Linux host with the [Flatpak build prerequisites](../../packaging/flatpak/README.md#local-validation). Use the same architecture as the guest that will run the bundle. Install the exact runtime from the [upstream recipe](../../packaging/flatpak/io.github.legends.otp-harbor.yml) in the target user's Flatpak installation first. This example builds from the working tree, checks the bundle and its receipt, then installs and runs the local-validation branch as your regular user.

```bash
metadata=$(bash scripts/testing/linux/New-OtpHarborLocalFlatpak.sh) &&
  bundle="artifacts/flatpak/$(python3 -c 'import json, sys; print(json.load(sys.stdin)["file"])' <<< "$metadata")" &&
  bash scripts/testing/linux/Test-OtpHarborFlatpakBundle.sh "$bundle" &&
  flatpak install --user --or-update --no-deps --no-related --bundle "$bundle" &&
  flatpak run --branch=local-validation io.github.legends.otp-harbor
```

The same bundle can go to Ubuntu or a matching antiX guest. For release acceptance, build with `--tag vX.Y.Z` from an existing published desktop tag, then follow the [Flatpak release and offline checks](../../packaging/flatpak/README.md#submission-preparation). Flatpak branches with the same app ID share application data, so use a separate test OS account for package and vault tests.

## WSL2 and WSLg

In the Ubuntu WSL terminal, open the checkout and launch the current Debug desktop build through WSLg. Use your actual mount path if it differs.

```bash
cd /mnt/e/Repos/OTP-Harbor && bash scripts/testing/linux/run-avalonia-wsl.sh
```

Use the [WSL Flatpak instructions](../../scripts/README.md#wsl) to build, install, or reopen the `local-validation` Flatpak in WSL. Check the distro version with `wsl --list --verbose` from Windows. Use WSLg for fast UI checks and the Ubuntu VM or a native Linux desktop for login-session, keyring, and PolicyKit acceptance. [WSL GUI prerequisites](https://learn.microsoft.com/windows/wsl/tutorials/gui-apps)

## Ubuntu Hyper-V VM

Run from the Windows host while the Ubuntu VM is running and the desktop user is signed in.

```powershell
# Sync the current working tree, build, and launch the native Release app.
./scripts/testing/linux/Sync-Restore-Run-AvaloniaLinuxVm.ps1 -Configuration Release

# Launch the already deployed build without syncing or building.
./scripts/testing/linux/Start-DeployedAvaloniaLinuxVm.ps1 -Configuration Release

# Build or reuse the local Flatpak and install it on the Ubuntu VM.
./scripts/testing/linux/Install-OtpHarborFlatpakOnUbuntuVm.ps1
```

The native launchers use the signed-in desktop user's systemd service manager. For a single-instance regression check, leave the first native launch running and invoke the sync-and-run script from a second PowerShell terminal. The running app should receive activation and remain the only instance. [VM setup, SSH options, and webcam bridge](DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test)

## antiX or Debian via SSH

Use SSH to transfer and install packages on the test guest. Sign in to the guest desktop as that same regular user for GUI, keyring, and PolicyKit checks. antiX uses its own service managers. Configure the SSH service for the guest's init system and confirm its host key before the first transfer. [antiX platform information](https://antixlinux.com/about/) · [OpenSSH client reference](https://man.openbsd.org/ssh)

From the Ubuntu or WSL build shell, substitute your SSH host alias and native package path. Set `bundle` to the verified matching-architecture file from the [Flatpak build](#linux-flatpak).

```bash
target=antix-test
deb=artifacts/linux/testing/packages-3.0.14/otp-harbor_3.0.14_amd64.deb
ssh "$target" 'mkdir -p "$HOME/otp-harbor-test" && dpkg --print-architecture' &&
  sha256sum -- "$deb" "$bundle" &&
  scp -- "$deb" "$bundle" scripts/testing/linux/Install-OtpHarborDeb.ps1 "$target:otp-harbor-test/" &&
  ssh -t "$target"
```

### antiX native package

In the SSH shell, compare the transferred hash with the build-host value. The repository's installer needs PowerShell 7.2 or later. It checks package identity, architecture, launcher, and dependency resolution before replacing an installed `totp-manager` or `otp-harbor` package. Use it where replacement is intended. For a clean native install, the target can also use `sudo apt install ./<package>.deb` from the directory containing the verified file.

```bash
cd "$HOME/otp-harbor-test" &&
  sha256sum -- otp-harbor_3.0.14_amd64.deb
```

Install after confirming the hash.

```bash
pwsh -NoProfile -File ./Install-OtpHarborDeb.ps1 -FileName 'otp-harbor_3.0.14_amd64.deb' &&
  dpkg-query -W otp-harbor
```

Run `otp-harbor` from the antiX desktop terminal. An SSH client with an X server and enabled X11 forwarding can use `ssh -X antix-test otp-harbor` for a quick window check. Use the guest console for desktop integration acceptance.

### antiX Flatpak

Install Flatpak on the guest. Register the Flathub remote and install the exact runtime branch from the build's [manifest](../../packaging/flatpak/io.github.legends.otp-harbor.yml). Enter the transferred bundle's filename and compare its SHA-256 with the build-host value before installing.

```bash
cd "$HOME/otp-harbor-test"
read -r -p 'Transferred Flatpak filename: ' bundle_file
sha256sum -- "./$bundle_file"
```

After confirming the hash, install the runtime and bundle from the same SSH shell.

```bash
read -r -p 'Runtime ref, for example org.freedesktop.Platform//26.08: ' runtime_ref
flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo &&
  flatpak install --user flathub "$runtime_ref" &&
  flatpak install --user --or-update --no-deps --no-related --bundle "./$bundle_file" &&
  flatpak info --user io.github.legends.otp-harbor//local-validation
```

In the guest desktop, start the app with `flatpak run --branch=local-validation io.github.legends.otp-harbor`. Test with the guest's session bus and desktop portal backend. For optional PolicyKit unlock, follow the [host policy and Secret portal procedure](../../packaging/flatpak/README.md#optional-policykit-unlock). [Flatpak bundle installation options](https://docs.flatpak.org/en/latest/flatpak-command-reference.html#flatpak-install)

## macOS ARM64

With the pinned .NET SDK on an Apple Silicon Mac, run the current Avalonia desktop host from its graphical session.

```bash
dotnet run --project OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj --configuration Release
```

Use the [macOS physical acceptance checklist](COMMUNITY_PLATFORM_TESTING.md#help-wanted-macbook-acceptance) for native prompts and Gatekeeper behavior. Use manual application CI for the ARM64 security, UI, and package probe.

```powershell
gh workflow run ci.yml --repo Legends/otp-harbor --ref master -f include_macos=true
```

Production promotion covers Windows, Linux, and Android. macOS ARM64 is a source and manual CI target.

## Trigger a release validation run

Use these commands from PowerShell with authenticated GitHub CLI access. GitHub builds the selected remote branch. To test a PR branch, replace `master` with its pushed branch name.

```powershell
gh workflow run release.yml --repo Legends/otp-harbor --ref master -f scope=all -f mode=validate -f store_action=prepare
gh run list --repo Legends/otp-harbor --workflow release.yml --limit 5
```

In GitHub, open **Actions → Release OTP Harbor → Run workflow**, select the branch, and set `scope=all`, `mode=validate`, and `store_action=prepare`. This runs release validation and diagnostic packaging without publication. It uses unsigned desktop metadata and Android's test-signed NativeAOT probe. A validation run cannot be promoted. Use the platform commands above to build directly from your local working tree. [Validation mode and artifacts](../release/CONTINUOUS_DELIVERY.md#validation-only)

## Create a production release

1. Confirm application CI and the Security Audit succeeded on the current `master` commit. Choose the [platform checks](#platform-matrix) that exercise the changes in the candidate.
2. Choose the release scope. `desktop` covers Windows and Linux, `all` adds Android, and `mobile` covers Android. A combined release uses one source commit and allocates desktop and Android versions independently.
3. Use the existing workflow for that scope. Production publishes from protected `master` after the selected candidate passes release validation and receives protected approval.

### Desktop or combined release

In GitHub, open [Actions → Start desktop release](https://github.com/Legends/otp-harbor/actions/workflows/prepare-desktop-appstream.yml) → **Run workflow**. Select branch `master`, choose `desktop` or `all` for **Scope**, and enter a bare version such as `3.0.14` or `auto` in **Desktop version**. In the web form, enter the value by itself. PowerShell users can dispatch the same workflow with these commands.

```powershell
# Prepare the AppStream PR for desktop 3.0.14.
gh workflow run prepare-desktop-appstream.yml --repo Legends/otp-harbor --ref master -f scope=desktop -f desktop_version=3.0.14

# Or prepare a combined release with the next available desktop version.
gh workflow run prepare-desktop-appstream.yml --repo Legends/otp-harbor --ref master -f scope=all -f desktop_version=auto
```

Open the AppStream-only PR linked in the starter's summary. Review its version and release URL, wait for the required checks, and merge it. The merge starts **Release OTP Harbor** in approval mode. If the matching AppStream entry is already on `master` and the version is available, the starter can dispatch the release directly. [AppStream preparation and validation](../release/CONTINUOUS_DELIVERY.md#prepare-desktop-appstream-metadata)

The release reserves one source and version plan, runs the validation and security gates, and prepares candidate artifacts. Review the candidate evidence and approve protected signing and promotion when prompted. The ordinary desktop starter uses Store prepare mode. See the [Store release procedure](../release/MICROSOFT_STORE.md) for a separate authorized upload workflow.

### Android-only release

In [Actions → Release OTP Harbor](https://github.com/Legends/otp-harbor/actions/workflows/release.yml), choose **Run workflow** on `master` and set `scope=mobile`, `android_version=auto`, and `mode=approval`. Leave bridge preparation disabled for a normal release.

```powershell
gh workflow run release.yml --repo Legends/otp-harbor --ref master -f scope=mobile -f android_version=auto -f mode=approval
```

### Verify publication by channel

| Channel | Completion evidence |
| --- | --- |
| GitHub desktop | Published `vX.Y.Z` resolves to the retained candidate source. Verify the Linux assets and signed integrity metadata before acceptance. |
| Microsoft Store | Download the retained `otp-harbor-microsoft-store-<version>` Actions artifact for Partner Center. Record submission, certification, and public version separately. |
| GitHub Android | Published `android-vX.Y.Z` has the signed APK and integrity evidence for that Android version. Verify the signature and test startup on a physical device. |
| Pages and F-Droid | Check the downstream workflow results and published release metadata for the channels that changed. |
| Flathub | Once the actual desktop tag is published, the maintainer manually updates the submission to the tag and the exact commit it resolves to. Verify the first AppStream entry at that tag and test the tagged Flatpak as described in the [submission preparation guide](../../packaging/flatpak/README.md#submission-preparation). |

Flathub submission and upstream AppStream preparation are separate operations. Follow the [Flathub submission policy](https://docs.flathub.org/docs/for-app-authors/requirements#generative-ai-policy) for the downstream manifest and PR.

### Recover a failed release

Start with the failed run summary. Record its source SHA, scope, and versions. Check for an active release run, a retained `release-plan-*` reservation, and a `release-candidate-*` artifact for the intended version.

| Observed state | Action |
| --- | --- |
| Starter rejected its inputs or handoff failed before reservation | Correct the inputs and run **Start desktop release** again for the same available version after confirming no active release run already owns it. A matching merged AppStream entry is reused. |
| A release run is still active | Follow that run through validation and approval. |
| Plan reserved, candidate absent, transient job failure | Use **Re-run failed jobs** on the original **Release OTP Harbor** run after addressing the failure. It retains the successful planning job's outputs and uses the original source commit. |
| Source needs to change after reservation | Fix the source through review and prepare the next available version. Reconcile any unpublished AppStream entry through an upstream PR. |
| Candidate retained and a channel failed | Run **Recover retained OTP Harbor release** for that channel using the original run ID, candidate artifact ID, and candidate SHA-256 from the preparation summary. Preserve channels that already published. |

[Release recovery runbook](../release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication) · [GitHub reruns](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/re-run-workflows-and-jobs)

### Production release scripts

Run the production workflow to execute these helpers with its source revision, artifacts, and approval context. The listed jobs and scripts are useful when inspecting logs or reproducing a diagnostic locally.

| Stage | Scripts and workflow |
| --- | --- |
| Resolve versions and preflight | [Resolve-ReleasePlan.ps1](../../scripts/release/shared/Resolve-ReleasePlan.ps1) and [release_plan.py](../../scripts/release/shared/release_plan.py) resolve source and version reservations. [Test-ReleaseSource.ps1](../../scripts/release/shared/Test-ReleaseSource.ps1), [Test-ReleaseEnvironment.ps1](../../scripts/release/shared/Test-ReleaseEnvironment.ps1), and [Test-ReleaseTagProtection.ps1](../../scripts/release/shared/Test-ReleaseTagProtection.ps1) check release prerequisites. |
| Collect validation evidence | [Reusable validation](../../.github/workflows/reusable-validation.yml) and [security audit](../../.github/workflows/security-audit.yml) run the required gates. [Write-TestEvidence.ps1](../../scripts/release/shared/Write-TestEvidence.ps1) records actual test counts and [Test-ReleaseGate.ps1](../../scripts/release/shared/Test-ReleaseGate.ps1) checks required job results. |
| Prepare the desktop payload | [Prepare-AvaloniaReleasePayload.ps1](../../scripts/release/shared/Prepare-AvaloniaReleasePayload.ps1) stages the publish. [Set-PackageUpdatePolicy.ps1](../../scripts/release/shared/Set-PackageUpdatePolicy.ps1) applies channel settings. [Apply-SignPathSignedPayload.ps1](../../scripts/release/windows/Apply-SignPathSignedPayload.ps1) verifies and applies returned signing output when that provider is enabled. [Desktop packaging workflow](../../.github/workflows/reusable-desktop-package.yml) |
| Build and verify Windows Store input | [Get-MicrosoftStoreVersion.ps1](../../scripts/release/windows/Get-MicrosoftStoreVersion.ps1) maps the desktop tag. [New-MicrosoftStoreMsix.ps1](../../scripts/release/windows/New-MicrosoftStoreMsix.ps1) creates the package. [Save-StoreReleaseArtifact.ps1](../../scripts/release/windows/Save-StoreReleaseArtifact.ps1) verifies or downloads the retained CI artifact. [Store packaging action](../../.github/actions/package-store/action.yml) |
| Build Linux artifacts | [Package-AvaloniaLinux.ps1](../../scripts/release/linux/Package-AvaloniaLinux.ps1) builds the portable archive and `.deb`. [Prepare-DesktopReleaseMetadata.ps1](../../scripts/release/shared/Prepare-DesktopReleaseMetadata.ps1) assembles the publication metadata. |
| Build and verify the Android APK | [Get-AndroidReleaseVersion.ps1](../../scripts/release/android/Get-AndroidReleaseVersion.ps1) resolves Android version fields. [New-AndroidRelease.ps1](../../scripts/release/android/New-AndroidRelease.ps1) packages the signed NativeAOT APK. [Test-AndroidRuntimePayload.ps1](../../scripts/release/android/Test-AndroidRuntimePayload.ps1) and [Get-AndroidSigningCertificateFingerprint.ps1](../../scripts/release/android/Get-AndroidSigningCertificateFingerprint.ps1) check the runtime and signing evidence. [Prepare-AndroidReleaseMetadata.ps1](../../scripts/release/shared/Prepare-AndroidReleaseMetadata.ps1) prepares publication metadata. [Android packaging workflow](../../.github/workflows/reusable-android-package.yml) |
| Prepare manifests and update feeds | [New-ReleaseArtifactManifest.ps1](../../scripts/release/shared/New-ReleaseArtifactManifest.ps1) and [Test-ReleaseArtifactManifest.ps1](../../scripts/release/shared/Test-ReleaseArtifactManifest.ps1) create and verify integrity metadata. [Get-NetSparkleReleasePolicy.ps1](../../scripts/release/shared/Get-NetSparkleReleasePolicy.ps1), [Generate-AvaloniaAppcast.ps1](../../scripts/release/shared/Generate-AvaloniaAppcast.ps1), [Test-AvaloniaAppcast.ps1](../../scripts/release/shared/Test-AvaloniaAppcast.ps1), [Test-NetSparkleDesktopBundle.ps1](../../scripts/release/shared/Test-NetSparkleDesktopBundle.ps1), and [Test-Ed25519Signature.ps1](../../scripts/release/shared/Test-Ed25519Signature.ps1) prepare or verify the signed update assets. |
| Retain and promote the candidate | [New-ReleaseCandidate.ps1](../../scripts/release/shared/New-ReleaseCandidate.ps1), [release_candidate.py](../../scripts/release/shared/release_candidate.py), and [release_notes.py](../../scripts/release/shared/release_notes.py) assemble evidence and release notes. [Test-CandidateOrigin.ps1](../../scripts/release/shared/Test-CandidateOrigin.ps1) and [Test-ProductionCandidate.ps1](../../scripts/release/shared/Test-ProductionCandidate.ps1) verify the candidate before [github_release.py](../../scripts/release/shared/github_release.py) publishes the approved GitHub assets. [Promotion workflow](../../.github/workflows/reusable-promote.yml) |
| Submit and reconcile Microsoft Store | [partner_center.py](../../scripts/release/windows/partner_center.py) communicates with Partner Center. [Restore-StoreSubmissionState.ps1](../../scripts/release/windows/Restore-StoreSubmissionState.ps1) restores retained retry evidence. [Get-PublicMicrosoftStoreVersion.py](../../scripts/release/windows/Get-PublicMicrosoftStoreVersion.py), [Sync-PublicMicrosoftStoreVersion.py](../../scripts/release/windows/Sync-PublicMicrosoftStoreVersion.py), and [Set-PublicMicrosoftStoreVersion.ps1](../../scripts/release/windows/Set-PublicMicrosoftStoreVersion.ps1) help verify and record public availability. [Store submission workflow](../../.github/workflows/reusable-store-submission.yml) |
| Update downstream channels | [Update-ReadmeReleases.py](../../scripts/release/shared/Update-ReadmeReleases.py) refreshes public release metadata. [Select-PublishedUpdateFeed.ps1](../../scripts/release/shared/Select-PublishedUpdateFeed.ps1) selects a published feed for Pages. [Build-FDroidRepository.py](../../scripts/release/android/Build-FDroidRepository.py) and [Restore-FDroidRepository.py](../../scripts/release/android/Restore-FDroidRepository.py) maintain the separately signed F-Droid repository. [F-Droid channel operations](../android/FDROID_SIGNING_AND_UPDATES.md) · [Flathub packaging](../../packaging/flatpak/README.md) |

For local Windows installer diagnostics, use [New-WindowsMsi.ps1](../../scripts/release/windows/New-WindowsMsi.ps1) and [New-WindowsSetup.ps1](../../scripts/release/windows/New-WindowsSetup.ps1). The optional macOS package probe uses [Package-AvaloniaMacOS.ps1](../../scripts/release/macos/Package-AvaloniaMacOS.ps1).

## Record a platform check

Record the source commit or published tag, artifact SHA-256 where available, platform and architecture, app version, distribution, and result. For a graphical Linux check, include the desktop session and whether the app was native or Flatpak. Attach CI run links and use sanitized diagnostics.

On the appropriate test targets, verify startup and the expected version, account add and edit, code generation, lock and unlock, backup and restore, and update ownership. Use a graphical session for clipboard, camera, and system-authentication prompts. Use synthetic data for every recorded result.
