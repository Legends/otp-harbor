# OTP Harbor device sync proof of concept

This engineering sample runs in a separate desktop app and Android package.
It exchanges two fixed, synthetic account identifiers in memory. The sample
has no references to the account, vault, import, backup, or authorization
projects. It starts no listener until the user selects **Start pairing**.

## Run the experiment

Use the repository's pinned .NET SDK and the
[Android development toolchain](../../docs/android/FOUNDATION.md).

~~~powershell
dotnet test testing/device-sync-poc/Tests -c Release
dotnet publish testing/device-sync-poc/Desktop -c Release --self-contained false -o artifacts/testing/device-sync-poc/desktop
dotnet build testing/device-sync-poc/Android -c Debug -p:RestoreLockedMode=true
~~~

The APK contains the arm64 and x64 ABIs. Launch the published desktop executable
and install the Debug-signed
`io.github.legends.otpharbor.syncpoc-Signed.apk` on the selected test device.
The framework-dependent desktop executable requires the .NET and ASP.NET Core
runtimes.

1. For the standard Android emulator, keep the desktop listener at
   `127.0.0.1` and select **Advertise the Android emulator host address**. For a
   physical test device, enter the desktop's private IPv4 address and leave
   that option clear. Both devices need a route to the selected interface.
2. Select **Start pairing** on desktop. In the Android test app, scan the QR code
   with the camera or open a temporary QR image with the device's file picker.
   The QR expires after two minutes.
3. When Android confirms the scan, select **Request pairing**. Compare the
   code shown on both devices and approve the matching request on desktop.
4. Select **Exchange synthetic records** on Android. Both surfaces display
   the exchanged test identifiers. Select **Stop** on desktop to close the
   listener.

## Security boundaries

- The QR carries the protocol version, HTTPS endpoint, SHA-256 public-key pin
  and single-use random token. Treat the displayed QR and any temporary images
  as credentials. The process generates a fresh server identity per listener.
- Kestrel binds one IPv4 interface. The client accepts private or loopback IP
  literals, verifies the server name and validity through TLS and certificate
  checks, and requires the scanned public-key pin. It follows no redirects and
  uses no system proxy. Pairing and exchange use bounded HTTPS requests with no
  request or payload logging. Android adds network access only to the sample
  package.
- The server consumes each offer at most once and waits for a successful
  code comparison and explicit desktop approval before allowing exchange. Each
  approval is limited to the session credential. The listener stops automatically
  after two minutes without pairing or five minutes after the pairing request.
  The desktop keeps the last transfer result visible until a new session starts.
  Stopping the listener invalidates the session. Repeating an authorized exchange
  yields the same records.
- Windows imports the listener key into a temporary user key container for
  Schannel. The app disposes it on shutdown. This is diagnostic identity
  handling for the sample. Production needs a protected device identity and
  a credential revocation design.

The tests cover real loopback TLS, pin mismatch, unpaired and unapproved
requests, offer replay, concurrent pairing and expiry of the offer and session.
Use [Kestrel's HTTPS endpoint configuration](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0)
and [Android's local network permission rules](https://developer.android.com/about/versions/17/behavior-changes-17)
when extending the platform support.

## Synthetic merge regression tests

The test suite compares two in-memory snapshots by record ID. Each record
has a desktop and an Android revision counter. A missing record contributes
no history. A deletion keeps its ID and both counters so a stale copy cannot
restore the old value. The HTTPS sample still exchanges only two fixed strings.

| Desktop change | Android unchanged | Android edit | Android delete |
| --- | --- | --- | --- |
| Unchanged | Keep the record | Apply Android edit | Keep Android deletion |
| Edit | Apply desktop edit | Join matching edits or request review | Request review |
| Delete | Keep desktop deletion | Request review | Join deletion revisions |

For new IDs, independent additions coexist. The same ID with different
content requires review. When one version includes all changes in the other,
the newer version wins. Concurrent conflicting versions stay intact until
the user chooses one. A resolution advances the chosen device's counter
after joining the two histories. Replaying either original then preserves
that choice. Duplicate IDs and different values at the same revision fail
the comparison.

The tests cover all nine existing-record combinations, independent additions,
deletion before first sync, stale snapshots, conflicting resolutions, retries,
and 225 ordered pairs of small revision vectors. Group membership and favorites
are account fields in the synthetic model. Group lifecycle, durable deletion
acknowledgements, and restoration of a whole vault require a persistence design.

## Verification

- The 110 cases passed on Windows and Ubuntu 24.04. The network tests include
  invalid offers and receipts, failed certificate checks, cancellation, retries,
  malformed requests, and listener shutdown without a desktop window.
- The published Windows sample and signed Android Debug sample completed the
  exchange on an API 35 emulator. The Android file picker decoded a temporary
  image of the desktop's rendered QR. The code matched on both surfaces, an
  exchange before approval was rejected, and both records arrived after approval.
- The regular Android app built with locked dependencies after the shared
  scanner was adapted. The sample uses the scanner's default screen capture
  protection. The regular app continues to supply its existing capture policy.
- The maintainer confirmed the physical Android transfer over Wi-Fi on
  `655cc7bd`. The desktop closed the listener at session expiry and retained
  the transfer result. Production distribution packages remain native acceptance cases.

## Gate before real vault data

The next milestone needs a recoverable transaction that commits records and
sync metadata together, alongside explicit conflict resolution, deletion
acknowledgements, revocation and an older-backup replay policy. Exercise that
logic on synthetic data before connecting it to the existing vault. The
production MSIX, signed Android release, Flatpak and macOS package permissions
each need native acceptance. [Flatpak permission reference](https://docs.flatpak.org/en/latest/sandbox-permissions.html)
