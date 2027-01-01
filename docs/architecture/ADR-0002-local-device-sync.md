# ADR-0002 Local device sync

- **Status** Accepted for implementation on 2027-01-01. Release acceptance remains open.
- **Scope** The owner authorized implementation of the [design](DEVICE_SYNC_DESIGN.md), including the security, migration and recovery decisions, for one desktop and one Android device.
- **Evidence boundary** The sections below record earlier design work and experiments. Their implementation notes describe a disposable local branch. The linked proposal supersedes them where the two differ.
- **Date** 2026-12-31
- **Decision owners** OTP Harbor maintainers

## Accepted decision

Use one on-demand, mutually authenticated session between a desktop and
Android. Reuse the existing vault, QR and recovery services. Commit account
state and revisioned deletion markers in one authenticated replacement.
Require a verified portable recovery package before enrollment. Full recovery
starts unpaired. The local platform key store guards identity and detects
unexpected vault generations. A mismatch suspends sync while preserving
authenticated local access.

The [design](DEVICE_SYNC_DESIGN.md) defines the acceptance criteria, threat
model, alternatives, sequence diagrams, migration, recovery, platform limits,
user-facing outcomes and acceptance tests. Sync remains unavailable for
Flatpak pending a separate permissions review. Future platforms and multiple
peers are outside the first release.

## Context

Start with one desktop and one Android vault. Users opt in, pair on a local
network, and initiate sync while both apps are open and unlocked. Each device
continues to work offline. Sync must carry account additions, edits, deletions,
favorites, and group membership. Concurrent changes to the same record require
explicit review. A failed transfer or a stale preview must preserve local edits.
Users must be able to revoke the other device and recover from their own backup.

PR #157 verified QR pairing and a synthetic exchange over Windows-to-Android
Wi-Fi. The sample uses ephemeral identities. Its merge experiments track two
revision counters per record and keep deletions as revisioned tombstones.
Validation is pending for the Windows Store, Flatpak, macOS, and
production-signed Android packages. [Prototype](../../testing/device-sync-poc/README.md)

## First-release pairing and sync behavior

- Pair once per device pair. Scan the QR and confirm the matching code during
  enrollment. Each device remembers the verified identity of its peer.
- Sync on demand on the local network while both apps are open and unlocked.
  Either device can start it from its Sync screen. The paired app can receive
  the request from its account screen. Android must be in the foreground.
  Each request starts a fresh authenticated session with the saved peer and
  uses the already unlocked vault. Pairing
  stays valid across ordinary app restarts and session expiry. A user pairs
  again when replacing a device, after revocation, or when its identity must be
  reset.
- Apply the requested sync using both devices' record revisions. The initiating
  device reviews proposed changes and resolves every concurrent conflict. The
  receiver shows progress and can stop the session. Both devices verify the
  approved decisions and their local vault revision before saving. Stop the session
  on completion, cancellation, expiry, or lock. Background and scheduled sync
  are outside the first-release scope.
- The QR supplies the initial network address. Resolve the saved peer's
  current address on the LAN using DNS-SD. Manual address and port entry is
  available when discovery is blocked. Both paths authenticate the saved identity.

## Earlier approach and experiments

- Reuse the QR scanner and .NET TLS. Keep pairing local and interactive. Prototype
  persistent peer identities with positive proof of possession using standard TLS
  client and server authentication. Verify platform key storage and revocation
  before using any vault data. Evaluate Kestrel's packaged footprint and startup
  cost before adding its framework reference to the desktop app. [Kestrel endpoints](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0)
