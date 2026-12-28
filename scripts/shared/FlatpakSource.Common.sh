#!/usr/bin/env bash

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
            ':(glob)OtpHarbor.*/**/*.'{cs,csproj,props,targets,axaml,resx} \
            ':(glob)OtpHarbor.*/Assets/**/*.'{png,jpg,jpeg,webp,svg,ico,ttf,otf} \
            ':(exclude,glob)OtpHarbor.Tests*/**' \
            ':(glob)packaging/flatpak/**/*.'{c,h,desktop,xml,yml,yaml,json,sh} \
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
