# Artifact Recovery

[Operational recovery](README.md)

Find the original preparation run and its retention record. Retrieve the original retained candidate and verify provenance, artifact archive digest and per-file hashes. For a Microsoft Store MSIX, confirm package version and identity against the [Store procedure](../../platforms/windows/distribution/microsoft-store/RUNBOOK.md#submit-a-prepared-msix). For an F-Droid repository archive, apply [last-known-good verification](../release/CONTINUOUS_DELIVERY.md#certification-and-public-metadata).

If retention has expired or hashes disagree, stop candidate recovery and escalate to the owner. Production recovery requires the original verifiable state. Keep a required Store submission copy under the established retention policy and outside routine cache cleanup.
