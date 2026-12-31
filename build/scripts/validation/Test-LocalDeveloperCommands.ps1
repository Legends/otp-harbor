#requires -Version 7.0
<#
.SYNOPSIS
Checks root developer command dispatch, cache behavior and exit codes with a synthetic SDK.
#>
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$temporaryDirectory = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture = Join-Path $temporaryDirectory "otp-harbor-commands-$([guid]::NewGuid().ToString('N'))"
$hostPlatform = if ($IsWindows) { 'Windows' } elseif ($IsLinux) { 'Linux' } else { 'macOS' }
$desktopProject = 'src/ui/OtpHarbor.UI.Avalonia.Desktop/OtpHarbor.UI.Avalonia.Desktop.csproj'
$output = Join-Path $fixture 'artifacts/fake/App.dll'
$commandFixture = @{ Compiles = 0; RunnerCalls = 0; CompileExit = 0; RunnerExit = 0 }
$promptAnswers = [Collections.Generic.Queue[string]]::new()
$displayedPrompts = [Collections.Generic.List[string]]::new()

function Read-Host([string]$Prompt) {
    $displayedPrompts.Add($Prompt)
    if ($promptAnswers.Count -eq 0) { throw "Unexpected prompt: $Prompt" }
    return $promptAnswers.Dequeue()
}

function dotnet {
    $global:LASTEXITCODE = 0
    switch ($args[0]) {
        '--version' { '10.0.405' }
        'msbuild' { $output }
        'build' {
            if ($PWD.Path -ne $fixture -or -not [IO.Path]::IsPathFullyQualified($args[1]) -or
                '--no-incremental' -notin $args) { throw 'Unexpected build invocation.' }
            $commandFixture.Compiles++
            $global:LASTEXITCODE = $commandFixture.CompileExit
            if ($commandFixture.CompileExit -eq 0) { [IO.File]::WriteAllText($output, "Build $($commandFixture.Compiles)") }
        }
        { $_ -in 'run', 'test' } {
            if ($PWD.Path -ne $fixture -or '--no-build' -notin $args -or '--no-restore' -notin $args) {
                throw 'Expected execution without rebuilding or restoring.'
            }
            $commandFixture.RunnerCalls++
            $global:LASTEXITCODE = $commandFixture.RunnerExit
        }
        default { throw 'Unexpected invocation of the synthetic .NET SDK.' }
    }
}

function Assert-Exit([int]$Expected) {
    if ($LASTEXITCODE -ne $Expected) { throw "Expected exit code $Expected, received $LASTEXITCODE." }
}

