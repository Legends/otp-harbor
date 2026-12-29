# Desktop application test commands

Use the repository root as the working directory unless stated otherwise.

## Windows host — Avalonia desktop application

Run in **Windows PowerShell** from the repository root:

```powershell
.\platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1 -Configuration Release
```

This publishes and starts the Windows version of `OtpHarbor.UI.Avalonia.Desktop`. It stops an existing
single-instance process by default so the launched window always uses the newly published files.

## Ubuntu Hyper-V VM — full Linux desktop test

Run in **Windows PowerShell** from the repository root while the Ubuntu VM is running and its desktop user is signed in:

```powershell
.\platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1
```

Set up the `otp-harbor-vm` alias in your Windows OpenSSH user configuration
at `$env:USERPROFILE\.ssh\config`. Substitute your own connection details.

```sshconfig
Host otp-harbor-vm
    HostName <vm-address>
    User <vm-username>
    IdentityFile ~/.ssh/<local-key-file>
    IdentitiesOnly yes
    BatchMode yes
```

OpenSSH keeps the connection configuration and key in your user profile.
Both launchers accept `-VmHost` for another host or alias, plus explicit
`-VmUser`, `-SshPort` and `-SshIdentityFile` overrides.

This packages tracked and unignored files from the current Windows working
tree, transfers them over SSH to the VM-local repository, restores the Avalonia
project, and starts it in the Ubuntu desktop session. Build outputs, IDE and
Codex state, Git metadata, Flatpak builder caches, and `artifacts` are excluded.
The temporary archive is removed after synchronization. The runner starts the
application through the signed-in desktop user's systemd service manager, where
the app can request the desktop's PolicyKit prompt. On the Ubuntu VM, use the
local graphical console when testing Linux secure authentication. The runner
derives the product version from the latest reachable semantic Git tag and adds
`+local` to the informational version. The
support report therefore identifies the release baseline without pretending
that the working-tree build is a published package. Git is discovered from
`PATH`, a standalone per-user or machine installation, or a Visual Studio
installation. Use `-GitExecutable` only when Git is installed elsewhere.

The default VM-local repository is `~/source/OTP-Harbor`. A pre-existing
shared mount can be used as the input to the sync:

```powershell
.\platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1 `
    -MountedRepository /mnt/otp-harbor
```

The VM requires `openssh-server`, `rsync`, `tar`, and Python 3. The launcher
reads the SDK version from the synced checkout's `global.json`. On x86-64 Ubuntu,
if the active SDK differs, it reuses a matching user-local SDK or downloads the
Microsoft archive and verifies its pinned SHA-512 before installation.
Provisioning uses `curl`, `flock`, and `sha512sum`. Development SDKs live under
`${XDG_CACHE_HOME:-$HOME/.cache}/otp-harbor`. The resolver moves older SDK caches
out of the application data directory before launching the desktop.
Use another identity explicitly when needed:

```powershell
.\platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1 `
    -SshIdentityFile "$env:USERPROFILE\.ssh\id_ed25519"
```

With an identity file, SSH runs in batch mode: upload and execution do not
prompt for a password, and a missing or rejected key fails immediately.

The VM's persistent address and outbound NAT configuration are documented in
[`UBUNTU_HYPERV_NETWORK.md`](UBUNTU_HYPERV_NETWORK.md). Use the repair helpers there instead of
depending on the changing Hyper-V Default Switch address.

### Reopen an existing Ubuntu build

After deploying once with `Start-LinuxVmDevelopmentBuild.ps1`, use the launcher to reopen the
same build for tests such as **Settings → Security → App Lock**. It uses the deployed build and
the signed-in desktop session. Pass `-Configuration Debug` if you deployed Debug.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Start-DeployedAvaloniaLinuxVm.ps1
```

The desktop launchers, transfer tools, Flatpak installer and camera bridge use
the same local SSH alias. The camera bridge's loopback forwarding port is defined
in [`build/scripts/common/toolchain.json`](../../build/scripts/common/toolchain.json).

### Windows webcam in Ubuntu Camera

Use a signed-in Ubuntu desktop session, Windows PowerShell 7 (`pwsh`), and FFmpeg on both hosts.
The Windows FFmpeg build must support DirectShow and `libx264`. The bridge defaults to the BisonCam
at 640×480. Use `-CameraName` for another DirectShow camera that supports MJPEG at 640×480 and 30 fps.
Set `-FfmpegExecutable` to the Windows executable path if FFmpeg is unavailable on `PATH`.

After booting Ubuntu, prepare the test device once from its desktop terminal if `/dev/video42`
is absent. The Ubuntu test VM kernel includes `v4l2loopback`. Install the guest `ffmpeg`, `acl`,
and PipeWire tools if the corresponding commands are missing.

```bash
sudo modprobe v4l2loopback video_nr=42 card_label=OTP-Harbor-test exclusive_caps=1 &&
sudo udevadm settle &&
sudo setfacl -m "u:$USER:rw" /dev/video42
```

Start the bridge from the Windows repository root and leave that terminal open.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1
```

When it reports ready, open **Camera** in Ubuntu and select **OTP Harbor Hyper-V Camera** if
the app lists multiple cameras. To disable the bridge, press Ctrl+C in the start terminal or run
the following from a second Windows PowerShell terminal.

```powershell
./platforms/linux/scripts/testing/ubuntu-vm/Invoke-HyperVCamera.ps1 -Action Stop
```

Stopping releases the Windows webcam and removes the temporary PipeWire source. The loopback
device stays loaded for another test. The bridge sends video only over the SSH tunnel with
loopback listeners on both machines. It does not record images or set camera portal permissions.

## Ubuntu WSL2/WSLg — fast Linux development test

See the [WSL script guide](../../build/README.md#wsl) for the checkout path,
the Flatpak build and install commands, and the launcher for the current source.

Use WSL/WSLg for quick development checks. Use the full Hyper-V VM for Linux desktop and end-user acceptance testing.
