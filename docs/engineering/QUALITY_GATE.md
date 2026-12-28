# Engineering quality gate

The [engineering contract](../../AGENTS.md) applies to human and agent changes.
Codex discovers the repository skills under `.agents/skills/` when it runs in
the checkout. Use the repository root or a subdirectory. Operational merge
requirements apply through GitHub even when work is performed without Codex.
[Codex skill discovery](https://learn.chatgpt.com/docs/build-skills)

## What blocks a merge

| Existing required check | Quality enforcement |
| --- | --- |
| `build-test` | Portable project-reference tests, Release build with warnings treated as errors, and retained passing TRX evidence for each required test assembly. The website-only path keeps its existing separate scope. |
| `Workflow Lint (actionlint)` | Actions workflow lint, ShellCheck errors in tracked shell scripts, and PowerShell parse errors. |
| Security checks | Existing Dependency Review, CodeQL, .NET dependency vulnerability scan, and Gitleaks. |
| Pull request review | One approval on the current revision, resolution of review conversations, and documented acceptance for justified exceptions. |

Review against the original requirements and inspect the complete relevant diff.
Consider using a reviewer with a fresh context. Check boundary ownership, expected
failures, localization and native rendering when relevant. Review any deleted
tests, diagnostic suppressions or changed validation separately from feature code.
The [branch protection guide](../security/BRANCH_PROTECTION.md) lists the required
GitHub contexts. Existing platform validation and release gates still apply.

## Reproduce the checks

Use the [developer guide](../DEVELOPMENT.md#common-development-workflows) for
restore, application build, and the relevant test suites. From the repository
root, run the focused gate commands as applicable.

```text
dotnet build OtpHarbor.sln -c Release --no-restore -warnaserror
python -m unittest discover -s build/scripts/validation -p test_project_architecture.py -v
actionlint
```

In Bash, run `git ls-files -z -- '*.sh' | xargs -0 -r shellcheck --severity=error --`
on Linux. The shared [workflow lint job](../../.github/workflows/security-audit.yml)
contains the equivalent PowerShell parser check. For edited C# paths, use
`dotnet format whitespace OtpHarbor.sln --no-restore --verify-no-changes --include <paths>`.
Use the [UI verification matrix](UI-DESIGN-SYSTEM.md) for visual changes.

Report the revision, commands and observed results. Include test fixture or
environment limits that affect the outcome. Treat unexecuted tests and visual
cases as unverified. Keep intent, manual checks and automated results clear.

## Baseline and tool choices

- On the pinned .NET 10.0.405 SDK, Windows Release at `eed7cb6d` produced four
  diagnostics for three test-source locations. The recommended analyzer profile
  with code-style analysis produced 2,424 warnings. Keep the .NET 10 default
  profile, enforce selected correctness diagnostics, and require a warning-free
  Release solution build in the existing application gate. Analyze broader rules
  in focused batches. [Microsoft analyzer configuration](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/configuration-options)
- Project-reference tests check stable portable layers regardless of directory
  layout. An assembly analysis library such as ArchUnitNET would be useful for
  type-level rules if a concrete need arises. The current boundary is direct
  project and framework declarations. Cross-platform behavior and authorization
  ownership still need behavioral tests and review.
- PSScriptAnalyzer and stricter ShellCheck severities are useful for focused script
  review. The required path uses the PowerShell parser and ShellCheck's error
  severity to avoid blocking on historical style issues.
- SonarAnalyzer, changed-line coverage, and Stryker mutation testing are
  candidates for a targeted trial on real defects. Add a gate only after a
  repeatable baseline and useful signal justify its package and CI cost. Review
  measurable behavior, branching, and duplication in context. A coverage or
  complexity percentage alone provides no evidence of correct behavior.
