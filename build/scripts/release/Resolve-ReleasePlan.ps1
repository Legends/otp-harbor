#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('desktop', 'mobile', 'all')][string]$Scope,
    [string]$DesktopVersion = 'auto',
    [string]$AndroidVersion = 'auto',
    [ValidateSet('validate', 'approval', 'automatic')][string]$Mode = 'approval',
    [ValidateSet('prepare', 'submit')][string]$StoreAction = 'prepare',
    [switch]$PrepareBridge,
    [string]$OutputPath = 'release-plan.json'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Read-GitHubJson([string]$Endpoint) {
    $response = & gh api --paginate --slurp $Endpoint
    if ($LASTEXITCODE -ne 0) { throw "Cannot inspect required release state: $Endpoint" }
    $response | ConvertFrom-Json -Depth 100
}

if ($env:GITHUB_SHA -cnotmatch '^[0-9a-f]{40}$' -or ($Mode -ne 'validate' -and $env:GITHUB_REF -cne 'refs/heads/master')) {
    throw 'Production orchestration requires trusted master; validation still requires an immutable commit.'
}
$actualSource = & git rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $actualSource -cne $env:GITHUB_SHA) { throw 'Checked-out source differs from the release request.' }

if ($PrepareBridge) {
    $policy = & (Join-Path $PSScriptRoot 'netsparkle/Get-NetSparkleReleasePolicy.ps1')
    if ($Scope -cne 'desktop' -or $Mode -cne 'approval' -or $StoreAction -cne 'prepare' -or
        $env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor' -or "v$DesktopVersion" -cne $policy.bridgeTag -or
        $env:LEGACY_RELEASE_CREDENTIALS_RETIRED -ceq 'true') {
        throw 'Bridge preparation requires the reviewed desktop tag on trusted master before retirement.'
    }
}
if ($Mode -ne 'validate') {
    if (-not $PrepareBridge -and $env:LEGACY_RELEASE_CREDENTIALS_RETIRED -cne 'true') {
        throw 'Production remains disabled until an administrator verifies legacy repository credential retirement and sets LEGACY_RELEASE_CREDENTIALS_RETIRED=true.'
    }
    & (Join-Path $PSScriptRoot 'Test-ReleaseTagProtection.ps1') -Scope $Scope
    $branch = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/branches/master")[0]
    if (-not $branch.protected) { throw 'Production source branch is not protected.' }
    $environments = @($(if ($Mode -eq 'automatic') { 'release-automatic' } else { 'release-production' }), 'public-release-metadata')
    if ($Scope -ne 'mobile') { $environments += 'release-signing' }
    if ($Scope -ne 'desktop') { $environments += 'android-release' }
    if ($StoreAction -eq 'submit') { $environments += $(if ($Mode -eq 'automatic') { 'store-automatic' } else { 'store-release' }) }
    foreach ($name in $environments) {
        $environment = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/environments/$name")[0]
        $policies = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/environments/$name/deployment-branch-policies")
        & (Join-Path $PSScriptRoot 'Test-ReleaseEnvironment.ps1') `
            -EnvironmentJson ($environment | ConvertTo-Json -Depth 30 -Compress) `
            -DeploymentPoliciesJson (ConvertTo-Json -InputObject $policies -Depth 30 -Compress) `
            -RequireApproval:($name -in @('release-production', 'store-release'))
    }
}

$githubReleases = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/releases?per_page=100" | ForEach-Object { $_ })
$state = @{
    tags = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/git/matching-refs/tags" | ForEach-Object { $_ })
    releases = $githubReleases
    artifacts = @(Read-GitHubJson "repos/$env:GITHUB_REPOSITORY/actions/artifacts?per_page=100" | ForEach-Object { $_.artifacts })
}
if ($Scope -ne 'mobile') {
    $publicPackageVersion = & python (Join-Path $PSScriptRoot '../../../platforms/windows/distribution/microsoft-store/scripts/Get-PublicMicrosoftStoreVersion.py')
    if ($LASTEXITCODE -ne 0) {
        if ($Mode -ne 'validate') { throw 'Cannot confirm the public Store version before allocating a production desktop version.' }
        $publicPackageVersion = (Get-Content platforms/windows/distribution/microsoft-store/metadata/public-version.json -Raw | ConvertFrom-Json).packageVersion
        Write-Warning 'Public Store catalog is unavailable; validation uses the last confirmed repository snapshot.'
    }
    $publicDisplayVersion = & (Join-Path $PSScriptRoot '../../../platforms/windows/distribution/microsoft-store/scripts/Set-PublicMicrosoftStoreVersion.ps1') -PackageVersion $publicPackageVersion -ResolveOnly
    $state.releases += @{ tag_name = "v$publicDisplayVersion" }
}
$statePath = Join-Path $env:RUNNER_TEMP 'otp-release-state.json'
try {
    $state | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $statePath -Encoding utf8NoBOM
    & python (Join-Path $PSScriptRoot 'release_plan.py') --state $statePath --output $OutputPath `
        --scope $Scope --desktop $DesktopVersion --android $AndroidVersion --mode $Mode --store-action $StoreAction `
        --source $env:GITHUB_SHA --ref $env:GITHUB_REF --run-id $env:GITHUB_RUN_ID --attempt $env:GITHUB_RUN_ATTEMPT `
        --automatic-enabled $(if ($env:RELEASE_AUTOMATIC_PROMOTION_ENABLED -ceq 'true') { 'true' } else { 'false' }) `
        --prepare-bridge $(if ($PrepareBridge) { 'true' } else { 'false' })
    if ($LASTEXITCODE -ne 0) { throw 'Release plan rejected.' }
}
finally { if (Test-Path -LiteralPath $statePath) { Remove-Item -LiteralPath $statePath -Force } }
$plan = Get-Content -LiteralPath $OutputPath -Raw | ConvertFrom-Json
if ($plan.desktopVersion) {
    if ($Mode -ne 'validate' -and -not $PrepareBridge) {
        $policy = & (Join-Path $PSScriptRoot 'netsparkle/Get-NetSparkleReleasePolicy.ps1')
        $bridge = @($githubReleases | Where-Object { $_.tag_name -ceq $policy.bridgeTag -and $_.draft -eq $false -and $_.prerelease -eq $false })
        if ($bridge.Count -ne 1 -or -not $bridge[0].immutable -or
            [version]$plan.desktopVersion -le [version]$policy.bridgeTag.Substring(1)) {
            throw 'Normal desktop releases require the published immutable bridge release.'
        }
    }
    $storeVersion = & (Join-Path $PSScriptRoot '../../../platforms/windows/distribution/microsoft-store/scripts/Get-MicrosoftStoreVersion.ps1') -ReleaseTag "v$($plan.desktopVersion)"
    "store_version=$storeVersion" >> $env:GITHUB_OUTPUT
}
if ($plan.androidVersion) {
    $android = & (Join-Path $PSScriptRoot '../../../platforms/android/scripts/release/Get-AndroidReleaseVersion.ps1') -ReleaseTag "android-v$($plan.androidVersion)" | ConvertFrom-Json
    "android_code=$($android.versionCode)" >> $env:GITHUB_OUTPUT
}
$desktopTag = if ($plan.desktopVersion) { "v$($plan.desktopVersion)" } else { 'none' }
$androidTag = if ($plan.androidVersion) { "android-v$($plan.androidVersion)" } else { 'none' }
$prefix = if ($Mode -eq 'validate') { 'validation-plan' } else { 'release-plan' }
"artifact_name=$prefix-$desktopTag-$androidTag-$env:GITHUB_RUN_ID-$env:GITHUB_RUN_ATTEMPT" >> $env:GITHUB_OUTPUT
"plan=$($plan | ConvertTo-Json -Depth 10 -Compress)" >> $env:GITHUB_OUTPUT
"desktop_tag=$desktopTag" >> $env:GITHUB_OUTPUT
"android_tag=$androidTag" >> $env:GITHUB_OUTPUT
"## Release plan`n`nSource: $($plan.sourceCommit)`nScope: $Scope`nMode: $Mode`nDesktop: $desktopTag`nAndroid: $androidTag`nStore: $StoreAction`n`nNo publication has occurred." >> $env:GITHUB_STEP_SUMMARY
