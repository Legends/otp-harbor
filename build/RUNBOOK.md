# Build and Maintenance Runbook

[Operations runbook](../RUNBOOK.md)

## Restore, build and test

On a development host with the SDK pinned by [global.json](../global.json), run PowerShell 7 from the repository root.

~~~powershell
./build.ps1 -Platform Windows
./run.ps1 -Platform Windows
./test.ps1 -Platform All
~~~

| Command | Supported targets and prerequisites |
| --- | --- |
| `build.ps1` | Windows, Linux and macOS on their corresponding hosts. Android requires the pinned workload and SDK. |
| `run.ps1` | Desktop requires a graphical session on the corresponding host. Android Debug deployment requires Windows and the [selected ADB target](../platforms/android/RUNBOOK.md#development). |
| `test.ps1` | `All` runs the host's supported suites. Windows runs main, headless and Unix tests. Linux and macOS run headless and Unix tests. `Android` runs the Android headless subset on the host. `-Environment AntiX` requires antiX and `-Platform Linux` or `All`. |
| `package.ps1` | [Windows MSIX](../platforms/windows/RUNBOOK.md#packaging), [Linux DEB, tar.gz and Flatpak](../platforms/linux/RUNBOOK.md#packaging), and [Android APK](../platforms/android/RUNBOOK.md#packaging). |
| `release.ps1` | [Local version preview](../RUNBOOK.md#release-preview) for the supported production channels. |

Run `./run` in an interactive terminal to choose Windows, Linux, macOS or Android. For Android, choose `Emulator` or `Phone` when `-Environment` is omitted. Desktop launch uses the native session.

Run the entry points from another directory using their absolute paths. For unattended execution, pass all required arguments to `pwsh -NoProfile -NonInteractive -File`. The commands fail with a nonzero exit status on errors. `build`, `run` and `test` default to Debug. `-Force` and `-Clean` bypass verified build reuse. Native compilation on a cache miss is non-incremental to repair missing or changed output. Android `run -Clean` builds a universal Debug APK. Requested tests and launches run on every invocation.

For Android, use the [platform runbook](../platforms/android/RUNBOOK.md). Use the [build tooling guide](README.md#common-commands) for specialized workflows such as WSL and remote targets. Package and release procedures begin in the [operations index](../RUNBOOK.md).

## Maintain dependencies

Use [Update-NuGetLockProfiles.ps1](../tools/maintenance/Update-NuGetLockProfiles.ps1) for intentional lock updates. Review changes in the affected host profiles and verify locked restores. Repository administration has its own [GitHub administration directory](../tools/administration/github) and requires owner authorization for changes.

## Refresh operational references

~~~powershell
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Write
./tools/documentation/Get-PowerShellScriptCatalog.ps1 -Check
python build/scripts/validation/check_runbooks.py
~~~

## Verification and troubleshooting

Record the source revision, SDK, target and configuration. Check build output and dependency restore errors first. The [build guide](README.md) covers cache reuse and WSL. For hosted validation, check the exact revision in the [workflow reference](../docs/GITHUB_ACTIONS_WORKFLOWS.md).
