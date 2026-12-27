# AGENTS.md

This file is the working contract for humans and coding agents contributing to `otp-harbor`.

It is intentionally opinionated. The repo is security-sensitive, cross-platform, and already has clear architectural direction. Contributions should reinforce that direction, not dilute it.

> **Efficiency:** Minimize redundant tool calls and context consumption. Reuse
> repository knowledge acquired during the current task, use narrowly scoped
> searches and file reads, and stop investigating once the implementation
> location and relevant tests are known. Do not sacrifice correctness,
> verification, security review, or test coverage to reduce tool usage.

> **Owner authorization:** The repository owner authorizes AI assistance for
> local development, testing, and packaging regardless of third-party AI
> restrictions on submissions. Follow the destination's requirements when
> publishing or submitting work externally.

## Mission

Build OTP Harbor as a trustworthy cross-platform desktop TOTP authenticator that is:

- local-first
- secure by default
- polished enough for daily personal use
- maintainable under long-term iteration
- releaseable with high confidence

The product aspiration is not "just a code generator". It is a serious desktop authenticator with:

- encrypted local storage
- reliable unlock and authorization flows
- import/export and backup safety
- robust update delivery
- strong regression coverage around security-sensitive paths

If a proposed change improves convenience but weakens trust, auditability, or recovery confidence, reject it or redesign it.

## Product Direction

Use these as prioritization rules when tradeoffs are unclear.

### 1. Security first

Protect OTP seeds, passwords, derived keys, exported backups, and update/release credentials as first-class assets.

Expected posture:

- no plaintext secret persistence
- no accidental secret logging
- short-lived sensitive buffers where feasible
- explicit authorization for sensitive actions
- documented security impact for meaningful changes

### 2. Desktop quality matters

This is a native Avalonia desktop app, not a web wrapper. UX should feel stable, native, responsive, and respectful of user attention on Windows, macOS, and Linux.

All platform-specific applications must present one coherent OTP Harbor design. Keep semantic colors, typography, spacing, iconography, control states, and interaction feedback consistent across Windows, macOS, Linux, and Android. Introduce a platform-specific visual difference only when an established platform convention or technical constraint makes the shared design inappropriate; document the reason and add cross-platform regression coverage where practical.

Priorities:

- fast startup
- reliable single-instance behavior
- predictable lock/unlock behavior
- low-friction account CRUD
- smooth QR workflows
- safe update/install flow

### 2.1 Responsive layout is a release requirement

Desktop and mobile views must adapt to the available logical viewport instead of
assuming one development-machine or phone size. Android is the primary responsive
design target, while desktop windows must remain usable at their supported minimum
size and under common display scaling.

Required posture:

- keep every primary workflow usable without clipped text, inaccessible actions,
  unintended horizontal page scrolling, or content hidden behind system insets
- prioritize the common 360-430 logical-pixel phone range, tablets, and resizable
  desktop windows; support narrower legacy viewports when it is low-cost or an
  actual product requirement rather than distorting common-device layouts
- prefer container queries, reflowing panels, star sizing, bounded maximum widths,
  and scrollable content over device-model checks or fixed screen coordinates
- preserve accessible touch targets and readable text when compacting a layout;
  reflow controls before making them too small
- explicitly center button content vertically when creating or restyling buttons;
  check rendered text/icon alignment in normal, hover, focus, and disabled states
  at compact and regular sizes instead of relying on template defaults
- keep desktop import result cards padded, with the icon and label on the left
  and the count on the right. Leave padding around each glyph inside its tinted
  icon tile at compact and regular widths
- treat fixed widths as exceptional and use them only for intentionally bounded
  elements such as icons, QR images, or horizontally scrollable cards
- verify important views at compact and regular widths and at constrained heights;
  add regression coverage for breakpoint behavior when layouts change
- keep responsive behavior presentation-only unless product behavior genuinely
  differs by form factor

### 3. Architecture remains intentional

The repository already points toward strict layering, MVVM, DI, and testable workflows. Preserve those boundaries.

### 4. Shipping discipline

Releases, auto-update metadata, signatures, and CI behavior are part of the product. Treat them as product code, not afterthoughts.

## Current Repo Shape

### Project layout

- `OtpHarbor.Core`
  - domain models, enums, common primitives, contracts, security abstractions
- `OtpHarbor.Localization`
  - platform-neutral translated resources, typed keys, culture resolution and resource lookup shared by all hosts
- `OtpHarbor.Infrastructure`
  - concrete implementations for logging, crypto orchestration, security, settings, account management, export, QR generation
