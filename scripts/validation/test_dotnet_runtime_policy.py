import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from dotnet_runtime_policy import (
    DEPS, RUNTIME_CONFIG, check_android, package_documents, parse_desktop_payload,
    security_policy,
)


class RuntimePolicyTests(unittest.TestCase):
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
