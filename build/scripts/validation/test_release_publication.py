from contextlib import chdir
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch
import zipfile

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'build/scripts/orchestration'))
sys.path.insert(0, str(ROOT / 'platforms/windows/distribution/microsoft-store/scripts'))
import github_release as publication
import release_notes
import verify_legacy_assets
import store_monitor
import submit_latest_store as latest_store


class LatestStoreTests(unittest.TestCase):
    def setUp(self):
        source = "a" * 40
        self.digest = "b" * 64
        self.release = dict(tag_name="v3.0.17", published_at="2026-12-26", draft=False, prerelease=False,
                            body=f"Candidate `123-1` · source `{source}` · SHA-256 `{self.digest}`\n")
        self.run_info = dict(path=".github/workflows/release.yml", head_branch="master", head_sha=source,
                             event="workflow_dispatch")
        self.artifact = dict(id=45, name="release-candidate-123-1", expired=False, workflow_run={"id": 123})
        self.github = Mock()
        self.github.tagsource.return_value = source

    def discover(self):
        self.github.api.side_effect = [
            [self.release, self.release | {"tag_name": "android-v4.0.0"}, self.release | {"tag_name": "v4.0.0", "draft": True},
             self.release | {"tag_name": "v4.0.0-rc1"}, self.release | {"tag_name": "v3.0.9"}],
            self.run_info, {"jobs": [{"name": "publish_desktop / promote", "conclusion": "success"}]},
            {"artifacts": [self.artifact]},
        ]
        return latest_store.latest_desktop(self.github)

    def test_selects_latest_desktop_and_rechecks_approved_identity(self):
        release = self.discover()
        self.assertEqual("v3.0.17", release["tag"])
        plan = dict(sourceCommit=self.run_info["head_sha"], desktopVersion="3.0.17", workflowRunId="123",
                    workflowRunAttempt="1", mode="approval", productionEligible=True, platforms=["windows"])
        latest_store.verify_release(release, plan, self.digest)
        for change in ({"mode": "validate"}, {"mode": "automatic"}, {"prepareBridge": True},
                       {"desktopVersion": "3.0.18"}, {"workflowRunAttempt": "2"}, {"productionEligible": False}):
            with self.subTest(change=change), self.assertRaises(ValueError):
                latest_store.verify_release(release, plan | change, self.digest)
        with self.assertRaises(ValueError):
            latest_store.verify_release(release, plan, "c" * 64)

    def test_expired_artifact_and_moved_tag_stop_without_falling_back(self):
        self.artifact["expired"] = True
        with self.assertRaisesRegex(ValueError, "expired"):
            self.discover()
        self.github.tagsource.return_value = "b" * 40
        with self.assertRaisesRegex(ValueError, "source differ"):
            self.discover()

    def test_dispatch_requires_configuration_and_no_prior_store_state(self):
        release = self.discover()
        workflow = {"content": "c3RvcmUtbGF0ZXN0"}
        variables = {"variables": [{"name": "STORE_TENANT_ID"}, {"name": "STORE_CLIENT_ID"}]}
        secrets = {"secrets": [{"name": "STORE_CLIENT_SECRET"}]}
        with patch.object(latest_store.subprocess, "run") as dispatch, patch.object(latest_store, "latest_records") as records:
            self.github.api.side_effect = [workflow, variables, {"secrets": []}]
            with self.assertRaisesRegex(ValueError, "STORE_CLIENT_SECRET"):
                latest_store.request_submission(self.github, release)
            self.github.api.side_effect = [workflow, variables, secrets]
            records.return_value = {"123-1": (56, 77, {"state": "submitted"})}
            with self.assertRaisesRegex(ValueError, "already exists"):
                latest_store.request_submission(self.github, release)
            dispatch.assert_not_called()
            self.github.api.side_effect = [workflow, variables, secrets]
            records.return_value = {}
            latest_store.request_submission(self.github, release)
            dispatch.assert_called_once_with(["gh", "workflow", "run", "release-recovery.yml", "--repo", "Legends/otp-harbor",
                "--ref", "master", "-f", "target=store-latest", "-f", "original_run_id=123",
                "-f", "candidate_artifact_id=45", "-f", f"candidate_sha256={self.digest}"], check=True)


