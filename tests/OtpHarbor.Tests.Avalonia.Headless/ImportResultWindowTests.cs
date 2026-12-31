using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Desktop.Dialogs;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Import;
using TOTP.Infrastructure.Services;
using TOTP.Localization;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class ImportResultWindowTests
{
    [AvaloniaTheory]
    [InlineData(360, 540, "de", 324, 2)]
    [InlineData(380, 540, "fr", 342, 2)]
    [InlineData(380, 540, "fr", 341.6, 2, 1.25)]
    [InlineData(380, 490, "en", 342, 2, 2.5)]
    [InlineData(360, 540, "en", 324, 2, 1, 10000)]
    [InlineData(480, 540, "es", 432, 3)]
    [InlineData(600, 540, "de", 540, 3)]
    [InlineData(900, 760, "en", 568, 3)]
    public async Task InitialRestoreResult_FitsInsideMainWindow(
        int width, int height, string locale, double expectedWidth, int expectedColumns, double scale = 1,
        int addedCount = 1200)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var catalog = new LocalizationCatalog();
        var result = new ImportResultPresentation(new ImportResultSummary(addedCount, 0, 0, 0, 1, 0),
            key => catalog.Get(key, culture), culture);
        var owner = new Window { Width = width, Height = height, Position = new PixelPoint(40, 60) };
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(owner);
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        ImportResultWindow? dialog = null;
        try
        {
            owner.Show();
            if (scale != 1) owner.SetRenderScaling(scale);
            var showing = dialogs.ShowInitialRestoreResultAsync(result, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            dialog = Assert.IsType<ImportResultWindow>(windows.CurrentActivationTarget);
            if (scale != 1) dialog.SetRenderScaling(scale);
            dialog.UpdateLayout();

            Assert.Same(owner, dialog.Owner);
            Assert.Equal(expectedWidth, dialog.ClientSize.Width, tolerance: 1.0);
            Assert.True(dialog.ClientSize.Width <= owner.ClientSize.Width * 0.9);
            var origin = owner.PointToClient(dialog.PointToScreen(default));
            Assert.InRange(origin.X, 0, owner.ClientSize.Width - dialog.ClientSize.Width);
            Assert.InRange(origin.Y, 0, owner.ClientSize.Height - dialog.ClientSize.Height);
            var summary = Assert.Single(dialog.GetVisualDescendants().OfType<UniformGrid>());
            Assert.Equal(expectedColumns, summary.Columns);
            Assert.Equal(6, summary.Children.Count);
            var added = Assert.Single(summary.Children[0].GetVisualDescendants().OfType<TextBlock>(),
                text => text.Classes.Contains("import-result-metric-count"));
            Assert.Equal(addedCount.ToString("N0", culture), added.Text);
            Assert.Single(added.TextLayout.TextLines);
            var close = dialog.FindControl<ImportResultPanel>("ResultPanel")!.FindControl<Button>("ImportResultCloseButton")!;
            AssertContentFits(dialog, summary, close);
            Assert.True(close.Bounds.Height >= 48);
            AssertCloseContentCentered(dialog, close);

            close.Command!.Execute(null);
            await showing;
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(360, 320, "de", true)]
    [InlineData(360, 320, "es", false)]
    [InlineData(360, 320, "fr", false, false, false, 1, 344)]
    [InlineData(360, 320, "zh-Hans", true)]
    [InlineData(380, 490, "en", false, false, true, 2.5)]
    [InlineData(380, 490, "de", true, false, true, 2.5)]
    [InlineData(900, 760, "fr", false)]
    [InlineData(420, 320, "de", true, true, false, 1, 416)]
    [InlineData(900, 760, "en", false, false, true)]
    [InlineData(900, 760, "de", true, false, true)]
    [InlineData(900, 760, "de", false, false, true)]
    [InlineData(360, 190, "de", true)]
    [InlineData(900, 190, "de", true)]
    [InlineData(360, 320, "en", false, false, false, 4, null, true)]
    public async Task DesktopImportResult_ShowsFullSummaryAndCloseWithoutScrolling(
        int width, int height, string locale, bool dark, bool qrBatch = false, bool success = false,
        double scale = 1, int? availableWidth = null, bool logicalDesktopCoordinates = false)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var catalog = new LocalizationCatalog();
        var counts = success ? new ImportResultSummary(42, 0, 0, 0, 1, 0) : new ImportResultSummary(12, 3, 2, 4, 5, 1);
        var result = new ImportResultPresentation(counts with
        {
            SkippedByReview = counts.Skipped,
            IsQr = qrBatch,
            Batch = qrBatch ? 1 : 0,
            TotalBatches = qrBatch ? 2 : 0
        },
            key => catalog.Get(key, culture), culture);
        var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var originalEffect = new BlurEffect { Radius = 1 };
        var ownerContent = new Border { Effect = originalEffect };
        var owner = new Window { Width = width, Height = height, Content = ownerContent, RequestedThemeVariant = theme };
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(owner);
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        var options = HeadlessTestApplication.PlatformOptions;
        var previousDesktopCoordinates = options.UseLogicalDesktopCoordinates;
        options.UseLogicalDesktopCoordinates = logicalDesktopCoordinates;
        ImportResultWindow? dialog = null;
        try
        {
            owner.Show();
            if (availableWidth is { } limit)
            {
                var screen = owner.Screens.ScreenFromWindow(owner)!;
                owner.SetRenderScaling(screen.WorkingArea.Width / (limit + 24d));
            }
            else if (scale != 1)
            {
                owner.SetRenderScaling(scale);
            }
            var showing = dialogs.ShowImportResultAsync(result, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            dialog = Assert.IsType<ImportResultWindow>(windows.CurrentActivationTarget);
            Assert.IsType<BlurEffect>(ownerContent.Effect);
            Assert.NotSame(originalEffect, ownerContent.Effect);
            dialog.RequestedThemeVariant = theme;
            if (scale != 1) dialog.SetRenderScaling(scale);
            dialog.UpdateLayout();
            var expectedWidth = availableWidth ?? 568;
            Assert.Equal(expectedWidth, dialog.ClientSize.Width, tolerance: 1.0);
            var panel = dialog.FindControl<ImportResultPanel>("ResultPanel")!;
            Assert.False(panel.FindControl<TextBlock>("ImportResultSkippedDetails")!.IsEffectivelyVisible);
            var metrics = Assert.Single(dialog.GetVisualDescendants().OfType<UniformGrid>());
            var title = panel.FindControl<TextBlock>("ImportResultTitle")!;
            Assert.Equal(TextAlignment.Center, title.TextAlignment);
            var badge = panel.FindControl<SymbolIcon>("ImportResultStatusIcon")!;
            Assert.Equal(dialog.ClientSize.Width / 2, badge.TranslatePoint(new Point(badge.Bounds.Width / 2, 0), dialog)!.Value.X, 1.0);
            if (success && expectedWidth == 568)
                Assert.Equal(361, dialog.ClientSize.Height, 1.0);
            Assert.Equal(expectedWidth <= 360 ? 2 : 3, metrics.Columns);
            Assert.Equal(6, metrics.Children.Count);
            Assert.Equal(success ? new[] { "42", "0", "0", "0", "1", "0" } : new[] { "12", "3", "2", "4", "5", "1" },
                metrics.Children.Select(cell => cell.GetVisualDescendants().OfType<TextBlock>().Last().Text));
            Assert.Equal(new[]
            {
                SymbolIconKind.Add, SymbolIconKind.Edit, SymbolIconKind.Copy,
                SymbolIconKind.EqualsSign, SymbolIconKind.SkipForward, SymbolIconKind.Warning
            }, metrics.Children.Select(card => AssertMetricLayout(card)));
            AssertMetricColors(dialog, metrics, success);
            AssertBrush(dialog, "BrushDialogSurface", dialog.FindControl<Grid>("ResultSurface")!.Background);
            Assert.Equal(success ? SymbolIconKind.Check : SymbolIconKind.Warning, badge.Kind);
            if (success)
            {
                var ring = Assert.Single(panel.GetVisualDescendants().OfType<Border>(), element => element.Classes.Contains("import-result-status-ring"));
                Assert.Equal(new Thickness(2), ring.BorderThickness);
                AssertBrush(dialog, "ImportResultGreen", ring.BorderBrush);
                AssertBrush(dialog, "BrushTextPrimary", badge.Foreground);
            }
            Assert.Empty(dialog.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Empty(dialog.GetVisualDescendants().OfType<ScrollBar>());
            var subtitle = panel.FindControl<TextBlock>("ImportResultSubtitle")!;
            Assert.Equal(qrBatch
                ? string.Format(culture, catalog.Get(CommonStringKeys.ImportResultNextBatch, culture), 1, 2)
                : catalog.Get(success ? CommonStringKeys.ImportResultSaved : CommonStringKeys.ImportResultFailures, culture),
                subtitle.Text);
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = dialog.CaptureRenderedFrame();
                Assert.NotNull(frame);
                var themeName = dark ? "dark" : "light";
                frame.Save(Path.Combine(directory, $"desktop-import-result-{width}-{height}-{locale}-{themeName}.png"),
                    new PngBitmapEncoderOptions());
            }
            var close = dialog.FindControl<ImportResultPanel>("ResultPanel")!.FindControl<Button>("ImportResultCloseButton")!;
            AssertContentFits(dialog, metrics, close);
            Assert.True(close.Bounds.Height >= 48);
            Assert.IsAssignableFrom<ISolidColorBrush>(close.Background);
            AssertCloseContentCentered(dialog, close);

            owner.Width = 360;
            owner.Height = 320;
            owner.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            Assert.Equal(expectedWidth, dialog.ClientSize.Width, tolerance: 1.0);
            AssertContentFits(dialog, metrics, close);
            close.Command!.Execute(null);
            await showing;
            Assert.False(dialog.IsVisible);
            Assert.Same(originalEffect, ownerContent.Effect);
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            owner.Close();
            options.UseLogicalDesktopCoordinates = previousDesktopCoordinates;
        }
    }

    private static void AssertContentFits(Window dialog, UniformGrid summary, Button close)
    {
        Assert.All(dialog.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible), label =>
        {
            Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1, label.Text);
            Assert.True(label.TextLayout.Height <= label.Bounds.Height + 1, label.Text);
            AssertInsideDialog(dialog, label);
        });
        foreach (var card in summary.Children)
        {
            var texts = card.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.All(texts, text => AssertInsideContainer(card, text));
            var label = Assert.Single(texts, text => text.Classes.Contains("import-result-metric-label"));
            var count = Assert.Single(texts, text => text.Classes.Contains("import-result-metric-count"));
            var labelRight = label.TranslatePoint(new Point(label.Bounds.Width, 0), card)!.Value.X;
            var countLeft = count.TranslatePoint(default, card)!.Value.X;
            Assert.True(labelRight <= countLeft + .5);
        }
        AssertInsideDialog(dialog, summary);
        AssertInsideDialog(dialog, close);
        var summaryBottom = summary.TranslatePoint(default, dialog)!.Value.Y + summary.Bounds.Height;
        var closeTop = close.TranslatePoint(default, dialog)!.Value.Y;
        Assert.True(summaryBottom <= closeTop);
    }

    private static void AssertCloseContentCentered(Window dialog, Button close)
    {
        var content = Assert.IsType<StackPanel>(close.Content);
        AssertCentered();
        dialog.MouseMove(close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), dialog)!.Value);
        Assert.True(close.IsPointerOver);
        AssertCentered();
        Assert.True(close.Focus(NavigationMethod.Tab));
        AssertCentered();
        close.IsEnabled = false;
        AssertCentered();
        close.IsEnabled = true;

        void AssertCentered()
        {
            dialog.UpdateLayout();
            Assert.Equal(VerticalAlignment.Center, close.VerticalContentAlignment);
            var top = content.TranslatePoint(default, close)!.Value.Y;
            Assert.Equal((close.Bounds.Height - content.Bounds.Height) / 2, top, tolerance: 1.0);
        }
    }

    private static void AssertInsideDialog(Window dialog, Control control)
    {
        var origin = control.TranslatePoint(default, dialog)!.Value;
        Assert.InRange(origin.X, 0, dialog.ClientSize.Width - control.Bounds.Width + 1);
        Assert.InRange(origin.Y, 0, dialog.ClientSize.Height - control.Bounds.Height + 1);
    }

    private static void AssertInsideContainer(Control container, Control control)
    {
        var origin = control.TranslatePoint(default, container)!.Value;
        Assert.InRange(origin.X, -1, container.Bounds.Width - control.Bounds.Width + 1);
        Assert.InRange(origin.Y, -1, container.Bounds.Height - control.Bounds.Height + 1);
    }

    private static SymbolIconKind AssertMetricLayout(Control card)
    {
        var icon = Assert.Single(card.GetVisualDescendants().OfType<SymbolIcon>());
        Assert.True(icon.IsEffectivelyVisible);
        var label = Assert.Single(card.GetVisualDescendants().OfType<TextBlock>(), text => text.Classes.Contains("import-result-metric-label"));
        var count = Assert.Single(card.GetVisualDescendants().OfType<TextBlock>(), text => text.Classes.Contains("import-result-metric-count"));
        var tint = Assert.Single(card.GetVisualDescendants().OfType<Border>(), element => element.Classes.Contains("import-result-icon-tile"));
        var iconOrigin = icon.TranslatePoint(default, tint)!.Value;
        Assert.Equal(TextAlignment.Left, label.TextAlignment);
        Assert.Equal(TextAlignment.Right, count.TextAlignment);
        Assert.InRange(iconOrigin.X, 4, tint.Bounds.Width - icon.Bounds.Width - 4);
        Assert.InRange(iconOrigin.Y, 4, tint.Bounds.Height - icon.Bounds.Height - 4);
        var tileOrigin = tint.TranslatePoint(default, card)!.Value;
        var countOrigin = count.TranslatePoint(default, card)!.Value;
        Assert.True(tileOrigin.X >= 8 && tileOrigin.Y >= 8);
        Assert.True(tileOrigin.X + tint.Bounds.Width <= countOrigin.X);
        Assert.True(card.Bounds.Width - countOrigin.X - count.Bounds.Width >= 8);
        return icon.Kind;
    }

    private static void AssertMetricColors(Window dialog, UniformGrid metrics, bool success)
    {
        Assert.Collection(metrics.Children,
            card => Check(card, "ImportResultGreen", "ImportResultGreen"),
            card => Check(card, "ImportResultBlue", success ? "ImportResultCardOutline" : "ImportResultGreen"),
            card => Check(card, "ImportResultViolet", success ? "ImportResultCardOutline" : "ImportResultGreen"),
            card => Check(card, "BrushWarning", "ImportResultCardOutline"),
            card => Check(card, "ImportResultBlue", "ImportResultCardOutline"),
            card => Check(card, "BrushDanger", success ? "ImportResultCardOutline" : "BrushDanger"));

        void Check(Control card, string iconBrush, string outlineBrush)
        {
            var border = card as Border ?? Assert.Single(card.GetVisualDescendants().OfType<Border>(),
                element => element.Classes.Contains("import-result-metric"));
            Assert.Equal(new Thickness(1), border.BorderThickness);
            AssertBrush(dialog, outlineBrush, border.BorderBrush);
            var icon = Assert.Single(card.GetVisualDescendants().OfType<SymbolIcon>());
            AssertBrush(dialog, iconBrush, icon.Foreground);
            var tint = Assert.Single(card.GetVisualDescendants().OfType<Border>(), element => element.Classes.Contains("import-result-icon-tile"));
            Assert.True(tint.IsEffectivelyVisible);
            AssertBrush(dialog, iconBrush, tint.Background);
        }
    }

    private static void AssertBrush(Window dialog, string key, IBrush? actual)
    {
        Assert.True(dialog.TryFindResource(key, dialog.ActualThemeVariant, out var resource), key);
        Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(resource).Color, Assert.IsAssignableFrom<ISolidColorBrush>(actual).Color);
    }
}
