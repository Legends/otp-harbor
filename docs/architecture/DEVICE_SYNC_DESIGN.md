# OTP Harbor local device sync

**Accepted for implementation · 2027-01-01 · [ADR-0002](ADR-0002-local-device-sync.md)**

The owner authorized implementation after design review. The starting revision
was `76048e0ac94b0ac53d4df7a4588ddee65aaab8ea` with local experiments carried
forward. The design describes intended behavior. The implementation and test
evidence below identify the checks completed and the platforms still pending.

## Decision and scope

Offer **Settings → Sync** on one desktop and one Android installation. Both
users initiate each session with unlocked vaults on the same LAN. Enrollment
uses a QR code and matching-code approval on both screens. Later sessions use
the saved identity, automatic discovery and optional manual addressing. The
desktop preselects a private LAN address. It places tunnels and PPP last,
prioritizes active interfaces with an IPv4 gateway, and prefers Ethernet
and Wi-Fi when candidates otherwise rank equally. If multiple addresses are
available, the desktop can override its selection under **Advanced options**.
The desktop offers **Get ready to sync** and Android offers **Sync now**.
Either user can stop or forget the pairing. No account, service, cloud storage,
internet access, background listener or scheduled work is required.

Keep standalone vaults on TVL2. Reading settings, upgrading the app or declining
pairing leaves the vault unchanged. Check the app’s existing sensitive-operation
authorization before enrollment, exchange and revocation, including when app lock
is disabled. Keep automatic backups, imports, password changes and platform
unlock available. After enrollment, local edits continue offline.

Use opaque installation and pair identifiers, versioned messages, a role-neutral
record model and per-installation counters. Limit the first release to one peer
and two counter slots. A future release can add replicas through a new schema
and membership protocol. Mobile and desktop host adapters provide discovery,
identity storage and lifecycle events. Defer iOS, macOS integration and
multi-device membership. An unavailable platform retains the standalone workflow.

## What is known

| Evidence | Status and limits |
| --- | --- |
| Repository baseline | The implementation branch starts at `76048e0ac94b0ac53d4df7a4588ddee65aaab8ea`. The current shared writer stages encrypted bytes, verifies them and replaces the file. TVL2 links encrypted account and profile sections by revision. TVLT has an existing authenticated migration. The rotating backup copies vault bytes. The automatic backup adds the portable password wrapper. |
| Local experiments | The separate prototype tested QR pairing and reconnect on a physical Android phone with synthetic records. Its bearer credential is unsuitable for production. A later uncommitted experiment exercised mutual TLS, CNG and Android Keystore on a Windows host and a Debug Android emulator, with synthetic records. It observed discovery, a manual fallback, bidirectional changes and revocation. Discovery also timed out in a later run. |
| Limits | The Windows endpoint in the emulator exercise was a harness using the shared service. Headless views exercise desktop settings and Android layouts. These results do not establish native desktop UI acceptance, production signing, key-store behavior on physical phones, recovery after power loss, or compatibility across distributions. |
| Review findings | The experimental writer used a rotating copy for enrollment. The proposed migration needs the matching portable password wrapper and a verified recovery rehearsal. The experiment also used two positional counters, accepted restored edits as ordinary changes and had no independent rollback witness. These are design gaps, not production guarantees. |

Repository references include the [vault codec](../../src/shared/OtpHarbor.Infrastructure/Security/VaultService.cs),
[account writer](../../src/shared/OtpHarbor.DAL/Services/AccountDAL.cs),
[backup snapshot service](../../src/shared/OtpHarbor.Infrastructure/Services/AutomaticBackupSnapshotService.cs),
[import review](../../src/shared/OtpHarbor.Infrastructure/Services/AccountImportService.cs),
[authorization](../../src/shared/OtpHarbor.Infrastructure/Security/PortableAuthorizationService.SensitiveOperations.cs)
and [threat model](../security/THREAT_MODEL.md).

The last experimental Windows Release run recorded 3,005 main and 61 Unix
passes, with 12 environment-dependent skips. The headless suite passed 702
tests and had one password-editor timing failure. The affected test and Sync
panel checks passed in a nine-test rerun. The Android Debug APK was verified
and launched before the final pairing-status correction. A later manual
conflict exercise stopped before the Android edit. Those results are separate
from acceptance of this proposal.

## Dependency evaluation

