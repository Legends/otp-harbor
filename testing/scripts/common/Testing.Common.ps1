. (Join-Path $PSScriptRoot '../../../build/scripts/common/Build.Common.ps1')

function Get-OtpHarborRepositoryRoot {
    [CmdletBinding()]
    param([string]$StartDirectory = $PSScriptRoot)

    $directory = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($StartDirectory))
    while ($null -ne $directory) {
        if ((Test-Path -LiteralPath (Join-Path $directory.FullName 'OtpHarbor.sln') -PathType Leaf) -and
            (Test-Path -LiteralPath (Join-Path $directory.FullName 'platforms') -PathType Container)) {
            return $directory.FullName
        }
        $directory = $directory.Parent
    }
    throw "Cannot find the OTP Harbor repository above '$StartDirectory'."
}

function Resolve-OtpHarborTestingPath {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RelativePath)

    if ($RelativePath.Replace('\', '/') -cmatch '^(Android|Windows|Linux|MacOS|iOS)(/|$)') {
        throw 'Testing-script references must use canonical lowercase platform folder names.'
    }
    $relative = $RelativePath.Replace('\', '/')
    $path = if ($relative -match '^(android|linux|windows)/(.+)$') {
        "platforms/$($Matches[1])/scripts/testing/$($Matches[2])"
    } else {
        "testing/$relative"
    }
    $path = Join-Path (Get-OtpHarborRepositoryRoot) $path
    return (Resolve-Path -LiteralPath $path -ErrorAction Stop).Path
}

function New-OtpHarborVmSourceArchive {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$ArchivePath,
        [Parameter(Mandatory)][string]$GitExecutable,
        [Parameter(Mandatory)][string]$TarExecutable
    )

    $root = (Get-Item -LiteralPath $RepositoryRoot -ErrorAction Stop).FullName
    $git = [Diagnostics.ProcessStartInfo]::new()
    $git.FileName = $GitExecutable
    $git.WorkingDirectory = $root
    $git.Arguments = 'ls-files --cached --others --exclude-standard --deduplicate -z'
    $git.UseShellExecute = $false
    $git.RedirectStandardOutput = $true
    $git.StandardOutputEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($git)
    try {
        $inventory = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw 'Git could not enumerate the VM source files.' }
    }
    finally { $process.Dispose() }

    $paths = [Collections.Generic.List[string]]::new()
    $checkedDirectories = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($relative in $inventory.Split([char]0, [StringSplitOptions]::RemoveEmptyEntries)) {
        if ($relative -match '(^|/)(\.git|\.vs|\.codex|\.flatpak-builder|bin|obj)(/|$)|^artifacts/') {
            continue
        }
        try {
            $item = Get-Item -LiteralPath (Join-Path $root $relative) -Force -ErrorAction Stop
        }
        catch [Management.Automation.ItemNotFoundException] {
            # A tracked file deleted from the working tree stays deleted in the VM copy.
            continue
        }
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "VM source archive requires regular files. Check '$relative'."
        }
        $directory = $item.Directory
        while ($null -ne $directory -and $directory.FullName -ne $root -and $checkedDirectories.Add($directory.FullName)) {
            if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "VM source archive cannot follow a linked directory for '$relative'."
            }
            $directory = $directory.Parent
        }
        $paths.Add('./' + $relative)
    }
    if ($paths.Count -eq 0) { throw 'Git did not find any working-tree files to package.' }

    $fileList = Join-Path ([IO.Path]::GetTempPath()) ('otp-vm-source-' + [guid]::NewGuid().ToString('N') + '.files')
    try {
        # Windows tar reads file-list names using a legacy encoding. Pass
        # non-ASCII names as native arguments to preserve their filenames.
        $literalPaths = @($paths | Where-Object { $_ -match '[^\x00-\x7f]' })
        $listedPaths = @($paths | Where-Object { $_ -notmatch '[^\x00-\x7f]' })
        $tarArguments = @('-czf', $ArchivePath, '--no-recursion', '-C', $root)
        if ($listedPaths.Count -gt 0) {
            [IO.File]::WriteAllText($fileList, ($listedPaths -join [char]0) + [char]0, [Text.UTF8Encoding]::new($false))
            $tarArguments += @('--null', '-T', $fileList)
        }
        & $TarExecutable @tarArguments @literalPaths
        if ($LASTEXITCODE -ne 0) { throw "Creating the repository synchronization archive failed with exit code $LASTEXITCODE." }
    }
    finally {
        if (Test-Path -LiteralPath $fileList) { Remove-Item -LiteralPath $fileList -Force }
    }
}
