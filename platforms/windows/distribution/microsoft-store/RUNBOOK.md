# Microsoft Store release

Microsoft Store is the only packaged Windows distribution channel for OTP Harbor. GitHub remains
the source repository; desktop tags publish stable Linux packages, while independent Android tags
publish signed APKs. Stable desktop GitHub releases do not attach unsigned Windows binaries. Store builds leave update discovery and installation to
Microsoft Store.

OTP Harbor is publicly listed as Store product [`9P31KH5L924P`](https://apps.microsoft.com/detail/9P31KH5L924P).
The Windows client can open it directly with `ms-windows-store://pdp/?productid=9P31KH5L924P`.

The Store path uses MSIX. Microsoft signs an MSIX/AppX package after it passes Store certification,
so the Partner Center submission does not require a CA-trusted project certificate. This does not
make an unsigned MSIX safe for sideloading: the package created by this repository is a submission
input and must not be attached to a GitHub Release or distributed directly.

The [continuous delivery operating guide](../../../../docs/release/CONTINUOUS_DELIVERY.md) documents the new
`scope=desktop`, `store_action=prepare|submit` workflow, protected Entra credentials,
non-destructive submission API, bounded certification reconciliation and Store-only recovery.
It reuses the existing packager and identities below. Administrative setup and live
Partner Center validation remain separate prerequisites; mocked tests do not prove publication.

## Partner Center prerequisites

The maintainer must complete these account-owned steps before the first submission package can be
built with its real identity:

1. Register a Microsoft Store developer account.
2. Reserve the product name `OTP Harbor` as an MSIX/PWA app.
3. Copy the case-sensitive package `Identity/Name`, `Publisher`, and publisher display name from
   Partner Center.
4. Configure English, German, French, and Spanish Store listings and complete the age-rating,
   privacy, support, availability, and pricing sections.

Reviewed draft copy for all four listings is in
[`platforms/windows/distribution/microsoft-store/metadata/STORE_LISTING.md`](metadata/STORE_LISTING.md).

Do not guess the identity values. Partner Center rejects packages whose manifest identity does not
match the reserved product.

## Build the submission package

For a prepared approval-mode release, follow [Submit a prepared MSIX](#submit-a-prepared-msix). For a manual Partner Center upload, run the preview alone.

The authoritative `release.yml` desktop candidate builds a Partner Center MSIX
from its already validated self-contained Windows payload. Pushing a tag does not start publication. The GitHub release is published
only after this package succeeds. Download the 90-day Actions artifact named
`otp-harbor-microsoft-store-<release-version>` from the release workflow run. The unsigned Store
input remains intentionally separate from the public GitHub Release assets.

The Store's four-part numeric version cannot contain a prerelease suffix and reserves its fourth
component. OTP Harbor therefore maps the release tag as follows: the first component is the SemVer
major; the second is `minor * 1000 + patch`; the third is the RC number, or `65535` for a stable
release; and the fourth is `0`. For example, `v2.0.0-rc14` becomes `2.0.14.0`, `v2.0.0` becomes
`2.0.65535.0`, and the next patch preview `v2.0.1-rc1` becomes `2.1.1.0`. This keeps previews below
their matching stable release and later patch releases above it.

Build a diagnostic MSIX from the current checkout on Windows with the Windows SDK installed.

```powershell
.\platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1
```

The script uses the latest published desktop version from GitHub and writes to a versioned folder,
such as `artifacts/windows/release/v3.0.13`. Set `-ReleaseTag` to choose another stable version or build offline.
Set `-OutputDirectory` to use another folder under `artifacts`.

```powershell
.\platforms/windows/distribution/microsoft-store/scripts/New-CurrentSourceMicrosoftStoreMsix.ps1 -ReleaseTag v3.1.0 -OutputDirectory artifacts/windows/local-msix
```

GitHub supplies the version label. The MSIX contains the current checkout, and the script reports its
source commit and verifies the resulting hash. Add `-AllowDirtySource` for a local test of uncommitted
changes. Use the protected release workflow's artifact for Store submission.

The lower-level packager remains a developer/test seam when explicit identity values are required.
It is not an independently approved production preparation path:

```powershell
.\platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1 `
  -IdentityName '<Partner Center Identity Name>' `
  -Publisher '<Partner Center Publisher, such as CN=...>' `
  -PublisherDisplayName '<Partner Center publisher display name>' `
  -Version '<four-part Store package version>' `
  -ProductVersion '<three-part OTP Harbor version>'
```

The fourth version component is reserved by Microsoft and must remain `0`. The output under
the versioned folder under `artifacts/windows/release` contains:

- the unsigned x64 MSIX for Partner Center only;
- `store-package.json` with the identity, version, distribution policy, and hash; and
- `SHA256SUMS` for maintainer-side handoff verification.

The packager publishes a self-contained Windows build, sets the distribution mode to `store`,
disables application-owned updates, removes the standalone updater, generates deterministic Store
tiles from the reviewed app icon, validates the manifest with MakeAppx, and then removes staging
files. Store-managed updates are the only update mechanism for this package.

## Certification and release

The following manual procedure remains applicable to initial publication and physical
acceptance. Subsequent authorized updates can use the automated submission/reconciliation
path in the operating guide. An upload or committed submission is never proof of public availability.

1. Verify the workflow commit and downloaded artifact hash against `store-package.json`.
2. Upload only the MSIX to the reserved Partner Center product.
3. Complete all four localized listings and upload screenshots containing synthetic accounts only.
4. Run the current Windows App Certification Kit where possible and resolve every failure.
5. Submit for certification with manual publishing selected for the first release.
6. After certification, install from the private Store link and verify package identity, launch,
   account CRUD, QR scanning, encrypted backup/restore, Windows Hello enrollment, lock behavior, and
   Store-managed update behavior.
7. Publish only after physical acceptance succeeds.

## Record the published Store version

The daily/manual [README release refresh](../../../../docs/release/README_RELEASES.md) also verifies the public
Store catalog and synchronizes the confirmed badge/metadata automatically. It never
uses a GitHub release as evidence of Store availability and preserves the last confirmed
version if the catalog cannot be verified. The explicit publication confirmation below
remains available as a fallback.

Building or submitting an MSIX does not make that version public. After Partner Center confirms
that the exact package is publicly available, run **Build Microsoft Store MSIX** manually with its
four-part package version and enable **mark_as_published**. Stable package versions ending in
`.65535.0` are automatically mapped back to their customer-facing SemVer version (for example,
`2.0.65535.0` becomes `2.0.0`); **display_version** remains available as an explicit override. This
required second release stage does not build another package. It
opens a pull request that updates the canonical
[`public-version.json`](metadata/public-version.json), README badge and release
status, website release note, and Store listing release heading together. Run it after every Store
publication so GitHub never retains an older Store badge.

Review the live Store page before merging that pull request. Normal pull-request and `master`
checks then validate the synchronized metadata and deploy the website. Never enable
**mark_as_published** while a package is only submitted, in certification, or scheduled for later
publication.

The publication job uses the repository's `GH_PAT` Actions secret to create a branch and pull
request because the standard `GITHUB_TOKEN` is intentionally not allowed to create pull requests.
Keep that credential fine-grained to this repository with only Contents and Pull requests
read/write access, rotate it normally, and never expose it to pull-request-triggered jobs.

On an installed Store build, this command should report `SignatureKind` as `Store`:

```powershell
Get-AppxPackage | Where-Object Name -Like '*OtpHarbor*' |
  Select-Object Name, Publisher, Version, SignatureKind
```

## Migration from a GitHub preview

The Store package has a Windows package identity and must be treated as a separate installation.
Before switching, export and test an encrypted `.otphbp` backup from the existing app. Import that
backup into the Store build using the master password, verify several synthetic codes, and then
re-enroll Windows Hello. Do not copy live vault or quick-unlock files between installations.

Keep the GitHub preview installed only long enough to confirm the migration. The Store listing must
explain this first-release migration path before public availability.

## Microsoft references

- [Choose a Windows app distribution path](https://learn.microsoft.com/windows/apps/package-and-deploy/choose-distribution-path)
- [Microsoft Store app certification process](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-certification-process)
- [Reserve an app name and obtain package identity](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/reserve-your-apps-name)
- [Create a Store submission](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/create-app-submission)
- [MSIX package requirements](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-package-requirements)

## Shared packaging, diagnostics and manual fallback

The shared `.github/actions/package-store` action owns fixed identity, existing Store
version mapping and independent MSIX manifest/hash verification. Release preparation
passes the validated Windows payload and never recompiles it. `store-msix.yml` retains
path-filtered PR smoke coverage and manually retained unsigned diagnostic packages;
these use a diagnostic three-part `release_version`, not an independently allocated
production four-part version. They create no tags, candidates or version reservations.
Windows source preparation uses isolated `packages.store-win-x64.lock.json` profiles
with locked restore; normal project/Android locks and existing dependency versions are unchanged.

All local/current-source and standalone diagnostic builds are ineligible for promotion.
If automation is unavailable, use the [verified-candidate manual handoff](../../../../docs/release/WORKFLOW_RATIONALIZATION.md#verified-artifact-manual-store-fallback):
retain the original approved candidate, verify source/attestation/digest and Store identity,
then upload the exact MSIX only under separate authorization. Do not rebuild it or select
a similarly named artifact from another workflow. Historical artifact retrieval helpers
remain read-only compatibility tools, not new production entry points.

The existing `mark_as_published=true` manual interface now delegates to the public
metadata workflow's single retail-confirmed PR path. It does not submit to Partner Center.
The API submission/reconciliation and public catalog checks remain separate; see
[the rationalization report](../../../../docs/release/WORKFLOW_RATIONALIZATION.md) and its structured admin contract.

## Submit a prepared MSIX

Use Python 3.13, PowerShell 7 and an authenticated GitHub CLI. Run the [Store script](scripts/submit_latest_store.py) from the repository root to preview the latest published stable desktop release.

```powershell
python platforms/windows/distribution/microsoft-store/scripts/submit_latest_store.py
```

The script checks the published tag, release fingerprint, original Actions run and successful desktop promotion. It downloads or reuses the retained candidate, verifies its attestation and hashes, then checks the MSIX identity and version. The verified files are under `artifacts/windows/release/<tag>`. A missing or expired candidate stops the operation.

For a new submission, first deploy the [recovery workflow](../../../../.github/workflows/release-recovery.yml) on `master`. Configure `STORE_TENANT_ID` and `STORE_CLIENT_ID` as variables and `STORE_CLIENT_SECRET` as a secret in the protected `store-release` environment. The GitHub CLI account needs access to the environment configuration and permission to dispatch Actions.

```powershell
python platforms/windows/distribution/microsoft-store/scripts/submit_latest_store.py --submit
```

Use this command only for a release with no manual upload or existing Store submission. It requests `store-latest` for the exact approval-mode candidate, including a release originally prepared with `store_action=prepare`. Review the version and candidate hash in [Actions](https://github.com/Legends/otp-harbor/actions/workflows/release-recovery.yml) before approving `store-release`. The workflow rechecks the release after approval and submits the MSIX for certification. Follow the retained `store-state` record for certification and publication. For an existing submission, use [Store recovery](../../../../docs/release/CONTINUOUS_DELIVERY.md#recovery-and-partial-publication).

## Recover a submission

Use the candidate, version and existing submission from the retained Store state. Follow [failed publication](../../../../docs/operations/failed-publication.md) if certification or publication has stopped, and [artifact recovery](../../../../docs/operations/artifact-recovery.md) if the verified candidate cannot be retrieved.
