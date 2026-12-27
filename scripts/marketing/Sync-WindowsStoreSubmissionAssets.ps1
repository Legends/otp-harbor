<#
.SYNOPSIS
Synchronizes the localized Windows Store campaign into the local submission tree.

.DESCRIPTION
Copies the deterministic localized campaign generated under artifacts/marketing into
platforms/windows/distribution/microsoft-store/screenshots. Each locale's campaign directory retains only the current
campaign PNGs. Every source and copied file is hash-verified.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$sourceRoot = (Resolve-Path -LiteralPath (Join-Path $repositoryRoot 'artifacts/marketing/store/windows/promotional')).Path
$destinationRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot 'platforms/windows/distribution/microsoft-store/screenshots'))
$cultures = @('en-US', 'de-DE', 'fr-FR', 'es-ES', 'zh-CN')
$manifest = Get-Content -Raw -LiteralPath (Join-Path $repositoryRoot 'artifacts/marketing/manifest.json') | ConvertFrom-Json
$hashes = @{}
$manifest.generated | Where-Object kind -eq 'localized-windows-store-campaign' | ForEach-Object {
    $hashes[$_.path] = $_.sha256
}
$plan = foreach ($culture in $cultures) {
    $items = @($manifest.storeCampaignOrder.$culture)
    if ($items.Count -ne 8) { throw "Incomplete Store campaign for $culture." }
    for ($index = 0; $index -lt $items.Count; $index++) {
        $relative = $items[$index].path
        $file = [IO.Path]::GetFileName($relative)
        $prefix = ($index + 1).ToString('D2')
        if ($file -cnotmatch "^$prefix-[a-z-]+\.png$" -or $relative -cne "store/windows/promotional/$culture/$file") {
            throw "Unexpected Store campaign order or path for $culture."
        }
        $source = Join-Path $sourceRoot "$culture/$file"
        $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        if ($hash -ine $hashes[$relative]) { throw "Store campaign source hash mismatch: $relative" }
        [pscustomobject]@{ Culture = $culture; Name = $file; Source = $source; Hash = $hash }
    }
}

[IO.Directory]::CreateDirectory($destinationRoot) | Out-Null
$expectedDestinations = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

foreach ($culture in $cultures) {
    $destinationDirectory = [IO.Path]::GetFullPath((Join-Path $destinationRoot "$culture/marketing"))
    if (-not $destinationDirectory.StartsWith(
        $destinationRoot + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) {
        throw "Store screenshot destination escaped its root: $destinationDirectory"
    }
    [IO.Directory]::CreateDirectory($destinationDirectory) | Out-Null

    foreach ($entry in $plan | Where-Object Culture -eq $culture) {
        $destination = Join-Path $destinationDirectory $entry.Name
        Copy-Item -LiteralPath $entry.Source -Destination $destination -Force
        if ($entry.Hash -cne (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash) {
            throw "Store campaign hash mismatch after copy: $destination"
        }
        [void]$expectedDestinations.Add([IO.Path]::GetFullPath($destination))
    }
    foreach ($existing in Get-ChildItem -LiteralPath $destinationDirectory -File -Filter '*.png') {
        if (-not $expectedDestinations.Contains([IO.Path]::GetFullPath($existing.FullName))) {
            Remove-Item -LiteralPath $existing.FullName -Force
        }
    }
}

Write-Output "Synchronized $($plan.Count) localized Store campaign images."