class GitHubApiTests(unittest.TestCase):
    def test_release_body_round_trips_under_a_windows_legacy_code_page(self):
        body = 'Importación mejorada\n\nCandidate `123-1` · source `abc` · SHA-256 `def`\n'
        response = json.dumps({'body': body}, ensure_ascii=False).encode('utf-8')

        def gh_reply(args, *, text=False, encoding=None, **_):
            output = response.decode(encoding or 'cp1252') if text or encoding else response
            return subprocess.CompletedProcess(args, 0, output)

        with patch.object(publication.subprocess, 'run', side_effect=gh_reply):
            github = publication.GitHub('Legends/otp-harbor')
            release = github.api('GET', 'releases/tags/android-v3.0.7')
        self.assertEqual(body, release['body'])

    def test_ref_creation_reports_status_without_echoing_response_details(self):
        response = subprocess.CompletedProcess([], 1, b'private response body', b'gh: private error detail (HTTP 403)\n')
        with patch.object(publication.subprocess, 'run', return_value=response):
            github = publication.GitHub('Legends/otp-harbor')
            with self.assertRaises(publication.Conflict) as failure:
                github.api('POST', 'git/refs', {'ref': 'refs/tags/android-v3.0.7', 'sha': 'a' * 40})
        self.assertIn('could not create the release tag (HTTP 403)', str(failure.exception))
        self.assertIn('Contents and Workflows write permissions', str(failure.exception))
        self.assertNotIn('private', str(failure.exception))

    def test_only_http_404_can_be_treated_as_an_absent_ref(self):
        github = publication.GitHub('Legends/otp-harbor')
        path = 'git/ref/tags/android-v3.0.7'
        not_found = subprocess.CompletedProcess([], 1, b'', b'gh: Not Found (HTTP 404)\n')
        denied = subprocess.CompletedProcess([], 1, b'', b'gh: HTTP 404 in response message (HTTP 403)\n')
        with patch.object(publication.subprocess, 'run', return_value=not_found):
            self.assertIsNone(github.api('GET', path, missing=True))
        with patch.object(publication.subprocess, 'run', return_value=denied):
            with self.assertRaisesRegex(publication.Conflict, r'HTTP 403'):
                github.api('GET', path, missing=True)

    def test_asset_upload_posts_the_file_to_the_verified_release_id(self):
        github = publication.GitHub('Legends/otp-harbor')
        content = b'approved binary bytes\xff'
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'OTP Harbor.apk'
            path.write_bytes(content)
            with patch.dict(publication.os.environ, {'GH_TOKEN': 'synthetic-token'}), \
                    patch.object(publication, 'HTTPSConnection') as connect:
                connection = connect.return_value
                connection.getresponse.return_value.status = 201

                def verify_request(method, endpoint, body, headers):
                    self.assertEqual('POST', method)
                    self.assertEqual('/repos/Legends/otp-harbor/releases/467711987/assets?name=OTP+Harbor.apk', endpoint)
                    self.assertEqual(content, body.read())
                    self.assertEqual(str(len(content)), headers['Content-Length'])
                    self.assertEqual('Bearer synthetic-token', headers['Authorization'])

                connection.request.side_effect = verify_request
                github.upload(467711987, path)
                connect.assert_called_once_with('uploads.github.com', timeout=120)
                connection.request.assert_called_once()
                connection.close.assert_called_once()