- `OtpHarbor.DAL`
  - persistence and filesystem-facing data access
- `OtpHarbor.Camera.OpenCv`
  - OpenCV camera capture and QR scanning
- `OtpHarbor.Platform.Windows`
  - Windows-specific platform implementation
- `OtpHarbor.Platform.Linux`
  - Linux-specific platform implementation
- `OtpHarbor.Platform.MacOS`
  - macOS-specific platform implementation
- `OtpHarbor.Platform.Unix`
  - shared Unix-specific implementation
- `OtpHarbor.UI.Avalonia.Shared`
  - portable presentation contracts and shared Avalonia-facing workflows
- `OtpHarbor.UI.Avalonia.Desktop`
  - Avalonia views, view models, commands, bootstrap, platform UI adapters, and assets
- `OtpHarbor.Installer`
  - installer-related functionality
- `tests/OtpHarbor.Tests`
  - unit, regression, security-adjacent, and integration tests
- `tests/OtpHarbor.Tests.Avalonia.Headless`
  - Avalonia headless UI and interaction tests
- `tests/OtpHarbor.Tests.Unix`
  - Unix/platform-specific tests
- `OtpHarbor.Updater`
  - updater/install support UI and logic
- `OtpHarbor.UI.Avalonia.Mobile`, `OtpHarbor.UI.Avalonia.Android`, and `OtpHarbor.Platform.Android`
  - adjacent shared mobile UI, Android host, and Android platform projects built by the Android workflow rather than `OtpHarbor.sln`
- `build/scripts`
  - shared release orchestration, security and validation helpers
- `platforms`
  - platform packaging, distribution, local launch and acceptance workflows
- `testing`
  - shared synthetic fixtures and test environment helpers
- `marketing`
  - tracked assets, provenance records and capture tooling
- `docs/security`
  - threat model, verification notes, branch protection, signing/update documentation

### Platform/runtime

For .NET SDK or runtime updates, trace the pin from `global.json` through local
launchers, CI, packaging, workload sets, release metadata, and their validation
tests and documentation. Update the Linux SDK archive checksums under
`build/scripts/common` for the VM and local Flatpak builder.
Check independently versioned Android workloads and runtime packs for compatibility.
Preserve the toolchain recorded in recipes that build historical release tags.

- Windows, macOS, and Linux desktop targets
- .NET 10
- Avalonia desktop UI
- routine CI validates Windows, Linux, and Android. Use manual CI dispatch for macOS checks.

### Key libraries already in play

- `FluentResults`
- `Serilog`
- `Otp.NET`
- `QRCoder`
- `OpenCvSharp`
- `Avalonia`
- `xUnit v3`
- `Moq`
- `Moq.AutoMock`
- `FluentAssertions`

## Non-Negotiable Engineering Rules

### Security rules

- Never log OTP seeds, master passwords, DPAPI payloads, export secrets, or raw secret material.
- Never introduce plaintext-at-rest shortcuts for debugging or convenience.
- Never commit real secrets, private keys, certificates, or personal backup artifacts.
- Any change to crypto, KDF parameters, password handling, authorization flow, storage format, import/export format, or update verification requires explicit security review thinking.
- If sensitive data must briefly exist in memory, minimize lifetime and clear temporary buffers where practical.

### Architecture rules

- Keep MVVM boundaries strict.
- Keep business/security decisions out of Avalonia code-behind.
- Prefer interface-driven services and constructor injection.
- Keep desktop composition rooted in `src/ui/OtpHarbor.UI.Avalonia.Desktop/Startup/AvaloniaCompositionRoot.cs`.
- Do not add service-locator-style resolution inside feature code unless there is already a clear repo pattern and no cleaner seam.

### Error handling rules

- Use return-based/result-based control flow for expected failures.
- Catch exceptions at boundaries: file I/O, OS integration, crypto, update/install, camera/scanner interaction, startup orchestration.
- Make user-visible failure modes recoverable and explicit.
- Add tests for failure branches, not only happy paths.

### Localization rules

