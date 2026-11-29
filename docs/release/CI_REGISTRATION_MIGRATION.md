# CI registration migration and historical release isolation

Owner decisions (2026-11-29): archive `release/1.x` without changing its ref; enable immutable future releases; migrate CI and retire the historical publisher registration only after verification. Production remains disabled. No key rotation or credential retirement is authorized by this change.

## Design

The old registered workflow ID **179506090** (`build-and-test.yml`) has historical tag-push runs that can execute old publication code. Editing the current file alone does not close reruns. Keep a temporary dispatch-only, hardcoded validate-mode bridge at that path for the existing review branch because the new workflow may not yet be manually dispatchable until it exists on the default branch. The new `ci.yml` owns PR/push CI, with unchanged required check name `build-test`, and does not trigger on tags. Neither workflow forwards production secrets. Historical Store artifact lookup retains the old path deliberately; metrics accept both paths. Preserve existing historical reports verbatim.

## Ordered retirement gate

1. Validate the changed PR revision: actionlint, targeted policy tests, all six required PR checks and the all-platform validation-only candidate via the temporary dispatch bridge. Verify the new CI workflow has a distinct registration ID and the `build-test` check succeeds from it; do not weaken required checks.
2. Separately authorized merge only. On the merged master SHA verify application CI, security checks and validation-only release orchestration. Confirm the new registration differs from 179506090.
3. With the owner-approved archive policy, verify no active or queued historical runs; disable workflow ID 179506090 (not the new registration), then verify state `disabled_manually`. Disabling prevents reruns, but does not cancel active runs. Preserve historical runs/artifacts and immutable tags.
4. Remove the dispatch-only file in a subsequent reviewed PR, along with its temporary regression assertion, only after old registration disablement is verified. Full validation dispatch now uses release.yml. Do not re-enable the historical registration for recovery.
5. Verify the repository's future release immutability setting independently; it does not retrofit existing releases. Review draft-first promotion and recovery. No test publication is authorized.
6. Audit remaining historical registrations and repository-scoped credentials. Existing signing secrets may be the only original private key copy: do not read, export, delete or rotate them. Production gate remains false until scoped credential equivalence, historical execution controls, retirement and owner attestation are verified.

## Evidence and limits

This commit proposes the workflow migration, not proof of a hosted pass or administrative operation. The archive is a maintenance policy, not a claim that the historical branch has been made technically read-only. Retain its current protection. Existing released assets are not retroactively made immutable. New release immutability is separate from tag update/deletion restrictions. See GitHub's [workflow disable behavior](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/disable-and-enable-workflows) and [release immutability](https://docs.github.com/en/code-security/how-tos/secure-your-supply-chain/establish-provenance-and-integrity/prevent-release-changes).
