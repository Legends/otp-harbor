using Avalonia.Controls;
using Avalonia.VisualTree;

namespace TOTP.Tests.Avalonia.Headless;

internal static class LocalizedButtonAssertions
{
    public static void Check(Control root, string culture)
    {
        foreach (var button in root.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible))
        {
            foreach (var label in button.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible))
            {
                if (string.IsNullOrWhiteSpace(label.Text)) continue;
                FitsWithoutSplittingWords(label, $"{culture} {button.Name ?? button.GetType().Name}");
            }
        }
    }

    public static void FitsWithoutSplittingWords(TextBlock label, string context)
    {
        var description = $"{context} '{label.Text}'";
        var layout = label.TextLayout;
        Assert.True(layout.Width <= label.Bounds.Width + 1 && layout.Height <= label.Bounds.Height + 1,
            $"{description} does not fit {label.Bounds.Size}.");
        var offset = 0;
        foreach (var line in layout.TextLines)
        {
            Assert.False(line.HasCollapsed, $"{description} is truncated.");
            offset += line.Length;
            if (offset >= label.Text!.Length) break;
            // Chinese permits line breaks between ideographs. Keep Latin words intact in every locale.
            Assert.False(IsWordCharacter(label.Text[offset - 1]) && IsWordCharacter(label.Text[offset]),
                $"{description} splits at '{label.Text[..offset]}|{label.Text[offset..]}'.");
        }
    }

    private static bool IsWordCharacter(char value) => value < '\u2e80' && char.IsLetterOrDigit(value);
}
