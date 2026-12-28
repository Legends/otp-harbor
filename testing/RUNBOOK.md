# Testing Runbook

[Operations runbook](../RUNBOOK.md)

Use the [build runbook](../build/RUNBOOK.md#restore-build-and-test) for automated tests. Use the [testing and release commands](../docs/testing/TEST_AND_RELEASE_RUNBOOK.md) for platform smoke checks and the [testing directory guide](README.md) for test fixtures and evidence.

## Select an environment

| Target | Procedure |
| --- | --- |
| Windows desktop or Store upgrade | [Windows](../platforms/windows/RUNBOOK.md#test-environments) |
| antiX, Ubuntu VM, WSL | [Linux](../platforms/linux/RUNBOOK.md#test-environments) |
| Android emulator or phone | [Android](../platforms/android/RUNBOOK.md#test-environments) |
| Native macOS | [macOS](../platforms/macos/RUNBOOK.md#test-environments) |

Installing packages modifies the selected device. Account clearing is destructive. Confirm the target and use a test profile containing synthetic data. Record the source revision, package version, environment, measured results, skipped checks and failure logs. Remove credentials and personal information from evidence.
