#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help ]]; then
    printf 'Usage: bash %s BUNDLE [--lint] [--system-authentication | --without-system-authentication]\n' "${BASH_SOURCE[0]}"
    printf 'Use either authentication flag to validate an older bundle without a packaged host action.\n'
    exit 0
fi
if (( $# < 1 )) || [[ ! -f "$1" ]]; then
    printf 'Provide a Flatpak bundle. See --help.\n' >&2
    exit 2
fi

bundle=$(realpath -- "$1")
shift
lint=false
policy_mode=current
for option in "$@"; do
    case "$option" in
        --lint) lint=true ;;
        --system-authentication) policy_mode=legacy-with-permission ;;
        --without-system-authentication) policy_mode=legacy-without-permission ;;
        *) printf 'Unknown option %s. See --help.\n' "$option" >&2; exit 2 ;;
    esac
done
app=io.github.legends.otp-harbor
guide="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../../packaging/flatpak" && pwd)/SYSTEM_AUTHENTICATION.md"
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
repo="$scratch/repo"
ostree --repo="$repo" init --mode=archive
flatpak build-import-bundle "$repo" "$bundle"
ref=$(ostree --repo="$repo" refs)
if [[ ! "$ref" =~ ^app/io\.github\.legends\.otp-harbor/(x86_64|aarch64)/local-validation$ ]]; then
    printf 'Unexpected app ref in bundle: %s\n' "$ref" >&2
    exit 1
fi
commit=$(ostree --repo="$repo" rev-parse "$ref")
if [[ -f "$bundle.build-info" ]]; then
    read -r expected_hash expected_commit < "$bundle.build-info"
    if [[ $(sha256sum < "$bundle" | cut -d' ' -f1) != "$expected_hash" || "$commit" != "$expected_commit" ]]; then
        printf 'Bundle SHA-256 or OSTree commit differs from the build receipt.\n' >&2
        exit 1
    fi
fi
checkout="$scratch/checkout"
ostree --repo="$repo" checkout --user-mode "$commit" "$checkout"

files="$checkout/files"
desktop="$files/share/applications/$app.desktop"
metainfo="$files/share/metainfo/$app.metainfo.xml"
icon="$files/share/icons/hicolor/256x256/apps/$app.png"
for path in bin/otp-harbor libexec/otp-harbor-camera lib/otp-harbor/TOTP.UI.Avalonia.Desktop; do
    if [[ ! -x "$files/$path" ]]; then
        printf 'Missing executable /app/%s\n' "$path" >&2
        exit 1
    fi
done
if [[ -e "$files/bin/secret-tool" || -L "$files/bin/secret-tool" ]]; then
    printf 'The Flatpak unexpectedly bundles secret-tool.\n' >&2
    exit 1
fi

python3 - "$app" "$checkout" "$desktop" "$metainfo" "$icon" "$policy_mode" "$guide" <<'PY'
import configparser
import json
import re
import struct
import subprocess
import sys
from pathlib import Path
from xml.etree import ElementTree

app, checkout, desktop, metainfo, icon, policy_mode, guide = sys.argv[1:]
root = Path(checkout)
metadata = configparser.ConfigParser(interpolation=None)
metadata.optionxform = str
metadata.read(root / "metadata", encoding="utf-8")
context = dict(metadata["Context"])
sockets = set(context.pop("sockets").strip(";").split(";"))
# Older Flatpak emits x11 alongside fallback-x11 in the exported metadata.
if sockets - {"x11"} != {"wayland", "fallback-x11"} or context != {"shared": "ipc;", "devices": "dri;"}:
    raise SystemExit("Bundle context differs from the upstream permission policy.")
for section in ("Session Bus Policy", "Environment"):
    if section in metadata and metadata[section]:
        raise SystemExit(f"Unexpected Flatpak overrides in [{section}].")
expected_system_bus = {} if policy_mode == "legacy-without-permission" else {"org.freedesktop.PolicyKit1": "talk"}
system_bus = dict(metadata["System Bus Policy"]) if "System Bus Policy" in metadata else {}
if system_bus != expected_system_bus:
    raise SystemExit("Bundle system bus access differs from the requested PolicyKit mode.")
if policy_mode == "current":
    policy_path = root / "files/share/otp-harbor/polkit" / f"{app}.flatpak.policy"
    actions = ElementTree.parse(policy_path).getroot().findall("action")
    if len(actions) != 1 or actions[0].attrib != {"id": f"{app}.flatpak.unlock"}:
        raise SystemExit("Expected only the OTP Harbor Flatpak unlock action.")
    if actions[0].find("annotate") is not None:
        raise SystemExit("Unexpected annotation on the bundled PolicyKit action.")
    defaults = actions[0].find("defaults")
    expected_defaults = {"allow_any": "no", "allow_inactive": "no", "allow_active": "auth_self"}
    if defaults is None or len(defaults) != len(expected_defaults) or {
        node.tag: node.text for node in defaults
    } != expected_defaults:
        raise SystemExit("The host policy must require active local user authentication.")

    guide_text = Path(guide).read_text(encoding="utf-8")
    setup = re.search(r"^## Install the PolicyKit action\n[^#]*?```bash\n(.*?)\n```", guide_text, re.M | re.S)
    if setup is None:
        raise SystemExit("The short setup guide is missing its policy installation command.")
    command = setup.group(1)
    subprocess.run(["bash", "-n"], input=command, text=True, check=True)
    deploy_dir = policy_path.parent.relative_to(root).as_posix()
    required = (
        f'app={app}',
        'policy="$app.flatpak.policy"',
        'flatpak info --show-location "$app//stable"',
        "sudo install -o root -g root -m 0644",
        f'"$deployment/{deploy_dir}/$policy"',
        '"/usr/share/polkit-1/actions/$policy"',
        'pkaction --action-id "$app.flatpak.unlock"',
    )
    if any(fragment not in command for fragment in required):
        raise SystemExit("The short setup guide does not match the packaged PolicyKit action.")
if metadata["Application"]["name"] != app or metadata["Application"]["command"] != "otp-harbor":
    raise SystemExit("Incorrect Flatpak app ID or launcher.")

entry = configparser.ConfigParser(interpolation=None)
entry.read(desktop, encoding="utf-8")
if entry["Desktop Entry"]["icon"] != app or entry["Desktop Entry"]["exec"] != "otp-harbor":
    raise SystemExit("Incorrect desktop launcher or icon ID.")
component = ElementTree.parse(metainfo).getroot()
if component.findtext("id") != app or component.findtext("launchable") != f"{app}.desktop":
    raise SystemExit("AppStream component ID and desktop launcher must match the app ID.")
with open(icon, "rb") as image:
    header = image.read(24)
if header[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", header[16:24]) != (256, 256):
    raise SystemExit("Expected a 256×256 PNG icon.")

settings = json.loads((root / "files/lib/otp-harbor/appsettings.json").read_text(encoding="utf-8-sig"))
update = settings["AutoUpdate"]
if update["DistributionMode"] != "package-manager" or update["Enabled"] is not False:
    raise SystemExit("Flatpak must use package-manager updates.")
PY

desktop-file-validate "$desktop"
appstreamcli validate --no-net --pedantic "$metainfo"
if [[ $lint == true ]]; then
    flatpak run --command=flatpak-builder-lint --filesystem="$scratch:ro" org.flatpak.Builder appstream "$metainfo"
fi
printf 'Verified %s at %s\n' "$ref" "$commit"
