using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Mobile.Views;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Enums;
using TOTP.Core.Services.Interfaces;
using TOTP.Localization;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(360, "de", true)]
    [InlineData(390, "fr", true)]
    [InlineData(430, "es", true)]
    [InlineData(360, "zh-Hans", true)]
    [InlineData(360, "de", false)]
    public async Task MobileOnboarding_TappingALanguageUpdatesTheCurrentSlide(int width, string culture, bool saveSucceeds)
    {
        var context = CreateContext(configured: false);
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
        var saved = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Settings.Setup(settings => settings.SaveAsync()).Returns(saved.Task);
        var mainView = CreateView(context.Model);
        var window = new Window { Width = width, Height = 640, Content = mainView };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });

        try
        {
            window.Show();
            await context.Model.InitializeAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var onboarding = Assert.Single(mainView.GetVisualDescendants().OfType<MobileOnboardingView>());
            var heading = onboarding.FindControl<StackPanel>("OnboardingAddPage")!.Children.OfType<TextBlock>().Single();
            var picker = onboarding.FindControl<ComboBox>("OnboardingLanguagePicker")!;
            Assert.Equal("Adding accounts", heading.Text);
            context.Model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MobileShellViewModel.SelectedLanguage) && saved.Task.IsCompleted)
                    finished.TrySetResult();
            };

            TapLanguageControl(picker);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(picker.IsDropDownOpen);
            var popup = Assert.Single(picker.GetVisualDescendants().OfType<Popup>());
            var menu = Assert.IsAssignableFrom<Control>(popup.Child);
            var option = Assert.Single(menu.GetVisualDescendants().OfType<ComboBoxItem>(),
                item => item.Content is MobileLanguageOption choice && choice.CultureName == culture);
            var flag = Assert.Single(option.GetVisualDescendants().OfType<LanguageFlagImage>());
            TapLanguageControl(flag);

            Assert.False(picker.IsDropDownOpen);
            Assert.Equal("Adding accounts", heading.Text);
            context.Settings.Verify(settings => settings.SaveAsync(), Times.Never);
            Dispatcher.UIThread.RunJobs();

            context.Settings.Verify(settings => settings.SaveAsync(), Times.Once);
            Assert.False(context.Model.IsBusy);
            Assert.True(context.Model.NextOnboardingCommand.CanExecute(null));
            Assert.Equal(catalog.Get(MobileStringKeys.OnboardingAddTitle), heading.Text);
            Assert.False(picker.IsDropDownOpen);
            saved.SetResult(saveSucceeds ? Result.Ok() : Result.Fail("Synthetic preference write failure"));
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

            Assert.Equal(culture, context.Preferences.CultureName);
            Assert.Equal(0, context.Model.OnboardingSlideIndex);
            Assert.Equal(catalog.Get(MobileStringKeys.OnboardingAddTitle), heading.Text);
            Assert.Equal(culture, Assert.IsType<MobileLanguageOption>(picker.SelectedItem).CultureName);
            var banner = Assert.Single(onboarding.GetVisualDescendants().OfType<NotificationBanner>());
            Assert.Equal(!saveSucceeds, banner.IsEffectivelyVisible);
            if (!saveSucceeds)
                Assert.Equal(catalog.Get(MobileStringKeys.LanguageSaveFailed), banner.Text);
        }
        finally
        {
            saved.TrySetResult(Result.Ok());
            window.Close();
        }
    }

    private static void TapLanguageControl(Control target)
    {
        var root = TopLevel.GetTopLevel(target)!;
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), root)!.Value;
        using var finger = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, true);
        target.RaiseEvent(new PointerPressedEventArgs(target, finger, root, point, 1,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        target.RaiseEvent(new PointerReleasedEventArgs(target, finger, root, point, 2,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
    }

    [AvaloniaTheory]
    [InlineData(320, 420, "de", true)]
    [InlineData(360, 640, "fr", false)]
    [InlineData(390, 740, "en", false)]
    [InlineData(390, 740, "en", true)]
    [InlineData(430, 740, "es", true)]
    [InlineData(360, 640, "zh-CN", false)]
    public async Task MobileOnboarding_FitsNavigationAndOnlyPreferencesAreInteractive(
        double width, double height, string culture, bool dark)
    {
        var layout = new Mock<IMobileAccountLayoutPreference>();
        layout.Setup(preference => preference.ReadExpandedAsync()).ReturnsAsync(true);
        var savingCompact = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var savingExpanded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        layout.Setup(preference => preference.SaveExpandedAsync(false)).Returns(savingCompact.Task);
        layout.Setup(preference => preference.SaveExpandedAsync(true)).Returns(savingExpanded.Task);
        var theme = dark ? AppThemePreference.Dark : AppThemePreference.Light;
        var appearance = new Mock<IAppearanceSettingsService>();
        appearance.SetupGet(settings => settings.ThemePreference).Returns(() => theme);
        appearance.Setup(settings => settings.SetThemePreferenceAsync(AppThemePreference.System, It.IsAny<CancellationToken>()))
            .Callback(() => theme = AppThemePreference.System).ReturnsAsync(Result.Ok());
        var context = CreateContext(configured: false, culture: culture, accountLayoutPreference: layout.Object,
            appearance: appearance.Object);
        context.Settings.Setup(settings => settings.SaveAsync()).ReturnsAsync(Result.Ok());
        var mainView = CreateView(context.Model);
        var window = new Window
        {
            Width = width, Height = height, Content = mainView,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            await context.Model.InitializeAsync();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var onboarding = Assert.Single(mainView.GetVisualDescendants().OfType<MobileOnboardingView>());
            Assert.True(onboarding.IsEffectivelyVisible);
            var languagePicker = onboarding.FindControl<ComboBox>("OnboardingLanguagePicker")!;
            Assert.True(languagePicker.IsEffectivelyVisible);
            Assert.True(languagePicker.Bounds.Height >= 44);
            Assert.Equal(LocalizationCulture.Resolve(culture).Name, context.Model.SelectedLanguage.CultureName);
            var selectedFlag = Assert.Single(languagePicker.GetVisualDescendants().OfType<LanguageFlagImage>(),
                flag => flag.IsEffectivelyVisible);
            Assert.Equal(context.Model.SelectedLanguage.CultureName, selectedFlag.CultureName);
            Assert.NotNull(selectedFlag.Source);
            if (culture == "zh-CN")
            {
                Assert.Equal("添加账户", context.Model.OnboardingAddAccountsTitleText);
                Assert.Equal("简体中文", context.Model.SelectedLanguage.DisplayName);
                Assert.Equal("简体中文", AutomationProperties.GetName(selectedFlag));
                languagePicker.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();
                var popup = Assert.Single(languagePicker.GetVisualDescendants().OfType<Popup>());
                var menu = Assert.IsAssignableFrom<Control>(popup.Child);
                var optionFlags = menu.GetVisualDescendants().OfType<LanguageFlagImage>().ToArray();
                Assert.Equal(context.Model.Languages.Select(option => option.CultureName), optionFlags.Select(flag => flag.CultureName));
                Assert.All(optionFlags, flag => Assert.NotNull(flag.Source));
                var options = menu.GetVisualDescendants().OfType<ComboBoxItem>().ToArray();
                Assert.Equal(new[] { "English", "Deutsch", "Français", "Español", "简体中文" },
                    options.Select(AutomationProperties.GetName));
                Assert.All(options, option => Assert.True(option.Bounds.Height >= 44));
                Assert.Empty(menu.GetVisualDescendants().OfType<TextBlock>());
                languagePicker.IsDropDownOpen = false;

                context.Model.SelectOnboardingStepCommand.Execute(3);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var appearancePage = Assert.Single(onboarding.GetVisualDescendants().OfType<ScrollViewer>(),
                    scroll => scroll.IsEffectivelyVisible);
                var appearanceHeading = Assert.Single(appearancePage.GetVisualDescendants().OfType<TextBlock>(),
                    text => text.Classes.Contains("heading"));
                var previewTitle = onboarding.FindControl<TextBlock>("OnboardingPreviewAccountTitle")!;
                Assert.Equal("外观", appearanceHeading.Text);
                Assert.Equal("示例账户", previewTitle.Text);
                Assert.Equal(new[] { "项目", "共享" }, context.Model.OnboardingExampleGroups.Skip(3).Select(group => group.Title));
                languagePicker.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(3, context.Model.OnboardingSlideIndex);
                Assert.Equal("Appearance", appearanceHeading.Text);
                Assert.Equal("Adding accounts", context.Model.OnboardingAddAccountsTitleText);
                Assert.Equal("Demo account", previewTitle.Text);
                Assert.Equal(new[] { "Projects", "Shared" }, context.Model.OnboardingExampleGroups.Skip(3).Select(group => group.Title));
                languagePicker.SelectedIndex = 4;
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(3, context.Model.OnboardingSlideIndex);
                Assert.Equal("外观", appearanceHeading.Text);
                Assert.Equal("添加账户", context.Model.OnboardingAddAccountsTitleText);
                Assert.Equal("示例账户", previewTitle.Text);
                Assert.Equal("zh-Hans", context.Preferences.CultureName);
            }
            Assert.Equal(Color.Parse(dark ? "#0B1724" : "#F5F9FC"), Assert.IsAssignableFrom<ISolidColorBrush>(onboarding.Background).Color);
            var steps = onboarding.FindControl<Grid>("OnboardingSteps")!;
            var headings = new[] { context.Model.OnboardingAddAccountsTitleText, context.Model.OnboardingOrganizeAccountsTitleText,
                context.Model.OnboardingProtectTitleText, context.Model.AppearanceText };
            var stepButtons = steps.Children.Cast<RadioButton>().ToArray();
            Assert.Equal(headings, stepButtons.Select(AutomationProperties.GetName));
            Assert.All(stepButtons, button => Assert.True(button.Bounds.Height >= 44));

            foreach (var index in new[] { 0, 2, 1, 3 })
            {
                var button = stepButtons[index];
                var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var page = Assert.Single(onboarding.GetVisualDescendants().OfType<ScrollViewer>(),
                    scroll => scroll.IsEffectivelyVisible);
                Assert.True(page.Bounds.Height > 0);
                Assert.True(page.Extent.Width <= page.Viewport.Width + 1);
                Assert.Equal(index, context.Model.OnboardingSlideIndex);
                Assert.Same(button, Assert.Single(stepButtons, step => step.IsChecked == true));
                var heading = Assert.Single(page.GetVisualDescendants().OfType<TextBlock>(), text => text.Classes.Contains("heading"));
                Assert.Equal(headings[index], heading.Text);
                LocalizedButtonAssertions.Check(onboarding, culture);
                Assert.True(heading.TextLayout.Width <= heading.Bounds.Width + 1);
                if (index == 3)
                {
                    var selectedTheme = Assert.Single(page.GetVisualDescendants().OfType<RadioButton>(),
                        radio => radio.Classes.Contains("theme-choice") && radio.IsChecked == true);
                    Assert.True(window.TryFindResource("BrushButtonPrimary", window.ActualThemeVariant, out var selectedThemeBrush));
                    Assert.Same(selectedThemeBrush, selectedTheme.Background);
                }
                if (index == 1)
                {
                    var organizePage = Assert.IsType<StackPanel>(page.Content);
                    var description = Assert.Single(organizePage.Children.OfType<TextBlock>(), text => text.Classes.Contains("detail"));
                    var expected = new AvaloniaStringCatalog().Get(
                        AvaloniaStringKeys.OnboardingOrganizeAccountsDescription, CultureInfo.GetCultureInfo(culture));
                    Assert.Equal(expected, description.Text);
                    Assert.True(description.TextLayout.Width <= description.Bounds.Width + 1);
                    var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
                    var groupLabels = organizePage.GetVisualDescendants().OfType<TextBlock>()
                        .Where(text => text.Classes.Contains("label")).Select(text => text.Text);
                    Assert.Contains(catalog.Get(MobileStringKeys.OnboardingSampleProjects), groupLabels);
                    Assert.Contains(catalog.Get(MobileStringKeys.OnboardingSampleShared), groupLabels);
                }
                if (width == 390 && Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
                {
                    Directory.CreateDirectory(directory);
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    frame.Save(Path.Combine(directory, $"onboarding-{(dark ? "dark" : "light")}-{index + 1}.png"), new PngBitmapEncoderOptions());
                }
                if (index is 0 or 2)
                {
                    var artwork = Assert.Single(page.GetVisualDescendants().OfType<Image>());
                    Assert.NotNull(artwork.Source);
                    Assert.InRange(artwork.Bounds.Width, page.Viewport.Width - 2, page.Viewport.Width + 1);
                }
                var interactive = page.GetVisualDescendants()
                    .OfType<Control>()
                    .Where(control => (control is Button or ToggleSwitch) && control.IsEffectivelyVisible)
                    .ToList();
                if (index == 3)
                {
                    var next = Assert.Single(interactive.OfType<ToggleSwitch>());
                    Assert.True(next.IsChecked);
                    Assert.Equal(5, interactive.OfType<RadioButton>().Count());
                    var themeOptions = interactive.OfType<RadioButton>().Where(option => option.Classes.Contains("theme-choice")).ToArray();
                    Assert.Equal(3, themeOptions.Length);
                    Assert.All(themeOptions, option => Assert.True(option.IsEnabled));
                    Assert.True(themeOptions[dark ? 1 : 0].IsChecked);
                    themeOptions[2].Command!.Execute(null);
                    Assert.True(themeOptions[2].IsChecked);
                    Assert.DoesNotContain(onboarding.GetVisualDescendants().OfType<NotificationBanner>(), banner => banner.IsEffectivelyVisible);
                    var preview = onboarding.FindControl<Border>("OnboardingAccountPreview")!;
                    var band = onboarding.FindControl<Border>("OnboardingExpandedCodeBand")!;
                    var timer = onboarding.FindControl<Grid>("OnboardingPreviewCountdown")!;
                    var identity = onboarding.FindControl<StackPanel>("OnboardingPreviewIdentity")!;
                    var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
                    var accountTitle = onboarding.FindControl<TextBlock>("OnboardingPreviewAccountTitle")!;
                    Assert.Equal(catalog.Get(MobileStringKeys.OnboardingSampleAccount), accountTitle.Text);
                    var star = onboarding.FindControl<Control>("OnboardingPreviewFavorite")!;
                    var compactCodes = onboarding.FindControl<StackPanel>("OnboardingCompactCodes")!;
                    Assert.True(band.IsEffectivelyVisible);
                    Assert.False(compactCodes.IsEffectivelyVisible);
                    Assert.True(band.TranslatePoint(default, preview)!.Value.Y >= identity.Bounds.Bottom);
                    Assert.True(timer.Bounds.Right < star.Bounds.Left + 1);
                    Assert.Contains(band.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "831 497");
                    next.IsChecked = false;
                    Assert.False(context.Model.ShowNextToken);
                    Assert.DoesNotContain(preview.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "831 497");
                    await ChangeLayoutAsync(false, savingCompact);
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(context.Model.UseCompactAccountLayout);
                    Assert.True(compactCodes.IsEffectivelyVisible);
                    Assert.False(band.IsEffectivelyVisible);
                    Assert.True(star.Bounds.Right < timer.Bounds.Left + 1);
                    Assert.True(timer.Bounds.Right < compactCodes.Bounds.Left + 1);
                    Assert.True(identity.Bounds.Width > 0);
                    Assert.True(accountTitle.TextLayout.Width <= accountTitle.Bounds.Width + 1);
                    Assert.True(compactCodes.Bounds.Right <= preview.Bounds.Width + 1);
                    next.IsChecked = true;
                    Assert.Contains(compactCodes.Children.OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "831 497");
                    await ChangeLayoutAsync(true, savingExpanded);
                    Assert.True(band.IsEffectivelyVisible);
                    Assert.False(compactCodes.IsEffectivelyVisible);

                    async Task ChangeLayoutAsync(bool expanded, TaskCompletionSource<bool> save)
                    {
                        var pending = context.Model.SelectAccountLayoutAsync(expanded);
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                        Assert.False(pending.IsCompleted);
                        Assert.True(languagePicker.IsEnabled);
                        Assert.All(themeOptions, option => Assert.True(option.IsEnabled));
                        Assert.All(stepButtons, step => Assert.True(step.IsEnabled));
                        var navigationButtons = onboarding.GetVisualDescendants().OfType<Button>()
                            .Where(button => button.IsEffectivelyVisible && button.Classes.Contains("intro-navigation"));
                        Assert.All(navigationButtons, button => Assert.True(button.IsEnabled));
                        Assert.False(context.Model.SelectCompactAccountLayoutCommand.CanExecute(null));
                        Assert.False(context.Model.SelectExpandedAccountLayoutCommand.CanExecute(null));
                        Assert.Equal(!expanded, context.Model.UseExpandedAccountLayout);
                        save.SetResult(true);
                        await pending;
                        window.UpdateLayout();
                        Assert.Equal(expanded, context.Model.UseExpandedAccountLayout);
                    }
                }
                else
                {
                    Assert.Empty(interactive);
                }

                var navigation = onboarding.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.IsEffectivelyVisible && button.Classes.Contains("intro-navigation"))
                    .ToArray();
                Assert.Equal(2, navigation.Length);
                var primary = Assert.Single(navigation, button => button.Classes.Contains("intro-primary"));
                Assert.InRange(primary.Bounds.Width, page.Viewport.Width - 1, onboarding.Bounds.Width);
                Assert.Equal(index == 3 ? context.Model.OnboardingFinishText : context.Model.OnboardingNextText,
                    Assert.IsType<TextBlock>(primary.Content).Text);
                Assert.All(navigation, button =>
                {
                    var position = button.TranslatePoint(default, onboarding)!.Value;
                    Assert.True(position.X >= 0);
                    Assert.True(position.X + button.Bounds.Width <= onboarding.Bounds.Width + 1);
                    Assert.True(position.Y + button.Bounds.Height <= onboarding.Bounds.Height + 1);
                    Assert.True(button.Bounds.Height >= 44);
                });

            }

            await context.Model.FinishOnboardingAsync();
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            Assert.False(onboarding.IsEffectivelyVisible);
            Assert.True(context.Model.IsSetupVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(320, 420, "de", true)]
    [InlineData(360, 540, "es", false)]
    [InlineData(360, 640, "zh-Hans", false)]
    [InlineData(360, 640, "fr", true)]
    [InlineData(390, 650, "en", false)]
    [InlineData(390, 740, "en", false)]
    [InlineData(430, 640, "es", false)]
    [InlineData(390, 980, "en", false)]
    [InlineData(660, 820, "de", false)]
    [InlineData(360, 300, "de", true)]
    [InlineData(740, 260, "fr", false)]
    public async Task MobileVaultSetup_FitsWithoutScrolling(
        double width, double height, string culture, bool dark)
    {
        var context = CreateContext(configured: false, culture: culture);
        var model = context.Model;
        var view = CreateView(model);
        var window = new Window
        {
            Width = width,
            Height = height,
            Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            await model.InitializeAsync();
            await model.FinishOnboardingAsync();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var setup = Assert.Single(view.GetVisualDescendants().OfType<VaultSetupView>());
            var panel = Assert.IsType<Grid>(setup.FindControl<Grid>("VaultSetupPanel"));
            var card = Assert.IsType<Border>(setup.FindControl<Border>("VaultSetupPasswordCard"));
            Assert.True(panel.IsEffectivelyVisible);
            Assert.False(view.FindControl<ScrollViewer>("MainScrollViewer")!.IsEffectivelyVisible);
            var setupOrigin = setup.TranslatePoint(default, window)!.Value;
            Assert.InRange(setupOrigin.Y + setup.Bounds.Height, height - 1, height + 1);
            Assert.DoesNotContain(setup.GetVisualDescendants().OfType<ScrollViewer>(),
                scroll => scroll.FindAncestorOfType<TextBox>() is null);
            Assert.Equal(Color.Parse(dark ? "#102131" : "#FBFDFF"),
                Assert.IsAssignableFrom<ISolidColorBrush>(card.Background).Color);
            AssertFits(card);
            LocalizedButtonAssertions.Check(setup, culture);
            if (height >= 640)
            {
                var appHeader = Assert.IsType<Border>(view.FindControl<Border>("MobileAppHeader"));
                Assert.Equal(default, appHeader.BorderThickness);
                var appTitle = Assert.Single(appHeader.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.AppTitle);
                Assert.Equal(FontWeight.Bold, appTitle.FontWeight);
                var header = Assert.Single(setup.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.SetupTitle);
                var description = Assert.Single(setup.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.SetupDescription);
                var divider = Assert.Single(setup.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.SetupExistingBackupText);
                AssertFits(header);
                AssertFits(description);
                AssertFits(divider);
                Assert.True(panel.RowDefinitions[5].ActualHeight >= panel.RowDefinitions[3].ActualHeight);
            }

            var warning = Assert.IsType<TextBlock>(setup.FindControl<TextBlock>("VaultSetupPasswordWarning"));
            Assert.Equal(model.SetupPasswordWarningText, warning.Text);
            Assert.NotNull(warning.FindAncestorOfType<Border>()?.Background);

            var fields = panel.GetVisualDescendants().OfType<RevealableSecretInput>().ToArray();
            Assert.Equal(new[] { model.NewPasswordText, model.ConfirmPasswordText }, fields.Select(field => field.AccessibleName));
            Assert.All(fields, field =>
            {
                AssertFits(field);
                SecretInputLayoutAssertions.PlaceholderFits(field);
                var input = Assert.Single(field.GetVisualDescendants().OfType<TextBox>());
                Assert.NotEqual(default, input.PasswordChar);
                Assert.True(input.Bounds.Height >= 44);
            });

            var create = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button => button.Command == model.ConfigureCommand);
            var restore = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button => button.Command == model.RestoreInitialBackupCommand);
            Assert.True(restore.IsEnabled);
            Assert.Empty(model.SetupPassword);
            Assert.True(create.TranslatePoint(default, panel)!.Value.Y < restore.TranslatePoint(default, panel)!.Value.Y);
            foreach (var button in new[] { create, restore })
            {
                AssertFits(button);
                Assert.True(button.Bounds.Height >= 44);
                Assert.All(button.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible),
                    label => Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1));
                AssertCentered(button);

                if (width == 390 && height == 650)
                {
                    var center = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
                    window.MouseMove(button.TranslatePoint(center, window)!.Value);
                    Assert.True(button.IsPointerOver);
                    AssertCentered(button);
                    Assert.True(button.Focus(NavigationMethod.Tab));
                    AssertCentered(button);
                    button.IsEnabled = false;
                    AssertCentered(button);
                    button.IsEnabled = true;
                }
            }
            var advice = Assert.Single(panel.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.SetupBackupAdviceText);
            if (setup.Bounds.Height > 320) AssertFits(advice);
            else Assert.False(advice.IsEffectivelyVisible);
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                window.MouseMove(new Point(1, 1));
                view.Focus();
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(directory, $"mobile-vault-setup-{width}-{height}.png"), new PngBitmapEncoderOptions());
            }

            if (width == 390 && height == 650)
            {
                model.SetupPassword = "synthetic input";
                window.Height = 300;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.False(advice.IsEffectivelyVisible);
                AssertFits(create);
                AssertFits(restore);
                Assert.Equal(model.SetupPassword, fields[0].Text);

                window.Height = height;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                AssertFits(advice);
                Assert.Equal(model.SetupPassword, fields[0].Text);
                model.SetupPassword = string.Empty;
            }

            void AssertFits(Control control)
            {
                Assert.True(control.IsEffectivelyVisible && control.Bounds.Height > 0);
                var location = control.TranslatePoint(default, setup)!.Value;
                Assert.InRange(location.X, -1, setup.Bounds.Width - control.Bounds.Width + 1);
                Assert.InRange(location.Y, -1, setup.Bounds.Height - control.Bounds.Height + 1);
            }

            void AssertCentered(Button button)
            {
                window.UpdateLayout();
                Assert.Equal(global::Avalonia.Layout.VerticalAlignment.Center, button.VerticalContentAlignment);
                var content = Assert.IsType<Grid>(button.Content);
                var center = (button.Bounds.Height - content.Bounds.Height) / 2;
                Assert.InRange(content.TranslatePoint(default, button)!.Value.Y, center - 1, center + 1);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
