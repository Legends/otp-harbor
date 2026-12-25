using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
    [InlineData(360, 320, 3, "de")]
    [InlineData(360, 320, 3, "es")]
    [InlineData(360, 320, 3, "fr")]
    [InlineData(360, 320, 3, "zh-Hans")]
    [InlineData(380, 490, 3, "en")]
    [InlineData(384, 340, 3, "de")]
    [InlineData(900, 760, 6, "fr")]
    [InlineData(420, 320, 3, "de", true)]
    public async Task DesktopImportResult_ShowsFullSummaryAndCloseWithoutScrolling(
        int width, int height, int columns, string locale, bool qrBatch = false)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var catalog = new LocalizationCatalog();
        var result = new ImportResultPresentation(new ImportResultSummary(12, 3, 2, 4, 5, 1)
        {
            SkippedDuplicateEntries = 2,
            SkippedExistingConflicts = 1,
            SkippedByReview = 2,
            IsQr = qrBatch,
            Batch = qrBatch ? 1 : 0,
            TotalBatches = qrBatch ? 2 : 0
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
            Assert.Equal(SymbolIconKind.Warning, panel.FindControl<SymbolIcon>("ImportResultStatusIcon")!.Kind);
            Assert.Empty(panel.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Empty(panel.GetVisualDescendants().OfType<ScrollBar>());
            Assert.False(panel.FindControl<TextBlock>("ImportResultSkippedDetails")!.IsEffectivelyVisible);
            var subtitle = Assert.Single(panel.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Classes.Contains("desktop-import-result-subtitle"));
            Assert.Equal(qrBatch
                ? string.Format(culture, catalog.Get(CommonStringKeys.ImportResultNextBatch, culture), 1, 2)
                : catalog.Get(CommonStringKeys.ImportResultFailures, culture), subtitle.Text);
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = dialog.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(directory, $"desktop-import-result-{width}-{height}-{locale}.png"), new PngBitmapEncoderOptions());
            }
            AssertContentFits(dialog, panel);
            var close = panel.FindControl<Button>("ImportResultCloseButton")!;
            Assert.True(close.Bounds.Height >= 48);
            AssertCloseContentCentered(dialog, close);

            owner.Width = 360;
            owner.Height = 320;
            owner.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            AssertProportionalSize(dialog, owner);
            Assert.Equal(3, metrics.Columns);
            AssertContentFits(dialog, panel);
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

    private static void AssertContentFits(Window dialog, ImportResultPanel panel)
    {
        Assert.All(panel.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible), label =>
        {
            Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1, label.Text);
            Assert.True(label.TextLayout.Height <= label.Bounds.Height + 1, label.Text);
            AssertInsideDialog(dialog, label);
        });
        var body = panel.GetVisualDescendants().OfType<ContentControl>()
            .Single(control => control.Classes.Contains("import-result-body"));
        var summary = panel.FindControl<Border>("ImportResultSummary")!;
        var close = panel.FindControl<Button>("ImportResultCloseButton")!;
        AssertInsideDialog(dialog, summary);
        AssertInsideDialog(dialog, close);
        var summaryBottom = summary.TranslatePoint(default, body)!.Value.Y + summary.Bounds.Height;
        Assert.True(summaryBottom <= body.Bounds.Height + 1,
            $"Summary bottom: {summaryBottom}, available height: {body.Bounds.Height}");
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

    private static void AssertProportionalSize(Window dialog, Window owner)
    {
        Assert.InRange(dialog.ClientSize.Width, Math.Min(520, owner.ClientSize.Width * 0.8) - 1,
            owner.ClientSize.Width * 0.8 + 1);
        Assert.InRange(dialog.ClientSize.Height, 48, owner.ClientSize.Height * 0.8 + 1);
    }
}
