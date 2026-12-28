# OTP Harbor repository restructuring proposal

## Handoff for the next agent

**Status:** The moves are committed and the developer entry points are under validation on `handoff/otp-harbor-20261227`, the continuation of `refactor/repository-layout`.

Start at the repository root. Read `AGENTS.md`, the [layout](../REPOSITORY_LAYOUT.md), the [operations runbook](../../../RUNBOOK.md) and the local acceptance ledger at `.codex/tasks/repository-layout-migration.md` when available. The tracked [script migration map](../../reference/SCRIPT_MIGRATION.tsv) records former script paths. Check the current Git revision against the ledger before editing. PR #139 merged separately and is already integrated.

This document includes the supplied proposal so it can be used without access to the original ChatGPT conversation. The layouts and commands below are proposed targets. The repository assessment and timing estimates need confirmation during the inventory.

## 1. Repository assessment

OTP Harbor is evolving as one product across multiple platforms with independent distribution channels, release cycles, signing requirements, marketing assets, and test environments. The proposed structure separates **application source code from platform-specific product operations**. It uses a platform-oriented monorepo with shared application architecture and centralized build orchestration.

- For application development, start in `src/` or `tests/`.
- For building, testing, packaging, marketing, or releasing a platform, start in `platforms/<platform>/`.

