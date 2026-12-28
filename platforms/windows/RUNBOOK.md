# Windows Runbook

[Operations runbook](../../RUNBOOK.md)

## Prerequisites

Use Windows with PowerShell 7 and the SDK pinned by [global.json](../../global.json). Local MSIX diagnostics require the Windows SDK packaging tools.

## Development

On a Windows developer host, use `./run.ps1 -Platform Windows` to build and launch the current source or activate the running instance. To publish and replace the running local instance, use the [desktop publish launcher](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#windows).

## Test environments

Use Windows native for desktop workflows and Windows Hello. For a Store update check use a test profile or VM with synthetic accounts and the [Store upgrade test kit](../../docs/testing/STORE_V2_V3_UPGRADE.md).

## Packaging

Use `./package.ps1 -Platform Windows -Format Msix` for a local unsigned Store-format diagnostic MSIX in a fresh directory. The packager reads the latest stable desktop version from GitHub and needs the Windows SDK packaging tools. See the [Windows testing procedure](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#windows) for package checks. Store installation tests use the Store-signed package.

## Distribution

The [Microsoft Store runbook](distribution/microsoft-store/RUNBOOK.md) owns candidate verification, submission, certification, and the public version record.

## Verification

Record the build revision, package identity and version. Check startup and unlock in the intended environment. For an update, verify existing synthetic accounts after launch.

## Troubleshooting

Review [Windows test commands](../../docs/testing/DESKTOP_APP_TEST_COMMANDS.md) and [operational recovery](../../docs/operations/README.md). Use the Store runbook for submission failures.
