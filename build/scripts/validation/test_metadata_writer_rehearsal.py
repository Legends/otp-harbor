"""Use local Git refs and a mocked REST API to exercise draft probe cleanup."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

PROBE = Path(__file__).resolve().parents[3] / "build/scripts/orchestration/Test-MetadataWriter.sh"

MOCK_GH = """#!/usr/bin/env bash
set -eu
case "$*" in
    'auth setup-git') ;;
    'api repos/Legends/otp-harbor '*) echo true ;;
    'api --method POST repos/Legends/otp-harbor/pulls '*)
        git --git-dir="$PROBE_REMOTE" show-ref --verify --quiet \
            refs/heads/automation/metadata-writer-probe-123-1
        touch "$PROBE_STATE"
        [[ "$DROP_RESPONSE" != 1 ]] || exit 1
        echo 42 ;;
    'api repos/Legends/otp-harbor/pulls/42 '*) echo true ;;
    'api --method GET repos/Legends/otp-harbor/pulls '*)
        if [[ -f "$PROBE_STATE" ]]; then echo 42; fi ;;
    'api --method PATCH repos/Legends/otp-harbor/pulls/42 '*)
        rm -- "$PROBE_STATE" ;;
    *) exit 99 ;;
esac
"""


class MetadataWriterRehearsalTests(unittest.TestCase):
    def test_scratch_state_is_removed_even_after_lost_create_response(self):
        for event, drop, code in (("workflow_dispatch", "0", 0), ("workflow_dispatch", "1", 1),
                                  ("pull_request", "0", 1)):
            with self.subTest(event=event, drop=drop), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                remote = root / "remote"
                work = root / "checkout"
                mock = root / "gh"
                state = root / "draft"
                summary = root / "summary"
                mock.write_text(MOCK_GH)
                mock.chmod(0o700)

                def git(*args):
                    return subprocess.check_output(["git", *args], cwd=root, stderr=subprocess.PIPE, timeout=15)

                git("init", "--bare", "--initial-branch=master", str(remote))
                git("clone", str(remote), str(work))
                git("-C", str(work), "-c", "user.name=Tester", "-c", "user.email=test@example.invalid",
                    "commit", "--allow-empty", "-m", "Initial commit")
                git("-C", str(work), "push", "origin", "master")
                before = git("--git-dir", str(remote), "show-ref")
                (work / "docs" / "release").mkdir(parents=True)

                env = dict(os.environ, PATH=f"{root}{os.pathsep}{os.environ['PATH']}",
                           GH_TOKEN="disposable-fixture", GITHUB_REPOSITORY="Legends/otp-harbor",
                           GITHUB_REF="refs/heads/master", GITHUB_EVENT_NAME=event, GITHUB_RUN_ID="123",
                           GITHUB_RUN_ATTEMPT="1", GITHUB_STEP_SUMMARY=str(summary),
                           PROBE_STATE=str(state), PROBE_REMOTE=str(remote), DROP_RESPONSE=drop)
                result = subprocess.run(["bash", str(PROBE)], cwd=work, env=env, capture_output=True, timeout=30)
                self.assertEqual(code, result.returncode, result.stderr.decode(errors="replace"))
                self.assertFalse(state.exists())
                self.assertEqual(before, git("--git-dir", str(remote), "show-ref"))
                self.assertEqual(code == 0, summary.exists())
                if code == 0:
                    self.assertIn("repository administrator role for the credential: true", summary.read_text())


if __name__ == "__main__":
    unittest.main()
