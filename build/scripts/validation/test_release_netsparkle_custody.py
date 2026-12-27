"""Non-publishing NetSparkle custody rehearsal contracts."""
import base64
import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[3]


class NetSparkleCustodyTests(unittest.TestCase):
    def test_pins_are_distinct_and_original_client_identity_is_unchanged(self):
        policy = json.loads((ROOT / "docs/release/netsparkle-transition.json").read_text())
        settings = json.loads((ROOT / "src/ui/OtpHarbor.UI.Avalonia.Desktop/appsettings.json").read_text())
        self.assertEqual("bridge", policy["state"])
        self.assertRegex(policy["bridgeTag"], r"^v[0-9]+\.[0-9]+\.[0-9]+$")
        self.assertEqual(settings["AutoUpdate"]["PublicKey"], policy["originalPublicKey"])
        self.assertNotEqual(policy["originalPublicKey"], policy["replacementPublicKey"])
        for name in ("originalPublicKey", "replacementPublicKey"):
            self.assertEqual(32, len(base64.b64decode(policy[name], validate=True)))

    def test_workflow_is_master_manual_read_only_and_nonpublishing(self):
        workflow = (ROOT / ".github/workflows/netsparkle-custody.yml").read_text()
        trigger = workflow.split("permissions:", 1)[0]
        self.assertIn("workflow_dispatch:", trigger)
        self.assertNotRegex(trigger, r"(?m)^  (push|pull_request|schedule|workflow_call):")
        self.assertIn("github.ref == 'refs/heads/master'", workflow)
        self.assertIn("environment: release-signing", workflow)
        self.assertIn("persist-credentials: false", workflow)
        self.assertLess(workflow.index("Test-ReleaseEnvironment.ps1"), workflow.index("secrets.NETSPARKLE_"))
        self.assertEqual({"NETSPARKLE_PUBLIC_KEY", "NETSPARKLE_PRIVATE_KEY",
                          "NETSPARKLE_NEXT_PUBLIC_KEY", "NETSPARKLE_NEXT_PRIVATE_KEY"},
                         set(re.findall(r"secrets\.(NETSPARKLE_[A-Z_]+)", workflow)))
        self.assertNotRegex(workflow, r"(?m)^\s+[\w-]+: write\s*$|actions/upload-artifact|gh release|git tag|git push|LEGACY_RELEASE_CREDENTIALS_RETIRED")
        self.assertIn("Test-NetSparkleCustody.ps1 -Identity original", workflow)
        self.assertIn("Test-NetSparkleCustody.ps1 -Identity replacement", workflow)

    def test_signing_script_uses_disposable_challenge_and_public_only_verification(self):
        script = (ROOT / "build/scripts/release/netsparkle/Test-NetSparkleCustody.ps1").read_text()
        self.assertIn("NOT A RELEASE", script)
        self.assertIn("RandomNumberGenerator]::GetBytes(32)", script)
        self.assertIn("Remove-Item Env:OTP_CUSTODY_PRIVATE_KEY", script)
        self.assertLess(script.index("Remove-Item -LiteralPath $privatePath"),
                        script.index("if (-not (Test-ChallengeSignature $expected))"))
        self.assertIn("openssl pkeyutl -verify -pubin", script)
        self.assertIn("$status -eq 0 -and 'Signature Verified Successfully'", script)
        self.assertIn("$status -eq 1 -and 'Signature Verification Failure'", script)
        self.assertIn("OpenSSL did not return a definitive Ed25519 verification result.", script)
        self.assertNotIn("netsparkle-generate-appcast --verify", script)
        self.assertIn("Cross-key verification unexpectedly succeeded.", script)
        self.assertIn("Modified challenge verification unexpectedly succeeded.", script)
        self.assertIn("finally {", script)
        self.assertIn("Remove-Item -LiteralPath $directory -Recurse -Force", script)
        self.assertTrue(script.rstrip().endswith("exit 0"))


if __name__ == "__main__":
    unittest.main()
