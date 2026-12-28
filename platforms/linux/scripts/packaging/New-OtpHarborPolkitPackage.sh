#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help ]]; then
    printf 'Usage: bash %s\nBuilds an optional host PolicyKit .deb for the local Flatpak.\n' "${BASH_SOURCE[0]}"
    exit 0
fi
if (( $# )); then
    printf 'This script takes no arguments. See --help.\n' >&2
    exit 2
fi

repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../../.." && pwd)
app=io.github.legends.otp-harbor
version=$(python3 - "$repo/platforms/linux/packaging/flatpak/$app.metainfo.xml" <<'PY'
import re
import sys
from xml.etree import ElementTree

release = ElementTree.parse(sys.argv[1]).find("releases/release")
version = release.get("version") if release is not None else None
if not version or not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
    raise SystemExit("Expected a stable version in the upstream AppStream file.")
print(version)
PY
)
output="$repo/artifacts/flatpak"
mkdir -p -- "$output"
workspace=$(mktemp -d)
pending=
trap 'rm -rf -- "$workspace"; if [[ -n "$pending" ]]; then rm -f -- "$pending"; fi' EXIT
root="$workspace/root"
actions="$root/usr/share/polkit-1/actions"
mkdir -p -- "$root/DEBIAN" "$actions"
policy="$actions/$app.flatpak.policy"

# Use the existing reviewed defaults and translations with a separate action so both packages can coexist.
sed "s/id=\"$app\.unlock\"/id=\"$app.flatpak.unlock\"/" \
    "$repo/platforms/linux/packaging/auth/$app.policy" > "$policy"
grep -Fq "<action id=\"$app.flatpak.unlock\">" "$policy"
chmod 0644 "$policy"

cat > "$root/DEBIAN/control" <<EOF
Package: otp-harbor-flatpak-polkit
Version: $version
Architecture: all
Section: admin
Priority: optional
Maintainer: OTP Harbor maintainers
Depends: polkitd | policykit-1
Description: Optional host PolicyKit policy for OTP Harbor Flatpak
 Registers the OTP Harbor Flatpak's unlock action for the active desktop user.
EOF

package="otp-harbor-flatpak-polkit_${version}_all.deb"
dpkg-deb --root-owner-group --build "$root" "$workspace/$package" >&2
pending=$(mktemp -- "$output/.polkit-package.XXXXXXXX")
cp -- "$workspace/$package" "$pending"
mv -f -- "$pending" "$output/$package"
printf '%s\n' "$output/$package"
