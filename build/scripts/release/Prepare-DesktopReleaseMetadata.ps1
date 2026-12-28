#requires -Version 7.0
param([Parameter(Mandatory)][string]$ReleaseTag, [Parameter(Mandatory)][string]$SourceCommit, [switch]$ValidateOnly, [switch]$PrepareBridge)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '../validation/Test-ReleaseSource.ps1') -ReleaseTag $ReleaseTag -SourceCommit $SourceCommit
$tag = "$ReleaseTag"
$releaseVersion = $tag.Substring(1)
"release_version=$releaseVersion" >> $env:GITHUB_OUTPUT
"prerelease=false" >> $env:GITHUB_OUTPUT

$artifactPaths = @(Get-ChildItem release-assets -File | Where-Object {
  $_.Name -match '^(OTP-Harbor-linux-x64-.+\.tar\.gz|otp-harbor_.+_amd64\.deb)$'
} | Select-Object -ExpandProperty FullName)
if ($artifactPaths.Count -ne 2) {
  throw "The stable desktop GitHub release must contain exactly the two Linux artifacts."
}

./build/scripts/release/New-ReleaseArtifactManifest.ps1 `
  -ReleaseVersion $releaseVersion `
  -SourceCommit "$SourceCommit" `
  -ArtifactPath $artifactPaths `
    -OutputPath release-assets/release-artifacts-v2.json `
    -ReleaseProfile $(if ($ValidateOnly) { 'unsigned-platform-preview' } else { 'signed' })
./build/scripts/validation/Test-ReleaseArtifactManifest.ps1 `
  -ManifestPath release-assets/release-artifacts-v2.json `
  -ArtifactDirectory release-assets

if ($ValidateOnly) { return }
if ($env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor' -or $env:GITHUB_REF -cne 'refs/heads/master' -or -not $IsLinux) {
    throw 'Desktop signing requires trusted master on the Linux runner.'
}
$policy = & (Join-Path $PSScriptRoot 'netsparkle/Get-NetSparkleReleasePolicy.ps1')
if (($PrepareBridge -and $ReleaseTag -cne $policy.bridgeTag) -or
    (-not $PrepareBridge -and [version]$releaseVersion -le [version]$policy.bridgeTag.Substring(1))) {
    throw 'Desktop signing requires the reviewed bridge or a later stable release.'
}

function Write-SignedFeed([string]$Public, [string]$Private, [string]$Pin, [string]$FeedName) {
    if ($null -eq $Public -or $Public.Trim() -cne $Pin -or [string]::IsNullOrWhiteSpace($Private)) {
        throw 'Missing desktop signing credentials or incorrect public pin.'
    }
    $folder = New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP "otp-signing-$([Guid]::NewGuid().ToString('N'))")
    try {
        & chmod 700 $folder.FullName
        if ($LASTEXITCODE -ne 0) { throw 'Cannot restrict the signing directory.' }
        $publicPath = Join-Path $folder.FullName 'NetSparkle_Ed25519.pub'
        $privatePath = Join-Path $folder.FullName 'NetSparkle_Ed25519.priv'
        [IO.File]::WriteAllText($publicPath, $Pin, [Text.Encoding]::ASCII)
        [IO.File]::WriteAllText($privatePath, $Private.Trim(), [Text.Encoding]::ASCII)
        & chmod 600 $privatePath
        if ($LASTEXITCODE -ne 0) { throw 'Cannot restrict the signing file.' }
        & (Join-Path $PSScriptRoot 'netsparkle/Generate-AvaloniaAppcast.ps1') `
            -ManifestPath release-assets/release-artifacts-v2.json -ArtifactDirectory release-assets `
            -BaseDownloadUrl "https://github.com/$env:GITHUB_REPOSITORY/releases/download/$ReleaseTag/" `
            -PrivateKeyPath $privatePath -PublicKeyPath $publicPath -ExpectedPublicKey $Pin `
            -OutputDirectory $folder.FullName | Out-Null
        Copy-Item -LiteralPath (Join-Path $folder.FullName 'appcast-v2.xml') -Destination "release-assets/$FeedName"
        Copy-Item -LiteralPath (Join-Path $folder.FullName 'appcast-v2.xml.signature') -Destination "release-assets/$FeedName.signature"
    }
    finally { Remove-Item -LiteralPath $folder.FullName -Recurse -Force }
}

$originalPublic = $env:NETSPARKLE_PUBLIC_KEY
$originalPrivate = $env:NETSPARKLE_PRIVATE_KEY
$nextPublic = $env:NETSPARKLE_NEXT_PUBLIC_KEY
$nextPrivate = $env:NETSPARKLE_NEXT_PRIVATE_KEY
Remove-Item Env:NETSPARKLE_PUBLIC_KEY, Env:NETSPARKLE_PRIVATE_KEY, Env:NETSPARKLE_NEXT_PUBLIC_KEY, Env:NETSPARKLE_NEXT_PRIVATE_KEY -ErrorAction SilentlyContinue
try {
    if ($PrepareBridge) { Write-SignedFeed $originalPublic $originalPrivate $policy.originalPublicKey 'appcast-v2.xml' }
    else { & (Join-Path $PSScriptRoot 'netsparkle/Get-NetSparkleBridgeFeed.ps1') -Directory release-assets }
    Write-SignedFeed $nextPublic $nextPrivate $policy.replacementPublicKey 'appcast-v3.xml'
}
finally {
    $originalPrivate = $null
    $nextPrivate = $null
}
& (Join-Path $PSScriptRoot 'netsparkle/Test-NetSparkleDesktopBundle.ps1') -Directory release-assets -ReleaseTag $ReleaseTag -PrepareBridge:$PrepareBridge
