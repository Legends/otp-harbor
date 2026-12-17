#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help ]]; then
    cat <<'HELP'
Usage: bash scripts/testing/linux/New-OtpHarborLocalFlatpak.sh [--offline]
Builds a local-validation Flatpak from the current tracked working tree.
Use git add -N to include new source files without staging their contents.
Requires the Flatpak manifest and NuGet source list under packaging/flatpak,
the manifest's x86_64 SDK and runtime, flatpak-builder, ostree, appstreamcli,
desktop-file-validate, and Python 3. Outputs bundle metadata as JSON.
Use --offline to require previously downloaded sources. Set
OTP_HARBOR_FLATPAK_STATE_DIR to reuse an existing Flatpak Builder cache.
HELP
    exit 0
fi

download_option=--disable-updates
if [[ ${1:-} == --offline ]]; then
    download_option=--disable-download
    shift
fi
if (( $# )); then
    printf 'Unknown argument. Use --help for usage.\n' >&2
    exit 2
fi

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repo=$(git -C "$script_dir" rev-parse --show-toplevel)
cd -- "$repo"

app=io.github.legends.otp-harbor
branch=local-validation
manifest="packaging/flatpak/$app.yml"
output="$repo/artifacts/flatpak"
cache="${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor/local-flatpak"
state=${OTP_HARBOR_FLATPAK_STATE_DIR:-$cache/builder}

for tool in flatpak flatpak-builder appstreamcli desktop-file-validate ostree python3 flock; do
    command -v "$tool" >/dev/null || { printf 'Required tool is missing: %s\n' "$tool" >&2; exit 1; }
done
if [[ ! -f "$manifest" || ! -f packaging/flatpak/nuget-sources.json ]]; then
    printf 'The local Flatpak manifest and nuget-sources.json are required under packaging/flatpak.\n' >&2
    exit 1
fi
if [[ -n $(git ls-files --unmerged) ]]; then
    printf 'Resolve unmerged files before building the local Flatpak.\n' >&2
    exit 1
fi

mkdir -p -- "$cache" "$state" "$output"
exec 9>"$state/otp-harbor-build.lock"
flock 9
workspace=$(mktemp -d -- "$(realpath -- "$cache")/build.XXXXXXXX")
cleanup() {
    local result=$?
    if (( result == 0 )); then
        rm -rf -- "$workspace"
    else
        printf 'Build workspace retained at %s\n' "$workspace" >&2
    fi
}
trap cleanup EXIT

# Hash a snapshot of the bytes that will be built. Ignore timestamps and deleted files.
git ls-files --cached --deduplicate -z > "$workspace/tracked"
while IFS= read -r -d '' path; do
    if [[ -L "$path" || -d "$path" ]]; then
        printf 'Cannot snapshot a tracked symlink or directory: %s\n' "$path" >&2
        exit 1
    fi
    if [[ -f "$path" ]]; then printf '%s\0' "$path"; fi
done < "$workspace/tracked" |
    tar --create --file "$workspace/source.tar" --no-recursion --mtime=@0 \
        --owner=0 --group=0 --numeric-owner --null --files-from=-
source_hash=$(sha256sum "$workspace/source.tar" | cut -d' ' -f1)

# Use the existing packaging recipe, including its expanded and pinned dependencies.
flatpak-builder --show-manifest "$manifest" > "$workspace/upstream.json"
local_manifest="$workspace/$app.json"
python3 - "$workspace/upstream.json" "$local_manifest" "$source_hash" "$repo/global.json" <<'PY'
import json
import sys
from pathlib import Path

original, destination, source_hash, sdk_policy = sys.argv[1:]
manifest = json.loads(Path(original).read_text(encoding="utf-8"))
module = next(module for module in manifest["modules"] if module["name"] == "otp-harbor")
sources = module["sources"]
git_sources = [i for i, source in enumerate(sources) if source["type"] == "git"]
if len(git_sources) != 1:
    raise SystemExit("Expected one Git source in the OTP Harbor Flatpak module.")
sources[git_sources[0]] = {
    "type": "archive", "path": "source.tar", "sha256": source_hash, "strip-components": 0,
}
# The working tree uses its own pinned SDK and the base recipe uses the tagged source's SDK.
sdk_version = json.loads(Path(sdk_policy).read_text(encoding="utf-8"))["sdk"]["version"]
if sdk_version != "10.0.405":
    raise SystemExit("Update the local Flatpak SDK archive checksum to match global.json.")
sdk_sources = [i for i, source in enumerate(sources) if source.get("dest") == ".dotnet"]
sdk_check_prefix = 'test "$(dotnet --version)" = '
sdk_checks = [i for i, command in enumerate(module["build-commands"]) if command.startswith(sdk_check_prefix)]
if len(sdk_sources) != 1 or len(sdk_checks) != 1:
    raise SystemExit("Expected one SDK archive and one SDK version check in the OTP Harbor Flatpak module.")
sources[sdk_sources[0]] = {
    "type": "archive",
    "url": f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{sdk_version}/dotnet-sdk-{sdk_version}-linux-x64.tar.gz",
    "sha512": "04194d97c08e371b9a91fa0617ad23dc6b228d3f7c776201c01af1433d569f95f3f30c88c6617c3bbc70f54eb8b4c4333a8b02bdb3ec80fb684dce54e2a37da5",
    "strip-components": 0,
    "dest": ".dotnet",
}
module["build-commands"][sdk_checks[0]] = sdk_check_prefix + sdk_version
# The working-tree snapshot already contains the updated upstream AppStream file.
module["sources"] = [
    source for source in sources
    if not (source["type"] == "patch" and source.get("path") == "appstream-release.patch")
]
# Compose AppStream offline for local testing, without fetching public screenshots.
manifest["appstream-compose"] = False
Path(destination).write_text(json.dumps(manifest, sort_keys=True), encoding="utf-8")
PY

read -r runtime sdk platform < <(python3 -c \
    'import json, sys; m = json.load(sys.stdin); print(m["runtime"], m["sdk"], m["runtime-version"])' \
    < "$local_manifest")
runtime_commit=$(flatpak info --arch=x86_64 --show-commit "$runtime" "$platform")
sdk_commit=$(flatpak info --arch=x86_64 --show-commit "$sdk" "$platform")
input_hash=$({
    sha256sum "$local_manifest" "$script_dir/New-OtpHarborLocalFlatpak.sh" | cut -d' ' -f1
    printf '%s\n' "$runtime_commit" "$sdk_commit"
    flatpak --version
    flatpak-builder --version
    appstreamcli --version
} | sha256sum | cut -d' ' -f1)
filename="otp-harbor-local-validation-$input_hash.flatpak"
bundle="$output/$filename"
record="$bundle.build-info"

if [[ -f "$record" && -f "$bundle" ]]; then
    read -r bundle_hash commit < "$record" || true
    if [[ ${bundle_hash:-} =~ ^[0-9a-f]{64}$ && ${commit:-} =~ ^[0-9a-f]{64}$ ]] &&
        printf '%s  %s\n' "$bundle_hash" "$bundle" | sha256sum --check --status; then
        printf 'Reusing verified Flatpak. Build inputs and bundle are unchanged.\n' >&2
        printf '{"file":"%s","sha256":"%s","commit":"%s"}\n' "$filename" "$bundle_hash" "$commit"
        exit 0
    fi
fi

build="$workspace/build"
export_repo="$workspace/repository"
builder_options=(--user --disable-rofiles-fuse "$download_option" --state-dir="$state" --default-branch="$branch")
flatpak-builder "${builder_options[@]}" --build-only "$build" "$local_manifest" >&2

files="$build/files"
desktop-file-validate "$files/share/applications/$app.desktop" >&2
appstreamcli validate --no-net --pedantic "$files/share/metainfo/$app.metainfo.xml" >&2
appstreamcli compose --no-net --prefix / --origin "$app" --result-root "$files" \
    --data-dir "$files/share/app-info/xmls" --icons-dir "$files/share/app-info/icons/flatpak" \
    --components "$app,$app.desktop" "$files" >&2
flatpak-builder "${builder_options[@]}" --finish-only --repo="$export_repo" "$build" "$local_manifest" >&2
flatpak build-bundle "$export_repo" "$workspace/$filename" "$app" "$branch" >&2

ref="app/$app/x86_64/$branch"
commit=$(ostree --repo="$export_repo" rev-parse "$ref")
ostree --repo="$workspace/verify" init --mode=archive
if ! flatpak build-import-bundle "$workspace/verify" "$workspace/$filename" > "$workspace/import.log" 2>&1; then
    cat "$workspace/import.log" >&2
    exit 1
fi
[[ $(ostree --repo="$workspace/verify" rev-parse "$ref") == "$commit" ]]
bundle_hash=$(sha256sum "$workspace/$filename" | cut -d' ' -f1)
cp -- "$workspace/$filename" "$bundle.tmp"
printf '%s  %s\n' "$bundle_hash" "$bundle.tmp" | sha256sum --check --status
mv -f -- "$bundle.tmp" "$bundle"
printf '%s %s\n' "$bundle_hash" "$commit" > "$record.tmp"
mv -f -- "$record.tmp" "$record"
printf '{"file":"%s","sha256":"%s","commit":"%s"}\n' "$filename" "$bundle_hash" "$commit"
