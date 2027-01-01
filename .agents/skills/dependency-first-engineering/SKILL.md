---
name: dependency-first-engineering
description: Compare build and adoption options before designing or implementing substantial OTP Harbor functionality, including platform integrations, pairing, synchronization, authentication, cryptography, networking, secure storage, and shared tooling.
---

# Dependency-first engineering

Choose the smallest maintainable solution that meets the requirements. Apply this review across application code, platform adapters, tooling, and delivery workflows. A change to a trust boundary, persistent format, shared contract, or runtime dependency can be substantial even when the code is short.

## Investigate before designing

1. Define observable outcomes, supported targets, distribution channels, compatibility constraints, and failure cases. Identify the responsibilities that an existing component could cover independently.
2. Trace the repository's implementations, callers, tests, and extension points. Check the [project boundaries](../../../docs/DEVELOPMENT.md#solutions-and-project-boundaries), [SDK pin](../../../global.json), [central package versions](../../../Directory.Packages.props), project references, and lockfiles.
3. Check the standard library and framework, established protocols and open standards, then native APIs. Compare mature open-source libraries and other established components. Prefer free, stable, supported solutions. Treat the order as a guide and explain any trade-off that changes the choice.
4. Verify the exact package, version, API, license, and supported targets against current official documentation, source repositories, registries, release notes, specifications, and security advisories. Cite the evidence behind material claims. Distinguish upstream support from results measured in OTP Harbor.

## Compare credible options

| Criterion | Evidence to examine |
| --- | --- |
| Coverage | Required behavior, failure handling, interoperability, extension points, integration with existing contracts, and gaps that need application code. |
| Reliability | Stable releases, production use, documentation, tests, CI, compatibility history, and known limitations. |
| Maintenance | Meaningful fixes, issue handling, maintainer concentration, framework support, upgrade effort, and replacement costs. Judge mature software by its support record and outstanding issues as well as release cadence. |
| Security | Advisories, disclosure policy, secure defaults, sensitive data flows, transitive packages, native binaries, and supply-chain provenance. |
| License and cost | Check [GPL-3.0-only compatibility](../../../LICENSING.md), redistribution rights, notices, and source obligations for each channel. Account for usage limits, subscriptions, service costs, and required accounts. |
| Platform fit | Verify applicable Windows, Linux, Android, and macOS targets, runtime dependencies, permissions, sandboxing, trimming, AOT, and packaging. Check Microsoft Store, Flatpak, and F-Droid constraints where relevant. Identify proprietary services and distinguish planned targets from supported ones. |
| Footprint | Compare startup, CPU, memory, battery, network use, package size, and dependency graph size using measurements or documented results. |

For authentication, authorization, pairing, cryptography, key management, networking, synchronization, storage, backup, recovery, and sensitive data processing, start with the [threat model](../../../docs/security/THREAT_MODEL.md). Trace trust boundaries, failure and recovery paths, and security properties each candidate actually provides. Use established, reviewed protocols and cryptographic implementations. Never implement custom cryptographic primitives or invent a security protocol when an established one meets the requirements.

For device sync, compare DNS-SD with native discovery APIs. Review existing pairing protocols, OTP Harbor's QR support, platform key stores, and authenticated TLS. Compare established sync engines with version vectors and other conflict resolution strategies. Check whether each candidate supports offline operation and the required distribution channels without a mandatory cloud account or Google Play Services. Treat these examples as research leads that require evaluation.

## Recommend a decision

Before implementation, give the user a concise assessment proportional to the risk. Cover the requirements, existing capabilities, framework and native options, credible external candidates, and the evidence for choosing or rejecting each. Estimate integration and ongoing maintenance effort. Include security, licensing, platform, migration, and operational risks, a validation plan, and any unverified assumptions. State when research was unavailable.

Choose the outcome that fits the evidence.

- **REUSE** an existing repository implementation.
- **NATIVE** use the standard library, framework, or operating system.
- **ADOPT** a maintained external component that covers the requirement.
- **HYBRID** combine established components with minimal application-specific logic.
- **BUILD** implement a documented gap or a small operation whose dependency cost outweighs its benefit. Justify ownership of a full subsystem separately.
- **DEFER** when material evidence is missing or the risk is unacceptable. Identify the check that would resolve the decision.

For significant architectural decisions, record the context, alternatives, decision, consequences, and evidence using the [existing ADR convention](../../../docs/architecture/ADR-0001-native-avalonia-migration.md).

## Implement and verify

- Obtain approval before adding a high-impact dependency, making a material architectural change, accepting new licensing obligations, or requiring an external service, account, subscription, or prerelease package.
- Keep application policy within existing boundaries. Limit direct and transitive dependencies. Use the repository's [NuGet sources](../../../NuGet.config), central versions, and reviewed lockfiles for package changes.
- When fit is uncertain, test the specific risk with a focused proof of concept. Add deterministic tests for behavior and failure paths. Run the relevant builds, locked restores, packaging, installation, and deployment checks on affected targets.
- Use [engineering review](../engineering-review/SKILL.md) and, for sensitive changes, [security review](../security-review/SKILL.md). Report observed results, unresolved risks, and untested platforms. A successful prototype establishes only the behavior it exercised.
