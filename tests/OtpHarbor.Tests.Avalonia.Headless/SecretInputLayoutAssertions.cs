using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using TOTP.Avalonia.Shared.Controls;

namespace TOTP.Tests.Avalonia.Headless;

internal static class SecretInputLayoutAssertions
{
    public static void PlaceholderFits(RevealableSecretInput field)
    {
        var placeholder = Assert.Single(field.GetVisualDescendants().OfType<TextBlock>(),
            label => label.IsEffectivelyVisible && label.Text == field.PlaceholderText);
        Assert.False(string.IsNullOrWhiteSpace(placeholder.Text));
        var typeface = new Typeface(placeholder.FontFamily, placeholder.FontStyle, placeholder.FontWeight, placeholder.FontStretch);
        using var unwrapped = new TextLayout(placeholder.Text, typeface, placeholder.FontSize, placeholder.Foreground);
        var reveal = Assert.Single(field.GetVisualDescendants().OfType<Button>(), button => button.Name == "PART_RevealButton");
        var textStart = placeholder.TranslatePoint(default, field)!.Value.X;
        var revealStart = reveal.TranslatePoint(default, field)!.Value.X;
        var availableWidth = Math.Min(placeholder.Bounds.Width, revealStart - textStart);
        Assert.True(unwrapped.Width <= availableWidth + 1,
            $"'{placeholder.Text}' needs {unwrapped.Width:F1} DIP in a {availableWidth:F1} DIP field.");
    }
}
