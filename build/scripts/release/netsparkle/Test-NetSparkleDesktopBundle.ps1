#requires -Version 7.0
param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$ReleaseTag, [switch]$PrepareBridge)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor' -or $ReleaseTag -cnotmatch '^v\d+\.\d+\.\d+$') {
    throw 'Invalid stable desktop bundle identity.'
}
$policy = & (Join-Path $PSScriptRoot 'Get-NetSparkleReleasePolicy.ps1')
$version = $ReleaseTag.Substring(1)
if (($PrepareBridge -and $ReleaseTag -cne $policy.bridgeTag) -or
    (-not $PrepareBridge -and [version]$version -le [version]$policy.bridgeTag.Substring(1))) {
    throw 'Desktop bundle is inconsistent with the reviewed bridge release.'
}
$manifest = Join-Path $Directory 'release-artifacts-v2.json'
$packageName = "OTP-Harbor-linux-x64-$version.tar.gz"
$package = Join-Path $Directory $packageName
& python3 (Join-Path $PSScriptRoot '../Test-PortableUpdateSettings.py') $package $policy.replacementPublicKey
if ($LASTEXITCODE -ne 0) { throw 'Portable update trust verification failed.' }
& (Join-Path $PSScriptRoot '../../validation/Test-Ed25519Signature.ps1') -FilePath $manifest -SignaturePath "$manifest.signature" -PublicKey $policy.replacementPublicKey

function Test-FeedAndPayload([string]$Name, [string]$Key) {
    $feed = Join-Path $Directory $Name
    $base = "https://github.com/$env:GITHUB_REPOSITORY/releases/download/$ReleaseTag/"
    & (Join-Path $PSScriptRoot '../../validation/Test-Ed25519Signature.ps1') -FilePath $feed -SignaturePath "$feed.signature" -PublicKey $Key
    & (Join-Path $PSScriptRoot 'Test-AvaloniaAppcast.ps1') -AppcastPath $feed -ManifestPath $manifest -BaseDownloadUrl $base
    [xml]$xml = Get-Content -LiteralPath $feed -Raw
    $offer = @($xml.SelectNodes('/rss/channel/item/enclosure') | Where-Object { $_.url -ceq "$base$packageName" })
    if ($offer.Count -ne 1) { throw 'Expected one portable enclosure for the signed payload.' }
    $signature = $offer[0].GetAttribute('edSignature', 'http://www.andymatuschak.org/xml-namespaces/sparkle')
    & (Join-Path $PSScriptRoot '../../validation/Test-Ed25519Signature.ps1') -FilePath $package -SignatureText $signature -PublicKey $Key
}

Test-FeedAndPayload 'appcast-v3.xml' $policy.replacementPublicKey
if ($PrepareBridge) { Test-FeedAndPayload 'appcast-v2.xml' $policy.originalPublicKey }
else { & (Join-Path $PSScriptRoot 'Get-NetSparkleBridgeFeed.ps1') -Directory $Directory -Compare }
