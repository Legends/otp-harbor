#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('original', 'replacement')][string]$Identity)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor' -or
    $env:GITHUB_REF -cne 'refs/heads/master' -or
    $env:GITHUB_EVENT_NAME -cne 'workflow_dispatch' -or -not $IsLinux) {
    throw 'Signing custody rehearsal requires trusted master on the Linux runner.'
}
$root = Join-Path $PSScriptRoot '../../../..'
$policy = Get-Content (Join-Path $root 'docs/release/netsparkle-transition.json') -Raw | ConvertFrom-Json
$settings = Get-Content (Join-Path $root 'src/ui/OtpHarbor.UI.Avalonia.Desktop/appsettings.json') -Raw | ConvertFrom-Json
if ($policy.schemaVersion -ne 1 -or $policy.state -cne 'bridge' -or
    $policy.originalPublicKey -cne $settings.AutoUpdate.PublicKey -or
    $policy.originalPublicKey -ceq $policy.replacementPublicKey) {
    throw 'Unexpected signing transition policy or embedded trust identity.'
}
foreach ($pin in @($policy.originalPublicKey, $policy.replacementPublicKey)) {
    if ([Convert]::FromBase64String($pin).Length -ne 32) { throw 'Invalid Ed25519 public key pin.' }
}
$expected = if ($Identity -eq 'original') { $policy.originalPublicKey } else { $policy.replacementPublicKey }
$other = if ($Identity -eq 'original') { $policy.replacementPublicKey } else { $policy.originalPublicKey }
$private = $env:OTP_CUSTODY_PRIVATE_KEY
$public = $env:OTP_CUSTODY_PUBLIC_KEY
# Prevent child processes from inheriting the secret environment variables.
Remove-Item Env:OTP_CUSTODY_PRIVATE_KEY, Env:OTP_CUSTODY_PUBLIC_KEY -ErrorAction SilentlyContinue
if ([string]::IsNullOrWhiteSpace($private) -or [string]::IsNullOrWhiteSpace($public) -or
    $public.Trim() -cne $expected) {
    throw 'Missing credentials or signing public key does not match the reviewed pin.'
}
if ([string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) { throw 'Runner temporary directory is unavailable.' }
$directory = Join-Path $env:RUNNER_TEMP ('otp-custody-' + [Guid]::NewGuid().ToString('N'))
$privatePath = Join-Path $directory 'NetSparkle_Ed25519.priv'
$publicPath = Join-Path $directory 'NetSparkle_Ed25519.pub'
$challengePath = Join-Path $directory 'non-release-challenge.txt'
$verificationKeyPath = Join-Path $directory 'verification-key.der'
$signaturePath = Join-Path $directory 'challenge-signature.bin'

function Test-ChallengeSignature([string]$PublicKey) {
    # RFC 8410 SubjectPublicKeyInfo header for a 32-byte Ed25519 public key.
    $header = [Convert]::FromHexString('302A300506032B6570032100')
    $keyBytes = [Convert]::FromBase64String($PublicKey)
    [IO.File]::WriteAllBytes($verificationKeyPath, [byte[]]($header + $keyBytes))

    # OpenSSL gives meaningful verification status. NetSparkle CLI 2.9.0 can
    # exit zero even when it reports an invalid signature.
    $PSNativeCommandUseErrorActionPreference = $false
    $output = @(& openssl pkeyutl -verify -pubin -keyform DER -inkey $verificationKeyPath `
        -rawin -in $challengePath -sigfile $signaturePath 2>&1 | ForEach-Object { "$_".Trim() })
    $status = $LASTEXITCODE
    if ($status -eq 0 -and 'Signature Verified Successfully' -cin $output) { return $true }
    if ($status -eq 1 -and 'Signature Verification Failure' -cin $output) { return $false }
    throw 'OpenSSL did not return a definitive Ed25519 verification result.'
}

try {
    New-Item -ItemType Directory -Path $directory | Out-Null
    & chmod 700 $directory
    if ($LASTEXITCODE -ne 0) { throw 'Could not restrict signing directory.' }
    [IO.File]::WriteAllText($publicPath, $expected, [Text.Encoding]::ASCII)
    [IO.File]::WriteAllText($privatePath, $private.Trim(), [Text.Encoding]::ASCII)
    $private = $null
    & chmod 600 $privatePath
    if ($LASTEXITCODE -ne 0) { throw 'Could not restrict signing file.' }
    $nonce = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $challenge = "OTP Harbor NetSparkle custody rehearsal - NOT A RELEASE`n$Identity`n$nonce"
    [IO.File]::WriteAllText($challengePath, $challenge, [Text.Encoding]::ASCII)
    # Capture signer output; never print key material, signature, or raw CLI diagnostics.
    $output = & netsparkle-generate-appcast --generate-signature $challengePath --key-path $directory 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Challenge signing failed.' }
    $matches = @($output | Select-String -Pattern '^Signature:\s*(?<value>.+)$')
    if ($matches.Count -ne 1) { throw 'Challenge signer did not return one signature.' }
    $signature = [Convert]::FromBase64String($matches[0].Matches[0].Groups['value'].Value.Trim())
    if ($signature.Length -ne 64) { throw 'Invalid challenge signature.' }
    Remove-Item -LiteralPath $privatePath -Force
    [IO.File]::WriteAllBytes($signaturePath, $signature)
    # Public-only verification proves the configured private key corresponds to the reviewed pin.
    if (-not (Test-ChallengeSignature $expected)) { throw 'Challenge failed verification against its pinned public key.' }
    if (Test-ChallengeSignature $other) { throw 'Cross-key verification unexpectedly succeeded.' }
    [IO.File]::WriteAllText($challengePath, "$challenge`nmodified", [Text.Encoding]::ASCII)
    if (Test-ChallengeSignature $expected) { throw 'Modified challenge verification unexpectedly succeeded.' }
    Write-Output "Verified $Identity signing identity; wrong-key and tampered-challenge checks rejected."
}
finally {
    $private = $null
    if (Test-Path -LiteralPath $directory) { Remove-Item -LiteralPath $directory -Recurse -Force }
}

# The Actions PowerShell wrapper otherwise inherits the expected negative OpenSSL status.
exit 0
