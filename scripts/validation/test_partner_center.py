import copy
from contextlib import redirect_stderr, redirect_stdout
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import MagicMock, Mock, patch
from urllib.error import HTTPError, URLError
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "platforms/windows/distribution/microsoft-store/scripts"))
import partner_center as pc
import partner_center_screenshots as screenshots


class FakeStore:
    def __init__(self):
        self.calls = []
        self.uploads = []
        self.pending = None
        self.submission = None
        self.creation_error = False
        self.commit_error = False
        self.upload_error = False
        self.published = {"status": "Published", "applicationPackages": [
            {"fileName": "old.msix", "fileStatus": "Uploaded", "architecture": "x64", "version": "3.4.65535.0"},
            {"fileName": "arm.msix", "fileStatus": "Uploaded", "architecture": "ARM64", "version": "3.4.65535.0"}],
            "listings": {"de-de": {"baseListing": {"description": "Existing listing"}}},
            "pricing": {"priceId": "Free", "marketSpecificPricings": {"DE": "Free"}},
            "visibility": "Public", "notesForCertification": "Existing certification notes", "targetPublishMode": "Immediate"}

    def api(self, method, suffix="", body=None):
        self.calls.append((method, suffix))
        if not suffix:
            return dict(id=pc.PRODUCT, packageIdentityName="Legends77.OTPHarbor", publisherName="CN=84095A7C-6458-436E-ABF2-DC02311E25F9",
                        lastPublishedApplicationSubmission={"id": "10"}, pendingApplicationSubmission={"id": self.pending} if self.pending else None)
        if method == "GET" and suffix == "/submissions/10":
            return copy.deepcopy(self.published)
        if method == "POST" and suffix == "/submissions":
            self.pending = "11"
            self.submission = copy.deepcopy(self.published) | {"id": "11", "status": "PendingCommit", "fileUploadUrl": "https://example.blob.core.windows.net/upload?secret=SAS"}
            if self.creation_error:
                raise pc.UncertainMutation("Interrupted")
            return copy.deepcopy(self.submission)
        if method == "PUT":
            self.submission = copy.deepcopy(body)
            return {}
        if suffix == "/submissions/11/commit":
            self.submission["status"] = "Certification"
            if self.commit_error:
                raise pc.UncertainMutation("Interrupted")
            return {}
        if suffix == "/submissions/11":
            return copy.deepcopy(self.submission)
        raise AssertionError((method, suffix))

    def upload(self, url, archive):
        if self.upload_error:
            raise pc.StoreError("Upload unavailable")
        self.uploads.append(archive.read_bytes())


