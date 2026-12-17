#!/usr/bin/env bash

set -Eeuo pipefail

script_directory="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repository_root="$script_directory"
while [[ ! -f "$repository_root/OtpHarbor.sln" || ! -d "$repository_root/scripts/testing" ]]; do
    if [[ "$repository_root" == / ]]; then
        printf 'Cannot find the OTP Harbor repository above %s.\n' "$script_directory" >&2
        exit 2
    fi
    repository_root="$(dirname -- "$repository_root")"
done
kernel_release="$(uname -r)"

if [[ -z "${WSL_DISTRO_NAME:-}" && ! "$kernel_release" =~ [Mm]icrosoft ]]; then
    printf 'This launcher is intended for WSL testing.\n' >&2
    exit 2
fi

scale_factor="${AVALONIA_GLOBAL_SCALE_FACTOR:-2}"
if [[ ! "$scale_factor" =~ ^(([1-9][0-9]*)([.][0-9]+)?|0[.][0-9]*[1-9][0-9]*)$ ]]; then
    printf 'AVALONIA_GLOBAL_SCALE_FACTOR must be a positive number.\n' >&2
    exit 2
fi

export AVALONIA_GLOBAL_SCALE_FACTOR="$scale_factor"

cd -- "$repository_root"
if ! dotnet --version >/dev/null 2>&1; then
    for candidate in "${DOTNET_ROOT:-$HOME/.dotnet}/dotnet" "$HOME/.dotnet/dotnet" \
        "${XDG_DATA_HOME:-$HOME/.local/share}"/otp-harbor/flatpak-setup/dotnet-*/dotnet; do
        if [[ -x "$candidate" ]] && "$candidate" --version >/dev/null 2>&1; then
            export DOTNET_ROOT="${candidate%/dotnet}"
            export PATH="$DOTNET_ROOT:$PATH"
            break
        fi
    done
fi

restore_options=()
if [[ "${1:-}" == --offline ]]; then
    shift
    nuget_feed="${OTP_HARBOR_WSL_NUGET_FEED:-${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor/wsl-nuget-feed}"
    if [[ ! -d "$nuget_feed" ]]; then
        printf 'The offline NuGet feed is missing at %s. Set OTP_HARBOR_WSL_NUGET_FEED to a local folder containing the required .nupkg files.\n' "$nuget_feed" >&2
        exit 2
    fi
    export NUGET_CERT_REVOCATION_MODE=offline
    restore_options+=(--source "$nuget_feed" -p:NuGetAudit=false)
    printf 'Using local NuGet feed %s.\n' "$nuget_feed"
fi

printf 'Starting OTP Harbor under WSL with Avalonia scale %s.\n' "$scale_factor"
source "$repository_root/scripts/shared/Build.Common.sh"
otp_harbor_build_for_run "$repository_root" 'OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj' Debug \
    "${restore_options[@]}" "$@"
exec dotnet run \
    --project OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj \
    --configuration Debug \
    --no-build \
    "$@"
