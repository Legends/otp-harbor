from datetime import date
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / 'scripts/release/shared'
sys.path.insert(0, str(TOOLS))
import release_appstream as appstream


CURRENT = '3.0.13'
NEXT = '3.0.14'
HISTORY = f'''<?xml version="1.0" encoding="UTF-8"?>
<!-- The release generator preserves upstream comments. -->
<component type="desktop-application">
  <id>{appstream.COMPONENT_ID}</id>
  <releases>
    <release version="{CURRENT}" date="2026-12-23">
      <description><p>Reviewed release notes.</p></description>
      <url type="details">{appstream.RELEASE_URL}{CURRENT}</url>
    </release>
    <release version="3.0.12" date="2026-12-22"/>
  </releases>
</component>
'''


class AppStreamReleaseTests(unittest.TestCase):
    def test_preparation_preserves_history_line_endings_and_reviewed_notes(self):
        original = HISTORY.replace('\n', '\r\n')
        prepared = appstream.prepare_release(original, NEXT, date(2026, 12, 24))
        entry = (f'    <release version="{NEXT}" date="2026-12-24">\r\n'
                 f'      <url type="details">{appstream.RELEASE_URL}{NEXT}</url>\r\n'
                 '    </release>\r\n')
        self.assertIn(f'<releases>\r\n{entry}', prepared)
        self.assertEqual(prepared.replace(entry, '', 1), original)
        self.assertEqual(appstream.prepare_release(prepared, NEXT, date(2026, 12, 25)), prepared)
        self.assertEqual(appstream.prepare_release(original, CURRENT, date(2026, 12, 25)), original)

    def test_check_rejects_stale_version_matching_entry_out_of_order_or_invalid_metadata(self):
        for xml, planned in (
            (HISTORY, NEXT),
            (HISTORY, '3.0.12'),
            (HISTORY.replace('date="2026-12-23"', 'date="2026-02-31"', 1), CURRENT),
            (HISTORY.replace(f'/tag/v{CURRENT}', '/tag/v3.0.12', 1), CURRENT),
            (HISTORY.replace('version="3.0.12"', f'version="{CURRENT}"', 1), CURRENT),
        ):
            with self.subTest(planned=planned, xml=xml), self.assertRaises(ValueError):
                appstream.check_release(xml, planned)

    def test_preparation_rejects_downgrade_and_noncanonical_version(self):
        with self.assertRaisesRegex(ValueError, 'refusing to insert older release'):
            appstream.prepare_release(HISTORY, '3.0.12', date(2026, 12, 24))
        with self.assertRaisesRegex(ValueError, 'canonical stable'):
            appstream.prepare_release(HISTORY, 'android-v3.0.14', date(2026, 12, 24))

    def test_release_plan_check_fails_until_the_file_has_been_prepared(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            plan = root / 'release-plan.json'
            plan.write_text(json.dumps({'desktopVersion': NEXT, 'androidVersion': '3.0.6'}), encoding='utf-8')
            metainfo = root / 'metainfo.xml'
            metainfo.write_text(HISTORY, encoding='utf-8')
            command = [sys.executable, str(TOOLS / 'release_appstream.py'), '--plan', str(plan), '--metainfo', str(metainfo)]
            stale = subprocess.run(command, capture_output=True, text=True)
            self.assertEqual(stale.returncode, 1)
            self.assertIn('the planned desktop version is 3.0.14', stale.stderr)
            self.assertEqual(metainfo.read_text(encoding='utf-8'), HISTORY)
            subprocess.run(command + ['--prepare'], check=True, capture_output=True)
            subprocess.run(command, check=True, capture_output=True)

    def test_workflow_requires_appstream_before_reservation_and_prepares_via_protected_pr(self):
        workflows = ROOT / '.github/workflows'
        release = (workflows / 'release.yml').read_text(encoding='utf-8')
        gate = release.split('      - name: Require matching desktop AppStream', 1)[1]
        self.assertLess(gate.index('release_appstream.py --plan release-plan.json'),
                        gate.index('Reserve candidate versions'))
        self.assertIn("if: inputs.scope != 'mobile' && inputs.mode != 'validate' && !inputs.prepare_bridge",
                      gate.split('      - name: Reserve candidate versions', 1)[0])
        prepare = (workflows / 'prepare-desktop-appstream.yml').read_text(encoding='utf-8')
        self.assertIn("github.repository == 'Legends/otp-harbor' && github.ref == 'refs/heads/master'", prepare)
        self.assertIn('environment: public-release-metadata', prepare)
        self.assertIn('gh pr create', prepare)
        self.assertNotIn('HEAD:master', prepare)
        self.assertNotIn('uses: ./.github/workflows/reusable-promote.yml', prepare)


if __name__ == '__main__':
    unittest.main()
