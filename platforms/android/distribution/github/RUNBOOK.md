# Android GitHub Releases Runbook

[Android](../../RUNBOOK.md) · [Operations](../../../../RUNBOOK.md)

Use the [Android-only release procedure](../../../../docs/release/CONTINUOUS_DELIVERY.md#android-only) from the protected production workflow. The Android version is allocated independently. Validate the candidate before approving production promotion. Follow the [Android signing policy](../../../../docs/release/ANDROID.md#signing-key-policy) and use only the authorized release signing environment.

Run `./release.ps1 -Platform Android -Channel GitHub -WhatIf` to preview the next version from your local tags. The hosted release plan allocates the real version using current release state and pending reservations.

Verify the published release tag, candidate manifest, APK checksum, signature and Android package version. On an authorized test device, follow [Verify startup on a device](../../../../docs/release/ANDROID.md#verify-startup-on-a-device).

For an interrupted publication, use [failed publication](../../../../docs/operations/failed-publication.md) with the original candidate.
