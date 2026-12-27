#requires -Version 7.0
<#
.SYNOPSIS
Shows or refreshes the repository's platform-organized PowerShell script catalog.
#>
[CmdletBinding(DefaultParameterSetName = 'View')]
param(
    [Parameter(ParameterSetName = 'View')]
    [string]$Name = '*',

    [Parameter(ParameterSetName = 'View')]
    [string]$Platform = '*',

    [Parameter(Mandatory, ParameterSetName = 'Write')]
    [switch]$Write,

    [Parameter(Mandatory, ParameterSetName = 'Check')]
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$catalogPath = Join-Path $root 'docs/POWERSHELL_SCRIPTS.md'
$notes = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'powershell-script-notes.json') -Raw | ConvertFrom-Json -AsHashtable
$platforms = @('Android', 'Linux', 'Windows', 'Windows → Linux', 'Linux → Windows', 'macOS', 'iOS', 'Shared')

function Get-ScriptPlatform([string]$Path) {
    switch -Regex ($Path) {
        '^(?:platforms/|scripts/(?:dev|testing|release)/)android/|(?:^|/)[^/]*(?:Android|FDroid)[^/]*\.ps1$' { 'Android'; return }
        '^(?:platforms/|scripts/(?:dev|testing|release)/)linux/' { 'Linux'; return }
        '^(?:platforms/|scripts/(?:dev|testing|release)/)windows/|(?:^|/)[^/]*(?:Windows|MicrosoftStore|StoreReleaseArtifact|SignPath)[^/]*\.ps1$' { 'Windows'; return }
        '^(?:platforms/|scripts/(?:dev|testing|release)/)macos/' { 'macOS'; return }
        '^(?:platforms/|scripts/(?:dev|testing|release)/)ios/' { 'iOS'; return }
        default { 'Shared' }
    }
}

function Format-Code([string]$Value) {
    $value = $Value -replace '\r?\n\s*', ' ' -replace '\|', '\|'
    # A two-backtick span can contain a literal PowerShell continuation backtick.
    if ($value.Contains('`')) { return '`` ' + $value + ' ``' }
    return '`' + $value + '`'
}

function Get-ParameterInfo($Parameter) {
    $binding = @($Parameter.Attributes | Where-Object { $_ -is [Management.Automation.Language.AttributeAst] -and $_.TypeName.Name -eq 'Parameter' })
    $sets = @(
        foreach ($attribute in $binding) {
            $setArgument = $attribute.NamedArguments | Where-Object ArgumentName -eq 'ParameterSetName'
            $mandatory = $attribute.NamedArguments | Where-Object ArgumentName -eq 'Mandatory'
            [pscustomobject]@{
                Name = if ($setArgument) { $setArgument.Argument.Value } else { '__AllParameterSets' }
                Required = $null -ne $mandatory -and ($mandatory.ExpressionOmitted -or $mandatory.Argument.Extent.Text -eq '$true')
            }
        }
    )
    $type = @($Parameter.Attributes | Where-Object { $_ -is [Management.Automation.Language.TypeConstraintAst] } |
        ForEach-Object { $_.TypeName.FullName } | Select-Object -First 1)
    if ($type.Count -eq 0) { $type = @('object') }
    $name = $Parameter.Name.VariablePath.UserPath
    $default = if ($Parameter.DefaultValue) {
        $expression = $Parameter.DefaultValue.Extent.Text
        if ($name -match '(?:Token|Password|Secret|PrivateKey)$' -and
            $Parameter.DefaultValue -isnot [Management.Automation.Language.VariableExpressionAst] -and
            $expression -notin "''", '""') {
            'See source for the default expression'
        } else {
            Format-Code $expression
        }
    } elseif ($type[0] -eq 'switch') {
        Format-Code '$false'
    } else {
        'None declared'
    }
    $constraints = @(
        foreach ($attribute in $Parameter.Attributes) {
            if ($attribute -isnot [Management.Automation.Language.AttributeAst]) { continue }
            $values = @($attribute.PositionalArguments | ForEach-Object { Format-Code $_.Extent.Text }) -join ', '
            switch ($attribute.TypeName.Name) {
                'Alias' { "Aliases $values" }
                'ValidateSet' { "Allowed values $values" }
                'ValidateRange' { "Range $values" }
                'ValidatePattern' { "Pattern $values" }
            }
        }
    )

    [pscustomobject]@{ Name = $name; Type = $type[0]; Default = $default; Sets = $sets; Constraints = $constraints }
}