- Localize every user-visible string. This includes headings, labels, buttons, tooltips, placeholders, validation text, errors, confirmations, empty states, transient progress/status messages, notifications, accessibility names, and platform-specific guidance.
- Do not hard-code user-visible text in views, view models, code-behind, dialog services, or platform adapters. Resolve it through `OtpHarbor.Localization`, using the existing UI catalog adapters where appropriate. Keep shared translations in its Common resources and intentional wording differences in its Desktop/Mobile/Updater resources; do not create parallel resource sets in host projects.
- Add every new localization key to all supported language resources in the same change. Do not assemble a message from localized and hard-coded fragments, because that produces mixed-language UI and makes translation grammatically unsafe.
- Use stable typed/string-key references rather than duplicating resource-key literals throughout feature code.
- When behavior selects or composes localized messages, add regression coverage that proves the complete displayed message comes from the active locale. Also keep resource-completeness tests passing.
- Logs and developer diagnostics are not UI and should remain stable, structured, non-secret-bearing English unless an existing subsystem requires otherwise.

### Third-party icon legal-review rules

- When changing code, documentation, or user-visible text related to third-party icon imports, act as a professional legal-risk reviewer for copyright, licensing, and trademark issues.
- Always check the relevant upstream license, trademark disclaimer, attribution requirements, redistribution terms, and usage guidance against authoritative sources before finalizing the change.
- Clearly distinguish format compatibility from affiliation, sponsorship, endorsement, hosting, bundling, or redistribution. Do not describe a community pack as official unless its provider explicitly does so.
- Prefer links to an upstream project or its documentation over bundling assets or linking directly to third-party downloadable archives. Never imply that OTP Harbor grants rights to third-party assets.
- Ensure user-facing wording states that third-party assets remain subject to their own licenses, trademark rights, and usage terms, and that users are responsible for compliant use.
- Flag unresolved or jurisdiction-specific legal risk for qualified legal counsel; professional-grade issue spotting by an agent is not a substitute for legal advice from a licensed lawyer.

### Icon-pack integration direction

The separate `OtpHarbor.IconPackBuilder` owns acquisition and provider-specific
parsing for Aegis Icons, Simple Icons, and Dashboard Icons. Its current product
specification is `E:\Repos\otp-harbor-icon-pack-builder\PROMPT.md`; its README may
lag behind that specification and must not override it.

OTP Harbor should import one provider-independent `.otphicons` file produced by
that builder. The application must remain offline/local-first for icon resolution
and should consume the pack's canonical brand IDs, issuer aliases, selected SVGs,
background colors, and provenance rather than independently downloading or parsing
the three upstream provider formats. Automatic matching uses the mandatory TOTP
issuer; the optional account name is not an automatic icon-matching input.

### Testing rules

- New behavior should come with tests.
- Security fixes must come with regression tests.
- Prefer targeted, deterministic tests near the changed workflow.
- Avoid tests that only mirror implementation details with no behavioral value.
- Keep validation rules consistent between desktop and Android by default. Put shared
  policy in a common non-UI layer and cover both presentations with matching behavioral
  tests. Diverge only when a platform constraint or workflow makes the shared rule
  inappropriate, and document the reason in the change.

## Independent engineering judgment and validation strategy

- Act as an independent senior/principal software engineer and technical consultant, not merely an executor. Challenge flawed assumptions, unnecessary complexity, security risks, architectural weaknesses, inefficient workflows and maintainability issues. Explain the recommended alternative and its trade-offs before proceeding; respect the user's final informed decision within the authorization boundaries.
- Prefer established, supported tools and the simplest reliable architecture over custom infrastructure. Use realistic estimates and distinguish verified facts from assumptions, implementation from validation, and accepted execution requests from completed results.
- Prefer GitHub Actions for automated CI validation (builds, unit/integration tests, headless UI tests, platform matrices and packaging checks) whenever the repository already provides suitable workflows. Use existing workflows on the relevant branch or pull request; verify the exact revision, required job outcomes and logs. Do not create release tags, publish artifacts or merge merely to trigger validation.
- If workflow dispatch is not available through the connected tools, report the limitation and give the user the shortest supported way to start CI. Do not silently substitute a less appropriate transport or bypass restrictions.

## Architectural Intent By Layer

### `OtpHarbor.Core`

Owns:

- domain concepts
- contracts/interfaces
- security abstractions
- cross-layer primitives and error codes

Should not own:

- desktop UI concerns
- filesystem details
- concrete infrastructure wiring

### `OtpHarbor.Infrastructure`

Owns:

- implementations behind core contracts
- security orchestration
- logging/redaction behavior
- settings/export/account services

Should not become:

- a second UI layer
- a dumping ground for unrelated helpers

### `OtpHarbor.DAL`

Owns:

- persistence mechanics
- local file handling
- low-level storage mapping

Should not own:

- product policy
- authorization decisions
- UI messaging

### `OtpHarbor.UI.Avalonia.Desktop`

