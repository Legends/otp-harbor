# Set up Linux system authentication

## Install the PolicyKit action

For an OTP Harbor Flatpak that includes the PolicyKit action file, open Terminal
on the Linux computer and paste this block. It requires administrator access
and a writable `/usr/share/polkit-1/actions` directory.

```bash
app=io.github.legends.otp-harbor
policy="$app.flatpak.policy"
deployment=$(flatpak info --show-location "$app//stable") &&
  sudo install -o root -g root -m 0644 \
    "$deployment/files/share/otp-harbor/polkit/$policy" \
    "/usr/share/polkit-1/actions/$policy" &&
  pkaction --action-id "$app.flatpak.unlock"
```

When it prints `io.github.legends.otp-harbor.flatpak.unlock`, reopen OTP Harbor and enable **Linux secure authentication** in **Settings → Security**.

For the local test build, replace `//stable` with `//local-validation`. If your distribution uses a different policy directory or makes `/usr` read-only, use its method for installing PolicyKit actions. Unlock requires a desktop PolicyKit agent and a working Secret portal.

## Allow PolicyKit access

Close and reopen OTP Harbor. If Settings still says that PolicyKit access is missing, run this in Terminal and reopen OTP Harbor.

```bash
flatpak override --user --system-talk-name=org.freedesktop.PolicyKit1 io.github.legends.otp-harbor
```
