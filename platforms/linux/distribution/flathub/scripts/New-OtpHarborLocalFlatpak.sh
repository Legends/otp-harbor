#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help ]]; then
    cat <<'HELP'
Usage: bash platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh [--offline] [--rebuild] [--tag vX.Y.Z] [--system-authentication]
Builds a local-validation Flatpak from the working tree, including new,
non-ignored application source files and resources.
Use --tag to build an existing stable desktop tag from its archived contents.
Requires the Flatpak manifest and NuGet source list under platforms/linux/packaging/flatpak,
the manifest's native SDK and runtime, flatpak-builder, ostree, appstreamcli,
desktop-file-validate, and Python 3. Outputs bundle metadata as JSON.
Use --offline to require previously downloaded sources and --rebuild to rerun
Flatpak Builder even when a verified bundle already exists. Set
OTP_HARBOR_FLATPAK_STATE_DIR to reuse an existing Flatpak Builder cache.
Use --system-authentication to grant host PolicyKit access when testing an older manifest that omits it.
HELP
    exit 0
fi

download_option=--disable-updates
rebuild=false
system_authentication=false
tag=
while (( $# )); do
    case "$1" in
        --offline) download_option=--disable-download ;;
        --rebuild) rebuild=true ;;
        --system-authentication) system_authentication=true ;;
        --tag)
            if [[ -n "$tag" || ! ${2:-} =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]]; then
                printf 'Expected one stable desktop tag such as v3.1.0.\n' >&2
                exit 2
            fi
            tag=$2
            shift
            ;;
        *) printf 'Unknown argument: %s. Use --help for usage.\n' "$1" >&2; exit 2 ;;
    esac
    shift
done

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
source "$script_dir/../../../../../build/scripts/common/FlatpakSource.Common.sh"
otp_harbor_flatpak_enter_repository "$script_dir/../../../../.."
repo=$PWD

app=io.github.legends.otp-harbor
branch=local-validation
output="$repo/artifacts/flatpak"
cache="${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor/local-flatpak"
state=${OTP_HARBOR_FLATPAK_STATE_DIR:-$cache/builder}
snapshot_helper="$repo/build/scripts/common/FlatpakSource.Common.sh"

for tool in flatpak flatpak-builder appstreamcli desktop-file-validate ostree python3 flock; do
    command -v "$tool" >/dev/null || { printf 'Required tool is missing: %s\n' "$tool" >&2; exit 1; }
done
recipe_dir=platforms/linux/packaging/flatpak
sdk_dir=build/scripts/common
if [[ -n "$tag" ]]; then
    source_commit=$(git rev-parse --verify "refs/tags/$tag^{commit}")
    if ! git cat-file -e "$source_commit:$recipe_dir/$app.yml" 2>/dev/null; then
        recipe_dir=packaging/flatpak
    fi
    if ! git cat-file -e "$source_commit:$sdk_dir/toolchain.json" 2>/dev/null; then
        sdk_dir=scripts/shared
    fi
    python3 - "$app" "$tag" "$source_commit" "$recipe_dir" <<'PY'
import subprocess
import sys
from xml.etree import ElementTree

app, tag, commit, recipe_dir = sys.argv[1:]
metainfo = subprocess.check_output(["git", "show", f"{commit}:{recipe_dir}/{app}.metainfo.xml"])
release = ElementTree.fromstring(metainfo).find("releases/release")
if release is None or release.get("version") != tag[1:]:
    raise SystemExit(f"The first AppStream release in {tag} must be {tag[1:]}.")
PY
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

if [[ -n "$tag" ]]; then
    git archive --format=tar "$source_commit" > "$workspace/source.tar"
    printf 'Validating %s at %s.\n' "$tag" "$source_commit" >&2
else
    otp_harbor_flatpak_source_archive "$workspace/source.tar"
fi

# Use the same snapshot for the recipe, dependency pins, and build sources.
source_root="$workspace/inputs"
mkdir -- "$source_root"
tar -xf "$workspace/source.tar" -C "$source_root" "$recipe_dir" "$sdk_dir" global.json
manifest="$source_root/$recipe_dir/$app.yml"
cp -- "$source_root/$recipe_dir/nuget-sources.json" "$workspace/nuget-sources.json"
source_hash=$(sha256sum "$workspace/source.tar" | cut -d' ' -f1)

arch=$(flatpak --default-arch)
case "$arch" in
    x86_64) rid=linux-x64 ;;
    aarch64) rid=linux-arm64 ;;
    *) printf 'Unsupported Flatpak architecture %s\n' "$arch" >&2; exit 1 ;;
esac
flatpak-builder --show-manifest "$manifest" > "$workspace/upstream.json"
read -r runtime sdk platform extension < <(python3 -c \
    'import json, sys; m = json.load(sys.stdin); print(m["runtime"], m["sdk"], m["runtime-version"], m["sdk-extensions"][0])' \
    < "$workspace/upstream.json")
