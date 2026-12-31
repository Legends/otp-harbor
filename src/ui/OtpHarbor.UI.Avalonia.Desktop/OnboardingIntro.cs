using Avalonia;
using Avalonia.Controls;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Localization;

namespace TOTP.Avalonia.Desktop;

/// <summary>Reserves a common copy area after the heading and description flow together.</summary>
public sealed class OnboardingIntro : StackPanel
{
    private static readonly (string Heading, string Description)[] FeatureCopy = LoadFeatureCopy();

    protected override Type StyleKeyOverride => typeof(StackPanel);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        var heading = (TextBlock)Children[0];
        var description = (TextBlock)Children[1];
        var height = size.Height;
        // Measure each real pair. Wrapping must never insert the unused space between the two lines of copy.
        foreach (var copy in FeatureCopy)
        {
            var headingHeight = StableLocalizedTextBlock.MeasureTextHeight(heading, copy.Heading, availableSize.Width);
            var descriptionHeight = StableLocalizedTextBlock.MeasureTextHeight(description, copy.Description, availableSize.Width);
            height = Math.Max(height, headingHeight + Spacing + descriptionHeight);
        }

        return size.WithHeight(height);
    }

    private static (string Heading, string Description)[] LoadFeatureCopy()
    {
        var catalog = new AvaloniaStringCatalog();
        (string Heading, string Description)[] keys =
        [
            (AvaloniaStringKeys.DesktopOnboardingAddTitle, AvaloniaStringKeys.DesktopOnboardingAddIntro),
            (AvaloniaStringKeys.DesktopOnboardingOrganizeTitle, AvaloniaStringKeys.OnboardingOrganizeAccountsDescription),
            (AvaloniaStringKeys.DesktopOnboardingSecurityTitle, AvaloniaStringKeys.DesktopOnboardingSecurityIntro)
        ];
        return LocalizationCulture.Supported.SelectMany(culture => keys.Select(pair =>
            (catalog.Get(pair.Heading, culture), catalog.Get(pair.Description, culture)))).Distinct().ToArray();
    }
}