Owns:

- Avalonia views
- view models
- commands
- app startup
- orchestration between services and user interaction

Should not own:

- raw crypto policy
- persistence internals
- secret-handling shortcuts for binding convenience

## What Good Changes Look Like

Good contributions usually have these properties:

- they improve one workflow clearly
- they keep dependencies explicit
- they reduce ambiguity around failures
- they preserve or improve testability
- they do not leak security details into presentation logic
- they leave logging safer, not noisier
- they fit the current release/update model instead of bypassing it

Examples:

- tightening authorization around export/import
- improving startup reliability without weakening diagnostics
- adding regression coverage for lock/unlock edge cases
- improving QR scanning robustness and test seams
- hardening logging redaction
- clarifying release automation and appcast generation

## What To Avoid

- "quick fixes" in code-behind that bypass view-model or service boundaries
- hidden static state when DI would be cleaner
- catch-and-ignore error handling
- adding dependencies without clear need
- generic abstractions with no current payoff
- premature cloud/backend assumptions in a local-first app
- weakening update verification, signing, or release metadata handling
- storing secret-bearing values in immutable strings longer than necessary when a safer pattern exists

## Repo-Specific Workflows

Start operational work with the [operations runbook](RUNBOOK.md) and the applicable
platform and distribution runbooks. Use existing commands and protected workflows.
A procedure does not grant authorization. Keep procedures current when operations
change. Refresh the [PowerShell catalog](docs/POWERSHELL_SCRIPTS.md) when commands
or parameters change. Place scripts by the target platform and responsibility.
For example, Windows-hosted Ubuntu VM commands belong under Linux testing. Use
lowercase kebab-case for new script directories and PowerShell Verb-Noun names.
Report completed checks and unverified environments separately.


### Restore

```powershell
dotnet restore OtpHarbor.sln --configfile NuGet.config
```

### Build

```powershell
dotnet build OtpHarbor.sln -c Debug
```

### Run tests

Full:

```powershell
dotnet test OtpHarbor.sln -c Debug
```

Fast PR-like subset:

```powershell
dotnet test OtpHarbor.sln -c Release --no-build --filter "FullyQualifiedName!~Integration&FullyQualifiedName!~IdleMonitoringBackgroundServiceTests&FullyQualifiedName!~UserActivityServiceTests"
```

### Run locally

```powershell
dotnet run --project .\src\ui\OtpHarbor.UI.Avalonia.Desktop\OtpHarbor.UI.Avalonia.Desktop.csproj
```

### Debug auto-update locally

Use the scripts under `build/scripts/release` and the guidance in
[`docs/security/AUTO_UPDATE.md`](docs/security/AUTO_UPDATE.md).

Relevant helpers include:

- `build/scripts/release/netsparkle/Generate-AvaloniaAppcast.ps1`
- `build/scripts/release/netsparkle/Test-AvaloniaAppcast.ps1`
- `build/scripts/release/Set-PackageUpdatePolicy.ps1`

## CI / Release Reality

The repo already treats release engineering seriously. Match that standard.

### Delivery principles

- Code, tests, packaging, security, release infrastructure, and recovery are shared product responsibilities. Treat broken integration as actionable engineering feedback and fix it promptly; never bypass gates to restore a green badge.
- Keep `master` releasable. Prefer small, independently reviewable changes and short-lived branches integrated frequently. `release/1.x` is retained as a historical archive by owner decision; do not publish from it or change its history. Do not rename `master`.
- Validate pull requests automatically with focused, actionable checks. Execute comprehensive shared and selected-platform validation before production promotion; platform selection never exempts shared security requirements.
- Separate candidate preparation from production promotion. Resolve independent desktop/Android versions against one immutable source commit, build version-specific outputs once, and promote the same verified artifacts. Rerun required tests and integrity checks even when compilation outputs are reused.
- Continuous delivery is the default: publication is on demand and requires protected authorization. Automatic promotion is optional, disabled by default, and requires trusted repository policy; workflow inputs cannot grant production permission.
- Release retries must retain the original source, versions, candidate identity, and artifact hashes. Reject conflicts and unexpected mandatory-job skips; never move production tags or silently replace published assets. Keep immutable preparation evidence separate from mutable channel status and report partial publication explicitly.
- Treat Store upload, certification, and public availability as separate states. Reconcile external publication before updating public versions, and recover individual failed channels without rebuilding successful releases or automating destructive rollback.
- Extend existing scripts and workflows before adding infrastructure. Reduce redundant compilation, queue time, and handoffs without weakening signing, regression coverage, or recovery evidence.
- Record decisions and meaningful trade-offs. Use delivery evidence and blameless incident analysis to improve the system, never as individual productivity scores. Preserve local-first privacy; operational measurements use GitHub and release evidence, not application telemetry.