try {
    $files = @('build.ps1', 'run.ps1', 'test.ps1', 'package.ps1', 'release.ps1',
        'build/scripts/common/Build.Common.ps1', 'build/scripts/common/LocalBuild.Common.ps1',
        'testing/scripts/common/Testing.Common.ps1', 'OtpHarbor.sln',
        'platforms/android/scripts/development/Install-AndroidDevelopmentBuild.ps1')
    foreach ($file in $files) {
        $destination = Join-Path $fixture $file
        $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination)
        Copy-Item -LiteralPath (Join-Path $repository $file) -Destination $destination
    }
    $source = Join-Path $fixture $desktopProject
    $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $source), (Split-Path -Parent $output)
    [IO.File]::WriteAllText($source, '<Project />')
    $build = Join-Path $fixture 'build.ps1'
    $run = Join-Path $fixture 'run.ps1'
    $test = Join-Path $fixture 'test.ps1'
    $package = Join-Path $fixture 'package.ps1'
    $release = Join-Path $fixture 'release.ps1'

    & $build -Platform $hostPlatform
    Assert-Exit 0
    & $run -Platform $hostPlatform
    Assert-Exit 0
    if ($commandFixture.Compiles -ne 1 -or $commandFixture.RunnerCalls -ne 1) { throw 'Run did not reuse the verified desktop build.' }

    [IO.File]::WriteAllText($output, 'Stale output')
    & $build -Platform $hostPlatform
    Assert-Exit 0
    if ($commandFixture.Compiles -ne 2 -or [IO.File]::ReadAllText($output) -ne 'Build 2') { throw 'Build did not repair changed output.' }

    $commandFixture.CompileExit = 17
    & $run -Platform $hostPlatform -Force 2>$null
    Assert-Exit 17
    if ($commandFixture.RunnerCalls -ne 1) { throw 'Run used build outputs after a failed compilation.' }
    $commandFixture.CompileExit = 0
    & $build -Platform $hostPlatform
    Assert-Exit 0
    if ($commandFixture.Compiles -ne 4) { throw 'The failed build kept an eligible cache entry.' }

    $commandFixture.RunnerExit = 23
    & $run -Platform $hostPlatform 2>$null
    Assert-Exit 23
    & $test -Platform Android 2>$null
    Assert-Exit 23
    $commandFixture.RunnerExit = 0
    & $test -Platform Android
    Assert-Exit 0
    if ($commandFixture.Compiles -ne 5 -or $commandFixture.RunnerCalls -ne 4) { throw 'Cached tests did not execute again.' }

    & $package -Platform Windows -Format Deb 2>$null
    Assert-Exit 1
    & $release -Platform Android -Channel GitHub 2>$null
    Assert-Exit 1

    $platformPrompt = 'Platform (Windows, Linux, macOS, Android)'
    $environmentPrompt = 'Environment (Emulator, Phone)'
    $promptAnswers.Enqueue('unsupported')
    $promptAnswers.Enqueue($hostPlatform.ToLowerInvariant())
    & $run 3>$null
    Assert-Exit 0
    if (($displayedPrompts -join '|') -ne "$platformPrompt|$platformPrompt" -or $commandFixture.RunnerCalls -ne 5) {
        throw 'Interactive desktop run did not list choices, retry invalid input and launch.'
    }

    if ($IsWindows) {
        $fakeAdb = Join-Path $fixture 'artifacts/fake/adb.cmd'
        $selectedTarget = Join-Path $fixture 'artifacts/fake/selected.txt'
        [IO.File]::WriteAllText($fakeAdb, @'
@echo off
if "%1"=="start-server" exit /b 0
if "%1"=="devices" (
    echo List of devices attached
    echo emulator-5554 device
    echo emulator-5556 device
    echo TEST_PHONE device
    exit /b 0
)
if "%1"=="-s" echo %2>"%~dp0selected.txt"
exit /b 37
'@)
        $savedPath = $env:PATH
        try {
            $env:PATH = (Split-Path -Parent $fakeAdb) + [IO.Path]::PathSeparator + $savedPath
            & $run -Platform Android -Environment Emulator 2>$null
            Assert-Exit 1
            & $run -Platform Android -Environment Phone -Device emulator-5554 2>$null
            Assert-Exit 1
            if (Test-Path -LiteralPath $selectedTarget) { throw 'An ambiguous or incompatible Android target was selected.' }
            foreach ($target in @(@{ Environment = 'Emulator'; Device = 'emulator-5556' },
                    @{ Environment = 'Phone'; Device = 'TEST_PHONE' })) {
                & $run -Platform Android @target 2>$null
                Assert-Exit 37
                if ((Get-Content -LiteralPath $selectedTarget -Raw).Trim() -cne $target.Device) {
                    throw 'The Android device probe used the wrong ADB transport.'
                }
            }

            $displayedPrompts.Clear()
            $promptAnswers.Enqueue('android')
            $promptAnswers.Enqueue('Native')
            $promptAnswers.Enqueue('emulator')
            & $run -Device emulator-5556 2>$null 3>$null
            Assert-Exit 37
            if (($displayedPrompts -join '|') -ne "$platformPrompt|$environmentPrompt|$environmentPrompt" -or
                (Get-Content -LiteralPath $selectedTarget -Raw).Trim() -cne 'emulator-5556') {
                throw 'Interactive Android run did not list both choices and select the requested emulator.'
            }

            $displayedPrompts.Clear()
            $promptAnswers.Enqueue('phone')
            & $run -Platform Android -Device TEST_PHONE 2>$null
            Assert-Exit 37
            if (($displayedPrompts -join '|') -ne $environmentPrompt -or
                (Get-Content -LiteralPath $selectedTarget -Raw).Trim() -cne 'TEST_PHONE') {
                throw 'Android run did not prompt only for the missing environment and select the requested phone.'
            }
        }
        finally { $env:PATH = $savedPath }
    }
    Write-Output 'PASS: root command paths, interactive run choices, cached execution, invalidation, native exit codes and unsafe arguments.'
}
finally {
    if ((Split-Path -Parent $fixture) -ne $temporaryDirectory.TrimEnd([IO.Path]::DirectorySeparatorChar) -or
        (Split-Path -Leaf $fixture) -notmatch '^otp-harbor-commands-[0-9a-f]{32}$') {
        throw 'Unexpected command fixture cleanup path.'
    }
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}

# The fixture deliberately invokes failing commands and checks their exit codes.
exit 0
