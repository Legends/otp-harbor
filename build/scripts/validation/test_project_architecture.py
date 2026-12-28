import subprocess
import unittest
from pathlib import Path, PurePosixPath
from xml.etree import ElementTree


ROOT = Path(subprocess.check_output(
    ["git", "rev-parse", "--show-toplevel"],
    cwd=Path(__file__).resolve().parent, text=True, encoding="utf-8",
).strip())
ALLOWED_PROJECT_REFERENCES = {
    "OtpHarbor.Core": set(),
    "OtpHarbor.Localization": set(),
    "OtpHarbor.DAL": {"OtpHarbor.Core"},
    "OtpHarbor.Infrastructure": {"OtpHarbor.Core", "OtpHarbor.DAL"},
    "OtpHarbor.UI.Avalonia.Shared": {"OtpHarbor.Core", "OtpHarbor.Localization"},
    "OtpHarbor.UI.Avalonia.Mobile": {
        "OtpHarbor.Core", "OtpHarbor.Localization", "OtpHarbor.UI.Avalonia.Shared",
    },
}
NON_UI_PROJECTS = {
    "OtpHarbor.Core", "OtpHarbor.Localization", "OtpHarbor.DAL", "OtpHarbor.Infrastructure",
}
DESKTOP_UI_PREFIXES = (
    "avalonia.desktop", "avalonia.win32", "avalonia.x11", "avalonia.native",
    "microsoft.windowsappsdk", "microsoft.windows.sdk", "microsoft.windowsdesktop.app",
)


class ProjectArchitectureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        names = subprocess.check_output(
            ["git", "ls-files", "-z", "--", "*.csproj"], cwd=ROOT, text=True, encoding="utf-8"
        )
        cls.projects = {}
        for name in filter(None, names.split("\0")):
            path = ROOT / name
            if path.stem not in ALLOWED_PROJECT_REFERENCES:
                continue
            if path.stem in cls.projects:
                raise AssertionError(f"Multiple tracked projects named {path.stem}.")
            cls.projects[path.stem] = ElementTree.parse(path)
        if cls.projects.keys() != ALLOWED_PROJECT_REFERENCES.keys():
            missing = ALLOWED_PROJECT_REFERENCES.keys() - cls.projects.keys()
            raise AssertionError(f"Could not inspect projects: {', '.join(sorted(missing))}")

    def test_domain_persistence_and_shared_ui_reference_only_intended_layers(self):
        for name, project in self.projects.items():
            with self.subTest(project=name):
                references = {
                    PurePosixPath(include.replace("\\", "/")).stem
                    for item in project.iter("ProjectReference")
                    for include in item.attrib["Include"].split(";")
                }
                unexpected = references - ALLOWED_PROJECT_REFERENCES[name]
                self.assertFalse(unexpected, f"{name} has unexpected project references: {sorted(unexpected)}")

    def test_portable_layers_do_not_reference_host_ui_frameworks(self):
        for name, project in self.projects.items():
            with self.subTest(project=name):
                prefixes = DESKTOP_UI_PREFIXES
                if name in NON_UI_PROJECTS:
                    prefixes += ("avalonia",)
                dependencies = [
                    item.attrib["Include"]
                    for tag in ("PackageReference", "FrameworkReference")
                    for item in project.iter(tag)
                    if "Include" in item.attrib
                ]
                unexpected = [dependency for dependency in dependencies if dependency.lower().startswith(prefixes)]
                self.assertFalse(unexpected, f"{name} has unexpected UI dependencies: {unexpected}")
