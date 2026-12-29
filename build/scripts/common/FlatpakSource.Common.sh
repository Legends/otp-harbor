#!/usr/bin/env bash

# Windows Git records an absolute drive path in a linked worktree's .git file.
# Translate it for Linux Git without changing the checkout or the shared index.
otp_harbor_flatpak_enter_repository() {
    cd -- "$1"
    local pointer
    if [[ -f .git ]] && command -v wslpath >/dev/null; then
        IFS= read -r pointer < .git
        if [[ $pointer =~ ^gitdir:\ ([A-Za-z]:[\\/].*)$ ]]; then
            GIT_DIR=$(wslpath -u "${BASH_REMATCH[1]%$'\r'}")
            export GIT_DIR GIT_WORK_TREE="$PWD"
        fi
    fi
    [[ $(git rev-parse --show-toplevel) == "$PWD" ]]
}

# Run from the repository root. Archive working-tree bytes with stable ordering
# and metadata so staging a file or touching it does not invalidate reuse.
otp_harbor_flatpak_source_archive() (
    set -euo pipefail
    local archive=$1 unmerged path
    unmerged=$(git ls-files --unmerged)
    if [[ -n "$unmerged" ]]; then
        printf 'Resolve unmerged files before building the local Flatpak.\n' >&2
        exit 1
    fi

    {
        git ls-files --cached --deduplicate -z || exit
        # Include new build inputs without picking up unrelated local files.
        git ls-files --others --exclude-standard -z -- \
            ':(glob)src/*/OtpHarbor.*/**/*.'{cs,csproj,props,targets,axaml,resx} \
            ':(glob)src/*/OtpHarbor.*/Assets/**/*.'{png,jpg,jpeg,webp,svg,ico,ttf,otf} \
            ':(glob)platforms/linux/packaging/flatpak/**/*.'{c,h,desktop,xml,yml,yaml,json,sh} \
            ':(glob)platforms/linux/packaging/auth/*.flatpak.policy' \
            ':(glob)Directory.*.props' ':(glob)Directory.*.targets'
    } | LC_ALL=C sort -zu | while IFS= read -r -d '' path; do
        if [[ -L "$path" || -d "$path" ]]; then
            printf 'Cannot snapshot a symlink or directory: %s\n' "$path" >&2
            exit 1
        fi
        if [[ -f "$path" ]]; then printf '%s\0' "$path"; fi
    done | tar --create --file "$archive" --no-recursion --mtime=@0 \
        --owner=0 --group=0 --numeric-owner --null --files-from=-
)
