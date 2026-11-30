# CI registration migration and historical release isolation

Owner decisions (2026-11-29): archive `release/1.x` without changing its ref; enable immutable future releases; migrate CI and retire the historical publisher registration only after verification. Production remains disabled. No key rotation or credential retirement is authorized by this change.

## Design

The old workflow ID **179506090** (`build-and-test.yml`) has historical tag-push runs. GitHub reported it as `disabled_manually` after replacement CI and candidate validation passed on `master`. The temporary dispatch bridge can therefore be removed from the current source. `ci.yml` (ID **434810794**) owns PR, push, and manual application CI. It retains the `build-test` required check. `release.yml` is the direct entry point for candidate validation and production release. Historical Store artifact lookup uses the numeric registration ID and verifies the original tag, workflow path, and source. Metrics retain both historical paths.

## Ordered retirement gate

1. Validate the changed PR revision: actionlint, targeted policy tests, all six required PR checks and the all-platform validation-only candidate via the temporary dispatch bridge. Verify the new CI workflow has a distinct registration ID and the `build-test` check succeeds from it; do not weaken required checks.
2. Separately authorized merge only. On the merged master SHA verify application CI, security checks and validation-only release orchestration. Confirm the new registration differs from 179506090.
3. With the owner-approved archive policy, verify no active or queued historical runs; disable workflow ID 179506090 (not the new registration), then verify state `disabled_manually`. Disabling prevents reruns, but does not cancel active runs. Preserve historical runs/artifacts and immutable tags.
4. Remove the dispatch-only file in a subsequent reviewed PR, along with its temporary regression assertion, only after old registration disablement is verified. Full validation dispatch now uses release.yml. Do not re-enable the historical registration for recovery.
5. Verify the repository's future release immutability setting independently; it does not retrofit existing releases. Review draft-first promotion and recovery. No test publication is authorized.
6. Audit remaining historical registrations and repository-scoped credentials. Existing signing secrets may be the only original private key copy: do not read, export, delete or rotate them. Production gate remains false until scoped credential equivalence, historical execution controls, retirement and owner attestation are verified.

## Evidence and limits

On `377c0f332904df445e61b1d903db1c156aab15fa`, both [master CI](https://github.com/Legends/otp-harbor/actions/runs/46304081011) and [direct candidate validation](https://github.com/Legends/otp-harbor/actions/runs/46304099207) passed. The latter passed 23 jobs, including the integration and candidate gates. The historical registration had zero active or queued runs at retirement. [PR #51 records the cutover](https://github.com/Legends/otp-harbor/pull/51).

Retain the existing `release/1.x` protection and its archive status. GitHub applies release immutability to future releases. Tag update and deletion rules are a separate protection. See GitHub's [workflow disable behavior](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/disable-and-enable-workflows) and [release immutability](https://docs.github.com/en/code-security/how-tos/secure-your-supply-chain/establish-provenance-and-integrity/prevent-release-changes).
