import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location("release_plan", ROOT / "build/scripts/release/release_plan.py")
plan = importlib.util.module_from_spec(spec)
spec.loader.exec_module(plan)


class ReleasePlanTests(unittest.TestCase):
    def test_local_preview_uses_independent_tags_and_leaves_checkout_untouched(self):
        preview = ROOT / "build/scripts/release/local_release_preview.py"
        with tempfile.TemporaryDirectory() as directory:
            def git(*args):
                return subprocess.check_output(["git", "-C", directory, *args], text=True).strip()

            git("init", "--quiet")
            git("-c", "user.name=Release Test", "-c", "user.email=release@example.test",
                "-c", "commit.gpgsign=false", "commit", "--allow-empty", "--quiet", "-m", "Fixture")
            git("tag", "--no-sign", "v4.0.5")
            git("tag", "--no-sign", "android-v3.0.7")
            refs = git("show-ref")
            for platform, channel, expected in (
                ("android", "github", "3.0.8"), ("android", "project-fdroid", "3.0.8"),
                ("windows", "microsoft-store", "4.0.6"), ("linux", "github", "4.0.6"),
            ):
                with self.subTest(platform=platform, channel=channel):
                    result = subprocess.check_output(
                        [sys.executable, "-I", "-B", preview, platform, channel, "auto"],
                        cwd=directory, text=True,
                    )
                    payload = json.loads(result)
                    self.assertEqual(expected, payload["previewVersion"])
                    self.assertEqual(git("rev-parse", "HEAD"), payload["sourceCommit"])
                    self.assertFalse(payload["productionEligible"])

            for channel, version, diagnostic in (
                ("microsoft-store", "auto", "unavailable"), ("github", "3.0.7", "occupied"),
            ):
                with self.subTest(channel=channel, version=version):
                    result = subprocess.run(
                        [sys.executable, "-I", "-B", preview, "android", channel, version],
                        cwd=directory, capture_output=True, text=True,
                    )
                    self.assertEqual(2, result.returncode)
                    self.assertIn(diagnostic, result.stderr)
            self.assertEqual(refs, git("show-ref"))
            self.assertEqual("", git("status", "--porcelain"))

    def make(self, **changes):
        args = dict(scope="all", desktop="auto", android="auto", mode="approval", store_action="prepare",
                    source="a" * 40, ref="refs/heads/master", occupied=["v3.9.9", "v3.10.0", "android-v3.0.6"],
                    run_id="123", attempt="1")
        return plan.make_plan(**(args | changes))

    def test_bridge_requires_explicit_desktop_approval_and_never_store_submission(self):
        explicit = dict(scope="desktop", desktop="3.10.1", prepare_bridge=True)
        self.assertTrue(self.make(**explicit)["prepareBridge"])
        self.assertNotIn("prepareBridge", self.make())
        for invalid in ({"mode": "validate"}, {"mode": "automatic", "automatic_enabled": True},
                        {"scope": "all"}, {"store_action": "submit"}, {"desktop": "auto"}):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                self.make(**(explicit | invalid))

    def test_scopes_and_independent_versions(self):
        for scope, platforms, desktop, android in (
            ("all", ["windows", "linux", "android"], "3.10.1", "3.0.7"),
            ("desktop", ["windows", "linux"], "3.10.1", None),
            ("mobile", ["android"], None, "3.0.7"),
        ):
            with self.subTest(scope=scope):
                result = self.make(scope=scope)
                self.assertEqual(platforms, result["platforms"])
                self.assertEqual(desktop, result["desktopVersion"])
                self.assertEqual(android, result["androidVersion"])
                self.assertEqual("a" * 40, result["sourceCommit"])
                self.assertEqual(["macos", "ios"], result["disabledPlatforms"])

    def test_explicit_major_and_minor(self):
        result = self.make(desktop="4.0.0", android="3.1.0")
        self.assertEqual("4.0.0", result["desktopVersion"])
        self.assertEqual("3.1.0", result["androidVersion"])

    def test_future_platform_requires_explicit_implementation(self):
        for scope in ("macos", "ios", "windows", "", "ALL"):
            with self.subTest(scope=scope), self.assertRaises(ValueError):
                self.make(scope=scope)

    def test_future_activation_joins_only_its_reviewed_group(self):
        with patch.dict(plan.PLATFORMS['macos'], production=True):
            self.assertIn('macos', self.make(scope='desktop')['platforms'])
            self.assertNotIn('macos', self.make(scope='mobile')['platforms'])

    def test_invalid_or_conflicting_policy(self):
        for changes in (
            {"source": "master"}, {"ref": "refs/heads/untrusted"}, {"mode": "automatic"},
            {"mode": "validate", "store_action": "submit"}, {"scope": "mobile", "store_action": "submit"},
            {"scope": "desktop", "android": "4.0.0"}, {"scope": "mobile", "desktop": "4.0.0"},
            {"desktop": "3.10.0"}, {"desktop": "2.0.0"}, {"android": "3.0.6"},
            {"desktop": "v4.0.0"}, {"android": "4.0.0-rc1"}, {"desktop": "04.0.0"},
            {"run_id": "1\nmalicious"}, {"store_action": "delete"}, {"mode": "bypass"},
        ):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                self.make(**changes)

    def test_validate_is_not_promotable_and_automatic_needs_policy(self):
        self.assertFalse(self.make(mode="validate")["productionEligible"])
        self.assertTrue(self.make(mode="automatic", automatic_enabled=True)["productionEligible"])
        self.assertFalse(self.make(mode='validate', ref='refs/heads/codex/review')['productionEligible'])

    def test_strict_tags_preserve_historical_namespaces(self):
        for tag in ("v3.0.0-rc1", "v1.0.0.0", "v03.0.0", "android-v3.0.0\n", "v３.0.0", "v3.0.0;echo"):
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                plan.stable_tag(tag)

    def test_pending_tags_drafts_and_candidate_reservations(self):
        occupied = plan.occupied_versions(
            [{"ref": "refs/tags/v3.0.5"}], [{"tag_name": "android-v3.0.6", "draft": True}],
            [{"name": "release-plan-v3.0.6-android-v3.0.7-123-1"},
             {"name": "validation-plan-v9.0.0-none-124-1"}])
        self.assertEqual("3.0.7", plan.resolve_version("auto", "desktop", occupied))
        self.assertEqual("3.0.8", plan.resolve_version("auto", "android", occupied))

    def test_gate_rejects_required_skip_failure_cancellation_missing_or_extra(self):
        for state in ("failure", "skipped", "cancelled", "", "unknown"):
            with self.subTest(state=state), self.assertRaises(ValueError):
                plan.check_gate({"shared": state, "android": "skipped"}, ["shared"], ["android"])
        for results in ({}, {"shared": "success", "extra": "success"}, {"shared": "success", "android": "failure"}):
            with self.subTest(results=results), self.assertRaises(ValueError):
                plan.check_gate(results, ["shared"], ["android"])
        plan.check_gate({"shared": "success", "android": "skipped"}, ["shared"], ["android"])


if __name__ == "__main__":
    unittest.main()
