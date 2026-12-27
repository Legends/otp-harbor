# Android release and signing

Use the [unified release workflow](CONTINUOUS_DELIVERY.md) with `scope=mobile` for on-demand
candidate preparation and authorized publication. The legacy tag publication entry is retired; the unchanged tag namespace remains
available during migration. OTP Harbor ships Android through independent `android-v<major>.<minor>.<patch>`
GitHub Releases. Desktop releases continue to use `v<major>.<minor>.<patch>`, so either application can ship
without incrementing or republishing the other. The APK is not embedded in a desktop installer or archive. A Google
Play Android App Bundle will be produced by a separate submission workflow when Play distribution
is enabled; an AAB is not directly installable and is therefore not a GitHub download for users.

Official F-Droid distribution is not available yet. Its source-build, reproducibility, metadata, and
review gates are tracked separately in the [F-Droid readiness guide](../android/FDROID_READINESS.md).
Do not share production signing credentials with third-party build infrastructure or describe the app
as available in the official F-Droid catalog before those gates and the F-Droid review are complete.

The separate [OTP Harbor repository for F-Droid](../../platforms/android/distribution/fdroid/RUNBOOK.md) distributes
verified copies of published production APKs. Users explicitly add this maintainer-operated
repository to their F-Droid client; it retains the GitHub APK signature and does not claim
official-catalog acceptance.

If official F-Droid acceptance becomes possible, its initial package will use a separate
F-Droid-managed signature. Android cannot install it over a GitHub/Play-signed package with the same
application ID. The required encrypted-backup migration and future reproducible upstream-signing gate
are documented in [F-Droid signing and update channels](../android/FDROID_SIGNING_AND_UPDATES.md).

## Permanent application identity

The production application ID is:

```text
io.github.legends.otpharbor
```

This value is a release identity and must not be renamed after public distribution. Debug builds use
`io.github.legends.otpharbor.debug`, which prevents development signing keys and test installations
from occupying or replacing the production package.

Before publishing the first APK, register `io.github.legends.otpharbor` and the production signing
certificate through Android developer verification. If a Play Console account is available, use its
Android developer verification page so the same package can later be published on Google Play.

## Signing-key policy

Android updates require the same application ID and a compatible app-signing certificate. Create
the production app-signing key once, keep at least two encrypted offline backups, and never commit it
to this repository. The key validity must extend beyond the expected lifetime of the application.

For a future Google Play launch, choose the option to provide the existing app-signing key to Play
App Signing. Using the same app-signing key keeps GitHub APKs and Play-delivered APKs on the same app identity and allows users
to move between channels without uninstalling. After enrollment, create a separate Play upload key
for AAB submissions; do not replace the app-signing key used for GitHub APKs.

Generate the app-signing key on a trusted offline or maintainer-controlled machine, for example:

```powershell
keytool -genkeypair -v `
  -keystore otp-harbor-android-signing.jks `
  -alias otp-harbor `
  -keyalg RSA `
  -keysize 4096 `
  -validity 25000
```

Record its SHA-256 certificate fingerprint:

```powershell
keytool -list -v -keystore otp-harbor-android-signing.jks -alias otp-harbor
```

## GitHub release environment

Create a GitHub Actions environment named `android-release`. Require reviewer approval for release
jobs, then configure these environment values:

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `ANDROID_SIGNING_KEYSTORE_BASE64` | Base64 encoding of the production `.jks` file |
| Secret | `ANDROID_SIGNING_KEY_ALIAS` | Alias of the app-signing key |
| Secret | `ANDROID_SIGNING_STORE_PASSWORD` | Keystore password |
| Secret | `ANDROID_SIGNING_KEY_PASSWORD` | Private-key password |
| Variable | `ANDROID_SIGNING_CERTIFICATE_SHA256` | Expected SHA-256 certificate fingerprint |

Create the Base64 value without writing another unencrypted key copy:

```powershell
[Convert]::ToBase64String(
  [IO.File]::ReadAllBytes('otp-harbor-android-signing.jks')) |
  Set-Clipboard
