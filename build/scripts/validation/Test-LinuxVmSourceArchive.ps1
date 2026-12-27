<#
.SYNOPSIS
Verifies Linux VM source archives with a synthetic Git checkout and local tar.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../testing/scripts/common/Testing.Common.ps1')

$git = (Get-Command git -CommandType Application | Select-Object -First 1).Source
$tar = (Get-Command tar -CommandType Application | Select-Object -First 1).Source
$temporaryParent = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd(
    [IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
$fixture = Join-Path $temporaryParent ('otp-vm-archive-' + [guid]::NewGuid().ToString('N'))
$repository = Join-Path $fixture 'source checkout'
$extracted = Join-Path $fixture 'extracted archive'
$archive = Join-Path $fixture 'source.tar.gz'
$unicodeName = "draft $([char]0x00E9).txt"

try {
    foreach ($directory in @($repository, $extracted)) {
        [IO.Directory]::CreateDirectory($directory) | Out-Null
    }
    & $git -C $repository init --quiet
    if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the synthetic VM source repository.' }

    $files = @{
        '.gitignore' = 'ignored-local.txt'
        'tracked.txt' = 'original content'
        'deleted.txt' = 'old tracked content'
        'ignored-local.txt' = 'synthetic ignored data'
        'project/bin/compiled.txt' = 'synthetic compiled output'
        'platforms/linux/packaging/flatpak/.flatpak-builder/cache.txt' = 'synthetic cache'
        '.codex/work.txt' = 'synthetic local work'
        $unicodeName = 'unfinished notes'
    }
    foreach ($relative in $files.Keys) {
        $file = Join-Path $repository $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file)) | Out-Null
        [IO.File]::WriteAllText($file, $files[$relative])
    }
    & $git -C $repository add -f -- .gitignore tracked.txt deleted.txt project/bin/compiled.txt
    if ($LASTEXITCODE -ne 0) { throw 'Could not stage synthetic source and build files.' }
    [IO.File]::WriteAllText((Join-Path $repository 'tracked.txt'), 'working-tree edit')
    Remove-Item -LiteralPath (Join-Path $repository 'deleted.txt')

    New-OtpHarborVmSourceArchive -RepositoryRoot $repository -ArchivePath $archive `
        -GitExecutable $git -TarExecutable $tar
    & $tar -xzf $archive -C $extracted
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract the synthetic VM source archive.' }

    if ([IO.File]::ReadAllText((Join-Path $extracted 'tracked.txt')) -cne 'working-tree edit' -or
        [IO.File]::ReadAllText((Join-Path $extracted $unicodeName)) -cne 'unfinished notes') {
        throw 'The archive did not preserve the current working tree.'
    }
    foreach ($excluded in @('.git', '.codex', 'deleted.txt', 'ignored-local.txt', 'project/bin', 'platforms/linux/packaging/flatpak/.flatpak-builder')) {
        if (Test-Path -LiteralPath (Join-Path $extracted $excluded)) {
            throw "Unexpected source archive entry '$excluded'."
        }
    }
    Write-Output 'VM source archive preserved current tracked and untracked source and excluded local data and build outputs.'
}
finally {
    if (Test-Path -LiteralPath $fixture) {
        $item = Get-Item -LiteralPath $fixture -Force
        if ($item.FullName -cne $fixture -or $item.Parent.FullName -cne $temporaryParent -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to remove the unexpected fixture directory '$fixture'."
        }
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
