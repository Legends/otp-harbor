# OTP Harbor developer guide

This document is the development entry point for OTP Harbor. It covers the toolchain, repository layout, local workflows, platform-specific requirements, CI and release boundaries, and every PowerShell helper maintained in the repository.

OTP Harbor is security-sensitive. Never use real OTP seeds, passwords, vaults, backup passwords, signing keys, tokens, or personal backup artifacts as development fixtures. Follow [AGENTS.md](../AGENTS.md), [CONTRIBUTING.md](../CONTRIBUTING.md), the [threat model](security/THREAT_MODEL.md), and the relevant release or security runbook before changing a sensitive workflow.

## Required development tools

| Tool | Development use |
| --- | --- |
| Git | Source control, safe source-launcher updates, version metadata, release-tag validation, and tracked-asset policy checks. |
| PowerShell | Runs the repository's development, test, validation, asset, security, and release automation. PowerShell 7 is recommended for cross-platform work; some Windows-only scripts require Windows APIs or an elevated session. |
| Pinned .NET SDK | Builds and tests all projects. The exact SDK is pinned by [`global.json`](../global.json). |
| NuGet and [`NuGet.config`](../NuGet.config) | Restores the locked dependency graph through the `dotnet` CLI. Android and release validation expect locked restores. |
| An editor or IDE | Visual Studio, JetBrains Rider, VS Code, or another C# editor may be used. The command-line workflows remain authoritative. |

## Platform-specific and optional tools

Install only the tools required by the platform or workflow being changed.

| Tool | Development use |
| --- | --- |
| .NET Android workload | Builds `OtpHarbor.Android.sln` and the Android host projects. Install with `dotnet workload install android --skip-manifest-update`. |
| Android SDK and Platform-Tools | Supplies Android build tools and `adb` for device discovery, installation, relaunch, and logs. `ANDROID_HOME` or the standard `%LOCALAPPDATA%\Android\Sdk` location is used by the scripts. |
| JDK 21 | Used by Android release builds and signing tooling in CI. `keytool` creates or inspects the external release keystore. |
| `apksigner` | Verifies the production APK signature and exposes the signing certificate consumed by release validation. It is resolved from the Android SDK build-tools directory. |
| Windows SDK `makeappx.exe` | Creates the unsigned Microsoft Store submission MSIX. It is not an end-user sideload package. |
| WiX Toolset `5.0.2` | Builds and validates the Windows MSI and custom setup bundle. CI installs it with `dotnet tool install --global wix --version 5.0.2`. |
| NetSparkle appcast generator `2.9.0` | Generates signed desktop update appcasts. Install `NetSparkleUpdater.Tools.AppCastGenerator` as a global .NET tool when working on direct-update releases. |
| SignPath | Optional hosted Windows signing workflow. Signing results are applied and verified locally by repository automation; private signing material must never enter the repository. |
| Apple/Xcode command-line tools | `codesign`, `hdiutil`, `xcrun notarytool`, `stapler`, and Gatekeeper validation are used for signed and notarized macOS packages. |
| Linux packaging tools | `tar` creates portable archives, `dpkg-deb` creates and inspects DEB packages, and `ldd` validates native runtime dependencies. |
| Hyper-V PowerShell module | Creates the guarded Ubuntu test-VM network and discovers the configured VM during Windows-hosted Linux testing. |
| OpenSSH client and server | Windows uses `ssh` and `scp` to transfer and run the Linux test build. The Ubuntu VM requires `openssh-server`. |
| `rsync` | Synchronizes the transferred source tree inside the Ubuntu VM without copying build outputs or Git metadata. |
| WSL/WSLg | Provides quick Linux development checks. Use the Hyper-V VM or a physical target for end-user acceptance testing. |
| PowerShell SecretManagement and SecretStore | Preferred optional storage for the GitHub token used by branch-protection scripts. The Windows-only fallback is a current-user DPAPI-protected file. |
| GitHub Actions | Authoritative multi-platform CI, security audits, packaging, release publication, website deployment, and icon-pack compatibility checks. |
| `System.Drawing` on Windows | Used by the reviewed asset-generation and screenshot scripts; it is loaded by those scripts rather than added as a separate repository tool. |

## Primary frameworks and test libraries