function Get-ScriptSyntax([string]$Invocation, $Arguments) {
    $setNames = @($Arguments | ForEach-Object Sets | Where-Object Name -ne '__AllParameterSets' |
        ForEach-Object Name | Sort-Object -Unique)
    if ($setNames.Count -eq 0) { $setNames = @('__AllParameterSets') }
    foreach ($set in $setNames) {
        $parts = @(
            foreach ($argument in $Arguments) {
                $matching = @($argument.Sets | Where-Object { $_.Name -in $set, '__AllParameterSets' })
                if ($argument.Sets.Count -gt 0 -and $matching.Count -eq 0) { continue }
                $part = '-' + $argument.Name
                if ($argument.Type -ne 'switch') { $part += " <$($argument.Type)>" }
                if ($matching.Required -contains $true) { $part } else { "[$part]" }
            }
        )
        ($Invocation, ($parts -join ' ') -join ' ').TrimEnd()
    }
}

if (Test-Path -LiteralPath (Join-Path $root '.git')) {
    [string[]]$paths = & git -C $root ls-files --deduplicate --cached --others --exclude-standard -- '*.ps1'
    if ($LASTEXITCODE -ne 0) { throw 'Git could not inventory the PowerShell scripts.' }
} else {
    [string[]]$paths = @(
        Get-ChildItem -LiteralPath $root -File -Filter '*.ps1'
        Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.ps1' -Recurse
        Get-ChildItem -LiteralPath (Join-Path $root 'platforms') -File -Filter '*.ps1' -Recurse
        Get-ChildItem -LiteralPath (Join-Path $root 'testing') -File -Filter '*.ps1' -Recurse
        Get-ChildItem -LiteralPath (Join-Path $root 'marketing/scripts') -File -Filter '*.ps1' -Recurse
    ) | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/') }
}
[Array]::Sort($paths, [StringComparer]::Ordinal)
if ($Write -or $Check) {
    foreach ($notePath in $notes.Keys) {
        if ($notePath -cnotin $paths) { throw "Catalog notes reference a missing script: $notePath." }
    }
}

$entries = @(
    foreach ($path in $paths) {
        if ($path -notlike $Name -and [IO.Path]::GetFileName($path) -notlike $Name) { continue }
        $note = $notes[$path]
        $target = if ($note.platform) { $note.platform } else { Get-ScriptPlatform $path }
        if ($target -notin $platforms) { throw "Unknown platform for $path." }
        if ($target -notlike $Platform) { continue }
        $tokens = $null
        $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $root $path), [ref]$tokens, [ref]$errors)
        if ($errors.Count -gt 0) { throw "PowerShell parse error in $path at line $($errors[0].Extent.StartLineNumber)." }
        $helpInfo = $ast.GetHelpContent()
        $purpose = $note.purpose
        if (-not $purpose) { $purpose = $helpInfo.Synopsis }
        if (-not $purpose) {
            # Some existing help blocks follow a #requires directive or have a
            # description PowerShell's comment-help parser does not accept.
            foreach ($token in $tokens) {
                if ($token.Kind -notin 'Comment', 'NewLine') { break }
                if ($token.Text -match '(?ims)^\s*\.SYNOPSIS\s*\r?\n(.*?)(?=\r?\n\s*(?:\.[A-Z]+\b|#>))') {
                    $purpose = $Matches[1]
                    break
                }
            }
        }
        if (-not $purpose) { throw "Add a .SYNOPSIS or catalog purpose for $path." }
        [pscustomobject]@{
            Path = $path; Platform = $target; Purpose = ($purpose -replace '\s+', ' ').Trim()
            Note = $note; Help = $helpInfo; Version = $ast.ScriptRequirements.RequiredPSVersion
            Parameters = @($ast.ParamBlock.Parameters | ForEach-Object { if ($_){ Get-ParameterInfo $_ } })
        }
    }
)

$includeWsl = $Name -eq '*' -and 'WSL' -like $Platform
if ($entries.Count -eq 0 -and -not $includeWsl) { throw "No PowerShell scripts match name '$Name' and platform '$Platform'." }

