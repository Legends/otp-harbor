# Android GitHub Releases Runbook

[Android](../../RUNBOOK.md) · [Operations](../../../../RUNBOOK.md)

Use the [Android-only release procedure](../../../../docs/release/CONTINUOUS_DELIVERY.md#android-only) from the protected production workflow. The Android version is allocated independently. Validate the candidate before approving production promotion. Follow the [Android signing policy](../../../../docs/release/ANDROID.md#signing-key-policy) and use only the authorized release signing environment.

Verify the published release tag, candidate manifest, APK checksum, signature and Android package version. On an authorized test device, follow [Verify startup on a device](../../../../docs/release/ANDROID.md#verify-startup-on-a-device).

For an interrupted publication, use [failed publication](../../../../docs/operations/failed-publication.md) with the original candidate.
