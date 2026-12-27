# Windows Runbook

[Operations runbook](../../RUNBOOK.md)

## Prerequisites

Use Windows with PowerShell 7 and the SDK pinned by [global.json](../../global.json). Local MSIX diagnostics require the Windows SDK packaging tools.

## Development

On a Windows developer host, use the [desktop launcher](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#windows) to publish or reuse the current source and open it. The launcher stops the running local instance by default. Close active work before invoking it.

## Test environments

Use Windows native for desktop workflows and Windows Hello. For a Store update check use a test profile or VM with synthetic accounts and the [Store upgrade test kit](../../docs/testing/STORE_V2_V3_UPGRADE.md).

## Packaging

Build and verify a local Store-format diagnostic MSIX from the [Windows testing procedure](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#windows). Use a separate output directory for each local exercise. Store installation tests use the Store-signed package.

## Distribution

The [Microsoft Store runbook](distribution/microsoft-store/RUNBOOK.md) owns candidate verification, submission, certification, and the public version record.

## Verification

Record the build revision, package identity and version. Check startup and unlock in the intended environment. For an update, verify existing synthetic accounts after launch.

## Troubleshooting

Review [Windows test commands](../../docs/testing/DESKTOP_APP_TEST_COMMANDS.md) and [operational recovery](../../docs/operations/README.md). Use the Store runbook for submission failures.