$markdown = @(
    '# PowerShell script catalog'
    ''
    "Generated by [Get-PowerShellScriptCatalog.ps1](../build/scripts/Get-PowerShellScriptCatalog.ps1). $($entries.Count) matching PowerShell scripts."
    ''
    'Paths are relative to the repository root. CI and release helpers can require an artifact working directory, environment variables, or workflow authorization. See the linked source and release runbook before running them locally.'
    'Examples show one invocation per script. Use the named test device, input file, or workflow artifact from your setup when an example depends on one.'
    'Syntax uses square brackets for optional arguments and angle brackets for values to replace. Enable a switch with its name and override a true switch default with `-Switch:$false`.'
    'Defaults come from parameter declarations. `None declared` means the script may require, discover or compute a value. Environment expressions are shown as source code and are never evaluated.'
    ''
    if ($Platform -eq '*') {
        '## Platforms'
        ''
        foreach ($category in $platforms) {
            $count = @($entries | Where-Object Platform -eq $category).Count
            $anchor = $category.ToLowerInvariant().Replace(' → ', '--')
            if ($count) { "- [$category](#$anchor) ($count)" } else { "- $category ($count)" }
        }
        if ($includeWsl) { '- [WSL launch commands](#wsl)' }
        ''
    }
    if ($includeWsl) {
        '## WSL'
        ''
        'Run these commands in the Ubuntu WSL terminal. See the [WSL guide](../build/README.md#wsl) to build and install the local Flatpak.'
        ''
        'Launch the installed local-validation Flatpak from any directory.'
        ''
        '```bash'
        'flatpak run --branch=local-validation io.github.legends.otp-harbor'
        '```'
        ''
        'The Windows checkout at `E:\Repos\OTP-Harbor` is available at `/mnt/e/Repos/OTP-Harbor` when WSL mounts the drive. If the drive needs a manual mount, run the following in WSL.'
        ''
        '```bash'
        'sudo mkdir -p /mnt/e && sudo mount -t drvfs E: /mnt/e'
        '```'
        ''
        'Enter the mounted repository and run the current source.'
        ''
        '```bash'
        'cd /mnt/e/Repos/OTP-Harbor && bash platforms/linux/testing/run-avalonia-wsl.sh'
        '```'
        ''
        'From the same directory, run the current source at 100% scale using the local NuGet feed.'
        ''
        '```bash'
        'AVALONIA_GLOBAL_SCALE_FACTOR=1 bash platforms/linux/testing/run-avalonia-wsl.sh --offline'
        '```'
        ''
    }
    foreach ($category in $platforms) {
        $group = @($entries | Where-Object Platform -eq $category)
        if ($group.Count -eq 0) { continue }
        "## $category"
        ''
        foreach ($entry in $group) {
            "### $([IO.Path]::GetFileName($entry.Path))"
            ''
            "[$($entry.Path)](../$($entry.Path))"
            ''
            $entry.Purpose
            ''
            if ($entry.Version) { "Requires PowerShell $($entry.Version) or later."; '' }
            if ($entry.Note.notes) { $entry.Note.notes; '' }
            $invocation = './' + $entry.Path
            if ($entry.Note.helper) { $invocation = '. ' + $invocation }
            '```powershell'
            Get-ScriptSyntax $invocation $entry.Parameters
            '```'
            ''
            if ($entry.Parameters.Count -gt 0) {
                '| Parameter | Type | Required | Default | Values or notes |'
                '| --- | --- | --- | --- | --- |'
                foreach ($argument in $entry.Parameters) {
                    $mandatory = @($argument.Sets | Where-Object Required)
                    $required = if ($mandatory.Name -contains '__AllParameterSets') { 'Yes' }
                        elseif ($mandatory.Count) { 'In ' + ($mandatory.Name -join ', ') } else { 'No' }
                    $details = @($argument.Constraints)
                    $parameterNote = if ($entry.Note.parameters) { $entry.Note.parameters[$argument.Name] }
                    if ($parameterNote) { $details += $parameterNote }
                    elseif ($entry.Help.Parameters -and $entry.Help.Parameters[$argument.Name]) {
                        $details += ($entry.Help.Parameters[$argument.Name] -replace '\s+', ' ').Trim()
                    }
                    '| {0} | {1} | {2} | {3} | {4} |' -f (Format-Code ('-' + $argument.Name)), (Format-Code $argument.Type),
                        $required, $argument.Default, (($details -join ' · ') -replace '(?<!\\)\|', '\|')
                }
                ''
            }
            '**Example**'
            ''
            if ($entry.Note.exampleNote) { $entry.Note.exampleNote; '' }
            $example = $entry.Note.example
            if (-not $example) {
                if ($entry.Parameters.Sets.Required -contains $true) {
                    throw "Add a catalog example for $($entry.Path) with the required parameters."
                }
                $example = $invocation
            }
            '```powershell'
            $example
            '```'
            ''
        }
    }
) -join "`n"

if ($Write -or $Check) {
    $current = if (Test-Path -LiteralPath $catalogPath) {
        [IO.File]::ReadAllText($catalogPath).Replace("`r`n", "`n")
    } else { '' }
    $toc = [regex]::Match($current, '(?s)\A<!-- TOC-START[^\n]*-->\n.*?\n<!-- TOC-END[^\n]*-->\n\n').Value
    $markdown = $toc + $markdown
}

if ($Write) {
    [IO.File]::WriteAllText($catalogPath, $markdown)
    Write-Output "Updated docs/POWERSHELL_SCRIPTS.md ($($entries.Count) scripts)."
} elseif ($Check) {
    if ($current -cne $markdown) {
        throw 'PowerShell catalog is stale. Run ./build/scripts/Get-PowerShellScriptCatalog.ps1 -Write.'
    }
    Write-Output "PowerShell catalog is current ($($entries.Count) scripts)."
} else {
    $markdown
}
