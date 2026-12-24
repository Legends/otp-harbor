"""Prepare or check the AppStream release entry for the planned desktop tag."""

import argparse
from datetime import UTC, date, datetime
import json
from pathlib import Path
import re
from xml.etree import ElementTree as ET

from release_plan import version


METAINFO = Path('packaging/flatpak/io.github.legends.otp-harbor.metainfo.xml')
COMPONENT_ID = 'io.github.legends.otp-harbor'
RELEASE_URL = 'https://github.com/Legends/otp-harbor/releases/tag/v'


def read_releases(xml):
    root = ET.fromstring(xml)
    if root.tag != 'component' or root.findtext('id') != COMPONENT_ID:
        raise ValueError(f'Expected the {COMPONENT_ID} AppStream component.')
    lists = root.findall('releases')
    if len(lists) != 1 or not (releases := lists[0].findall('release')):
        raise ValueError('AppStream must have a single release list with release history.')
    return releases


def check_release(xml, number):
    version(number)
    releases = read_releases(xml)
    first = releases[0]
    current = first.get('version')
    if current != number:
        raise ValueError(f'AppStream starts with {current}; the planned desktop version is {number}.')
    if sum(release.get('version') == number for release in releases) != 1:
        raise ValueError(f'AppStream contains more than one release entry for {number}.')
    release_date = first.get('date', '')
    if date.fromisoformat(release_date).isoformat() != release_date:
        raise ValueError(f'AppStream release {number} requires an ISO calendar date.')
    if first.findtext("url[@type='details']") != RELEASE_URL + number:
        raise ValueError(f'AppStream release {number} requires the matching GitHub release URL.')


def prepare_release(xml, number, release_date):
    requested = version(number)
    releases = read_releases(xml)
    current = releases[0].get('version')
    if requested < version(current):
        raise ValueError(f'AppStream starts with {current}; refusing to insert older release {number}.')
    if current == number:
        check_release(xml, number)
        return xml
    openings = list(re.finditer(r'(?m)^([ \t]*)<releases>[ \t]*(\r?\n)', xml))
    if len(openings) != 1:
        raise ValueError('Expected one AppStream release list opening on its own line.')
    opening = openings[0]
    indent, newline = opening.groups()
    entry = newline.join((
        f'{indent}  <release version="{number}" date="{release_date.isoformat()}">',
        f'{indent}    <url type="details">{RELEASE_URL}{number}</url>',
        f'{indent}  </release>',
        '',
    ))
    updated = xml[:opening.end()] + entry + xml[opening.end():]
    check_release(updated, number)
    return updated


def is_generated_release_update(before, after):
    if before == after:
        return False
    try:
        first = read_releases(after)[0]
        release_date = date.fromisoformat(first.get('date', ''))
        return prepare_release(before, first.get('version', ''), release_date) == after
    except (ValueError, ET.ParseError):
        return False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--plan', type=Path, required=True)
    parser.add_argument('--metainfo', type=Path, default=METAINFO)
    parser.add_argument('--prepare', action='store_true')
    args = parser.parse_args()
    try:
        number = json.loads(args.plan.read_text(encoding='utf-8'))['desktopVersion']
        xml = args.metainfo.read_bytes().decode('utf-8')
        if args.prepare:
            updated = prepare_release(xml, number, datetime.now(UTC).date())
            if updated != xml:
                args.metainfo.write_bytes(updated.encode('utf-8'))
        else:
            check_release(xml, number)
    except (OSError, KeyError, ValueError, ET.ParseError) as error:
        parser.exit(1, f'{error}\n')
    print(f'AppStream matches desktop tag v{number}.')


if __name__ == '__main__':
    main()
