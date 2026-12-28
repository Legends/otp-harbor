# Desktop App Lock

Settings → Security exposes the same Activate/Deactivate App Lock workflow as
Android. App Lock starts enabled. Changing it requires the current configured
authentication method, with the master password available as recovery when that
method is unavailable. Reactivation uses the saved preference from before
deactivation, rather than interpreting unattended startup as password verification.
Linux offers an app PIN after master-password setup and in Settings → Security. Native desktop builds can also use system authentication when the host and its Secret Service are configured.

When disabled, OTP Harbor can open the vault for the signed-in OS user without a
fresh application authentication prompt. Manual, idle, minimize and OS-session
locking are suspended; their saved preferences are retained. Clipboard lifetime
and the authorization boundaries on sensitive actions remain independent.
Successful reactivation keeps the freshly verified session and Settings open.
Future manual/idle/minimize/session locking uses the restored protection. A failure
after the backend has already replaced unattended access and enabled protection
in memory still locks the shell conservatively.

Desktop startup always delegates configured vaults to the shared
`TryUnlockOnStartupAsync` policy, including when the session projects a Password
gate for an unattended wrapper. That projection does not imply a fresh password
verification and must not prevent unattended startup. With App Lock disabled,
only the enrolled OS-backed wrapper can recover the key; the shared service still
verifies that key against the vault before opening the session. A missing or
tampered key retains fail-closed password recovery. The saved biometric preference
remains available for authenticated reactivation; it is not a second unlock path
while the envelope contains only an unattended wrapper. No format or migration
change is required for this startup correction.

## Threat and data flow

Disabling App Lock deliberately gives anyone using the unlocked OS account access
to the codes. It does not make vault storage plaintext, remove the password
recovery wrapper, or make unattended unlock proof of user presence. Same-user
malware, an already compromised OS session, and secrets copied while access was
authorized are outside the protection offered by this mode.

The existing enrollment service first recovers or receives a freshly authenticated
vault key and verifies it against the vault. Only then does it create an OS-backed
wrapper, persist the authorization envelope, and save the disabled preference.
Failed enrollment/persistence retains protection and cleans up incomplete native
registrations where possible. The default platform adapter remains unavailable;
the desktop composition root explicitly registers each supported implementation.

| System | Unattended protection |
| --- | --- |
| Windows | A named RSA-2048 key in the current user's Microsoft Software Key Storage Provider, with private-key export disabled and no user-presence policy. The envelope contains RSA-OAEP-SHA256 ciphertext and its key reference. This is separate from Windows Hello's TPM provider. |
| macOS | A Keychain item with `WhenUnlockedThisDeviceOnly` accessibility and no user-presence flag, in a service distinct from authenticated quick unlock. It holds a random wrapping key. Unattended reads forbid authentication UI; the envelope contains the AES-256-GCM-encrypted vault key. |
| Linux | The optional PAM user-presence adapter authenticates through the dedicated `otp-harbor` PAM service, then uses the existing Secret Service adapter to store a random wrapping key. The envelope contains the AES-256-GCM-encrypted vault key. PAM prompts that request a password are rejected; a missing profile, Secret Service runtime, or denied operation fails safely. |

The shared secret-store wrapper uses a fresh 32-byte key, a fresh 12-byte nonce
and a 16-byte GCM tag. Associated data binds the application context, provider and
key reference. Native secret stores never receive the actual vault key through
this adapter: a failed registration cleanup can leave only random wrapping
material, without its encrypted vault-key envelope. Tests cover that failure and
reject ciphertext moved between providers.

OS protection is still required: there is no plaintext-file fallback. Windows key
generation runs away from the UI thread. Recovered managed key buffers are cleared
after use; returned sensitive buffers have explicit ownership/disposal. macOS and
Linux share the reference adapter but retain their existing native-store boundaries.
Normal removal deletes the native key/item as well as removing its envelope
reference. Existing enrollment cleanup logs bounded failures if a now-unused
native item cannot be deleted; this does not grant it a new envelope reference.

An unattended adapter cannot be selected for authenticated enrollment or sensitive
authorization. Desktop and Android reactivation share the same operation, combining fresh platform verification with
enrollment of the actual vault key, avoiding a separate challenge/enrollment pair
of prompts. Windows Hello and Android verify once during registration; macOS must retrieve
and compare the newly registered key through its user-presence Keychain item.
Immediately before persisting the wrapper, a caller-owned guard checks that the
session, key, saved preference, lock policy and authorization generation remain
unchanged. Failed/cancelled verification or a changed session removes the new
registration and keeps the old unattended wrapper. The verified wrapper replaces
the unattended wrapper before the enabled preference is saved, so subsequent
failures remain fail closed. This scoped enrollment API does not grant a cached
or reusable authorization bypass. Both hosts keep the verified session open on
success, without a second enrollment or an immediate lock screen. Android renews
its background grace period after verification if the native prompt backgrounded
the app; subsequent background timeouts still lock normally.

