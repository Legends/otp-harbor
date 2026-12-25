using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using SkiaSharp;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Localization;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(360, 640, "en", false, 1200)]
    [InlineData(430, 800, "de", true, 1200)]
    [InlineData(360, 580, "fr", true, 1200)]
    [InlineData(430, 720, "es", false, 1200)]
    [InlineData(360, 320, "de", false, 1234567)]
    [InlineData(360, 320, "fr", true, 1234567)]
    [InlineData(360, 320, "zh-Hans", false, 1234567)]
    [InlineData(430, 800, "zh-Hans", true, 1200)]
    public async Task FileImportResult_RendersStructuredLocalizedCountsAndReachableDone(
        int width, int height, string culture, bool dark, int added)
    {
        var documents = new Mock<IMobileDocumentService>();
        documents.Setup(service => service.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "synthetic.txt"));
        var exports = new Mock<IExportService>();
        exports.Setup(service => service.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { new(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP", "test") }));
        var imports = new Mock<IAccountImportService>();
        imports.Setup(service => service.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new AccountImportOutcome(AccountImportStatus.Completed, added + 2, 35, 7)
            {
                KeptBoth = 2, Unchanged = 4, SkippedDuplicateEntries = 3
            }));
        var context = CreateContext(culture: culture, documents: documents, exports: exports, imports: imports);
        context.Settings.Setup(service => service.SaveAsync()).ReturnsAsync(Result.Ok());
        await context.Model.InitializeAsync();
        await context.Model.ShowSettingsAsync();
        await context.Model.ImportAccountFileAsync();
        Assert.True(context.Model.IsImportResultVisible);
        var view = CreateView(context.Model);
        var window = new Window { Width = width, Height = height, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        { Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml") });
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var surface = Assert.Single(view.GetVisualDescendants().OfType<Border>(), control => control.Name == "ImportResultDialogSurface");
            Assert.InRange(surface.Bounds.Width, 0, view.Bounds.Width * 0.9 + 1);
            Assert.InRange(surface.Bounds.Height, 0, view.Bounds.Height * 0.9 + 1);
            var title = Assert.Single(surface.GetVisualDescendants().OfType<TextBlock>(), control => control.Name == "ImportResultTitle");
            Assert.Equal(16, title.FontSize);
            Assert.Equal(view.FontFamily, title.FontFamily);
            var summary = Assert.Single(surface.GetVisualDescendants().OfType<Border>(), control => control.Name == "ImportResultSummary");
            var done = Assert.Single(surface.GetVisualDescendants().OfType<Button>(), button => button.Name == "ImportResultCloseButton");
            var doneOrigin = done.TranslatePoint(default, window)!.Value;
            Assert.InRange(doneOrigin.Y, 0, height - done.Bounds.Height);
            Assert.True(done.Bounds.Height >= 48);
            Assert.True(done.Bounds.Width >= summary.Bounds.Width - 1);
            Assert.Equal(VerticalAlignment.Center, done.VerticalContentAlignment);
            var doneLabel = Assert.Single(done.GetVisualDescendants().OfType<TextBlock>());
            Assert.Equal(context.Model.ImportResult!.CloseText, doneLabel.Text);
            Assert.Single(surface.GetVisualDescendants().OfType<ImportResultPanel>());
            var metrics = Assert.Single(summary.GetVisualDescendants().OfType<UniformGrid>());
            var expected = new[] { added.ToString("N0", CultureInfo.GetCultureInfo(culture)), "35", "2", "4", "3", "0" };
            Assert.Equal(6, metrics.Children.Count);
            for (var index = 0; index < expected.Length; index++)
            {
                var cell = metrics.Children[index].GetVisualDescendants().OfType<TextBlock>().ToArray();
                Assert.Equal(context.Model.ImportResult!.Metrics[index].Label, cell[0].Text);
                Assert.Equal(expected[index], cell[1].Text);
                Assert.All(cell, text =>
                {
                    Assert.True(text.Bounds.Width >= text.TextLayout.Width - 1);
                    Assert.True(text.Bounds.Height >= text.TextLayout.Height - 1);
                });
            }
            var body = Assert.Single(surface.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Equal(ScrollBarVisibility.Hidden, body.VerticalScrollBarVisibility);
            body.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var lastCount = metrics.Children[^1].GetVisualDescendants().OfType<TextBlock>().Last();
            var lastOrigin = lastCount.TranslatePoint(default, body)!.Value;
            Assert.True(lastOrigin.Y >= 0 && lastOrigin.Y + lastCount.Bounds.Height <= body.Bounds.Height + 1);
            var details = Assert.Single(surface.GetVisualDescendants().OfType<TextBlock>(), control => control.Name == "ImportResultSkippedDetails");
            var locale = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(string.Format(locale, new LocalizationCatalog().Get(CommonStringKeys.ImportResultSkippedDuplicateEntries, locale), 3), details.Text);
            var detailsOrigin = details.TranslatePoint(default, body)!.Value;
            Assert.InRange(detailsOrigin.Y, 0, body.Viewport.Height - details.Bounds.Height + 1);
            body.ScrollToHome();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var encoded = new MemoryStream();
            frame.Save(encoded, new PngBitmapEncoderOptions());
            using var pixels = SKBitmap.Decode(encoded.ToArray());
            AssertRenderedInk(doneLabel, window, pixels);
            if (height >= 580)
            {
                foreach (var text in summary.GetVisualDescendants().OfType<TextBlock>())
                    AssertRenderedInk(text, window, pixels);
            }
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } preview)
            {
                Directory.CreateDirectory(preview);
                frame.Save(Path.Combine(preview, $"import-result-{culture}-{height}.png"), new PngBitmapEncoderOptions());
            }
            var nextCulture = culture == "en" ? "de" : "en";
            await context.Model.SelectLanguageAsync(nextCulture);
            window.UpdateLayout();
            Assert.Equal(nextCulture, context.Preferences.CultureName);
            Dispatcher.UIThread.RunJobs();
            var firstMetric = metrics.Children[0].GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Equal(added.ToString("N0", CultureInfo.GetCultureInfo(nextCulture)), firstMetric[1].Text);
            Assert.Equal(new LocalizationCatalog().Get(CommonStringKeys.ImportResultAdded, CultureInfo.GetCultureInfo(nextCulture)), firstMetric[0].Text);
            Assert.Equal(context.Model.ImportResult!.CloseText, doneLabel.Text);
            done.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(context.Model.IsImportResultVisible);
            Assert.Null(context.Model.ImportResult);
        }
        finally { window.Close(); }
    }
}
