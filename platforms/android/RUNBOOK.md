# Android Runbook

[Operations runbook](../../RUNBOOK.md)

## Prerequisites

Use the pinned Android SDK and .NET workload documented in the [Android development guide](../../docs/android/FOUNDATION.md). Authorize the selected ADB device or emulator and use synthetic accounts.

## Development

On the Windows build host, follow the [Debug deployment procedure](../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#android). The wireless helper installs and launches on the selected phone. Pass an explicit `-Device` when needed. Confirm the Debug application starts and its test data survives reinstall.

~~~powershell
./build.ps1 -Platform Android
./run.ps1 -Platform Android -Environment Emulator -Device emulator-5554
./test.ps1 -Platform Android
~~~

The emulator command installs and launches the Debug APK on the named authorized emulator. For a phone, use `-Environment Phone` and provide its ADB transport from `adb devices` with `-Device`. It accepts authorized USB and already-connected wireless transports. When exactly one authorized transport of the requested type is visible, `-Device` can be omitted. An absent, unauthorized or ambiguous target fails without a prompt. Use the wireless development helper linked above to pair or connect before retrying. The test command runs the Android headless regression subset on the host.

## Test environments

Use an emulator for repeatable viewport and startup checks. Use a physical phone for biometric authentication, camera, Android Keystore and production upgrade acceptance. Follow the [ADB and startup checks](../../docs/release/ANDROID.md#verify-startup-on-a-device) and the [isolated NativeAOT device guide](../../docs/performance/ANDROID_NATIVEAOT.md).

## Packaging

Run `./package.ps1 -Platform Android -Format Apk` on Windows to build and verify the isolated test-signed APK. The production signed APK is prepared by [continuous delivery](../../docs/release/CONTINUOUS_DELIVERY.md#android-only) under its protected workflow.

## Distribution

- [GitHub Releases](distribution/github/RUNBOOK.md)
- [Self-hosted F-Droid repository](distribution/fdroid/RUNBOOK.md)

## Verification

Check the selected device, package identity, APK signature and startup. For production upgrades use the matching signed channel artifact and verify that synthetic accounts survive the update. [Android signing policy](../../docs/release/ANDROID.md#signing-key-policy)

## Troubleshooting

Check ADB authorization and target selection, then the SDK, build logs and package signature compatibility. Use the [startup procedure](../../docs/release/ANDROID.md#verify-startup-on-a-device) for launch failures.
