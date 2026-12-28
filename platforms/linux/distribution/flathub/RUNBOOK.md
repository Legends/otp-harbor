# Flathub Runbook

[Linux](../../RUNBOOK.md) · [Operations](../../../../RUNBOOK.md)

Use the [Flatpak packaging guide](../../packaging/flatpak/README.md) to build the authoritative manifest and run local validation. Verify architecture, installation, sandbox startup and desktop-session behavior. Local builds require Flatpak and the pinned SDK.

For the existing upstream review, follow the [Flathub submission checklist](../../../../docs/testing/TEST_AND_RELEASE_RUNBOOK.md#flathub-pr-11504). Submissions and changes to the upstream fork require authorization and must follow the destination's submission requirements. Record the verified source tag and commit, submitter approval, build outcome and published channel status.

For build or runtime failures use the [local validation procedure](../../packaging/flatpak/README.md#local-validation) before updating the submission.