```

The release workflow reconstructs the key only in the runner's temporary directory, supplies
passwords through temporary files rather than command-line values, verifies the APK signature, and
rejects any certificate that differs from the pinned fingerprint. Certificate parsing accepts the
continuous and separator-formatted SHA-256 output emitted by supported `apksigner` versions, but
fails closed unless exactly one signer fingerprint is present.

## Versioning

The visible Android version matches its `android-v` tag without that prefix. Android's integer
`versionCode` is mapped deterministically by `platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1`:

```text
major * 10,000,000 + minor * 100,000 + patch * 100 + 99
```

Android release tags are stable-only. Reserving the final two digits keeps the mapping compatible
with already published APKs while ensuring later semantic versions are newer. Google Play's maximum
version code is enforced by the script.

## First-public-release checklist

1. Verify custody and backups of the existing production signing key; do not generate a replacement identity.
2. Register the package name and signing certificate through Android developer verification.
3. Configure and protect the `android-release` GitHub environment.
4. Run the Android CI build and install its signed candidate on a clean device.
5. Verify account creation, QR import, encrypted export/import, biometric unlock, background lock,
   and an in-place upgrade from the previous signed APK.
6. Run `release.yml` from master with `scope=mobile` and `mode=approval`; authorize
   exact-candidate promotion. The orchestrator creates the independent Android tag. Download
   and independently verify the APK fingerprint and SHA-256 from the Android-specific release.

Development builds previously installed under `io.github.legends.otpharbor` used a development key
and cannot be upgraded to the production-signed package. Export any needed test vault first, then
uninstall the old development package. New debug builds use the `.debug` suffix and can coexist with
the production application.

## Verify startup on a device

The Android release workflow selects NativeAOT explicitly through
`New-AndroidRelease.ps1 -UseNativeAot -NdkDirectory <ndk-directory>`. It restores
the production NativeAOT graph in locked mode first, using
`EnableAndroidNativeAot=true` and `AndroidAotExperiment=false`. The SDK, workload
set and NDK are pinned; both APK architectures and the absence of Mono runtime
libraries are checked before publication. Production signing and certificate
verification are unchanged. Ordinary development builds retain Mono unless
NativeAOT is selected.

For the isolated NativeAOT candidate, use
`platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1` and the validation steps
in [Android NativeAOT validation](../performance/ANDROID_NATIVEAOT.md). That test
identity has its own vault and never replaces production. The Release Phone
helper below continues to test the ordinary Mono build.

For local ARM64 Release testing on the connected physical USB phone, run:

```powershell
./platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1
```

The installer builds **current source** as the isolated
`io.github.legends.otpharbor.releasetest` app, verifies its package identity,
non-debuggable flag, ARM64 ABI, AOT libraries and signature, then installs with
`adb install -r` and launches once. Existing Release Test data is retained; Debug
and production installations have different identities. A failed update never
falls back to uninstalling or clearing data. The default uses adb’s hardware
selector (`-d`) to choose one physical USB phone,
even while emulators run. If several physical phones are connected, specify
`-Device <adb-device-serial>`; this also supports an explicit wireless target.
Missing, offline or unauthorized phones stop the script before building.
See the [Android adb target-selection documentation](https://developer.android.com/tools/adb#directingcommands).

Use `-BuildOnly` to prepare and verify the APK without accessing a device. The APK
and SHA-256 are written under `artifacts/android/testing/release-phone`. Local
builds allow an installed SDK patch within the repository's pinned feature band;
the repository SDK pin and CI behavior are unchanged. Host intermediates are
isolated by SDK version, and runtime-specific NuGet locks remain under ignored
`obj` directories. The test manifest keeps the separate launcher label and app ID.

Use `-TestStartup` to opt into the three twenty-second cold-launch health checks
described below. This intentionally restarts the app; it is not part of a normal
install. The former installer always performed these checks and only installed
an existing APK, which could leave new UI changes absent even after installation.
An empty-account screen missing an action present in current source should first
be checked against the installed APK's build date.

Installer behavior can be checked without real build tools or a device:

```powershell
./platforms/android/scripts/testing/Test-AndroidReleaseInstaller.ps1
```

After installing a candidate, verify that it survives startup. A successful
`adb install` or `am start -W` result confirms installation or a launch request;
it does not prove that the managed runtime initialized successfully.

Keep the device unlocked and its screen on, then run:

```powershell
./platforms/android/scripts/testing/Test-AndroidAppLaunch.ps1 `
  -Device '<adb-device-serial>' `
  -PackageName 'io.github.legends.otpharbor' `
  -LaunchCount 3 -ObservationSeconds 20
```

