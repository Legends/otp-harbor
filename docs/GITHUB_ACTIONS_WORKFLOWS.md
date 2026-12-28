# GitHub Actions workflow reference

Use **Actions** to select a workflow and **Run workflow** to choose its branch and inputs. Production release and recovery operations use protected `master`. `workflow_call` inputs are passed by a calling workflow through `with`. Times below are UTC. Each entry links to its YAML definition for the exact filters and conditions. [OTP Harbor Actions](https://github.com/Legends/otp-harbor/actions)

| To do this | Use this workflow |
| --- | --- |
| Release Windows and Linux, Android, or all three | [Release OTP Harbor](#release-otp-harbor) |
| Test a release candidate without publication | [Release OTP Harbor](#release-otp-harbor) with `mode=validate` |
| Retry one channel using an existing candidate | [Recover retained OTP Harbor release](#recover-retained-otp-harbor-release) |
| Check Microsoft Store certification or availability | [Reconcile Microsoft Store certification](#reconcile-microsoft-store-certification) |
| Build a diagnostic Windows MSIX | [Validate Microsoft Store MSIX](#validate-microsoft-store-msix) |
| Run application CI, including optional macOS diagnostics | [OTP Harbor application CI](#otp-harbor-application-ci) |
| Refresh an open Dependabot PR's Windows Store and Android lock files | [Refresh Dependabot NuGet lock profiles](#refresh-dependabot-nuget-lock-profiles) |
| Refresh the website or published version information | [Publish project website](#publish-project-website) or [Synchronize public release metadata](#synchronize-public-release-metadata) |

## Release, recovery, and Store operations

### Release OTP Harbor

Manual dispatch through [`release.yml`](../.github/workflows/release.yml). It resolves versions against one source commit, runs shared validation and security checks, and retains an attested candidate. Authorized promotion creates the production tags and publishes the selected GitHub release assets. [Release commands and authorization](release/CONTINUOUS_DELIVERY.md#release-commands)

| Input | Type and default | Effect |
| --- | --- | --- |
| `scope` | Choice, `all` | `desktop` selects Windows and Linux. `mobile` selects Android. `all` selects both release families. |
| `desktop_version` | String, `auto` | Selects the next desktop patch or an explicit stable `X.Y.Z`. Promotion creates `vX.Y.Z`. Applies to `desktop` and `all`. |
| `android_version` | String, `auto` | Selects the next Android patch or an explicit stable `X.Y.Z`. Promotion creates `android-vX.Y.Z`. Applies to `mobile` and `all`. |
| `mode` | Choice, `approval` | `approval` builds and waits for protected production authorization. `validate` runs diagnostics without release promotion. `automatic` requires explicit repository policy and separately configured protected environments. |
| `store_action` | Choice, `prepare` | `prepare` retains the MSIX for a manual Partner Center handoff. `submit` uploads and submits the approved MSIX for certification using the configured Store API. Use `prepare` for mobile-only and validation runs. |
| `prepare_bridge` | Boolean, `false` | `true` prepares the specifically configured desktop signing bridge under its separate approval and credential-transition policy. It requires `scope=desktop`, `mode=approval`, `store_action=prepare`, and the reviewed bridge version on `master`. The run stops at preparation. |

To release Windows and Linux with API-based Store submission, run the following command and approve the `release-production` and `store-release` jobs. The workflow publishes the Linux assets and sends the MSIX to Partner Center. Microsoft certification and the app's retained Store publishing mode control when customers can download it. [Store API prerequisites](release/CONTINUOUS_DELIVERY.md#microsoft-entra-and-partner-center)

```powershell
gh workflow run release.yml --repo Legends/otp-harbor --ref master -f scope=desktop -f desktop_version=auto -f mode=approval -f store_action=submit
```

Production runs share one active slot and one pending slot. When releasing desktop and Android in separate runs, wait for the first workflow to finish before dispatching the second. Store certification can continue independently. A run uses the commit selected at dispatch, so a source fix requires a fresh run from the corrected `master` commit. When a channel fails after candidate preparation, use the retained candidate for channel recovery. [Release recovery](release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication)

### Recover retained OTP Harbor release

Manual dispatch through [`release-recovery.yml`](../.github/workflows/release-recovery.yml). It verifies the original candidate's source, artifact, digest, and applicable signatures before opening a channel-specific job. Recovery reuses the candidate, versions, and files from the original run. [Recovery commands](release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication)

| Input | Type and default | Effect |
| --- | --- | --- |
| `target` | Choice, required | `desktop` or `android` retries GitHub promotion for that family. `store` resumes Store submission. `store-status` checks the retained Store submission. `metadata` refreshes public release metadata. `inspect-desktop` verifies desktop candidate integrity and signing evidence in read-only mode. |
| `original_run_id` | String, required | GitHub Actions run ID of the original `Release OTP Harbor` run. |
| `candidate_artifact_id` | String, required | Artifact ID of the immutable release candidate retained by that run. |
| `candidate_sha256` | String, required | The approved SHA-256 digest of `candidate.json` from the original run summary. |
| `store_state_artifact_id` | String, empty | Latest retained Store state artifact ID for an existing submission. Use it with `store_state_run_id` when resuming or checking that submission. |
| `store_state_run_id` | String, empty | Run ID that owns the supplied Store state artifact. It can differ from `original_run_id` after a retry or reconciliation. |

### Reconcile Microsoft Store certification

[`release-reconciliation.yml`](../.github/workflows/release-reconciliation.yml) runs manually or every four hours at minute 17. It accepts no inputs. On `master`, it discovers retained pending Store state, checks the matching submission through the Store API, and requests public metadata confirmation if Microsoft reports publication. [Store reconciliation](release/CONTINUOUS_DELIVERY.md#certification-and-public-metadata)

### Validate Microsoft Store MSIX

[`store-msix.yml`](../.github/workflows/store-msix.yml) runs manually and for pull requests to `master` that touch Store packaging or relevant Windows and desktop sources. Its ordinary job produces a separately labeled diagnostic MSIX. Its public-version confirmation job delegates independent retail verification and opens a metadata PR. Use `release.yml` for a production Store submission. [Microsoft Store packaging](../platforms/windows/distribution/microsoft-store/RUNBOOK.md)

| Input | Type and default | Effect |
| --- | --- | --- |
| `release_version` | String, `2.0.0` | Three-part version for the diagnostic package. |
| `mark_as_published` | Boolean, `false` | On `master`, `true` selects the retail-confirmation path for an already public Store version. |
| `version` | String, empty | Four-part Store package version. Required when `mark_as_published=true`. |
| `display_version` | String, empty | Optional customer-facing version for the confirmed Store package. |

## Validation and rehearsals

### OTP Harbor application CI

[`ci.yml`](../.github/workflows/ci.yml) runs on pushes to `master`, PRs targeting `master`, and manual dispatches. It builds and tests the solution, checks policies and localization, audits NuGet dependencies, and calls the shared platform checks. Release preparation calls those same shared checks with the unit checks enabled. The strict **Audit NuGet dependency graph** step fails the validation job on any reported package advisory, including transitive dependencies. [Blocking NuGet audit](../build/scripts/validation/Test-NuGetVulnerabilities.ps1)

| Input | Type and default | Effect |
| --- | --- | --- |
| `include_macos` | Boolean, `false` | Enables the macOS ARM64 security, Avalonia UI, and package probes on a manual run. |

### Refresh Dependabot NuGet lock profiles

[`dependency-lock-refresh.yml`](../.github/workflows/dependency-lock-refresh.yml) runs after application CI for same-repository Dependabot NuGet or SDK PRs, and can also run manually from `master`. A read-only job verifies the signed Dependabot revision and checks the normal Android, NativeAOT, and Windows Store lock profiles with the pinned SDK and workload. It regenerates stale profiles and checks each again in locked mode. A separate job commits only tracked NuGet locks to the same PR head. If the head moves, use a run for the current revision. Approve the replacement PR checks in GitHub if prompted. Normal required checks and production approvals still apply.

| Input | Type and default | Effect |
| --- | --- | --- |
| `pull_request` | Number, required for manual dispatch | Open Dependabot dependency PR to refresh. |

Maintainers can apply the same refresh to a local dependency branch on Windows with the pinned Android workload. [Lock refresh script](../tools/maintenance/Update-NuGetLockProfiles.ps1)

```powershell
./tools/maintenance/Update-NuGetLockProfiles.ps1
```

After the workflow is on `master`, dispatch it for an existing dependency PR if its original CI run predates the lock-refresh automation.

```powershell
gh workflow run dependency-lock-refresh.yml --repo Legends/otp-harbor --ref master -F pull_request=PR_NUMBER
```

### Security Audit and Verification

[`security-audit.yml`](../.github/workflows/security-audit.yml) runs on pushes to `master`, PRs targeting `master`, manual dispatches, and reusable calls from release preparation. It runs workflow lint, CodeQL when available, dependency reports, and Gitleaks. GitHub Dependency Review runs for PRs. The .NET dependency-scan job retains advisory evidence. The blocking package audit runs in application validation. [Security verification](security/SECURITY_VERIFICATION.md)

| Input | Type and default | Effect |
| --- | --- | --- |
| `dast_target_url` | String, empty | An optional HTTPS target for the OWASP ZAP baseline job. This job is enabled only on a manual dispatch with a supplied URL. Use only a target you are authorized to scan. The reusable interface also declares this input with an empty default. |

### Icon Pack Compatibility

[`icon-pack-compatibility.yml`](../.github/workflows/icon-pack-compatibility.yml) runs manually or Sundays at 05:37. It accepts no inputs. It downloads the current Aegis Icons and Simple Icons releases, runs importer contract checks, and creates or updates a compatibility issue if the download or checks fail.

### Validate marketing assets

[`marketing-assets.yml`](../.github/workflows/marketing-assets.yml) runs manually, on PRs touching the marketing asset or script paths, and on matching pushes to `master`. It accepts no inputs. It checks demo data, image provenance, and export constraints.

### Rehearse scoped release metadata writes

[`metadata-writer-rehearsal.yml`](../.github/workflows/metadata-writer-rehearsal.yml) runs manually on trusted `master` and accepts no inputs. It verifies the `public-release-metadata` credential using temporary GitHub release and branch operations and a draft PR. It cleans up the rehearsal resources. [Metadata credential boundary](release/CONTINUOUS_DELIVERY.md#candidate-and-authorization-boundary)

### Rehearse NetSparkle signing custody

[`netsparkle-custody.yml`](../.github/workflows/netsparkle-custody.yml) runs manually on trusted `master` and accepts no inputs. It uses `release-signing` to test custody of the original and replacement NetSparkle signing identities with disposable challenges. [NetSparkle custody transition](security/NETSPARKLE_CUSTODY_TRANSITION.md)

### SignPath Windows rehearsal

[`signing-rehearsal.yml`](../.github/workflows/signing-rehearsal.yml) runs manually on `master`. The protected `signing-rehearsal` environment authorizes the SignPath operation. The workflow retains signed rehearsal evidence for inspection. [SignPath onboarding](security/SIGNPATH_FOUNDATION_ONBOARDING.md)

| Input | Type and default | Effect |
| --- | --- | --- |
| `rehearsal_version` | String, required, `2.0.1` | Three-part product version for the non-published Windows rehearsal payload. |

## Website, public metadata, and reporting

### Build OTP Harbor F-Droid repository

[`fdroid-repository.yml`](../.github/workflows/fdroid-repository.yml) runs manually, through `workflow_call`, or for PRs that touch the F-Droid builder, repository files, or its tests. It accepts no inputs. The PR validation job tests the repository safety boundaries. The `master` build uses the dedicated `fdroid-repository` signing environment to verify released Android APKs and generate signed repository files. The website deployment consumes that artifact. [F-Droid signing and update channels](android/FDROID_SIGNING_AND_UPDATES.md)

### Publish project website

[`pages.yml`](../.github/workflows/pages.yml) runs manually, Mondays at 04:41, and on `master` pushes that touch website, marketing, public-version, or F-Droid inputs. It accepts no inputs. The workflow validates and assembles the site, includes the signed F-Droid repository, and deploys to GitHub Pages from `master`. It can reverify and reuse the last known good repository if the fresh F-Droid build fails. A successful deployment also runs the configured indexing steps. [Website indexing](release/WEBSITE_INDEXING.md)

### Synchronize public release metadata

[`readme-releases.yml`](../.github/workflows/readme-releases.yml) runs manually, daily at 05:23, through `workflow_call`, and on the `published`, `edited`, `deleted`, `unpublished`, and `released` GitHub release events. Ordinary synchronization uses the published catalogs to update the README and request a website refresh. Store confirmation verifies the requested version against the public retail catalog and opens a metadata PR. These operations use trusted `master` and the `public-release-metadata` environment. [Public release metadata](release/README_RELEASES.md)

| Input | Type and default | Effect |
| --- | --- | --- |
| `store_package_version` | String, empty | Supply a retail-confirmed four-part Store package version to request verification and a metadata PR. With an empty value, a normal manual dispatch synchronizes current public metadata. |
| `store_display_version` | String, empty | Optional customer-facing version for the Store metadata update. |
| `store_confirmation_only` | Boolean, `false`, reusable only | Selects the Store confirmation path when called by another workflow, including after reconciliation reports publication. |

### Measure delivery feedback

[`delivery-metrics.yml`](../.github/workflows/delivery-metrics.yml) runs manually or Mondays at 06:37. It accepts no inputs. It reports delivery data derived from GitHub Actions and release evidence and retains the `delivery-metrics` JSON artifact for 90 days. The report uses repository evidence and requires no application telemetry.

## Reusable workflow inputs

The definitions below expose `workflow_call` only. Release, recovery, reconciliation, and CI pass these inputs directly. Use their operator-facing workflows when running them through GitHub Actions.

### Shared integration validation

[`reusable-validation.yml`](../.github/workflows/reusable-validation.yml) runs the shared test, Android development build, Unix security, headless Avalonia, and native package checks selected by the caller. Its final gate requires the expected jobs to pass. The Android development build runs for every scope.

| Input | Type and default | Effect |
| --- | --- | --- |
| `include_unit` | Boolean, `true` | Runs the main application validation job, including the strict NuGet audit. Application CI passes `false` because it runs this job itself. |
| `validation_only` | Boolean, `true` | Controls the validation-only signed Android package retention step, which also requires a scope other than `desktop`. |
| `release_scope` | String, `all` | Selects desktop coverage. `mobile` skips the Unix, desktop headless UI, and desktop package probes. |
| `include_macos` | Boolean, `false` | Includes macOS ARM64 in the relevant desktop platform matrices. |

### Prepare desktop release packages

[`reusable-desktop-package.yml`](../.github/workflows/reusable-desktop-package.yml) builds and verifies the Windows and Linux payloads for a specific commit. It packages the Store MSIX from the validated Windows payload and retains it as a workflow artifact.

| Input | Type and default | Effect |
| --- | --- | --- |
| `release_tag` | String, required | Planned desktop tag such as `v3.0.9`, used to derive package versions. |
| `source_sha` | String, required | Immutable commit to check out and package. |
| `mode` | String, `approval` | Selects the release or diagnostic preparation policy. `validate` uses unsigned diagnostic outputs. |

### Prepare signed Android release package

[`reusable-android-package.yml`](../.github/workflows/reusable-android-package.yml) builds and verifies the production-signed APK on `master` using `android-release`. It returns the verified public certificate fingerprint to callers.

| Input | Type and default | Effect |
| --- | --- | --- |
| `release_tag` | String, required | Planned Android tag such as `android-v3.0.9`, used for APK version fields. |
| `source_sha` | String, required | Immutable commit to check out and package. |
| `mode` | String, `approval` | `approval` or policy-authorized `automatic` enables the production packaging job. `validate` skips it. |

### Verify release metadata and signatures

[`reusable-release-metadata.yml`](../.github/workflows/reusable-release-metadata.yml) produces signed desktop update metadata in `release-signing` or Android integrity metadata. A desktop validation run produces unsigned diagnostic metadata.

| Input | Type and default | Effect |
| --- | --- | --- |
| `family` | String, required | `desktop` or `android`. |
| `release_tag` | String, required | Planned tag for the selected release family. |
| `source_sha` | String, required | Immutable commit associated with the prepared packages. |
| `mode` | String, required | Release or validation mode passed by the orchestrator. |
| `prepare_bridge` | Boolean, `false` | Selects the reviewed desktop signing-bridge metadata path. |

### Promote exact verified release artifacts

[`reusable-promote.yml`](../.github/workflows/reusable-promote.yml) verifies the retained candidate and its signatures, then creates or safely resumes GitHub promotion on `master`. It uses `release-production` for approval runs and `release-automatic` for authorized automatic runs.

| Input | Type and default | Effect |
| --- | --- | --- |
| `family` | String, required | `desktop` or `android`, selecting the GitHub release namespace. |
| `mode` | String, required | `approval` or policy-authorized `automatic`. |
| `run_id` | String, required | Original release workflow run ID. |
| `artifact_id` | String, required | Original candidate artifact ID. |
| `candidate_sha256` | String, required | Expected SHA-256 digest of the candidate manifest. |

### Submit or reconcile the approved Microsoft Store package

[`reusable-store-submission.yml`](../.github/workflows/reusable-store-submission.yml) acts on the exact MSIX from the original candidate. Submission uses `store-release` or the explicitly authorized `store-automatic` environment. Reconciliation uses `store-reconciliation` to read Store state. The workflow returns the submission ID and state.

| Input | Type and default | Effect |
| --- | --- | --- |
| `action` | String, required | `submit` uploads and commits the approved package for certification. `reconcile` reads the existing submission's state. |
| `mode` | String, `approval` | `approval` or policy-authorized `automatic`. |
| `run_id` | String, required | Original release workflow run ID. |
| `artifact_id` | String, required | Original candidate artifact ID. |
| `candidate_sha256` | String, required | Expected SHA-256 digest of the candidate manifest. |
| `state_artifact_id` | String, empty | Retained Store state artifact ID for an existing submission. |
| `state_run_id` | String, empty | Run ID that owns the supplied Store state artifact. |

GitHub also displays managed workflows such as **Dependabot Updates** and **Dependency Graph**. Dependabot security updates open available advisory fixes. Separate daily SDK version updates propose changes to `global.json`, which the CI setup steps read directly. Review Android workload and offline Flatpak pins when an SDK update affects those builds. [Dependabot configuration](../.github/dependabot.yml)
