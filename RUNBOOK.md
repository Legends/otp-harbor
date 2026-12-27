# OTP Harbor Operations Runbook

Run commands from the repository root unless a procedure specifies another directory. Check the execution host, target and impact before running a command.

| Task | Procedure |
| --- | --- |
| Build, run or debug | [Build](build/RUNBOOK.md) and the platform runbooks below |
| Test a change or an upgrade | [Testing](testing/RUNBOOK.md) |
| Package a build | [Windows MSIX](platforms/windows/RUNBOOK.md#packaging), [Linux DEB, tar.gz and Flatpak](platforms/linux/RUNBOOK.md#packaging), [Android APK](platforms/android/RUNBOOK.md#packaging) |
| Prepare or promote a release | [Continuous delivery](docs/release/CONTINUOUS_DELIVERY.md#release-commands) and the channel runbooks below |
| Capture screenshots and prepare store assets | [Marketing](marketing/RUNBOOK.md) |
| Preview or deploy the website | [Website](site/RUNBOOK.md) |
| Verify signing, credentials or supply-chain controls | [Security verification](docs/security/SECURITY_VERIFICATION.md) |
| Maintain dependencies or inspect CI | [Build and maintenance](build/RUNBOOK.md), [workflow reference](docs/GITHUB_ACTIONS_WORKFLOWS.md) |
| Look up a PowerShell command or parameter | [Generated PowerShell reference](docs/POWERSHELL_SCRIPTS.md) |
| Recover after an incident or a failed release | [Operational recovery](docs/operations/README.md) |

## Platforms

| Platform | Status |
| --- | --- |
| [Windows](platforms/windows/RUNBOOK.md) | Active |
| [Linux](platforms/linux/RUNBOOK.md) | Active |
| [Android](platforms/android/RUNBOOK.md) | Active |
| [macOS](platforms/macos/RUNBOOK.md) | Manual validation and local packaging |
| [iOS](platforms/ios/RUNBOOK.md) | Planned |

## Distribution channels

- [Microsoft Store](platforms/windows/distribution/microsoft-store/RUNBOOK.md)
- [Linux GitHub Releases](platforms/linux/distribution/github/RUNBOOK.md)
- [Android GitHub Releases](platforms/android/distribution/github/RUNBOOK.md)
- [Flathub submission and local Flatpak](platforms/linux/distribution/flathub/RUNBOOK.md)
- [Self-hosted F-Droid repository](platforms/android/distribution/fdroid/RUNBOOK.md)

## Operational impact

| Impact | Examples |
| --- | --- |
| Read or build | Restore, compile, run tests, inspect package evidence |
| Local modification | Generate marketing assets, refresh package locks |
| Device modification | Install or upgrade an APK, replace a local Linux package |
| Destructive | Clear test accounts or replace test data |
| Privileged | Prepare signed release candidates |
| Production | Publish GitHub, F-Droid or Store releases |
| Administrative | Change credentials or branch protection |
| Critical security | Respond to a suspected signing key compromise |

A runbook describes a procedure. Obtain authorization for operations that require it and follow the protected release environments. Record the command, source revision, target and verification result. Keep personal data and credentials out of evidence.

When writing a procedure, record its purpose, execution host, target, required privileges, impact and prerequisites. Give the command, expected result, verification steps and failure handling. Include explicit approval and recovery steps for destructive and production operations.
