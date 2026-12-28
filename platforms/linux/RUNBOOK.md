# Linux Runbook

[Operations runbook](../../RUNBOOK.md)

## Prerequisites

Use the [pinned SDK and build prerequisites](../../build/README.md). Use a graphical session for desktop acceptance. For remote Ubuntu tasks configure SSH under the [Ubuntu VM instructions](../../docs/testing/DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test).

## Development

Use `./build.ps1 -Platform Linux` to build and `./run.ps1 -Platform Linux` in the native graphical session. From a Windows host, use the [Ubuntu VM sync and launch procedure](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#ubuntu-hyper-v-vm) for the signed-in desktop session.

## Test environments

- [antiX or Debian](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#antix-or-debian) exercises a real native installation and session. Run `./test.ps1 -Platform Linux -Environment AntiX` on the antiX laptop for the host-supported test suite.
- [Ubuntu Hyper-V VM](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#ubuntu-hyper-v-vm) supports native application, package and Flatpak acceptance.
- [WSL2 and WSLg](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#wsl2-and-wslg) supports fast build and graphical smoke tests. Use a native session for keyring, login and PolicyKit acceptance.

## Packaging

Use the [DEB and tar.gz procedure](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#native-linux-desktop) or the [Flatpak local validation procedure](packaging/flatpak/README.md#local-validation). A DEB installation can replace the installed test package.

~~~powershell
./package.ps1 -Platform Linux -Format Deb
./package.ps1 -Platform Linux -Format Flatpak
~~~

Run `-Format Deb` or `-Format Tarball` on Linux x64 with the pinned SDK, PowerShell 7, `tar`, and `dpkg-deb`. Both diagnostic modes use local version `1.0.0` by default, accept `-Version`, disable updates and retain both outputs in a fresh directory. The command prints the requested package path. `-Force` republishes the application before packaging.

Flatpak uses the native Linux builder or the default WSL distribution from a Windows host. Use `-Offline` with prepared source and dependency caches, or `-Force` to bypass bundle reuse. Use the [Flatpak procedure](packaging/flatpak/README.md#local-validation) to select a WSL distribution or validate a historical tag.

## Distribution

- [GitHub Releases](distribution/github/RUNBOOK.md)
- [Flathub](distribution/flathub/RUNBOOK.md)

## Verification

Confirm package architecture, identity and version. Launch from the installed or extracted package and exercise authentication and storage using synthetic accounts. For Flatpak, run the session probes in the [Flatpak procedure](packaging/flatpak/README.md#local-validation).

## Troubleshooting

Check the native SDK and graphical session first. For VM SSH or display issues, consult the [Ubuntu VM instructions](../../docs/testing/DESKTOP_APP_TEST_COMMANDS.md#ubuntu-hyper-v-vm--full-linux-desktop-test). For sandbox issues use the [Flatpak packaging guide](packaging/flatpak/README.md).
