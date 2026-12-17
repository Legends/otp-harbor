#Requires -Version 7.2
<#
.SYNOPSIS
Replaces an installed native OTP Harbor package on antiX or Debian.

.DESCRIPTION
Run on the Linux machine with the test DEB beside this script. The script
validates the package before removing any installed totp-manager or otp-harbor
package. It uses dpkg remove to retain configuration and APT to install dependencies.

.EXAMPLE
pwsh -File ./Install-OtpHarborDeb.ps1 'otp-harbor_3.0.8~bookworm.test5_amd64.deb'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidatePattern('^[^/\\]+\.deb$')]
    [string]$FileName
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

if (-not $IsLinux) {
    throw 'Run this script with PowerShell on the antiX or Debian machine where you want to install OTP Harbor.'
}

function Invoke-Checked {
    param([string]$Command, [string[]]$Arguments)

    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Command failed with exit code $LASTEXITCODE."
    }
}

function Invoke-PackageCommand {
    param([string]$Command, [string[]]$Arguments)

    if ($useSudo) {
        Invoke-Checked 'sudo' (@('--', $Command) + $Arguments)
    }
    else {
        Invoke-Checked $Command $Arguments
    }
}

$packagePath = Join-Path $PSScriptRoot $FileName
if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
    throw "Copy '$FileName' next to this script before running it."
}

$useSudo = (Invoke-Checked 'id' @('-u')) -ne '0'
$stagingDirectory = Invoke-Checked 'mktemp' @('-d', '/tmp/otp-harbor-deb.XXXXXXXX')
try {
    # APT's _apt user needs to be able to read the package even when the source directory is private.
    $stagedPackage = Join-Path $stagingDirectory 'otp-harbor.deb'
    Copy-Item -LiteralPath $packagePath -Destination $stagedPackage
    Invoke-Checked 'chmod' @('755', $stagingDirectory)
    Invoke-Checked 'chmod' @('644', $stagedPackage)

    $packageName = Invoke-Checked 'dpkg-deb' @('--field', $stagedPackage, 'Package')
    $version = Invoke-Checked 'dpkg-deb' @('--field', $stagedPackage, 'Version')
    $architecture = Invoke-Checked 'dpkg-deb' @('--field', $stagedPackage, 'Architecture')
    $hostArchitecture = Invoke-Checked 'dpkg' @('--print-architecture')
    if ($packageName -cne 'otp-harbor' -or -not $version -or $architecture -cne $hostArchitecture) {
        throw "Expected an otp-harbor package for $hostArchitecture."
    }

    $contents = Invoke-Checked 'dpkg-deb' @('--contents', $stagedPackage)
    if (-not ($contents -cmatch '\s\./usr/bin/otp-harbor$')) {
        throw 'The package must contain the /usr/bin/otp-harbor launcher.'
    }

    Invoke-Checked 'apt-get' @('--simulate', '--no-remove', 'install', $stagedPackage) | Out-Null

    foreach ($package in 'totp-manager', 'otp-harbor') {
        $status = & dpkg-query --show '--showformat=${db:Status-Status}' $package 2>$null
        if ($LASTEXITCODE -notin 0, 1) {
            throw "Could not check the installed state of '$package'."
        }
        if ($status -eq 'installed') {
            Write-Host "Removing $package."
            Invoke-PackageCommand 'dpkg' @('--remove', $package)
        }
    }

    Write-Host "Installing OTP Harbor $version."
    Invoke-PackageCommand 'apt-get' @('--assume-yes', '--no-remove', 'install', $stagedPackage)

    $installed = Invoke-Checked 'dpkg-query' @('--show', '--showformat=${db:Status-Status} ${Version}', 'otp-harbor')
    if ($installed -cne "installed $version") {
        throw "The requested OTP Harbor version $version is not fully installed."
    }
    Invoke-Checked 'test' @('-x', '/usr/bin/otp-harbor')
    Write-Host "Installed OTP Harbor $version. Run otp-harbor to open it."
}
finally {
    Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
}
