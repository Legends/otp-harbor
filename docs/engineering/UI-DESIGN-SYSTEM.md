# OTP Harbor UI design and verification

Shared Avalonia `SharedStyles.axaml`, `ControlStyles.axaml`, and `ButtonStyles.axaml`
own the common palette, typography, spacing, and control states. Use semantic
resources. Keep desktop and mobile styles focused on their host. Native Android
`values` and `values-night` resources should match the shared design where Android
conventions permit. Keep common behavior and localized keys shared. Refer to
[localization](../architecture/COMMON_LOCALIZATION.md) and
[interaction boundaries](../architecture/UI_INTERACTION_BOUNDARIES.md).

## Composition

Establish a clear reading order and give the primary action appropriate emphasis.
Align related elements to shared edges. Keep each heading close to its
description, and use more space between different sections than within a group.
Balance the visual weight of columns, icons, and illustrations in the full
window. Transparent image margins and glyph positions can affect perceived
alignment even when the control bounds line up.

Use the existing control shapes and state styles. Give pointer, keyboard focus,
selection, disabled, busy, and feedback states a clear visual distinction where
they apply. Add a border or container when it clarifies grouping, affordance, or
state. Keep dialogs proportionate to their content and their owner.

Use field prompts short enough to read at the supported minimum width, including
space occupied by leading icons and trailing actions. Keep the descriptive
accessible name and expose required instructions outside the field.

### Semantic spacing

Use these starting points in logical units. Use the existing `PagePadding`,
`CardPadding`, and `ControlPadding` resources where their roles fit. Define a
local role for repeated spacing specific to a surface. Add a shared resource
when the same role recurs across surfaces.

| Scale | DIP | Typical role |
| --- | ---: | --- |
| XS | 4 | Closely related inline elements |
| SM | 8 | Icon and label spacing |
| MD | 12 | Space between related controls or tiles |
| LG | 16 | Card insets and space within a content group |
| XL | 24 | Separation between related groups |
| 2XL | 32 | Separation between sections |
| 3XL | 48 | Separation between major layout regions |

Use the relationship between elements to choose a starting value. Adjust for
type size, optical alignment, density, and logical viewport. Check the rendered
gap between the text lines as well as the margin values in the source.

### Layout stability

Identify the anchors that should survive a state change, such as a headline's
origin, the first row of comparable controls, a preview, or the primary action.
Keep variable copy top-aligned. For wizard steps, lay out the heading and
description as one group with a small internal gap. Measure the combined group
for comparable states using the current width, typography, and supported
translations. Place any remaining space beneath the description so the first
control starts on a common line. A wrapped heading can move its own description
to the next line while the control anchor stays fixed. Recompute the layout
when the width or typography changes. Reserve enough footer height for the
longest primary-action caption so the body viewport stays steady between steps.

For regular onboarding layouts, start with 16–24 DIP between heading and
description, 24–28 DIP description line height, and 20–24 DIP between the copy
area and controls. Start with 12 DIP between tiles and 12–16 DIP internal
padding. Use a denser rhythm at short sizes while preserving text readability
and access to primary actions.

## Responsive layout

Use established controls and hierarchy. Limit decorative containers. Prefer
container queries, reflow, automatic sizing, and bounded widths. Reserve fixed
dimensions for elements such as icons or QR images. Keep primary workflows usable
at constrained heights and logical widths, respecting system insets and desktop
scaling. Reflow before reducing tap targets or changing readable text sizes. Keep
translated words intact by moving tiles into a single column when the text and
icons need more room. Keep scrolling intentional and essential actions
reachable. Responsive layout is a presentation concern.

Desktop windows fit the logical working area of the current display. Automatic
opening and content fitting use up to 90% of the available height. Users can
resize or maximize up to the platform limit. After a manual resize the account
list scrolls within the chosen height. On short
settings windows, reduce margins and padding while keeping navigation rows at
least 44 logical pixels and retaining the standard text size.

Center button contents vertically and inspect text and icon alignment in normal,
hover, pressed, focused, and disabled states. Desktop import result cards keep the
icon and label on the left and the count on the right, with padding around the
glyph inside its tinted tile at compact and regular widths.

## Visual acceptance

Before accepting a visual change, review complete rendered screens in relevant
states. Compare related screens at the same logical size, including a transition
that changes text, content, or state. Verify:

- The reading order, primary action, and information hierarchy are clear.
- Related content is grouped.
- Whitespace is intentional and proportionate.
- Text, controls, icons, and illustrations align in context.
- Stable anchors stay in place and variable content can reflow.
- Light and dark themes have been inspected.
- Compact and regular sizes and long translations remain usable.
- Existing interactions and accessibility still work.
- The complete rendered result has been reviewed.

Headless layout assertions can catch movement within a small DIP tolerance.
Rendered review is the acceptance gate for composition. Report the reviewed
states, environments, and any cases still outstanding.

### App-wide review

Follow each applicable workflow from its entry point through confirmation,
feedback, and return navigation. Apply the same review to existing and new
surfaces. Use a shared control's desktop and Android hosts when checking a design
change. Review the native Android surface when it replaces an Avalonia fallback.

| Workflow | Surfaces and states to compare |
| --- | --- |
| Startup and access | Splash, introduction, first-run vault setup and restore, locked view, recovery fallback, authentication prompts, error and busy states |
| Daily account use | Empty and populated lists, compact and expanded cards, groups, search and no matches, copied and expiring codes, account and group editors, deletion |
| QR and import | QR display, camera and file entry points, permission and error states, file summary, conflict review, progress, result, return to the account list |
| Data and recovery | Backup creation and restore, encrypted-file prompts, automatic backup states, storage locations and recovery help |
| Settings and support | Navigation and category layout, appearance and icon previews, security settings, language changes, about, diagnostics and FAQ |
| Cross-cutting interactions | Dialog hierarchy, focus and keyboard or system Back, menus, tooltips, scroll and insets, disabled and destructive actions, status and validation feedback |

For app-wide reviews, use the workflow coverage to identify patterns that need
consistent treatment. Review representative states at their normal entry points.
Record source review, headless behavior, rendered layout, and native interaction
as distinct evidence.

| Surface | Relevant verification |
| --- | --- |
| Windows desktop | Supported minimum and regular sizes, keyboard and focus, 100%, 125%, 150%, and 200% scaling for DPI-sensitive changes. |
| Linux desktop | Compact antiX display at 1024 × 768 and 1366 × 768, including 150% scaling. Ubuntu at 1920 × 1080 with 100% and 200% scaling. |
| macOS desktop | Compact and regular bounds, native focus and keyboard interaction, and platform-specific rendering if affected. |
| Android | 360 × 640, 393 × 852, and 430 × 932 dp logical viewports, plus tablet or landscape when affected. Check touch, back, keyboard, and system insets. |
| Shared visual behavior | Light and dark themes, long translations, and relevant control states. Validate resource completeness for all supported languages. |

Select cases relevant to the change. Use `OtpHarbor.Tests.Avalonia.Headless` for
deterministic layout, focus, state, and localization regression checks. Native
rendering is needed for display DPI, fonts, touch, screenshots, and OS integration.
Record what ran on each environment. Use the
[target-host acceptance guide](../architecture/M6_PHYSICAL_ACCEPTANCE.md) and
[test and release runbook](../testing/TEST_AND_RELEASE_RUNBOOK.md) for device setup.
