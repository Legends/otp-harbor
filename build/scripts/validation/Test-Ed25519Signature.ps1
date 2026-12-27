#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$FilePath,
    [Parameter(Mandatory, ParameterSetName = 'File')][string]$SignaturePath,
    [Parameter(Mandatory, ParameterSetName = 'Text')][string]$SignatureText,
    [Parameter(Mandatory)][string]$PublicKey
)

$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $FilePath
if ($file -isnot [IO.FileInfo]) { throw 'Signature verification requires a file.' }
if ($PSCmdlet.ParameterSetName -eq 'File') {
    $signatureFile = Get-Item -LiteralPath $SignaturePath
    if ($signatureFile -isnot [IO.FileInfo] -or $signatureFile.Length -gt 256) {
        throw 'Invalid Ed25519 signature file.'
    }
    $SignatureText = [IO.File]::ReadAllText($signatureFile.FullName)
}
if ($SignatureText.Length -gt 256) { throw 'Invalid Ed25519 signature length.' }
try {
    $key = [Convert]::FromBase64String($PublicKey.Trim())
    $signature = [Convert]::FromBase64String($SignatureText.Trim())
}
catch [FormatException] {
    throw 'Invalid Ed25519 public key or signature encoding.'
}
if ($key.Length -ne 32 -or $signature.Length -ne 64) {
    throw 'Invalid Ed25519 public key or signature length.'
}

$directory = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "otp-ed25519-$([Guid]::NewGuid().ToString('N'))")
try {
    # RFC 8410 SubjectPublicKeyInfo prefix for a 32-byte Ed25519 public key.
    $header = [Convert]::FromHexString('302A300506032B6570032100')
    $keyPath = Join-Path $directory.FullName 'public-key.der'
    $rawSignaturePath = Join-Path $directory.FullName 'signature.bin'
    [IO.File]::WriteAllBytes($keyPath, [byte[]]($header + $key))
    [IO.File]::WriteAllBytes($rawSignaturePath, $signature)

    $PSNativeCommandUseErrorActionPreference = $false
    $verdict = @(& openssl pkeyutl -verify -pubin -keyform DER -inkey $keyPath -rawin `
        -in $file.FullName -sigfile $rawSignaturePath 2>&1 | ForEach-Object { "$_".Trim() })
    if ($LASTEXITCODE -ne 0 -or 'Signature Verified Successfully' -cnotin $verdict) {
        throw 'Ed25519 signature verification failed.'
    }
}
finally {
    Remove-Item -LiteralPath $directory.FullName -Recurse -Force
}
