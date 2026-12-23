"""Select approved website heroes in HTML before publishing."""
import argparse
import hashlib
import json
import os
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MARKETING = ROOT / 'artifacts/marketing'


def local_review_allowed(output):
    return (output.resolve() == ROOT / 'artifacts/website'
            and not output.is_symlink()
            and os.environ.get('CI', '').lower() not in ('true', '1')
            and os.environ.get('GITHUB_ACTIONS', '').lower() not in ('true', '1'))


def framed_hero(html, figure_class):
    html = html.replace('class="product-shot"', f'class="product-shot is-framed{figure_class}"')
    return re.sub(r'class="hero(?=[" ])', 'class="hero has-framed-hero', html, count=1)


def prepare_desktop_hero(output, captures):
    path = output / 'index.html'
    html, count = re.subn(
        r'<img\b[^>]*\bid="hero-product-image"[^>]*>\s*<template id="desktop-hero-template">(.*?)</template>',
        lambda match: match[1].strip(), path.read_text(encoding='utf-8'), flags=re.S)
    if count != 1:
        raise ValueError('Expected one desktop hero fallback and capture template')

    hashes = {capture['path']: capture['sha256'] for capture in captures}
    target = output / 'assets/desktop-hero'
    target.mkdir(parents=True, exist_ok=True)
    for theme in ('light', 'dark'):
        filename = f'accounts-{theme}.png'
        source = f'source/desktop/store-v3.0.11/en-US/{filename}'
        capture = (MARKETING / source).read_bytes()
        if hashlib.sha256(capture).hexdigest() != hashes.get(source):
            raise ValueError(f'Desktop hero capture does not match the reviewed manifest: {source}')
        (target / filename).write_bytes(capture)

    path.write_text(framed_hero(html, ' desktop-hero'), encoding='utf-8', newline='\n')


def prepare(output, manifest):
    if manifest.get('publicationStatus') != 'approved for website publication':
        return False
    gallery = json.loads((output / 'assets/marketing/gallery.json').read_text(encoding='utf-8'))
    if gallery.get('schemaVersion') != 2:
        raise ValueError('The approved gallery must use preview/full schema version 2.')
    prepare_desktop_hero(output, manifest['captures'])

    item = next(item for item in gallery['items'] if item['platform'] == 'android'
                and item['theme'] == 'dark' and item['screen'] == 'account-list')
    preview = item['preview']
    if not (output / preview['src']).is_file():
        raise FileNotFoundError(preview['src'])
    path = output / 'android/index.html'
    html = path.read_text(encoding='utf-8')

    def hero(match):
        tag = match[0]
        for name, value in (('src', '../' + preview['src']), ('width', preview['width']),
                            ('height', preview['height'])):
            tag = re.sub(rf'\b{name}="[^"]*"', f'{name}="{value}"', tag)
        return tag

    html, count = re.subn(r'<img\b[^>]*\bid="android-hero-image"[^>]*>', hero, html)
    if count != 1:
        raise ValueError('Expected one android-hero-image')
    # Remove legacy lazy PNGs before the browser can discover/request them.
    html, count = re.subn(r'    <section id="android-campaign-legacy".*?</section>\s*', '', html, flags=re.S)
    if count != 1:
        raise ValueError('Expected one legacy Android campaign section')
    path.write_text(framed_hero(html, ''), encoding='utf-8', newline='\n')
    return True


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT / 'artifacts/website')
    parser.add_argument('--local-review', action='store_true', help='Preview candidates in the fixed local website output, outside CI only.')
    args = parser.parse_args()
    manifest = json.loads((MARKETING / 'manifest.json').read_text(encoding='utf-8'))
    if args.local_review:
        if not local_review_allowed(args.output):
            parser.error('--local-review is restricted to artifacts/website outside CI')
        manifest['publicationStatus'] = 'approved for website publication'
    approved = prepare(args.output, manifest)
    print('Selected approved website heroes.' if approved else 'Publication gate retained: using existing fallback heroes.')
