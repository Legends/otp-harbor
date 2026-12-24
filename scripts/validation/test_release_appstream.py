from datetime import date
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / 'scripts/release/shared'
sys.path.insert(0, str(TOOLS))
import dispatch_appstream_release as handoff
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

    def test_ci_routes_only_generated_appstream_updates_to_focused_validation(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)

            def git(*args):
                return subprocess.check_output(
                    ['git', '-c', 'user.name=CI test', '-c', 'user.email=ci-test@example.invalid',
                     '-c', 'commit.gpgsign=false', *args], cwd=root, text=True,
                ).strip()

            def scope(event, before=''):
                return subprocess.check_output(
                    [sys.executable, ROOT / 'scripts/validation/application_ci_scope.py', event, before],
                    cwd=root, text=True,
                ).strip()

            git('init', '-q', '-b', 'master')
            tools = root / 'scripts/release/shared'
            tools.mkdir(parents=True)
            for name in ('release_plan.py', 'release_appstream.py'):
                shutil.copyfile(TOOLS / name, tools / name)
            metainfo = root / appstream.METAINFO
            metainfo.parent.mkdir(parents=True)
            metainfo.write_text(HISTORY, encoding='utf-8')
            git('add', '.')
            git('commit', '-qm', 'Published metadata')
            base = git('rev-parse', 'HEAD')
            git('switch', '-qc', 'appstream')
            generated = appstream.prepare_release(HISTORY, NEXT, date(2026, 12, 24))
            metainfo.write_text(generated, encoding='utf-8')
            git('commit', '-qam', 'Prepare next AppStream release')
            self.assertEqual('appstream', scope('push', base))
            self.assertEqual('application', scope('push', '0' * 40))
            git('switch', '-q', 'master')
            git('merge', '-q', '--no-ff', 'appstream')
            self.assertEqual('appstream', scope('pull_request'))

            parent = git('rev-parse', 'HEAD')
            newer = appstream.prepare_release(generated, '3.0.15', date(2026, 12, 24))
            metainfo.write_text(newer.replace('Reviewed release notes.', 'Modified old release notes.'),
                                encoding='utf-8')
            git('commit', '-qam', 'Also change historical AppStream metadata')
            self.assertEqual('application', scope('push', parent))
            parent = git('rev-parse', 'HEAD')
            metainfo.write_text(appstream.prepare_release(
                metainfo.read_text(encoding='utf-8'), '3.0.16', date(2026, 12, 25)), encoding='utf-8')
            (root / 'application.cs').write_text('class Application {}\n', encoding='utf-8')
            git('add', '.')
            git('commit', '-qm', 'Prepare release and update application')
            self.assertEqual('application', scope('push', parent))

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
        launch = prepare.split('  start_release:', 1)[1]
        self.assertIn("needs.prepare.outputs.changed == 'false'", launch)
        self.assertIn('github.event.pull_request.merged == true', launch)
        self.assertIn('github.event.pull_request.head.repo.full_name == github.repository', launch)
        self.assertIn('github.event.pull_request.merge_commit_sha', launch)
        self.assertIn('GH_TOKEN: ${{ github.token }}', launch)
        self.assertNotIn('secrets.', launch)