runtime_commit=$(flatpak info --arch="$arch" --show-commit "$runtime" "$platform")
sdk_commit=$(flatpak info --arch="$arch" --show-commit "$sdk" "$platform")
extension_location=$(flatpak info --arch="$arch" --show-location "$extension" "$platform" 2>/dev/null || true)
local_manifest="$workspace/$app.json"
extension_used=$(python3 - "$workspace/upstream.json" "$local_manifest" "$source_hash" \
    "$source_root/global.json" "$sdk_dir" "$rid" "$extension_location" "$system_authentication" <<'PY'
import json
import re
import sys
from pathlib import Path

original, destination, source_hash, sdk_policy, sdk_dir, rid, extension_location, system_authentication = sys.argv[1:]
manifest = json.loads(Path(original).read_text(encoding="utf-8"))
module = next(module for module in manifest["modules"] if module["name"] == "otp-harbor")
sources = module["sources"]
source = next(source for source in sources if source.get("path") == "source.tar")
source["sha256"] = source_hash

sdk_version = json.loads(Path(sdk_policy).read_text(encoding="utf-8"))["sdk"]["version"]
if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", sdk_version):
    raise SystemExit("Expected a stable SDK version in global.json.")
module["build-commands"].insert(0, f'test "$(dotnet --version)" = {sdk_version}')
use_extension = bool(extension_location) and (Path(extension_location) / "files/lib/sdk" / sdk_version).is_dir()
if not use_extension:
    pin = Path(sdk_policy).parent / sdk_dir / f"{rid}-sdk.sha512"
    sdk_digest, archive = pin.read_text().split()
    if archive != f"dotnet-sdk-{sdk_version}-{rid}.tar.gz" or not re.fullmatch(r"[0-9a-f]{128}", sdk_digest):
        raise SystemExit(f"Update {pin.name} to match global.json.")
    manifest.pop("sdk-extensions")
    root = "/run/build/otp-harbor/.dotnet"
    module["build-options"]["prepend-path"] = root
    module["build-options"]["env"]["DOTNET_ROOT"] = root
    sources.append({
        "type": "archive",
        "url": f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{sdk_version}/{archive}",
        "sha512": sdk_digest,
        "strip-components": 0,
        "dest": ".dotnet",
    })

manifest["appstream-compose"] = False
policykit_permission = "--system-talk-name=org.freedesktop.PolicyKit1"
if system_authentication == "true" and policykit_permission not in manifest["finish-args"]:
    manifest["finish-args"].append(policykit_permission)
Path(destination).write_text(json.dumps(manifest, sort_keys=True), encoding="utf-8")
print("yes" if use_extension else "no")
PY
)

extension_commit=
if [[ $extension_used == yes ]]; then
    extension_commit=$(flatpak info --arch="$arch" --show-commit "$extension" "$platform")
fi
input_hash=$({
    sha256sum "$local_manifest" "$script_dir/New-OtpHarborLocalFlatpak.sh" | cut -d' ' -f1
    if [[ -z "$tag" ]]; then sha256sum "$snapshot_helper" | cut -d' ' -f1; fi
    printf '%s\n' "$arch" "$runtime_commit" "$sdk_commit" "$extension_commit"
    flatpak --version
    flatpak-builder --version
    appstreamcli --version
} | sha256sum | cut -d' ' -f1)
filename="otp-harbor-local-validation-$input_hash.flatpak"
bundle="$output/$filename"
record="$bundle.build-info"

if [[ $rebuild == false && -f "$record" && -f "$bundle" ]]; then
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
builder_options=(--user --arch="$arch" --disable-rofiles-fuse "$download_option" --state-dir="$state" --default-branch="$branch")
flatpak-builder "${builder_options[@]}" --build-only "$build" "$local_manifest" >&2

files="$build/files"
desktop-file-validate "$files/share/applications/$app.desktop" >&2
appstreamcli validate --no-net --pedantic "$files/share/metainfo/$app.metainfo.xml" >&2
appstreamcli compose --no-net --prefix / --origin "$app" --result-root "$files" \
    --data-dir "$files/share/app-info/xmls" --icons-dir "$files/share/app-info/icons/flatpak" \
    --components "$app,$app.desktop" "$files" >&2
flatpak-builder "${builder_options[@]}" --finish-only --repo="$export_repo" "$build" "$local_manifest" >&2
flatpak build-bundle --arch="$arch" --runtime-repo=https://dl.flathub.org/repo/flathub.flatpakrepo \
    "$export_repo" "$workspace/$filename" "$app" "$branch" >&2

ref="app/$app/$arch/$branch"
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
