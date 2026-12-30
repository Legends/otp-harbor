---
name: ui-ux-design
description: Design and visually review existing and new OTP Harbor workflows, screens, dialogs, and controls across desktop and Android, including native surfaces and shared interaction states.
---

# UI/UX design engineering

Read the [UI design system](../../../docs/engineering/UI-DESIGN-SYSTEM.md). Use it as the reference for composition, spacing, stable layout, and visual acceptance.

1. Inspect the complete surface in context. Identify the primary task, reading order, existing visual patterns, and the states the user will move between.
2. Set alignment and grouping before tuning individual controls. Choose spacing by relationship, preserve the product's typography and control patterns, and check optical alignment of icons and artwork against the content.
3. Identify the elements that need stable anchors and the content that can reflow. For a wizard, keep each heading and description together. Measure the combined copy at the actual width, then reserve any unused space below it to align the next controls.
4. Compare rendered screens side by side and inspect transitions. Include applicable themes, compact and regular sizes, long translations, and relevant input states. Correct composition problems even when the layout assertions pass.
5. Record what you inspected, the conditions used, and any visual or native checks still outstanding. Use an independent rendered review when available and requested.

For an app-wide pass, trace the workflows in the design system from entry to result on each supported host. Check the existing surfaces as well as the ones being changed. Follow shared control and resource changes into both hosts, and inspect native equivalents where Avalonia headless rendering uses a fallback.

Use the [Avalonia UI skill](../avalonia-ui/SKILL.md) to implement the design and the [engineering review skill](../engineering-review/SKILL.md) to assess the change and its evidence.
