# Device sync acceptance fixtures

These are synthetic OTP Harbor JSON imports for disposable desktop and Android
test vaults. Their seeds are public test values and their addresses use the
reserved `example.invalid` domain. Keep a separate copy of the test vaults before
each destructive or recovery scenario.

## Set up the devices

1. Import [shared baseline](shared-baseline.json) into each empty test vault and
   verify that each shows 12 accounts. Keep copies of both seeded vaults for
   repeatable runs.
2. With sync idle, import [desktop additions](desktop-additions.json) on desktop
   and [Android additions](android-additions.json) on Android. Each device now
   has 14 accounts. The added records include the same issuer and account name
   on both devices, with distinct IDs and seeds.
3. Use those additions to exercise the first merge. For the edit and deletion
   cases, start after the devices have successfully synced the shared baseline.
   Pause sync, make the edits on each device, and then sync again. Keep one
   device offline while the other changes to exercise a stale snapshot. Record
   the platform, build revision, conflict choices, and visible result per device.

The import files seed ordinary app vaults. The current isolated prototype uses
in-memory test records. The test suite below runs a parallel batch with matching
IDs and artificial key labels. Real-vault transfer, profile persistence, and
production recovery cases are acceptance gates for the in-app sync workflow.

## Account cases

| Account suffix | Desktop preparation | Android preparation | Expected result |
| --- | --- | --- | --- |
| 01 | Keep original | Keep original | One unchanged account on each device |
| 02 | Rename | Keep original | Desktop edit appears on both devices |
| 03 | Keep original | Change the OTP period from 60 s to 30 s | Android edit appears on both devices. SHA-256 and eight digits are preserved. |
| 04 | Rename to `Sync Matching Result` | Apply identical rename | One account with the matching edit and both revisions acknowledged |
| 05 | Rename to `Sync Desktop Title` | Rename to `Sync Android Title` | Both versions appear for review. The chosen value converges on both devices. |
| 06 | Delete | Rename | Review the deletion and the edit. Choosing deletion retains a tombstone. |
| 07 | Rename | Delete | Same review in the opposite direction |
| 08 | Delete | Delete | Both acknowledge the deletion and neither lists the account |
| 09 | Delete, then present the updated history | Present the older snapshot | The older snapshot cannot restore the account |
| 10 | Remove the favorite | Change group membership | Review both account profiles. Verify that the chosen favorite and groups are preserved. |
| 11 and 25 | Delete the original | Recreate the same issuer and name under a new ID after observing the deletion | The new account remains distinct from the original tombstone |
| 12 | Keep Unicode issuer and account name | Keep the same account | The display text, identity, and OTP settings are preserved |
| 21 and 22 | Import 21 | Import 22 | Both additions arrive exactly once, including after a retry |
| 23 and 24 | Import 23 | Import 24 | Distinct IDs with identical visible names retain both values or prompt explicit review under the production identity policy. A silent overwrite fails acceptance. |

For every post-pairing change test, establish a shared baseline before making
independent edits. Keep the two separate additions for the initial-merge test.
After convergence, sync again in both directions and compare account identities,
OTP settings, favorites, and groups. For changed secrets, verify generated codes
with the same timestamp and independent test inputs. Avoid screenshots that
display the seed or a pairing QR.

The automated matrix runs all 16 possible selections across the four concurrent
conflicts (05, 06, 07, 10). Each selection runs with neither device committed,
desktop committed only, Android committed only, and both committed. Each of the
64 cases asserts the full expected batch, revision and tombstone state, and
retry convergence. Separate cases reject missing and misapplied decisions and
changes during review. The existing suite covers the full two-device
unchanged/edit/delete cross-product for one shared record and the revision
ordering properties for its bounded vectors.

## Production interruption and recovery matrix

Use the same account fixture set. Pending implementation items need verification
on both desktop and Android when the production workflow is available. Exercise
transport interruption with a conflict-free batch and with the mixed batch.
Repeat asymmetric failure cases with each device as the affected side.

| Area | Case setup | Required outcome |
| --- | --- | --- |
| First sync | Both empty, one empty in either direction, both populated, independently imported matching IDs, separately created matching labels | Preview reflects the actual changes. Stable IDs and user decisions determine merges. |
| Snapshot freshness | Add, edit, delete, move a group, or change a favorite during review on either device | Reject the old preview. A fresh preview includes the new local change. |
| Conflicts | Start on each device in turn, cancel from either device, leave a conflict unresolved or choose a mix of desktop and Android values | Only the initiator reviews. The receiver shows progress and Stop. Each conflict needs a valid decision before either vault commits. |
| Interrupted transport | Disconnect before preview, after preview, before either commit, after only desktop commits, after only Android commits, or after both commit before acknowledgement | Retry converges without duplicate accounts and preserves confirmed deletions and local edits. |
| Lifecycle | Lock either vault, background Android, quit desktop, or cancel during pairing, review, or transfer | Exchange follows the active authorization state. A subsequent sync rechecks approval and revisions. |
| Pairing and reconnect | Expired QR, denied pairing, revoked peer, reconnect to the wrong device, network change, or a duplicate request | The intended peer and current authorization govern each transfer. Replay and duplicate requests leave account state consistent. |
| Vault write failure | Unwritable storage, disk full, failed verification, process interruption, or failed rollback | The original or verified encrypted recovery copy remains available. No partial account and history state is accepted. |
| Recovery | Restore a backup created before an edit, before a deletion, or before device revocation. Test on either device with its peer ahead. | Recovery is explicit. Older data cannot silently resurrect deletions or restore revoked trust. |
| Group lifecycle | Rename and delete the same group independently, assign an account while its group is deleted, or remove one of several memberships | Group history and memberships remain consistent, with conflicts shown for review. |
| Input boundaries | Duplicate record ID, empty ID, unsupported settings, invalid group reference, oversized batch, malformed payload | Reject the entire invalid batch and preserve the current vault. |
| Native packaging | Windows Store, direct desktop, Flatpak, macOS, and production-signed Android with local networking available or denied | Both permissions paths behave predictably. Signed packages pass pairing, lock, revocation, restart, and recovery checks. |

## Automated checks

From the repository root, run the synthetic merge suite and the native parser
fixture check. The parser is shared by desktop and Android.

```powershell
dotnet test testing/device-sync-poc/Tests -c Release
dotnet test tests/OtpHarbor.Tests/OtpHarbor.Tests.csproj -c Release --filter "FullyQualifiedName~DeviceSyncFixtures"
```