class FakeGitHub:
    def __init__(self):
        self.source = None
        self.release = None
        self.assets = []
        self.calls = []
        self.published_releases = []
        self.other_drafts = []

    def tagsource(self, tag):
        return self.source

    def api(self, method, path, body=None, missing=False):
        self.calls.append((method, path))
        if method == 'POST' and path == 'git/refs':
            self.source = body['sha']
        elif method == 'POST' and path == 'releases':
            self.release = body | {'id': 1, 'html_url': 'https://github.com/example/release'}
            return self.release
        elif method == 'GET' and path.startswith('releases/tags/'):
            return self.release if self.release and not self.release['draft'] else None
        elif method == 'GET' and path.startswith('releases?'):
            return self.published_releases + self.other_drafts + ([self.release] if self.release else [])
        elif method == 'GET' and '/assets?' in path:
            return self.assets if path.startswith('releases/1/assets?') else []
        elif method == 'PATCH' and path == 'releases/1':
            self.release |= body
            return self.release
        else:
            raise AssertionError((method, path))

    def upload(self, identifier, path):
        self.calls.append(('UPLOAD', identifier))
        if identifier != 1:
            raise AssertionError('Asset upload targeted a different release')
        self.assets.append(dict(name=path.name, size=path.stat().st_size, digest=publication.sha256(path)))

    def digest(self, asset):
        return asset['digest']


class PublicationTests(unittest.TestCase):
    def test_publication_asset_contract_excludes_store_and_unsigned_windows_payloads(self):
        desktop = publication.publication_files('desktop', '3.2.1')
        self.assertEqual(8, len(desktop))
        self.assertTrue({'appcast-v2.xml', 'appcast-v2.xml.signature', 'appcast-v3.xml', 'appcast-v3.xml.signature'} <= set(desktop))
        self.assertTrue(any(name.endswith('.deb') for name in desktop))
        self.assertTrue(any(name.endswith('.tar.gz') for name in desktop))
        self.assertFalse(any('windows' in name or name.endswith(('.msix', '.exe', '.zip')) for name in desktop))
        self.assertEqual(['OTP-Harbor-android-universal-3.2.1.apk', 'android-release.json', 'release-artifacts-v2.json', 'SHA256SUMS'],
                         publication.publication_files('android', '3.2.1'))
        with self.assertRaises(publication.Conflict):
            publication.publication_files('windows', '3.2.1')

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.file = Path(self.temp.name) / 'package.apk'
        self.file.write_bytes(b'synthetic approved package')
        self.github = FakeGitHub()

    def publish(self, body='Approved notes and immutable candidate fingerprint', tag='android-v3.0.7'):
        return publication.publish(self.github, tag, 'a' * 40, [self.file], body, 'Release')

    def test_publishes_verified_draft_and_android_never_becomes_latest(self):
        self.publish()
        self.assertFalse(self.github.release['draft'])
        self.assertEqual('false', self.github.release['make_latest'])
        self.assertEqual('a' * 40, self.github.source)

    def test_identical_published_retry_is_read_only(self):
        self.publish()
        self.github.calls.clear()
        self.publish()
        self.assertTrue(all(method == 'GET' for method, _ in self.github.calls))
        self.assertEqual(1, len(self.github.assets))

    def test_tag_conflict_never_moves_tag(self):
        self.github.source = 'b' * 40
        with self.assertRaises(publication.Conflict):
            self.publish()
        self.assertEqual('b' * 40, self.github.source)

    def test_draft_retry_fills_only_missing_assets(self):
        self.github.source = 'a' * 40
        self.github.release = dict(id=1, tag_name='android-v3.0.7', draft=True, prerelease=False,
                                   body='Approved notes and immutable candidate fingerprint', html_url='https://example.com')
        self.publish()
        self.assertEqual(1, len(self.github.assets))
        self.assertNotIn(('POST', 'releases'), self.github.calls)

    def test_recovery_selects_the_populated_draft_over_an_identical_empty_copy(self):
        self.github.source = 'a' * 40
        self.github.release = dict(id=1, tag_name='android-v3.0.7', draft=True, prerelease=False,
                                   target_commitish=self.github.source, body='Approved notes and immutable candidate fingerprint',
                                   html_url='https://example.com')
        self.github.other_drafts.append(self.github.release | {'id': 2})
        self.github.upload(1, self.file)
        self.github.calls.clear()

        self.publish()

        self.assertEqual([('PATCH', 'releases/1')], [call for call in self.github.calls if call[0] != 'GET'])
        self.assertTrue(self.github.other_drafts[0]['draft'])

    def test_recovery_rejects_conflicting_drafts_before_upload_or_publication(self):
        self.github.source = 'a' * 40
        self.github.release = dict(id=1, tag_name='android-v3.0.7', draft=True, prerelease=False,
                                   target_commitish=self.github.source, body='Approved notes and immutable candidate fingerprint')
        self.github.other_drafts.append(self.github.release | {'id': 2, 'body': 'Another candidate'})

        with self.assertRaisesRegex(publication.Conflict, 'conflicting identities'):
            self.publish()
        self.assertTrue(all(method == 'GET' for method, _ in self.github.calls))

    def test_changed_candidate_or_existing_assets_fail_without_replacement(self):
        self.publish()
        for change in (lambda: self.file.write_bytes(b'corrupted'), lambda: self.github.assets.append(dict(name='unexpected', size=1, digest='0' * 64))):
            change()
            self.github.calls.clear()
            with self.assertRaises(publication.Conflict):
                self.publish()
            self.assertTrue(all(method == 'GET' for method, _ in self.github.calls))

    def test_competing_request_cannot_adopt_another_candidate(self):
        self.publish()
        with self.assertRaises(publication.Conflict):
            self.publish(body='Different request, same version')

    def test_older_desktop_recovery_cannot_replace_newer_latest(self):
        self.github.published_releases = [dict(tag_name='v3.10.0', draft=False, prerelease=False),
                                          dict(tag_name='android-v99.0.0', draft=False, prerelease=False)]
        self.publish(tag='v3.9.9')
        self.assertEqual('false', self.github.release['make_latest'])

    def test_uncertain_upload_recovers_without_replacing_the_asset(self):
        original = self.github.upload
        def interrupted(identifier, path):
            original(identifier, path)
            raise publication.Conflict('Interrupted response')
        self.github.upload = interrupted
        with self.assertRaises(publication.Conflict):
            self.publish()
        self.github.upload = original
        self.publish()
        self.assertEqual(1, len(self.github.assets))

    def test_legacy_draft_rejects_unexpected_windows_assets_or_hashes(self):
        directory = Path(self.temp.name)
        names = ['OTP-Harbor-android-universal-3.0.7.apk', 'android-release.json', 'release-artifacts-v2.json', 'SHA256SUMS']
        self.github.source = 'a' * 40
        self.github.release = dict(id=1, tag_name='android-v3.0.7', draft=True, prerelease=False)
        for name in names:
            path = directory / name
            path.write_bytes(b'synthetic release data')
            self.github.assets.append(dict(name=name, size=path.stat().st_size, digest=publication.sha256(path)))
        verify_legacy_assets.verify(self.github, 'android-v3.0.7', 'a' * 40, directory)
        self.github.assets.append(dict(name='unsigned-windows.zip', size=1, digest='0' * 64))
        with self.assertRaises(publication.Conflict):
            verify_legacy_assets.verify(self.github, 'android-v3.0.7', 'a' * 40, directory)