class ScreenshotDraftTests(unittest.TestCase):
    def test_local_store_campaign_plans_eight_screenshots_per_locale(self):
        _, campaign = screenshots.load_campaign(ROOT)
        self.assertEqual(tuple(campaign), screenshots.LOCALES)
        for locale, assets in campaign.items():
            with self.subTest(locale=locale):
                self.assertEqual(len(assets), 8)
                self.assertTrue(next(iter(assets)).endswith("-01-light-dark.png"))
                self.assertTrue(next(reversed(assets)).endswith("-08-keyboard-shortcuts.png"))

    def setUp(self):
        self.store = FakeStore()
        self.draft = self.store.api("POST", "/submissions")
        locale = self.draft["listings"]["de-de"]
        locale["baseListing"]["images"] = [
            {"id": "41", "fileName": "old.png", "fileStatus": "Uploaded", "imageType": "Screenshot"},
            {"id": "42", "fileName": "logo.png", "fileStatus": "Uploaded", "imageType": "Icon"},
        ]
        locale["platformOverrides"] = {"Windows81": {"description": "Unchanged platform listing"}}
        self.draft["listings"]["fr-fr"] = copy.deepcopy(locale)
        self.store.submission = copy.deepcopy(self.draft)
        self.campaign = {"de-DE": {"01-light-dark.png": (b"reviewed image", "Hell oder dunkel")}}

    def test_selected_desktop_screenshots_replace_in_order_and_preserve_the_draft(self):
        original_api = self.store.api

        def persist_upload_url(method, suffix="", body=None):
            result = original_api(method, suffix, body)
            if method == "PUT":
                self.store.submission["fileUploadUrl"] = self.draft["fileUploadUrl"]
            return result

        with patch.object(self.store, "api", side_effect=persist_upload_url):
            screenshots.stage(self.store, "11", self.campaign, ("de-DE",))

        changed = self.store.submission
        assets = changed["listings"]["de-de"]["baseListing"]["images"]
        original = self.draft["listings"]["de-de"]
        self.assertEqual(assets[0], original["baseListing"]["images"][0] | {"fileStatus": "PendingDelete"})
        self.assertEqual(assets[1], original["baseListing"]["images"][1])
        self.assertEqual(assets[2], {"fileName": "01-light-dark.png", "fileStatus": "PendingUpload",
                                    "imageType": "Screenshot", "description": "Hell oder dunkel"})
        self.assertEqual(changed["listings"]["fr-fr"], self.draft["listings"]["fr-fr"])
        self.assertEqual(changed["listings"]["de-de"]["platformOverrides"], original["platformOverrides"])
        self.assertEqual(changed["applicationPackages"], self.draft["applicationPackages"])
        self.assertEqual(changed["pricing"], self.draft["pricing"])
        with zipfile.ZipFile(io.BytesIO(self.store.uploads[0])) as archive:
            self.assertEqual(archive.namelist(), ["01-light-dark.png"])
            self.assertEqual(archive.read("01-light-dark.png"), b"reviewed image")
        self.assertNotIn(("POST", "/submissions/11/commit"), self.store.calls)

    def test_unrelated_pending_upload_leaves_the_draft_and_archive_untouched(self):
        self.store.submission["applicationPackages"][0]["fileStatus"] = "PendingUpload"
        original = copy.deepcopy(self.store.submission)
        with self.assertRaisesRegex(pc.StoreError, "other pending uploads"):
            screenshots.stage(self.store, "11", self.campaign, ("de-DE",))
        self.assertEqual(self.store.submission, original)
        self.assertEqual(self.store.uploads, [])
        self.assertNotIn(("PUT", "/submissions/11"), self.store.calls)

    def test_upload_stops_if_store_keeps_the_old_screenshot_active(self):
        original_api = self.store.api

        def keep_old_screenshot(method, suffix="", body=None):
            result = original_api(method, suffix, body)
            if method == "PUT":
                self.store.submission["listings"]["de-de"]["baseListing"]["images"][0]["fileStatus"] = "Uploaded"
            return result

        with patch.object(self.store, "api", side_effect=keep_old_screenshot):
            with self.assertRaisesRegex(pc.StoreError, "unexpected draft changes"):
                screenshots.stage(self.store, "11", self.campaign, ("de-DE",))

        self.assertIn(("PUT", "/submissions/11"), self.store.calls)
        self.assertEqual(self.store.uploads, [])

    def test_upload_for_one_locale_protects_already_queued_images_for_another(self):
        self.campaign["fr-FR"] = {"fr-01-light-dark.png": (b"reviewed French image", "Clair ou sombre")}
        assets = self.store.submission["listings"]["fr-fr"]["baseListing"]["images"]
        assets.append({"fileName": "fr-01-light-dark.png", "fileStatus": "PendingUpload",
                       "imageType": "Screenshot", "description": "Clair ou sombre"})
        original = copy.deepcopy(self.store.submission)

        with self.assertRaisesRegex(pc.StoreError, "other pending uploads"):
            screenshots.stage(self.store, "11", self.campaign, ("de-DE",))

        self.assertEqual(self.store.submission, original)
        self.assertEqual(self.store.uploads, [])
        self.assertNotIn(("PUT", "/submissions/11"), self.store.calls)

    def test_show_draft_prints_only_the_editable_submission_id(self):
        self.store.calls.clear()
        output = io.StringIO()
        with patch.object(sys, "argv", ["partner_center_screenshots.py", "--show-draft"]), \
                patch.object(screenshots, "Store", return_value=self.store), redirect_stdout(output):
            screenshots.main()

        self.assertEqual(output.getvalue(), "11\n")
        self.assertEqual(self.store.calls, [("GET", ""), ("GET", "/submissions/11")])

    def test_show_draft_reports_missing_pending_submission(self):
        self.store.pending = None
        self.store.calls.clear()
        with patch.object(sys, "argv", ["partner_center_screenshots.py", "--show-draft"]), \
                patch.object(screenshots, "Store", return_value=self.store):
            with self.assertRaisesRegex(pc.StoreError, "no pending submission"):
                screenshots.main()
        self.assertEqual(self.store.calls, [("GET", "")])

    def test_show_draft_rejects_a_submission_in_certification(self):
        self.store.submission["status"] = "Certification"
        self.store.calls.clear()
        with patch.object(sys, "argv", ["partner_center_screenshots.py", "--show-draft"]), \
                patch.object(screenshots, "Store", return_value=self.store):
            with self.assertRaisesRegex(pc.StoreError, "not editable"):
                screenshots.main()
        self.assertEqual(self.store.calls, [("GET", ""), ("GET", "/submissions/11")])


