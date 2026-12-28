# Linux GitHub Releases Runbook

[Linux](../../RUNBOOK.md) · [Operations](../../../../RUNBOOK.md)

Use [Windows and Linux release preparation](../../../../docs/release/CONTINUOUS_DELIVERY.md#windows-and-linux) to prepare the desktop candidate. Linux GitHub assets and the Microsoft Store package use the same desktop version. Promotion requires protected release authorization.

Verify the published tag, DEB, tar.gz, source archive and integrity evidence against the retained candidate. Smoke-test the packages on native Linux using the [Linux verification procedure](../../RUNBOOK.md#verification).

For a partial or failed release, follow [failed publication](../../../../docs/operations/failed-publication.md).