class StoreMonitorTests(unittest.TestCase):
    def record(self, state):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, 'w') as archive:
            archive.writestr('store-state.json', json.dumps(dict(candidateId='123-1', candidateSha256='a' * 64, submissionId='11', state=state)))
        return stream.getvalue()

    def test_latest_published_status_suppresses_old_pending(self):
        artifacts = [dict(id=2, updated_at='2026-11-28', expired=False, workflow_run={'id': 2}),
                     dict(id=1, updated_at='2026-11-27', expired=False, workflow_run={'id': 1})]
        records = store_monitor.pending_records(artifacts,
            lambda _: dict(head_branch='master', path='.github/workflows/release-reconciliation.yml'),
            lambda identifier: self.record('published' if identifier == 2 else 'certification-pending'),
            lambda run, name: {'id': 99})
        self.assertEqual([], records)

    def test_pending_reconciliation_uses_original_candidate_and_current_state(self):
        records = store_monitor.pending_records([dict(id=2, updated_at='2026-11-28', expired=False, workflow_run={'id': 2})],
            lambda _: dict(head_branch='master', path='.github/workflows/release-reconciliation.yml'),
            lambda _: self.record('certification-pending'), lambda run, name: {'id': 99})
        self.assertEqual('123', records[0]['run_id'])
        self.assertEqual('99', records[0]['artifact_id'])
        self.assertEqual('2', records[0]['state_run_id'])

    def test_untrusted_state_is_not_used(self):
        records = store_monitor.pending_records([dict(id=2, updated_at='2026-11-28', expired=False, workflow_run={'id': 2})],
            lambda _: dict(head_branch='untrusted', path='.github/workflows/release.yml'),
            lambda _: self.record('certification-pending'), lambda run, name: {'id': 99})
        self.assertEqual([], records)


