import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


class MarketingDependencyUsageTests(unittest.TestCase):
    def test_marketing_avoids_pillow_image_math_until_the_patch_is_available(self):
        # Check PowerShell too because some capture commands include inline Python.
        image_math = re.compile(r"\b(?:ImageMath|_imagingmath)\b")
        marketing = ROOT / "scripts" / "marketing"
        uses = []
        for path in sorted(marketing.rglob("*")):
            if path.suffix not in {".py", ".ps1", ".sh"}:
                continue
            for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
                if image_math.search(line):
                    uses.append(f"{path.relative_to(ROOT)}:{number}")

        self.assertEqual([], uses, "Review GHSA-rr9w-vmjp-9cg9 before using Pillow ImageMath.")
