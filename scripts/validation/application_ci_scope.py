"""Select focused application CI for tested website or AppStream changes."""

from pathlib import Path
import subprocess
import sys


METAINFO = 'packaging/flatpak/io.github.legends.otp-harbor.metainfo.xml'
WEBSITE_PREFIXES = (
    'site/',
    'artifacts/marketing/',
    'scripts/marketing/',
)
MARKETING_ARTWORK_PREFIXES = (
    'fastlane/metadata/android/en-US/images/',
    'packaging/android/marketing/',
    'packaging/windows-store/assets/source/',
    'packaging/windows-store/screenshots/',
)
WEBSITE_FILES = {
    '.github/workflows/pages.yml',
    'docs/assets/ASSET_PROVENANCE.md',
    'packaging/windows-store/STORE_LISTING.md',
    'scripts/validation/Test-AndroidMarketingAssets.ps1',
    'scripts/validation/Test-BrandAssetPolicy.ps1',
    'scripts/validation/Test-MicrosoftStorePackaging.ps1',
    'scripts/validation/Test-PublicWebsite.ps1',
    'scripts/validation/gallery-browser-requirements.txt',
    'scripts/validation/test_gallery_browser.py',
    'scripts/validation/test_screenshot_cleanup.py',
}


def is_website_path(path):
    return (
        path in WEBSITE_FILES
        or path.startswith(WEBSITE_PREFIXES)
        or (
            path.startswith(MARKETING_ARTWORK_PREFIXES)
            and path.endswith(('.png', '.webp', '.jpg', '.jpeg'))
        )
    )


def git_output(*arguments):
    return subprocess.check_output(['git', *arguments]).decode('utf-8')


def ci_scope(event='pull_request', push_before=''):
    try:
        parents = git_output('rev-list', '--parents', '-n', '1', 'HEAD').split()
        if event == 'pull_request' and len(parents) == 3:
            base = parents[1]
        elif event == 'push' and len(parents) == 2 and parents[1] == push_before:
            base = push_before
        else:
            return 'application'

        # Report both paths of a rename so a move out of an application folder stays in full CI.
        changed = git_output('diff', '--name-only', '--no-renames', '-z', base, 'HEAD', '--')
        paths = changed[:-1].split('\0') if changed.endswith('\0') else []
        if paths == [METAINFO]:
            # The exact path check ensures the release helper is unchanged from the base.
            sys.path.insert(0, str(Path.cwd() / 'scripts/release/shared'))
            from release_appstream import is_generated_release_update

            if is_generated_release_update(git_output('show', f'{base}:{METAINFO}'),
                                           git_output('show', f'HEAD:{METAINFO}')):
                return 'appstream'
        if event == 'pull_request' and paths and all(is_website_path(path) for path in paths):
            return 'website'
    except (OSError, subprocess.CalledProcessError, UnicodeDecodeError):
        return 'application'
    return 'application'


if __name__ == '__main__':
    print(ci_scope(*sys.argv[1:]))
