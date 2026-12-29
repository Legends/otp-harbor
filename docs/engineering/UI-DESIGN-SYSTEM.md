# OTP Harbor UI design and verification

Shared Avalonia `SharedStyles.axaml`, `ControlStyles.axaml`, and `ButtonStyles.axaml`
own the common palette, typography, spacing, and control states. Use semantic
resources. Keep desktop and mobile styles focused on their host. Native Android
`values` and `values-night` resources should match the shared design where Android
conventions permit. Keep common behavior and localized keys shared. Refer to
[localization](../architecture/COMMON_LOCALIZATION.md) and
[interaction boundaries](../architecture/UI_INTERACTION_BOUNDARIES.md).

Use established controls and hierarchy. Limit decorative containers. Prefer
container queries, reflow, automatic sizing, and bounded widths. Reserve fixed
dimensions for elements such as icons or QR images. Keep primary workflows usable
at constrained heights and logical widths, respecting system insets and desktop
scaling. Reflow before reducing tap targets or changing readable text sizes. Keep
scrolling intentional and keep essential actions reachable. Responsive layout is
a presentation concern.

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