**Recommendation — reuse and integrate.** Use the existing .NET 10 SDK
(10.0.405), native DNS-SD, a mutually authenticated TLS channel, existing QR
and vault services, and a small shared merge policy. No package addition is
proposed. The application-specific work is the mapping between OTP records,
review decisions, deletion markers and one conditional vault replacement.

| Candidate | Evidence and decision |
| --- | --- |
| .NET SslStream and native key storage | Use the supported runtime and platform stores. TLS supplies confidentiality, integrity and certificate proof of possession. Verify both peer keys and require mutual authentication explicitly. A server asking for a client certificate can still accept a connection without one. Disable resumption and early data. The existing runtime has a maintained advisory stream and needs regular servicing. No new runtime or license. [TLS 1.3](https://www.rfc-editor.org/rfc/rfc8446) · [Client certificate semantics](https://learn.microsoft.com/en-us/dotnet/api/system.net.security.sslserverauthenticationoptions.clientcertificaterequired?view=net-10.0) · [Runtime advisories](https://github.com/dotnet/runtime/security/advisories) |
| QR and DNS-SD | Reuse QRCoder 1.6.0 and ZXing.Net 0.16.11 already pinned in the app. DNS-SD is an address hint. Windows DNS-SD and Android NSD avoid a new multicast library and its dependencies. Use bounded discovery and a manual fallback with identical authentication. [QRCoder](https://www.nuget.org/packages/QRCoder/1.6.0) · [ZXing.Net](https://www.nuget.org/packages/ZXing.Net/0.16.11) · [DNS-SD](https://www.rfc-editor.org/rfc/rfc6763) |
| Password-based pairing | SPAKE2+ is standardized for a password-based exchange. The QR already carries a high-entropy invitation and a public-key pin. A typed low-entropy code would introduce a separate authentication path. Keep the matching code as a human check of the QR-authenticated session. [RFC 9383](https://www.rfc-editor.org/rfc/rfc9383) |
| LocalSend | The Apache-2.0 app has a maintained release stream and cross-platform transfer support. Its REST protocol does not provide OTP history or vault transactions. Published advisories cover unauthenticated discovery, peer identity and request bounds. Avoid adopting its service, UI and transport stack. [Protocol](https://github.com/localsend/protocol) · [Releases](https://github.com/localsend/localsend/releases) · [Advisories](https://github.com/localsend/localsend/security/advisories) |
| Syncthing | MPL-2.0, active release stream, published GUI and relay advisories. Its file-level replication would expose competing encrypted vault generations with different keys. Bundling a separate engine would add service lifecycle, native packaging and update obligations. [File conflicts](https://docs.syncthing.net/users/syncing.html) · [Releases](https://github.com/syncthing/syncthing/releases) · [Advisories](https://github.com/syncthing/syncthing/security/advisories) |
| Automerge | MIT, active 3.x releases. The reviewed advisory page listed no published advisories. Its document history and automatic convergence would still require explicit OTP conflict policy and careful removal of historical secrets. Native or WebAssembly integration adds a second runtime boundary. [Releases](https://github.com/automerge/automerge/releases) · [License](https://github.com/automerge/automerge/blob/main/LICENSE) · [Advisories](https://github.com/automerge/automerge/security/advisories) |
| SQLite | Public-domain core with maintained release and security records. A single database can provide atomic transactions. A separate sync database would split the commit. Moving the whole vault would require encrypted database integration, new recovery and migration work, and native package review. [Atomic commit](https://www.sqlite.org/atomiccommit.html) · [License](https://www.sqlite.org/copyright.html) · [Security](https://www.sqlite.org/cves.html) |

The evaluation uses upstream release, license and advisory pages and the
repository’s [pinned packages](../../Directory.Packages.props). No candidate
was imported. Advisory lists are incomplete evidence. Before adoption, verify
the exact version, dependency graph, GPL-3.0-only redistribution obligations,
native assets, trimming, package channels and security history. Measure memory,
startup and installed size on representative devices. No footprint measurements
for alternative libraries are available.

## Trust boundaries and threat model

| Boundary | Required control and residual risk |
| --- | --- |
| Local user and vault | Pairing requires both code approvals and successful password recovery verification on each device. Revocation requires fresh local authentication. During routine sync, either user may start the exchange while both apps are unlocked. Saved pairing authorizes the other app to receive that request. Each app must still approve proposed vault changes. Recheck the unlocked session at snapshot, transfer, review and commit. Cancel on lock, Android backgrounding, review exit or timeout. Once replacement starts, complete verification or recovery before reporting the outcome. |
| QR and LAN | Treat addresses, discovery responses, QR payloads and every message as untrusted. Bind the invitation to a fresh pair and the full desktop public-key pin. Accept one connection, expire the offer after two minutes and consume it once. A stolen QR can race the intended phone. Both users must compare the displayed code and explicitly approve. |
| Authenticated peer | A paired device can read synchronized seeds and propose changes. A compromised peer can misuse that authority. Show additions, removals and changed settings before applying, including destructive changes. Enforce size and schema limits, reject unknown identities and deny unsolicited traffic. |
| Platform key storage | Generate a distinct signing identity per pair. Prefer non-exportable native keys. The Android experiment wrapped a software signing key with Keystore AES and exposed the decrypted key to process memory. Prefer native signing. A wrapped-key fallback requires explicit security review. Never copy device keys into vaults, backups or transfers. |
| Local files and backup media | Authenticated encryption detects modifications and mixed sections. A valid older copy can still authenticate. Keep independent device-local evidence of the active pair and last accepted generation. Missing or divergent evidence blocks sync and requires review. It cannot provide universal rollback protection against a local attacker who can restore all state. |
| Diagnostics and display | Only bounded status codes, operation names and exception types may enter logs. Avoid recording addresses, account identities, QR content, codes, credentials or plaintext payloads. Clear temporary buffers and remove the QR on approval, cancellation or expiry. Retain the existing screenshot and clipboard policies. |

Pairing and sync diagnostics record the device role, operation stage, outcome,
and optional exception type in the local app log. On Android, the same
allowlisted events and the QR scan and TLS transport stages are available with
`adb logcat -d -s OtpHarborSync` on an authorized test device.

No password, key wrapper, vault key, private key or recovery file crosses the
network. Exchange only the current account state, revisions and deletion
markers inside authenticated TLS. A revoked device may retain previously
received seeds. Explain that revocation stops future access and that a lost
device may require replacing affected credentials at their issuers.

## Pairing and session sequence

Use standard TLS client and server authentication. The desktop identity is
authenticated against the scanned pin. During enrollment only, hold the
presented client public key as a candidate. The invitation and both approvals
authorize saving it. The matching code is a short-lived display value tied to
the single authenticated connection. It grants no access by itself. A fresh
session requires a new handshake and the full pins on both sides.

```mermaid
sequenceDiagram
    actor D as Desktop user
    participant H as Desktop
    participant A as Android
    actor P as Android user
    D->>H: Authorize pairing and select LAN interface
    H->>H: Create candidate identity and expiring invitation
    H-->>P: Display QR with endpoint, pair ID, pin and invitation
    P->>A: Scan and authorize pairing
    A->>H: TLS with client certificate
    A->>A: Verify desktop pin and mutual authentication
    H->>H: Verify client proof and consume invitation
    H-->>A: Display matching code on both devices
    D->>H: Approve matching code
    P->>A: Approve matching code
    H<<->>A: Confirm both approvals in the same session
    H->>H: Verify recovery package and commit local enrollment
    A->>A: Verify recovery package and commit local enrollment
    H<<->>A: Confirm enrollment or report uncertain result
```

A rejected, expired or interrupted offer closes the connection and releases
uncommitted key material. If enrollment completes on only one side, report the
partial state and require explicit revocation and new pairing. No seed transfer
takes place during enrollment. A later sync is a separate user action.

While unlocked, the paired desktop listens on its LAN address and advertises
availability. Android in the foreground watches for a desktop sync request.
A manual desktop start advertises a request instead of availability. A manual
Android start can connect to either advertisement. Discovery only finds a
candidate endpoint. Each app verifies the saved peer over TLS before sending
the session intent. If both peers are waiting, end the exchange before sending
account records. The receiver re-reads its vault after authentication, and
opens the existing Sync review if the exchange proposes changes. Busy editors
and unrelated settings screens can decline the incoming review. Locking,
exiting or backgrounding Android ends reception. These listeners live in the
running app processes. The vault format and stored pairing identity are
unchanged. Update both apps to use receipt from the account screen.

## Repository boundaries

Keep revision, group and conflict rules in Core. Extend the existing DAL
transaction under the same semaphore for all account mutations, including
imports, QR changes, favorite and group edits, bulk deletion and re-encryption.
Infrastructure coordinates authorization, recovery, transport and backup
notifications. Platform adapters own operating-system access. Register them
in the existing desktop and Android composition roots. Share the review model
and localized strings across both settings surfaces. Never let a screen or
adapter grant trust or write account history directly.

## Vault schema and migration

Use the existing split authenticated writer. The proposed **TVL3** marker
selects a distinct authenticated domain for each section. The profile carries
an explicit schema version and a mandatory synchronization block. Reject an
unknown marker, unsupported version, missing section, duplicate field, invalid
bounds, inconsistent membership or mismatched revision before displaying or
writing data. A legacy writer must fail closed on TVL3, including bulk import,
re-encryption and recovery. No older binary may silently overwrite it.

| Location | Proposed contents |
| --- | --- |
| Header | Magic, bounded section lengths and nonces. Authenticate format and section identity through the existing AEAD implementation. |
| Account section | Current account IDs, issuer, name, seed, algorithm, digits, period and favorite, plus a shared random write revision. |
| Profile section | Matching write revision, group definitions and memberships, profile version and sync schema version 1. |
| Sync block | Pair ID, peer public-key pin, local role and pair-key reference, active or revoked state, pending key cleanup, generation, and per-record version vectors. Pair keys identify the installations for the life of the pair. Each deletion retains only its ID and vector. Use distinct account and group namespaces. |
| Local device store | Pair key and rollback evidence scoped to the installation. Keep only the last accepted generation and an optional pending generation. No account data, seed, conflict history or password. |
| In memory | Snapshot, review decisions and session state. Discard these on cancellation, lock or completion. Recompute from fresh snapshots after interruption. |

Bound transfer frames and recovery input to the existing backup limits.
The 10,000-record exchange limit includes accounts, group definitions and
tombstones. Reject peer counters above the exchange limit before storing them
to preserve headroom for local edits. Local writes continue when the merge limit is reached, and the Sync
screen offers retirement. Keep tombstones across re-pairing. Validate behavior
near the recovery and transfer limits before distribution.
Avoid automatic pruning until authenticated acknowledgements and recovery
semantics are proven. An old password-protected backup may still contain
earlier seeds under the existing retention policy.

### Migration and interrupted writes

1. Ship a reader and prove recovery first. Exercise the full recovery path on
   disposable TVLT, TVL2 and proposed TVL3 fixtures before enabling writes.
   Read TVLT through the existing conversion. Never upgrade on startup merely
   because sync is available.
2. On confirmed enrollment, authenticate the current vault and envelope.
   Stage a separate, private recovery package containing the matching
   encrypted vault and portable password wrapper. Strip platform
   unlock wrappers. Reopen, authenticate and compare the recovered accounts
   and groups with the source. Require an available master password and a
   verified copy before migration. Replace the single dedicated recovery slot
   only after verifying the newly staged copy. Failure leaves the vault intact.
   Open the copy through **Review pre-pairing backup** in Settings → Sync. The
   ordinary import workflow asks for the password from the saved generation
   and reviews account changes before committing.
3. Preserve existing IDs and normalized account values. Initialize the local
   counter to one for each existing record and the peer counter to zero.
   Sort by stable ID. A retry from the same input produces the same logical
   state with fresh encryption randomness. An empty vault starts with no records.
4. Under the existing writer semaphore, recheck authorization, the reviewed
   encrypted-file revision and the pairing generation. Stage, flush, harden and
   authenticate the complete candidate. Verify a bounded rollback copy and
   replace once on the same filesystem. Check the final bytes and decode again.
   Preserve the recovery copy if rollback or verification fails.
5. The platform witness is a guard only. Record a pending generation before
   replacement and finalize it after verification. A crash with a pending
   generation requires checking which authenticated file is present. If the
   outcome is ambiguous, keep local access where authentication succeeds and
   suspend sync. Never promote a staged file solely because it is newer.

The fault model includes failure before replacement, after replacement and
during rollback. The baseline writer attempts cleanup of its rollback path
in a finally block. Retaining a verified recovery copy after failed rollback
is a required correction before migration.

The writer currently uses file replacement and flushes file data. Power-loss
durability depends on filesystem and directory persistence. Exercise process
termination, disk exhaustion and platform-specific durability before claiming
crash consistency. [File replacement](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0)

### Recovery and downgrade

| Situation | Proposed behavior |
| --- | --- |
| Existing backup into a live vault | Authenticate the source independently. Preview selected accounts under the current vault revision. Preserve current peer status, counters and tombstones. An intentional replacement is a new local edit. Reject deleted IDs and require an explicit new-account action with a fresh ID for a deliberate recreation. A backup cannot authorize a peer. |
| Full restore, reset or lost device | Restore accounts into a fresh unpaired vault. Do not copy identity keys, unlock wrappers or active authorization. Retire the old pairing on the surviving device. Compare the recovered set with the surviving peer before accepting a new baseline. Missing history requires explicit review of every recovered-only record, including possible old deletions. |
| Corrupt vault or mismatched envelope | Preserve the original and available recovery copies. Require password authentication of a complete generation. Show which copy can be recovered and its date. Never silently replace the active vault or switch to an older generation. |
| Failed migration | Keep the prior authenticated vault and verified recovery package. On ambiguous replacement, suspend sync until the active generation and witness are reconciled. A failure to access the sync identity must not block ordinary unlock. |
| Downgrade | Older binaries cannot read TVL3. Use the current reader to export a password-protected account backup, or restore a verified pre-enrollment generation into a separate compatible installation. Review later changes first. Do not overwrite the only current copy. |
| Forget and re-pair | Revoke trust in the vault, stop sessions, retire the local identity and verify key deletion. Record pending cleanup if the OS store fails. Use new keys and pair ID on re-enrollment. Keep prior tombstones as suppression evidence until explicit recovery review. |

Keep existing manual exports account-only. Preserve v1 and v2 automatic backup
readers. The existing v2 split container reconstructs a TVL2 header. For TVL3
use the existing bounded whole-vault container if compatibility checks pass.
Test the full round trip with the password wrapper and a new installation.
Always treat imported history as evidence for recovery, never as active trust.

## Synchronization and conflict rules

```mermaid
sequenceDiagram
    actor D as Desktop user
    participant H as Desktop
    participant A as Android
    actor P as Android user
    D->>H: Get ready to sync
    H->>H: Authorize and advertise a bounded listener
    P->>A: Sync now
    A->>H: Discover or use manual address
    H<<->>A: Fresh mutual TLS and pair verification
    H<<->>A: Exchange current records, revisions and tombstones
    H->>H: Validate and prepare preview
    A->>A: Validate and prepare preview
    D->>H: Review changes and resolve each conflict
    P->>A: Review changes and resolve each conflict
    H<<->>A: Confirm matching decisions and fresh revisions
    alt Both previews still valid
        H->>H: Conditional local vault replacement
        A->>A: Conditional local vault replacement
        H<<->>A: Exchange commit results
    else Cancelled, stale or inconsistent
        H<<->>A: Stop and discard the plan
    end
```

A session handles one bounded exchange. Reject unsupported protocol versions,
duplicates, repeated or out-of-order frames, invalid account settings, missing
group references and unrecognized pair IDs. Bind responses to the active
connection and operation. Never resume a previous review from a saved message.
Use fresh authenticated snapshots for retries. Each device commits independently.
A final acknowledgement may be lost after a successful local write.

| Input | Deterministic result |
| --- | --- |
| New ID on one side | Carry it to the other side. Equal display names do not establish identity. Show potentially duplicated labels and retain distinct IDs unless users explicitly reconcile them. |
| Equal revisions | Require equal complete content. A difference indicates inconsistent history. Stop and offer recovery review. |
| One vector dominates | Use the newer record, including deletion. A stale live record cannot replace a dominating tombstone. |
| Concurrent identical content | Join the vectors component by component. Two deletions remain deleted. |
| Concurrent differences | Require an explicit selection on both devices, including edit versus deletion. Compare issuer, name, seed change, OTP configuration, favorite and memberships. Show a seed-change indicator without revealing the seed. |
| Resolution | Join both vectors, then increment the selected replica’s component once. Apply the same decision to both devices. A missing, conflicting or invalid choice cancels the entire batch. Reject overflow before writing. |
| Groups | Treat group definitions and memberships as versioned data. Review conflicting rename, deletion and reassignment. Reject dangling references and divergent definitions. Deleting a group never deletes its accounts. |
| Retry | Re-read both vaults. A committed choice dominates the discarded versions. Fresh concurrent edits require review. An already converged batch performs no write and creates no new backup generation. |

Reuse the import comparison control and native review patterns. Use separate
sync choices with the device names and an explicit deletion option. Require
a choice for every conflict. Do not select defaults, infer consent from
elapsed time or resolve by clock. Keep user-visible explanations localized
in all supported languages, with accessible status announcements. Show counts
and affected scope before applying. Avoid account details in notifications.

## What users should see when something goes wrong

Use the most specific verified cause. Distinguish cancellation before writing
from an uncertain outcome after a commit attempt. Give the user a next action
and keep the message visible until dismissed or replaced by a new operation.
The following English copy is proposed for review.

| Event | Message |
| --- | --- |
| Discovery timed out | “We couldn’t find the paired desktop. Check that both devices are on the same network and that the desktop is ready. You can also enter the address and port shown on the desktop.” |
| Network access denied | “Local network access is blocked. Allow it in system settings to sync. You can still use your accounts here.” |
| Identity mismatch | “This device doesn’t match the saved pairing. No accounts were sent. Check the other device before pairing again.” |
| Expired or mismatched code | “The pairing code expired or didn’t match. Start pairing again and compare both screens.” |
| Approval missing | “Waiting for approval on the other device. Neither vault has been changed.” |
| Choices disagree | “The devices chose different versions. Nothing was saved. Review the conflicts again and make the same choices on both devices.” |
| Vault changed during review | “An account changed while you were reviewing. Your latest changes are still here. Start a new sync to see the updated choices.” |
| Lock or cancellation before commit | “Sync stopped before saving changes. Unlock both vaults and start again.” |
| Interrupted after commit started | “One device may already have saved changes. Start a new sync to check both vaults. You don’t need to restore a backup.” |
| Storage or recovery copy failed | “We couldn’t verify the recovery copy. Your vault was left unchanged. Check available space and access to the backup location, then try again.” |
| Old backup contains a deleted account | “This backup contains an account you deleted. It was skipped to prevent it from returning on the other device. Review it before adding it as a new account.” |
| Possible rollback | “This vault differs from the last saved sync state. You can use your accounts here. Review recovery before syncing again.” |
| Revoked or lost key | “The saved pairing is unavailable. Forget it on both devices and pair again. If a device was lost, anyone with access to it may still have the accounts you shared.” |
| Unsupported format | “This version can’t open the vault. Open it with a compatible version or recover a verified backup in a separate location.” |
| History limit | “Sync history is full. Your accounts are still available. Review the pairing before syncing again.” |

If the cause is unknown, describe the observed failure without attributing it
to a firewall, permissions or a peer. Explain device-specific outcomes only
when confirmed. Never say both devices are current after a missing reply.

## Platform and distribution assessment

| Target | Proposed support and evidence needed |
| --- | --- |
| Windows desktop | Use a per-pair CNG signing key and native DNS-SD. Test direct and Store builds separately for key persistence, firewall behavior, private-network access and listener shutdown. The local harness succeeded on Windows. [CNG](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.cngkey.create?view=net-10.0) · [DNS-SD](https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsserviceregister) |
| Android | Reuse the camera scanner, NSD and Android Keystore. Verify the pinned Android 9 minimum and current API levels, multicast behavior, permission denial, process death and background transitions. Android 17 enforcement depends on target SDK. Check the actual manifest and signed GitHub and F-Droid packages. The Debug emulator is partial evidence. [NSD](https://developer.android.com/reference/android/net/nsd/NsdManager) · [Local network permissions](https://developer.android.com/privacy-and-security/local-network-permission) · [Keystore](https://developer.android.com/privacy-and-security/keystore) |
| Linux native | Evaluate Secret Service availability and Avahi registration on each supported distribution. If discovery is unavailable, use manual entry only where sockets and protected key storage work. Do not require a separate daemon installation for standalone use. |
| Flatpak | The [current manifest](../../platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.yml) grants neither network sharing nor Avahi access. Manual entry still requires networking. Keep Sync unavailable by default. Review the wider network exposure, minimal D-Bus permissions and key-store availability separately before changing the sandbox. [Flatpak permissions](https://docs.flatpak.org/en/latest/sandbox-permissions.html) |
| macOS and iOS | Future adapters can use Keychain, Bonjour and local-network authorization. No additional client or membership work is proposed for this release. [Apple local network privacy](https://developer.apple.com/documentation/technotes/tn3179-understanding-local-network-privacy) |

## Implementation plan and acceptance gates

Estimated engineering time for one developer, excluding external review,
store certification, and waiting for devices. Re-estimate after the platform
and recovery experiments. Reuse the [synthetic cases](../../testing/fixtures/device-sync/README.md)
and [physical acceptance guide](M6_PHYSICAL_ACCEPTANCE.md).

| Phase | Estimate | Required evidence |
| --- | --- | --- |
| 0. Review and baseline | 2–4 days | Agree the security boundaries, failure copy, first-release targets and recovery decisions. Inventory all account writers and legacy readers. Review existing experiments separately. |
| 1. Recovery first | 5–8 days | Prove authenticated portable recovery with current formats, a wrong password, mixed generations, an interrupted copy and unavailable media. Rehearse downgrade in an isolated installation. |
| 2. Versioned storage | 6–10 days | After explicit approval, implement the reader, migration, conditional writer and rollback witness. Inject faults at every write boundary. Verify restart, old writer rejection and standalone behavior. |
| 3. Pairing and transport | 7–12 days | Prove native key persistence, pinning and mutual authentication on a physical phone and desktop. Exercise forged discovery, QR replay, wrong peer, expired offer, lock, background and revocation. Verify zero account traffic before authorization. |
| 4. Merge and recovery | 5–8 days | Run all 16 conflict selections against four commit states, including either device committing alone. Exercise group lifecycle, duplicate labels, revision exhaustion, stale previews, old backups, missing identity and safe retry. |
| 5. Settings and review | 5–8 days | Implement shared localized states and native navigation. Verify explicit approval, cancellation, all conflict choices, account refresh, keyboard, touch, accessibility, both themes and compact sizes. |
| 6. Package acceptance | 6–10 days | Verify signed targets, fresh install and upgrade, denied permissions, restart with changed IP, discovery fallback, offline operation, account recovery and rollback. Measure startup, memory and installed size against the standalone baseline. |

Total estimate **36–60 engineering days**, approximately 7–12 working weeks.
No production rollout until the exact candidate passes required tests, security
review and package checks. Treat a missing target, skipped mandatory gate or
unverified recovery as a release blocker.

### Review and distribution gates

Implementation was approved on 2027-01-01. Windows uses a named CNG key and
its persisted generation property. Android uses a non-exportable Keystore
signing key through JSSE and private, backup-excluded app preferences for
generation evidence. Native Linux stores the pair key and generation in Secret
Service. No platform has a software-key fallback for Android. The platform
witness protects against restoring the vault alone. It does not cover restoring
all local state together.

The existing whole-vault backup codec reads TVL3, and restore extracts accounts
and groups without importing sync trust. Older applications cannot open TVL3.
Use a password-protected account export and a disposable installation to
rehearse a downgrade. Keep the current vault and envelope until the restored
vault has been checked.

### Local verification

- Windows integration tests exercised the native CNG key and generation
  property, mutually authenticated loopback sessions, wrong peers, approval,
  stale snapshots, and recovery and conflict retry behavior.
- The x86-64 Android 31 emulator installed and cold-launched the v3-signed
  Debug APK. It paired and re-paired with a disposable Windows peer using the
  native Keystore signing key. Synthetic accounts traveled in both directions
  across app restart and APK replacement. The Android conflict review applied
  a desktop deletion against a concurrent Android edit. The copy was opened
  with the master password and both devices were unpaired. The emulator's
  discovery lookup timed out. Manual private-LAN addressing succeeded.
- Desktop and mobile headless tests cover recovery and review controls and
  rendered states. Inspected desktop widths of 520 and 900 logical pixels and
  mobile widths of 320 to 430 in supported locales and both themes.
- A native Ubuntu VM probe reopened the pair identity and pending generation
  through the isolated Secret Service session and confirmed revocation removed
  both. This exercises the platform storage adapter independently of the desktop
  host and Avahi discovery. The separate native desktop build reached package
  restore on the pinned SDK and timed out. Native Linux application and network
  acceptance remain open.

Physical Android and native Linux LAN behavior, Store and direct-package
acceptance, older-binary downgrade, and production-signed upgrade tests
remain release gates. The release evidence must identify the exact package
or revision tested and distinguish feature tests from distribution
certification.