class ReleaseNotesTests(unittest.TestCase):
    def test_notes_read_git_history_at_the_planned_source_without_requesting_a_diff(self):
        with tempfile.TemporaryDirectory() as temporary:
            repository = Path(temporary)

            def commit(message):
                subprocess.run(
                    ['git', '-c', 'user.name=Fixture', '-c', 'user.email=fixture@example.invalid',
                     '-c', 'commit.gpgsign=false', 'commit', '--quiet', '--allow-empty', '-m', message],
                    check=True, capture_output=True,
                )
                return subprocess.check_output(['git', 'rev-parse', 'HEAD'], text=True).strip()

            with chdir(repository):
                subprocess.run(['git', 'init', '--quiet', '-b', 'master'], check=True)
                base = commit('Previous release')
                subprocess.run(['git', '-c', 'tag.gpgSign=false', 'tag', 'v3.0.13'], check=True)
                source = commit('Planned release')
                later = commit('Later change on master')
                output = repository / 'notes.md'
                releases = [dict(tag_name='v3.0.13', draft=False, prerelease=False)]
                pulls = [
                    dict(number=index, title=title, merged_at='2026-12-23', merge_commit_sha=sha, labels=[])
                    for index, (title, sha) in enumerate(
                        [('Previous feature', base), ('Current feature', source), ('Future feature', later)], 1)
                ]
                responses = {
                    'releases?per_page=100': [releases],
                    'pulls?state=closed&base=master&sort=updated&direction=desc&per_page=100': [pulls],
                }
                with patch.object(release_notes, 'api', side_effect=responses.__getitem__), patch.object(
                    sys, 'argv', ['release_notes.py', '--tag', 'v3.0.14', '--source', source, '--output', str(output)]
                ):
                    release_notes.main()
                notes = output.read_text(encoding='utf-8')
                self.assertIn('Current feature', notes)
                self.assertNotIn('Previous feature', notes)
                self.assertNotIn('Future feature', notes)
                self.assertIn('compare/v3.0.13...' + source, notes)

                subprocess.run(
                    ['git', 'clone', '--quiet', '--depth=1', '--no-local', '.', 'shallow'],
                    check=True, capture_output=True,
                )
            with chdir(repository / 'shallow'):
                with self.assertRaisesRegex(ValueError, 'complete Git history'):
                    release_notes.release_commits('v3.0.13', source)

    def test_notes_include_declared_merged_changes_and_omit_internal_or_unrelated_changes(self):
        releases = [dict(tag_name='v3.0.5', draft=False, prerelease=False)]
        pulls = [dict(number=1, title='Fix QR import', merged_at='2026-11-28', merge_commit_sha='one', labels=[]),
                 dict(number=2, title='Internal build update', merged_at='2026-11-28', merge_commit_sha='two', labels=[{'name': 'ci'}]),
                 dict(number=3, title='Unmerged feature', merged_at=None, merge_commit_sha='three', labels=[])]
        notes = release_notes.render('v3.0.6', 'a' * 40, releases, {'one', 'two'}, pulls)
        self.assertIn('Fix QR import', notes)
        self.assertNotIn('Internal build update', notes)
        self.assertNotIn('Unmerged feature', notes)
        self.assertIn('compare/v3.0.5...' + 'a' * 40, notes)



if __name__ == '__main__':
    unittest.main()