class AppStreamHandoffTests(unittest.TestCase):
    SOURCE = 'a' * 40

    def setUp(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.addCleanup(os.chdir, Path.cwd())
        os.chdir(root)
        appstream.METAINFO.parent.mkdir(parents=True)
        appstream.METAINFO.write_text(HISTORY, encoding='utf-8')
        self.summary = root / 'summary.md'
        self.event = root / 'event.json'
        self.environ = {'GITHUB_REPOSITORY': handoff.REPOSITORY, 'GITHUB_REF': 'refs/heads/master',
                        'GITHUB_STEP_SUMMARY': str(self.summary), 'GITHUB_EVENT_PATH': str(self.event)}
        self.files = [{'filename': appstream.METAINFO.as_posix(), 'status': 'modified'}]

    def merge_event(self, *, action='closed', **overrides):
        self.event.write_text(json.dumps({'action': action, 'pull_request': {
            'number': 119, 'merged': True, 'merge_commit_sha': self.SOURCE, 'base': {'ref': 'master'},
            'head': {'ref': f'{handoff.BRANCH_PREFIX}all/v{CURRENT}', 'repo': {'full_name': handoff.REPOSITORY}},
            **overrides,
        }}), encoding='utf-8')
        return self.environ | {'GITHUB_EVENT_NAME': 'pull_request'}

    def dispatch(self, environment, commands, *, files=None, source=SOURCE):
        responses = {'gh': json.dumps([self.files if files is None else files]), 'git': source + '\n'}

        def result(args, **options):
            self.assertTrue(options['text'])
            commands.append(args)
            return responses[args[0]]

        with patch.object(handoff.subprocess, 'check_output', side_effect=result), \
             patch.object(handoff.subprocess, 'run', side_effect=lambda args, **_: commands.append(args)):
            handoff.dispatch(environment)

    def test_approval_mode_for_both_launch_paths(self):
        for scope, environment in (
            ('desktop', self.environ | {'GITHUB_EVENT_NAME': 'workflow_dispatch', 'RELEASE_SCOPE': 'desktop',
                                       'DESKTOP_TAG': f'v{CURRENT}', 'GITHUB_SHA': self.SOURCE}),
            ('all', self.merge_event()),
        ):
            with self.subTest(scope=scope):
                commands = []
                self.dispatch(environment, commands)
                self.assertEqual(commands[-1], [
                    'gh', 'workflow', 'run', 'release.yml', '--repo', handoff.REPOSITORY, '--ref', 'master',
                    '-f', f'scope={scope}', '-f', f'desktop_version={CURRENT}', '-f', 'android_version=auto',
                    '-f', 'mode=approval', '-f', 'store_action=prepare',
                ])
                if scope == 'all':
                    self.assertIn(f'repos/{handoff.REPOSITORY}/pulls/119/files', commands[0])
                self.assertIn(f'Started the {scope} release', self.summary.read_text(encoding='utf-8'))

    def test_rejects_unmerged_cross_repo_and_unrelated_branches(self):
        for overrides in (
            {'merged': False},
            {'action': 'edited'},
            {'base': {'ref': 'feature/review'}},
            {'head': {'ref': f'{handoff.BRANCH_PREFIX}desktop/v{CURRENT}', 'repo': {'full_name': 'fork/otp-harbor'}}},
            {'head': {'ref': 'docs/appstream', 'repo': {'full_name': handoff.REPOSITORY}}},
        ):
            with self.subTest(overrides=overrides):
                commands = []
                with self.assertRaises(ValueError):
                    self.dispatch(self.merge_event(**overrides), commands)
                self.assertEqual(commands, [])

    def test_rejects_mobile_scope_and_android_tags(self):
        for branch in (f'mobile/v{CURRENT}', f'all/android-v{CURRENT}'):
            with self.subTest(branch=branch):
                environment = self.merge_event(head={
                    'ref': handoff.BRANCH_PREFIX + branch, 'repo': {'full_name': handoff.REPOSITORY},
                })
                commands = []
                with self.assertRaisesRegex(ValueError, 'requires desktop or combined scope'):
                    self.dispatch(environment, commands)
                self.assertFalse(any(args[:3] == ['gh', 'workflow', 'run'] for args in commands))

    def test_checks_only_appstream_changes_and_exact_merged_source_before_dispatch(self):
        for options in (
            {'files': self.files + [{'filename': '.github/workflows/release.yml', 'status': 'modified'}]},
            {'source': 'b' * 40},
        ):
            with self.subTest(options=options):
                commands = []
                with self.assertRaises(ValueError):
                    self.dispatch(self.merge_event(), commands, **options)
                self.assertFalse(any(args[:3] == ['gh', 'workflow', 'run'] for args in commands))

    def test_checks_the_planned_version_against_appstream_before_dispatch(self):
        environment = self.merge_event(head={
            'ref': f'{handoff.BRANCH_PREFIX}all/v{NEXT}', 'repo': {'full_name': handoff.REPOSITORY},
        })
        commands = []
        with self.assertRaisesRegex(ValueError, 'planned desktop version is 3.0.14'):
            self.dispatch(environment, commands)
        self.assertFalse(any(args[:3] == ['gh', 'workflow', 'run'] for args in commands))


if __name__ == '__main__':
    unittest.main()
