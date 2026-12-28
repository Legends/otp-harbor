Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:DevelopmentSnapshotRoot = Join-Path $env:LOCALAPPDATA 'OTP-Harbor\DevelopmentAccountSnapshots'
$script:VaultFileName = 'master.vault'
$script:EnvelopeFileName = 'authorization-envelope.bin'

function Assert-WindowsDevelopmentHost {
    if (-not $IsWindows) { throw 'These development snapshot scripts require Windows.' }
}

function Protect-DevelopmentSnapshotDirectory {
    param([Parameter(Mandatory)][string]$Path)

    New-Item -ItemType Directory -Path $Path -Force | Out-Null
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    & icacls.exe $Path '/inheritance:r' "/grant:r" "${identity}:(OI)(CI)F" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not restrict snapshot directory '$Path' to the current user." }
}

function Get-Sha256 {
    param([Parameter(Mandatory)][string]$Path)
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function New-EncryptedSnapshot {
    param(
        [Parameter(Mandatory)][string]$VaultPath,
        [Parameter(Mandatory)][string]$EnvelopePath,
        [Parameter(Mandatory)][ValidateSet('desktop-source', 'desktop-recovery', 'android-recovery')][string]$Kind,
        [switch]$SetAsDesktopSource
    )

    foreach ($path in @($VaultPath, $EnvelopePath)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Required encrypted state file was not found: $path"
        }
    }

    Protect-DevelopmentSnapshotDirectory -Path $script:DevelopmentSnapshotRoot
    $snapshotName = '{0}-{1}-{2}' -f (Get-Date -Format 'yyyyMMdd-HHmmssfff'), $Kind, ([guid]::NewGuid().ToString('N'))
    $snapshotPath = Join-Path $script:DevelopmentSnapshotRoot $snapshotName
    Protect-DevelopmentSnapshotDirectory -Path $snapshotPath

    $sourceVaultHashBefore = Get-Sha256 -Path $VaultPath
    $sourceEnvelopeHashBefore = Get-Sha256 -Path $EnvelopePath
    $snapshotVaultPath = Join-Path $snapshotPath $script:VaultFileName
    $snapshotEnvelopePath = Join-Path $snapshotPath $script:EnvelopeFileName
    Copy-Item -LiteralPath $VaultPath -Destination $snapshotVaultPath
    Copy-Item -LiteralPath $EnvelopePath -Destination $snapshotEnvelopePath

    $sourceVaultHashAfter = Get-Sha256 -Path $VaultPath
    $sourceEnvelopeHashAfter = Get-Sha256 -Path $EnvelopePath
    if ($sourceVaultHashBefore -ne $sourceVaultHashAfter -or
        $sourceEnvelopeHashBefore -ne $sourceEnvelopeHashAfter -or
        $sourceVaultHashAfter -ne (Get-Sha256 -Path $snapshotVaultPath) -or
        $sourceEnvelopeHashAfter -ne (Get-Sha256 -Path $snapshotEnvelopePath)) {
        throw 'Encrypted application state changed while it was being snapshotted. No snapshot will be used.'
    }

    $manifest = [ordered]@{
        schemaVersion = 1
        kind = $Kind
        createdUtc = [DateTimeOffset]::UtcNow.ToString('O')
        vault = [ordered]@{ file = $script:VaultFileName; sha256 = $sourceVaultHashAfter }
        authorizationEnvelope = [ordered]@{ file = $script:EnvelopeFileName; sha256 = $sourceEnvelopeHashAfter }
    }
    $manifestPath = Join-Path $snapshotPath 'manifest.json'
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM

    if ($SetAsDesktopSource) {
        $pointerPath = Join-Path $script:DevelopmentSnapshotRoot 'latest-desktop-source.txt'
        [IO.File]::WriteAllText($pointerPath, $snapshotPath, [Text.UTF8Encoding]::new($false))
    }

    return $snapshotPath
}

function Get-ValidatedSnapshot {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) {
        $pointerPath = Join-Path $script:DevelopmentSnapshotRoot 'latest-desktop-source.txt'
        if (-not (Test-Path -LiteralPath $pointerPath -PathType Leaf)) {
            throw 'No desktop source snapshot exists. Run Clear-DesktopDevelopmentAccounts.ps1 first.'
        }
        $Path = ([IO.File]::ReadAllText($pointerPath)).Trim()
    }

    $resolved = (Resolve-Path -LiteralPath $Path -ErrorAction Stop).Path
    $manifestPath = Join-Path $resolved 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'Snapshot manifest is missing.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.kind -ne 'desktop-source') {
        throw 'Only a validated desktop-source snapshot can fill development apps.'
    }

    $vaultPath = Join-Path $resolved ([string]$manifest.vault.file)
    $envelopePath = Join-Path $resolved ([string]$manifest.authorizationEnvelope.file)
    if ((Get-Sha256 -Path $vaultPath) -ne [string]$manifest.vault.sha256 -or
        (Get-Sha256 -Path $envelopePath) -ne [string]$manifest.authorizationEnvelope.sha256) {
        throw 'Snapshot hash validation failed.'
    }

    [pscustomobject]@{
        Path = $resolved
        VaultPath = $vaultPath
        EnvelopePath = $envelopePath
        VaultHash = [string]$manifest.vault.sha256
        EnvelopeHash = [string]$manifest.authorizationEnvelope.sha256
    }
}

Assert-WindowsDevelopmentHost
