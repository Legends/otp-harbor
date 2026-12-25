using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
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
    [InlineData(360, 320, 2, "de")]
    [InlineData(380, 490, 3, "en")]
    [InlineData(384, 340, 3, "de")]
    [InlineData(900, 760, 6, "fr")]
    public async Task DesktopImportResult_UsesSharedMetricsAndKeepsCloseReachable(
        int width, int height, int columns, string locale)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var catalog = new LocalizationCatalog();
        var result = new ImportResultPresentation(new ImportResultSummary(12, 3, 2, 4, 5, 1)
        {
            SkippedDuplicateEntries = 2,
            SkippedExistingConflicts = 1,
            SkippedByReview = 2
        },
            key => catalog.Get(key, culture), culture);
        var owner = new Window { Width = width, Height = height };
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(owner);
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        ImportResultWindow? dialog = null;
        try
        {
            owner.Show();
            var showing = dialogs.ShowImportResultAsync(result, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            dialog = Assert.IsType<ImportResultWindow>(windows.CurrentActivationTarget);
            dialog.UpdateLayout();
            AssertProportionalSize(dialog, owner);
            var panel = Assert.Single(dialog.GetVisualDescendants().OfType<ImportResultPanel>());
            var metrics = Assert.Single(panel.GetVisualDescendants().OfType<UniformGrid>());
            Assert.Equal(columns, metrics.Columns);
            Assert.Equal(6, metrics.Children.Count);
            Assert.Equal(new[] { "12", "3", "2", "4", "5", "1" },
                metrics.Children.Select(cell => cell.GetVisualDescendants().OfType<TextBlock>().Last().Text));
            Assert.All(metrics.GetVisualDescendants().OfType<TextBlock>(), label =>
            {
                Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1);
                Assert.True(label.TextLayout.Height <= label.Bounds.Height + 1);
            });
            Assert.Equal(SymbolIconKind.Warning, panel.FindControl<SymbolIcon>("ImportResultStatusIcon")!.Kind);
            var reasons = panel.FindControl<TextBlock>("ImportResultSkippedDetails")!;
            Assert.True(reasons.IsEffectivelyVisible);
            Assert.Equal(string.Join(Environment.NewLine,
                string.Format(culture, catalog.Get(CommonStringKeys.ImportResultSkippedDuplicateEntries, culture), 2),
                string.Format(culture, catalog.Get(CommonStringKeys.ImportResultSkippedExistingConflicts, culture), 1),
                string.Format(culture, catalog.Get(CommonStringKeys.ImportResultSkippedByReview, culture), 2)), reasons.Text);
            var scroll = panel.FindControl<ScrollViewer>("ImportResultScroll")!;
            Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
            if (height <= 340) Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = dialog.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(directory, $"desktop-import-result-{width}-{height}.png"), new PngBitmapEncoderOptions());
            }
            scroll.ScrollToEnd();
            dialog.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var reasonsOrigin = reasons.TranslatePoint(default, scroll)!.Value;
            Assert.InRange(reasonsOrigin.Y, -1, scroll.Viewport.Height - reasons.Bounds.Height + 1);
            var close = panel.FindControl<Button>("ImportResultCloseButton")!;
            var closeOrigin = close.TranslatePoint(default, dialog)!.Value;
            Assert.InRange(closeOrigin.Y, 0, dialog.Bounds.Height - close.Bounds.Height + 1);
            Assert.True(close.Bounds.Height >= 48);
            Assert.Equal(VerticalAlignment.Center, close.VerticalContentAlignment);

            owner.Width = 360;
            owner.Height = 320;
            owner.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            AssertProportionalSize(dialog, owner);
            Assert.Equal(2, metrics.Columns);
            Assert.InRange(close.TranslatePoint(default, dialog)!.Value.Y, 0, dialog.Bounds.Height - close.Bounds.Height + 1);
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

    private static void AssertProportionalSize(Window dialog, Window owner)
    {
        Assert.InRange(dialog.ClientSize.Width, Math.Min(520, owner.ClientSize.Width * 0.8) - 1,
            owner.ClientSize.Width * 0.8 + 1);
        Assert.InRange(dialog.ClientSize.Height, 48, owner.ClientSize.Height * 0.8 + 1);
    }
}