- Use QR-provided addressing for first enrollment and native DNS-SD for
  reconnecting. Windows advertises the foreground listener and Android browses
  for it. Android NSD and macOS Bonjour have platform permission requirements.
  Measure visibility and connection behavior on the actual distribution packages.
  [DNS-SD](https://www.rfc-editor.org/rfc/rfc6763) · [Android NSD](https://developer.android.com/reference/android/net/nsd/NsdManager) · [Apple local network privacy](https://developer.apple.com/documentation/technotes/tn3179-understanding-local-network-privacy) · [Flatpak network permissions](https://docs.flatpak.org/en/latest/sandbox-permissions.html)
- Keep conflict policy in Core, orchestration in Infrastructure, and mutation in
  DAL. Compare the full synchronized state of a record. Account identity equality
  only compares the ID. Import equivalence has different requirements for names,
  favorite removal, and absent group memberships. Define group and membership
  mutations explicitly before sharing the account model with the transport.
- Commit account data and sync state together using the existing encrypted vault
  staging and replacement path. Recheck the approved local revision inside the
  account write lock and write both changes in one replacement. Each device commits
  locally. If only one commit succeeds, the next sync must converge while
  preserving committed edits and tombstones.
- Retain tombstones for the initial pair. Design bounded compaction alongside
  authenticated deletion acknowledgements and recovery rules before pruning them.
  A restore from old media must trigger a reviewed recovery path that preserves
  peer revocation and prevents old records from re-entering sync as current data.
- Define an explicit vault compatibility marker before introducing durable sync
  state. Reject a writer that cannot preserve that state. Keep the existing
  password recovery boundary and verify an encrypted rollback copy before migrating
  an enabled vault. Exchange synchronized records and their revisions only. Device
  private keys, master passwords, vault keys, and platform unlock wrappers stay on
  their respective devices. [Threat model](../security/THREAT_MODEL.md)

## Alternatives considered

| Option | Decision |
| --- | --- |
| Syncthing | Its MPL-2.0 engine replicates files and resolves file-level conflicts. Separate device vaults have independent keys, and merging individual accounts would still require an OTP Harbor policy and transaction. Bundling an additional runtime adds packaging and maintenance work. |
| LocalSend | Its open protocol covers local discovery and file transfer. OTP Harbor would still need persistent peer authorization, account history, revocation, and recovery. The existing QR and HTTPS prototype provides a narrower path to those requirements. |
| SQLite | SQLite would provide atomic transactions if the vault and sync state moved into one database. A separate database beside the vault would still leave two commit points. Moving the vault adds a data migration and encrypted storage integration across all targets. |
| Direct .NET `SslStream` | The runtime supplies TLS. OTP Harbor would also own message framing, bounds, and the listener lifecycle. Compare against Kestrel only if the packaged framework footprint fails the acceptance checks. |

[Syncthing file conflicts](https://docs.syncthing.net/users/syncing.html) · [Syncthing license](https://github.com/syncthing/syncthing/blob/main/LICENSE) · [LocalSend protocol](https://github.com/localsend/protocol) · [SQLite atomic commit](https://www.sqlite.org/atomiccommit.html)

## Acceptance before real data

1. Synthetic conflict previews reject stale snapshots, invalid decisions, and
   partial results. A lost reply after one local apply converges on a fresh retry.
2. Tests exercise every account writer, authenticated vault migration, storage
   interruption, retry after one local commit, and restoring an older backup.
3. Authorization tests verify explicit approval, revocation, lock during sync,
   expired offers, wrong peers, and bounds on peer input. Diagnostics use typed
   statuses without account content or credentials. Verify reconnecting to a
   saved peer after a session expires, after app restart, and after an address
   change. Verify that a revoked or reset identity requires a new pairing.
4. Signed package checks cover Windows Store and direct distribution, Linux
   including Flatpak, macOS, and Android. Verify local network permissions, key
   storage, listener shutdown, and startup and package-size measurements.

## First implementation slice

The synthetic test project prepares a whole batch after rechecking the reviewed
snapshots. The DAL captures a local snapshot with a digest of its authenticated
encrypted file and compares that digest under its existing write lock before a
conditional replacement. A stale snapshot returns a separate outcome and
preserves the current vault. The digest stays in process and guards the local
write. Peer authentication belongs to TLS. Protecting against an external vault
rollback requires the recovery policy. A legacy read that migrates the vault
uses the migrated file for this precondition. If rollback fails before restoring the old file,
the available encrypted recovery copy is retained. This slice uses the existing
vault and recovery formats.

## Saved-pairing prototype

The Windows and Android sample proves persistent enrollment and on-demand
reconnect with synthetic records. Windows stores a named signing key in the
current user's CNG provider. It issues a fresh TLS certificate for the selected
address with that key, so the pinned public key survives address changes.
Android submits a random reconnect credential over the QR-pinned TLS connection
and protects it with Android Keystore. Windows saves the credential's verifier
only after the user confirms the matching code. The stored verifier is bound
to the desktop public key pin. Forgetting the device on Windows revokes the
verifier. The prototype uses a bearer credential only for its synthetic data.
Production device authentication and key storage still require review before
real vault integration. [CNG key creation](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.cngkey.create?view=net-10.0) · [Android Keystore](https://developer.android.com/privacy-and-security/keystore)

DNS-SD advertises a public identity hint and the active listener port during a
user-started reconnect. Android uses the hint to locate a candidate and verifies
the full saved pin before sending the credential. The manual path applies the
same verification. Windows registration and Android discovery use existing OS
APIs. A portable mDNS library would add a dependency and multicast handling
across the package sandboxes. Linux and macOS advertisement through their
native services remain production acceptance work. [Windows DNS-SD](https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsserviceregister) · [Android NSD](https://developer.android.com/develop/connectivity/wifi/use-nsd)

## Experimental storage and recovery

Enrollment upgrades only the participating vault. TVL3 uses the same split
layout as TVL2 with distinct authenticated domains for both sections. The
encrypted profile carries history version 1, pair ID, peer public-key pin,
local role, revocation state and up to 10,000 live records and tombstones.
The account and profile revisions must match. Unknown history versions,
missing live records, duplicate IDs, inconsistent groups and invalid revisions
fail closed. The encrypted file must fit the existing 16 MiB recovery limit.

The DAL reads the authenticated current file under its write lock. Enrollment
first verifies a rotating encrypted copy. Each local change advances only its
device's component for affected records. A reviewed merge must preserve all
known IDs, dominate the prior revisions and preserve content at equal revisions.
Revocation leaves the records intact. Re-enrollment starts a new pair with a
fresh identity and independent counters. A new pair must establish a new
baseline. No tombstone compaction occurs within a pair.

TVL2 continues to use automatic backup container v2. TVL3 uses the existing
whole-vault v1 container, preserving its header and encrypted history. A
portable restore authenticates the source, then imports accounts only. It
rejects deleted IDs in the current pair, checks the reviewed vault revision
under the write lock and treats accepted changes as new local edits. Recovery
into an empty vault starts unpaired. Replacing the complete active file outside
the app can roll back authenticated data. The local revision is a concurrency
guard and provides no monotonic rollback protection. Revoke the prior pair
before restoring files outside the app.

The existing .NET writer, source-generated JSON and authenticated sections
cover the persistence requirements. SQLite would require moving the vault or
coordinating two independent writes. The implementation therefore adds no
package, native library or license obligation. Tests exercise staged failure,
post-replacement rollback, old backup review, stale previews and revocation.
[File replacement](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0)
[JSON source generation](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation)
