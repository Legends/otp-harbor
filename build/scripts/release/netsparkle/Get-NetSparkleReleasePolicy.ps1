#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'
$policy = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../../../docs/release/netsparkle-transition.json') -Raw | ConvertFrom-Json
if ($policy.schemaVersion -ne 1 -or $policy.state -cne 'bridge' -or
    $policy.bridgeTag -cnotmatch '^v(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)$' -or
    $policy.originalPublicKey -ceq $policy.replacementPublicKey) {
    throw 'The reviewed NetSparkle bridge policy is invalid.'
}
foreach ($key in @($policy.originalPublicKey, $policy.replacementPublicKey)) {
    if ([Convert]::FromBase64String($key).Length -ne 32) { throw 'Invalid NetSparkle public pin.' }
}
$policy
