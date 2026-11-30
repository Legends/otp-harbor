# NetSparkle signing custody transition (phase 1)

Status: rehearsal only. No signing identity has been activated by this change.

The owner reports that the original private key is unavailable locally, while the
original GitHub repository signing secrets remain configured. The replacement key
pair has been generated and backed up, and the owner reports provisioning
`NETSPARKLE_NEXT_PUBLIC_KEY` and `NETSPARKLE_NEXT_PRIVATE_KEY` in the
protected `release-signing` environment. Presence and usability are not yet verified.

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

Existing clients use the latest-release appcast URL. Once subsequent releases
are signed only with the replacement key, clients that missed the transition
release must update manually using a reviewed distribution path; no unsigned
fallback or signature bypass is permitted. Pages also verifies the selected
published feed and must be adapted to a version-bound transition policy before
cutover. The original embedded public key remains unchanged in phase 1.

Store/DEB packages disable application-owned updates. Android signing remains
independent. The owner has deferred Store API provisioning in favor of manual
MSIX submission; this rehearsal does not require Store credentials.

Keep all production activation flags disabled. No credential retirement or
production release is authorized by rehearsal success.
