# OTP Harbor engineering contract

Build a local-first, secure TOTP authenticator with reliable startup, locking, account management, import/export, recovery, QR workflows, and signed updates. Prioritize security, auditability, data recovery, native desktop quality, and consistent desktop and Android behavior.

The owner authorizes AI assistance for local development, testing, and packaging. Follow the destination's requirements when publishing or submitting work externally.

## Engineering quality

- Identify observable acceptance criteria. Trace the existing feature, contracts, DI registration, callers, and tests before editing. Reuse an existing implementation when it fits.
- Solve the root cause with the smallest complete change. Keep scope explicit. Avoid speculative features, unrelated refactors, duplicate implementations, unjustified dependencies or abstractions, dead code, and placeholders.
- Verify APIs against the pinned SDK or dependency. Explain non-obvious constraints and trade-offs. Use named values when their meaning or source matters and justify any diagnostic suppression at its narrowest scope.
- Use result-based control flow for expected failures. Catch exceptions at file I/O, OS, crypto, update, startup, and camera boundaries. Preserve useful non-secret diagnostics and meaningful recovery. Silent failure requires an explicitly documented, safe best-effort boundary.
- Add deterministic tests for changed behavior, security fixes, failure paths, and relevant boundaries. Regression tests should fail for the defect they guard. Preserve meaningful assertions, required tests, and validation gates. Test shared rules consistently across desktop and Android.
- Exercise independent engineering judgment. Explain material security, architecture, performance, or platform trade-offs before choosing a different approach. Use established tools and keep the user informed of consequential assumptions.

## Architecture, localization, and UI

