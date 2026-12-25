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
    [InlineData(360, 320, "de", true)]
    [InlineData(360, 320, "es", false)]
    [InlineData(360, 320, "fr", false)]
    [InlineData(360, 320, "zh-Hans", true)]
    [InlineData(380, 490, "en", false)]
    [InlineData(900, 760, "fr", false)]
    [InlineData(420, 320, "de", true, true)]
    [InlineData(900, 760, "de", true, false, true)]
    [InlineData(900, 760, "de", false, false, true)]
    [InlineData(360, 190, "de", true)]
    [InlineData(900, 190, "de", true)]
    public async Task DesktopImportResult_ShowsFullSummaryAndCloseWithoutScrolling(
        int width, int height, string locale, bool dark, bool qrBatch = false, bool success = false)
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
        ImportResultWindow? dialog = null;
        try
        {
            owner.Show();
            var showing = dialogs.ShowImportResultAsync(result, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            dialog = Assert.IsType<ImportResultWindow>(windows.CurrentActivationTarget);
            Assert.IsType<BlurEffect>(ownerContent.Effect);
            Assert.NotSame(originalEffect, ownerContent.Effect);
            dialog.RequestedThemeVariant = theme;
            dialog.UpdateLayout();
            AssertProportionalWidth(dialog, owner);
            if (height >= 320)
                Assert.InRange(dialog.ClientSize.Height, 48, owner.ClientSize.Height + 1);
            else
                Assert.True(dialog.ClientSize.Height > owner.ClientSize.Height * 0.8);
            var metrics = Assert.Single(dialog.GetVisualDescendants().OfType<UniformGrid>());
            Assert.Equal(3, metrics.Columns);
            Assert.Equal(6, metrics.Children.Count);
            Assert.Equal(success ? new[] { "42", "0", "0", "0", "1", "0" } : new[] { "12", "3", "2", "4", "5", "1" },
                metrics.Children.Select(cell => cell.GetVisualDescendants().OfType<TextBlock>().Last().Text));
            Assert.All(metrics.Children, cell => Assert.True(Assert.Single(cell.GetVisualDescendants().OfType<SymbolIcon>()).IsEffectivelyVisible));
            Assert.Equal(success ? SymbolIconKind.Check : SymbolIconKind.Warning,
                dialog.FindControl<SymbolIcon>("ImportResultStatusIcon")!.Kind);
            Assert.Empty(dialog.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Empty(dialog.GetVisualDescendants().OfType<ScrollBar>());
            var subtitle = dialog.FindControl<TextBlock>("ImportResultSubtitle")!;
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
            var close = dialog.FindControl<Button>("ImportResultCloseButton")!;
            AssertContentFits(dialog, metrics, close);
            Assert.True(close.Bounds.Height >= 48);
            Assert.IsAssignableFrom<ILinearGradientBrush>(close.Background);
            AssertCloseContentCentered(dialog, close);

            owner.Width = 360;
            owner.Height = 320;
            owner.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            AssertProportionalWidth(dialog, owner);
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
            Assert.All(card.GetVisualDescendants().OfType<TextBlock>(), label => AssertInsideContainer(card, label));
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

    private static void AssertProportionalWidth(Window dialog, Window owner)
    {
        Assert.InRange(dialog.ClientSize.Width, Math.Min(520, owner.ClientSize.Width * 0.8) - 1,
            owner.ClientSize.Width * 0.8 + 1);
    }
}
