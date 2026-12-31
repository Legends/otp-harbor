---
name: engineering-review
description: Review OTP Harbor changes or an implementation for material defects, unnecessary complexity, duplication, architectural drift, weakened tests, and missing evidence.
---

# Engineering review

1. Establish the base and head commits, requested behavior, supported platforms, and acceptance criteria. For a relocation, account for every moved or deleted path and read changed content with rename detection.
2. Read the diff and follow affected contracts, call sites, configuration, and tests. Compare shared desktop and Android flows and check the [project boundaries](../../../docs/DEVELOPMENT.md#solutions-and-project-boundaries).
3. Check whether each change fixes the cause of the problem. Flag material duplication, speculative layers, unsupported APIs, unused code, unexplained suppressions, silent failures, and changes outside scope. Verify claims about pinned dependency versions.
4. Check that regression assertions exercise observable behavior, including the failure path. Compare required jobs and test discovery before and after the change. Use the [quality gate](../../../docs/engineering/QUALITY_GATE.md) and report the checks actually executed on the revision under review.
5. Report concrete findings ordered Critical, High, Medium, and Low. Include a file and line, condition, impact, and smallest corrective action. State remaining verification gaps. Keep review edits separate when the task requests findings only.

Use the [Avalonia UI skill](../avalonia-ui/SKILL.md) for implementation checks and
the [UI/UX design skill](../ui-ux-design/SKILL.md) for rendered design review.
Use the [security review skill](../security-review/SKILL.md) for security changes.
A fresh review context should receive the requirements and evidence without the
author's conclusions.