- Follow the [project boundaries](docs/DEVELOPMENT.md#solutions-and-project-boundaries). Core owns domain contracts and rules, DAL owns persistence, and Infrastructure orchestrates concrete services. Keep business logic and authorization policy out of code-behind, platform adapters, and persistence mapping.
- Keep MVVM boundaries and prefer constructor injection. Introduce interfaces for meaningful boundaries or real substitution. Keep desktop composition in `AvaloniaCompositionRoot.cs`. Use existing resolution patterns only where constructor injection has no cleaner seam.
- Keep shared policies outside host views and reuse them across desktop and Android. Document genuine platform constraints and cover the resulting differences.
- Localize every user-visible string via `OtpHarbor.Localization`, including accessibility names, descriptions, transient feedback, tooltips, and errors. Add each key to all supported languages. Use Common resources unless wording intentionally differs by host. Use complete messages and stable keys. Test dynamic message selection and resource completeness. Keep developer diagnostics structured, non-secret-bearing, and in stable English unless a subsystem requires otherwise.
- Apply the [UI design and verification guide](docs/engineering/UI-DESIGN-SYSTEM.md). Keep primary workflows accessible across logical window sizes, common DPI settings, both themes, and supported locales. Preserve system insets, touch targets, readable text, and native interaction.

## Security and external assets

- Protect OTP seeds, passwords, derived keys, DPAPI payloads, exported backups, and release credentials. Keep secrets out of logs, commits, fixtures, and plaintext storage. Use synthetic data for verification. Keep secret lifetimes short and clear temporary buffers where practical.
- Preserve explicit authorization for sensitive operations. Review changes to crypto and KDFs, password setup/unlock, DPAPI, Windows Hello, vaults, import/export, backup/restore, logging/redaction, and update verification. Record threat, data-flow, compatibility/migration, and test evidence. Start with the [threat model](docs/security/THREAT_MODEL.md).
- Preserve fast startup, splash sequencing, single-instance activation, UI thread responsiveness, and startup diagnostics. Preserve signature validation, package identity, and appcast compatibility.
- When changing third-party icon imports or related text, verify upstream license, trademark, attribution, redistribution, and use terms. Distinguish format compatibility from affiliation, sponsorship, hosting, bundling, or distribution. Prefer upstream documentation links. State the user's responsibility for compliant use and flag unresolved legal questions for qualified counsel.
- `OtpHarbor.IconPackBuilder` owns acquisition and parsing for Aegis Icons, Simple Icons, and Dashboard Icons. In the maintainer checkout its current specification is `E:\Repos\otp-harbor-icon-pack-builder\PROMPT.md`. The app imports one provider-independent `.otphicons` file with canonical IDs, issuer aliases, selected SVGs, backgrounds, and provenance. Resolve offline and match automatically on the mandatory issuer. The optional account name is outside matching policy.

## Build, validation, and release

- Use the pinned .NET 10 SDK, `NuGet.config`, and the [developer guide](docs/DEVELOPMENT.md#common-development-workflows). Use the Android solution and platform checks for Android. Use the existing GitHub Actions workflow and verify the exact revision and required jobs. Routine CI covers Windows, Linux, and Android. macOS is opt-in. If the connected tools cannot dispatch, give the supported manual instructions.
- For SDK/runtime upgrades, trace `global.json` through launchers, CI, packaging, workload sets, release metadata, tests, and docs. Refresh the Linux SDK archive checksums for the VM and Flatpak builder. Check independently versioned Android workloads and runtime packs. Preserve tooling captured in historical tags and recipes.
- Build the smallest applicable target first. Expand to the solution for shared APIs, reference/config changes, or release verification. Build-and-run scripts must reuse only verified successful outputs for identical inputs, toolchain, configuration, and arguments. Keep explicit force and clean options. Invalidate reuse on missing/changed outputs or failure. Always execute required tests, signatures, package checks, installation, and startup verification. Keep cache metadata free of secrets.
- Keep `master` releasable. Use focused PRs and never bypass required gates to make a check green. Keep `release/1.x` archived. Never merge, publish, or create tags merely to trigger validation. `release.yml` is the production entry point. Diagnostic CI stays non-publishing. Signing rehearsals stay manual and isolated, and historic workflow access requires credential migration.
- Prepare immutable release candidates from one source commit with independent desktop `v<major>.<minor>.<patch>` and Android `android-v<major>.<minor>.<patch>` tags. Preserve historical tags. Validate shared security gates and selected targets. Promote the same verified artifacts only with protected authorization. Automatic promotion requires trusted policy and is disabled by default.
- Recover individual failed release channels with the original versions, source, candidate identity, and hashes. Reject conflicts and mandatory-job skips. Preserve immutable preparation evidence and report partial publication. Track Store upload, certification, and availability separately. Reconcile external publication before updating public versions. Never silently replace assets, move production tags, or automate destructive rollback. See the [release runbook](docs/release/CONTINUOUS_DELIVERY.md).
- Record meaningful decisions. Use delivery and release evidence for improving the system, with local-first privacy and no application telemetry or individual productivity scores.

## Working through a change

- For multiple requirements, track stable task IDs and acceptance evidence. For batches of three or more tasks or work likely to span sessions, use a unique ignored `.codex/tasks/<task>.md` ledger. Use `TODO`, `IN_PROGRESS`, `DONE`, `BLOCKED`, or `UNVERIFIED`. Never include secrets or overwrite another ledger. Commit it only when requested. After resuming, reload applicable instructions, ledger, status, and diff.
- Use scoped searches and reuse evidence. For UI, start with the view, then read the interaction code, presentation model, shared behavior, and headless tests. Expand investigation or testing when a shared, native, security, persistence, localization, or compatibility boundary is affected.
- Use the relevant repository skill for [engineering review](.agents/skills/engineering-review/SKILL.md), [Avalonia UI](.agents/skills/avalonia-ui/SKILL.md), or [security review](.agents/skills/security-review/SKILL.md).
- Before completion, review the entire relevant diff and remove accidental churn. Check behavior against acceptance criteria by executing applicable build, test, lint, or smoke checks. Keep implementation review and executed evidence distinguishable. Report what passed, what failed, what was unverified, and why. A successful build establishes compilation. Use runtime or rendered evidence for functional or visual claims.