The original review of the public `master` branch found 19 .NET project directories at the root, alongside packaging, scripts, documentation, website assets, Android metadata, and build configuration. The application was already logically separated into Core, DAL, Infrastructure, Localization, platform implementations, and shared, desktop, and mobile Avalonia UI. Preserve those project boundaries and use the migration to improve physical organization and discoverability. Keep application source and shared infrastructure reusable across platforms. [OTP Harbor repository](https://github.com/Legends/otp-harbor)

| Area | Organization at the time of the proposal | Proposed organization |
| --- | --- | --- |
| Application projects | Repository root | `src/` |
| Platform implementations | Repository root | `src/platforms/` |
| UI projects | Repository root | `src/ui/` |
| Automated tests | Repository root | `tests/` |
| Packaging | `packaging/` | Platform-specific directories |
| Scripts | `scripts/` | Shared tooling or platform-specific scripts |
| Store metadata | Multiple locations | Platform distribution channels |
| Marketing | Multiple locations | Shared branding and platform marketing |
| Test environments | Inventory pending | Dedicated testing structure |
| Build outputs | `artifacts/` | Standardized generated artifacts |
| Website | `site/` | Retain `site/` |
| CI/CD | `.github/` | Retain `.github/` |

## 2. Recommended repository structure

| Root directory | Purpose |
| --- | --- |
| `.github/` | GitHub Actions, CI/CD, and repository configuration |
| `src/` | .NET application source |
| `tests/` | Automated tests and their fixtures |
| `platforms/` | Platform-specific product operations |
| `testing/` | Test environments and manual acceptance testing |
| `build/` | Shared build and release orchestration |
| `marketing/` | Cross-platform branding and marketing |
| `docs/` | Architecture, security, and developer documentation |
| `site/` | Public website source |
| `fastlane/` | Standard Android metadata discovery path |
| `artifacts/` | Generated builds and release artifacts, subject to the tracked-file inventory |

Use `platforms/windows/`, `platforms/linux/`, `platforms/android/`, `platforms/macos/`, and `platforms/ios/` as the naming convention. Create future platform and channel folders when their implementation begins.

Keep `AGENTS.md`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `NuGet.config`, `OtpHarbor.sln`, `OtpHarbor.Android.sln`, the root README, `CONTRIBUTING.md`, `SECURITY.md`, and `LICENSE.txt` at the root. Keep other existing legal, security, and repository configuration files at the root where appropriate.

## 3. Platform-specific structure

The Windows directory illustrates the responsibilities shared by each platform's operations tree. Future Apple distribution channels are illustrative.

```text
platforms/windows/
├── README.md
├── marketing/
│   ├── images/
│   ├── screenshots/
│   │   ├── light/
│   │   └── dark/
│   ├── illustrations/
│   └── copy/
├── scripts/
│   ├── build/
│   ├── run/
│   └── verify/
├── packaging/
│   └── msix/
├── release/
│   ├── notes/
│   ├── checklists/
│   └── scripts/
├── distribution/
│   └── microsoft-store/
│       ├── metadata/
│       ├── screenshots/
│       ├── packaging/
│       └── scripts/
└── testing/
    ├── smoke/
    └── acceptance/
```

| Folder | Responsibility |
| --- | --- |
| `marketing/` | Platform-specific marketing source material |
| `marketing/images/` | Promotional images and graphics |
| `marketing/screenshots/` | Approved application screenshots |
| `marketing/illustrations/` | Platform-specific product illustrations |
| `marketing/copy/` | Descriptions and promotional text |
| `scripts/` | Local development, build, launch, and verification |
| `packaging/` | Package definitions, manifests, and packaging resources |
| `release/` | Release notes, validation checklists, and release orchestration |
| `distribution/` | Channel-specific requirements and submission tooling |
| `testing/` | Platform-specific smoke and acceptance tests |

Use `distribution/` as the shared name for stores, GitHub Releases, and self-hosted F-Droid. A blank cell below reflects an unspecified status in the supplied proposal. Confirm it during the inventory.

| Distribution channel | Windows | Linux | Android | macOS | iOS |
| --- | --- | --- | --- | --- | --- |
| GitHub Releases | — | | | Optional | — |
| Microsoft Store | | — | — | — | — |
| Flathub | — | | — | — | — |
| Self-hosted F-Droid | — | — | | — | — |
| Official F-Droid | — | — | Candidate | — | — |
| Google Play | — | — | Optional | — | — |
| Mac App Store | — | — | — | Optional | — |
| Apple App Store | — | — | — | — | Planned |

## 4. Application source code

Relocate the projects while preserving assemblies, namespaces, project boundaries, and dependencies. Keep a single desktop Avalonia implementation for Windows, Linux, and macOS wherever technically feasible.

```text
src/
├── shared/
│   ├── OtpHarbor.Core/
│   ├── OtpHarbor.DAL/
│   ├── OtpHarbor.Infrastructure/
│   └── OtpHarbor.Localization/
├── ui/
│   ├── OtpHarbor.UI.Avalonia.Shared/
│   ├── OtpHarbor.UI.Avalonia.Desktop/
│   ├── OtpHarbor.UI.Avalonia.Mobile/
│   └── OtpHarbor.UI.Avalonia.Android/
├── platforms/
│   ├── OtpHarbor.Platform.Windows/
│   ├── OtpHarbor.Platform.Linux/
│   ├── OtpHarbor.Platform.Unix/
│   ├── OtpHarbor.Platform.MacOS/
│   └── OtpHarbor.Platform.Android/
└── components/
    ├── OtpHarbor.Camera.OpenCv/
    ├── OtpHarbor.Installer/
    └── OtpHarbor.Updater/
```

Inventory the Installer and Updater consumers before choosing their final location. Preserve historical and currently used functionality. A future `OtpHarbor.UI.Avalonia.iOS` could live under `src/ui/` and reuse the existing mobile UI. The proposed tree represents a conceptual architecture. Verify the actual MSBuild project-reference graph during the inventory.

## 5. Testing architecture

Preserve the current automated test projects initially. Add a new project only for a meaningful isolation or runtime requirement.

```text
tests/
├── OtpHarbor.Tests/
├── OtpHarbor.Tests.Avalonia.Headless/
└── OtpHarbor.Tests.Unix/
```

Use shared test environments and scenarios from platform-specific acceptance scripts in `platforms/<platform>/testing/`.

```text
testing/
├── README.md
├── environments/
│   ├── linux/
│   │   ├── antix/
│   │   ├── ubuntu-vm/
│   │   └── wsl/
│   ├── windows/
│   │   └── native/
│   └── android/
│       ├── physical-device/
│       └── emulator/
├── fixtures/
│   ├── demo-vaults/
│   ├── import-formats/
│   └── synthetic-accounts/
├── scenarios/
│   ├── installation/
│   ├── upgrade/
│   ├── authentication/
│   ├── backup-restore/
│   └── localization/
└── scripts/
```

| Environment | Primary validation |
| --- | --- |
| Windows native | Desktop UI, Windows Hello, MSIX, Store behavior |
| antiX laptop | Lightweight Linux compatibility, native authentication, keyring behavior |
| Ubuntu VM | DEB, tarball, Flatpak, installation and upgrade |
| WSL | Linux build scripts, CLI operations, automated tests |
| Physical Android | Biometric authentication, camera, Android Keystore, performance |
| Android emulator | Repeatable UI tests, multiple Android API levels and screen sizes |
| macOS native (future) | Keychain, signing, notarization, desktop UI |
| iOS simulator or device (future) | Mobile UI, Keychain, authentication, deployment |

Use native Linux to verify graphical desktop sessions, secret-service integration, and sandbox behavior. Keep machine-specific configuration, IP addresses, SSH credentials, device serial numbers, and personal data out of Git.

## 6. Shared build and release infrastructure

```text
build/
├── README.md
├── scripts/
│   ├── common/
│   ├── orchestration/
│   ├── versioning/
│   ├── integrity/
│   └── validation/
├── configuration/
│   └── release-channels.json
└── tooling/
```

The shared infrastructure should own repository root and path resolution, build configuration and version calculation, build caching and fingerprinting, logging and command execution, artifact naming and checksum generation, release metadata and integrity verification, toolchain and prerequisite validation, and common release orchestration. Preserve and reorganize the existing build-reuse logic, platform release scripts, artifact validation, and provenance checks. [Security verification documentation](https://github.com/Legends/otp-harbor/blob/master/docs/security/SECURITY_VERIFICATION.md)

GitHub Actions should use the same local build and verification entry points where practical. Workflows should provide permissions, secrets, runner configuration, and orchestration. Packaging logic belongs in the reusable implementation.

## 7. Standardized developer commands

The following are root developer interfaces. See the [build runbook](../../../build/RUNBOOK.md) for implemented combinations and host prerequisites.

```powershell
.\build.ps1 -Platform Windows
.\build.ps1 -Platform Linux
.\build.ps1 -Platform Android

.\run.ps1 -Platform Windows
.\run.ps1 -Platform Android -Environment Emulator

.\test.ps1 -Platform All
.\test.ps1 -Platform Linux -Environment AntiX

.\package.ps1 -Platform Linux -Format Deb
.\package.ps1 -Platform Linux -Format Flatpak
.\package.ps1 -Platform Android -Format Apk

.\release.ps1 -Platform Android -Channel GitHub -WhatIf
```

Dispatch to platform-specific scripts. Provide compatible shell entry points for Linux and macOS where needed. Keep Flatpak and F-Droid build environments free of a mandatory PowerShell installation. Provide a non-publishing release validation mode. Require explicit authorization and the appropriate protected CI environment for publication.

## 8. Generated artifacts

Keep release binaries separate from packaging definitions and source files.

```text
artifacts/
├── windows/
│   ├── build/
│   ├── packages/
│   │   └── msix/
│   ├── release/
│   └── test-results/
├── linux/
│   ├── build/
│   ├── packages/
│   │   ├── deb/
│   │   ├── tarball/
│   │   └── flatpak/
│   ├── release/
│   └── test-results/
├── android/
│   ├── build/
│   ├── packages/
│   │   └── apk/
│   ├── release/
│   └── test-results/
├── website/
├── distribution/
│   └── fdroid/
│       └── repo/
├── logs/
├── screenshots/
└── cache/
```

| Content | Commit to Git? |
| --- | --- |
| Source code | Yes |
| Package definitions and manifests | Yes |
| Release scripts | Yes |
| Approved marketing images | Yes |
| Store descriptions | Yes |
| Compiled binaries | No |
| Generated APK, MSIX, and DEB | No |
| Generated F-Droid repository | Publish through deployment |
| Temporary screenshots | No |
| Test execution logs | No |
| Signing certificates and private keys | Never commit private key material |

Inventory existing tracked files under `artifacts/` before changing `.gitignore`. Identify authoritative inputs and retained evidence individually. Define an explicit retention policy for retained Microsoft Store submission artifacts and protect them from routine build-cache cleanup.

## 9. Marketing and images

Separate the canonical assets by ownership.

| Level | Location example | Contents |
| --- | --- | --- |
| Global branding | `marketing/branding/` | Logos, master artwork, guidelines, typography, and colors |
| Platform marketing | `platforms/android/marketing/` | Approved screenshots, graphics, descriptions, and illustrations |
| Distribution-channel marketing | `platforms/windows/distribution/microsoft-store/` | Store-specific image dimensions, localized listings, and submission material |

```text
marketing/
├── branding/
│   ├── logos/
│   ├── icons/
│   ├── colors/
│   └── guidelines/
├── campaigns/
│   ├── product-hunt/
│   ├── reddit/
│   └── social-media/
├── templates/
├── press-kit/
└── copy/
```

Maintain a canonical source image and derive variants when channels need different dimensions, formats, or localization. Keep Avalonia onboarding illustrations and other embedded runtime resources within their owning .NET projects.

## 10. Distribution tooling conventions

External tooling discovery and compatibility take precedence over directory symmetry.

### F-Droid

Keep `fastlane/metadata/android/` for upstream discovery, with locales such as `en-US/` and `de-DE/`. Put self-hosted infrastructure in `platforms/android/distribution/fdroid/` with `config/`, `scripts/`, and a `README.md`. Put generated repository output in `artifacts/distribution/fdroid/repo/`. Preserve the existing repository URL, subscriptions, and signing identity. [Public F-Droid endpoint](https://legends.github.io/otp-harbor/fdroid/repo/)

### Flathub

```text
platforms/linux/
├── packaging/
│   └── flatpak/
└── distribution/
    └── flathub/
        ├── metadata/
        ├── screenshots/
        ├── manifest/
        └── scripts/
```

Maintain one authoritative Flatpak manifest where possible. If Flathub needs a different submission representation, generate or synchronize it deterministically.

### Microsoft Store

```text
platforms/windows/
├── packaging/
│   └── msix/
└── distribution/
    └── microsoft-store/
        ├── metadata/
        ├── screenshots/
        ├── packaging/
        └── scripts/
```

The packaging directory defines how to produce an MSIX. The Microsoft Store distribution directory owns Store-specific identity, submission requirements, and tooling.

### GitHub Actions

Keep workflow YAML in `.github/workflows/` alongside `.github/actions/`, issue templates, `CODEOWNERS`, and `dependabot.yml`. Relocate the reusable implementation logic into the appropriate shared or platform directory.

## 11. Documentation

```text
docs/
├── architecture/
│   ├── repository-layout.md
│   ├── application-architecture.md
│   └── adr/
├── development/
│   ├── getting-started.md
│   ├── prerequisites.md
│   └── coding-guidelines.md
├── security/
├── testing/
├── release/
├── user-guides/
└── troubleshooting/
```

Proposed initial ADR path: `docs/architecture/adr/0001-platform-oriented-monorepo.md`. Reconcile the numbering and location with the repository's existing ADRs before creating it. Give each major directory a concise `README.md` covering its purpose, authoritative inputs, generated outputs, and commands. Document directory ownership in root `AGENTS.md` so future coding agents can place new files consistently.

## 12. Reference migration

Inventory and update explicit paths and implicit working-directory assumptions.

| Reference category | What to check |
| --- | --- |
| Solution files | `.sln` project paths |
| Project references | `.csproj` and `ProjectReference` |
| MSBuild | Relative imports, resource paths, targets, and properties |
| Avalonia | Embedded assets, resource includes, and generated files |
| PowerShell | `$PSScriptRoot` and relative paths |
| Bash | Script directory and working-directory assumptions |
| GitHub Actions | Working directories, path filters, and script paths |
| Build caching | Source fingerprints, cache keys, and input paths |
| Packaging | Manifest locations, package inputs, and resources |
| Signing | Signing input paths and verification scripts |
| Website | Images, download links, and generated content |
| F-Droid | Metadata discovery and deployment output |
| Flathub | Manifest source paths and referenced files |
| Tests | Fixtures, snapshots, and repository root resolution |
| IDE configurations | Launch profiles, tasks, and solution configuration |
| Documentation | Markdown links and command examples |
| Security scanning | Gitleaks configuration, exclusions, and allowlists |
| AI tooling | `AGENTS.md` and repository-specific agent instructions |
| Local infrastructure | VM, WSL, ADB, and remote test execution scripts |

Use validated, centralized repository-root resolution in scripts. Reuse MSBuild's project and repository path mechanisms. Keep machine-specific absolute paths and brittle parent-directory chains out of the implementation. Use `git mv` where practical and separate relocations from extensive edits so rename detection can preserve useful history.

## 13. Implementation plan and progress

Use a dedicated `refactor/repository-layout` branch. Keep these task IDs stable across handoffs. Update the status and evidence as each phase is verified. For the implementation, follow the task ledger guidance in `AGENTS.md`.

### T1. Inventory and baseline · DONE · estimate 3–5 hours

- [x] Inventory tracked files and directory ownership.
- [x] Identify generated outputs and authoritative inputs.
- [x] Record existing build, test, and packaging results.
- [x] Create the complete old-path → new-path migration map.

### T2. Application project relocation · DONE · estimate 2–4 hours

- [x] Move source projects into `src/`.
- [x] Move automated test projects into `tests/`.
- [x] Update solutions, project references, and MSBuild inputs.
- [x] Verify compilation and automated tests.

### T3. Platform and distribution restructuring · DONE · estimate 4–8 hours

- [x] Reorganize platform scripts and packaging.
- [x] Separate marketing and distribution assets.
- [x] Preserve F-Droid metadata discovery.
- [x] Update platform documentation and references.

### T4. Build and CI/CD integration · IN PROGRESS · estimate 4–8 hours

- [ ] Update GitHub Actions workflows and path filters.
- [ ] Update shared build orchestration and cache inputs.
- [ ] Verify artifact paths and release provenance.
- [ ] Update website and F-Droid deployment assembly.

### T5. Cross-platform acceptance · IN PROGRESS · estimate 6–10 hours

- [ ] Validate Windows and Store packaging.
- [ ] Validate Ubuntu, antiX, WSL, and Flatpak.
- [ ] Validate Android on an emulator and a physical device.
- [ ] Verify signing, versioning, and upgrade compatibility.

### T6. Final cleanup · IN PROGRESS · estimate 2–3 hours

- [ ] Remove obsolete paths and redundant wrappers.
- [ ] Update `AGENTS.md` and repository documentation.
- [ ] Run stale-reference and clean-checkout validation.
- [ ] Review the complete migration before merging.

The initial estimate is 21–38 hours for engineering and validation, excluding external Store approval times. Reassess it after the full inventory.

## 14. Definition of done

The restructuring must preserve existing functionality, packaging, and distribution. Record evidence or a concrete blocker for each applicable check.

| Validation | Required result |
| --- | --- |
| Clean repository checkout | Builds without machine-specific path adjustments |
| Desktop solution | Compiles successfully |
| Android solution | Compiles successfully |
| Automated tests | Existing tests continue to pass |
| Windows MSIX | Valid Store submission package |
| Linux DEB | Installs and launches successfully |
| Linux tar.gz | Extracts and launches successfully |
| Flatpak | Builds, installs, and passes sandbox checks |
| Android APK | Signature verified, installs, and upgrades |
| F-Droid | Existing repository URL and signing identity preserved |
| Website | Internal links and images resolve |
| GitHub Actions | All applicable required checks pass |
| Build caching | Correct invalidation and reuse |
| Security scanning | No newly introduced findings |
| Old path references | No unexplained stale references |
| Application identity | Preserved |
| Existing user vaults | Remain accessible without migration caused by repository relocation |

Preserve package versions, application IDs, signing identities, vault formats, backup formats, and update policies unless explicitly authorized as a separate task. Keep the desktop and Android release versions independent.

## 15. Final Explorer overview

```text
OTP-Harbor/
├── .github/
├── artifacts/
├── build/
├── docs/
├── fastlane/
├── marketing/
├── platforms/
│   ├── android/
│   ├── ios/
│   ├── linux/
│   ├── macos/
│   └── windows/
├── site/
├── src/
│   ├── components/
│   ├── platforms/
│   ├── shared/
│   └── ui/
├── testing/
│   ├── environments/
│   ├── fixtures/
│   ├── scenarios/
│   └── scripts/
├── tests/
├── AGENTS.md
├── build.ps1
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── NuGet.config
├── OtpHarbor.Android.sln
├── OtpHarbor.sln
├── package.ps1
├── README.md
├── release.ps1
├── run.ps1
└── test.ps1
```

## Principal engineering recommendation

| Architectural decision | Recommendation |
| --- | --- |
| Repository strategy | Monorepo |
| Source code | Centralized, retaining existing project boundaries |
| Platform operations | Platform-oriented |
| Distribution | Channel-oriented within each platform |
| Build infrastructure | Shared orchestration, platform-specific implementations |
| Testing | Shared scenarios, environment-specific execution |
| Marketing | Shared branding, platform-specific assets |
| Versioning | Independent release streams |
| Signing | Channel-specific trust boundaries |
| Generated outputs | Isolated from source |
| Future platforms | Extend established conventions incrementally |
| New dependencies | None required for the restructuring itself |

Treat the work as a structural refactoring. Keep framework migration, authentication redesign, a new build framework, project renaming, and feature development separate.

The initial review of the public repository, documentation and F-Droid requirements informed the subsequent recursive inventory and migration map. Use the local acceptance ledger to distinguish that completed work from the remaining environment checks.
