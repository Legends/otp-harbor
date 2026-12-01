# NetSparkle signing custody transition (phase 1)

Phase 1 verified both signing identities. The original key remains the
production client trust pin.

The owner reports that the original private key is unavailable locally, while the
original GitHub repository signing secrets remain configured. The replacement key
pair has been generated and backed up, and the owner reports provisioning
`NETSPARKLE_NEXT_PUBLIC_KEY` and `NETSPARKLE_NEXT_PRIVATE_KEY` in the
protected `release-signing` environment. The hosted rehearsal verified both
identities and rejected the wrong key and modified challenge. GitHub recorded
zero uploaded artifacts. [Protected rehearsal 46622741930](https://github.com/Legends/otp-harbor/actions/runs/46622741930)

## Rehearsal

After review and merge to master, manually dispatch **Rehearse NetSparkle signing
custody** on master. This workflow checks the existing environment boundary,
uses the pinned NetSparkle tool to sign fresh non-release challenges with
each identity independently. OpenSSL verifies the challenge with the reviewed
public key and must reject the wrong key and modified challenge. No credential,
challenge, signature, or package is uploaded. No tag, release, or production
candidate is created. The workflow retains only its pass/fail logs and summary.

Preserve the repository-level original keys unchanged. Do not copy or export
the old private key. Preserve the environment replacement keys under their NEXT
names until a reviewed cutover. Failure of either identity is a blocker.

## Publication sequencing constraint

Current portable Linux clients trust a single embedded Ed25519 key. The current
release preparation and promotion gates require the legacy repository credential
retirement attestation before producing/promoting a production candidate.
The old key cannot be moved to an environment by retrieving it from GitHub.
Do not set the attestation to true while legacy credentials remain.

A continuity-preserving transition requires a separately reviewed preparation-only
path that signs an exact immutable transition payload with the original identity
before retirement, independently verifies the payload and candidate provenance,
and enables promotion only after the existing retirement and manual approval
conditions are satisfied. Its package must embed the replacement public key.
The preparation-only path and promotion handoff are NOT implemented in this phase.
Do not repurpose the rehearsal, existing validation-only candidates, or historical
workflows for publication.

## Compatibility plan for phase 2

The existing stable Linux client reads `appcast-v2.xml` from the latest GitHub
Release and accepts only the original key. Historical RC clients accept that
key at the Pages RC endpoint. Retain the old-key bridge appcast and its detached
signature as byte-identical assets at those endpoints. The signed enclosure
continues to point to the immutable bridge release and package.

The bridge package will use the replacement pin and a separate latest-release
asset name, `appcast-v3.xml`. This name identifies the update endpoint. The
appcast format and package signature checks stay the same. The bridge release
needs both feeds so switching to the new endpoint succeeds immediately.
Subsequent releases advance the new feed and carry the exact old-key bridge
pair. Both endpoint pairs publish with the release. Pages must check the
legacy pair against the original pin and the exact bridge tag before copying
it to the RC endpoint. Future releases can advance without calling the original
signer or requiring clients to have installed the bridge by a deadline.

Before any real preparation, bind the plan to a reviewed bridge version and
protected source. Reuse shared validation and candidate attestation. Test
both manifest signatures as applicable, the configured key and URL inside the
archive, the exact versioned enclosure, and both payload signatures. Retain
and reverify the signed candidate and its digest before retiring the sole
repository copy. Promotion still requires verified retirement and the existing
deployment approval. Normal release processing must reject a missing or changed
legacy bridge pair. Version selection remains with the release planner.

The compatibility tests use synthetic keys and the shipped verifier for both
legacy channels. The two-endpoint publication, Pages selection and candidate
handoff require implementation and an end-to-end validation rehearsal. The
embedded client key and every public endpoint remain as provisioned for phase 1.

Store/DEB packages disable application-owned updates. Android signing remains
independent. The owner has deferred Store API provisioning in favor of manual
MSIX submission; this rehearsal does not require Store credentials.

Keep all production activation flags disabled. No credential retirement or
production release is authorized by rehearsal success.
