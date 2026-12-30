---
name: editorial-review
description: Review OTP Harbor documentation and screen copy for accuracy, clarity, and repetition. Use for Markdown audits, shortening READMEs while preserving focus, and assessing desktop or Android wording for filler or “AI slop.”
---

# Editorial review

Identify the audience and the decision or task the text supports. Report a finding when you can show how the wording could mislead, delay, or distract that reader. Length, tone, and repeated phrases can help locate candidates. They do not establish authorship.

## Markdown

For a repository-wide Markdown audit, inventory every `.md` file in scope, including hidden directories. Read each distinct document. Count identical generated copies in coverage and direct any fix to their source.

Check the document's purpose, date, and version. A dated migration decision can be sound history and misleading current guidance. Verify disputed claims against the relevant implementation, test, or release record and cite both locations. For duplicated instructions, check whether readers enter through different documents and need a warning at each point of use.

### README focus

State the README's job in one sentence. The root README helps someone understand OTP Harbor and find the right download. A build or fixture README may need an exact command, prerequisite, and expected result. Judge each section against that file's audience and purpose.

Show what to keep, cut, or move using an actual passage. For example, when the tagline and opening paragraph both introduce a “local-first” authenticator, keep one introduction with the supported platforms and how to get the app. Link detailed procedures to a verified guide and check that readers can still complete the primary task. Preserve essential warnings, working anchors, and generated release sections. Use the reader's task to decide when the README is short enough.

## Screen text

Start with the view and trace its visible labels, controls, and feedback to the localization resources. Check which strings appear together and which belong to other states, tooltips, or assistive technology. Use the [UI/UX design skill](../ui-ux-design/SKILL.md) and a rendered screen for claims about wrapping, clipping, or placement. Record the host, state, and locale inspected.

Under “Language,” a picker showing “English” makes “Choose the application language” redundant. The five-second detail under “Show next token” tells the user when the code appears. In a proposed rewrite, preserve accessible names, recovery instructions, and consequences the user needs before confirming.

## Findings

Lead with the most consequential finding. Reserve **Critical** for wording that directly instructs a likely disclosure or irreversible loss. Use **High** for materially wrong guidance that could defeat a task or lead to an unsafe choice, **Medium** for ambiguity or buried instructions that cause rework, and **Low** for redundant wording with a clear editorial fix.

For each finding, link the file and line, quote the shortest useful passage, explain its consequence, and give the smallest correction. Offer replacement wording when useful. Group instances that share a fix. Close with the revision, coverage, and any unverified claims or screens. If the evidence supports no findings, say so. Make edits only when requested.
