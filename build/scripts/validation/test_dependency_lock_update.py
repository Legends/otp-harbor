import base64
import json
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import dependency_lock_update as locks


REPO = "Legends/otp-harbor"
HEAD = "a" * 40
BRANCH = "dependabot/nuget/desktop/example"
LOCK = "src/ui/OtpHarbor.UI.Avalonia.Desktop/packages.store-win-x64.lock.json"


def pull(head=HEAD, branch=BRANCH, repository=REPO):
    return {"state": "open", "number": 89, "user": {"login": "dependabot[bot]"},
            "head": {"sha": head, "ref": branch, "repo": {"full_name": repository}},
            "base": {"ref": "master", "repo": {"full_name": REPO}}}


def entry(path=LOCK):
    document = {"version": 1, "dependencies": {"net10.0-windows10.0.19041.0": {}}}
    return {"path": path, "contents": base64.b64encode(json.dumps(document).encode()).decode()}


class DependencyLockUpdateTests(unittest.TestCase):
    def test_selects_only_same_repository_dependabot_prs(self):
        self.assertEqual(HEAD, locks.validate_pull(pull(), REPO)["head"])
        for invalid in (pull(repository="fork/otp-harbor"), pull(branch="master"), pull(head="master")):
            with self.assertRaises(ValueError):
                locks.validate_pull(invalid, REPO)

    def test_requires_complete_dependency_only_changes(self):
        files = [{"status": "modified", "filename": "src/shared/OtpHarbor.Core/OtpHarbor.Core.csproj"}]
        locks.validate_changes(files, 1)
        with self.assertRaises(ValueError):
            locks.validate_changes(files, 2)
        with self.assertRaises(ValueError):
            locks.validate_changes([{"status": "modified", "filename": ".github/workflows/release.yml"}], 1)

    def test_artifact_cannot_write_source_or_an_untracked_lock(self):
        self.assertEqual([entry()], locks.validate_entries([entry()], {LOCK}))
        for bad in ([entry(), entry()], [entry("../global.json")], [entry("src/shared/OtpHarbor.Core/packages.lock.json")]):
            with self.assertRaises(ValueError):
                locks.validate_entries(bad, {LOCK})

    def test_sdk_pin_writer_requires_both_official_archives(self):
        version = "10.0.405"
        files = [
            {"rid": rid, "hash": "a" * 128,
             "url": f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{version}/dotnet-sdk-{version}-{rid}.tar.gz"}
            for rid in locks.SDK_ARCHES
        ]
        metadata = {"releases": [{"sdks": [{"version": version, "files": files}]}]}
        pins = locks.sdk_pin_entries(version, metadata, locks.SDK_PINS)
        self.assertEqual(locks.SDK_PINS, {pin["path"] for pin in pins})
        with self.assertRaises(ValueError):
            locks.validate_entries(pins, locks.SDK_PINS)
        files[0]["url"] = files[0]["url"].replace("builds.dotnet.microsoft.com", "example.test")
        with self.assertRaisesRegex(ValueError, "No verified Microsoft SDK archive"):
            locks.sdk_pin_entries(version, metadata, locks.SDK_PINS)

    def test_rejects_moved_pr_before_trying_to_write(self):
        args = SimpleNamespace(artifact=Path("lock.json"), root=Path("."), repository=REPO,
                               number=89, expected_head=HEAD, branch=BRANCH)
        with (patch.object(Path, "stat", return_value=SimpleNamespace(st_size=1024)),
              patch.object(Path, "read_text", return_value=json.dumps([entry()])),
              patch.object(locks, "git_names", return_value={LOCK}),
              patch.object(locks, "api", return_value=pull(head="b" * 40)),
              patch.object(locks.subprocess, "check_output") as write):
            with self.assertRaisesRegex(ValueError, "PR head moved"):
                locks.publish(args)
            write.assert_not_called()

    def test_write_uses_expected_head_and_only_validated_locks(self):
        args = SimpleNamespace(artifact=Path("locks.json"), root=Path("."), repository=REPO,
                               number=89, expected_head=HEAD, branch=BRANCH)
        response = {"data": {"createCommitOnBranch": {"commit": {"url": "https://example.test/commit"}}}}
        with (patch.object(Path, "stat", return_value=SimpleNamespace(st_size=1024)),
              patch.object(Path, "read_text", return_value=json.dumps([entry()])),
              patch.object(locks, "git_names", return_value={LOCK}),
              patch.object(locks, "api", return_value=pull()),
              patch.object(locks.subprocess, "check_output", return_value=json.dumps(response)) as write):
            locks.publish(args)
        request = json.loads(write.call_args.kwargs["input"])["variables"]["input"]
        self.assertEqual(HEAD, request["expectedHeadOid"])
        self.assertEqual(BRANCH, request["branch"]["branchName"])
        self.assertEqual([entry()], request["fileChanges"]["additions"])


if __name__ == "__main__":
    unittest.main()
