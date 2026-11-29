#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Data')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Data')][string]$EnvironmentJson,
    [Parameter(Mandatory, ParameterSetName = 'Data')][string]$DeploymentPoliciesJson,
    [Parameter(Mandatory, ParameterSetName = 'Remote')][ValidatePattern('^[a-z][a-z0-9-]*$')][string]$Name,
    [switch]$RequireApproval
)
$ErrorActionPreference = 'Stop'
if ($PSCmdlet.ParameterSetName -eq 'Remote') {
    if ($env:GITHUB_REPOSITORY -cne 'Legends/otp-harbor' -or $env:GITHUB_REF -cne 'refs/heads/master') {
        throw 'Privileged environment inspection requires trusted master.'
    }
    $EnvironmentJson = & gh api "repos/$env:GITHUB_REPOSITORY/environments/$Name"
    if ($LASTEXITCODE -ne 0) { throw 'The protected release environment is unavailable.' }
    $DeploymentPoliciesJson = & gh api "repos/$env:GITHUB_REPOSITORY/environments/$Name/deployment-branch-policies"
    if ($LASTEXITCODE -ne 0) { throw 'The protected deployment policy is unavailable.' }
}
$environment = $EnvironmentJson | ConvertFrom-Json -Depth 30
$policy = $environment.deployment_branch_policy
if ($null -eq $policy -or $policy.protected_branches -ne $false -or $policy.custom_branch_policies -ne $true) {
    throw 'Release environments require an explicit master-only deployment policy.'
}
$responses = @($DeploymentPoliciesJson | ConvertFrom-Json -Depth 30)
$allowed = @($responses | ForEach-Object { $_.branch_policies })
if ($allowed.Count -ne 1 -or $allowed[0].type -cne 'branch' -or $allowed[0].name -cne 'master') {
    throw 'Release environments must permit only the master branch; legacy tag exceptions are retired.'
}
if ($environment.can_admins_bypass -ne $false) {
    throw 'Release environment administrator bypass must be explicitly disabled.'
}
if ($RequireApproval) {
    $rules = @($environment.protection_rules | Where-Object { $_.type -eq 'required_reviewers' })
    $reviewers = @($rules | ForEach-Object { $_.reviewers } | Where-Object {
        $null -ne $_ -and $_.type -in @('User', 'Team') -and $_.reviewer.id -gt 0
    })
    if ($rules.Count -ne 1 -or $reviewers.Count -lt 1) {
        throw 'Production promotion requires a configured required reviewer.'
    }
}
