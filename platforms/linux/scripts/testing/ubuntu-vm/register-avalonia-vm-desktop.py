#!/usr/bin/env python3
"""Install the OTP Harbor desktop launcher and icon for the signed-in VM user."""

import os
from pathlib import Path
import re
import sys
import tempfile
from xml.etree import ElementTree


def desktop_argument(value):
    # Exec has its own quoting rules, applied after the desktop entry's escaping.
    quoted = re.sub(r'([\\`"$])', r"\\\1", value.replace("%", "%%"))
    return '"' + quoted.replace("\\", "\\\\") + '"'


def install_file(path, content):
    if path.is_file() and path.read_bytes() == content:
        return

    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as temporary:
        temporary_path = Path(temporary.name)
    try:
        temporary_path.write_bytes(content)
        temporary_path.chmod(0o644)
        temporary_path.replace(path)
    finally:
        temporary_path.unlink(missing_ok=True)


def main(configuration, dotnet_root):
    repo = Path(__file__).resolve().parents[5]
    framework = ElementTree.parse(repo / "Directory.Build.props").findtext("./PropertyGroup/OtpHarborTargetFramework")
    if not framework:
        raise SystemExit("Cannot find the OTP Harbor target framework.")

    output = repo / "src/ui/OtpHarbor.UI.Avalonia.Desktop" / "bin" / configuration / framework
    app = output / "TOTP.UI.Avalonia.Desktop"
    if not app.is_file() or not os.access(app, os.X_OK):
        raise SystemExit(f"Build OTP Harbor before registering the VM desktop entry. Missing executable {app}")
    icon = (output / "Assets/Icons/app-128.png").read_bytes()

    template = repo / "platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.desktop"
    app_id = template.stem
    launcher = "env " + desktop_argument(f"DOTNET_ROOT={dotnet_root}") + " " + desktop_argument(str(app))
    overrides = {"Exec": launcher, "StartupWMClass": app.name}
    lines = template.read_text(encoding="utf-8").splitlines()
    for index, line in enumerate(lines):
        key, _, _ = line.partition("=")
        if key in overrides:
            lines[index] = f"{key}={overrides[key]}"
    desktop = "\n".join(lines) + "\n"

    data_home = Path(os.environ.get("XDG_DATA_HOME", ""))
    if not data_home.is_absolute():
        data_home = Path.home() / ".local/share"
    install_file(data_home / "icons/hicolor/128x128/apps" / f"{app_id}.png", icon)
    install_file(data_home / "applications" / template.name, desktop.encode("utf-8"))
    print(app)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("Debug", "Release"):
        raise SystemExit("Usage: register-avalonia-vm-desktop.py <Debug|Release> <dotnet-root>")
    main(sys.argv[1], sys.argv[2])
