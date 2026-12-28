#!/usr/bin/env bash
set -Eeuo pipefail
source "$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../common" && pwd)/Build.Common.sh"
fixture="$(mktemp -d "${TMPDIR:-/tmp}/otp-harbor-build-reuse.XXXXXX")"
cleanup() {
    case "$fixture" in
        "${TMPDIR:-/tmp}"/otp-harbor-build-reuse.*) rm -rf -- "$fixture" ;;
        *) printf 'Unexpected fixture cleanup path.\n' >&2; return 1 ;;
    esac
}
trap cleanup EXIT
mkdir -p -- "$fixture/build/scripts" "$fixture/src/shared/OtpHarbor.Core" "$fixture/artifacts/output"
printf 'synthetic source' > "$fixture/src/shared/OtpHarbor.Core/Source.cs"
printf 'synthetic config' > "$fixture/global.json"
reuse_sdk='10.0.404'
dotnet() {
    if [[ "$1" == --version ]]; then printf '%s\n' "$reuse_sdk"; return; fi
    printf 'build\n' >> "$fixture/calls"
    [[ ! -f "$fixture/fail" ]] || return 7
    printf '%s\n' "$*" > "$fixture/artifacts/output/App.dll"
}
build() { otp_harbor_cached_build "$fixture" 'fixture' "$fixture/artifacts/output" -- build Synthetic.csproj -c "${1:-Release}"; }
assert_count() { [[ "$(wc -l < "$fixture/calls" | tr -d ' ')" == "$1" ]] || { printf 'Unexpected compilation count.\n' >&2; exit 1; }; }
build; assert_count 1
build; assert_count 1
touch -- "$fixture/src/shared/OtpHarbor.Core/Source.cs"
build; assert_count 1
printf 'changed source' > "$fixture/src/shared/OtpHarbor.Core/Source.cs"
build; assert_count 2
printf 'changed config' > "$fixture/global.json"
build; assert_count 3
build Debug; assert_count 4
printf 'changed output' > "$fixture/artifacts/output/App.dll"
build Debug; assert_count 5
rm -- "$fixture/artifacts/output/App.dll"
build Debug; assert_count 6
reuse_sdk='10.0.405'
build Debug; assert_count 7
touch -- "$fixture/fail"
if build; then printf 'A failed compiler was accepted.\n' >&2; exit 1; fi
assert_count 8
rm -- "$fixture/fail"
build Debug; assert_count 9
mkdir -p -- "$fixture/tests/OtpHarbor.Tests"
printf 'new file' > "$fixture/tests/OtpHarbor.Tests/Added.cs"
build Debug; assert_count 10
rm -- "$fixture/tests/OtpHarbor.Tests/Added.cs"
build Debug; assert_count 11
printf 'new solution' > "$fixture/OtpHarbor.sln"
build Debug; assert_count 12
printf 'new root command' > "$fixture/build.ps1"
build Debug; assert_count 13
printf 'new build settings' > "$fixture/build/Directory.Build.props"
build Debug; assert_count 14
printf 'PASS: Bash unchanged content, source/config/argument/SDK/output changes, failed builds and file additions/removals.\n'

mkdir -p -- "$fixture/build/scripts/common" "$fixture/sdk"
cp -- "$(dirname -- "${BASH_SOURCE[0]}")/../common/resolve-linux-sdk.sh" "$fixture/build/scripts/common/resolve-linux-sdk.sh"
printf '%s\n' '{"sdk":{"version":"10.0.405"}}' > "$fixture/global.json"
printf '%s\n' '#!/usr/bin/env bash' 'printf "10.0.405\n"' > "$fixture/sdk/dotnet"
chmod +x -- "$fixture/sdk/dotnet"
resolved_sdk="$(cd -- "$fixture/artifacts" && PATH="$fixture/sdk:$PATH" \
    bash ../build/scripts/common/resolve-linux-sdk.sh --offline)"
[[ "$resolved_sdk" == "$(realpath -- "$fixture/sdk")" ]] || { printf 'The resolver did not identify the checkout SDK.\n' >&2; exit 1; }
printf 'PASS: the Linux SDK resolver finds the root pin from outside the repository root.\n'