| Framework or library | Role |
| --- | --- |
| Avalonia | Shared native desktop/mobile UI, themes, controls, headless UI tests, and Android hosting. |
| FluentResults | Explicit result-based control flow for expected failures. |
| Serilog | Structured diagnostics with repository redaction controls. |
| Otp.NET | TOTP generation and validation primitives. |
| QRCoder and ZXing.Net | QR generation and decoding. |
| OpenCvSharp | Desktop camera capture behind `OtpHarbor.Camera.OpenCv`. |
| AndroidX Camera, Core, and RecyclerView | Android camera lifecycle, platform compatibility, and native account-list rendering. |
| xUnit v3 | Unit, integration, platform, and regression tests. |
| Moq and Moq.AutoMock | Dependency isolation in tests. |
| FluentAssertions | Readable behavioral assertions. |

Package versions are defined by the project files and lock files. Update them only as an explicit dependency review.

## Solutions and project boundaries

- [`OtpHarbor.sln`](../OtpHarbor.sln) contains the desktop, shared, infrastructure, persistence, installer, updater, and test projects. Desktop-only work does not require the Android workload.
- [`OtpHarbor.Android.sln`](../OtpHarbor.Android.sln) contains the Android platform, mobile UI, Android host, and their shared dependencies.

| Project | Responsibility |
| --- | --- |
| `OtpHarbor.Core` | Domain models, enums, contracts, validation, and security abstractions. |
| `OtpHarbor.Localization` | Platform-neutral translated resources, typed keys, culture resolution and resource lookup for all hosts. |
| `OtpHarbor.Infrastructure` | Concrete security orchestration, settings, logging, account, import/export, and backup services. |
| `OtpHarbor.DAL` | Persistence, filesystem access, and storage mapping. |
| `OtpHarbor.Camera.OpenCv` | Desktop OpenCV camera capture and QR scanning. |
| `OtpHarbor.Platform.Windows`, `OtpHarbor.Platform.Linux`, `OtpHarbor.Platform.MacOS`, `OtpHarbor.Platform.Unix` | Operating-system integrations. |
| `OtpHarbor.Platform.Android` | Android Keystore, biometric/device-credential, and Android platform services. |
| `OtpHarbor.UI.Avalonia.Shared` | Shared Avalonia controls and presentation contracts. |
| `OtpHarbor.UI.Avalonia.Desktop` | Desktop views, view models, startup, composition, and UI adapters. |
| `OtpHarbor.UI.Avalonia.Mobile` | Shared mobile views and mobile presentation logic. |
| `OtpHarbor.UI.Avalonia.Android` | Android application host and native Android presentation adapters. |
| `OtpHarbor.Installer` | Custom Windows installer UI. |
| `OtpHarbor.Updater` | Desktop updater/install support. |
| `OtpHarbor.Tests`, `OtpHarbor.Tests.Avalonia.Headless`, `OtpHarbor.Tests.Unix` | Unit, regression, headless UI, integration, and Unix-specific tests. |

Keep MVVM boundaries strict, keep security and persistence policy out of code-behind, and register desktop composition in `src/ui/OtpHarbor.UI.Avalonia.Desktop/Startup/AvaloniaCompositionRoot.cs`.

All translated text is maintained in `src/shared/OtpHarbor.Localization/Resources`; UI projects
keep only presentation adapters. See [common localization](architecture/COMMON_LOCALIZATION.md)
for adding keys/languages and [the duplication audit](architecture/DUPLICATION_AUDIT.md)
for further shared-code opportunities.

Desktop and Android settings share the same general FAQ items and translations;
keep platform-specific navigation or instructions in the relevant resource scope.
For example, the older-version import answer uses the Android Spanish menu label
“Configuración” and the desktop Spanish label “Ajustes”. Android storage locations
belong to Support & diagnostics; About contains app information and links.
The desktop About panel uses the shared control's `compact` class for smaller
title, logo and link typography suitable for a settings window. Android keeps the
standard mobile sizes, and both presentations retain minimum 44-pixel link targets.

## Initial setup

```powershell
git clone https://github.com/Legends/otp-harbor.git
cd otp-harbor
dotnet --version
dotnet restore OtpHarbor.sln --configfile NuGet.config
dotnet build OtpHarbor.sln -c Debug
dotnet test OtpHarbor.sln -c Debug
```

`dotnet --version` must match `sdk.version` in `global.json`. Restore Android independently when Android work is required:

```powershell
dotnet workload install android --skip-manifest-update
dotnet restore OtpHarbor.Android.sln --locked-mode --configfile NuGet.config
dotnet build OtpHarbor.Android.sln -c Debug --no-restore
```

## Common development workflows

