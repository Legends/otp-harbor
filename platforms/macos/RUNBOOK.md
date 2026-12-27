# macOS Runbook

[Operations runbook](../../RUNBOOK.md)

## Prerequisites

Use a native macOS host and the SDK pinned by [global.json](../../global.json).

## Development

Use the shared desktop project from the [build runbook](../../build/RUNBOOK.md).

## Test environments

Use a native macOS desktop session for UI and Keychain acceptance. For automated checks, use the macOS option in the [CI workflow](../../.github/workflows/ci.yml).

## Packaging

Local diagnostics can use the [macOS packaging script](scripts/packaging/Package-AvaloniaMacOS.ps1) after preparing a desktop publish output on macOS. Check the script parameters in the [catalog](../../docs/POWERSHELL_SCRIPTS.md).

## Distribution

Future distribution remains tracked in [continuous delivery](../../docs/release/CONTINUOUS_DELIVERY.md#measurements-and-future-platforms).

## Verification

Record the native architecture, build revision and launch result. Use synthetic data for Keychain and recovery checks.

## Troubleshooting

Use [build troubleshooting](../../build/RUNBOOK.md#verification-and-troubleshooting) and the macOS validation job logs.
