#requires -Version 7.0
<#
.SYNOPSIS
Streams a Windows webcam to the Ubuntu Hyper-V desktop for local camera testing.

.DESCRIPTION
Start keeps the bridge attached to the current terminal. Open Camera in Ubuntu
when the bridge reports ready. Stop can be run from another PowerShell terminal.
See docs/testing/DESKTOP_APP_TEST_COMMANDS.md for the guest loopback setup.

.EXAMPLE
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1

.EXAMPLE
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1 -Action Stop
#>
[CmdletBinding()]
param(
    [ValidateSet('Start', 'Stop')]
    [string]$Action = 'Start',
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9.-]*$')]
    [string]$VmHost,
    [ValidatePattern('^[A-Za-z0-9_][A-Za-z0-9_.-]*$')]
    [string]$VmUser = 'bushido',
    [string]$SshIdentityFile,
    [string]$CameraName = 'BisonCam,NB Pro',
    [string]$FfmpegExecutable,
    [ValidateRange(1024, 65535)]
    [int]$Port,
    [ValidateRange(1, 65535)]
    [int]$SshPort
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $IsWindows) { throw 'Run this script on the Windows Hyper-V host.' }
$vmDefaults = (Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../../../../build/scripts/common/toolchain.json') -Raw | ConvertFrom-Json).ubuntuHyperV
if (-not $PSBoundParameters.ContainsKey('VmHost')) { $VmHost = $vmDefaults.host }
if (-not $PSBoundParameters.ContainsKey('SshPort')) { $SshPort = $vmDefaults.sshPort }
if (-not $PSBoundParameters.ContainsKey('Port')) { $Port = $vmDefaults.cameraForwardPort }
$ssh = (Get-Command ssh.exe -CommandType Application).Source
$destination = "$VmUser@$VmHost"
$unit = 'otp-harbor-hyperv-camera.service'
$sshOptions = @('-o', "Port=$SshPort", '-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes', '-o', 'ConnectTimeout=8',
    '-o', 'ServerAliveInterval=5', '-o', 'ServerAliveCountMax=2')
if (-not $SshIdentityFile) {
    $preferredIdentity = Join-Path $env:USERPROFILE '.ssh/legends'
    if (Test-Path -LiteralPath $preferredIdentity -PathType Leaf) { $SshIdentityFile = $preferredIdentity }
}
if ($SshIdentityFile) {
    $sshOptions += @('-o', 'IdentitiesOnly=yes', '-i', (Resolve-Path -LiteralPath $SshIdentityFile).Path)
}

if ($Action -eq 'Stop') {
    $stopCommand = 'state=$(systemctl --user show --property=LoadState --value {0}) || exit $?; if [ "$state" != not-found ]; then systemctl --user stop {0}; fi' -f $unit
    & $ssh @sshOptions $destination $stopCommand
    if ($LASTEXITCODE -ne 0) { throw 'Could not stop the Ubuntu camera bridge.' }
    Write-Host 'Ubuntu camera bridge stopped.'
    return
}

if ($FfmpegExecutable) {
    $FfmpegExecutable = (Resolve-Path -LiteralPath $FfmpegExecutable).Path
} else {
    $ffmpegCommand = Get-Command ffmpeg.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $portableFfmpeg = Join-Path $env:LOCALAPPDATA 'OTP-Harbor/tools/ffmpeg/bin/ffmpeg.exe'
    if ($ffmpegCommand) { $FfmpegExecutable = $ffmpegCommand.Source }
    elseif (Test-Path -LiteralPath $portableFfmpeg -PathType Leaf) { $FfmpegExecutable = $portableFfmpeg }
    else { throw 'Windows FFmpeg is required. Add ffmpeg.exe to PATH or pass -FfmpegExecutable.' }
}

function Start-BridgeProcess {
    param([string]$Executable, [string[]]$Arguments, [switch]$RedirectGuest)

    $info = [Diagnostics.ProcessStartInfo]::new($Executable)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $RedirectGuest.IsPresent
    $info.RedirectStandardOutput = $RedirectGuest.IsPresent
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    return [Diagnostics.Process]::Start($info)
}

function Wait-GuestMessage {
    param([Diagnostics.Process]$Guest, [string]$Expected)

    $read = $Guest.StandardOutput.ReadLineAsync()
    for ($attempt = 0; $attempt -lt 100; $attempt++) {
        if ($read.Wait(250)) {
            if ($read.Result -eq $Expected) { return }
            break
        }
    }
    throw "The Ubuntu bridge did not report $Expected. Check the preceding guest and FFmpeg diagnostics."
}

$helper = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Run-HyperVCamera.sh')).Replace("`r`n", "`n")
$guestCommand = "systemd-run --user --quiet --collect --wait --pipe --unit=$unit --property=KillMode=mixed --property=TimeoutStopSec=5s /usr/bin/bash -s -- $Port"
$guestArguments = $sshOptions + @('-T', '-o', 'ExitOnForwardFailure=yes',
    '-R', "127.0.0.1:${Port}:127.0.0.1:$Port", $destination, $guestCommand)
$captureArguments = @('-nostdin', '-hide_banner', '-loglevel', 'error', '-rtbufsize', '24M', '-f', 'dshow',
    '-video_size', '640x480', '-framerate', '30', '-vcodec', 'mjpeg', '-i', "video=$CameraName", '-an',
    '-vf', 'fps=15,format=yuv420p', '-c:v', 'libx264', '-preset', 'ultrafast', '-tune', 'zerolatency',
    '-g', '15', '-f', 'mpegts', "tcp://127.0.0.1:${Port}?listen=1&listen_timeout=15000")

$guest = $null
$capture = $null
try {
    $guest = Start-BridgeProcess $ssh $guestArguments -RedirectGuest
    $guest.StandardInput.Write($helper)
    $guest.StandardInput.Close()
    Wait-GuestMessage $guest 'LISTENING'
    $capture = Start-BridgeProcess $FfmpegExecutable $captureArguments
    Wait-GuestMessage $guest 'READY'
    Write-Host 'Camera bridge ready. Open Camera in Ubuntu and select OTP Harbor Hyper-V Camera if needed.'
    Write-Host 'Press Ctrl+C here or run the script with -Action Stop when done.'

    while (-not $guest.WaitForExit(250)) { }
    if ($guest.ExitCode -ne 0) { throw "The Ubuntu camera bridge exited with code $($guest.ExitCode)." }
} finally {
    foreach ($process in @($capture, $guest)) {
        if ($null -eq $process) { continue }
        try {
            if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
        } catch [InvalidOperationException] {
            # The process can exit between HasExited and Kill.
            if (-not $process.HasExited) { throw }
        } finally {
            $process.Dispose()
        }
    }
}
