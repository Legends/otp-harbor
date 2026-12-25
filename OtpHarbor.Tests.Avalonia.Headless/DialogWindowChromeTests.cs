using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using SkiaSharp;
using TOTP.Avalonia.Desktop.Dialogs;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class DialogWindowChromeTests
{
    [AvaloniaTheory]
    [InlineData(384, 410, false)]
    [InlineData(384, 410, true)]
    [InlineData(700, 640, false)]
    [InlineData(700, 640, true)]
    public void DesktopPrompts_RenderTheirPlatformOutline(int width, int height, bool dark)
    {
        (Window Window, int OriginalThickness, string? OriginalBrush)[] dialogs =
        [
            (new ImportResultWindow(), 2, "ImportResultOutline"),
            (new ImportReviewWindow(), 0, null),
            (new ImportFileSummaryWindow(), 0, null),
            (new ChoiceDialogWindow(), 0, null),
            (new QrPreviewDialogWindow(), 0, null),
            (new CameraScannerDialogWindow(), 1, "BrushBorder"),
            (new ConfirmationDialogWindow(), 2, "BrushDialogBorder"),
            (new PasswordDialogWindow(), 2, "BrushDialogBorder")
        ];

        try
        {
            foreach (var (dialog, originalThickness, originalBrush) in dialogs)
            {
                dialog.SizeToContent = SizeToContent.Manual;
                dialog.Width = Math.Max(width, dialog.MinWidth);
                dialog.Height = Math.Max(height, dialog.MinHeight);
                dialog.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                dialog.TransparencyLevelHint = [WindowTransparencyLevel.None];
                dialog.Show();
                dialog.UpdateLayout();

                var frame = Assert.IsType<Border>(dialog.Content);
                Assert.Equal(default, frame.CornerRadius);
                var thickness = OperatingSystem.IsLinux() && originalThickness == 0 ? 2 : originalThickness;
                Assert.Equal(new Thickness(thickness), frame.BorderThickness);
                if (thickness == 0) continue;

                var key = OperatingSystem.IsLinux() && dialog is not ImportResultWindow
                    ? "BrushDialogBorderStrong"
                    : originalBrush!;
                Assert.True(dialog.TryFindResource(key, dialog.ActualThemeVariant, out var resource));
                var color = Assert.IsAssignableFrom<ISolidColorBrush>(frame.BorderBrush).Color;
                Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(resource).Color, color);
                if (OperatingSystem.IsLinux())
                {
                    var surface = Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background ?? dialog.Background).Color;
                    Assert.True(ContrastRatio(color, surface) >= 3,
                        $"{dialog.GetType().Name} needs a visible outline in the {dialog.ActualThemeVariant} theme.");
                }

                AssertPaintedEdges(dialog, frame, color);
            }
        }
        finally
        {
            foreach (var (dialog, _, _) in dialogs) dialog.Close();
        }
    }

    private static void AssertPaintedEdges(Window dialog, Border frame, Color color)
    {
        var size = PixelSize.FromSize(dialog.Bounds.Size, 1);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(dialog);
        using var encoded = new MemoryStream();
        bitmap.Save(encoded, new PngBitmapEncoderOptions());
        using var pixels = SKBitmap.Decode(encoded.ToArray());
        var origin = frame.TranslatePoint(default, dialog)!.Value;
        var left = (int)origin.X;
        var top = (int)origin.Y;
        var right = left + (int)frame.Bounds.Width - 1;
        var bottom = top + (int)frame.Bounds.Height - 1;
        var centerX = (left + right) / 2;
        var centerY = (top + bottom) / 2;
        var expected = new SKColor(color.R, color.G, color.B, 255);
        foreach (var (x, y) in new[]
        {
            (left, top), (right, top), (left, bottom), (right, bottom),
            (left, centerY), (right, centerY), (centerX, top), (centerX, bottom)
        })
        {
            var actual = pixels.GetPixel(x, y);
            Assert.True(actual == expected,
                $"{dialog.GetType().Name} edge at ({x}, {y}) was {actual} instead of {expected}.");
        }
    }

    private static double ContrastRatio(Color first, Color second)
    {
        static double Linearize(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color color) =>
            0.2126 * Linearize(color.R) + 0.7152 * Linearize(color.G) + 0.0722 * Linearize(color.B);

        var firstLuminance = Luminance(first);
        var secondLuminance = Luminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05) / (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }
}
