# Flathub upstream metadata — preparation only

The files in this directory are the upstream desktop integration metadata for a proposed Flatpak of OTP Harbor.

- Application ID: `io.github.legends.otp-harbor`
- Desktop entry: `io.github.legends.otp-harbor.desktop`
- AppStream metadata: `io.github.legends.otp-harbor.metainfo.xml`
- Icon source: `OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png`, to be installed as `share/icons/hicolor/1024x1024/apps/io.github.legends.otp-harbor.png`.
- The Flatpak-specific launcher command `otp-harbor` must resolve to the published desktop executable `TOTP.UI.Avalonia.Desktop`. This launcher does not yet exist.

## Not a complete Flathub submission

No manifest or dependency source list is supplied here. Flathub requires the submission manifest to be human-authored, built offline from pinned source, and verified on Linux. Do not claim that these metadata files demonstrate a working Flatpak.

The current Linux desktop uses .NET 10, Avalonia, the OpenCV x64 native runtime, and a `secret-tool`-based Secret Service adapter. Before submission:

1. Build against a pinned stable upstream tag and generate the complete offline NuGet source list using the Flatpak .NET generator; support only x86_64 until other native architectures are validated.
2. Package an appropriate `secret-tool` implementation, or adapt the keyring provider to use the sandbox-compatible session D-Bus service without depending on a host binary.
3. Review camera device permissions, portals and fallback behavior; do not request broad filesystem access merely to make file import/export work.
4. Disable in-app updates for Flatpak installations, because Flathub is the update authority.
5. Verify where XDG vault, preferences, backups and logs are stored in the sandbox. Never silently migrate or overwrite host-installed vaults. Document an explicit user-controlled import/migration path.
6. Install the desktop file and metainfo under `/app/share/applications/` and `/app/share/metainfo/`, and install the PNG icon under the application ID.
7. Validate via `desktop-file-validate`, `appstreamcli validate`, `flatpak-builder-lint`, an actual offline Flatpak build and runtime security smoke tests.
8. Add reviewed screenshots of demo accounts and maintain AppStream release metadata during subsequent releases.

Flathub submission PRs must be opened manually by the maintainer. The latest published Flathub generative-AI policy forbids AI-generated or AI-assisted manifests and automation of Flathub submission PRs. Any AI-assisted upstream metadata must be disclosed as applicable.

Reference: https://docs.flathub.org/docs/for-app-authors/requirements
