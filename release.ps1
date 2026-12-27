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
    [Parameter(Mandatory)][switch]$WhatIf
)

$ErrorActionPreference = 'Stop'
if (-not $WhatIf) { throw 'Use -WhatIf for the local release preview.' }
$channelName = @{ MicrosoftStore = 'microsoft-store'; GitHub = 'github'; FDroid = 'project-fdroid' }[$Channel]

Push-Location -LiteralPath $PSScriptRoot
try {
    $preview = @'
import json
import subprocess
import sys

sys.path.insert(0, "build/scripts/release")
from release_plan import PLATFORMS, resolve_version

platform, channel, requested = sys.argv[1:]
if channel not in PLATFORMS[platform]["channels"]:
    raise SystemExit(f"{channel} is unavailable for {platform}.")
source = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
tags = subprocess.check_output(["git", "tag", "--list"], text=True).splitlines()
version = resolve_version(requested, "android" if platform == "android" else "desktop", tags)
print(json.dumps({
    "sourceCommit": source,
    "platform": platform,
    "channel": channel,
    "previewVersion": version,
    "versionBasis": "local tags only",
    "productionEligible": False,
}, indent=2))
'@
    & python -c $preview $Platform.ToLowerInvariant() $channelName $Version
    if ($LASTEXITCODE -ne 0) { throw 'Release preview failed.' }
}
finally { Pop-Location }
