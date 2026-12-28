#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
source "$script_dir/../shared/FlatpakSource.Common.sh"

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
mkdir -- "$scratch/repo"
cd -- "$scratch/repo"
git init -q

project=OtpHarbor.UI.Avalonia.Shared
mkdir -p -- "$project/Assets/Onboarding" "$project/Import" "$project/obj" personal packaging/flatpak scripts/shared
printf 'obj/\nIgnored.cs\n' > .gitignore
printf 'old source\n' > "$project/Existing.cs"
touch -- "$project/Deleted.cs" global.json packaging/flatpak/app.yml scripts/shared/sdk.sha512
git add -- .gitignore "$project/Existing.cs" "$project/Deleted.cs" global.json packaging/flatpak/app.yml scripts/shared/sdk.sha512
rm -- "$project/Deleted.cs"
printf 'edited source\n' > "$project/Existing.cs"
printf 'new source\n' > "$project/Import/Import Result.cs"
touch -- "$project/Assets/Onboarding/adding-light.jpg" "$project/Assets/vault.otphbp" \
    "$project/Import/Ignored.cs" "$project/obj/Generated.cs" personal/Scratch.cs \
    packaging/flatpak/otp-harbor.sh packaging/flatpak/publish-desktop.sh

otp_harbor_flatpak_source_archive "$scratch/first.tar"
tar -tf "$scratch/first.tar" > "$scratch/actual"
cat > "$scratch/expected" <<'EOF'
.gitignore
OtpHarbor.UI.Avalonia.Shared/Assets/Onboarding/adding-light.jpg
OtpHarbor.UI.Avalonia.Shared/Existing.cs
OtpHarbor.UI.Avalonia.Shared/Import/Import Result.cs
global.json
packaging/flatpak/app.yml
packaging/flatpak/otp-harbor.sh
packaging/flatpak/publish-desktop.sh
scripts/shared/sdk.sha512
EOF
diff -u -- "$scratch/expected" "$scratch/actual"
[[ $(tar -xOf "$scratch/first.tar" "$project/Existing.cs") == 'edited source' ]]

mkdir -- "$scratch/inputs"
tar -xf "$scratch/first.tar" -C "$scratch/inputs" packaging/flatpak scripts/shared global.json
[[ -f "$scratch/inputs/packaging/flatpak/app.yml" && -f "$scratch/inputs/scripts/shared/sdk.sha512" ]]

git add -N -- "$project/Import/Import Result.cs"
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
printf 'Verified Flatpak working-tree snapshot contents, reuse, and symlink rejection.\n'
