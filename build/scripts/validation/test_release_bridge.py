"""Verify bridge preparation, recovery verification, and later feed carry with synthetic keys."""
import base64
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]
SCRIPTS = Path("build/scripts")
SHARED = SCRIPTS / "release"
STORE_VERSION = Path("platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1")
UPDATE_URL = "https://github.com/Legends/otp-harbor/releases/latest/download/appcast-v3.xml"

MOCK_GH = """#!/usr/bin/env python3
import hashlib
import json
import os
from pathlib import Path
import shutil
import sys

args = sys.argv[1:]
bridge = Path(os.environ["MOCK_BRIDGE"])
if args == ["api", "repos/Legends/otp-harbor/releases/tags/v3.0.6"]:
    names = ("appcast-v2.xml", "appcast-v2.xml.signature",
             "release-artifacts-v2.json", "release-artifacts-v2.json.signature")
    assets = [{"name": name, "size": (bridge / name).stat().st_size,
               "digest": "sha256:" + hashlib.sha256((bridge / name).read_bytes()).hexdigest()} for name in names]
    print(json.dumps({"tag_name": "v3.0.6", "draft": False, "prerelease": False,
                      "immutable": os.environ.get("TEST_MUTABLE") != "1", "assets": assets}))
elif args[:3] == ["release", "download", "v3.0.6"]:
    name = args[args.index("--pattern") + 1]
    shutil.copyfile(bridge / name, Path(args[args.index("--dir") + 1]) / name)
else:
    raise SystemExit(99)
"""


