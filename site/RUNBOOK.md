# Website Runbook

[Operations runbook](../RUNBOOK.md)

## Local preview

On a development host with PowerShell 7 and the [marketing prerequisites](../marketing/README.md), follow the [preview procedure](../marketing/README.md#website-preview-delivery). Use [Publish-LocalPreview.ps1](scripts/Publish-LocalPreview.ps1) to assemble the local preview. Review the rendered content, downloads and gallery before deployment.

## Validate and deploy

Use [Test-PublicWebsite.ps1](scripts/Test-PublicWebsite.ps1) for local consistency checks. For the authoritative hosted pipeline and its publishing permissions see [workflow responsibilities](../docs/GITHUB_ACTIONS_WORKFLOWS.md). F-Droid publication follows the separate [repository runbook](../platforms/android/distribution/fdroid/RUNBOOK.md#publication).

## Troubleshooting

Check the assembled preview, asset paths and linked release evidence. For an interrupted public deployment use [failed publication](../docs/operations/failed-publication.md).