class PartnerCenterTests(unittest.TestCase):
    def test_cli_reports_controlled_conflicts_without_echoing_unparsed_data(self):
        for error, expected in ((pc.StoreError('Unrelated pending submission protected.'), 'Unrelated pending submission'),
                                (ValueError('unparsed-private-response'), 'ValueError')):
            output = io.StringIO()
            with patch.object(pc, 'main', side_effect=error), redirect_stderr(output):
                self.assertEqual(1, pc.cli())
            self.assertIn(expected, output.getvalue())
            self.assertNotIn('unparsed-private-response', output.getvalue())

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.package = self.root / "new.msix"
        self.package.write_bytes(b"Synthetic MSIX; package validation separately tested")
        self.state_path = self.root / "state.json"
        self.metadata = dict(identityName="Legends77.OTPHarbor", publisher="CN=84095A7C-6458-436E-ABF2-DC02311E25F9", version="3.5.65535.0")
        self.state = dict(candidateId="123-1", candidateSha256="a" * 64, packageVersion="3.5.65535.0")
        self.store = FakeStore()

    def submit(self):
        return pc.submit(self.store, self.package, self.metadata, self.state, self.state_path)

    def test_prepared_candidate_needs_separate_approval_and_can_then_reconcile(self):
        plan = dict(platforms=["windows"], storeAction="prepare", mode="approval",
                    candidateId="123-1", sourceCommit="a" * 40)
        candidate = self.root / "candidate.json"
        candidate.write_text(json.dumps({"plan": plan, "packages": [{"platform": "windows", "version": self.metadata["version"]}]}))
        metadata = self.metadata | {"package": self.package.name, "sha256": pc.sha256(self.package)}
        arguments = ["partner_center.py", "submit", "--candidate", str(candidate), "--digest", "a" * 64,
                     "--root", str(self.root), "--state", str(self.state_path)]
        with patch.object(sys, "argv", arguments), patch.object(pc, "verify_candidate"), \
                patch.object(pc, "check_msix", return_value=metadata), patch.object(pc, "safe_file", return_value=self.package), \
                patch.object(pc, "Store", return_value=self.store), redirect_stdout(io.StringIO()):
            with self.assertRaisesRegex(pc.StoreError, "does not request"):
                pc.main()
            arguments[1] = "submit-latest"
            pc.main()
            arguments[1] = "reconcile"
            pc.main()
            self.assertEqual(1, len(self.store.uploads))
            self.assertEqual("certification-pending", json.loads(self.state_path.read_text())["state"])

    def test_preserves_listing_pricing_and_other_architectures_and_submits(self):
        result = self.submit()
        self.assertEqual("certification-pending", result["state"])
        self.assertEqual("11", result["submissionId"])
        self.assertEqual(self.store.published["listings"], self.store.submission["listings"])
        self.assertEqual(self.store.published["pricing"], self.store.submission["pricing"])
        self.assertEqual("Uploaded", self.store.submission["applicationPackages"][1]["fileStatus"])
        self.assertEqual("PendingDelete", self.store.submission["applicationPackages"][0]["fileStatus"])
        self.assertEqual(1, len(self.store.uploads))
        self.assertNotIn("SAS", self.state_path.read_text())
        self.assertNotIn("fileUploadUrl", self.state_path.read_text())

    def test_unrelated_pending_submission_protected(self):
        self.store.pending = "99"
        with self.assertRaises(pc.StoreError):
            self.submit()
        self.assertFalse(any(method != "GET" for method, _ in self.store.calls))

    def test_published_version_conflict_blocks_creation(self):
        self.metadata["version"] = "3.4.65535.0"
        with self.assertRaises(pc.StoreError):
            self.submit()
        self.assertFalse(any(method == "POST" for method, _ in self.store.calls))

    def test_creation_uncertainty_is_recorded_and_never_retried_or_adopted(self):
        self.store.creation_error = True
        with self.assertRaises(pc.UncertainMutation):
            self.submit()
        self.assertTrue(json.loads(self.state_path.read_text())["creationUncertain"])
        with self.assertRaises(pc.StoreError):
            self.submit()
        self.assertEqual(1, self.store.calls.count(("POST", "/submissions")))

    def test_commit_uncertainty_reconciles_without_double_commit(self):
        self.store.commit_error = True
        with self.assertRaises(pc.UncertainMutation):
            self.submit()
        self.assertEqual("certification-pending", self.state["state"])
        self.submit()
        self.assertEqual(1, self.store.calls.count(("POST", "/submissions/11/commit")))

    def test_upload_failure_does_not_commit_and_same_submission_can_resume(self):
        self.store.upload_error = True
        with self.assertRaises(pc.StoreError):
            self.submit()
        self.assertNotIn(("POST", "/submissions/11/commit"), self.store.calls)
        self.store.upload_error = False
        self.submit()
        self.assertEqual(1, self.store.calls.count(("POST", "/submissions")))

    def test_resumed_upload_uses_current_server_upload_uri(self):
        original = self.store.api
        refreshed = 'https://example.blob.core.windows.net/refreshed?synthetic=not-a-credential'

        def api(method, suffix='', body=None):
            result = original(method, suffix, body)
            if method == 'PUT':
                self.store.submission['fileUploadUrl'] = refreshed
            return result

        self.store.api = api
        self.store.upload = Mock(wraps=self.store.upload)
        self.submit()
        self.assertEqual(refreshed, self.store.upload.call_args.args[0])

    def test_remote_submission_change_blocks_upload_and_commit(self):
        original = self.store.api

        def api(method, suffix='', body=None):
            result = original(method, suffix, body)
            if method == 'PUT':
                self.store.submission['notesForCertification'] = 'Changed by another operation'
            return result

        self.store.api = api
        with self.assertRaises(pc.StoreError):
            self.submit()
        self.assertEqual([], self.store.uploads)
        self.assertNotIn(('POST', '/submissions/11/commit'), self.store.calls)

    def test_state_mapping_and_published_version_validation(self):
        self.submit()
        for remote, expected in (("CertificationFailed", "certification-failed"), ("PendingPublication", "awaiting-publication"),
                                 ("CommitStarted", "submitted"), ("PublishFailed", "failed"), ("NewUnknownState", "unknown")):
            with self.subTest(remote=remote):
                self.store.submission["status"] = remote
                self.assertEqual(expected, pc.reconcile(self.store, self.state)["state"])
        self.store.submission["status"] = "Published"
        with self.assertRaises(pc.StoreError):
            pc.reconcile(self.store, self.state)
        self.store.submission["applicationPackages"].append(dict(version="3.5.65535.0", architecture="x64", fileStatus="Uploaded"))
        self.assertEqual("published", pc.reconcile(self.store, self.state)["state"])

    def test_credentials_and_versions_fail_closed(self):
        with self.assertRaises(pc.StoreError):
            pc.Store("", "", "")
        for value in ("1.2.3.4", "0.0.0.0", "65536.0.0.0", "1.2.3", "1.2.3.0\n"):
            with self.subTest(value=value), self.assertRaises(pc.StoreError):
                pc.package_version(value)

    def test_retry_after_and_bounded_retries(self):
        self.assertGreaterEqual(pc.retry_delay({"Retry-After": "3"}, 0), 3)
        with self.assertRaises(pc.StoreError):
            pc.retry_delay({"Retry-After": "3600"}, 0)
        http = pc.Http(sleep=Mock())
        http.opener = Mock()
        http.opener.open.side_effect = [HTTPError("https://secret", 429, "ignored", {"Retry-After": "0"}, io.BytesIO()), URLError("secret"), URLError("secret"), URLError("secret")]
        with self.assertRaisesRegex(pc.StoreError, "bounded retries"):
            http.request("GET", "https://example.com")
        self.assertEqual(4, http.opener.open.call_count)
        self.assertEqual(3, http.sleep.call_count)

    def test_non_idempotent_http_is_never_blindly_retried(self):
        http = pc.Http(sleep=Mock())
        http.opener = Mock()
        http.opener.open.side_effect = URLError("secret upload URL")
        with self.assertRaises(pc.UncertainMutation) as error:
            http.request("POST", "https://example.com")
        self.assertNotIn("secret", str(error.exception))
        self.assertEqual(1, http.opener.open.call_count)

    def test_expired_read_authentication_refreshes_once(self):
        http = Mock()
        http.request.side_effect = [(b'{"access_token":"synthetic-one"}', {}), pc.StoreError('Remote operation failed with HTTP 401.'),
                                    (b'{"access_token":"synthetic-two"}', {}), (b'{}', {})]
        store = pc.Store('a' * 36, 'synthetic-client', 'synthetic-secret', http=http)
        self.assertEqual({}, store.api('GET'))
        self.assertEqual(4, http.request.call_count)

    def test_authentication_failure_does_not_reach_submission(self):
        http = Mock()
        http.request.side_effect = pc.StoreError('Remote operation failed with HTTP 403.')
        store = pc.Store('a' * 36, 'synthetic-client', 'synthetic-secret', http=http)
        with self.assertRaises(pc.StoreError):
            store.api('GET')
        self.assertEqual(1, http.request.call_count)

    def test_safe_get_retries_transient_503_then_succeeds(self):
        http = pc.Http(sleep=Mock())
        http.opener = Mock()
        response = MagicMock()
        response.__enter__.return_value = response
        response.read.return_value = b'{}'
        response.headers = {}
        http.opener.open.side_effect = [HTTPError('https://example.com', 503, 'unavailable', {}, io.BytesIO()), response]
        self.assertEqual(b'{}', http.request('GET', 'https://example.com')[0])
        self.assertEqual(2, http.opener.open.call_count)
        http.sleep.assert_called_once()

    def test_upload_verifies_blob_length_checksum_and_destination(self):
        http = Mock()
        archive = self.root / 'upload.zip'
        archive.write_bytes(b'synthetic package archive')
        def request(method, url, headers=None, data=None, **kwargs):
            if method == 'PUT':
                self.upload_headers = headers
                return b'', {}
            return b'', {'Content-Length': str(archive.stat().st_size), 'Content-MD5': self.upload_headers['Content-MD5']}
        http.request.side_effect = request
        store = pc.Store('a' * 36, 'synthetic-client', 'synthetic-secret', http=http)
        store.upload('https://example.blob.core.windows.net/upload?sig=synthetic', archive)
        with self.assertRaises(pc.StoreError):
            store.upload('https://untrusted.example/upload', archive)
        http.request.side_effect = [(b'', {}), (b'', {'Content-Length': '1', 'Content-MD5': 'wrong'})]
        with self.assertRaises(pc.StoreError):
            store.upload('https://example.blob.core.windows.net/upload', archive)


if __name__ == "__main__":
    unittest.main()
