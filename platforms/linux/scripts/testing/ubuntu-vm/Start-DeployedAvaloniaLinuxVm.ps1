<#
.SYNOPSIS
Opens the Avalonia desktop app previously deployed to the Ubuntu VM.

.DESCRIPTION
Starts the existing build in the signed-in desktop session. Repeating the command
while that build is running reports the existing process.

.EXAMPLE
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1

.EXAMPLE
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    [string]$VmHost,
    [string]$VmUser = 'bushido',
    [string]$SshIdentityFile,
    [string]$VmRepository = '~/source/OTP-Harbor',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [ValidateRange(1, 65535)]
    [int]$SshPort
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$vmDefaults = (Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../../../../build/scripts/common/toolchain.json') -Raw | ConvertFrom-Json).ubuntuHyperV
if (-not $PSBoundParameters.ContainsKey('VmHost')) { $VmHost = $vmDefaults.host }
if (-not $PSBoundParameters.ContainsKey('SshPort')) { $SshPort = $vmDefaults.sshPort }

$ssh = (Get-Command ssh -CommandType Application).Source
$sshOptions = @('-o', "Port=$SshPort", '-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes', '-o', 'ConnectTimeout=8')
if (-not $SshIdentityFile) {
    $preferredIdentity = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.ssh/legends'
    if (Test-Path -LiteralPath $preferredIdentity -PathType Leaf) { $SshIdentityFile = $preferredIdentity }
}
if ($SshIdentityFile) {
    $sshOptions += @('-o', 'IdentitiesOnly=yes', '-i', (Resolve-Path -LiteralPath $SshIdentityFile).Path)
}

$launchScript = @'
set -euo pipefail
repo=$(printf '%s' "$1" | base64 --decode)
configuration=$2
case "$repo" in '~/'*) repo="$HOME/${repo:2}" ;; esac
if [[ ! -d $repo ]]; then
    printf 'Ubuntu checkout not found: %s. Deploy it with Sync-Restore-Run-AvaloniaLinuxVm.ps1.\n' "$repo" >&2
    exit 1
fi
cd -P -- "$repo"
framework=$(python3 -c 'from xml.etree import ElementTree as ET; print(ET.parse("Directory.Build.props").findtext("./PropertyGroup/OtpHarborTargetFramework", ""))')
deployed_root="$PWD/src/ui/OtpHarbor.UI.Avalonia.Desktop/bin"
app="$deployed_root/$configuration/$framework/TOTP.UI.Avalonia.Desktop"
if [[ -z $framework || ! -x $app || ! -f $app.runtimeconfig.json ]]; then
    printf 'No deployed %s app was found at %s. Run Sync-Restore-Run-AvaloniaLinuxVm.ps1 for this configuration.\n' "$configuration" "$app" >&2
    exit 1
fi

export XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/run/user/$(id -u)}
export DBUS_SESSION_BUS_ADDRESS=${DBUS_SESSION_BUS_ADDRESS:-unix:path=$XDG_RUNTIME_DIR/bus}
session_environment=$(systemctl --user show-environment)
if ! grep -Eq '^(DISPLAY|WAYLAND_DISPLAY)=.+' <<<"$session_environment"; then
    printf 'Sign in to the Ubuntu desktop session before launching OTP Harbor.\n' >&2
    exit 1
fi
while IFS= read -r entry; do
    case "$entry" in XDG_DATA_HOME=*) export "$entry" ;; esac
done <<<"$session_environment"

exec 9>"$XDG_RUNTIME_DIR/otp-harbor-deployed-launch.lock"
flock -w 10 9
dotnet_root=$(bash build/scripts/common/resolve-linux-sdk.sh --offline)
app=$(python3 platforms/linux/scripts/testing/ubuntu-vm/register-avalonia-vm-desktop.py "$configuration" "$dotnet_root")
for pid in $(pgrep -u "$(id -u)" -f 'TOTP[.]UI[.]Avalonia[.]Desktop' || :); do
    running_app=$(readlink -- "/proc/$pid/exe" || :)
    if [[ $running_app == "$deployed_root/"*/TOTP.UI.Avalonia.Desktop ]]; then
        printf 'A deployed OTP Harbor build is already running in Ubuntu (PID %s).\n' "$pid"
        exit 0
    fi
done

systemd-run --user --quiet --collect --service-type=exec --description='OTP Harbor deployed desktop' \
    --working-directory="$PWD" --setenv="DOTNET_ROOT=$dotnet_root" "$app"
printf 'Opened the deployed %s app in the Ubuntu desktop session.\n' "$configuration"
'@

$encodedScript = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($launchScript.Replace("`r`n", "`n")))
$encodedRepository = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($VmRepository))
$remoteCommand = "printf '%s' '$encodedScript' | base64 --decode | bash -s -- '$encodedRepository' '$Configuration'"
& $ssh @sshOptions -- "$VmUser@$VmHost" $remoteCommand
if ($LASTEXITCODE -ne 0) { throw "The Ubuntu app launcher failed with exit code $LASTEXITCODE." }
