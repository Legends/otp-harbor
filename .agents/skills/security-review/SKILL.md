---
name: security-review
description: Review defensive OTP Harbor changes to authorization, vaults, recovery, sensitive imports and exports, logging, native platform trust, or update and release verification.
---

# Security review

Start with the [threat model](../../../docs/security/THREAT_MODEL.md). Select the
relevant [security contracts](../../../docs/README.md#security-and-release-operations)
and trace the changed operation through authorization, processing, storage or
transport, diagnostics, and recovery.

- Record what can cross a trust boundary, the data flow, and compatibility or
  migration impact. Check failure, cancellation, retry, and untrusted input paths.
- Verify sensitive operations retain explicit authorization and protected
  storage. Check that secrets stay out of logs, artifacts, tests, and provider
  output. Use synthetic data and keep sensitive buffers short-lived.
- For package, updater, or workflow changes, trace identity, signatures, verified
  inputs, protected approvals, candidate reuse, and recovery. Flag any weakened
  required check or unexpected skip with its concrete consequence.
- Verify the applicable regression checks. Report findings with file and line,
  impact, and the simplest mitigation, along with checks and limitations.
