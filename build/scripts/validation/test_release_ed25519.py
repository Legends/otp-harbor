"""Exercise the release verifier with disposable Ed25519 keys and signatures."""
import base64
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]
VERIFIER = ROOT / "build/scripts/orchestration/Test-Ed25519Signature.ps1"
VERIFY_CASES = """
$ErrorActionPreference = 'Stop'
$passed = 0
foreach ($case in (ConvertFrom-Json -InputObject $env:OTP_ED25519_FIXTURES)) {
    $failure = $null
    try {
        $null = & $env:OTP_ED25519_VERIFIER -FilePath $case.file -SignaturePath $case.signature -PublicKey $case.key
    } catch {
        $failure = $_.Exception.Message
    }
    if ($case.expectedError -cne $failure) {
        throw "Unexpected signature verification result for $($case.name). Expected '$($case.expectedError)', got '$failure'."
    }
    $passed += 1
}
Write-Output $passed
"""


class ReleaseEd25519Tests(unittest.TestCase):
    def test_release_signature_requires_matching_key_and_exact_bytes(self):
        with tempfile.TemporaryDirectory(prefix="otp-release-signature-test-") as directory:
            root = Path(directory)
            data = root / "example feed.xml"
            original = b"<rss>synthetic release fixture</rss>"
            data.write_bytes(original)
            signature = root / "example feed.xml.signature"
            private = root / "synthetic.pem"

            def public_key():
                subprocess.run(["openssl", "genpkey", "-algorithm", "Ed25519", "-out", str(private)],
                               check=True, capture_output=True, timeout=15)
                der = subprocess.check_output(["openssl", "pkey", "-in", str(private),
                                               "-pubout", "-outform", "DER"], timeout=15)
                return base64.b64encode(der[-32:]).decode("ascii")

            correct_key = public_key()
            signed = subprocess.check_output(["openssl", "pkeyutl", "-sign", "-inkey", str(private),
                                              "-rawin", "-in", str(data)], timeout=15)
            signature.write_bytes(base64.b64encode(signed) + b"\n")
            wrong_key = public_key()
            private.unlink()

            modified = root / "modified feed.xml"
            modified.write_bytes(original + b"\n")
            malformed = root / "malformed.signature"
            malformed.write_text("invalid-signature", encoding="ascii")
            bad_signature = "Ed25519 signature verification failed."
            cases = [
                ("valid signature", data, signature, correct_key, None),
                ("different key", data, signature, wrong_key, bad_signature),
                ("modified file", modified, signature, correct_key, bad_signature),
                ("malformed signature", data, malformed, correct_key,
                 "Invalid Ed25519 public key or signature encoding."),
            ]
            fixtures = [dict(name=name, file=str(file), signature=str(sig), key=key, expectedError=error)
                        for name, file, sig, key, error in cases]
            environment = os.environ | {"OTP_ED25519_VERIFIER": str(VERIFIER),
                                        "OTP_ED25519_FIXTURES": json.dumps(fixtures)}

            # Share one PowerShell startup and give the four checks one overall deadline.
            try:
                result = subprocess.run(["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", VERIFY_CASES],
                                        env=environment, capture_output=True, timeout=60)
            except subprocess.TimeoutExpired:
                self.fail("The Ed25519 verification fixture exceeded its 60-second deadline.")
            self.assertEqual(0, result.returncode, result.stderr.decode(errors="replace"))
            self.assertEqual(str(len(cases)).encode("ascii"), result.stdout.strip())


if __name__ == "__main__":
    unittest.main()
