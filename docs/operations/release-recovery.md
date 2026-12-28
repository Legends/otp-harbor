# Release Recovery

[Operational recovery](README.md)

Recover a release with its original source, independently allocated platform versions, original run, artifact ID and candidate hash. Identify the affected channel and its current status before authorizing a recovery dispatch.

Use [Recovery and partial publication](../release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication) for the exact workflow inputs. Retrieve the last Store state too when recovering a Store operation. Verify workflow output for the original candidate, expected channel and final state. A changed package needs a reviewed candidate and fresh promotion authorization.

If the candidate cannot be verified, follow [artifact recovery](artifact-recovery.md). If a channel has already published, follow [failed publication](failed-publication.md).
