#requires -Version 7.0
<#
.SYNOPSIS
Rejects a stale runner Android workload before restoring or publishing release assets.
#>
$ErrorActionPreference = 'Stop'
$toolchainRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$toolchainPolicy = (Get-Content (Join-Path $toolchainRoot 'global.json') -Raw | ConvertFrom-Json).sdk
$androidToolchain = (Get-Content (Join-Path $toolchainRoot 'build/scripts/common/toolchain.json') -Raw | ConvertFrom-Json).android
$toolchainWorkloadVersion = $androidToolchain.workload
Push-Location $toolchainRoot
try {
    $toolchainSdk = (& dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0 -or $toolchainSdk -ne $toolchainPolicy.version) { throw 'The active .NET SDK does not match global.json.' }
    $toolchainWorkload = (& dotnet workload --version).Trim()
    if ($LASTEXITCODE -ne 0 -or $toolchainWorkload -ne $toolchainWorkloadVersion) { throw "Install the validated workload set with: dotnet workload install android --version $toolchainWorkloadVersion" }
    $toolchainAndroidVersion = (& dotnet msbuild src/ui/OtpHarbor.UI.Avalonia.Android/OtpHarbor.UI.Avalonia.Android.csproj -nologo -getProperty:AndroidNETSdkVersion).Trim()
    if ($LASTEXITCODE -ne 0 -or $toolchainAndroidVersion -ne $androidToolchain.dotnetPack) {
        throw "The Android SDK must resolve to the pinned .NET pack $($androidToolchain.dotnetPack)."
    }
    Write-Output "Validated .NET SDK $toolchainSdk, workload set $toolchainWorkload, Android SDK $toolchainAndroidVersion."
}
finally { Pop-Location }
