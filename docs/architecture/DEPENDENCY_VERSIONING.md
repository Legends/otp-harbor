# Version ownership

| Version or input | Source | Verification |
|---|---|---|
| .NET SDK | `global.json` | CI uses the same pin as local SDK resolution. Linux archive checksums are generated from Microsoft release metadata. |
| Application target frameworks | `Directory.Build.props` | Projects and output discovery use the shared framework properties. |
| Direct NuGet dependencies | `Directory.Packages.props` | Android and Store restores verify their checked-in lock profiles. |
| Android workload, SDK pack, JDK and NDK | `build/scripts/common/toolchain.json` | Android CI consumes these pins, and the toolchain check validates the installed workload and SDK pack. |
| Freedesktop runtime and native Flatpak sources | `platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.yml` | The local builder uses the pinned runtime branch and checksum-verified sources. |
| Offline Flatpak NuGet graph | `platforms/linux/packaging/flatpak/nuget-sources.json` | Restore and build both Linux architectures from checksum-pinned archives. |
| Release versions | Desktop and Android release tags | The release plan records both independently. AppStream records the desktop release version. |

Use the shared desktop version for Windows, Linux and macOS. Record platform-only
behavior in the release notes. The Flathub submission can reference the next
stable desktop tag that contains the upstream AppStream entry and SDK pin.

Dependabot groups related packages and starts SDK bump PRs. The lock refresh
workflow regenerates eligible lock profiles and includes verified Linux SDK
checksums for SDK PRs. Update the independent Android toolchain pins if a bump
requires a different workload set or pack. Refresh the Flatpak feed in the same
change when the resolved graph or runtime packs change.

```bash
python3 build/scripts/validation/update_flatpak_nuget_sources.py
python3 build/scripts/validation/check_version_consistency.py
```

The consistency job verifies archive hashes and the Flatpak runtime pack
versions against Microsoft's SDK release metadata before the Windows, Linux
and Android checks. PRs affecting Flatpak build inputs also run native ARM64
packaging. The CI workflow
can run that job on demand through its ARM64 validation input.
