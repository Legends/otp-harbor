#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repositoryRoot 'build/scripts/common/Build.Common.ps1')
$flatpakManifest = 'platforms/linux/packaging/flatpak/io.github.legends.otp-harbor.yml'
$flatpakRecipe = Get-Content -LiteralPath (Join-Path $repositoryRoot $flatpakManifest) -Raw
# Flatpak Builder runs these commands inside the cached package build.
foreach ($command in @('dotnet restore', 'dotnet publish')) {
    if ($flatpakRecipe -notmatch "(?m)^\s+$command src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj\s*$") {
        throw "The cached Flatpak build must run $command for the desktop project in its manifest."
    }
}
$entryPoints = @{
    'build.ps1' = 'Invoke-OtpHarborLocalBuild'
    'build/scripts/common/LocalBuild.Common.ps1' = 'Invoke-OtpHarborCachedBuild'
    'test.ps1' = 'Invoke-OtpHarborLocalBuild'
    'run.ps1' = './build.ps1'
    'package.ps1' = 'Invoke-OtpHarborCachedBuild'
    'Start-OTP-Harbor.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/android/scripts/release/New-AndroidRelease.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/windows/distribution/microsoft-store/scripts/New-MicrosoftStoreMsix.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/windows/scripts/development/Start-WindowsDevelopmentBuild.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/android/scripts/testing/native-aot/Build-AndroidAotExperiment.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/android/scripts/testing/Install-AndroidReleasePhone.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/android/scripts/testing/Copy-AuthenticatorImportTestKitToAndroid.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/windows/scripts/testing/Prepare-StoreUpgradeTestKit.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/windows/scripts/testing/Test-StoreUpgradeTestKit.ps1' = 'Invoke-OtpHarborCachedBuild'
    'marketing/scripts/Prepare-DemoData.ps1' = 'Invoke-OtpHarborCachedBuild'
    'platforms/linux/scripts/testing/wsl/run-avalonia-wsl.sh' = 'otp_harbor_build_for_run'
    'platforms/linux/scripts/testing/ubuntu-vm/Start-LinuxVmDevelopmentBuild.ps1' = 'otp_harbor_cached_build'
    'platforms/linux/distribution/flathub/scripts/New-OtpHarborLocalFlatpak.sh' = 'sha256sum --check --status; then'
    $flatpakManifest = 'dotnet publish'
}
foreach ($entry in $entryPoints.GetEnumerator()) {
    $text = Get-Content -LiteralPath (Join-Path $repositoryRoot $entry.Key) -Raw
    if (-not $text.Contains($entry.Value)) { throw "Build reuse is missing from $($entry.Key)." }
    if ($text -match 'dotnet (run|test)' -and $text -notmatch '--no-build') {
        throw "The runner in $($entry.Key) does not separate build reuse from execution."
    }
}
foreach ($source in Get-OtpHarborBuildFiles $repositoryRoot | Where-Object {
    ($_.DirectoryName -eq $repositoryRoot -or $_.FullName -match '[\\/](scripts|platforms|testing)[\\/]') -and
    $_.Extension -in '.ps1', '.sh', '.py', '.cmd', '.bat'
}) {
    $relativePath = $source.FullName.Substring($repositoryRoot.Length + 1).Replace('\', '/')
    if ($relativePath -like 'build/scripts/common/Build.Common.*' -or $entryPoints.ContainsKey($relativePath)) { continue }
    if ($source.Extension -eq '.ps1') {
        $tokens = $null; $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($source.FullName, [ref]$tokens, [ref]$errors)
        if ($errors.Count) { throw "Cannot inspect build commands in $relativePath." }
        $commands = $ast.FindAll({ param($node)
            $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'dotnet'
        }, $true)
        foreach ($command in $commands) {
            if ($command.CommandElements.Count -lt 2) { continue }
            $verb = $command.CommandElements[1]
            if ($verb -isnot [Management.Automation.Language.StringConstantExpressionAst] -or
                $verb.Value -in 'build', 'publish', 'test', 'run') {
                throw "Register and verify build reuse for $relativePath."
            }
        }
    }
    elseif ((Get-Content -LiteralPath $source.FullName -Raw) -match '(?m)^\s*(?:exec\s+)?dotnet\s+(?:build|publish|test|run)\b|["'']dotnet["'']\s*,\s*["''](?:build|publish|test|run)["'']') {
        throw "Register and verify build reuse for $relativePath."
    }
}
Write-Output "PASS: all $($entryPoints.Count) build entry points use content-based reuse and runners retain execution."
