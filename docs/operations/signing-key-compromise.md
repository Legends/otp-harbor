# Signing Key Compromise

[Operational recovery](README.md)

Escalate suspected signing key exposure to the owner. Pause approval of affected publication jobs and preserve non-secret evidence such as public fingerprints, source revisions, artifact hashes and run IDs. Identify whether the affected identity is the Android app signer, F-Droid repository signer, NetSparkle update signer or an operational credential. These identities have different recovery and upgrade constraints.

- [Android signing-key policy](../release/ANDROID.md#signing-key-policy)
- [F-Droid signing and recovery](../../platforms/android/distribution/fdroid/RUNBOOK.md#signing-identity-and-recovery)
- [Desktop update trust and signing](../security/AUTO_UPDATE.md)
- [Release credential custody and retirement](../release/CONTINUOUS_DELIVERY.md#finalized-administration-and-legacy-retirement)

The owner must authorize credential or signing-identity changes. Verify the proposed recovery against existing client trust, subscriptions and upgrade behavior before restarting publication. Keep private keys and credentials in their authorized custody system.
