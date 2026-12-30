using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class MainWindowSmokeTests
{
    [AvaloniaTheory]
    [InlineData(1080, 680, "en", false)]
    [InlineData(1080, 680, "es", true)]
    [InlineData(720, 500, "de", false, 1.25)]
    [InlineData(720, 500, "fr", true, 1.5)]
    [InlineData(936, 420, "es", true, 2)]
    [InlineData(720, 420, "es", false)]
    [InlineData(600, 420, "es", false)]
    [InlineData(600, 680, "zh-Hans", true)]
    public async Task DesktopOnboardingComposition_GroupsVisibleCopyAndAnchorsFeatureControls(
        int width, int height, string culture, bool dark, double scale = 1)
    {
        var window = new OnboardingWindow();
        using var flags = new AvaloniaLanguageFlagProvider();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog(), flags);
        localization.ApplyCulture(culture);
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        using var accounts = new AccountListViewModel(Mock.Of<IAccountManager>(), Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(), Mock.Of<IAccountQrCodeService>(),
            Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences, AvaloniaStartupOutcome.ReadyForPasswordSetup);
        await shell.InitializeAsync();
        if (dark) shell.OnboardingDarkTheme = true;
        else shell.OnboardingLightTheme = true;
        window.DataContext = shell;

        try
        {
            window.Show();
            if (scale != 1) window.SetRenderScaling(scale);
            window.MinWidth = Math.Min(window.MinWidth, width);
            window.MinHeight = Math.Min(window.MinHeight, height);
            window.Height = height;
            window.Width = width;
            var body = Named<ScrollViewer>(window, "OnboardingBodyScroll");
            var navigation = Named<Grid>(window, "OnboardingNavigation");
            string[] pages = ["OnboardingAddPage", "OnboardingOrganizePage", "OnboardingSecurityPage", "OnboardingAppearancePage"];
            double? firstFeatureTop = null;
            double? headingTop = null;
            double? singleLineDescriptionTop = null;
            double? navigationTop = null;
            double? viewportHeight = null;
            for (var step = 0; step < pages.Length; step++)
            {
                shell.SelectOnboardingStepCommand.Execute(step);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var page = Named<StackPanel>(window, pages[step]);
                LocalizedButtonAssertions.Check(window, culture);
                var heading = FindCopy("onboarding-heading");
                var description = FindCopy("onboarding-subtitle");
                var titleTop = TopOf(heading);
                headingTop ??= titleTop;
                Assert.Equal(headingTop.Value, titleTop, tolerance: 1);
                navigationTop ??= TopOf(navigation);
                viewportHeight ??= body.Viewport.Height;
                Assert.Equal(navigationTop.Value, TopOf(navigation), tolerance: 1);
                Assert.Equal(viewportHeight.Value, body.Viewport.Height, tolerance: 1);
                Assert.True(heading.Bounds.Height >= heading.TextLayout.Height - 1);
                if (description.IsEffectivelyVisible)
                {
                    var descriptionTop = TopOf(description);
                    var gap = descriptionTop - titleTop - heading.TextLayout.Height;
                    Assert.InRange(gap, 4, 24);
                    Assert.True(description.Bounds.Height >= description.TextLayout.Height - 1);
                    if (step < 3 && heading.TextLayout.TextLines.Count == 1)
                    {
                        singleLineDescriptionTop ??= descriptionTop;
                        Assert.Equal(singleLineDescriptionTop.Value, descriptionTop, tolerance: 1);
                    }
                }

                if (step < 3)
                {
                    var next = Named<Button>(window, "NextOnboardingButton");
                    var caption = Assert.Single(next.GetVisualDescendants().OfType<StableLocalizedTextBlock>());
                    var arrow = Assert.Single(next.GetVisualDescendants().OfType<SymbolIcon>());
                    var captionOrigin = caption.TranslatePoint(default, next)!.Value.X;
                    var captionRight = captionOrigin + (caption.Bounds.Width + caption.TextLayout.Width) / 2;
                    var halfArrowWidth = arrow.Bounds.Width / 2;
                    var arrowCenter = arrow.TranslatePoint(new Point(halfArrowWidth, 0), next)!.Value.X;
                    Assert.InRange(arrowCenter - halfArrowWidth - captionRight, 7, 11);
                    foreach (var label in page.GetVisualDescendants().OfType<TextBlock>()
                        .Where(text => text.Classes.Contains("onboarding-feature-title")))
                        LocalizedButtonAssertions.FitsWithoutSplittingWords(label, $"{width} DIP {culture}");
                    var firstFeature = page.GetVisualDescendants().OfType<Border>()
                        .First(card => card.Classes.Contains("onboarding-feature"));
                    var featureTop = TopOf(firstFeature);
                    firstFeatureTop ??= featureTop;
                    Assert.Equal(firstFeatureTop.Value, featureTop, tolerance: 1);
                    var spaceBelowCopy = featureTop - TopOf(description) - description.TextLayout.Height;
                    if (width == 1080)
                        Assert.InRange(spaceBelowCopy, 0, 52);
                    else
                        Assert.True(spaceBelowCopy >= 0);
                    if (width == 720 && height == 500)
                        Assert.True(featureTop + firstFeature.Bounds.Height <= TopOf(body) + body.Viewport.Height + 1,
                            $"Step {step + 1} first feature extends past the initial viewport.");
                }

                if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
                {
                    Directory.CreateDirectory(directory);
                    window.CaptureRenderedFrame()?.Dispose();
                    await WaitUntilAsync(() => page.Opacity >= .999);
                    var name = $"onboarding-{width}x{height}-{culture}-{(dark ? "dark" : "light")}-step-{step + 1}";
                    SaveFrame(name);
                    if (body.Extent.Height > body.Viewport.Height + 1)
                    {
                        if (step == 3)
                        {
                            Named<ToggleSwitch>(window, "OnboardingNextTokenSwitch").BringIntoView();
                            Dispatcher.UIThread.RunJobs();
                            window.UpdateLayout();
                            SaveFrame(name + "-options");
                        }
                        body.ScrollToEnd();
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                        SaveFrame(name + "-scrolled");
                        body.ScrollToHome();
                    }

                    void SaveFrame(string fileName)
                    {
                        using var frame = window.CaptureRenderedFrame();
                        Assert.NotNull(frame);
                        frame.Save(System.IO.Path.Combine(directory, fileName + ".png"), new PngBitmapEncoderOptions());
                    }
                }

                TextBlock FindCopy(string styleClass) => Assert.Single(page.GetVisualDescendants().OfType<TextBlock>(),
                    text => text.Classes.Contains(styleClass));
                double TopOf(Control control) => control.TranslatePoint(default, window)!.Value.Y;
            }
        }
        finally { window.Close(); }
    }
}
