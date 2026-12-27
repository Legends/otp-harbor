"""Identify pull-request merge commits that only affect website and marketing inputs."""

import subprocess


WEBSITE_PREFIXES = (
    'site/',
    'marketing/',
    'marketing/scripts/',
)
MARKETING_ARTWORK_PREFIXES = (
    'fastlane/metadata/android/en-US/images/',
    'platforms/android/marketing/',
    'platforms/windows/distribution/microsoft-store/assets/source/',
    'platforms/windows/distribution/microsoft-store/screenshots/',
)
WEBSITE_FILES = {
    '.github/workflows/pages.yml',
    'docs/assets/ASSET_PROVENANCE.md',
    'platforms/windows/distribution/microsoft-store/metadata/STORE_LISTING.md',
    'build/scripts/validation/Test-AndroidMarketingAssets.ps1',
    'build/scripts/validation/Test-BrandAssetPolicy.ps1',
    'build/scripts/validation/Test-MicrosoftStorePackaging.ps1',
    'build/scripts/validation/Test-PublicWebsite.ps1',
    'build/scripts/validation/gallery-browser-requirements.txt',
    'build/scripts/validation/test_gallery_browser.py',
    'build/scripts/validation/test_screenshot_cleanup.py',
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


def is_website_pull_request():
    try:
        parents = subprocess.check_output(['git', 'rev-list', '--parents', '-n', '1', 'HEAD'])
        if len(parents.split()) != 3:
            return False
        # Report both paths of a rename so a move out of an application folder stays in full CI.
        changed = subprocess.check_output(
            ['git', 'diff', '--name-only', '--no-renames', '-z', 'HEAD^1', 'HEAD', '--']
        ).decode('utf-8')
    except (OSError, subprocess.CalledProcessError, UnicodeDecodeError):
        return False

    return bool(changed) and changed.endswith('\0') and all(
        is_website_path(path) for path in changed[:-1].split('\0')
    )


if __name__ == '__main__':
    print('true' if is_website_pull_request() else 'false')
