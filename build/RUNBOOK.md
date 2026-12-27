# Build and Maintenance Runbook

[Operations runbook](../RUNBOOK.md)

## Restore, build and test

On a development host with the SDK pinned by [global.json](../global.json), run PowerShell 7 from the repository root.

~~~powershell
./build.ps1 -Platform Windows
./run.ps1 -Platform Windows
./test.ps1 -Platform All
~~~

Select `Linux` or `macOS` for their native desktop builds. `All` runs the automated test projects supported by the current host, including the shared headless suite. `-Force` bypasses build reuse. `-Clean` performs a non-incremental build. Requested tests and launches run on every invocation.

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
