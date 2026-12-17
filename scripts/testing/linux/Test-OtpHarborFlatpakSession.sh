#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help ]]; then
    printf 'Usage: bash %s [--keyring | --camera-denied | --camera-capture]\n' "${BASH_SOURCE[0]}"
    exit 0
fi
if (( $# > 1 )); then
    printf 'Specify one optional session check. See --help.\n' >&2
    exit 2
fi

ref=io.github.legends.otp-harbor//local-validation
no_bus=DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent/otp-harbor-validation-bus

case ${1:-} in
    '')
        flatpak run --command=sh "$ref" -eu -c '
            app_dir="$HOME/.var/app/$FLATPAK_ID"
            test "$XDG_CONFIG_HOME" = "$app_dir/config"
            test "$XDG_DATA_HOME" = "$app_dir/data"
            test "$XDG_STATE_HOME" = "$app_dir/.local/state"
        '
        flatpak run "$ref" --m3-native-probe
        status=$(flatpak run --command=env "$ref" "$no_bus" /app/libexec/otp-harbor-camera | od -An -tu1)
        [[ ${status//[[:space:]]/} == 3 ]] || { printf 'Camera did not report an unavailable portal.\n' >&2; exit 1; }
        printf 'Verified sandbox XDG roots, packaged native libraries, and camera behavior without a portal.\n'
        ;;
    --keyring)
        direct_service=$(flatpak run --command=gdbus "$ref" call --session \
            --dest org.freedesktop.DBus --object-path /org/freedesktop/DBus \
            --method org.freedesktop.DBus.NameHasOwner org.freedesktop.secrets)
        [[ $direct_service == '(false,)' ]] || { printf 'Sandbox can see the host Secret Service.\n' >&2; exit 1; }
        timeout --kill-after=5s 45s flatpak run "$ref" --linux-keyring-probe
        timeout --kill-after=5s 45s flatpak run --command=env "$ref" "$no_bus" /app/bin/otp-harbor \
            --linux-keyring-probe unavailable
        printf 'Verified synthetic Secret portal store, lookup, delete, and unavailable capability.\n'
        ;;
    --camera-denied|--camera-capture)
        # Check the helper's protocol with a deadline. Keep the captured frame in memory.
        python3 - "$ref" "$1" <<'PY'
import struct
import subprocess
import sys

ref, check = sys.argv[1:]
command = ["timeout", "--kill-after=5s", "90s", "flatpak", "run",
           "--command=/app/libexec/otp-harbor-camera", ref]
with subprocess.Popen(command, stdout=subprocess.PIPE) as camera:
    try:
        status = camera.stdout.read(1)
        expected = b"\x01" if check == "--camera-denied" else b"\x00"
        if status != expected:
            names = {b"\x00": "ready", b"\x01": "denied", b"\x02": "no camera",
                     b"\x03": "portal unavailable", b"\x04": "unexpected failure"}
            raise SystemExit(f"Camera reported {names.get(status, 'no response')}.")
        if check == "--camera-capture":
            header = camera.stdout.read(4)
            if len(header) != 4:
                raise SystemExit("Camera ended before the frame header.")
            length = struct.unpack("<I", header)[0]
            if not 8 <= length <= 16 * 1024 * 1024:
                raise SystemExit(f"Invalid camera frame length {length}.")
            frame = camera.stdout.read(length)
            if len(frame) != length or not frame.startswith(b"\x89PNG\r\n\x1a\n"):
                raise SystemExit("Camera did not deliver a complete PNG frame.")
    finally:
        camera.terminate()
print(f"Verified {check[2:].replace('-', ' ')}.")
PY
        ;;
    *) printf 'Unknown check: %s. See --help.\n' "$1" >&2; exit 2 ;;
esac
