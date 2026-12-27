# Repository layout

| Directory | Contents |
| --- | --- |
| `src/shared/` | Domain contracts, persistence, infrastructure and translations |
| `src/ui/` | Shared Avalonia UI, desktop app, mobile UI and Android host |
| `src/platforms/` | OS-specific integrations and shared Unix implementation |
| `src/components/` | Camera, installer and updater projects |
| `tests/` | Unit, integration, Unix and headless UI test projects |
| `platforms/` | Packaging, distribution, local launch and platform acceptance |
| `testing/` | Shared synthetic fixtures and test helpers |
| `build/` | Toolchain pins, build reuse, release orchestration and validators |
| `marketing/` | Approved assets, screenshot provenance and generation tools |
| `artifacts/` | Local build output and retained CI evidence |
| `site/` | Website files deployed by GitHub Pages and preview tools |
| `tools/` | Repository administration, dependency maintenance and generated references |

Build the desktop with `dotnet build OtpHarbor.sln -c Release`. Use the separate
`OtpHarbor.Android.sln` with the locked Android dependencies and pinned
workload. Each solution lives at the repository root so IDEs and CI share
the same entry points.

Platform packaging starts in the relevant directory under `platforms/`. Use
the [test and release runbook](../testing/TEST_AND_RELEASE_RUNBOOK.md) for
local commands and the [build guide](../../build/README.md) for the shared
tools. Production release and signing use the protected workflows in
`.github/workflows/`.

F-Droid discovers listing metadata under `fastlane/metadata/android/`.
Self-hosted F-Droid configuration lives under
`platforms/android/distribution/fdroid/`. The Linux Flatpak builder selects
the manifest and SDK checksums from the chosen tag when validating a
published release.

The [restructuring proposal](plans/REPOSITORY_RESTRUCTURING_PROPOSAL.md)
records the migration scope and handoff.

Executable tooling belongs to the platform, channel or shared function it serves.
For example, Windows-hosted Ubuntu VM commands live under Linux testing.
Package inputs and manifests live in `packaging/`. Package builders live in
`scripts/packaging/` or in the distribution channel they serve.

Use the [operations runbook](../../RUNBOOK.md) for procedures, the [PowerShell catalog](../POWERSHELL_SCRIPTS.md) for parameters,
and the [script migration map](../reference/SCRIPT_MIGRATION.tsv) for previous paths.