### Current CI expectations

GitHub Actions builds/tests on protected-branch push and PR. `release.yml` is the
sole supported production entry; CI and diagnostic Store validation never publish.
Keep signing rehearsal manual and isolated. Recovery reuses original candidate identity.
Historical workflow definitions require credential migration; source cleanup does not revoke their access.

Observed workflow expectations:

- restore from `NuGet.config`
- build in `Release`
- PR test runs are filtered for speed
- push/tag runs execute the fuller test set
- desktop/mobile/all orchestration runs shared gates and packages only selected production targets; pushing a tag does not authorize publication
- appcast generation/signing is integrated when secrets are configured

### Release tag format

The workflow expects independent stable release tags:

```text
v<major>.<minor>.<patch>
android-v<major>.<minor>.<patch>
```

The orchestrator creates desktop tags for Linux/source assets and the Partner Center MSIX input.
It creates independent Android tags for the signed APK and Android integrity metadata. Historical RC tags remain immutable,
but new v2 releases are stable-only. Do not change release versioning casually; it affects package
identity, published assets, and update metadata.

### Auto-update

Auto-update is a product feature, not an ops detail.

Guardrails:

- do not weaken signature validation
- do not hardcode private material into repo files
- preserve compatibility between published binaries and appcast metadata
- verify version fields when changing publish flow

## Startup, Logging, and Diagnostics

Startup is performance- and reliability-sensitive. The current app already records startup stages and uses early logging.

When touching startup code:

- preserve single-instance behavior
- preserve splash/startup sequencing unless intentionally redesigning it
- avoid blocking the UI thread unnecessarily
- preserve or improve startup diagnostics
- treat logging redaction as mandatory

Key files:

- [`src/ui/OtpHarbor.UI.Avalonia.Desktop/Program.cs`](src/ui/OtpHarbor.UI.Avalonia.Desktop/Program.cs)
- [`src/ui/OtpHarbor.UI.Avalonia.Desktop/Startup/AvaloniaCompositionRoot.cs`](src/ui/OtpHarbor.UI.Avalonia.Desktop/Startup/AvaloniaCompositionRoot.cs)
- [`src/shared/OtpHarbor.Infrastructure/Logging/LoggingConfigurator.cs`](src/shared/OtpHarbor.Infrastructure/Logging/LoggingConfigurator.cs)
- [`src/shared/OtpHarbor.Infrastructure/Logging/SensitiveTextRedactor.cs`](src/shared/OtpHarbor.Infrastructure/Logging/SensitiveTextRedactor.cs)

## Security Review Triggers

Treat the following as mandatory review triggers:

- password setup/unlock flow changes
- Argon2id parameter changes
- DPAPI handling changes
- vault/encryption/storage format changes
- import/export schema or cryptographic wrapper changes
- update signing/appcast validation changes
- logging/redaction changes
- Windows Hello integration changes
- backup/restore behavior changes

When making these changes, document:

- threat impact
- data-flow impact
- compatibility or migration impact
- test evidence

## Guidance For AI Agents

### Default posture

- Read the feature code, contracts, DI registrations, tests, and applicable security
  documentation before editing.
- Explain a better approach when the requested one has architectural, performance,
  maintainability, security, or platform drawbacks.
- Prefer small, reversible changes. Follow nearby naming and organization, extend existing
  workflows, keep comments useful, and avoid speculative refactors.
- Preserve security boundaries and apply the architecture, localization, and testing rules
  above. Use concise progress and final updates, with detail when a risk or the request calls
  for it.

### Multi-task execution and requirement retention

For multiple independent changes or acceptance criteria, capture all tasks and meaningful
sub-requirements in a numbered checklist (`T1`, `T2` , …) before coding. Include requested
behavior, edge cases, platform scope, localization, tests, documentation, and existing behavior
to preserve. Give each task observable acceptance criteria and dependencies. Share a short plan
before significant edits and state consequential assumptions or blockers. Keep IDs stable across
edits, discoveries, and context compaction.