Other sensitive operations while App Lock is off still verify through a random,
temporary 32-byte challenge, not the vault key. Windows Hello verifies
during registration; macOS additionally retrieves the challenge through its
user-presence Keychain item and compares the recovered bytes. Cancellation,
challenge mismatch or failed temporary-key cleanup cannot authorize a mutation.
The challenge, recovered copy and wrapper buffers are cleared, and the temporary
native item is removed before success. Android retains its existing authenticated
encryption challenge; it does not gain an extra prompt.

The desktop view model prevents duplicate requests and cancels pending operations
when settings closes, the session locks, or it is disposed. Password verification
and App Lock mutation have cancellation-aware facade overloads. The UI discards
late notifications and reconciles the authoritative preference; cancellation does
not promise to undo an operation that has already committed. Reactivation that
has enabled protection still requests a shell lock if persistence or enrollment
reports failure; successful reactivation keeps the verified session open.

## Linux unlock methods

**Automatic opening with App Lock disabled.** OTP Harbor checks the session bus for a reachable Secret Service on native Linux or the Secret portal in Flatpak. The check reads only D-Bus service metadata. When secure storage is unavailable, Settings disables **Disable App Lock** and explains that the Linux desktop keyring is unavailable. Actual enrollment still has to save the wrapping key before App Lock can be turned off.

**App PIN.** After a full master-password unlock, a 6–12 digit PIN can unlock subsequent app locks. Closing the process, logging out, or entering five incorrect PINs requires the master password again. PIN unlock works in a VM without a desktop keyring or fingerprint reader. Changing security settings or revealing an account seed while using a PIN requires the master password.

The PIN wrapper contains an AES-GCM-encrypted vault key. PBKDF2-SHA256 with 600,000 iterations combines the PIN with a salt derived from a unique enrollment reference and a process-held secret. The app reconstructs that secret from the verified vault key after full unlock. A copied envelope alone does not provide an offline PIN verifier. A process-memory compromise during an armed session can expose the secret. The password wrapper remains available for recovery and migration.

Turning off App Lock retains an existing Linux PIN enrollment as a companion entry in the local Secret Service, linked to the new automatic-unlock registration. The entry contains the existing encrypted PIN wrapper. Automatic unlock uses its own wrapping key and never reads the retained entry. Re-enabling App Lock verifies the master password, deletes the automatic-unlock key, then restores the PIN wrapper. The Linux backend searches for surviving items after deletion without requesting an unlock or reading key data, since libsecret skips locked items during deletion. The restored PIN still requires a verified master-password unlock in each new process. A failed key revocation prevents restoration. If writing the restored envelope fails after revocation, the current automatic key is gone and the retained entry is available for a retry.

This keeps the on-disk authorization envelope and portable backups compatible with existing readers. Older builds can still use the standard automatic-unlock entry. An older build that already replaced a PIN wrapper requires one last enrollment. Tests cover a successful restart and restore without a PIN setup prompt, a wrong recovery password, key revocation failure and retry, and rejection of the old automatic-unlock envelope after revocation.

**Native system authentication.** The native DEB installs the polkit action. For a source checkout, install the action once in the Linux guest. For the portable archive use the same command with `linux-auth/` as the source directory.

```sh
sudo install -o root -g root -m 0644 platforms/linux/packaging/auth/io.github.legends.otp-harbor.policy /usr/share/polkit-1/actions/
pkaction --action-id io.github.legends.otp-harbor.unlock --verbose
```

Open OTP Harbor from the active graphical login with a polkit agent, Secret Service provider, and `libsecret` installed. Select Linux secure authentication in Settings → Security. The desktop agent uses the account owner's configured OS authentication. The shipped policy requires a fresh challenge and denies inactive or remote sessions. Administrators should retain `auth_self` and avoid rules that pre-authorize this action. OTP Harbor receives the result and stores a random wrapping key in Secret Service. Software already running as the same user with access to the unlocked keyring can retrieve that key independently of the prompt.

Linux keyring lookups recognize both the original OTP Harbor application attribute and the newer desktop ID used by development builds. A matching entry can be reused after system authentication with the existing encrypted vault wrapper. Removing the registration clears the exact reference under both names. New entries use the original attribute so earlier native builds can still read them. The opt-in `LinuxKeyringCompatibilityTests` test exercises lookup, precedence, and revocation with a synthetic reference on an unlocked test keyring.

