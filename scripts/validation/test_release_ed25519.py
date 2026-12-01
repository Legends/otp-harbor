"""Exercise the release verifier with disposable Ed25519 keys and signatures."""
import base64
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
VERIFIER = ROOT / "scripts/release/shared/Test-Ed25519Signature.ps1"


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

            def verify(key):
                return subprocess.run(["pwsh", "-NoProfile", "-File", str(VERIFIER),
                                       "-FilePath", str(data), "-SignaturePath", str(signature),
                                       "-PublicKey", key], capture_output=True, timeout=15)

            result = verify(correct_key)
            self.assertEqual(0, result.returncode, result.stderr.decode(errors="replace"))
            for case, key, payload in (("different key", wrong_key, original),
                                       ("modified file", correct_key, original + b"\n")):
                with self.subTest(case=case):
                    data.write_bytes(payload)
                    result = verify(key)
                    self.assertNotEqual(0, result.returncode)
                    self.assertIn(b"Ed25519 signature verification failed.", result.stderr)

            data.write_bytes(original)
            signature.write_text("invalid-signature", encoding="ascii")
            result = verify(correct_key)
            self.assertNotEqual(0, result.returncode)
            self.assertIn(b"Invalid Ed25519 public key or signature encoding.", result.stderr)


if __name__ == "__main__":
    unittest.main()
