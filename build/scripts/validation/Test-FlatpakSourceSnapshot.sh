#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
source "$script_dir/../common/FlatpakSource.Common.sh"

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
mkdir -- "$scratch/repo"
cd -- "$scratch/repo"
git init -q
otp_harbor_flatpak_enter_repository "$PWD"

project=src/ui/OtpHarbor.UI.Avalonia.Shared
policy=platforms/linux/packaging/auth/io.github.legends.otp-harbor.flatpak.policy
mkdir -p -- "$project/Assets/Onboarding" "$project/Import" "$project/obj" personal \
    platforms/linux/packaging/flatpak "$(dirname -- "$policy")" build/scripts/common
printf 'obj/\nIgnored.cs\n' > .gitignore
printf 'old source\n' > "$project/Existing.cs"
touch -- "$project/Deleted.cs" global.json platforms/linux/packaging/flatpak/app.yml build/scripts/common/sdk.sha512
git add -- .gitignore "$project/Existing.cs" "$project/Deleted.cs" global.json platforms/linux/packaging/flatpak/app.yml build/scripts/common/sdk.sha512
rm -- "$project/Deleted.cs"
printf 'edited source\n' > "$project/Existing.cs"
printf 'new source\n' > "$project/Import/Import Result.cs"
printf 'Flatpak host action\n' > "$policy"
touch -- "$project/Assets/Onboarding/adding-light.jpg" "$project/Assets/vault.otphbp" \
    "$project/Import/Ignored.cs" "$project/obj/Generated.cs" personal/Scratch.cs \
    platforms/linux/packaging/flatpak/otp-harbor.sh platforms/linux/packaging/flatpak/appsettings.json

otp_harbor_flatpak_source_archive "$scratch/first.tar"
tar -tf "$scratch/first.tar" > "$scratch/actual"
cat > "$scratch/expected" <<'EOF'
.gitignore
build/scripts/common/sdk.sha512
global.json
platforms/linux/packaging/auth/io.github.legends.otp-harbor.flatpak.policy
platforms/linux/packaging/flatpak/app.yml
platforms/linux/packaging/flatpak/appsettings.json
platforms/linux/packaging/flatpak/otp-harbor.sh
src/ui/OtpHarbor.UI.Avalonia.Shared/Assets/Onboarding/adding-light.jpg
src/ui/OtpHarbor.UI.Avalonia.Shared/Existing.cs
src/ui/OtpHarbor.UI.Avalonia.Shared/Import/Import Result.cs
EOF
diff -u -- "$scratch/expected" "$scratch/actual"
[[ $(tar -xOf "$scratch/first.tar" "$project/Existing.cs") == 'edited source' ]]
[[ $(tar -xOf "$scratch/first.tar" "$policy") == 'Flatpak host action' ]]

mkdir -- "$scratch/inputs"
tar -xf "$scratch/first.tar" -C "$scratch/inputs" platforms/linux/packaging/flatpak build/scripts/common global.json
[[ -f "$scratch/inputs/platforms/linux/packaging/flatpak/app.yml" && -f "$scratch/inputs/build/scripts/common/sdk.sha512" ]]

git add -N -- "$project/Import/Import Result.cs" "$policy"
touch -- "$project/Import/Import Result.cs"
otp_harbor_flatpak_source_archive "$scratch/second.tar"
cmp -- "$scratch/first.tar" "$scratch/second.tar"

printf 'revised source\n' > "$project/Import/Import Result.cs"
otp_harbor_flatpak_source_archive "$scratch/revised.tar"
[[ $(tar -xOf "$scratch/revised.tar" "$project/Import/Import Result.cs") == 'revised source' ]]

ln -s -- Existing.cs "$project/Linked.cs"
if otp_harbor_flatpak_source_archive "$scratch/unsafe.tar" 2> "$scratch/error"; then
    printf 'The source snapshot accepted a linked file.\n' >&2
    exit 1
fi
grep -Fq -- "Cannot snapshot a symlink or directory: $project/Linked.cs" "$scratch/error"

# Simulate the Windows worktree pointer even on a native Linux CI runner.
rm -- "$project/Linked.cs"
mv -- .git "$scratch/metadata"
printf 'gitdir: E:/Work trees/metadata\r\n' > .git
(
    wslpath() {
        [[ $1 == -u && $2 == 'E:/Work trees/metadata' ]] || return 1
        printf '%s\n' "$scratch/metadata"
    }
    otp_harbor_flatpak_enter_repository "$PWD"
    otp_harbor_flatpak_source_archive "$scratch/windows.tar"
)
cmp -- "$scratch/revised.tar" "$scratch/windows.tar"
printf 'Verified Flatpak working-tree snapshot contents, reuse, symlink rejection and Windows worktree paths.\n'
