import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from xml.etree import ElementTree


ROOT = Path(__file__).resolve().parents[3]
APP_ID = "io.github.legends.otp-harbor"
REGISTRATION = Path("platforms/linux/scripts/testing/ubuntu-vm/register-avalonia-vm-desktop.py")
TEMPLATE = Path(f"platforms/linux/packaging/flatpak/{APP_ID}.desktop")


class LinuxDesktopEntryTests(unittest.TestCase):
    def test_vm_build_registers_shared_identity_and_published_artwork(self):
        with tempfile.TemporaryDirectory(prefix="otp-harbor icon test ") as temporary:
            repo = Path(temporary).resolve()
            for source in (REGISTRATION, TEMPLATE, Path("Directory.Build.props")):
                target = repo / source
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / source, target)

            framework = ElementTree.parse(repo / "Directory.Build.props").findtext("./PropertyGroup/OtpHarborTargetFramework")
            output = repo / f"src/ui/OtpHarbor.UI.Avalonia.Desktop/bin/Release/{framework}"
            app = output / "TOTP.UI.Avalonia.Desktop"
            icon = output / "Assets/Icons/app-128.png"
            icon.parent.mkdir(parents=True)
            app.touch(mode=0o755)
            artwork = (ROOT / "src/ui/OtpHarbor.UI.Avalonia.Desktop/Assets/Icons/app-128.png").read_bytes()
            icon.write_bytes(artwork)
            data_home = repo / "user data"
            command = [sys.executable, str(repo / REGISTRATION), "Release", str(repo / "SDK & runtime")]
            environment = {**os.environ, "XDG_DATA_HOME": str(data_home)}
            result = subprocess.run(command, env=environment, check=True, capture_output=True, text=True)
            entry = data_home / "applications" / TEMPLATE.name
            text = entry.read_text(encoding="utf-8")

            self.assertEqual(str(app), result.stdout.strip())
            self.assertIn("StartupWMClass=TOTP.UI.Avalonia.Desktop\n", text)
            self.assertIn(f"Icon={APP_ID}\n", text)
            self.assertIn('SDK & runtime" "', text)
            self.assertIn('TOTP.UI.Avalonia.Desktop"\n', text)
            self.assertNotIn("Exec=otp-harbor\n", text)
            self.assertEqual(artwork, (data_home / f"icons/hicolor/128x128/apps/{APP_ID}.png").read_bytes())

            original_stamp = entry.stat().st_mtime_ns
            subprocess.run(command, env=environment, check=True, capture_output=True, text=True)
            self.assertEqual(original_stamp, entry.stat().st_mtime_ns)
