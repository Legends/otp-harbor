---
name: avalonia-ui
description: Implement or review responsive, localized OTP Harbor views, controls, dialogs, and native Android adapters in the established Avalonia design.
---

# Avalonia UI

Use the [UI/UX design skill](../ui-ux-design/SKILL.md) to establish the composition and visual acceptance criteria.
Trace the view, interaction code, presentation model, shared styles and behavior,
then existing headless tests. Verify new APIs against the pinned Avalonia version.

- Use the existing semantic resources, control templates, icon rules, and common
  localization. Keep platform-specific differences tied to native behavior.
- Adapt to logical bounds and system insets. Keep text readable, actions visible
  and reachable, and mobile touch targets accessible. Keep validation and security
  policy in shared non-UI code.
- Assert layout and behavior at compact and regular sizes and in both themes for
  the affected view. Check long translated strings and the relevant input states.
  Supply rendered evidence for the design review. Report native DPI, keyboard,
  touch, and OS integration separately from headless results.
