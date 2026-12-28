<#
.SYNOPSIS
Selects the newest published release that has a complete signed appcast.

.DESCRIPTION
Reads GitHub release JSON, ignores drafts and invalid tags, requires both appcast and appcast-signature assets, orders stable and RC versions consistently, and outputs the selected tag when one exists.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$ReleasesJsonPath,

    [ValidatePattern('^v\d+\.\d+\.\d+$')]
    [string]$BridgeTag
)

$ErrorActionPreference = "Stop"
$resolvedReleases = (Resolve-Path -LiteralPath $ReleasesJsonPath).Path
$releases = @(Get-Content -LiteralPath $resolvedReleases -Raw | ConvertFrom-Json)

$candidates = foreach ($release in $releases) {
    if ($release.draft -or
        [string]$release.tag_name -notmatch '^v(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?:-rc(?<rc>\d+))?$') {
        continue
    }

    $revision = if ($Matches.rc) { [int]$Matches.rc } else { 65535 }
    if ($revision -gt 65535 -or ($Matches.rc -and $revision -eq 0)) {
        continue
    }
    $assetNames = @($release.assets | Select-Object -ExpandProperty name)
    if ($assetNames -notcontains 'appcast-v2.xml' -or
        $assetNames -notcontains 'appcast-v2.xml.signature') {
        continue
    }

    [PSCustomObject]@{
        Tag = [string]$release.tag_name
        Version = [Version]::new(
            [int]$Matches.major,
            [int]$Matches.minor,
            [int]$Matches.patch,
            $revision)
    }
}

$selected = $candidates | Sort-Object Version -Descending | Select-Object -First 1
if ($null -ne $selected) {
    if ($BridgeTag) {
        $number = [version]$BridgeTag.Substring(1)
        $bridge = [version]::new($number.Major, $number.Minor, $number.Build, 65535)
        if ($selected.Version -ge $bridge) {
            if (-not ($candidates | Where-Object Tag -CEQ $BridgeTag)) {
                throw 'No original feed is available for the reviewed bridge tag.'
            }
            Write-Output $BridgeTag
            return
        }
    }
    Write-Output $selected.Tag
}
