<#
.SYNOPSIS
Copies, verifies, and installs an OTP Harbor local-validation Flatpak on the Ubuntu VM.

.EXAMPLE
.\scripts\testing\linux\Install-OtpHarborFlatpakOnUbuntuVm.ps1
Builds or reuses a bundle from the working tree, including new application source files and resources, then installs it.

.EXAMPLE
.\scripts\testing\linux\Install-OtpHarborFlatpakOnUbuntuVm.ps1 .\otp-harbor-validation.flatpak
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$BundlePath,
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string]$ExpectedSha256,
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string]$ExpectedCommit,
    [string]$VmHost,
    [string]$VmUser = 'bushido',
    [string]$SshIdentityFile,
    [ValidateRange(1, 65535)]
    [int]$SshPort
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$vmDefaults = (Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../shared/toolchain.json') -Raw | ConvertFrom-Json).ubuntuHyperV
if (-not $PSBoundParameters.ContainsKey('VmHost')) { $VmHost = $vmDefaults.host }
if (-not $PSBoundParameters.ContainsKey('SshPort')) { $SshPort = $vmDefaults.sshPort }

if (-not $BundlePath) {
    $repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
    Push-Location -LiteralPath $repositoryRoot
    try {
        $buildScript = './scripts/testing/linux/New-OtpHarborLocalFlatpak.sh'
        if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
            $buildResult = & wsl --exec bash $buildScript
        } else {
            $buildResult = & bash $buildScript
        }
        if ($LASTEXITCODE -ne 0) {
            throw "Local Flatpak build failed with exit code $LASTEXITCODE."
        }
    } finally {
        Pop-Location
    }

    $built = $buildResult | ConvertFrom-Json
    if ($built.file -cnotmatch '^otp-harbor-local-validation-[0-9a-f]{64}\.flatpak$' -or
        $built.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $built.commit -cnotmatch '^[0-9a-f]{64}$') {
        throw 'The local Flatpak build returned invalid bundle metadata.'
    }
    if (($ExpectedSha256 -and $ExpectedSha256 -ine $built.sha256) -or
        ($ExpectedCommit -and $ExpectedCommit -ine $built.commit)) {
        throw 'The built Flatpak does not match the requested checksum or commit.'
    }
    $BundlePath = Join-Path (Join-Path $repositoryRoot 'artifacts/flatpak') $built.file
    $ExpectedSha256 = $built.sha256
    $ExpectedCommit = $built.commit
    Write-Host "Local Flatpak bundle: $BundlePath"
}

if (-not (Test-Path -LiteralPath $BundlePath -PathType Leaf) -or
    [IO.Path]::GetExtension($BundlePath) -ine '.flatpak') {
    throw "Flatpak bundle '$BundlePath' was not found or does not end in .flatpak."
}
$localHash = (Get-FileHash -LiteralPath $BundlePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($ExpectedSha256 -and $localHash -ine $ExpectedSha256) {
    throw 'The local Flatpak bundle does not match the expected SHA-256.'
}

if (-not $SshIdentityFile) {
    $defaultIdentity = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.ssh/legends'
    if (Test-Path -LiteralPath $defaultIdentity -PathType Leaf) { $SshIdentityFile = $defaultIdentity }
}
$sshOptions = @('-o', "Port=$SshPort", '-o', 'ConnectTimeout=15', '-o', 'BatchMode=yes')
if ($SshIdentityFile) {
    $SshIdentityFile = (Resolve-Path -LiteralPath $SshIdentityFile).Path
    $sshOptions += @('-i', $SshIdentityFile, '-o', 'IdentitiesOnly=yes')
}

& (Join-Path $PSScriptRoot 'CopyFileToUbuntu.ps1') -SourceFile $BundlePath `
    -VmHost $VmHost -VmUser $VmUser -SshIdentityFile $SshIdentityFile -SshPort $SshPort

$name = [IO.Path]::GetFileName($BundlePath)
$encodedName = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($name))
$destination = "${VmUser}@${VmHost}"
$remoteScript = @'
set -euo pipefail
app=io.github.legends.otp-harbor
branch=local-validation
name=$(printf '%s' "$1" | base64 -d)
bundle="$HOME/Downloads/$name"
expected_commit=$3
command -v flatpak >/dev/null || { echo 'Flatpak is required on the Ubuntu VM.' >&2; exit 1; }
printf '%s  %s\n' "$2" "$bundle" | sha256sum --check --status || {
    echo 'The transferred Flatpak bundle failed SHA-256 verification.' >&2
    exit 1
}

user_flatpak_dir=${FLATPAK_USER_DIR:-${XDG_DATA_HOME:-$HOME/.local/share}/flatpak}
current_link="$user_flatpak_dir/app/$app/current"
previous_ref=$(readlink -- "$current_link" || true)
restore_default() {
    if [[ -n "$previous_ref" && $(readlink -- "$current_link" || true) != "$previous_ref" ]]; then
        flatpak make-current --user "$app" "${previous_ref##*/}"
    fi
}
trap restore_default EXIT
installed_commit=$(flatpak info --user --show-commit "$app" "$branch" 2>/dev/null || true)
if [[ -z "$expected_commit" || "$installed_commit" != "$expected_commit" ]]; then
    flatpak install --user --noninteractive --assumeyes --no-related --or-update --bundle "$bundle"
fi

installed_commit=$(flatpak info --user --show-commit "$app" "$branch")
if [[ -n "$expected_commit" && "$installed_commit" != "$expected_commit" ]]; then
    echo "Installed commit $installed_commit does not match expected commit $expected_commit." >&2
    exit 1
fi
printf 'Verified %s/%s at %s\n' "$app" "$branch" "$installed_commit"
'@
$expectedCommitLower = ([string]$ExpectedCommit).ToLowerInvariant()
$remoteScript | & ssh @sshOptions $destination "tr -d '\r' | bash -s -- '$encodedName' '$localHash' '$expectedCommitLower'"
if ($LASTEXITCODE -ne 0) {
    throw "Flatpak installation or verification failed on $destination with exit code $LASTEXITCODE."
}
Write-Host 'run this command inside ubuntu vm: flatpak run --branch=local-validation io.github.legends.otp-harbor'
