#requires -Version 7.0
<#
.SYNOPSIS
Previews the selected release channel and next version from the local Git tags.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Linux', 'Android')][string]$Platform,
    [Parameter(Mandatory)][ValidateSet('MicrosoftStore', 'GitHub', 'FDroid')][string]$Channel,
    [ValidatePattern('^(auto|(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*))$')][string]$Version = 'auto',
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$global:LASTEXITCODE = 0
. (Join-Path $PSScriptRoot 'build/scripts/common/LocalBuild.Common.ps1')
trap { exit (Write-OtpHarborLocalCommandFailure $_ $LASTEXITCODE) }

if (-not $WhatIf) { throw 'Use -WhatIf for the local release preview.' }
$channelName = @{ MicrosoftStore = 'microsoft-store'; GitHub = 'github'; FDroid = 'project-fdroid' }[$Channel]
$pythonNames = if ($IsWindows) { 'python', 'python3' } else { 'python3', 'python' }
$python = Get-Command -Name $pythonNames -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $python) { throw 'Install Python 3 and add it to PATH to preview a release.' }

Push-Location -LiteralPath $PSScriptRoot
try {
    & $python.Source -I -B ./build/scripts/release/local_release_preview.py `
        $Platform.ToLowerInvariant() $channelName $Version.ToLowerInvariant()
    if ($LASTEXITCODE -ne 0) { throw 'Release preview failed.' }
}
finally { Pop-Location }
