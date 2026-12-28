import json
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[3]
DESKTOP = ROOT / 'src/ui/OtpHarbor.UI.Avalonia.Desktop'
FLATPAK = Path('platforms/linux/packaging/flatpak')
METAINFO = 'io.github.legends.otp-harbor.metainfo.xml'


class FlatpakPublishTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        # MSBuild expands Windows short paths to their long names in FullPath.
        self.root = Path(temporary.name).resolve()
        self.metainfo = self.root / FLATPAK / METAINFO
        self.metainfo.parent.mkdir(parents=True)
        self.metainfo.write_text(
            '<component><releases><release version="4.5.6"/><release version="4.5.5"/></releases></component>',
            encoding='utf-8')

    def prepare(self, rid, *, flatpak=True, error=None):
        result = subprocess.run([
            'dotnet', 'msbuild', str(DESKTOP / 'OtpHarbor.UI.Avalonia.Desktop.csproj'),
            '-nologo', '-t:PrepareForBuild', '-getProperty:Version', '-getItem:None',
            f'-p:ArtifactsPath={self.root}/artifacts', f'-p:OtpHarborRepositoryRoot={self.root}/',
            f'-p:FLATPAK_DEST={self.root}/app', f'-p:RuntimeIdentifier={rid}',
            f'-p:OtpHarborFlatpak={str(flatpak).lower()}',
        ], cwd=ROOT, capture_output=True, text=True)
        if error:
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(error, result.stdout + result.stderr)
            return
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        data = json.loads(result.stdout)
        files = [Path(item['FullPath']) for item in data['Items']['None']
                 if item.get('CopyToPublishDirectory') in ('Always', 'PreserveNewest')]
        return data['Properties']['Version'], files

    def test_flatpak_selects_newest_release_and_only_its_settings(self):
        version, files = self.prepare('linux-x64')
        self.assertEqual(version, '4.5.6')
        self.assertEqual([path for path in files if path.name == 'appsettings.json'],
                         [self.root / FLATPAK / 'appsettings.json'])
        self.assertFalse(any(path.name == 'libOpenCvSharpExtern.so' for path in files))
        update = json.loads((ROOT / FLATPAK / 'appsettings.json').read_text(encoding='utf-8'))['AutoUpdate']
        self.assertIs(update['Enabled'], False)
        self.assertEqual(update['DistributionMode'], 'package-manager')

    def test_normal_publish_keeps_desktop_settings_without_appstream(self):
        self.metainfo.unlink()
        _, files = self.prepare('linux-x64', flatpak=False)
        self.assertEqual([path for path in files if path.name == 'appsettings.json'],
                         [DESKTOP / 'appsettings.json'])

    def test_arm64_requires_the_sdk_wrapper(self):
        self.prepare('linux-arm64', error='requires the OpenCvSharp wrapper')
        wrapper = self.root / 'app/lib/libOpenCvSharpExtern.so'
        wrapper.parent.mkdir(parents=True)
        wrapper.touch()
        _, files = self.prepare('linux-arm64')
        self.assertIn(wrapper, files)

    def test_missing_release_and_unsupported_architecture_fail(self):
        self.prepare('linux-arm', error='requires linux-x64 or linux-arm64')
        self.metainfo.write_text('<component><releases><release/></releases></component>', encoding='utf-8')
        self.prepare('linux-x64', error='must declare a desktop release version')