The availability check uses a noninteractive PolicyKit request. A challenge result makes the method selectable. Enrollment and unlock still require a fresh interactive challenge. An installed keyring package alone does not establish that the current session can access an unlocked keyring or display the prompt. Autologin can leave the keyring locked, and a minimal window manager session may lack an authentication agent. Quick-unlock diagnostics record only availability statuses, provider identifiers, exception types, and PolicyKit exit codes. The check leaves the stored authorization envelope and keyring data format unchanged. The PolicyKit regression matrix covers denied and silent grants, a successful challenge, cancellation, and an unavailable interactive agent.

**Optional Flatpak system authentication.** A local build with the PolicyKit permission can request a fresh challenge for the separately installed host action. The app identifies the caller by the unique name of its filtered system-bus connection. PolicyKit owns the prompt and receives the system password. OTP Harbor receives the authorization result and retrieves the keyring wrapping key after success. The prior master-password recovery wrapper and existing vault formats remain compatible. This gates unlock in OTP Harbor. Software executing inside the same app sandbox and able to use its unlocked secret store is within the existing keyring trust boundary. The normal Flatpak uses only the existing Secret portal for optional unattended unlock. See [local setup and validation](../../platforms/linux/packaging/flatpak/README.md#optional-policykit-unlock).

On Linux, Settings stays modal to the main window and uses the normal window
stacking layer. This lets the desktop place PolicyKit and keyring prompts above
Settings during changes to the unlock method.

**Dedicated fingerprint profile.** On native Linux-PAM distributions with an enrolled reader, `pam_fprintd.so`, and `pam_unix.so`, an administrator can opt into the supplied app-specific profile. Its module names avoid distro-specific include files. Check the reader with `fprintd-verify` first. From source, run the following command only when there is no existing local profile. The DEB ships this example at `/opt/totp-manager/otp-harbor.pam`. The portable archive includes `linux-auth/otp-harbor`.

```sh
sudo sh -c 'test ! -e /etc/pam.d/otp-harbor && install -o root -g root -m 0644 platforms/linux/packaging/auth/otp-harbor /etc/pam.d/otp-harbor'
```

Restart the app after host setup. An explicit PAM profile takes precedence for new system-auth enrollments on the native build. Existing enrollments retain their original provider. The direct PAM adapter rejects password and PIN conversations. Administrators can supply a presence-only profile for locally enrolled hardware. A VM without a reader should use polkit or the app PIN.

## Compatibility

The envelope remains version 2, with separately validated device-local provider identifiers. Android's provider shapes, vault encryption, password/KDF parameters,
portable exports and backup formats are unchanged. Unknown device-local providers
remain readable through the existing password-recovery path; unsupported wrappers
cannot be enrolled or silently treated as user-verified quick unlock. Older builds
cannot use the new unattended providers. Preserve the master password and enable
App Lock before downgrading or moving files to another device.

## Verification

Regression tests cover desktop provider metadata, secret-store enrollment/session
restart/removal, wrong references and binding tampering, partial registration
cleanup, cancellation, invalid recovered-key clearing, current/saved method
selection, password rejection, localizations, unavailable stores, duplicate taps,
late completion, single-prompt reactivation and fail-closed shell transitions.
The reactivation regression counts verification and registration calls through
the actual Windows quick-unlock adapter with a mocked OS gate; it checks no
temporary challenge or extra enrollment occurs. Windows tests create only a
synthetic temporary CNG key, check that private-key export is denied, verify a
round trip and tamper rejection, and delete the key. Policy tests cover disabled
idle/session/minimize/manual locking. Headless UI tests exercise enabled/disabled
states in all four languages at compact and regular constrained window sizes.

Cold-start regressions deactivate App Lock through the shared service, persist
preferences and envelopes in isolated temporary directories, dispose the first
session, and initialize a fresh desktop coordinator/service/session. They cover
valid, missing and tampered unattended keys, retained biometric preference and no
user-presence calls on restart. Windows uses a synthetic native CNG key that is
removed afterward; macOS/Linux use the actual reference adapter with a simulated
secret store. These tests do not restart the user's app or access its vault.

Native macOS Keychain and Linux Secret Service interaction, Windows Hello prompts,
and actual desktop startup/toggle workflows still require manual verification on
their respective systems. Automated tests do not claim these native checks passed.

API references: [Windows user key creation](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.cngkeycreationparameters.keycreationoptions?view=net-10.0),
[CNG key storage providers](https://learn.microsoft.com/en-us/windows/win32/seccertenroll/cng-key-storage-providers),
[named key deletion](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.cngkey.delete?view=net-10.0),
[Apple device-local accessibility](https://developer.apple.com/documentation/security/ksecattraccessiblewhenunlockedthisdeviceonly),
and [Apple access-control flags](https://developer.apple.com/documentation/security/secaccesscontrolcreateflags).
