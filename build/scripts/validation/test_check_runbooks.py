import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import check_runbooks


class RunbookValidationTests(unittest.TestCase):
    def test_reports_broken_local_links_and_repository_commands(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            (root / "reference.md").write_text("# Verify the package\n", encoding="utf-8")
            (root / "build.ps1").touch()
            runbook = root / "RUNBOOK.md"
            runbook.write_text(
                "[Valid](reference.md#verify-the-package)\n"
                "[Missing anchor](reference.md#missing)\n"
                "[Missing file](missing.md)\n"
                "[External](https://example.test/missing.md)\n"
                "~~~powershell\n"
                "[Example only](missing.md)\n"
                "./build.ps1 -Platform Windows\n"
                "./run.ps1 -Platform Windows\n"
                "dotnet test tests/OtpHarbor.Tests/OtpHarbor.Tests.csproj\n"
                "~~~\n"
                "[Wrong case](Reference.md)\n"
                ".\\Build.ps1 -Platform Windows\n",
                encoding="utf-8",
            )
            with patch.object(check_runbooks, "ROOT", root):
                self.assertEqual(list(check_runbooks.check_document(runbook)), [
                    (2, "missing Markdown anchor reference.md#missing"),
                    (3, "invalid local link missing.md"),
                    (8, "invalid repository command path run.ps1"),
                    (9, "invalid repository command path tests/OtpHarbor.Tests/OtpHarbor.Tests.csproj"),
                    (11, "invalid local link Reference.md"),
                    (12, "invalid repository command path Build.ps1"),
                ])
