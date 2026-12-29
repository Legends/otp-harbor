#!/usr/bin/env bash
# Print the SDK root for the current checkout. Diagnostics go to stderr.
set -euo pipefail
cd -- "$(dirname -- "$0")/../../.."
version=$(python3 -c 'import json; print(json.load(open("global.json"))["sdk"]["version"])')
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
matches() { [[ -x "$1" && "$("$1" --version 2>/dev/null)" == "$version" ]]; }

# The application owns the otp-harbor data directory. Keep development SDKs in the cache.
cache_root="${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor"
base="$cache_root/dotnet"
move_legacy_tool_cache() (
    local source="$1" destination="$2" archived
    [[ "$source" != "$destination" && -d "$source" && ! -L "$source" ]] || return 0
    mkdir -p -- "$cache_root"
    exec 8>"$cache_root/.sdk-cache-migration.lock"
    flock 8
    [[ -d "$source" && ! -L "$source" ]] || return 0
    if [[ -e "$destination" || -L "$destination" ]]; then
        archived="$(mktemp -d "$cache_root/legacy-sdk-cache.XXXXXXXX")"
        destination="$archived/${source##*/}"
    fi
    mv -T --no-clobber -- "$source" "$destination"
)
move_legacy_tool_cache "$HOME/.local/share/otp-harbor/dotnet" "$base"
move_legacy_tool_cache "${XDG_DATA_HOME:-$HOME/.local/share}/otp-harbor/flatpak-setup" "$cache_root/flatpak-setup"

for candidate in "$(command -v dotnet || true)" "${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" "$HOME/.dotnet/dotnet" \
    "$cache_root"/flatpak-setup/dotnet-*/dotnet; do
    if matches "$candidate"; then
        dirname -- "$(realpath -- "$candidate")"
        exit 0
    fi
done

root="$base/$version"
mkdir -p -- "$base"
exec 9>"$root.install.lock"
flock 9
if ! matches "$root/dotnet"; then
    if [[ ${1:-} == --offline ]]; then
        printf 'SDK %s is missing. Run once online or install it before using --offline.\n' "$version" >&2
        exit 1
    fi
    if [[ -e "$root" ]]; then
        printf 'Existing SDK at %s failed version verification. Inspect it before retrying.\n' "$root" >&2
        exit 1
    fi
    case $(uname -m) in
        x86_64) rid=linux-x64 ;;
        aarch64) rid=linux-arm64 ;;
        *) printf 'Install SDK %s for this architecture.\n' "$version" >&2; exit 1 ;;
    esac
    archive="dotnet-sdk-$version-$rid.tar.gz"
    pin="$PWD/build/scripts/common/$rid-sdk.sha512"
    read -r digest filename < "$pin"
    if [[ $filename != "$archive" || ! $digest =~ ^[[:xdigit:]]{128}$ ]]; then
        printf 'Update %s to match global.json.\n' "$pin" >&2
        exit 1
    fi
    stage=$(mktemp -d "$base/.install.XXXXXXXX")
    trap 'rm -rf -- "$stage"' EXIT
    printf 'Installing .NET SDK %s in %s ...\n' "$version" "$root" >&2
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --retry 2 \
        "https://builds.dotnet.microsoft.com/dotnet/Sdk/$version/$archive" -o "$stage/$archive"
    (cd "$stage" && sha512sum --check --status "$pin") || { printf 'SDK checksum verification failed.\n' >&2; exit 1; }
    mkdir "$stage/sdk"
    tar -xzf "$stage/$archive" -C "$stage/sdk"
    matches "$stage/sdk/dotnet"
    mv -T -- "$stage/sdk" "$root"
fi
printf '%s\n' "$root"