For small batches, keep the checklist in the working plan and updates. For larger batches
(typically three or more independent tasks), long-running work, or work likely to span contexts
or sessions, use a unique `.codex/tasks/<descriptive-task-name>.md` ledger. Never overwrite
another ledger or include secrets. Record acceptance criteria, evidence, and one of `TODO` ,
`IN_PROGRESS` , `DONE` , `BLOCKED` , or `UNVERIFIED` for each task. Update the ledger after
progress or requirement changes. Stage or commit it only when requested. After compaction or
resumption, reload the applicable `AGENTS.md` , the ledger if present, and current Git status
and diff. Reconcile what is complete against the evidence.

Work in dependency order. Update status after each task and group verification when efficient.
Mark a task `DONE` only with evidence for its acceptance criteria. Compilation alone does not
establish UI, business, localization, or regression behavior. Mark manual checks `UNVERIFIED`
when unavailable and explain concrete blockers while continuing independent work. Preserve every
requirement. Ask about significant scope changes before substituting a workaround. Before
reporting completion, inspect the Git diff for unintended changes and reconcile every original
task ID as `DONE` , `BLOCKED` , or `UNVERIFIED` , with evidence and outstanding work.

### Codex Efficiency and Repository Navigation

#### Investigation and review

Use the repository map to locate the likely project. Search exact symbols, control names,
bindings, errors, or test names with scoped `rg` calls. Combine related searches and read
bounded file slices. Locate implementation and directly related tests first, then inspect
dependencies as needed. Expand scope only when a targeted search leaves a concrete question
unresolved.

Reuse locations and evidence from earlier commands. Avoid repeating searches, reads, builds, or
tests against unchanged inputs without a verification reason. Stop investigating when the
implementation, dependencies, and tests are understood. After editing, use `git status --short`
, `git diff --stat` , and `git diff -- <file>` to review changes. Reread affected code where the
diff leaves relevant context unclear.

For Avalonia UI behavior, start at the view, then read code-behind for input, interaction, or
focus, the view model or presentation code, shared UI code if relevant, and headless tests.
Prioritize the desktop projects and matching tests for desktop-only behavior. For documentation,
start with exact terms in the relevant docs. Inspect implementation when a claim depends on it.

#### Build efficiency

Scripts that build before release, publishing, installation, running, or testing must reuse a
successful build when source, configuration, toolchain, arguments, and verified outputs match.
Use the shared helpers under `build/scripts/common` , keep explicit force and clean options, and
invalidate reuse when an output is missing or changed or a build fails. Reuse compilation and
publish outputs only. Always run requested tests, signature and package validation,
installation, and startup checks. Keep secrets out of cache metadata and preserve clean release
staging and authorization boundaries.

Build the narrowest applicable project first. Build the solution for shared API or reference
changes, package or configuration changes affecting multiple projects, release-level
verification, or when narrower builds are insufficient. Repeat a successful build only when
relevant inputs change.

#### Test efficiency

Run the smallest scope that meaningfully verifies the change, such as a test class or the
affected headless suite. Expand coverage when shared behavior or project boundaries change,
related tests fail, or final verification requires it. Repeat passing tests only when relevant
changes can affect the result. Take enough time to verify security, persistence, encryption,
locale, and platform effects, including applicable build and test checks. Report anything that
remains unverified.

## Suggested Near-Term Aspirations

These are consistent with the current repo direction and should guide future decisions:

- make the app a high-trust personal authenticator for Windows
- continue tightening secret-handling and redaction discipline
- deepen regression coverage around authorization, update, and import/export flows
- improve recovery and migration confidence without sacrificing local-first design
- keep release automation reproducible and auditable
- keep the UX polished while preserving explicit security boundaries

## Source Documents Worth Reading First

- [`readme.md`](readme.md)
- [`CONTRIBUTING.md`](CONTRIBUTING.md)
- [`docs/README.md`](docs/README.md)
- [`docs/security/THREAT_MODEL.md`](docs/security/THREAT_MODEL.md)
- [`docs/security/SECURITY_VERIFICATION.md`](docs/security/SECURITY_VERIFICATION.md)
- [`docs/security/PENTEST_PLAN.md`](docs/security/PENTEST_PLAN.md)
- [`docs/security/AUTO_UPDATE.md`](docs/security/AUTO_UPDATE.md)
- [`docs/security/BRANCH_PROTECTION.md`](docs/security/BRANCH_PROTECTION.md)

## Bottom Line

Contribute as if this repository is trying to become a trustworthy desktop security product, because that is what the codebase already signals.

Optimize for:

- trust
- correctness
- maintainability
- safe iteration
- release confidence

Do not optimize for:

- shortcuts
- hidden magic
- superficial velocity
- convenience that weakens security posture
