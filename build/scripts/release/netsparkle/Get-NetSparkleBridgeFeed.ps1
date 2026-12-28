#requires -Version 7.0
param([Parameter(Mandatory)][string]$Directory, [switch]$Compare)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor') { throw 'Unexpected release repository.' }
$policy = & (Join-Path $PSScriptRoot 'Get-NetSparkleReleasePolicy.ps1')
$tag = $policy.bridgeTag
$release = & gh api "repos/$env:GITHUB_REPOSITORY/releases/tags/$tag" |
    ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or $release.tag_name -cne $tag -or
    $release.draft -ne $false -or $release.prerelease -ne $false -or $release.immutable -ne $true) {
    throw 'The verified immutable bridge release must be published before its original feed can be carried forward.'
}
$temp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "otp-bridge-feed-$([Guid]::NewGuid().ToString('N'))")
try {
    $names = @('appcast-v2.xml', 'appcast-v2.xml.signature', 'release-artifacts-v2.json', 'release-artifacts-v2.json.signature')
    foreach ($name in $names) {
        $asset = @($release.assets | Where-Object name -CEQ $name)
        if ($asset.Count -ne 1 -or $asset[0].digest -cnotmatch '^sha256:[0-9a-f]{64}$' -or
            $asset[0].size -le 0 -or $asset[0].size -gt 262144) {
            throw 'Invalid immutable bridge asset identity or size.'
        }
        & gh release download $tag --repo $env:GITHUB_REPOSITORY --pattern $name --dir $temp.FullName
        $file = Join-Path $temp.FullName $name
        if ($LASTEXITCODE -ne 0 -or "sha256:$((Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant())" -cne $asset[0].digest) {
            throw 'Bridge asset download failed integrity verification.'
        }
    }
    $feed = Join-Path $temp.FullName 'appcast-v2.xml'
    $manifest = Join-Path $temp.FullName 'release-artifacts-v2.json'
    & (Join-Path $PSScriptRoot '../../validation/Test-Ed25519Signature.ps1') -FilePath $feed -SignaturePath "$feed.signature" -PublicKey $policy.originalPublicKey
    & (Join-Path $PSScriptRoot '../../validation/Test-Ed25519Signature.ps1') -FilePath $manifest -SignaturePath "$manifest.signature" -PublicKey $policy.replacementPublicKey
    if ((Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).releaseVersion -cne $tag.Substring(1)) {
        throw 'The bridge manifest version differs from the reviewed bridge tag.'
    }
    & (Join-Path $PSScriptRoot 'Test-AvaloniaAppcast.ps1') -AppcastPath $feed -ManifestPath $manifest `
        -BaseDownloadUrl "https://github.com/$env:GITHUB_REPOSITORY/releases/download/$tag/" | Out-Null
    foreach ($name in $names[0..1]) {
        $source = Join-Path $temp.FullName $name
        $target = Join-Path $Directory $name
        if ($Compare) {
            if ((Get-FileHash -LiteralPath $source).Hash -cne (Get-FileHash -LiteralPath $target).Hash) {
                throw 'Candidate original feed differs from the immutable bridge feed.'
            }
        }
        else { Copy-Item -LiteralPath $source -Destination $target }
    }
}
finally { Remove-Item -LiteralPath $temp.FullName -Recurse -Force }
