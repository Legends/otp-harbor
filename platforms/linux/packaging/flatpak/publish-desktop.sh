#!/usr/bin/env bash
set -euo pipefail

: "${OTP_HARBOR_RID:?Set the .NET runtime identifier in Flatpak build options}"
destination="${FLATPAK_DEST:?Run this script in the Flatpak build}/lib/otp-harbor"
project=src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj
metainfo=platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.metainfo.xml

# Use the release version recorded alongside the source being built.
version=$(python3 - "$metainfo" <<'PY'
import sys
from xml.etree import ElementTree

release = ElementTree.parse(sys.argv[1]).find("releases/release")
if release is None or not release.get("version"):
    raise SystemExit("The AppStream file must declare a desktop release version.")
print(release.attrib["version"])
PY
)

dotnet restore "$project" -p:RuntimeIdentifier="$OTP_HARBOR_RID" -p:Configuration=Release \
    -p:SelfContained=true -p:NuGetAudit=false --source "$PWD/nuget-sources"
dotnet publish "$project" -c Release -r "$OTP_HARBOR_RID" --self-contained true --no-restore \
    -p:Version="$version" -o "$destination"

# Use the wrapper built against this Freedesktop SDK for ARM64.
if [[ "$OTP_HARBOR_RID" == linux-arm64 ]]; then
    install -m755 "$FLATPAK_DEST/lib/libOpenCvSharpExtern.so" "$destination/libOpenCvSharpExtern.so"
fi
"$destination/TOTP.UI.Avalonia.Desktop" --m3-native-probe

# Flatpak handles package updates through its own update channel.
python3 - "$destination/appsettings.json" <<'PY'
import json
import sys
from pathlib import Path

path = Path(sys.argv[1])
settings = json.loads(path.read_text(encoding="utf-8-sig"))
settings["AutoUpdate"]["DistributionMode"] = "package-manager"
settings["AutoUpdate"]["Enabled"] = False
path.write_text(json.dumps(settings, indent=2) + "\n", encoding="utf-8")
PY
