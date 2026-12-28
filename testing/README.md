# Test environments and fixtures

Run automated application tests from [tests](../tests/). The [test and release runbook](../docs/testing/TEST_AND_RELEASE_RUNBOOK.md) covers local builds, deployment and acceptance checks.

The shared [fixtures](fixtures/) contain synthetic accounts and import data. The [testing helpers](scripts/) resolve the repository root and platform-specific paths. Keep personal vaults, machine configuration, device identifiers and credentials outside the checkout.

| Environment | Checks |
| --- | --- |
| Windows | Desktop UI, Windows Hello and Store upgrades |
| antiX | DEB, tarball and Flatpak launch on a lightweight Linux desktop |
| Ubuntu VM | Linux package installation and upgrade, keyring and PolicyKit |
| WSL | Linux compilation, Unix tests, package checks and WSLg smoke tests |
| Android emulator | Layout, localization and API-level coverage |
| Android device | Camera, biometric unlock, Keystore and upgrade behavior |

Use the platform scripts for [Windows](../platforms/windows/scripts/testing), [Linux](../platforms/linux/scripts/testing) and [Android](../platforms/android/scripts/testing). Record native desktop results separately from WSL results. Store generated evidence under the relevant platform in `artifacts/`.