class BridgeTests(unittest.TestCase):
    def test_pages_keeps_exact_bridge_tag_after_later_release(self):
        names = [{"name": "appcast-v2.xml"}, {"name": "appcast-v2.xml.signature"}]
        with tempfile.TemporaryDirectory() as directory:
            fixture = Path(directory) / "releases.json"
            for tags, expected in ((["v3.0.5"], "v3.0.5"),
                                   (["v3.0.6", "v3.0.5", "v3.0.7"], "v3.0.6"),
                                   (["v3.0.5", "v3.0.7"], None)):
                fixture.write_text(json.dumps([{"tag_name": tag, "draft": False, "assets": names}
                                               for tag in tags]), encoding="utf-8")
                result = subprocess.run(["pwsh", "-NoProfile", "-File", str(ROOT / SHARED / "netsparkle" / "Select-PublishedUpdateFeed.ps1"),
                                         "-ReleasesJsonPath", str(fixture), "-BridgeTag", "v3.0.6"],
                                        capture_output=True, text=True, timeout=15)
                if expected is None:
                    self.assertNotEqual(0, result.returncode)
                else:
                    self.assertEqual(0, result.returncode, result.stderr)
                    self.assertEqual(expected, result.stdout.strip())

    @unittest.skipUnless(sys.platform == "linux" and shutil.which("netsparkle-generate-appcast"),
                         "Requires the pinned signing tool on Linux")
    def test_prepare_bridge_then_carry_legacy_feed_without_original_key(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            shutil.copytree(ROOT / SCRIPTS, root / SCRIPTS)
            (root / STORE_VERSION.parent).mkdir(parents=True)
            shutil.copyfile(ROOT / STORE_VERSION, root / STORE_VERSION)
            (root / "docs/release").mkdir(parents=True)
            (root / "bin").mkdir()
            mock = root / "bin/gh"
            mock.write_text(MOCK_GH, encoding="utf-8")
            mock.chmod(0o700)

            def invoke(*args, env=None, success=True):
                result = subprocess.run(args, cwd=root, env=env, capture_output=True, timeout=90)
                if success is None:
                    return result
                self.assertEqual(success, result.returncode == 0,
                                 f"Synthetic {Path(args[0]).name} fixture returned {result.returncode}")
                return result.stdout

            def generate_key():
                pem = root / "synthetic.pem"
                invoke("openssl", "genpkey", "-algorithm", "Ed25519", "-out", str(pem))
                private = invoke("openssl", "pkey", "-in", str(pem), "-outform", "DER")[-32:]
                public = invoke("openssl", "pkey", "-in", str(pem), "-pubout", "-outform", "DER")[-32:]
                pem.unlink()
                return tuple(base64.b64encode(value).decode("ascii") for value in (public, private))

            original_public, original_private = generate_key()
            next_public, next_private = generate_key()
            (root / "docs/release/netsparkle-transition.json").write_text(json.dumps({
                "schemaVersion": 1, "state": "bridge", "bridgeTag": "v3.0.6",
                "originalPublicKey": original_public, "replacementPublicKey": next_public,
            }), encoding="utf-8")
            invoke("git", "init", "--initial-branch=master")
            invoke("git", "-c", "user.name=Tester", "-c", "user.email=test@example.invalid",
                   "commit", "--allow-empty", "-m", "Synthetic bridge source")
            commit = invoke("git", "rev-parse", "HEAD").decode("ascii").strip()
            env = dict(os.environ, PATH=f"{root / 'bin'}{os.pathsep}{os.environ['PATH']}",
                       GITHUB_REPOSITORY="Legends/otp-harbor", GITHUB_REF="refs/heads/master",
                       GITHUB_OUTPUT=str(root / "outputs"), RUNNER_TEMP=str(root),
                       NETSPARKLE_PUBLIC_KEY=original_public, NETSPARKLE_PRIVATE_KEY=original_private,
                       NETSPARKLE_NEXT_PUBLIC_KEY=next_public, NETSPARKLE_NEXT_PRIVATE_KEY=next_private)
            env.pop("GH_TOKEN", None)
            env.pop("GITHUB_TOKEN", None)
            assets = root / "release-assets"

            def package(number, key):
                assets.mkdir()
                settings = root / "appsettings.json"
                settings.write_text(json.dumps({"AutoUpdate": {
                    "AppcastUrl": UPDATE_URL.replace("v3.xml", "v2.xml"),
                    "PublicKey": original_public, "Enabled": False,
                    "DistributionMode": "direct", "Channel": "stable",
                }}), encoding="utf-8")
                invoke("pwsh", "-NoProfile", "-File", str(SHARED / "Set-PackageUpdatePolicy.ps1"),
                       "-PackageDirectory", str(root), "-DistributionMode", "direct", "-Channel", "stable",
                       "-AppcastUrl", UPDATE_URL, "-UpdatePublicKey", key)
                config = settings.read_bytes()
                with tarfile.open(assets / f"OTP-Harbor-linux-x64-{number}.tar.gz", "w:gz") as archive:
                    info = tarfile.TarInfo("./appsettings.json")
                    info.size = len(config)
                    archive.addfile(info, io.BytesIO(config))
                (assets / f"otp-harbor_{number}_amd64.deb").write_bytes(b"synthetic Debian fixture")

            def prepare(number, *extra, success=True):
                result = invoke("pwsh", "-NoProfile", "-File", str(SHARED / "Prepare-DesktopReleaseMetadata.ps1"),
                                "-ReleaseTag", f"v{number}", "-SourceCommit", commit, *extra, env=env, success=None)
                output = result.stderr.decode(errors="replace")
                for value in (original_private, next_private, original_public, next_public):
                    output = output.replace(value, "[synthetic key]")
                self.assertEqual(success, result.returncode == 0, f"Synthetic preparation {number}: {output}")
                return output

            package("3.0.6", next_public)
            prepare("3.0.6", "-PrepareBridge")
            bridge = root / "retained-bridge"
            assets.rename(bridge)
            env.update(MOCK_BRIDGE=str(bridge))
            del env["NETSPARKLE_PUBLIC_KEY"], env["NETSPARKLE_PRIVATE_KEY"]
            package("3.0.7", next_public)
            prepare("3.0.7")
            for name in ("appcast-v2.xml", "appcast-v2.xml.signature"):
                self.assertEqual((bridge / name).read_bytes(), (assets / name).read_bytes())
            self.assertNotEqual((bridge / "appcast-v3.xml").read_bytes(), (assets / "appcast-v3.xml").read_bytes())
            env["TEST_MUTABLE"] = "1"
            self.assertIn("verified immutable bridge release", prepare("3.0.7", success=False))


if __name__ == "__main__":
    unittest.main()
