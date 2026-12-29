# Upstream Flatpak packaging

The files in this directory are the upstream desktop integration metadata for a proposed Flatpak of OTP Harbor.

- Application ID: `io.github.legends.otp-harbor`
- Desktop entry: `io.github.legends.otp-harbor.desktop`
- AppStream metadata: `io.github.legends.otp-harbor.metainfo.xml`
- Icon source: `src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-1024.png`, scaled to 256×256 and installed at `/app/share/icons/hicolor/256x256/apps/io.github.legends.otp-harbor.png`.
- Launcher command: `/app/bin/otp-harbor` must start the packaged `TOTP.UI.Avalonia.Desktop` executable.
- Release metadata records independent desktop versions under `releases` in the AppStream file.

## Local validation

On x86_64 or aarch64 Linux with the matching Freedesktop SDK and runtime, run
`bash platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh` from the checkout.
The builder hashes a working-tree snapshot, installs upstream AppStream
metadata directly, and restores NuGet packages from checksum-pinned sources.
Add `--offline` once the sources are cached.

For the Windows-to-Ubuntu VM workflow, follow the
[source build and authentication checks](../../../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#build-and-test-the-flatpak-on-ubuntu).

The local builder uses the .NET extension when it supplies the exact SDK in
`global.json`. Its fallback verifies the Microsoft SDK archive for the
requested architecture against `build/scripts/common/linux-*-sdk.sha512`.
The aarch64 recipe builds OpenCV and its matching OpenCvSharp wrapper against
the Freedesktop SDK. The recipe installs the two licenses explicitly because
the pinned CMake builds omit them on Linux. The native Camera portal helper
uses GIO for portal calls and GStreamer to read PipeWire frames for QR decoding.

The recipe selects the .NET runtime identifier per architecture, restores
from the offline NuGet feed and publishes a self-contained desktop application.
With `OtpHarborFlatpak=true`, the desktop project reads the first AppStream
release before generating assembly metadata and publishes the Flatpak settings
as `appsettings.json`. These settings disable in-app updates and select the
package manager. On ARM64 the project also includes the wrapper built by the
preceding module. The recipe runs the native probe on the published executable.
`otp-harbor.sh` is installed as the launcher and forwards its arguments to
the published executable.

The ARM64 CI job also installs the completed bundle and runs the sandbox
path, native library, and unavailable Camera portal checks.

## Linux keyring

OTP Harbor calls the Freedesktop runtime's `libsecret` directly. Inside Flatpak,
`libsecret` uses the app-scoped Secret portal provided by the desktop session.
Native Linux packages use a compatible Secret Service, such as GNOME Keyring
or KDE Wallet with its Secret Service interface enabled.

- `store` saves a random wrapping key during enrollment, such as when a user
  turns App Lock off and enables automatic opening through the desktop keyring.
- `lookup` retrieves that key when opening the corresponding vault wrapper.
  For a PAM or polkit enrollment on a native Linux install, lookup follows
  successful system authentication.
- `clear` removes the key when its unlock method is removed or when enrollment
  fails after creating the keyring entry.

The master-password and session-only App PIN paths work independently of the
desktop keyring. Earlier enrollments keep their existing references and key
encoding across the upgrade from `secret-tool` to direct `libsecret` calls.

### Flatpak system authentication setup

The Flatpak has access to the PolicyKit system-bus service. To use
**Linux secure authentication**, install the bundled PolicyKit action on the
host once as an administrator. The graphical session needs a PolicyKit
authentication agent and a working Secret portal backend. Master-password
unlock is available before setup.

Use the [short setup guide](SYSTEM_AUTHENTICATION.md#install-the-policykit-action)
for the command shown to users. The bundle check verifies that the guide
matches the packaged policy path and action ID.

If Settings reports a missing sandbox permission, check the bundle's permissions
and your per-user overrides. On older builds that omit PolicyKit access, try one
launch with `flatpak run --system-talk-name=org.freedesktop.PolicyKit1 io.github.legends.otp-harbor`.
Add `--user --branch=test` for a Flathub test build installed for your user.
Older bundles without the policy file can use the
[standalone host policy](../auth/io.github.legends.otp-harbor.flatpak.policy).

### Optional PolicyKit unlock validation

On clean Ubuntu and antiX graphical test installations, start with a synthetic
vault and no registered Flatpak PolicyKit action. Close OTP Harbor between checks.

| Sandbox permission | Host action | Expected Security settings behavior |
| --- | --- | --- |
| Standard bundle | Absent | Settings identifies the missing host action and links to setup. |
| Denied for one launch with `--system-no-talk-name=org.freedesktop.PolicyKit1` | Absent | Settings identifies the missing sandbox permission and links to setup. |
| Standard bundle | Installed | With a working agent and Secret portal, the authentication method is selectable. Enrollment and unlock prompt through the host agent. |

For local testing, build the bundle and optionally package the bundled policy
as a Debian host package. Its action can coexist with the native OTP Harbor
installer's action.

```bash
metadata=$(bash platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh)
bundle="artifacts/flatpak/$(python3 -c 'import json, sys; print(json.load(sys.stdin)["file"])' <<< "$metadata")"
bash platforms/linux/distribution/flathub/scripts/Test-OtpHarborFlatpakBundle.sh "$bundle"
policy=$(bash platforms/linux/scripts/packaging/New-OtpHarborPolkitPackage.sh)
printf 'Flatpak %s\nHost policy %s\n' "$bundle" "$policy"
```

On Ubuntu, Debian, or antiX, install the printed `.deb` with `sudo apt install`
using its local path. Install the `.flatpak` as your regular user. Sign in to an
active local desktop session with a PolicyKit agent and Secret portal. Use a
test vault, leave **App Lock** enabled, and select **Linux secure authentication**
in **Settings → Security**. Verify that the host authentication dialog appears
in front of Settings on antiX/IceWM, and that any subsequent keyring prompt is
accessible. Verify that restarting the app shows a fresh host prompt, that
completing it opens the vault, and that cancelling it leaves the vault locked
with master-password recovery available. The host
policy ships as XML inside the architecture-independent `.deb` and can be
installed by an administrator on other PolicyKit-based distributions.

Run these checks from the same graphical session that launches OTP Harbor if
the setting shows that Linux secure authentication is unavailable.

```bash
app=io.github.legends.otp-harbor
flatpak info --user --show-permissions "$app//local-validation"
pkaction --action-id "$app.flatpak.unlock"
gdbus call --session --dest org.freedesktop.portal.Desktop \
  --object-path /org/freedesktop/portal/desktop \
  --method org.freedesktop.DBus.Properties.Get org.freedesktop.portal.Secret version
```

- The bundle should show `org.freedesktop.PolicyKit1=talk` under
  `[System Bus Policy]`. One-launch overrides appear in `/.flatpak-info` inside
  that launch. `flatpak info` shows the installed bundle's permissions.
- `pkaction` should print `io.github.legends.otp-harbor.flatpak.unlock`. If the
  action is missing, verify that `sudo apt install "$policy"` completed on the
  host and rerun `pkaction`.
- The Secret portal version should be at least `1`. `ServiceUnknown` means the
  desktop portal service is unavailable on the session bus. Check the host's
  `xdg-desktop-portal` package and its Secret backend, such as `gnome-keyring`.
  Sign out and back in after installing the missing components. The
  [portal configuration guide](https://flatpak.github.io/xdg-desktop-portal/docs/configuration-file.html)
  covers backend selection when the desktop portal is present and the Secret
  interface is missing.

## Submission preparation

### Before releasing the desktop tag

1. Run **Start desktop release** on `master`. Merge its AppStream PR through
   the usual review and checks. The merge automatically starts **Release OTP
   Harbor** in approval mode. The release checks that the first AppStream entry
   matches the desktop version before reserving a candidate. The Flatpak manifest
   builds the executable with that version from the tagged source.
2. When dependencies change, refresh `nuget-sources.json` from Linux with
   `python3 build/scripts/validation/update_flatpak_nuget_sources.py`. Include the
   resulting pins in the release commit along with `global.json` and the
   corresponding SDK checksums. The archive fallback uses the architecture's pin.
3. Keep the default AppStream screenshot on the public product site. Open the
   exact URL from the metainfo and confirm the current desktop screenshot loads.

### Build and check the released source

Run on each native architecture. Use a local stable desktop tag whose first
AppStream release matches the tag. A validation build uses the tag's source,
metadata, SDK pin, and offline package list even if the checkout has local edits.
On Ubuntu, run the following from the release checkout to install the tools,
the recipe's SDK and runtime, and `org.flatpak.Builder` for the Flathub linter.

```bash
sudo apt-get update &&
  sudo apt-get install -y flatpak flatpak-builder ostree appstream desktop-file-utils &&
  flatpak remote-add --user --if-not-exists flathub https://flathub.org/repo/flathub.flatpakrepo &&
  recipe=$(flatpak-builder --show-manifest platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.yml) &&
  read -r runtime sdk platform < <(python3 -c 'import json, sys; m = json.load(sys.stdin); print(m["runtime"], m["sdk"], m["runtime-version"])' <<< "$recipe") &&
  flatpak install --user flathub "$runtime//$platform" "$sdk//$platform" org.flatpak.Builder
```

Set `release_tag` to the new desktop tag before pasting the build block. The
first build fills the local builder cache.

```bash
release_tag=vX.Y.Z
builder=platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh
bash "$builder" --tag "$release_tag" &&
  result=$(bash "$builder" --tag "$release_tag" --offline --rebuild) &&
  bundle="artifacts/flatpak/$(python3 -c 'import json, sys; print(json.load(sys.stdin)["file"])' <<< "$result")" &&
  bash platforms/linux/distribution/flathub/scripts/Test-OtpHarborFlatpakBundle.sh "$bundle" --lint
```

`--offline --rebuild` reruns Flatpak Builder with downloads disabled and the
source cache intact. An unchanged verified bundle is otherwise reused.
The bundle check imports the artifact and checks its SHA-256 and OSTree commit
against the receipt. It verifies the desktop entry, 256×256 icon, AppStream,
launcher, installed helpers, update mode, sandbox permissions and bundled
host PolicyKit action. Use `--without-system-authentication` for archived
bundles that omit the permission, or `--system-authentication` for older opt-in
bundles that predate the bundled policy. `--lint` also runs the Flathub
AppStream linter and may require network access.

### Run the installed bundle on a test desktop

Use a dedicated Linux test account with synthetic vault data. Flatpak branches
of the same app ID share application data. Install the bundle from the previous
step on the test account and run the installed sandbox checks.

```bash
flatpak install --user --bundle "$bundle"
smoke=platforms/linux/distribution/flathub/scripts/Test-OtpHarborFlatpakSession.sh
bash "$smoke"
bash "$smoke" --keyring
flatpak run io.github.legends.otp-harbor//local-validation
```

1. Enroll automatic opening through the desktop keyring and restart. Confirm the
   synthetic vault opens. Close the app and run the command below to make the
   Secret portal unavailable for that launch. Confirm the app prompts for the
   master password and opens the same vault with it. Restart normally afterward.

   ```bash
   flatpak run --command=env io.github.legends.otp-harbor//local-validation \
     DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent/otp-harbor-validation-bus \
     /app/bin/otp-harbor
   ```

2. On a desktop with a camera, clear any saved Camera portal decision for this
   test app in the desktop's Flatpak permissions UI before each run. Run
   `bash "$smoke" --camera-denied` and deny the request. Run
   `bash "$smoke" --camera-capture` and grant it. Open QR scanning in the app
   and confirm a synthetic QR code is decoded. The helper uses the Camera portal
   and receives PNG frames over the portal's PipeWire connection.
3. Export and restore a synthetic encrypted `.otphbp` backup using the native
   file chooser. Check the [migration steps](../../../../docs/RECOVERY.md#migrate-between-native-linux-and-flatpak)
   and confirm the destination vault is independent. The sandbox stores the vault
   and its backups in `~/.var/app/io.github.legends.otp-harbor/data/otp-harbor/`,
   preferences in `config/otp-harbor/`, and logs in `.local/state/otp-harbor/logs/`
   under the same app directory.
4. Open **Settings → About** and confirm the software updates card is hidden.
   Flatpak enforces its update policy after loading configuration and environment
   overrides. The app's direct update service exits before fetching an update
   feed or downloading a package in this mode.

Flathub submission PRs must be opened manually by the maintainer. The latest published Flathub generative-AI policy forbids AI-generated or AI-assisted manifests and automation of Flathub submission PRs. Any AI-assisted upstream metadata must be disclosed as applicable.

Reference: https://docs.flathub.org/docs/for-app-authors/requirements
