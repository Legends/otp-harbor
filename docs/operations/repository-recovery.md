# Repository Recovery

[Operational recovery](README.md)

Use a fresh checkout to inspect the protected branch, release tags and current GitHub Actions state. Compare Git refs and settings to the last verified revision and identify affected operations before changing any repository setting. Preserve audit evidence.

Use [branch protection](../security/BRANCH_PROTECTION.md) and [repository administration policy](../release/CONTINUOUS_DELIVERY.md#required-administrative-setup) to recover authorized settings. Restore application or workflow changes through reviewed commits and verify CI on the resulting revision. Keep protected history and published tags stable.

If a credential may have been exposed, follow [signing key compromise](signing-key-compromise.md). If a release was in flight, reconcile its channel state using [failed publication](failed-publication.md).
