using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(360, 640, "en", false, 10, 0, 3)]
    [InlineData(430, 720, "de", true, 10, 2, 3)]
    [InlineData(640, 800, "es", true, 10, 0, 6)]
    [InlineData(360, 320, "fr", false, 0, 0, 3)]
    public async Task QrImportResult_ShowsLocalizedCountsAndStatusInResponsiveDialog(
        int width, int height, string culture, bool dark, int added, int failed, int columns)
    {
        const string payload = "otpauth-migration://offline?data=synthetic";
        var scanner = new Mock<IMobileQrScanner>();
        scanner.Setup(service => service.PickImageAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        var validator = new Mock<IQrPayloadValidator>();
        validator.Setup(service => service.Validate(payload))
            .Returns(new QrPayloadValidationResult(true, "Synthetic", "Test", QrPayloadKind.GoogleAuthenticatorMigration, 10));
        var importer = new Mock<IQrAccountImportService>();
        importer.Setup(service => service.ImportWithConflictResolutionAsync(payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(QrAccountImportStatus.BulkImported,
                Guid.NewGuid(), "Synthetic", "Test", AddedCount: added, DuplicateCount: 3, FailedCount: failed)));
        var context = CreateContext(culture: culture, qrScanner: scanner.Object, qrValidator: validator.Object, qrImport: importer.Object);
        await context.Model.InitializeAsync();
        await context.Model.ShowSettingsAsync();
        await context.Model.ImportQrImageAsync();
        scanner.Verify(service => service.ScanAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(context.Model.IsQrImportResultVisible);
        Assert.True(context.Model.IsBulkQrImportResult);
        Assert.False(context.Model.IsFileImportResult);
        var strings = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
        Assert.Equal(strings.Get(failed > 0 ? MobileStringKeys.QrResultFailures
            : added > 0 ? MobileStringKeys.QrResultSaved : MobileStringKeys.QrResultNoChanges),
            context.Model.QrImportResultSubtitle);

        var view = CreateView(context.Model);
        var window = new Window
        {
            Width = width, Height = height, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        { Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml") });
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var surface = Assert.Single(view.GetVisualDescendants().OfType<Border>(), control => control.Name == "ImportResultDialogSurface");
            Assert.Equal(window.ActualThemeVariant, surface.ActualThemeVariant);
            Assert.True(surface.TryFindResource("BrushSurface", window.ActualThemeVariant, out var surfaceBrush));
            Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(surfaceBrush).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(surface.Background).Color);
            var qrResult = Assert.Single(surface.GetVisualDescendants().OfType<TOTP.Avalonia.Mobile.Views.QrImportResultContent>());
            Assert.DoesNotContain(qrResult.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>(),
                path => !path.GetVisualAncestors().OfType<SymbolIcon>().Any());
            var summary = Assert.Single(qrResult.GetVisualDescendants().OfType<Border>(), border => border.Name == "QrResultSummary");
            Assert.True(summary.TryFindResource("BrushSurfaceAlternate", window.ActualThemeVariant, out var summaryBrush));
            Assert.Same(summaryBrush, summary.Background);
            var icon = Assert.Single(surface.GetVisualDescendants().OfType<SymbolIcon>(), control => control.Name == "QrResultStatusIcon");
            Assert.Equal(failed > 0 ? SymbolIconKind.Warning : added > 0 ? SymbolIconKind.Check : SymbolIconKind.Information, icon.Kind);
            var metrics = Assert.Single(surface.GetVisualDescendants().OfType<UniformGrid>(), control => control.Name == "QrResultMetricsGrid");
            Assert.Equal(columns, metrics.Columns);
            Assert.Equal(6, metrics.Children.Count);
            var labels = new[]
            {
                MobileStringKeys.QrResultAdded, MobileStringKeys.QrResultUpdated, MobileStringKeys.QrResultKeptBoth,
                MobileStringKeys.QrResultUnchanged, MobileStringKeys.QrResultSkipped, MobileStringKeys.QrResultFailed
            };
            var counts = new[] { added, 0, 0, 3, 0, failed };
            for (var i = 0; i < metrics.Children.Count; i++)
            {
                var cell = metrics.Children[i];
                var text = cell.GetVisualDescendants().OfType<TextBlock>().ToArray();
                Assert.Equal(strings.Get(labels[i]), text[0].Text);
                Assert.Equal(counts[i].ToString("N0", strings.Culture), text[1].Text);
                Assert.All(text, item =>
                {
                    Assert.True(item.Bounds.Width >= item.TextLayout.Width - 1);
                    Assert.True(item.Bounds.Height >= item.TextLayout.Height - 1);
                });
            }

            var close = Assert.Single(surface.GetVisualDescendants().OfType<Button>());
            Assert.Equal(VerticalAlignment.Center, close.VerticalContentAlignment);
            Assert.True(close.Bounds.Height >= 48);
            var y = close.TranslatePoint(default, window)!.Value.Y;
            Assert.InRange(y, 0, height - close.Bounds.Height + 1);
            Assert.Equal(strings.Get(MobileStringKeys.Close), Assert.Single(close.GetVisualDescendants().OfType<TextBlock>()).Text);

            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } preview)
            {
                Directory.CreateDirectory(preview);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(preview, $"qr-result-{culture}-{width}.png"), new PngBitmapEncoderOptions());
            }

            if (height < 400)
            {
                var body = Assert.Single(surface.GetVisualDescendants().OfType<ScrollViewer>());
                body.ScrollToEnd();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var lastCount = metrics.Children[^1].GetVisualDescendants().OfType<TextBlock>().Last();
                var lastY = lastCount.TranslatePoint(default, body)!.Value.Y;
                Assert.InRange(lastY, 0, body.Bounds.Height - lastCount.Bounds.Height + 1);
            }

            close.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(context.Model.IsQrImportResultVisible);
            Assert.Empty(context.Model.QrImportMetrics);
        }
        finally { window.Close(); }
    }
}
