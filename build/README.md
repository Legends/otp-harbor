# Repository scripts

Run scripts from any working directory using their full paths, or use the paths
below from the repository root. Relative dependencies are resolved from the script
location; repository discovery also supports source archives without `.git`.

The [PowerShell catalog](../docs/POWERSHELL_SCRIPTS.md) lists each script by
platform with its purpose, parameter sets, defaults, and invocation syntax.
Use `./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Platform '*Linux*'` to see both
Linux scripts and Windows-to-Linux VM scripts. Use `-Write` to refresh the
catalog after adding or changing scripts and `-Check` to verify it is current.

```text
build/scripts/
  common/                 toolchain pins and build reuse
  orchestration/          appcasts, release metadata and artifact validation
  integrity/              security validation entry points
  validation/             deterministic repository/packaging/localization checks
marketing/scripts/        capture, provenance, generation and website preview
platforms/
  android/testing/        device installation and synthetic installer tests
  android/distribution/fdroid/  repository configuration and signing scripts
  android/release/scripts/      APK versioning and signing
  linux/testing/          WSL launch, local Flatpak builds, Linux VM setup and sync
  linux/release/scripts/  DEB and tarball assembly
  macos/release/scripts/  macOS packaging
  windows/scripts/run/    local Windows publish and run
  windows/distribution/microsoft-store/  MSIX assembly and Store operations
  windows/testing/        Store migration, desktop fixtures and previews
testing/
  scripts/                repository and test path discovery
  fixtures/               synthetic fixtures and generators
```

Add platform-specific scripts to the relevant task or platform folder. iOS has no
current host.

## Common commands

```powershell
./platforms/windows/scripts/development/Publish-And-Run-AvaloniaWindows.ps1
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1 -BuildOnly
./platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1
./platforms/windows/distribution/microsoft-store/scripts/Save-StoreReleaseArtifact.ps1 -ReleaseTag v3.0.4
./testing/scripts/validation/Test-TestingScriptLayout.ps1
python -m unittest discover -s build/scripts/validation -p 'test_*.py'
```

The layout check parses all PowerShell scripts and validates script-relative
dependencies, documentation/workflow references and repository discovery.
See [local output locations](../artifacts/README.md) for artifact rules.

Scripts that install, launch, clear development accounts, contact signing services
or publish releases retain their own explicit opt-in parameters. Layout validation
does not execute those operations or access a live vault.

## WSL

Open the Ubuntu WSL terminal and change to your Git checkout. If your checkout
is at `E:\Repos\OTP-Harbor`, use this path. This directory contains
`OtpHarbor.sln` and `build/scripts/`.

```bash
cd /mnt/e/Repos/OTP-Harbor
```

### 1. Build, install, and run the local Flatpak

The [Flatpak builder](../platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh) builds or
reuses the bundle from the working tree. It automatically includes new,
non-ignored application source files and resources. It saves the bundle under
`artifacts/flatpak`. Set up the SDK and runtime from the
[Flatpak manifest](../platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.yml) first.
The install uses the existing runtime and launches the `local-validation`
branch after the install succeeds.

```bash
metadata=$(bash platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh) &&
  bundle=$(python3 -c 'import json, sys; print(json.load(sys.stdin)["file"])' <<< "$metadata") &&
  flatpak install --user --or-update --no-deps --no-related --bundle "artifacts/flatpak/$bundle" &&
  flatpak run --branch=local-validation io.github.legends.otp-harbor
```

To launch the installed Flatpak again, run this from any directory in WSL.

```bash
flatpak run --branch=local-validation io.github.legends.otp-harbor
```

### 2. Run the current source

The [WSL launcher](../platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh) builds or reuses a
desktop Debug build and opens it through WSLg. It uses the SDK pinned by
`global.json` and checks `DOTNET_ROOT`, `~/.dotnet`, and the local OTP Harbor
Flatpak SDK setup when the SDK on `PATH` cannot satisfy the pin.
It also reuses the VM launcher's versioned user-local install. On x86-64 an
online run downloads and verifies the pinned SDK if needed. Offline mode
requires an existing installation.

To start or reopen the app from the current source, run this from the checkout.

```bash
bash platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh
```

To run at 100% scale with offline restore, use a local feed with the required
`.nupkg` files and run this from the checkout.

```bash
AVALONIA_GLOBAL_SCALE_FACTOR=1 bash platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh --offline
```

The default offline feed is `${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor/wsl-nuget-feed`.
Set `OTP_HARBOR_WSL_NUGET_FEED` to use a different local feed.
Offline restore uses cached certificate revocation data and skips the live
vulnerability audit for this local run. [NuGet revocation checks](https://learn.microsoft.com/en-us/nuget/reference/errors-and-warnings/nu3028).

Use the [Ubuntu VM installer](../platforms/linux/scripts/testing/ubuntu-vm/Install-OtpHarborFlatpakOnUbuntuVm.ps1)
for an Ubuntu VM reached over SSH.