Supply `-AdbPath` if platform-tools is not on `PATH`. The check force-stops only
the named app between launches, verifies that its process does not exit or
restart, and requires the launcher activity to remain resumed. It does not clear
app data, read vault files, or capture account contents. Finish any pending app
work before running it. Visual interaction, unlock, import and backup checks
remain necessary after this startup check passes.

Use a separate application ID and development signing key for local Release
experiments so they do not replace a production or Debug installation. The
separate installation also has a separate vault. Keep AOT and other Release
settings representative of the intended release when comparing startup times.

When upgrading the Android SDK/workload or changing packaging settings, use fresh
Release intermediates. Preserve or move aside old build outputs before replacing
them; never remove app data to repair a build. A local ARM64 candidate on
2026-11-17 aborted inside native cryptography initialization with the Mono
`only_unmanaged_callers_only` assertion. A fresh build using the same AOT and
trimming settings resolved the crash; stale generated artifacts were implicated.
The symptom is also tracked in [the upstream .NET Android issue](https://github.com/dotnet/maui/issues/33032),
so do not assume the assertion identifies a vault or password failure.

This verification changes no cryptographic parameters, authorization requirements,
storage format, signing identity, or backup/restore semantics.

## Security review

- **Threat impact:** compromise of the app-signing key would permit a malicious package to replace
  OTP Harbor on devices. The key is excluded from source control, gated by a reviewed GitHub
  environment, materialized only temporarily, and pinned by its public SHA-256 fingerprint.
- **Data-flow impact:** packaging processes compiled application files and signing material only; it
  does not read, migrate, upload, or alter vaults, OTP seeds, passwords, or backups.
- **Compatibility impact:** release builds permanently use `io.github.legends.otpharbor`; debug
  builds use `.debug`. Existing packages signed with another key cannot be upgraded in place. Tag
  separation changes release scheduling only; package identity, certificate, vault, and backup
  compatibility remain unchanged.
- **Verification evidence:** CI continues to validate shared Core and Infrastructure code for both
  applications, then compiles the dedicated Android solution for the selected mobile candidate. Release packaging verifies
  the APK signature, application ID, visible version, version code, certificate fingerprint, file
  hash, and inclusion in the Android release manifest. Deterministic validation covers
  the certificate emitted as PEM, derives its SHA-256 fingerprint from the certificate bytes,
  and rejects malformed, missing, or multiple signing certificates.

## Finalized workflow boundaries

Only `release.yml` prepares production mobile candidates; CI retains its development
and universal NativeAOT test-signed probes. Production package jobs reject non-master
and validation contexts before requesting `android-release`. Application ID, ABIs,
production certificate pin, NativeAOT configuration and versionCode mapping are unchanged.
Recovery uses the original candidate identity and never allocates another Android version.

The self-hosted F-Droid repository remains separate from the official catalog. Its signer
owns the existing environment credentials; Pages no longer forwards them. Public artifacts
and last-known-good fallback are bounded to 14 days with native certificate/digest/package
verification. Reusing a retained repository as current based on a release/configuration
cache key is deferred, because that provenance is not yet present; fallback remains
explicitly last-known-good. See [workflow rationalization](WORKFLOW_RATIONALIZATION.md).
