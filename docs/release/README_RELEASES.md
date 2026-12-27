# Public release metadata synchronization

Every successful stable Desktop (`vX.Y.Z`) or Android (`android-vX.Y.Z`) publication in
the authoritative `release.yml` promotion path calls the reusable
`readme-releases.yml` workflow. [Unified release operations and targeted recovery](CONTINUOUS_DELIVERY.md)
preserve this contract. This explicit call
is required: publishing with `GITHUB_TOKEN` does not trigger another release-event workflow.
Manually published/edited/deleted releases also trigger a refresh. A daily scheduled run
reconciles changes or missed runs, and **Actions → Synchronize public release metadata → Run workflow**
allows an immediate refresh.

The workflow checks out the default branch, checks Microsoft's public Store catalog,
fetches every page of GitHub release metadata, and updates the README and website.
`build/scripts/orchestration/Update-ReadmeReleases.py` updates the README's generated release block
and, with `--website`, the three version fields in the homepage.
It records the greatest published stable version of each independent channel, publication
date, actual package/integrity assets, and release-note links. Drafts, prereleases, RCs,
and unrelated tags are excluded. Generated commits are idempotent and serialized; a
concurrent default-branch push is retried against fresh metadata.

The job commits the generated README change directly, without creating a PR. It uses
the existing `GH_PAT` identity for push and GitHub API reads, falling
back to the built-in token (`contents: write`) when that secret is unavailable. Checkout
uses the ordinary token without persistent credentials. The metadata workflow owns
`GH_PAT` in `public-release-metadata`; callers forward no
writer or signing credentials. The token identity must be authorized to push these README
maintenance commits to the default branch under the repository's protection rules.
The workflow does not alter those rules. If the identity cannot push, the job fails
explicitly instead of leaving a stale README unnoticed. A failed README refresh is a
failed release-pipeline job even though already-published assets remain available; fix
the token permission or metadata problem and rerun it.

Microsoft Store approval is independent of GitHub publication. On each refresh,
`Sync-PublicMicrosoftStoreVersion.py` queries Microsoft's public US retail catalog for
product `9P31KH5L924P`. It accepts only an active, purchasable full SKU containing the
matching `Legends77.OTPHarbor` x64 MSIX and publisher identity. The numeric version must
agree with the package name and use this repository's stable version encoding; trials,
preorders, expired/future availability and RC packages are ignored. The existing
`Set-PublicMicrosoftStoreVersion.ps1` maps confirmed package versions back to display
versions (for example, `3.2.65535.0` becomes `3.0.2`) and synchronizes the README badge,
public Store status, `public-version.json`, and Store listing release heading. The README
and website show the four-part package version. The Store listing notes use the display
version.

After a successful release refresh, the workflow dispatches Pages so the website and
legacy RC upgrade feed use the newly published metadata. Manual refreshes also dispatch
Pages, and scheduled refreshes dispatch it when the metadata changes.

The public catalog is not a guaranteed stable API. A timeout, changed schema, missing
package or older catalog response produces a workflow warning and preserves the last
confirmed Store version. The existing badge remains readable without a live Store
request on each README view. Maintainers can still run the established publication
confirmation workflow/updater when an automatic lookup cannot verify availability.
Publishing a GitHub tag never implies Store approval, and the catalog sync never reads
GitHub versions. Updates for other Store markets may roll out at different times.

The Desktop and Android Shields.io badges use separate `v*` / `android-v*` filters,
`sort=date`, and the default prerelease exclusion. Those two badges update directly
from GitHub independently of this workflow; the workflow maintains the detailed release
table and confirmed Store metadata. All three badges preserve separate channel links.
The `winget install --id 9P31KH5L924P --source msstore` command installs that Store edition.

For a deterministic local refresh, save `gh api --paginate --slurp
repos/Legends/otp-harbor/releases?per_page=100` to a JSON file, then run:

```powershell
python build/scripts/orchestration/Update-ReadmeReleases.py --releases-json releases.json
python build/scripts/orchestration/Update-ReadmeReleases.py --releases-json releases.json --check
python -m unittest discover -s build/scripts/validation -p test_readme_releases.py
python -m unittest discover -s build/scripts/validation -p test_public_store_version.py
python platforms/windows/distribution/microsoft-store/scripts/Sync-PublicMicrosoftStoreVersion.py --check
```

## Finalized responsibility and manual confirmation

The filename remains `readme-releases.yml`: its call, registration, operator and
provenance contracts outweigh a cosmetic rename. Writers run only from trusted master.
Release-tag events use an unprivileged dispatcher to that same master workflow;
explicit calls and scheduled reconciliation still cover suppressed GITHUB_TOKEN events.

The former Store-only metadata PR implementation is consolidated here. To request
the same independently retail-confirmed PR, provide `store_package_version` (and optional
`store_display_version`) when dispatching this workflow. The existing Store workflow's
`mark_as_published=true` interface delegates to this path. A missing/malformed version
in explicit confirmation mode fails before mutation; it cannot become direct catalog
synchronization. No pending/certification-only version is advertised.

The GH_PAT identity is unchanged; its protected environment is the target custody location and no live secret has been moved. The [administration contract](administration-contract.json)
documents its least-privilege GitHub App replacement and exact equivalence requirements.
Do not revoke it before protected-branch metadata writes, PR creation and explicit Pages
dispatch are demonstrated under the replacement. No website deployment is authorized
by validation of this refactor.
