# Workflow rationalization and administration handover

Known-good comparison: `89da09a5dac79e620f9619c11e166bd7b0fe99fe`, draft PR #51,
[full validation run 46177132553](https://github.com/Legends/otp-harbor/actions/runs/46177132553).
This document describes the rationalized source. It does not authorize administration,
production signing, publication, website deployment, Store mutations or merging.
Exact final-head hosted results are recorded in [PR #51](https://github.com/Legends/otp-harbor/pull/51).

## Architecture and decisions

`release.yml` is the single supported production entry point. `release-recovery.yml`
reuses the original source/version/artifact/digest without rebuilding or allocating a
version. `release-reconciliation.yml` performs bounded external status checks.
Desktop and Android retain independent stable namespaces and one immutable source
for a combined request. Automatic promotion remains disabled by default. macOS/iOS
production eligibility in `release_plan.py` is unchanged; existing macOS probes and
dormant packaging preparation remain, with no speculative Apple submission workflow.

```mermaid
flowchart TD
  CI[build-and-test: PR / protected-branch CI] --> V[reusable-validation]
  CI --> A[validate-application composite]
  CI -->|validation-only premerge bridge| R[release.yml]
  R --> V
  R --> S[security-audit]
  R --> D[reusable-desktop-package]
  R --> M[reusable-android-package: production only]
  D --> P[package-store composite: existing payload]
  SV[store-msix: unsigned validation] --> P
  D --> MD[reusable-release-metadata]
  M --> MD
  V --> C[immutable candidate / aggregate gate]
  S --> C
  MD --> C
  C --> G[reusable-promote: protected approval]
  C --> ST[reusable-store-submission]
  REC[release-recovery] --> G
  REC --> ST
  RECON[release-reconciliation] --> ST
  G --> SYNC[readme-releases: public metadata]
  ST -->|externally confirmed publication| SYNC
  SV -->|manual retail confirmation only| SYNC
  SYNC --> WEB[pages]
  WEB --> FD[fdroid-repository: protected signer]
  REH[signing-rehearsal: manual master only] --> SP[SignPath; no publication]
```

CI no longer owns tags, signing rehearsal or release publication. Its required
`build-test` name and all six security/status requirements are retained. The existing
premerge `candidate_validation_scope` bridge calls only `mode=validate`, forwards no
production secrets and retains the stable workflow filename for dispatch/provenance.
Validation has a separate concurrency group; active production/recovery still share
`otp-production-release` with cancellation disabled. GitHub's one-pending-run behavior
is not treated as an unlimited queue.

The six internal reusable workflows remain separate. MSIX preparation belongs to one
composite action because it is a repeated step sequence, not another multi-job release
orchestrator. `store-msix.yml` keeps path-filtered PR coverage and manual unsigned
diagnostics; those are not production candidates and make no version reservations.
Its manual retail-confirmation path delegates to one shared metadata PR implementation.
The metadata and Store filenames are retained: renaming would add registration,
operator and provenance migration costs without functional benefit. Display names are
clearer. SignPath rehearsal has distinct manual authorization, credentials and outputs,
so extracting a dedicated workflow is justified; no signing request was executed.

## Complete workflow inventory

The [baseline inventory](evidence/workflow-rationalization-baseline-20261128.json)
records every workflow on `master` (8 files / 2,731 lines), implementation (18 / 3,890),
and `release/1.x` (2 / 553), including triggers/inputs, job permissions/environments,
secret/variable names, call edges, artifact producers/consumers, retention, concurrency,
schedules and script references. No secret or variable values were exported.
The [after inventory](evidence/workflow-rationalization-after-20261129.json) supplies the
same structure plus purpose and disposition. Rows below describe external effects
accurately; baseline text-match indicators are clues, not proof of publication.

| Workflow | Disposition | Purpose and preserved trust boundary |
|---|---|---|
| `build-and-test.yml` | Refactor | Application CI and temporary validation-only PR dispatch bridge. No signing, version-tag production, publication or writer credentials; preserves required build-test and maintenance trigger names. |
| `delivery-metrics.yml` | Keep | Read-only delivery measurement. Separate schedule/permissions; unobserved DORA classifications remain unknown. |
| `fdroid-repository.yml` | Refactor | Build and verify the independently signed project F-Droid repository. Signing owned only by its environment; 14-day public artifact retention. Current-inventory reuse deferred until configuration/inventory provenance can be verified. |
| `icon-pack-compatibility.yml` | Keep | Upstream icon compatibility verification. Distinct external dependencies and cadence; no changes to legal/distribution policy. |
| `marketing-assets.yml` | Keep | Synthetic marketing asset validation. Distinct path/asset checks; no application or marketing content refactor. |
| `pages.yml` | Keep | Assemble and deploy verified public website/update feeds/F-Droid repository. No signing credential forwarding. Existing fallback remains explicitly last-known-good, never asserted current. |
| `readme-releases.yml` | Consolidate | Synchronize independently confirmed public release metadata. Stable filename retained for call/discovery/operator compatibility; display name clarified. One catalog-confirmed Store PR implementation, master-only writers, tag events dispatch trusted master. |
| `release-reconciliation.yml` | Keep | Scheduled/manual Store certification reconciliation. Distinct bounded status schedule and credential boundary; public metadata refreshed only after confirmed publication. |
| `release-recovery.yml` | Keep | Targeted recovery with original candidate identity. Master-only inspection; no build or version allocation; trusted data extraction remains separate from verification scripts. |
| `release.yml` | Keep | Single supported production release interface. Independent versions, selected platform groups, shared immutable source, security/candidate gates and exact promotion; validation has a separate concurrency group. |
| `reusable-android-package.yml` | Keep | Production NativeAOT universal APK with pinned identity/signature. Master-only non-validation job before accessing existing android-release environment. Identity, ABIs and versionCode untouched. |
| `reusable-desktop-package.yml` | Refactor | Selected Windows/Linux payloads and Store MSIX from existing Windows bytes. Dead RC installer/publication branches removed. Shared Store component receives validated payload and does not recompile. Dormant macOS preparation and opt-in SignPath integration retained. |
| `reusable-promote.yml` | Keep | Protected exact-candidate GitHub promotion. Master/non-validation guard before approval; original run/artifact/digest/attestation verification; no silent asset replacement. |
| `reusable-release-metadata.yml` | Refactor | Generate and verify family manifests/appcasts/checksums. Signing credentials are environment-owned, not caller inputs. Separate unsigned validation job remains available on PR branches. |
| `reusable-store-submission.yml` | Keep | Protected Store submit or bounded read-only status reconciliation. Master-only pre-environment guard; submit cannot run in validation mode. Existing unrelated pending submissions remain protected. |
| `reusable-validation.yml` | Keep | Full application, Android NativeAOT, Unix security, cross-platform UI/native/package gates. Validation always runs; no cached test result substitution; existing macOS probes retained. |
| `security-audit.yml` | Keep | Workflow lint, dependency review, CodeQL, vulnerability and Gitleaks gates. Six existing required checks unchanged; engine 8.30.1 and all 46 reviewed fingerprints unchanged. |
| `signing-rehearsal.yml` | Extract | Optional manual SignPath origin/signature rehearsal. Master-only protected signing-rehearsal environment, one-day outputs, no publication; deferred until explicit SignPath approval. |
| `store-msix.yml` | Consolidate | Path-filtered unsigned Store validation and manual diagnostic builds. One shared package-store action; confirmed retail metadata PR delegates to the public metadata workflow. Not a production candidate producer. |

All eight `master` filenames remain represented in the table; their live default-branch
definitions are unchanged until a separately authorized merge. `release/1.x` contains
only build-and-test and security-audit definitions and was last committed on
2026-07-16. That date does not establish maintenance abandonment. Its branch and code
were not changed. The owner must determine future maintenance/release requirements.

GitHub currently registers those eight default-branch files and the managed dynamic
Dependency Graph workflow (`dynamic/dependabot/update-graph`). The latter has no source
YAML to delete. New reusable/manual files in this PR are not obsolete because they are
not yet default-branch registrations. No registrations, historical runs, artifacts,
tags or releases were deleted. Historical tagged definitions remain immutable.

## Removed code and coverage retained

- Removed current CI legacy tag-policy/managed-tag jobs, desktop/Android package
  wrappers, the redundant MSIX echo placeholder, desktop/Android publishers and
  post-publication wrapper. New publication uses only verified candidates.
- Removed the RC publisher: its `contains(-rc)` predicate contradicted both desktop
  packaging `!contains(-rc)` and canonical-stable `Test-ReleaseSource` validation.
  Removed its exclusively unreachable WiX/RC ZIP/MSI branches and stable-metadata RC
  parsing. The obsolete `Test-LegacyReleasePolicy.ps1` implementation is retired.
- Retained historical tag/version mapping, appcast readers/endpoints, legacy asset
  verification, local MSI/setup helpers, installer localization/upgrade/UI policy
  checks and macOS probes. These support consumer compatibility or development;
  they are not another production publication path.
- MSI policy tests no longer demand a dead five-artifact unsigned preview publisher.
  They retain installer safeguards and now prohibit returning that channel to CI.
  A behavioral publisher test proves desktop GitHub assets exclude Windows/MSIX.
- MSIX caller duplicates use the shared fixed identity, existing version mapper and
  offline manifest/hash verifier. Release packaging passes the validated Windows
  payload and does not recompile it. Independent PR smoke compilation is intentional.
- Nine isolated Windows Store lockfiles make RID restore genuinely locked. All 52
  existing canonical dependency entries compare identical. Normal desktop/Android
  lockfiles and project files are unchanged; build fingerprints already cover all
  project files, including these profiles. No SDK/package version upgrade is intended.

## Security review and remaining legacy boundary

Production signing, promotion and Store jobs reject non-master or validation contexts
before requesting environments. Runtime environment preflight rejects broad protected-
branch selectors, every legacy tag pattern, administrator bypass and missing reviewers
where approval is required. Candidate data remains separate from trusted scripts;
source, versions, artifact IDs/hashes, attestation and ancestry checks remain mandatory.
No downloaded data becomes executable verification code. Inputs cross environment/
argument boundaries rather than being interpolated into shell programs.

NetSparkle secrets are owned by `release-signing`. Pages references the two F-Droid
secret names explicitly so GitHub resolves them in the existing protected environment.
Other protected reusable jobs use the same named binding. Optional SignPath forwarding requires both non-validation mode and
explicit production policy; rehearsal is separate and remains deferred by signing policy.
GH_PAT retains its identity while moving to the master-only public metadata environment;
callers bind only that writer credential. Retire its repository copy after verified equivalent behavior,
then consider a narrower App replacement. No existing authentication/token/secret/signing identity was changed.

**Current source retirement does not neutralize immutable historical workflow code.**
Old tag dispatches and the untouched maintenance branch can still reference repository-
level NetSparkle/exportable-certificate/PAT names. Before production activation, migrate
the unchanged signing identity into restricted master-only environments, demonstrate
isolated signing/feed equivalence under separate authorization, then remove obsolete
repository copies. No new production path is allowed as a legacy fallback. Historical
definitions cannot be fixed by this task without forbidden history/admin changes.
This is a mandatory rollout dependency, not a claim that current source can revoke
their access. [Manual workflow ref selection](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow),
[environment restrictions](https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments).

The sole observed collaborator is administrator `Legends`. The administration proposal
preserves existing branch review/count and administrator policy rather than deadlocking
the sole PR author. Deployment admin bypass is disabled, with explicit owner approvals
and self-review allowed for this solo-maintainer model. This is not independent two-
person governance. Adding an independent reviewer and enforcing branch reviews on
administrators requires a later explicit governance decision; no check is removed.

## Public metadata and F-Droid decisions

One workflow synchronizes GitHub, retail Store, README, listing and website metadata.
Privileged writers run only from master. Published-release events dispatch trusted
master using an ephemeral token; dedicated App duplicate-event suppression and explicit
reusable calls remain. Scheduled catch-up, bounded retry and concurrency are preserved.
The manual confirmation mode cannot fall back to direct synchronization if the package
version is blank; retail identity/version verification precedes any change or PR.
Pending/uncertified Store versions cannot be advertised. Filename changes were rejected.

Current-inventory F-Droid reuse is **deferred**. The retained artifact records trusted
producer/digest and native signatures, but not an authenticated input digest binding
today's release inventory, F-Droid configuration, generator and listing metadata.
Treating that artifact as current would conceal a newly published APK or configuration
change. Implementing reliable invalidation requires that extra provenance contract and
separate threat/tests; unconditional fresh generation remains until then.

The existing fallback stays explicitly last-known-good. It requires the expected trusted
master producer, successful run, original artifact name, independent archive digest,
pinned index/APK certificates and native signature/package/hash verification. It cannot
recycle a fallback artifact as fresh output. A new 14-day age bound rejects stale,
future-dated, expired and malformed evidence independently of server retention.
No current inventory claim is made for a fallback.

Retention is 14 rather than 30 days: recent native artifacts are approximately
237,325,836 bytes each, with several builds on a single day. Two weekly cycles provide
recovery margin without retaining a month of repeated APKs. At one such artifact/day,
7/14/30-day steady-state storage is roughly 1.55/3.09/6.63 GiB. These are estimates,
not observed account billing. Existing artifacts/retention were not modified.
[GitHub storage accounting](https://docs.github.com/en/billing/concepts/product-billing/github-actions).

## Measurements

| Measure | Baseline | Rationalized source |
|---|---:|---:|
| Workflow files | 18 | 19 |
| Total workflow YAML lines | 3890 | 3230 |
| CI job definitions | 13 | 3 |
| Production entry workflow files | 2 | 1 |
| MSIX preparation implementations in callers | 2 | 1 shared action |

Baseline full validation observed 1066 seconds from creation to completion, 3230 summed successful-job seconds, 23 successful runner jobs and 2,002,126,157 bytes across 23 artifact ZIPs. Summed overlapping jobs are not wall time.

No runtime speedup is claimed from line/job-definition removal: many retired jobs
were already skipped in validation. Shared release validation still executes once;
Windows release payload compilation is not repeated for MSIX. PR Store validation is
independent by design. Final exact-head run timing/job/test evidence is recorded in
PR #51 and compared as observed values, not a controlled causal benchmark. Runner
queues and caches make one-run differences unsuitable as performance guarantees.

## Administration contract and operator interfaces

[administration-contract.json](administration-contract.json) is the structured,
unapplied specification. It includes API payloads, exact ref policies, six required
checks, reviewer/bypass policy, both immutable tag patterns, environment secret/variable
names, retention, historical credential retirement criteria and idempotent read-back
order. It never contains secret values and must not be applied without authorization.
`Common` and maintenance settings are left unmanaged. Automatic environments are not
created by default. The optional SignPath environment is deferred until application approval.

GitHub's REST reference does not currently list `can_admins_bypass`, although it is
returned by the live API and used by the GitHub Terraform provider. The next authorized
administration task must verify read-back `false`; if its setter is unsupported, use
the supported GitHub environment settings flow and fail preflight until confirmed.
Do not claim enforced protection from a submitted payload alone.
[API reference](https://docs.github.com/en/rest/deployments/environments),
[provider implementation](https://github.com/integrations/terraform-provider-github/blob/main/github/resource_github_repository_environment.go).

After merge, administration and separate production authorization:

```bash
gh workflow run release.yml --ref master -f scope=desktop -f desktop_version=auto -f mode=approval -f store_action=submit
gh workflow run release.yml --ref master -f scope=mobile -f android_version=auto -f mode=approval
gh workflow run release.yml --ref master -f scope=all -f desktop_version=auto -f android_version=auto -f mode=approval -f store_action=submit
```

Safe premerge validation uses the existing registered entry:

```bash
gh workflow run build-and-test.yml --ref codex/continuous-delivery-evolution -f candidate_validation_scope=all
gh workflow run store-msix.yml --ref codex/continuous-delivery-evolution -f release_version=2.0.0
```

The latter retains only a diagnostic unsigned package and never creates a version
reservation or invokes Store. It is not necessary when equivalent PR packaging already
passed. Recovery continues to require original run/artifact/digest parameters:

```bash
gh workflow run release-recovery.yml --ref master -f target=store -f original_run_id=ORIGINAL_RUN -f candidate_artifact_id=CANDIDATE_ARTIFACT -f candidate_sha256=APPROVED_SHA256
gh workflow run release-reconciliation.yml --ref master
```

Those recovery/reconciliation commands are operational documentation, not authorization
to invoke Store credentials now. Public metadata confirmation and diagnostic signing
also require their separate operational authorization:

```bash
gh workflow run readme-releases.yml --ref master -f store_package_version=3.4.65535.0
gh workflow run store-msix.yml --ref master -f mark_as_published=true -f version=3.4.65535.0
gh workflow run signing-rehearsal.yml --ref master -f rehearsal_version=3.0.6
```

## Verified-artifact manual Store fallback

If automated Store submission is unavailable, retain the exact approved production
candidate rather than rebuilding or using a standalone diagnostic package. Before
manual upload, inspect the original master `release.yml` run and artifact ID; download
its candidate into a data-only directory, verify `candidate.json` against the recorded
approval SHA-256, verify GitHub attestation with signer workflow
`Legends/otp-harbor/.github/workflows/release.yml`, and run the trusted local
`release_candidate.py verify` and `Save-StoreReleaseArtifact.ps1 -VerifyOnly` against
`candidate-payload/store`. Confirm the candidate source belongs to protected master
and the requested desktop version matches. Use scripts from the trusted checkout,
never downloaded verification code. The artifact must be unexpired and every hash match.

```powershell
gh run download ORIGINAL_RUN --repo Legends/otp-harbor --name release-candidate-ORIGINAL_RUN-ATTEMPT --dir artifacts/store-manual
Get-FileHash artifacts/store-manual/candidate.json -Algorithm SHA256
gh attestation verify artifacts/store-manual/candidate.json --repo Legends/otp-harbor --signer-workflow Legends/otp-harbor/.github/workflows/release.yml
python scripts/release/shared/release_candidate.py verify --root artifacts/store-manual/candidate-payload --manifest artifacts/store-manual/candidate.json --digest APPROVED_SHA256
./scripts/release/windows/Save-StoreReleaseArtifact.ps1 -ReleaseTag v3.0.6 -VerifyOnly -ArtifactDirectory artifacts/store-manual/candidate-payload/store
```

These checks do not authorize upload. Obtain explicit owner approval, upload only the
verified MSIX through Partner Center, record submission/version/candidate identity and
reconcile actual certification/public availability. Never replace unrelated pending
submissions. The existing helper's legacy tag-run discovery is retained only for
historical artifact retrieval, not new production preparation or promotion.

## Migration, rollback and verification

Keep the known-good baseline and historical tags/assets unchanged. Merge only after
separate final review and successful latest-head PR/full validation. Configure exact
master environments/tag rules before credential migration; verify unchanged signing
pins and isolated equivalence before removing repository-level legacy keys. Published
history never needs rewriting. Maintenance-branch retirement remains an owner decision.

Before production activation a normal reviewable revert can restore individual
workflow changes. Do not restore the weaker legacy publication path as a production
fallback, move tags or rewrite commits. Once credentials are migrated, rollback must
retain environment/ref restrictions and use original candidates; expired or corrupt
artifacts fail closed. New monotonic platform versions are forward-fix recovery,
not destructive rollback.

Local verification includes actionlint (which validates reusable calls and YAML),
Gitleaks 8.30.1 full history, unchanged 46-exception policy/privacy regressions, release
planning/candidate/provenance/authorization/recovery tests, mocked Partner Center,
F-Droid package/signature/recovery policy, packaging validators, locked Store restore,
relevant application tests and patch/whitespace/privacy checks. Hosted exact-head PR
and all-scope validation are mandatory; inspect each selected job and both aggregate
gates, not only the run conclusion. No privileged workflows, production credentials,
Store mutations or Pages deployments are used to validate this refactor.

Current production blockers remain GitHub administration, custody migration/legacy
repository-secret retirement, Partner Center/Entra setup, supervised production
equivalence and separate merge/publication authorization. GO for the subsequent
administration planning/application task after final validation and owner approval of
the explicit solo-maintainer policy; NO-GO for production in this task.

The additional `public-release-metadata` environment isolates the existing writer.
Checkout uses only the ordinary token with persistence disabled; the writer token is
introduced after live environment preflight. All production planning and mutating
recovery require `LEGACY_RELEASE_CREDENTIALS_RETIRED=true`, a trusted repository-policy
attestation that remains false until the separately authorized administration audit
and custody/equivalence checks complete. No ordinary workflow is granted secret-
administration access to inspect that state. Read-only certification checks remain
available. Do not widen production ref policies for premerge live signing tests;
isolated equivalence can be verified after separately authorized merge onto master.

Potential privileged runner-job definitions (environment/private-secret or write-token capability) are 20 before and 18 after. This static count excludes reusable caller permission ceilings and does not expand matrices or assert actual credential access.
