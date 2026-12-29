import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import textwrap
import unittest
import zipfile

from check_version_consistency import FLATPAK_ARCHES, verify_flatpak_runtime_packs
from dotnet_runtime_policy import (
    DEPS, RUNTIME_CONFIG, check_android, package_documents, parse_desktop_payload,
    security_policy,
)


class RuntimePolicyTests(unittest.TestCase):
    @unittest.skipUnless(shutil.which("pwsh"), "PowerShell release tooling is unavailable")
    def test_desktop_workflow_passes_each_package_as_one_argument(self):
        repository = Path(__file__).resolve().parents[3]
        workflow = (repository / ".github/workflows/reusable-desktop-package.yml").read_text()
        step = workflow.split("      - name: Audit the runtime in the packaged desktop artifacts\n", 1)[1]
        run = step.split("\n      - name:", 1)[0].split("        run: |\n", 1)[1]
        version = "3.0.12"
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            script = root / "runtime-audit.ps1"
            script.write_text(textwrap.dedent(run), encoding="utf-8")
            receiver = root / "build/scripts/validation/dotnet_runtime_policy.py"
            receiver.parent.mkdir(parents=True)
            receiver.write_text("import json, sys\nprint(json.dumps(sys.argv[1:]))\n", encoding="utf-8")
            for rid, names in (
                ("win-x64", [f"OTP-Harbor-windows-x64-{version}.zip"]),
                ("linux-x64", [f"OTP-Harbor-linux-x64-{version}.tar.gz", f"otp-harbor_{version}_amd64.deb"]),
            ):
                with self.subTest(rid=rid):
                    result = subprocess.run(
                        ["pwsh", "-NoProfile", "-File", str(script)], cwd=root,
                        env=os.environ | {"RELEASE_RUNTIME": rid, "RELEASE_VERSION": version},
                        capture_output=True, text=True, check=True,
                    )
                    self.assertEqual(["--rid", rid, "--packages", *(f"release-assets/{name}" for name in names)],
                                     json.loads(result.stdout))

    @unittest.skipUnless(sys.platform == "linux", "The SDK resolver runs on Linux")
    def test_linux_launcher_reuses_the_cached_pin_when_path_sdk_is_stale(self):
        root = Path(__file__).resolve().parents[3]
        version = json.loads((root / "global.json").read_text())["sdk"]["version"]
        with tempfile.TemporaryDirectory() as temporary:
            home = Path(temporary)
            path_bin = home / "bin"
            legacy = home / ".local/share/otp-harbor/dotnet" / version
            cached = home / ".cache/otp-harbor/dotnet" / version
            for directory, output in ((path_bin, "0.0.1"), (legacy, version)):
                directory.mkdir(parents=True)
                executable = directory / "dotnet"
                executable.write_text(f"#!/bin/sh\necho {output}\n")
                executable.chmod(0o755)
            env = dict(os.environ, HOME=temporary, DOTNET_ROOT=str(path_bin),
                       XDG_CACHE_HOME=str(home / ".cache"), PATH=f"{path_bin}:/usr/bin:/bin")
            command = ["bash", root / "build/scripts/common/resolve-linux-sdk.sh", "--offline"]
            result = subprocess.run(command, env=env, capture_output=True, text=True, check=True)
            self.assertEqual(str(cached), result.stdout.strip())
            self.assertFalse(legacy.exists())
            legacy.mkdir(parents=True)
            (legacy / "old-sdk-marker").touch()
            result = subprocess.run(command, env=env, capture_output=True, text=True, check=True)
            self.assertEqual(str(cached), result.stdout.strip())
            self.assertFalse(legacy.exists())
            self.assertEqual(1, len(list(cached.parents[1].glob(f"legacy-sdk-cache.*/dotnet/{version}/old-sdk-marker"))))
            (cached / "dotnet").unlink()
            result = subprocess.run(command, env=env, capture_output=True, text=True)
            self.assertNotEqual(0, result.returncode)
            self.assertIn("--offline", result.stderr)

    def test_linux_vm_and_local_flatpak_sdk_pin_matches_global_json(self):
        root = Path(__file__).resolve().parents[3]
        version = json.loads((root / "global.json").read_text())["sdk"]["version"]
        for rid in FLATPAK_ARCHES.values():
            with self.subTest(rid=rid):
                digest, archive = (root / f"build/scripts/common/{rid}-sdk.sha512").read_text().split()
                self.assertRegex(digest, r"^[0-9a-f]{128}$")
                self.assertEqual(f"dotnet-sdk-{version}-{rid}.tar.gz", archive)

    def test_flatpak_runtime_packs_must_match_the_sdk_release_on_each_arch(self):
        release = {"runtime": {"version": "10.0.16"}, "aspnetcore-runtime": {"version": "10.0.16"}}
        sources = [
            {"dest-filename": f"{package}.runtime.{rid}.10.0.16.nupkg", "only-arches": [arch]}
            for arch, rid in FLATPAK_ARCHES.items()
            for package in ("microsoft.netcore.app", "microsoft.aspnetcore.app")
        ]
        verify_flatpak_runtime_packs(sources, release)
        sources[-1]["dest-filename"] = sources[-1]["dest-filename"].replace("10.0.16", "10.0.15")
        with self.assertRaisesRegex(ValueError, "aspnetcore.*linux-arm64.*aarch64"):
            verify_flatpak_runtime_packs(sources, release)

    def test_pinned_sdk_must_include_at_least_the_latest_security_runtime(self):
        releases = {"releases": [
            {"security": True, "runtime": {"version": "10.0.0-rc.2"}},
            {"security": True, "runtime": {"version": "10.0.15"}, "sdk": {"version": "10.0.404"}},
            {"security": True, "runtime": {"version": "10.0.16"}, "sdks": [{"version": "10.0.405"}]},
            {"security": False, "runtime": {"version": "10.0.17"}, "sdk": {"version": "10.0.406"}},
        ]}
        self.assertEqual((10, 0, 16), security_policy(releases, "10.0.405"))
        with self.assertRaisesRegex(ValueError, "10.0.16 or later"):
            security_policy(releases, "10.0.404")

    def test_actual_msix_rejects_vulnerable_runtime_and_inconsistent_metadata(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "test.msix"
            for runtime, pack, error in (
                ("10.0.16", "10.0.16", None),
                ("10.0.15", "10.0.15", "10.0.16 or later"),
                ("10.0.16", "10.0.15", "inconsistent"),
            ):
                with zipfile.ZipFile(path, "w") as archive:
                    archive.writestr(RUNTIME_CONFIG, json.dumps({"runtimeOptions": {"includedFrameworks": [
                        {"name": "Microsoft.NETCore.App", "version": runtime},
                    ]}}))
                    archive.writestr(DEPS, json.dumps({"libraries": {f"runtimepack.Microsoft.NETCore.App.Runtime.win-x64/{pack}": {}}}))
                documents = package_documents(path)
                if error:
                    with self.assertRaisesRegex(ValueError, error):
                        parse_desktop_payload(documents, "win-x64", (10, 0, 16), path.name)
                else:
                    parse_desktop_payload(documents, "win-x64", (10, 0, 16), path.name)

    def test_android_checks_both_rids(self):
        downloads = [
            {"name": f"Microsoft.NETCore.App.Runtime.NativeAOT.{rid}", "version": "[10.0.16, 10.0.16]"}
            for rid in ("android-arm64", "android-x64")
        ]
        assets = {"targets": {"net10.0-android36.0/android-arm64": {}, "net10.0-android36.0/android-x64": {}},
                  "project": {"frameworks": {"net10.0-android36.0": {"downloadDependencies": downloads}}}}
        check_android(assets, (10, 0, 16))
        downloads[1]["version"] = "[10.0.15, 10.0.15]"
        with self.assertRaisesRegex(ValueError, "android-x64 uses runtime 10.0.15"):
            check_android(assets, (10, 0, 16))


if __name__ == "__main__":
    unittest.main()
