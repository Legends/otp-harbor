# Documentation

[Operations runbook](../RUNBOOK.md)

This index lists maintained documentation. Git history preserves completed migration plans and superseded implementation notes; they are intentionally not retained as parallel sources of truth.

## User documentation

- [Product agenda](PRODUCT_AGENDA.md)
- [Recovery guide](RECOVERY.md)
- [Diagnostic logging and level behavior](LOGGING.md)
- [Public Android user guide](https://legends.github.io/otp-harbor/android/guide/)

## Development and contribution

- [Developer guide](DEVELOPMENT.md)
- [Engineering quality gate](engineering/QUALITY_GATE.md)
- [UI design and verification](engineering/UI-DESIGN-SYSTEM.md)
- [PowerShell script catalog by platform](POWERSHELL_SCRIPTS.md)
- [OTP Harbor testing and release runbook](testing/TEST_AND_RELEASE_RUNBOOK.md)
- [Contribution guide](../CONTRIBUTING.md)
- [Desktop test commands](testing/DESKTOP_APP_TEST_COMMANDS.md)
- [Executable Store v2-to-v3 upgrade test kit](testing/STORE_V2_V3_UPGRADE.md)
- [Android development preview](android/FOUNDATION.md)
- [F-Droid readiness](android/FDROID_READINESS.md)
- [F-Droid dependency audit](android/FDROID_DEPENDENCY_AUDIT.md)
- [F-Droid signing and update channels](android/FDROID_SIGNING_AND_UPDATES.md)
- [Microsoft Store release](../platforms/windows/distribution/microsoft-store/RUNBOOK.md)
- [Release commands for Windows, Linux, and Android](release/CONTINUOUS_DELIVERY.md#release-commands)
- [GitHub Actions workflows and inputs](GITHUB_ACTIONS_WORKFLOWS.md)
- [Continuous delivery, unified release and recovery](release/CONTINUOUS_DELIVERY.md)
- [Delivery implementation evidence and remaining prerequisites](release/DELIVERY_IMPLEMENTATION_REPORT.md)
- [Android release and signing](release/ANDROID.md)
- [Automatic README release updates](release/README_RELEASES.md)
- [Website indexing](release/WEBSITE_INDEXING.md)
- [Community platform testing](testing/COMMUNITY_PLATFORM_TESTING.md)

## Architecture

- [Repository directory ownership](architecture/REPOSITORY_LAYOUT.md)
- [Common localization and translation ownership](architecture/COMMON_LOCALIZATION.md)
- [Cross-platform source duplication audit](architecture/DUPLICATION_AUDIT.md)
- [Application code reuse review and priorities](architecture/CODE_REUSE_REVIEW.md)
- [Native Avalonia decision](architecture/ADR-0001-native-avalonia-migration.md)
- [Desktop distribution policy](architecture/AVALONIA_DESKTOP_DISTRIBUTION.md)
- [Platform application paths](architecture/PLATFORM_APPLICATION_PATHS.md)
- [Platform session and lifecycle events](architecture/PLATFORM_SESSION_AND_LIFECYCLE_EVENTS.md)
- [Single instance and activation](architecture/SINGLE_INSTANCE_AND_ACTIVATION.md)
- [UI interaction boundaries](architecture/UI_INTERACTION_BOUNDARIES.md)
- [UI scheduling and lifetime](architecture/UI_SCHEDULING_AND_LIFETIME.md)
- [Notification policy](architecture/AVALONIA_NOTIFICATIONS.md)
- [Platform adapters](architecture/M6_PLATFORM_ADAPTERS.md)
- [Release integrity](architecture/M7_RELEASE_INTEGRITY.md)
- [Hardening audit](architecture/M8_HARDENING_AUDIT.md)

## Security and release operations

- [Threat model](security/THREAT_MODEL.md)
- [Security verification](security/SECURITY_VERIFICATION.md)
- [Historical Gitleaks remediation and owner actions](security/HISTORICAL_GITLEAKS_REMEDIATION.md)
- [Authorization envelope v2](security/AUTHORIZATION_ENVELOPE_V2.md)
- [Clipboard security](security/CLIPBOARD_SECURITY.md)
- [Platform file security](security/PLATFORM_FILE_SECURITY.md)
- [OTP Harbor icon pack import contract](security/ICON_PACK_IMPORT_CONTRACT.md)
- [Automatic updates](security/AUTO_UPDATE.md)
- [Branch protection](security/BRANCH_PROTECTION.md)
- [Signing-key rotation](security/SIGNING_KEY_ROTATION.md)
- [SignPath onboarding](security/SIGNPATH_FOUNDATION_ONBOARDING.md)
- [Penetration-test plan](security/PENTEST_PLAN.md)
- [OWASP desktop checklist](security/OWASP_DESKTOP_CHECKLIST.md)
- [Legacy DPAPI format reference](security/LEGACY_DPAPI_SETTINGS_FORMAT.md)

Acceptance-record templates are under [`architecture/evidence`](architecture/evidence).
Use [`architecture/M6_PHYSICAL_ACCEPTANCE.md`](architecture/M6_PHYSICAL_ACCEPTANCE.md) for target-host checks and [`architecture/evidence/FINAL_RELEASE_ACCEPTANCE_TEMPLATE.md`](architecture/evidence/FINAL_RELEASE_ACCEPTANCE_TEMPLATE.md) for a release decision.

Workflow architecture and the proposed administration contract: [workflow rationalization](release/WORKFLOW_RATIONALIZATION.md).
