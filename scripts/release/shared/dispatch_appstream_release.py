"""Start the protected release workflow after preparing desktop AppStream."""

import json
import os
from pathlib import Path
import re
import subprocess
import sys

from release_appstream import METAINFO, check_release
from release_plan import stable_tag


REPOSITORY = 'Legends/otp-harbor'
BRANCH_PREFIX = 'automation/desktop-release/'


def merged_request(event):
    pr = event['pull_request']
    if (event['action'] != 'closed' or not pr['merged'] or pr['base']['ref'] != 'master'
            or pr['head']['repo']['full_name'] != REPOSITORY):
        raise ValueError('Expected a same-repository pull request merged into master.')
    branch = pr['head']['ref']
    if not branch.startswith(BRANCH_PREFIX):
        raise ValueError('This pull request does not use a desktop release preparation branch.')
    scope, separator, tag = branch[len(BRANCH_PREFIX):].partition('/')
    if not separator:
        raise ValueError('The preparation branch must specify the release scope and desktop tag.')

    number = pr['number']
    if type(number) is not int or number < 1:
        raise ValueError('Expected a valid GitHub pull request number.')
    pages = json.loads(subprocess.check_output([
        'gh', 'api', '--paginate', '--slurp', f'repos/{REPOSITORY}/pulls/{number}/files',
    ], text=True))
    files = [entry for page in pages for entry in page]
    if len(files) != 1 or files[0]['filename'] != METAINFO.as_posix() or files[0]['status'] != 'modified':
        raise ValueError('The merged release preparation PR must modify only the AppStream file.')
    return scope, tag, pr['merge_commit_sha']


def dispatch(environ):
    if environ.get('GITHUB_REPOSITORY') != REPOSITORY or environ.get('GITHUB_REF') != 'refs/heads/master':
        raise ValueError('Release handoff requires the upstream master branch.')
    event_name = environ['GITHUB_EVENT_NAME']
    if event_name == 'pull_request':
        event = json.loads(Path(environ['GITHUB_EVENT_PATH']).read_text(encoding='utf-8'))
        scope, tag, source = merged_request(event)
    elif event_name == 'workflow_dispatch':
        scope, tag, source = (environ[key] for key in ('RELEASE_SCOPE', 'DESKTOP_TAG', 'GITHUB_SHA'))
    else:
        raise ValueError('Expected a prepared release request or an AppStream PR merge.')

    family, _ = stable_tag(tag)
    if scope not in ('desktop', 'all') or family != 'desktop':
        raise ValueError('Release handoff requires desktop or combined scope and a stable desktop tag.')
    if not isinstance(source, str) or not re.fullmatch(r'[0-9a-f]{40}', source):
        raise ValueError('Expected the immutable AppStream source commit.')
    if subprocess.check_output(['git', 'rev-parse', 'HEAD'], text=True).strip() != source:
        raise ValueError('The AppStream checkout differs from the prepared source commit.')

    number = tag.removeprefix('v')
    check_release(METAINFO.read_text(encoding='utf-8'), number)
    subprocess.run([
        'gh', 'workflow', 'run', 'release.yml', '--repo', REPOSITORY, '--ref', 'master',
        '-f', f'scope={scope}', '-f', f'desktop_version={number}', '-f', 'android_version=auto',
        '-f', 'mode=approval', '-f', 'store_action=prepare',
    ], check=True)
    summary = Path(environ['GITHUB_STEP_SUMMARY'])
    with summary.open('a', encoding='utf-8') as file:
        file.write(f'Started the {scope} release for desktop {tag} in approval mode.\n\n'
                   f'[Release OTP Harbor](https://github.com/{REPOSITORY}/actions/workflows/release.yml)\n')


if __name__ == '__main__':
    try:
        dispatch(os.environ)
    except (OSError, KeyError, TypeError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(f'Release handoff failed: {error}')