Run the desktop application:

```powershell
dotnet run --project .\src\ui\OtpHarbor.UI.Avalonia.Desktop\OtpHarbor.UI.Avalonia.Desktop.csproj
```

Run the full desktop solution tests:

```powershell
dotnet test OtpHarbor.sln -c Debug
```

Run the faster PR-style subset after a Release build:

```powershell
dotnet test OtpHarbor.sln -c Release --no-build --filter "FullyQualifiedName!~Integration&FullyQualifiedName!~IdleMonitoringBackgroundServiceTests&FullyQualifiedName!~UserActivityServiceTests"
```

Prefer a targeted project or test-class filter while iterating. Run the full relevant suite before handing off a cross-cutting or security-sensitive change.

### Safe source launcher

[`Start-OTP-Harbor.ps1`](../Start-OTP-Harbor.ps1) is a developer/source-user convenience, not a signed binary update channel:

```powershell
.\Start-OTP-Harbor.ps1
```

It validates Git and the pinned .NET SDK, checks `origin/master`, permits only a safe fast-forward, restores and builds when required, and starts the verified Release output. It refuses dirty, ahead, or diverged checkouts and never discards local files.

### Android device testing

Use [`platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1`](../platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1) to build only when inputs changed, select the connected device ABI, install the isolated `.debug` application with `adb install -r`, preserve app data, and relaunch it. See [Android foundation](android/FOUNDATION.md) for platform architecture and [Android release and signing](release/ANDROID.md) for production packaging.

### Linux testing

Use WSL/WSLg for quick checks. Use the guarded Hyper-V workflow for full Linux desktop behavior. Commands and VM prerequisites are in [Desktop test commands](testing/DESKTOP_APP_TEST_COMMANDS.md) and [Ubuntu Hyper-V network](testing/UBUNTU_HYPERV_NETWORK.md).

## CI, releases, and security review

GitHub Actions restores through `NuGet.config`, builds Release configurations, and runs platform-specific and security checks. Start production releases with a manual dispatch from `master`. The promotion jobs create the stable tags after approval. [Release commands](release/CONTINUOUS_DELIVERY.md#release-commands)

- Desktop uses `v<major>.<minor>.<patch>`.
- Android uses `android-v<major>.<minor>.<patch>`.

Read [Microsoft Store release](../platforms/windows/distribution/microsoft-store/RUNBOOK.md), [Android release and signing](release/ANDROID.md), [automatic updates](security/AUTO_UPDATE.md), and [signing-key rotation](security/SIGNING_KEY_ROTATION.md) before changing package identity, signing, update feeds, manifests, or release automation.

Password handling, KDF parameters, vault/envelope formats, import/export formats, backups, logging/redaction, quick unlock, update verification, and signing changes require explicit threat, data-flow, compatibility, and test analysis.

## PowerShell script catalog

Use the [PowerShell catalog](POWERSHELL_SCRIPTS.md) to find a script by platform
or file name. Each entry links to its source and lists its purpose, parameter
sets, declared defaults, and invocation syntax. Windows-to-Linux VM scripts
have their own section. Shared includes platform-independent tools and tools
that target more than one desktop platform.

From the repository root in PowerShell 7, filter the current checkout or check
the generated catalog.

```powershell
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Platform Android
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Platform '*Linux*'
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Name '*Flatpak*'
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Check
```

When adding or changing a script, keep its comment-based help current. Use
[script notes](../tools/documentation/powershell-script-notes.json) for platform overrides,
runtime-dependent defaults, or examples that need extra context. Regenerate
with `./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Write`. The catalog reads
PowerShell syntax and help without running the listed scripts. Run
`./testing/scripts/validation/Test-TestingScriptLayout.ps1` to validate script paths
and references after moving files.

## Related developer documentation

- [Documentation index](README.md)
- [Contribution guide](../CONTRIBUTING.md)
- [Android foundation](android/FOUNDATION.md)
- [Desktop test commands](testing/DESKTOP_APP_TEST_COMMANDS.md)
- [Community platform testing](testing/COMMUNITY_PLATFORM_TESTING.md)
- [Security verification](security/SECURITY_VERIFICATION.md)
- [Code-signing policy](../CODE_SIGNING_POLICY.md)
- [Automatic updates](security/AUTO_UPDATE.md)
- [Microsoft Store release](../platforms/windows/distribution/microsoft-store/RUNBOOK.md)
- [Android release and signing](release/ANDROID.md)
