using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;
using System.Globalization;
using System.Windows.Input;
using FluentResults;
using Moq;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Shared.Styles;
using TOTP.Avalonia.Desktop.Dialogs;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Validation;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class MainWindowSmokeTests
{
    [AvaloniaTheory]
    [InlineData(360, 540, "en", false)]
    [InlineData(380, 540, "en", false)]
    [InlineData(380, 540, "de", true)]
    [InlineData(380, 490, "en", false)]
    [InlineData(380, 490, "de", false, 2.5)]
    [InlineData(380, 490, "fr", false, 2.5)]
    [InlineData(360, 490, "es", true, 2.5)]
    [InlineData(380, 490, "zh-Hans", true, 2.5)]
    [InlineData(360, 440, "de", true)]
    [InlineData(360, 440, "fr", false)]
    [InlineData(360, 440, "es", true)]
    [InlineData(360, 390, "fr", false)]
    [InlineData(360, 320, "de", true)]
    [InlineData(860, 600, "en", false)]
    [InlineData(540, 720, "en", false)]
    [InlineData(560, 720, "de", true)]
    public async Task VaultSetup_KeepsAllContentReachableAcrossWindowSizes(
        int width, int height, string culture, bool dark, double scale = 1)
    {
        var window = new MainWindow
        {
            Width = width,
            Height = height,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
            localization.ApplyCulture(culture);
            window.Show();
            if (scale != 1) window.SetRenderScaling(scale);
            window.MinHeight = Math.Min(window.MinHeight, height);
            window.Width = width;
            window.Height = height;
            Named<Grid>(window, "StartupLoadingOverlay").IsVisible = false;
            var startupContent = Named<Grid>(window, "DesktopStartupContent");
            startupContent.Transitions = null;
            startupContent.Opacity = 1;
            Named<ScrollViewer>(window, "AuthorizationScroller").IsVisible = false;
            Named<Grid>(window, "AuthorizedShell").IsVisible = false;
            var setup = Named<VaultSetupView>(window, "VaultSetupPage");
            setup.FindControl<StackPanel>("VaultRestoreProgress")!.IsVisible = false;
            var header = setup.FindControl<Grid>("VaultSetupHeader")!;
            var card = setup.FindControl<Border>("VaultSetupPasswordCard")!;
            var form = setup.FindControl<ContentControl>("PasswordSetupForm")!;
            var passwordSetup = new PasswordSetupViewModel(Moq.Mock.Of<IAuthorizationService>(),
                new TOTP.Infrastructure.Security.PasswordValidationService(), localization);
            form.Content = passwordSetup;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var expectedSize = new Size(width, height);
            Assert.Equal(expectedSize, window.ClientSize);
            setup.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Equal(expectedSize, new Size(window.Width, window.Height));
            Assert.Equal(expectedSize, window.ClientSize);
            Assert.Equal(startupContent.Bounds.Size, setup.Bounds.Size);
            var scroll = Named<ScrollViewer>(setup, "VaultSetupScroll");
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1);
            Assert.DoesNotContain(scroll.GetVisualDescendants().OfType<ScrollBar>(),
                scrollbar => scrollbar.Orientation == Orientation.Vertical && scrollbar.IsEffectivelyVisible);
            if (height >= 490)
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 1,
                    $"Setup content height {scroll.Extent.Height} exceeds viewport height {scroll.Viewport.Height}.");
            if (height <= 320) Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            AssertFits(header);
            Assert.True(form.IsEffectivelyVisible);
            Assert.Contains(header.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == localization.GetString(AvaloniaStringKeys.VaultSetupHeading));
            var help = localization.GetString(AvaloniaStringKeys.PasswordSetupHelp);
            var warning = localization.GetString(AvaloniaStringKeys.SetupPasswordWarning);
            Assert.Contains(form.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == warning && text.IsEffectivelyVisible);
            Assert.Same(card, form.Parent);
            Assert.Equal(new CornerRadius(14), card.CornerRadius);
            var create = Named<Button>(form, "CreateProtectedVaultButton");
            LocalizedButtonAssertions.Check(setup, culture);
            Assert.Same(passwordSetup.ConfigureCommand, create.Command);
            Assert.True(create.IsDefault);
            AssertFits(create);
            var inputs = form.GetVisualDescendants().OfType<RevealableSecretInput>().ToArray();
            Assert.Equal(2, inputs.Length);
            Assert.Equal(new[]
            {
                localization.GetString(AvaloniaStringKeys.NewPassword),
                localization.GetString(AvaloniaStringKeys.ConfirmPassword)
            }, inputs.Select(input => input.AccessibleName));
            Assert.All(inputs, input =>
            {
                AssertFits(input);
                Assert.InRange(input.Bounds.Height, 40, 45);
                Assert.Equal(help, input.HelpText);
                SecretInputLayoutAssertions.PlaceholderFits(input);
            });
            inputs[0].FocusInput();
            window.UpdateLayout();
            var firstTextBox = Named<TextBox>(inputs[0], "PART_Input");
            Assert.True(firstTextBox.IsFocused);
            Assert.Equal(new Thickness(2), firstTextBox.BorderThickness);
            var restore = Named<Button>(setup, "RestoreInitialBackupButton");
            restore.Command = new TestCommand(static () => { });
            AssertFits(restore);
            Assert.DoesNotContain(restore, form.GetVisualDescendants());
            var divider = Named<Grid>(setup, "VaultSetupBackupDivider");
            AssertFits(divider);
            var dividerLabel = Assert.Single(divider.Children.OfType<TextBlock>());
            Assert.Equal(localization.GetString(AvaloniaStringKeys.SetupExistingBackup), dividerLabel.Text);
            Assert.All(dividerLabel.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
            Assert.InRange(dividerLabel.Bounds.Center.X - divider.Bounds.Width / 2, -1, 1);
            var rules = divider.Children.OfType<Border>().ToArray();
            Assert.Equal(2, rules.Length);
            Assert.All(rules, rule =>
            {
                Assert.True(rule.Bounds.Width > 0);
                Assert.Equal(card.BorderBrush, rule.Background);
                Assert.InRange(rule.Bounds.Center.Y - dividerLabel.Bounds.Center.Y, -1, 1);
            });
            Assert.True(divider.TranslatePoint(default, setup)!.Value.Y >=
                        card.TranslatePoint(new Point(0, card.Bounds.Height), setup)!.Value.Y);
            Assert.True(restore.TranslatePoint(default, setup)!.Value.Y >=
                        divider.TranslatePoint(new Point(0, divider.Bounds.Height), setup)!.Value.Y);
            Assert.Equal(localization.GetString(AvaloniaStringKeys.InitialRestoreTitle),
                AutomationProperties.GetName(restore));
            Assert.Equal(card.Bounds.Width, restore.Bounds.Width, 1);
            Assert.DoesNotContain(setup.GetVisualDescendants().OfType<TextBlock>(), text =>
                text.Text == localization.GetString(AvaloniaStringKeys.SetupBackupAdvice));
            var heading = Assert.Single(header.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == localization.GetString(AvaloniaStringKeys.VaultSetupHeading));
            Assert.Equal(setup.Bounds.Height <= 590 ? 21 : 27, heading.FontSize);

            foreach (var button in new[] { create, restore })
            {
                AssertFits(button);
                AssertCentered(button);
                var buttonCenter = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
                window.MouseMove(button.TranslatePoint(buttonCenter, window)!.Value);
                Assert.True(button.IsPointerOver);
                AssertCentered(button);
                Assert.True(button.Focus(NavigationMethod.Tab));
                AssertCentered(button);
                button.IsEnabled = false;
                AssertCentered(button);
                button.IsEnabled = true;
            }

            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                window.MouseMove(new Point(1, 1));
                inputs[0].FocusInput();
                scroll.ScrollToHome();
                window.UpdateLayout();
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(System.IO.Path.Combine(directory, $"desktop-vault-setup-{width}-{height}-{culture}.png"),
                    new PngBitmapEncoderOptions());
            }

            await passwordSetup.ConfigureAsync();
            window.UpdateLayout();
            Assert.NotEmpty(passwordSetup.Message);
            AssertFits(Assert.Single(form.GetVisualDescendants().OfType<ValidationMessage>()));
            AssertFits(restore);
            setup.IsVisible = false;
            window.UpdateLayout();
            Assert.Equal(expectedSize, new Size(window.Width, window.Height));

            void AssertFits(Control control)
            {
                Assert.True(control.IsEffectivelyVisible && control.Bounds.Height > 0);
                control.BringIntoView();
                window.UpdateLayout();
                var location = control.TranslatePoint(default, scroll)!.Value;
                Assert.InRange(location.X, -1, scroll.Viewport.Width - control.Bounds.Width + 1);
                Assert.InRange(location.Y, -1, scroll.Viewport.Height - control.Bounds.Height + 1);
            }

            void AssertCentered(Button button)
            {
                window.UpdateLayout();
                Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);
                var content = Assert.IsType<Grid>(button.Content);
                var y = content.TranslatePoint(default, button)!.Value.Y;
                Assert.InRange(y, (button.Bounds.Height - content.Bounds.Height) / 2 - 1,
                    (button.Bounds.Height - content.Bounds.Height) / 2 + 1);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 540, true, false, false, false)]
    [InlineData(360, 540, true, true, true, false)]
    [InlineData(360, 540, false, true, false, false)]
    [InlineData(520, 620, true, true, true, false)]
    [InlineData(360, 260, true, true, true, true)]
    [InlineData(360, 180, false, true, true, true)]
    public void LockScreen_UnlockActionsFitOrScrollIntoView(
        int width, int height, bool biometricAvailable, bool showPassword, bool darkTheme, bool needsScroll)
    {
        var window = new MainWindow
        {
            Width = width,
            Height = height,
            RequestedThemeVariant = darkTheme ? ThemeVariant.Dark : ThemeVariant.Light
        };

        try
        {
            window.Show();
            var scroller = Assert.IsType<ScrollViewer>(window.FindControl<ScrollViewer>("AuthorizationScroller"));
            if (needsScroll)
                scroller.MaxHeight = height;
            var unlockCard = Assert.IsType<Border>(window.FindControl<Border>("UnlockCard"));
            var header = Named<StackPanel>(window, "VaultLockHeader");
            var biometricHint = Named<TextBlock>(window, "BiometricUnlockHint");
            var passwordHint = Named<TextBlock>(window, "PasswordUnlockHint");
            var biometricButton = Named<Button>(window, "BiometricUnlockButton");
            var biometricLabel = Assert.Single(Assert.IsType<Grid>(biometricButton.Content).Children.OfType<TextBlock>());
            var fingerprint = Named<AvaloniaPath>(window, "LockScreenFingerprint");
            var shieldLock = Named<SymbolIcon>(window, "LockScreenShieldLock");
            var shield = Named<Viewbox>(window, "LockScreenShield");
            var links = Named<StackPanel>(window, "UnlockMethodLinks");
            var passwordForm = Named<StackPanel>(window, "PasswordUnlockForm");
            var passwordLink = Named<Button>(window, "ShowPasswordUnlockLink");
            var passwordLinkLabel = Assert.IsType<TextBlock>(passwordLink.Content);
            var returnLink = Named<Button>(window, "ReturnToBiometricUnlockLink");
            var returnLinkLabel = Assert.IsType<SymbolIconLabel>(returnLink.Content);
            var passwordInput = Assert.IsType<RevealableSecretInput>(window.FindControl<RevealableSecretInput>("PasswordUnlockInput"));
            var passwordMessage = Assert.IsType<ValidationMessage>(window.FindControl<ValidationMessage>("PasswordUnlockValidationMessage"));
            var masterPasswordButton = Assert.IsType<Button>(window.FindControl<Button>("MasterPasswordUnlockButton"));
            var biometricVisible = biometricAvailable && !showPassword;

            Named<Grid>(window, "StartupLoadingOverlay").IsVisible = false;
            Named<Grid>(window, "AuthorizedShell").IsVisible = false;
            window.Title = "OTP Harbor";
            var startupContent = Named<Grid>(window, "DesktopStartupContent");
            startupContent.Transitions = null;
            startupContent.Opacity = 1;
            Named<TemplatedControl>(window, "DesktopLockScreenArtwork").IsVisible = true;
            scroller.IsVisible = true;
            foreach (var panel in Assert.IsType<StackPanel>(scroller.Content).Children)
                panel.IsVisible = ReferenceEquals(panel, unlockCard) || ReferenceEquals(panel, header)
                    || ReferenceEquals(panel, shield) || ReferenceEquals(panel, links);
            Assert.Single(unlockCard.GetVisualDescendants().OfType<ProgressBar>()).IsVisible = false;
            biometricButton.IsVisible = biometricVisible;
            biometricHint.IsVisible = biometricVisible;
            fingerprint.IsVisible = biometricVisible;
            shieldLock.IsVisible = !biometricVisible;
            passwordHint.IsVisible = !biometricVisible;
            passwordForm.IsVisible = showPassword;
            passwordLink.IsVisible = biometricVisible;
            returnLink.IsVisible = biometricAvailable && showPassword;
            Assert.Equal(ScrollBarVisibility.Auto, scroller.VerticalScrollBarVisibility);
            passwordMessage.ApplyTemplate();
            var passwordMessageText = Assert.Single(
                passwordMessage.GetVisualDescendants().OfType<TextBlock>());
            Assert.Equal(12, passwordMessageText.FontSize);
            Assert.Equal(16, passwordMessageText.LineHeight);

            var catalog = new AvaloniaStringCatalog();
            foreach (var cultureName in new[] { "en", "de", "es", "fr" })
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                var heading = Assert.Single(header.Children.OfType<TextBlock>(), text => text.Classes.Contains("title"));
                heading.Text = catalog.Get(AvaloniaStringKeys.UnlockTitle, culture);
                biometricHint.Text = catalog.Get(AvaloniaStringKeys.UnlockWithQuickUnlock, culture);
                passwordHint.Text = catalog.Get(AvaloniaStringKeys.UnlockDescription, culture);
                biometricLabel.Text = catalog.Get(AvaloniaStringKeys.UnlockWithQuickUnlock, culture);
                passwordLinkLabel.Text = catalog.Get(AvaloniaStringKeys.UseMasterPassword, culture);
                returnLinkLabel.Text = catalog.Get(AvaloniaStringKeys.ReturnToQuickUnlock, culture);
                passwordInput.PlaceholderText = catalog.Get(AvaloniaStringKeys.MasterPassword, culture);
                Assert.IsType<SymbolIconLabel>(masterPasswordButton.Content).Text = catalog.Get(AvaloniaStringKeys.Unlock, culture);
                passwordMessage.Text = string.Empty;
                window.UpdateLayout();
                var heightWithoutError = unlockCard.Bounds.Height;

                passwordMessage.Text = catalog.Get(AvaloniaStringKeys.UnlockRejected, culture);
                window.UpdateLayout();

                Assert.True(
                    Math.Abs(heightWithoutError - unlockCard.Bounds.Height) < 0.01,
                    $"Unlock error changed the '{cultureName}' card height from {heightWithoutError} to {unlockCard.Bounds.Height}; message bounds are {passwordMessageText.Bounds.Width} x {passwordMessageText.Bounds.Height}.");

                var lastAction = returnLink.IsEffectivelyVisible ? returnLink
                    : showPassword ? masterPasswordButton : passwordLink;
                if (needsScroll)
                {
                    Assert.True(scroller.Extent.Height > scroller.Viewport.Height,
                        $"Expected '{cultureName}' to scroll (extent {scroller.Extent.Height}, viewport {scroller.Viewport.Height}).");
                    lastAction.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }
                else
                {
                    Assert.True(
                        scroller.Extent.Height <= scroller.Viewport.Height,
                        $"Lock screen content for '{cultureName}' exceeds the viewport ({scroller.Extent.Height} > {scroller.Viewport.Height}).");
                }

                var buttonBottom = lastAction.TranslatePoint(
                    new Point(0, lastAction.Bounds.Height),
                    scroller);

                Assert.NotNull(buttonBottom);
                Assert.True(
                    buttonBottom.Value.Y >= lastAction.Bounds.Height - 1 &&
                    buttonBottom.Value.Y <= scroller.Viewport.Height + 1,
                    $"Combined unlock card for '{cultureName}' ends at {buttonBottom.Value.Y} within a {scroller.Bounds.Height}-pixel viewport (extent {scroller.Extent.Height}, viewport {scroller.Viewport.Height}).");
                Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);
                Assert.Equal(showPassword, passwordInput.IsEffectivelyVisible);
                Assert.Equal(showPassword, masterPasswordButton.IsEffectivelyVisible);
                Assert.Equal(biometricVisible, passwordLink.IsEffectivelyVisible);
                Assert.Equal(biometricVisible, biometricButton.IsEffectivelyVisible);
                Assert.Equal(biometricVisible, fingerprint.IsEffectivelyVisible);
                Assert.Equal(!biometricVisible, shieldLock.IsEffectivelyVisible);
                Assert.Equal(biometricVisible, biometricHint.IsEffectivelyVisible);
                Assert.Equal(!biometricVisible, passwordHint.IsEffectivelyVisible);
                Assert.Equal(biometricAvailable && showPassword, returnLink.IsEffectivelyVisible);
                if (biometricVisible)
                    Assert.True(biometricLabel.TextLayout.Width <= biometricLabel.Bounds.Width + 1);
                if (passwordLink.IsEffectivelyVisible)
                    Assert.True(passwordLinkLabel.TextLayout.Width <= passwordLinkLabel.Bounds.Width + 1);

                if (needsScroll)
                {
                    var unlockPosition = masterPasswordButton.TranslatePoint(default, scroller)!.Value.Y;
                    Assert.InRange(unlockPosition, 0, scroller.Bounds.Height - masterPasswordButton.Bounds.Height);
                    scroller.Offset = default;
                }

                if (cultureName == "en" && Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
                {
                    Directory.CreateDirectory(directory);
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    frame.Save(System.IO.Path.Combine(directory, $"desktop-unlock-{width}-{height}-{biometricAvailable}-{showPassword}-{darkTheme}.png"),
                        new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void BusyOverlay_AnimatesProgressOnlyWhileBusy()
    {
        var overlay = new BusyOverlay { Content = new TextBlock { Text = "content" } };
        var window = new Window { Content = overlay };

        try
        {
            window.Show();
            overlay.ApplyTemplate();
            window.UpdateLayout();
            var progress = Assert.Single(
                overlay.GetVisualDescendants().OfType<ProgressBar>());

            Assert.False(progress.IsIndeterminate);

            overlay.IsBusy = true;

            Assert.True(progress.IsIndeterminate);

            overlay.IsBusy = false;

            Assert.False(progress.IsIndeterminate);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(520, 480)]
    [InlineData(520, 620)]
    [InlineData(800, 620)]
    public void SettingsFaq_IconPackStepsStayLocalizedAndFitScrollableViewport(int width, int height)
    {
        var window = new SettingsWindow { Width = width, Height = height };
        var catalog = new AvaloniaStringCatalog();
        var localization = new AvaloniaLocalizationService(window.Resources, catalog);

        try
        {
            window.Show();
            var tabs = Assert.Single(window.GetVisualDescendants().OfType<TabControl>(),
                control => control.Classes.Contains("settings-tabs"));
            tabs.SelectedIndex = 5;
            var section = Assert.IsType<Expander>(window.FindControl<Expander>("FaqIconPacksExpander"));
            section.IsExpanded = true;
            window.UpdateLayout();
            var content = Assert.IsType<StackPanel>(Assert.IsType<Border>(section.Content).Child);
            var scroller = Assert.Single(section.GetVisualAncestors().OfType<ScrollViewer>());

            foreach (var cultureName in new[] { "en", "de", "es", "fr" })
            {
                localization.ApplyCulture(cultureName);
                window.UpdateLayout();
                var culture = CultureInfo.GetCultureInfo(cultureName);
                var steps = content.Children.OfType<Border>().Where(value => value.Classes.Contains("icon-faq-step"))
                    .Select(value => Assert.IsType<Grid>(value.Child)).ToArray();
                Assert.Equal(3, steps.Length);
                var stepKeys = new[]
                {
                    AvaloniaStringKeys.FaqImportIconPacksStepDownload,
                    AvaloniaStringKeys.FaqImportIconPacksStepBuild,
                    AvaloniaStringKeys.FaqImportIconPacksStepImport
                };
                for (var index = 0; index < steps.Length; index++)
                {
                    Assert.Equal($"{index + 1}", Assert.IsType<TextBlock>(steps[index].Children.OfType<Border>().First().Child).Text);
                    Assert.Contains(steps[index].GetVisualDescendants().OfType<TextBlock>(),
                        text => text.Text == catalog.Get(stepKeys[index], culture));
                }

                var download = Assert.Single(steps[0].GetVisualDescendants().OfType<HyperlinkButton>());
                Assert.Equal("https://github.com/Legends/otp-harbor-icon-pack-builder/releases/latest",
                    download.NavigateUri?.AbsoluteUri);
                Assert.Equal(catalog.Get(AvaloniaStringKeys.FaqImportIconPacksDownloadLink, culture),
                    Assert.IsType<SymbolIconLabel>(download.Content).Text);
                Assert.Contains(content.GetVisualDescendants().OfType<TextBlock>(),
                    text => text.Text == catalog.Get(AvaloniaStringKeys.FaqImportIconPacksCustomIconTip, culture));
                var legal = Named<Border>(content, "IconPackFaqLegalSection");
                Assert.Equal(3, legal.GetVisualDescendants().OfType<HyperlinkButton>().Count());
                var disclaimer = Assert.IsType<TextBlock>(Assert.IsType<StackPanel>(legal.Child).Children.Last());
                Assert.Equal(catalog.Get(AvaloniaStringKeys.FaqImportIconPacksDisclaimer, culture), disclaimer.Text);
                Assert.True(scroller.Viewport.Width > 0);
                Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);
                foreach (var text in content.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible))
                {
                    var left = text.TranslatePoint(default, scroller)!.Value.X;
                    Assert.True(left >= -1 && left + text.Bounds.Width <= scroller.Viewport.Width + 1,
                        $"FAQ text exceeds the {cultureName} viewport at {width} x {height}.");
                }

                disclaimer.BringIntoView();
                window.UpdateLayout();
                var bottom = disclaimer.TranslatePoint(new Point(0, disclaimer.Bounds.Height), scroller);
                Assert.NotNull(bottom);
                Assert.InRange(bottom.Value.Y, 1, scroller.Viewport.Height + 1);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsFaq_ExpandingOneSectionCollapsesThePreviouslyOpenSection()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var iconPacks = window.FindControl<Expander>("FaqIconPacksExpander");
            var importFormats = window.FindControl<Expander>("FaqImportFormatsExpander");
            Assert.NotNull(iconPacks);
            Assert.NotNull(importFormats);

            iconPacks.IsExpanded = true;
            iconPacks.RaiseEvent(new RoutedEventArgs(Expander.ExpandedEvent));
            Assert.True(iconPacks.IsExpanded);

            importFormats.IsExpanded = true;
            importFormats.RaiseEvent(new RoutedEventArgs(Expander.ExpandedEvent));
            Assert.True(importFormats.IsExpanded);
            Assert.False(iconPacks.IsExpanded);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsFaq_ExpandingOneImportFormatCollapsesThePreviouslyOpenFormat()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var formats = window.FindControl<Expander>("FaqImportFormatsExpander");
            var aegis = window.FindControl<Expander>("FaqImportFormatsAegisExpander");
            var twoFas = window.FindControl<Expander>("FaqImportFormatsTwoFasExpander");
            var otpAuth = window.FindControl<Expander>("FaqImportFormatsOtpAuthExpander");
            Assert.NotNull(formats);
            Assert.NotNull(aegis);
            Assert.NotNull(twoFas);
            Assert.NotNull(otpAuth);

            formats.IsExpanded = true;
            aegis.IsExpanded = true;
            aegis.RaiseEvent(new RoutedEventArgs(Expander.ExpandedEvent));
            Assert.True(aegis.IsExpanded);

            twoFas.IsExpanded = true;
            twoFas.RaiseEvent(new RoutedEventArgs(Expander.ExpandedEvent));
            Assert.True(twoFas.IsExpanded);
            Assert.False(aegis.IsExpanded);

            otpAuth.IsExpanded = true;
            otpAuth.RaiseEvent(new RoutedEventArgs(Expander.ExpandedEvent));
            Assert.True(otpAuth.IsExpanded);
            Assert.False(twoFas.IsExpanded);
            Assert.True(formats.IsExpanded);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PeriodClearButton_IsCenteredBeforeSpinnerWithoutOverlap()
    {
        var clear = new Button { Content = "×" };
        clear.Classes.Add("numeric-clear");
        var input = new NumericUpDown
        {
            Width = 320,
            Value = 30,
            InnerRightContent = clear
        };
        var window = new Window { Content = input };

        try
        {
            window.Show();
            input.ApplyTemplate();
            window.UpdateLayout();

            var spinner = Assert.Single(
                input.GetVisualDescendants().OfType<StackPanel>(),
                panel => panel.Name == "PART_SpinnerPanel");
            var clearRight = clear.TranslatePoint(
                new Point(clear.Bounds.Width, clear.Bounds.Height / 2),
                input);
            var spinnerLeft = spinner.TranslatePoint(
                new Point(0, spinner.Bounds.Height / 2),
                input);

            Assert.NotNull(clearRight);
            Assert.NotNull(spinnerLeft);
            Assert.True(clearRight.Value.X <= spinnerLeft.Value.X);
            Assert.Equal(input.Bounds.Height / 2, clearRight.Value.Y, 3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RevealableSecretInput_FocusInputFocusesPasswordTextBox()
    {
        var input = new RevealableSecretInput();
        var window = new Window { Content = input };

        try
        {
            window.Show();
            window.UpdateLayout();

            input.FocusInput();

            Assert.True(Assert.Single(input.GetVisualDescendants().OfType<TextBox>()).IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PasswordDialog_AutomaticallyFocusesPrimaryPasswordInput()
    {
        var window = new PasswordDialogWindow();

        try
        {
            window.Show();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Input);

            var passwordInputs = window.GetVisualDescendants()
                .OfType<RevealableSecretInput>()
                .ToArray();
            Assert.Equal(2, passwordInputs.Length);
            Assert.True(Assert.Single(
                passwordInputs[0].GetVisualDescendants().OfType<TextBox>()).IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RevealableSecretInput_ClickTogglesPersistentDisclosure()
    {
        var input = new RevealableSecretInput { Text = "test-secret", Width = 320 };
        var window = new Window { Content = input };

        try
        {
            window.Show();
            window.UpdateLayout();
            var textBox = Assert.Single(input.GetVisualDescendants().OfType<TextBox>());
            var revealButton = Assert.Single(input.GetVisualDescendants().OfType<Button>());
            var revealIcon = Assert.Single(revealButton.GetVisualDescendants().OfType<SymbolIcon>());

            Assert.Equal(SymbolIconKind.Reveal, revealIcon.Kind);
            Assert.Equal(3, Assert.IsType<TranslateTransform>(revealIcon.RenderTransform).Y);
            Assert.Equal(44, revealButton.Bounds.Width);
            Assert.Equal(textBox.Bounds.Right, revealButton.Bounds.Right);
            Assert.Equal(default, revealButton.BorderThickness);
            Assert.Equal(VerticalAlignment.Center, revealButton.VerticalContentAlignment);

            var inputCenter = input.Bounds.Height / 2;
            var buttonCenter = revealButton.TranslatePoint(
                new Point(revealButton.Bounds.Width / 2, revealButton.Bounds.Height / 2),
                input);
            Assert.NotNull(buttonCenter);
            Assert.Equal(inputCenter, buttonCenter.Value.Y, 3);

            revealButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();

            Assert.True(input.IsRevealed);
            Assert.Equal('\0', textBox.PasswordChar);
            Assert.Equal("test-secret", textBox.Text);
            Assert.True(textBox.IsFocused);
            Assert.Equal(SymbolIconKind.Conceal, revealIcon.Kind);

            revealButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.False(input.IsRevealed);
            Assert.NotEqual('\0', textBox.PasswordChar);
            Assert.Equal(SymbolIconKind.Reveal, revealIcon.Kind);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RevealableSecretInput_UnauthorizedRevealRequestsAccessBeforeDisclosure()
    {
        var requests = 0;
        var input = new RevealableSecretInput
        {
            IsRevealAuthorized = false,
            RevealRequestedCommand = new TestCommand(() => requests++),
            Text = "test-secret",
            Width = 320
        };
        var window = new Window { Content = input };

        try
        {
            window.Show();
            window.UpdateLayout();
            var textBox = Assert.Single(input.GetVisualDescendants().OfType<TextBox>());
            var revealButton = Assert.Single(input.GetVisualDescendants().OfType<Button>());

            revealButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(1, requests);
            Assert.False(input.IsRevealed);
            Assert.NotEqual('\0', textBox.PasswordChar);

            input.IsRevealAuthorized = true;
            input.IsRevealed = true;

            Assert.True(input.IsRevealed);
            Assert.Equal('\0', textBox.PasswordChar);

            revealButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            revealButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(1, requests);
            Assert.True(input.IsRevealed);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TextBoxStyles_KeepSingleLineTextCenteredAndMultilineTextTopAligned()
    {
        var singleLine = new TextBox { Text = "Letters with descenders: gypq" };
        var multiline = new TextBox
        {
            AcceptsReturn = true,
            MinHeight = 100,
            Text = "First line\nSecond line"
        };
        var window = new Window
        {
            Content = new StackPanel { Children = { singleLine, multiline } }
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Equal(new Thickness(12, 6), singleLine.Padding);
            Assert.Equal(
                global::Avalonia.Layout.VerticalAlignment.Center,
                singleLine.VerticalContentAlignment);
            Assert.True(singleLine.Bounds.Height >= singleLine.MinHeight);
            Assert.Equal(
                global::Avalonia.Layout.VerticalAlignment.Top,
                multiline.VerticalContentAlignment);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PasswordSetup_EnterFromEitherSecretInputInvokesDefaultAction()
    {
        var executionCount = 0;
        var inputs = new[] { new RevealableSecretInput(), new RevealableSecretInput() };
        var submit = new Button
        {
            IsDefault = true,
            Command = new TestCommand(() => executionCount++)
        };
        var window = new Window
        {
            Content = new StackPanel { Children = { inputs[0], inputs[1], submit } }
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            foreach (var input in inputs)
            {
                input.ApplyTemplate();
                var textBox = Assert.Single(input.GetVisualDescendants().OfType<TextBox>());
                textBox.Focus();
                window.KeyPress(
                    Key.Enter,
                    RawInputModifiers.None,
                    PhysicalKey.Enter,
                    null);
            }

            Assert.Equal(2, executionCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountList_RightClickOpensContextWithoutChangingSelection()
    {
        var first = new AccountListItemViewModel(Guid.NewGuid(), "First", "selected");
        var second = new AccountListItemViewModel(Guid.NewGuid(), "Second", "context");
        var menu = new ContextMenu { ItemsSource = new[] { new MenuItem { Header = "Edit" } } };
        var list = new ContextPreservingAccountListBox
        {
            Width = 200,
            Height = 100,
            ItemsSource = new[] { first, second },
            SelectedItem = first,
            ContextMenu = menu
        };
        var window = new Window { Width = 240, Height = 140, Content = list };

        try
        {
            window.Show();
            list.ApplyTemplate();
            window.UpdateLayout();
            var secondContainer = Assert.Single(
                list.GetVisualDescendants().OfType<ListBoxItem>(),
                item => ReferenceEquals(item.DataContext, second));
            var clickPoint = secondContainer.TranslatePoint(new Point(8, 8), window);
            Assert.NotNull(clickPoint);

            window.MouseDown(clickPoint.Value, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(clickPoint.Value, MouseButton.Right, RawInputModifiers.None);

            Assert.Same(first, list.SelectedItem);
            Assert.Same(second, list.ContextAccount);
            Assert.True(menu.IsOpen);
            menu.Close();
            Assert.Null(list.ContextAccount);
        }
        finally
        {
            menu.Close();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountContextMenu_UsesProductSurfaceAndDangerTreatment()
    {
        var edit = new MenuItem
        {
            Header = "Edit",
            Icon = new SymbolIcon { Kind = SymbolIconKind.Edit, IconSize = 15 }
        };
        var showQr = new MenuItem
        {
            Header = "Show QR code",
            Icon = new SymbolIcon { Kind = SymbolIconKind.QrCode, IconSize = 15 }
        };
        var delete = new MenuItem
        {
            Header = "Delete",
            Icon = new SymbolIcon { Kind = SymbolIconKind.Delete, IconSize = 15 }
        };
        delete.Classes.Add("danger-context-item");
        var menu = new ContextMenu
        {
            ItemsSource = new Control[] { edit, showQr, new Separator(), delete }
        };
        menu.Classes.Add("account-context-menu");
        var host = new Button { Width = 120, Height = 40, ContextMenu = menu };
        var window = new Window { Content = host };

        try
        {
            window.Show();
            menu.Open(host);
            window.UpdateLayout();

            Assert.Equal(0, menu.MinWidth);
            Assert.True(double.IsNaN(menu.Width));
            Assert.Equal(new Thickness(6), menu.Padding);
            Assert.Equal(12, menu.FontSize);
            Assert.Equal(12, edit.FontSize);
            Assert.Equal(new CornerRadius(6), menu.CornerRadius);
            Assert.Equal(new Thickness(1), menu.BorderThickness);
            Assert.Equal(34, edit.MinHeight);
            Assert.Equal(new Thickness(10, 6), edit.Padding);
            var normalForeground = Assert.IsType<SolidColorBrush>(edit.Foreground);
            var dangerForeground = Assert.IsType<SolidColorBrush>(delete.Foreground);
            Assert.NotEqual(normalForeground.Color, dangerForeground.Color);
            Assert.Collection(
                new[] { edit, showQr, delete },
                item => Assert.Equal(SymbolIconKind.Edit, Assert.IsType<SymbolIcon>(item.Icon).Kind),
                item => Assert.Equal(SymbolIconKind.QrCode, Assert.IsType<SymbolIcon>(item.Icon).Kind),
                item => Assert.Equal(SymbolIconKind.Delete, Assert.IsType<SymbolIcon>(item.Icon).Kind));
        }
        finally
        {
            menu.Close();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AccountList_ProgrammaticSelectionScrollsImportedRowIntoView()
    {
        var accounts = Enumerable.Range(0, 50)
            .Select(index => new AccountListItemViewModel(
                Guid.NewGuid(),
                $"Issuer {index:00}",
                $"account-{index:00}"))
            .ToArray();
        var list = new ContextPreservingAccountListBox
        {
            Width = 220,
            Height = 120,
            ItemsSource = accounts
        };
        var window = new Window { Width = 260, Height = 160, Content = list };

        try
        {
            window.Show();
            list.ApplyTemplate();
            window.UpdateLayout();

            list.SelectedItem = accounts[^1];
            await Dispatcher.UIThread.InvokeAsync(
                static () => { },
                DispatcherPriority.Loaded);
            window.UpdateLayout();

            Assert.Contains(
                list.GetVisualDescendants().OfType<ListBoxItem>(),
                item => ReferenceEquals(item.DataContext, accounts[^1]));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountRowHighlightContainer_ReservesOutlineWithoutMovingContent()
    {
        var text = new TextBlock { Text = "new account" };
        var highlight = new Border { Child = text };
        highlight.Classes.Add("account-row-container");
        highlight.Classes.Add("recently-added");
        var window = new Window { Content = highlight };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Equal(new Thickness(6, 3), highlight.Padding);
            Assert.Equal(new Thickness(2), highlight.BorderThickness);
            Assert.Equal(default, highlight.BoxShadow);
            Assert.True(text.Bounds.X >= 8);
            Assert.True(text.Bounds.Y >= 5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountRow_RendersAccountNameBelowIssuerWithAccessibleContext()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Light;
        var row = new AccountRow { Issuer = "Issuer", AccountName = "account@example.test" };
        var window = new Window { Content = row };

        try
        {
            window.Show();
            row.ApplyTemplate();
            window.UpdateLayout();

            var text = row.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Equal(2, text.Length);
            Assert.Equal("Issuer", text[0].Text);
            Assert.Equal("account@example.test", text[1].Text);
            Assert.Equal(11, text[1].FontSize);
            Assert.Equal(
                Color.Parse("#7E7E84"),
                Assert.IsType<SolidColorBrush>(text[1].Foreground).Color);
            Assert.Equal("Issuer, account@example.test", row.AccessibleName);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    [AvaloniaFact]
    public void DesktopAccountList_SelectedRowUsesSubtleSurfaceWithoutTextRecoloring()
    {
        var application = Assert.IsType<App>(Application.Current);
        var previousThemeVariant = application.RequestedThemeVariant;
        application.RequestedThemeVariant = ThemeVariant.Dark;
        var item = new Border
        {
            Child = new AccountRow { Issuer = "Issuer", AccountName = "account" }
        };
        item.Classes.Add("account-row-container");
        var list = new ListBox
        {
            ItemsSource = new[] { item },
            SelectedItem = item
        };
        list.Classes.Add("accounts");
        list.Classes.Add("desktop-accounts");
        var window = new Window { Content = list };

        try
        {
            window.Show();
            window.UpdateLayout();

            var container = Assert.Single(
                list.GetVisualDescendants().OfType<ListBoxItem>());
            var presenter = Assert.Single(
                container.GetVisualDescendants().OfType<ContentPresenter>(),
                candidate => candidate.Name == "PART_ContentPresenter");
            Assert.Equal(
                Colors.Transparent,
                Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color);
            Assert.Equal(
                Color.Parse("#1A2E4E"),
                Assert.IsType<SolidColorBrush>(item.Background).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousThemeVariant;
        }
    }

    [AvaloniaFact]
    public async Task AccountEditorFlyout_MatchesWpfFullWidthCollapsedSlideLifecycle()
    {
        var transform = new TranslateTransform { X = 380 };
        var flyout = new Border
        {
            Width = 380,
            Height = 300,
            IsVisible = false,
            RenderTransform = transform
        };
        flyout.Classes.Add("flyout");
        var window = new Window { Content = flyout };

        try
        {
            window.Show();
            Assert.False(flyout.IsVisible);
            Assert.Equal(default, flyout.BorderThickness);
            Assert.Equal(380, transform.X, precision: 2);

            flyout.IsVisible = true;
            window.UpdateLayout();
            Assert.Equal(380, transform.X, precision: 2);
            flyout.Classes.Add("open");
            await WaitUntilAsync(() => Math.Abs(transform.X) < 0.005);

            Assert.Equal(0, transform.X, precision: 2);

            flyout.IsVisible = false;
            flyout.Classes.Remove("open");
            transform.X = 380;
            Assert.False(flyout.IsVisible);
            Assert.Equal(380, transform.X, precision: 2);

            flyout.IsVisible = true;
            window.UpdateLayout();
            Assert.Equal(380, transform.X, precision: 2);
            flyout.Classes.Add("open");
            await WaitUntilAsync(() => Math.Abs(transform.X) < 0.005);
            Assert.Equal(0, transform.X, precision: 2);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void AccountPageHeightFit_DoesNotResizeAnOpenEditor(
        bool isAccountListVisible,
        bool isEditorVisible,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldFitAccountPage",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [isAccountListVisible, isEditorVisible]));
    }

    [Theory]
    [InlineData(true, 200)]
    [InlineData(null, 200)]
    [InlineData(false, 540)]
    public void AccountPageHeightFit_UsesStateAppropriateWindowMinimum(
        bool? isShellVisible,
        double expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "GetDesiredMinimumHeight",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, Assert.IsType<double>(policy.Invoke(null, [isShellVisible])));
    }

    [AvaloniaFact]
    public void AuthorizedShell_IsImmediatelyOpaqueWhenShown()
    {
        var window = new MainWindow();

        try
        {
            window.Show();
            var shell = Assert.IsType<Grid>(window.FindControl<Grid>("AuthorizedShell"));
            shell.IsVisible = false;
            window.UpdateLayout();

            shell.IsVisible = true;
            window.UpdateLayout();

            Assert.Equal(1, shell.Opacity);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ContentHeightFit_RespectsManualResizeAndKeepsGrowthOnScreen()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var screen = window.Screens.ScreenFromWindow(window)!;
            var resize = typeof(MainWindow).GetMethod("SetHeightImmediately",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            window.Position = new PixelPoint(screen.WorkingArea.X, screen.WorkingArea.Bottom - 300);
            resize.Invoke(window, [250d]);
            resize.Invoke(window, [window.MaxHeight]);
            Assert.Equal(Math.Floor(window.MaxHeight * 0.9), window.Height);
            Assert.True(window.Position.Y + window.Height * screen.Scaling <= screen.WorkingArea.Bottom);

            var handleResize = typeof(Window).GetMethod("HandleResized",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var userHeight = window.MaxHeight;
            handleResize.Invoke(window, [new Size(window.Width, userHeight), WindowResizeReason.User]);
            Assert.Equal(userHeight, window.Height);
            resize.Invoke(window, [250d]);
            Assert.Equal(userHeight, window.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ContentHeightFit_PreservesWindowTopEdge()
    {
        var window = new MainWindow();

        try
        {
            window.Show();
            window.Position = new PixelPoint(120, 130);
            var resize = typeof(MainWindow).GetMethod(
                "SetHeightImmediately",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            Assert.NotNull(resize);
            resize.Invoke(window, [250d]);

            Assert.Equal(new PixelPoint(120, 130), window.Position);
            Assert.Equal(250, window.Height);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(70, 350, 32, 200, 540, 454)]
    [InlineData(70, 600, 32, 200, 540, 540)]
    public void AccountEditorHeight_FitsContentAndHonorsScreenCap(
        double chromeHeight,
        double contentHeight,
        double verticalPadding,
        double minimumHeight,
        double maximumHeight,
        double expectedHeight)
    {
        var policy = typeof(MainWindow).GetMethod(
            "CalculateAccountEditorWindowHeight",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expectedHeight,
            Assert.IsType<double>(policy.Invoke(
                null,
                [chromeHeight, contentHeight, verticalPadding, minimumHeight, maximumHeight])),
            precision: 2);
    }

    [Theory]
    [InlineData(1024, 768, 1, 1024, 768)]
    [InlineData(1366, 768, 1, 1366, 768)]
    [InlineData(1366, 768, 1.25, 1092, 614)]
    [InlineData(1366, 768, 1.5, 910, 512)]
    [InlineData(1366, 728, 1.5, 910, 485)]
    [InlineData(1920, 1080, 1, 1920, 1080)]
    [InlineData(1920, 1080, 1.5, 1280, 720)]
    [InlineData(1920, 1080, 2, 960, 540)]
    [InlineData(3840, 2160, 2, 1920, 1080)]
    [InlineData(3840, 2160, 2.5, 1536, 864)]
    public void DesktopSizing_UsesTheEntireLogicalWorkingArea(
        int width, int height, double scale, int expectedWidth, int expectedHeight)
    {
        var sizing = typeof(MainWindow).Assembly.GetType("TOTP.Avalonia.Desktop.Platform.DesktopWindowSizing")!;
        var policy = sizing.GetMethod("AvailableSize")!;
        var available = Assert.IsType<Size>(policy.Invoke(null, [new PixelRect(-width, 40, width, height), scale]));
        Assert.Equal(new Size(expectedWidth, expectedHeight), available);
        Assert.True(available.Width * scale <= width && available.Height * scale <= height);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1040, 380, 540, 770, 250)]
    [InlineData(-1880, 240, 1880, 1040, 380, 540, -1130, 490)]
    [InlineData(0, 0, 1920, 1040, 570, 810, 675, 115)]
    [InlineData(0, 0, 1280, 680, 380, 540, 450, 70)]
    [InlineData(24, 40, 350, 480, 380, 540, 24, 40)]
    public void StartupPosition_CentersWithinWorkingArea(
        int x, int y, int width, int height, int windowWidth, int windowHeight, int expectedX, int expectedY)
    {
        var policy = typeof(MainWindow).GetMethod("CalculateStartupPosition", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(policy);
        Assert.Equal(new PixelPoint(expectedX, expectedY), Assert.IsType<PixelPoint>(policy.Invoke(null,
            [new PixelRect(x, y, width, height), new PixelSize(windowWidth, windowHeight)])));
    }

    [AvaloniaFact]
    public void StartupPosition_IsAppliedOnOpenAndDoesNotResetUserPlacement()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            window.UpdateLayout();
            var screen = window.Screens.ScreenFromWindow(window);
            Assert.NotNull(screen);
            var policy = typeof(MainWindow).GetMethod("CalculateStartupPosition", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(policy);
            var expected = Assert.IsType<PixelPoint>(policy.Invoke(null, [screen.WorkingArea,
                new PixelSize((int)Math.Ceiling(window.Width * screen.Scaling), (int)Math.Ceiling(window.Height * screen.Scaling))]));
            Assert.Equal(expected, window.Position);
            window.Position = new PixelPoint(screen.WorkingArea.X + 20, screen.WorkingArea.Y + 30);
            var moved = window.Position;
            var apply = typeof(MainWindow).GetMethod("ApplyStartupPosition", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.NotNull(apply);
            apply.Invoke(window, null);
            Assert.Equal(moved, window.Position);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(2, false)]
    [InlineData(40, true)]
    public async Task StartupPosition_CentersFirstAccountLayoutAndPreservesLaterPlacement(int count, bool grows)
    {
        var window = new MainWindow();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        IReadOnlyList<Account> demo = Enumerable.Range(1, count)
            .Select(index => new Account(Guid.NewGuid(), "Demo", "JBSWY3DPEHPK3PXP", $"Account {index}"))
            .ToArray();
        var loaded = new TaskCompletionSource<Result<IReadOnlyList<Account>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var manager = new Mock<IAccountManager>();
        manager.Setup(service => service.GetAllOtpEntriesSortedAsync()).Returns(loaded.Task);
        using var accounts = new AccountListViewModel(manager.Object, Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(), Mock.Of<IAccountQrCodeService>(),
            Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences);
        window.DataContext = shell;

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.False(shell.IsShellVisible);
            var loadingHeight = window.Height;
            var screen = window.Screens.ScreenFromWindow(window)!;

            loaded.SetResult(Result.Ok(demo));
            await WaitForStoreShellAsync(window, shell, () => grows ? window.Height > loadingHeight : window.Height < loadingHeight);
            var center = window.Position.Y + window.Height * screen.Scaling / 2;
            Assert.InRange(center - (screen.WorkingArea.Y + screen.WorkingArea.Height / 2.0), -1, 1);

            window.Position = new PixelPoint(screen.WorkingArea.X + 20, screen.WorkingArea.Y + 20);
            var moved = window.Position;
            var fit = typeof(MainWindow).GetMethod("FitAccountPageHeight",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            fit.Invoke(window, null);
            Assert.Equal(moved, window.Position);
        }
        finally { window.Close(); }
    }

    [Theory]
    [InlineData(0, 42, 0, 0)]
    [InlineData(2, 42, 0, 46)]
    [InlineData(2, 42, 60, 60)]
    [InlineData(2, 42, 500, 88)]
    public void AccountListHeight_PopulatedListNeverCollapsesToZero(
        int accountCount,
        double rowHeight,
        double availableHeight,
        double expectedHeight)
    {
        var policy = typeof(MainWindow).GetMethod(
            "CalculateAccountListHeight",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expectedHeight,
            Assert.IsType<double>(policy.Invoke(
                null,
                [accountCount, rowHeight, availableHeight])),
            precision: 2);
    }

    [AvaloniaFact]
    public void AccountContainerPreparation_DoesNotScheduleAnotherWindowFit()
    {
        var window = new MainWindow();
        var containerPrepared = typeof(MainWindow).GetMethod(
            "AccountContainerPrepared",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var fitScheduled = typeof(MainWindow).GetField(
            "_fitScheduled",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        Assert.NotNull(containerPrepared);
        Assert.NotNull(fitScheduled);
        Assert.False(Assert.IsType<bool>(fitScheduled.GetValue(window)));

        containerPrepared.Invoke(window, [null, null]);

        Assert.False(Assert.IsType<bool>(fitScheduled.GetValue(window)));
    }

    [Theory]
    [InlineData(500, 300, 200)]
    [InlineData(80, 120, 0)]
    public void AccountPageFixedHeight_ExcludesTheEntireOverlayListRegion(
        double contentHeight,
        double listRegionHeight,
        double expectedHeight)
    {
        var policy = typeof(MainWindow).GetMethod(
            "CalculateFixedAccountPageHeight",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expectedHeight,
            Assert.IsType<double>(policy.Invoke(
                null,
                [contentHeight, listRegionHeight])),
            precision: 2);
    }

    [AvaloniaFact]
    public void DesktopAccountRow_UsesRequestedLightThemeBackground()
    {
        var application = Assert.IsType<App>(Application.Current);
        var previousTheme = application.RequestedThemeVariant;
        application.RequestedThemeVariant = ThemeVariant.Light;
        var row = new Border { Child = new TextBlock { Text = "account" } };
        row.Classes.Add("account-row-container");
        var item = new ListBoxItem { Content = row };
        var list = new ListBox { ItemsSource = new[] { item } };
        list.Classes.Add("accounts");
        list.Classes.Add("desktop-accounts");
        var window = new Window { Content = list };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.True(row.TryFindResource("BrushDesktopAccountItemBackground", ThemeVariant.Light, out var accountBackground));
            Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(accountBackground).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(row.Background).Color);
            Assert.Equal(default, row.BoxShadow);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public void MobileAccountList_SelectedRowKeepsPrimaryTextColor()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Light;
        var item = new TextBlock { Text = "Issuer" };
        var list = new ListBox
        {
            ItemsSource = new[] { item },
            SelectedItem = item
        };
        list.Classes.Add("accounts");
        list.Classes.Add("mobile-accounts");
        var window = new Window { Content = list };

        try
        {
            window.Show();
            window.UpdateLayout();

            var container = Assert.Single(
                list.GetVisualDescendants().OfType<ListBoxItem>());
            var presenter = Assert.Single(
                container.GetVisualDescendants().OfType<ContentPresenter>(),
                candidate => candidate.Name == "PART_ContentPresenter");
            Assert.Equal(
                Color.Parse("#172033"),
                Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Foreground).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    [AvaloniaFact]
    public void AccountPageHeightRefit_RestoresTheAccountListScrollOffset()
    {
        var content = new Border { Width = 200, Height = 2000 };
        var scrollViewer = new ScrollViewer
        {
            Width = 220,
            Height = 120,
            Content = content
        };
        var window = new Window { Width = 260, Height = 160, Content = scrollViewer };

        try
        {
            window.Show();
            window.UpdateLayout();
            scrollViewer.Offset = new Vector(0, 900);
            window.UpdateLayout();
            var offsetBeforeRefit = scrollViewer.Offset;
            Assert.True(offsetBeforeRefit.Y > 0);

            scrollViewer.Offset = default;
            var restore = typeof(MainWindow).GetMethod(
                "RestoreAccountListScrollOffset",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

            Assert.NotNull(restore);
            restore.Invoke(null, [scrollViewer, offsetBeforeRefit]);

            Assert.Equal(offsetBeforeRefit.X, scrollViewer.Offset.X, precision: 2);
            Assert.Equal(offsetBeforeRefit.Y, scrollViewer.Offset.Y, precision: 2);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(Key.Delete, KeyModifiers.None, true, false, true)]
    [InlineData(Key.D, KeyModifiers.Control, true, false, true)]
    [InlineData(Key.D, KeyModifiers.Control, true, true, false)]
    [InlineData(Key.D, KeyModifiers.Control | KeyModifiers.Shift, true, false, false)]
    [InlineData(Key.Delete, KeyModifiers.None, true, true, false)]
    [InlineData(Key.Delete, KeyModifiers.None, false, false, false)]
    [InlineData(Key.Delete, KeyModifiers.Control, true, false, false)]
    [InlineData(Key.Back, KeyModifiers.None, true, false, false)]
    public void AccountDeleteShortcut_RequiresPlainDeleteOutsideTextEditing(
        Key key,
        KeyModifiers modifiers,
        bool canDelete,
        bool isTextEditing,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldHandleAccountDeleteKey",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [key, modifiers, canDelete, isTextEditing]));
    }

    [AvaloniaFact]
    public void SearchableBrandIconPicker_FiltersNamesAndKeepsPopupInsideWindow()
    {
        var options = new[]
        {
            new BrandIconOption(null, "Automatic"),
            new BrandIconOption("paypal", "PayPal"),
            new BrandIconOption("proton", "Proton")
        };
        var picker = new SearchableComboBox
        {
            ItemsSource = options,
            PopupWidth = 420,
            PreferredWidth = 420,
            SelectedItem = options[0]
        };
        var window = new Window
        {
            Width = 380,
            Content = new Border
            {
                Margin = new Thickness(30),
                Child = picker
            }
        };

        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.Equal(options, picker.FilteredItems);

            picker.SearchText = "pro";

            Assert.Equal([options[2]], picker.FilteredItems);
            Assert.Same(options[0], picker.SelectedItem);

            picker.SearchText = string.Empty;

            Assert.Equal(options, picker.FilteredItems);

            var dropDownButton = Assert.Single(
                picker.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PART_DropDownButton");
            dropDownButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var origin = picker.TranslatePoint(new Point(0, 0), window);

            Assert.NotNull(origin);
            Assert.True(picker.Bounds.Width <= 320);
            Assert.True(
                origin.Value.X + picker.EffectivePopupWidth
                    <= window.ClientSize.Width - 12 + 0.01);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SearchableBrandIconPicker_RanksExactPrefixAndPartialMatches()
    {
        var options = new[]
        {
            new BrandIconOption("digitalocean", "DigitalOcean"),
            new BrandIconOption("gitlab", "GitLab"),
            new BrandIconOption("git", "Git"),
            new BrandIconOption("github", "GitHub")
        };
        var picker = new SearchableComboBox { ItemsSource = options };

        picker.SearchText = "git";

        Assert.Equal(
            [options[2], options[1], options[3], options[0]],
            picker.FilteredItems);
    }

    [AvaloniaTheory]
    [InlineData("a")]
    [InlineData("e")]
    [InlineData("i")]
    [InlineData("o")]
    [InlineData("u")]
    public void SearchableBrandIconPicker_FilteringSelectedItemDoesNotClosePopup(
        string searchText)
    {
        var options = new[]
        {
            new BrandIconOption(null, "Automatic issuer match"),
            new BrandIconOption("github", "GitHub"),
            new BrandIconOption("paypal", "PayPal")
        };
        var picker = new SearchableComboBox
        {
            ItemsSource = options,
            SelectedItem = options[0]
        };
        var window = new Window { Content = picker };

        try
        {
            window.Show();
            window.UpdateLayout();
            var dropDownButton = Assert.Single(
                picker.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PART_DropDownButton");
            var popup = Assert.Single(
                picker.GetVisualDescendants().OfType<Popup>(),
                candidate => candidate.Name == "PART_Popup");

            dropDownButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.True(popup.IsOpen);

            picker.SearchText = searchText;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.True(popup.IsOpen);
            Assert.Same(options[0], picker.SelectedItem);
            Assert.Contains(options[0], picker.FilteredItems);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SearchableBrandIconPicker_UserSelectionKeepsTwoWayBindingActive()
    {
        var options = new[]
        {
            new BrandIconOption(null, "Automatic"),
            new BrandIconOption(null, "Choose custom SVG", IsCustomPickerAction: true)
        };
        var selection = new TestSelectionModel(options[0], options[1]);
        var picker = new SearchableComboBox
        {
            ItemsSource = options
        };
        picker.Bind(
            SearchableComboBox.SelectedItemProperty,
            new Binding(nameof(TestSelectionModel.SelectedItem))
            {
                Source = selection,
                Mode = BindingMode.TwoWay
            });
        var window = new Window { Content = picker };

        try
        {
            window.Show();
            window.UpdateLayout();
            var dropDownButton = Assert.Single(
                picker.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PART_DropDownButton");
            var popup = Assert.Single(
                picker.GetVisualDescendants().OfType<Popup>(),
                candidate => candidate.Name == "PART_Popup");

            dropDownButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var items = Assert.Single(
                popup.Child!.GetVisualDescendants().OfType<ListBox>(),
                list => list.Name == "PART_ItemsList");
            items.SelectedItem = options[1];

            Assert.False(popup.IsOpen);
            Assert.Same(options[0], selection.SelectedItem);

            selection.RestorePreviousSelection();
            Dispatcher.UIThread.RunJobs();

            Assert.Same(options[0], picker.SelectedItem);
            Assert.Same(options[0], items.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AccountList_RevealScrollsImportedRowWithoutSelectingIt()
    {
        var accounts = Enumerable.Range(0, 50)
            .Select(index => new AccountListItemViewModel(
                Guid.NewGuid(),
                $"Issuer {index:00}",
                $"account-{index:00}"))
            .ToArray();
        var list = new ContextPreservingAccountListBox
        {
            Width = 220,
            Height = 120,
            ItemsSource = accounts
        };
        var window = new Window { Width = 260, Height = 160, Content = list };

        try
        {
            window.Show();
            list.ApplyTemplate();
            window.UpdateLayout();

            list.RevealAccount(accounts[^1]);
            await Dispatcher.UIThread.InvokeAsync(
                static () => { },
                DispatcherPriority.Loaded);
            window.UpdateLayout();

            Assert.Null(list.SelectedItem);
            Assert.Contains(
                list.GetVisualDescendants().OfType<ListBoxItem>(),
                item => ReferenceEquals(item.DataContext, accounts[^1]));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountEditorScrollPosition_IsResetBeforeEachPresentation()
    {
        var scrollViewer = new ScrollViewer
        {
            Width = 240,
            Height = 160,
            Content = new Border { Width = 240, Height = 800 }
        };
        var window = new Window { Content = scrollViewer };

        try
        {
            window.Show();
            window.UpdateLayout();
            scrollViewer.Offset = new Vector(0, 320);
            window.UpdateLayout();
            Assert.True(scrollViewer.Offset.Y > 0);
            var reset = typeof(MainWindow).GetMethod(
                "ResetScrollPosition",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

            Assert.NotNull(reset);
            reset.Invoke(null, [scrollViewer]);

            Assert.Equal(default, scrollViewer.Offset);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(Key.Escape, true, true, true)]
    [InlineData(Key.Escape, true, false, false)]
    [InlineData(Key.Escape, false, true, false)]
    [InlineData(Key.Enter, true, true, false)]
    public void EscapeClearsGroupFilterOnlyOnVisibleFilteredAccountList(
        Key key,
        bool isAccountListVisible,
        bool hasSelectedGroup,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldClearGroupFilterOnEscape",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expected,
            policy.Invoke(null, [key, isAccountListVisible, hasSelectedGroup]));
    }

    [Theory]
    [InlineData(Key.A, Key.A, KeyModifiers.Control, true, false, true)]
    [InlineData(Key.E, Key.E, KeyModifiers.Control, true, false, true)]
    [InlineData(Key.A, Key.A, KeyModifiers.Control, true, true, false)]
    [InlineData(Key.E, Key.E, KeyModifiers.Control, false, false, false)]
    [InlineData(Key.A, Key.E, KeyModifiers.Control, true, false, false)]
    [InlineData(Key.A, Key.A, KeyModifiers.Control | KeyModifiers.Shift, true, false, false)]
    public void AccountCommandShortcuts_RequireExactControlKeyOutsideTextEditors(
        Key key,
        Key expectedKey,
        KeyModifiers modifiers,
        bool canExecute,
        bool isTextEditing,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldHandleAccountCommandShortcut",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expected,
            policy.Invoke(null, [key, expectedKey, modifiers, canExecute, isTextEditing]));
    }

    [Theory]
    [InlineData(Key.L, KeyModifiers.Control, true, true)]
    [InlineData(Key.L, KeyModifiers.Control, false, false)]
    [InlineData(Key.L, KeyModifiers.Control | KeyModifiers.Shift, true, false)]
    [InlineData(Key.K, KeyModifiers.Control, true, false)]
    public void LockShortcut_RequiresExactControlLAndAvailableLock(
        Key key,
        KeyModifiers modifiers,
        bool canLock,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldHandleLockShortcut",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [key, modifiers, canLock]));
    }

    [Theory]
    [InlineData(Key.C, KeyModifiers.Control, true, false, true)]
    [InlineData(Key.C, KeyModifiers.Control, true, true, false)]
    [InlineData(Key.C, KeyModifiers.Control, false, false, false)]
    [InlineData(Key.C, KeyModifiers.Control | KeyModifiers.Shift, true, false, false)]
    [InlineData(Key.C, KeyModifiers.None, true, false, false)]
    [InlineData(Key.V, KeyModifiers.Control, true, false, false)]
    public void AccountCopyShortcut_RequiresControlCWithoutSelectedText(
        Key key,
        KeyModifiers modifiers,
        bool canCopy,
        bool preserveTextCopy,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldHandleAccountCopyKey",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [key, modifiers, canCopy, preserveTextCopy]));
    }

    [Theory]
    [InlineData(Key.Down, KeyModifiers.None, true, true, true)]
    [InlineData(Key.Down, KeyModifiers.None, false, true, false)]
    [InlineData(Key.Down, KeyModifiers.None, true, false, false)]
    [InlineData(Key.Down, KeyModifiers.Control, true, true, false)]
    [InlineData(Key.Up, KeyModifiers.None, true, true, false)]
    public void SearchDownArrow_MovesFocusOnlyToAnAvailableAccountList(
        Key key,
        KeyModifiers modifiers,
        bool canNavigate,
        bool isSearchSource,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldMoveFocusFromSearch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [key, modifiers, canNavigate, isSearchSource]));
    }

    [AvaloniaFact]
    public async Task SearchDownArrow_FocusesTheSelectedAccountContainer()
    {
        var account = new AccountListItemViewModel(Guid.NewGuid(), "Issuer", "account");
        var list = new ContextPreservingAccountListBox
        {
            Width = 220,
            Height = 120,
            ItemsSource = new[] { account },
            SelectedItem = account
        };
        var search = new TextBox();
        var window = new Window
        {
            Width = 260,
            Height = 200,
            Content = new StackPanel { Children = { search, list } }
        };

        try
        {
            window.Show();
            window.UpdateLayout();
            search.Focus();
            list.FocusAccount(account);
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded);

            var container = Assert.Single(
                list.GetVisualDescendants().OfType<ListBoxItem>(),
                item => ReferenceEquals(item.DataContext, account));
            Assert.True(container.IsFocused);
            Assert.False(search.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountList_ArrowNavigationMovesSelectionAndKeyboardFocus()
    {
        var first = new AccountListItemViewModel(Guid.NewGuid(), "First", "account");
        var second = new AccountListItemViewModel(Guid.NewGuid(), "Second", "account");
        var list = new ContextPreservingAccountListBox
        {
            Width = 220,
            Height = 120,
            ItemsSource = new[] { first, second },
            SelectedItem = first
        };
        var window = new Window { Width = 260, Height = 160, Content = list };

        try
        {
            window.Show();
            window.UpdateLayout();
            list.FocusAccount(first);

            window.KeyPress(
                Key.Down,
                RawInputModifiers.None,
                PhysicalKey.ArrowDown,
                null);

            Assert.Same(second, list.SelectedItem);
            Assert.True(Assert.Single(
                list.GetVisualDescendants().OfType<ListBoxItem>(),
                item => ReferenceEquals(item.DataContext, second)).IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(Key.Up, KeyModifiers.None, true, true, true, true)]
    [InlineData(Key.Up, KeyModifiers.None, true, true, false, false)]
    [InlineData(Key.Up, KeyModifiers.None, true, false, true, false)]
    [InlineData(Key.Up, KeyModifiers.None, false, true, true, false)]
    [InlineData(Key.Up, KeyModifiers.Control, true, true, true, false)]
    [InlineData(Key.Down, KeyModifiers.None, true, true, true, false)]
    public void FirstSearchResultUpArrow_ReturnsFocusOnlyToVisibleSearch(
        Key key,
        KeyModifiers modifiers,
        bool canNavigate,
        bool isListSource,
        bool isAtFirstResult,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldMoveFocusToSearch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(
            expected,
            policy.Invoke(null, [key, modifiers, canNavigate, isListSource, isAtFirstResult]));
    }

    [Theory]
    [InlineData(Key.F, KeyModifiers.Control, true, true)]
    [InlineData(Key.F, KeyModifiers.Control, false, false)]
    [InlineData(Key.F, KeyModifiers.Control | KeyModifiers.Shift, true, false)]
    [InlineData(Key.G, KeyModifiers.Control, true, false)]
    public void SearchShortcut_RequiresExactControlFAndAvailableSearch(
        Key key,
        KeyModifiers modifiers,
        bool canFocus,
        bool expected)
    {
        var policy = typeof(MainWindow).GetMethod(
            "ShouldFocusAccountSearch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(policy);
        Assert.Equal(expected, policy.Invoke(null, [key, modifiers, canFocus]));
    }

    [AvaloniaFact]
    public void AccountCopyShortcut_PreservesCopyingSelectedSearchText()
    {
        var policy = typeof(MainWindow).GetMethod(
            "HasSelectedText",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var searchBox = new TextBox { Text = "github" };

        searchBox.SelectionStart = searchBox.SelectionEnd = searchBox.Text.Length;
        Assert.False((bool)policy!.Invoke(null, [searchBox])!);

        searchBox.SelectionStart = 0;
        Assert.True((bool)policy.Invoke(null, [searchBox])!);
    }

    [AvaloniaFact]
    public void WindowNotificationBanner_UsesSharedBottomNonInteractiveOverlay()
    {
        var application = Assert.IsType<App>(Application.Current);
        var previousThemeVariant = application.RequestedThemeVariant;
        application.RequestedThemeVariant = ThemeVariant.Dark;
        var notification = new NotificationBanner
        {
            Width = 240,
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Severity = NotificationSeverity.Success,
            Text = "Synthetic account saved"
        };
        notification.Classes.Add("toast");
        var content = new Border { Height = 300 };
        var host = new Grid { Children = { content, notification } };
        var window = new Window { Content = host };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Equal(300, content.Bounds.Height);
            Assert.True(notification.IsVisible);
            Assert.False(notification.IsHitTestVisible);
            Assert.Equal(VerticalAlignment.Bottom, notification.VerticalAlignment);
            Assert.Equal(HorizontalAlignment.Center, notification.HorizontalAlignment);
            var banner = Assert.Single(
                notification.GetVisualDescendants().OfType<Border>(),
                border => border.Name == "PART_Banner");
            Assert.Equal(new Thickness(1), banner.BorderThickness);
            Assert.Equal(new CornerRadius(9), banner.CornerRadius);
            Assert.Equal(default, banner.BoxShadow);
            var severityIcon = Assert.Single(
                notification.GetVisualDescendants().OfType<SymbolIcon>(),
                icon => icon.Kind == SymbolIconKind.Information);
            Assert.Equal(16, severityIcon.IconSize);
            var message = Assert.Single(
                notification.GetVisualDescendants().OfType<TextBlock>(),
                textBlock => textBlock.Text == "Synthetic account saved");
            Assert.Equal(FontWeight.Normal, message.FontWeight);
            Assert.True(notification.TryFindResource(
                "BrushSuccess",
                ThemeVariant.Dark,
                out var successBrush));
            Assert.Equal(
                Assert.IsType<SolidColorBrush>(successBrush).Color,
                Assert.IsType<SolidColorBrush>(severityIcon.Foreground).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousThemeVariant;
        }
    }

    [AvaloniaFact]
    public void ToolbarIconStyle_LeavesFullHeightForSearchSymbol()
    {
        var symbol = new SymbolIcon
        {
            Kind = SymbolIconKind.Search,
            IconSize = 16
        };
        var button = new Button { Content = symbol };
        button.Classes.Add("icon");
        var window = new Window { Content = button };

        try
        {
            window.Show();
            button.ApplyTemplate();
            symbol.ApplyTemplate();
            window.UpdateLayout();

            Assert.Equal(16, symbol.Bounds.Width);
            Assert.Equal(16, symbol.Bounds.Height);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void LanguageFlagBinding_DecodesAndProducesImageSource()
    {
        using var flags = new AvaloniaLanguageFlagProvider();
        var localization = new AvaloniaLocalizationService(
            new ResourceDictionary(),
            new AvaloniaStringCatalog(),
            flags);
        var flagLanguages = localization.SupportedLanguages.Where(option => option.HasFlag).ToArray();
        Assert.Equal(["en", "de", "fr", "es", "zh-Hans"], flagLanguages.Select(option => option.CultureName));
        var images = flagLanguages.Select(option =>
        {
            var image = new Image { DataContext = option };
            image.Bind(Image.SourceProperty, new Binding(nameof(LanguageOption.Icon)));
            return image;
        }).ToArray();
        var window = new Window
        {
            Content = new StackPanel { Children = { images[0], images[1] } }
        };

        try
        {
            window.Show();

            Assert.All(images, image =>
            {
                Assert.NotNull(image.Source);
                Assert.True(image.Source.Size.Width > 0);
                Assert.True(image.Source.Size.Height > 0);
            });
            Assert.NotSame(images[0].Source, images[1].Source);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(360)]
    [InlineData(860)]
    public void ToolbarLanguageSelector_ShowsSimplifiedChineseFlagAndAccessibleName(int width)
    {
        var window = new MainWindow { Width = width };
        using var flags = new AvaloniaLanguageFlagProvider();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog(), flags);
        localization.ApplyCulture("zh-CN");
        try
        {
            window.Show();
            Named<Grid>(window, "AuthorizedShell").IsVisible = true;
            var picker = Named<ComboBox>(window, "LanguageSelector");
            picker.ItemsSource = localization.SupportedLanguages;
            picker.SelectedItem = localization.CurrentLanguage;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            var option = Assert.IsType<LanguageOption>(picker.SelectedItem);
            Assert.Equal("zh-Hans", option.CultureName);
            Assert.True(option.HasFlag);
            var flag = Assert.Single(picker.GetVisualDescendants().OfType<Image>(), image => image.IsEffectivelyVisible);
            Assert.Same(option.Icon, flag.Source);
            Assert.Equal(Stretch.Uniform, flag.Stretch);
            var flagHost = Assert.IsType<Grid>(flag.GetVisualParent());
            Assert.Equal("简体中文", AutomationProperties.GetName(flagHost));
            Assert.Equal("简体中文", ToolTip.GetTip(flagHost));
            var origin = flag.TranslatePoint(default, picker)!.Value;
            Assert.InRange(origin.X, 0, picker.Bounds.Width - flag.Bounds.Width + 1);
            Assert.InRange(origin.Y, 0, picker.Bounds.Height - flag.Bounds.Height + 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CameraScannerDialog_LoadsRealXaml()
    {
        var window = new CameraScannerDialogWindow();

        try
        {
            window.Show();

            Assert.Single(window.GetVisualDescendants().OfType<Image>());
            var progress = Assert.Single(window.GetVisualDescendants().OfType<ProgressBar>());
            Assert.False(progress.IsIndeterminate);
            Assert.Equal(
                4,
                window.GetVisualDescendants().OfType<Button>().Count(button => button.IsVisible));
            Assert.Empty(window.GetVisualDescendants().OfType<ProductTitleBar>());
            Assert.Equal(WindowDecorations.None, window.WindowDecorations);
            Assert.Equal(560, window.Width);
            Assert.Equal(420, window.Height);
            Assert.NotNull(window.FindControl<CameraScanOverlay>("ScanTargetOverlay"));
            Assert.False(ToolTip.GetIsOpen(window.FindControl<Button>("ScannerHelpButton")!));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountRow_WithoutAccountNameOmitsSecondaryLine()
    {
        var row = new AccountRow { Issuer = "Issuer" };
        var window = new Window { Content = row };

        try
        {
            window.Show();
            row.ApplyTemplate();
            window.UpdateLayout();

            var text = row.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Equal(2, text.Length);
            Assert.Equal("Issuer", text[0].Text);
            Assert.False(text[1].IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CameraScannerDialog_ImageButtonSizesToLocalizedContent()
    {
        var window = new CameraScannerDialogWindow();

        try
        {
            window.Show();
            var button = window.FindControl<Button>("OpenQrImageButton")!;
            button.Content = "QR-Bild importieren";
            window.UpdateLayout();

            Assert.True(double.IsNaN(button.Width));
            Assert.True(button.Bounds.Width > 100);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ConfirmationDialog_UsesChromelessDistinctDialogSurface()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Dark;
        var window = new ConfirmationDialogWindow();

        try
        {
            window.Show();

            Assert.Equal(WindowDecorations.None, window.WindowDecorations);
            Assert.Equal(WindowStartupLocation.CenterOwner, window.WindowStartupLocation);
            Assert.Equal(SizeToContent.Height, window.SizeToContent);
            Assert.False(window.CanResize);
            Assert.False(window.ShowInTaskbar);
            Assert.Equal(520, window.Width);
            Assert.Equal(320, window.MinWidth);
            Assert.True(window.TryFindResource("BrushDialogSurface", ThemeVariant.Dark, out var themeSurface));
            var frame = Assert.IsType<Border>(window.Content);
            Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(themeSurface).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background).Color);
            Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void StandardActionDialogs_HaveNoVisibleTitleBar()
    {
        Window[] windows =
        [
            new ConfirmationDialogWindow(),
            new PasswordDialogWindow(),
            new ChoiceDialogWindow()
        ];

        try
        {
            foreach (var window in windows)
            {
                window.Show();

                Assert.Equal(WindowDecorations.None, window.WindowDecorations);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<ProductTitleBar>(),
                    titleBar => titleBar.IsEffectivelyVisible);
            }
        }
        finally
        {
            foreach (var window in windows)
                window.Close();
        }
    }

    [AvaloniaFact]
    public void RecoveryChoiceDialog_ShortMessageUsesCompactHeight()
    {
        var window = new ChoiceDialogWindow
        {
            DataContext = new ChoiceDialogViewModel(new ChoiceDialogRequest(
                "Review older accounts",
                "One older account is available.",
                NotificationSeverity.Information,
                "Keep current",
                "Use older",
                "Cancel"))
        };
        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.True(window.Bounds.Height < 450,
                $"A short recovery choice should fit compactly, but is {window.Bounds.Height} high.");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OlderVaultChoiceDialog_FitsCompactOwnerInEveryLocale()
    {
        var catalog = new AvaloniaStringCatalog();
        foreach (var cultureName in new[] { "en", "de", "fr", "es" })
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            var request = new ChoiceDialogRequest(
                catalog.Get(AvaloniaStringKeys.OlderVaultRecoveryTitle, culture),
                catalog.Get(AvaloniaStringKeys.OlderVaultConflictMessage, culture),
                NotificationSeverity.Warning,
                catalog.Get(AvaloniaStringKeys.OlderVaultContinueCurrent, culture),
                catalog.Get(AvaloniaStringKeys.OlderVaultReviewOlder, culture),
                catalog.Get(AvaloniaStringKeys.Cancel, culture));
            var window = new ChoiceDialogWindow
            {
                DataContext = new ChoiceDialogViewModel(request),
                Width = 348,
                MaxWidth = 348,
                MaxHeight = 508
            };
            try
            {
                var card = Assert.Single(window.GetLogicalDescendants().OfType<Border>(),
                    value => value.Classes.Contains("dialog-message-card"));
                Assert.IsType<TextBlock>(card.Child).Width = 248;
                window.Show();
                window.UpdateLayout();

                Assert.True(window.Bounds.Height <= 540,
                    $"The {cultureName} older-vault choice exceeds the compact window height.");
                foreach (var button in window.GetVisualDescendants().OfType<Button>())
                {
                    var lowerRight = button.TranslatePoint(
                        new Point(button.Bounds.Width, button.Bounds.Height), window);
                    Assert.NotNull(lowerRight);
                    Assert.True(lowerRight.Value.X <= window.Bounds.Width + 0.5
                        && lowerRight.Value.Y <= window.Bounds.Height + 0.5,
                        $"A {cultureName} older-vault action ends at {lowerRight.Value} inside {window.Bounds.Size}.");
                }
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void SharedLanguageFlagImage_LoadsEveryMobileLanguageFlag()
    {
        var flags = new[] { "en", "de", "fr", "es", "zh-Hans" }
            .Select(cultureName => new LanguageFlagImage { CultureName = cultureName })
            .ToArray();
        var window = new Window
        {
            Content = new StackPanel { Children = { flags[0], flags[1], flags[2], flags[3], flags[4] } }
        };

        try
        {
            window.Show();
            Assert.All(flags, flag =>
            {
                Assert.NotNull(flag.Source);
                Assert.True(flag.Source.Size.Width > 0);
                Assert.True(flag.Source.Size.Height > 0);
            });
            Assert.Equal(flags.Length, flags.Select(flag => flag.Source).Distinct().Count());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ConfirmationDialog_UsesTheSameReadableWidthForDestructiveActions()
    {
        var window = new ConfirmationDialogWindow
        {
            DataContext = new ConfirmationDialogViewModel(new ConfirmationDialogRequest(
                "Delete account",
                "Delete this account?",
                NotificationSeverity.Warning,
                "Delete",
                "Cancel",
                IsDestructive: true))
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Contains("destructive", window.Classes);
            Assert.Equal(520, window.Width);
            Assert.Equal(320, window.MinWidth);
            Assert.Equal(WindowStartupLocation.CenterOwner, window.WindowStartupLocation);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ConfirmationDialog_FormatsLongMessagesAsReadableMultilineContent()
    {
        const string message = "New accounts to import: 4\nExisting accounts skipped: 16\n"
            + "A recovery backup will be created before any changes are made.";
        var window = new ConfirmationDialogWindow
        {
            DataContext = new ConfirmationDialogViewModel(new ConfirmationDialogRequest(
                "Restore backup",
                message,
                NotificationSeverity.Warning,
                "Restore backup",
                "Cancel"))
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            var messageCard = window.FindControl<Border>("DialogMessageCard");
            Assert.NotNull(messageCard);
            Assert.Contains("dialog-message-card", messageCard.Classes);
            var messageText = Assert.IsType<TextBlock>(messageCard.Child);
            Assert.Equal(TextAlignment.Left, messageText.TextAlignment);
            Assert.Equal(TextWrapping.Wrap, messageText.TextWrapping);
            Assert.True(messageText.TextLayout.TextLines.Count >= 3);
            Assert.True(window.Bounds.Width <= 520);
            Assert.All(
                window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible),
                button => Assert.True(button.MinWidth >= 112));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ConfirmationDialog_ShowsIssuerBrandWhenAvailable()
    {
        var brand = new BrandInfo(
            "bitwarden",
            "Bitwarden",
            "BW",
            "#246BCE",
            new SolidColorBrush(Color.Parse("#246BCE")),
            "M0,0 L1,0 L1,1 Z");
        var window = new ConfirmationDialogWindow
        {
            DataContext = new ConfirmationDialogViewModel(new ConfirmationDialogRequest(
                "Delete account",
                "Delete this account?",
                NotificationSeverity.Warning,
                "Delete",
                "Cancel",
                IsDestructive: true)
            {
                AccountIssuer = "Bitwarden",
                AccountName = "peggy@example.test",
                AccountBrand = brand
            })
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.True(window.FindControl<BrandTile>("DeleteAccountBrandTile")!.IsEffectivelyVisible);
            Assert.False(window.FindControl<Grid>("DeleteAccountFallbackBadge")!.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(320, 360, "de", "demo-account-with-a-long-label@example.test")]
    [InlineData(410, 640, "de", "demo@example.test")]
    [InlineData(520, 640, "fr", null)]
    [InlineData(640, 800, "en", "demo@example.test")]
    public void ConfirmationDialog_ShowsAccountIdentityAndWarningWithVisibleActions(int width, int ownerHeight, string locale, string? accountName)
    {
        var owner = new Window { Width = width + 32, Height = ownerHeight };
        var window = new ConfirmationDialogWindow();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(locale);
        var warning = localization.GetString(AvaloniaStringKeys.DeleteAccountPrompt);
        var model = new ConfirmationDialogViewModel(new ConfirmationDialogRequest(
            localization.GetString(AvaloniaStringKeys.DeleteAccount),
            warning,
            NotificationSeverity.Warning,
            localization.GetString(AvaloniaStringKeys.Delete),
            localization.GetString(AvaloniaStringKeys.Cancel),
            IsDestructive: true)
        {
            AccountIssuer = "Example service",
            AccountName = accountName
        });
        var results = new List<bool>();
        model.CloseRequested += results.Add;
        window.DataContext = model;

        try
        {
            owner.Show();
            owner.UpdateLayout();
            typeof(ConfirmationDialogWindow).GetMethod("ConfigureForOwner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(window, [owner, true]);
            _ = window.ShowDialog<bool>(owner);
            Assert.Equal(
                Math.Min(width, (width + 32) * 0.8),
                window.Width,
                precision: 2);
            var scroll = Named<ScrollViewer>(window, "DialogContentScroll");
            var badge = Named<Border>(window, "DeleteAccountHeaderBadge");
            var header = Assert.IsType<Grid>(badge.Parent);
            var headerIcon = Assert.IsType<SymbolIcon>(badge.Child);
            var trash = Assert.Single(badge.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>());
            var title = Assert.Single(header.GetVisualDescendants().OfType<TextBlock>());
            var issuer = Named<TextBlock>(window, "DeleteAccountIssuer");
            var name = Named<TextBlock>(window, "DeleteAccountName");
            var warningText = Named<TextBlock>(window, "DeleteAccountWarningMessage");
            var detailText = Named<TextBlock>(window, "DeleteAccountWarningDetail");
            var frame = Named<Border>(window, "DeleteAccountDialogFrame");
            var close = Named<Button>(window, "CloseAccountDeleteButton");
            var cancel = Named<Button>(window, "CancelAccountDeleteButton");
            var confirm = Named<Button>(window, "ConfirmAccountDeleteButton");
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                window.RequestedThemeVariant = theme;
                window.UpdateLayout();
                Assert.Equal(
                    Colors.Transparent,
                    Assert.IsAssignableFrom<ISolidColorBrush>(window.BorderBrush).Color);
                Assert.Equal(new Thickness(0), window.BorderThickness);
                Assert.True(window.TryFindResource("DesktopWindowCornerRadius", theme, out var themeRadius));
                Assert.Equal(Assert.IsType<CornerRadius>(themeRadius), window.CornerRadius);
                Assert.True(window.TryFindResource("DesktopDialogBorderThickness", theme, out var themeOutline));
                Assert.Equal(Assert.IsType<Thickness>(themeOutline), frame.BorderThickness);
                Assert.Equal(window.CornerRadius, frame.CornerRadius);
                var borderBrushKey = OperatingSystem.IsLinux() ? "BrushDialogBorderStrong" : "BrushDialogBorder";
                Assert.True(window.TryFindResource(borderBrushKey, theme, out var themeBorder));
                Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(themeBorder).Color,
                    Assert.IsAssignableFrom<ISolidColorBrush>(frame.BorderBrush).Color);
                var glyph = Assert.IsAssignableFrom<Geometry>(trash.RenderedGeometry);
                var glyphCenter = trash.TranslatePoint(glyph.Bounds.Center, badge);
                Assert.NotNull(glyphCenter);
                Assert.InRange(Math.Abs(glyphCenter.Value.X - badge.Bounds.Width / 2), 0, 0.5);
                Assert.InRange(Math.Abs(glyphCenter.Value.Y - badge.Bounds.Height / 2), 0, 0.5);
                Assert.Equal(model.AccountIssuer, issuer.Text);
                Assert.Equal(!string.IsNullOrEmpty(accountName), name.IsEffectivelyVisible);
                Assert.Equal(accountName, name.Text);
                Assert.Equal(model.Title, title.Text);
                Assert.Equal(warning, warningText.Text);
                Assert.False(detailText.IsEffectivelyVisible);
                Assert.True(window.TryFindResource("FontSizeHeading", theme, out var headingSize));
                Assert.Equal(Assert.IsType<double>(headingSize), title.FontSize);
                Assert.Equal(title.FontSize, headerIcon.IconSize);
                Assert.InRange(Math.Abs(title.Bounds.Center.Y - badge.Bounds.Center.Y), 0, 0.5);
                Assert.Equal(32, close.Bounds.Height);
                Assert.Equal(window.FontSize, Assert.IsType<SymbolIcon>(close.Content).IconSize);
                foreach (var text in new[] { issuer, name, warningText, detailText }.Where(text => text.IsEffectivelyVisible))
                {
                    Assert.Equal(window.FontSize, text.FontSize);
                    Assert.Equal(FontWeight.Normal, text.FontWeight);
                    Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1);
                }
                Assert.Equal(0, scroll.ScrollBarMaximum.X);
                Assert.False(window.FindControl<Border>("DialogMessageCard")!.IsEffectivelyVisible);
                Assert.Equal(cancel.Bounds.Width, confirm.Bounds.Width, 1);
                foreach (var button in new[] { cancel, confirm })
                {
                    Assert.True(button.IsEffectivelyVisible);
                    Assert.True(button.Bounds.Height >= 42);
                    var label = Assert.IsType<SymbolIconLabel>(button.Content);
                    var text = Assert.Single(label.GetVisualDescendants().OfType<TextBlock>());
                    Assert.Equal(window.FontSize, text.FontSize);
                    Assert.Equal(text.FontSize, label.IconSize);
                    Assert.Equal(FontWeight.Normal, text.FontWeight);
                    var center = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
                    var windowCenter = button.TranslatePoint(center, window)!.Value;
                    Assert.InRange(windowCenter.Y + center.Y, 0, window.ClientSize.Height);
                    AssertCenteredContent(button);
                    window.MouseMove(windowCenter);
                    window.UpdateLayout();
                    Assert.True(button.IsPointerOver);
                    AssertCenteredContent(button);
                    window.MouseMove(new Point(-1, -1));
                    button.Focus(NavigationMethod.Tab);
                    window.UpdateLayout();
                    Assert.True(button.IsFocused);
                    AssertCenteredContent(button);
                    button.IsEnabled = false;
                    window.UpdateLayout();
                    AssertCenteredContent(button);
                    button.IsEnabled = true;
                }
            }

            if (ownerHeight == 360)
            {
                Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
                scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height);
                window.UpdateLayout();
                var warningBottom = warningText.TranslatePoint(new Point(0, warningText.Bounds.Height), scroll)!.Value.Y;
                Assert.InRange(warningBottom, 0, scroll.Bounds.Height + 1);
                scroll.Offset = default;
                window.UpdateLayout();
            }

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal([false], results);
            ClickControl(window, close);
            Assert.Equal([false, false], results);
            ClickControl(window, confirm);
            Assert.Equal([false, false, true], results);
        }
        finally
        {
            window.Close();
            owner.Close();
        }

        static void AssertCenteredContent(Button button)
        {
            var label = Assert.IsType<SymbolIconLabel>(button.Content);
            var center = label.TranslatePoint(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2), button)!.Value;
            Assert.InRange(Math.Abs(center.Y - button.Bounds.Height / 2), 0, 1);
            Assert.InRange(Math.Abs(center.X - button.Bounds.Width / 2), 0, 1);
        }
    }

    [AvaloniaFact]
    public void DesktopWindows_UseNativeRoundedCorners()
    {
        var window = new Window();

        try
        {
            window.Show();

            Assert.Equal(
                Win32Properties.WindowCornerPreference.Round,
                Win32Properties.GetWindowCornerPreference(window));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QrPreviewDialog_TitleHasLeftPaddingWhenIconIsHidden()
    {
        var window = new QrPreviewDialogWindow();

        try
        {
            window.Show();
            var titleBar = Assert.Single(
                window.GetVisualDescendants().OfType<ProductTitleBar>());

            Assert.False(titleBar.ShowIcon);
            Assert.Equal(new Thickness(8, 0, 0, 0), titleBar.TitlePadding);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(360, false)]
    [InlineData(360, true)]
    [InlineData(600, false)]
    [InlineData(600, true)]
    public void ProductTitleBar_UsesThemeSurfaceAndCentersCaptionControls(int width, bool dark)
    {
        var titleBar = new ProductTitleBar { Title = "OTP Harbor", ShowMinimizeButton = true };
        var window = new Window
        {
            Width = width, Height = 200, Content = titleBar,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            var surface = Named<Border>(titleBar, "TitleBarSurface");
            Assert.Equal(Color.Parse(dark ? "#10243C" : "#F2F3F5"),
                Assert.IsAssignableFrom<ISolidColorBrush>(surface.Background).Color);
            Assert.Equal(Color.Parse(dark ? "#304B6D" : "#CAD2DE"),
                Assert.IsAssignableFrom<ISolidColorBrush>(surface.BorderBrush).Color);
            var logo = Assert.Single(titleBar.GetVisualDescendants().OfType<Image>());
            Assert.NotNull(logo.Source);
            Assert.True(logo.IsEffectivelyVisible);
            var title = Assert.Single(titleBar.GetVisualDescendants().OfType<TextBlock>());
            Assert.Equal("OTP Harbor", title.Text);
            Assert.True(title.TextLayout.Width <= title.Bounds.Width);
            var buttons = titleBar.GetVisualDescendants().OfType<Button>()
                .Where(button => button.IsEffectivelyVisible).ToArray();
            Assert.Equal(2, buttons.Length);
            Assert.Contains("titlebar-minimize", buttons[0].Classes);
            Assert.Contains("titlebar-close", buttons[1].Classes);
            foreach (var button in buttons)
            {
                Assert.Equal(HorizontalAlignment.Center, button.HorizontalContentAlignment);
                Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);
                Assert.Equal(34, button.Bounds.Width);
                Assert.Equal(33, button.Bounds.Height);
                AssertCentered(button);

                var buttonCenter = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
                window.MouseMove(button.TranslatePoint(buttonCenter, window)!.Value);
                window.UpdateLayout();
                Assert.True(button.IsPointerOver);
                AssertCentered(button);

                window.MouseMove(default);
                button.Focus(NavigationMethod.Tab);
                window.UpdateLayout();
                Assert.True(button.IsFocused);
                AssertCentered(button);

                button.IsEnabled = false;
                window.UpdateLayout();
                AssertCentered(button);
            }
        }
        finally
        {
            window.Close();
        }

        static void AssertCentered(Button button)
        {
            var glyph = Assert.Single(button.GetVisualDescendants().OfType<AvaloniaPath>());
            var center = glyph.TranslatePoint(new Point(glyph.Bounds.Width / 2, glyph.Bounds.Height / 2), button)!.Value;
            Assert.Equal(button.Bounds.Width / 2, center.X, 3);
            Assert.Equal(button.Bounds.Height / 2, center.Y, 3);
        }
    }

    [AvaloniaFact]
    public void ProductTitleBar_MinimizeButtonMinimizesOwningWindow()
    {
        var titleBar = new ProductTitleBar { ShowMinimizeButton = true };
        var window = new Window { Content = titleBar };

        try
        {
            window.Show();
            window.UpdateLayout();

            var minimizeButton = Assert.Single(
                titleBar.GetVisualDescendants().OfType<Button>(),
                button => button.Classes.Contains("titlebar-minimize"));

            Assert.True(minimizeButton.IsVisible);
            minimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(WindowState.Minimized, window.WindowState);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ProductTitleBar_MaximizeToggleRestoresOriginalWindowSize()
    {
        var titleBar = new ProductTitleBar();
        var window = new Window
        {
            Width = 420,
            Height = 300,
            MinWidth = 200,
            MinHeight = 150,
            Content = titleBar
        };

        try
        {
            window.Show();
            window.UpdateLayout();
            var originalSize = window.Bounds.Size;
            var toggle = typeof(ProductTitleBar).GetMethod(
                "ToggleMaximizedState",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.NotNull(toggle);

            toggle.Invoke(titleBar, [window]);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.Width = 900;
            window.Height = 700;

            toggle.Invoke(titleBar, [window]);
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Equal(originalSize.Width, window.Width, precision: 2);
            Assert.Equal(originalSize.Height, window.Height, precision: 2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QrPreviewDialog_EscapeClosesWindow()
    {
        var window = new QrPreviewDialogWindow();

        window.Show();
        window.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Escape
        });

        Assert.False(window.IsVisible);
    }

    [AvaloniaFact]
    public void MainWindow_LoadsRealXamlAndEssentialSurfaces()
    {
        var window = new MainWindow();

        try
        {
            window.Show();

            Assert.NotNull(window.Icon);
            Assert.Equal(WindowDecorations.None, window.WindowDecorations);
            Assert.Empty(window.KeyBindings);
            var titleBar = Assert.Single(window.GetVisualDescendants().OfType<ProductTitleBar>());
            Assert.Equal(window.Title, titleBar.Title);
            Assert.True(titleBar.ShowMinimizeButton);
            Assert.Empty(window.GetVisualDescendants().OfType<BusyOverlay>());
            var startupLoadingOverlay = Assert.IsType<Grid>(
                window.FindControl<Grid>("StartupLoadingOverlay"));
            var desktopStartupContent = Assert.IsType<Grid>(
                window.FindControl<Grid>("DesktopStartupContent"));
            var startupLoadingLogo = Assert.IsType<Image>(
                window.FindControl<Image>("StartupLoadingLogo"));
            var startupLoadingText = Assert.IsType<TextBlock>(
                window.FindControl<TextBlock>("StartupLoadingText"));
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.Loading],
                startupLoadingText.Text);
            Assert.Same(desktopStartupContent.Background, startupLoadingOverlay.Background);
            Assert.NotNull(startupLoadingLogo.Source);
            Assert.Single(startupLoadingOverlay.Transitions!);
            Assert.Single(desktopStartupContent.Transitions!);
            Assert.True(AssetLoader.Exists(new Uri(
                "avares://TOTP.UI.Avalonia.Desktop/Assets/Icons/app-1024.png")));
            Assert.True(window.GetVisualDescendants().OfType<Button>().Count() >= 5);
            Assert.True(window.GetVisualDescendants().OfType<Border>().Count() >= 5);
            Assert.NotEmpty(window.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Empty(window.GetVisualDescendants().OfType<TabControl>());
            Assert.True(AssetLoader.Exists(new Uri(
                "avares://TOTP.UI.Avalonia.Shared/Assets/flags/en.png")));
            Assert.True(AssetLoader.Exists(new Uri(
                "avares://TOTP.UI.Avalonia.Shared/Assets/flags/de.png")));
            var languageSelector = Named<ComboBox>(window, "LanguageSelector");
            Assert.Equal(64, languageSelector.MinWidth);
            Assert.Equal(HorizontalAlignment.Center, languageSelector.HorizontalContentAlignment);
            Assert.Equal(VerticalAlignment.Center, languageSelector.VerticalContentAlignment);
            AssertToolbarAutomationName(window, "AddAccountButton", AvaloniaStringKeys.AddAccount);
            AssertToolbarAutomationName(window, "ToggleSearchButton", AvaloniaStringKeys.SearchAccounts);
            AssertToolbarAutomationName(window, "ManageGroupsButton", AvaloniaStringKeys.CreateGroup);
            var manageGroupsButton = window.FindControl<Button>("ManageGroupsButton")!;
            var toggleSearchButton = window.FindControl<Button>("ToggleSearchButton")!;
            var clearSearchButton = window.FindControl<Button>("ClearSearchButton")!;
            var accountSearchBox = window.FindControl<TextBox>("AccountSearchBox")!;
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.Search],
                accountSearchBox.PlaceholderText);
            Assert.Equal(
                Application.Current.Resources[AvaloniaStringKeys.SearchAccounts],
                AutomationProperties.GetName(accountSearchBox));
            Assert.Equal(2, Grid.GetColumn(manageGroupsButton));
            Assert.Equal(3, Grid.GetColumn(toggleSearchButton));
            Assert.Equal(
                SymbolIconKind.FolderAdd,
                Assert.IsType<SymbolIcon>(manageGroupsButton.Content).Kind);
            AssertToolbarAutomationName(window, "ClearSearchButton", AvaloniaStringKeys.ClearSearch);
            Assert.Equal(24, clearSearchButton.Width);
            Assert.Equal(24, clearSearchButton.Height);
            Assert.Equal(24, clearSearchButton.MinWidth);
            Assert.Equal(24, clearSearchButton.MinHeight);
            Assert.Equal(HorizontalAlignment.Center, clearSearchButton.HorizontalContentAlignment);
            Assert.Equal(VerticalAlignment.Center, clearSearchButton.VerticalContentAlignment);
            Assert.Equal(new CornerRadius(12), clearSearchButton.CornerRadius);
            Assert.Contains("search-clear", clearSearchButton.Classes);
            var clearSearchIcon = Assert.IsType<SymbolIcon>(clearSearchButton.Content);
            Assert.Equal(SymbolIconKind.Close, clearSearchIcon.Kind);
            Assert.Equal(12, clearSearchIcon.IconSize);
            AssertToolbarAutomationName(window, "OpenSettingsButton", AvaloniaStringKeys.Settings);
            AssertToolbarAutomationName(window, "AccountSortButton", AvaloniaStringKeys.SortAccounts);
            var scanButton = window.FindControl<Button>("ScanQrButton")!;
            var settingsButton = window.FindControl<Button>("OpenSettingsButton")!;
            var sortButton = window.FindControl<Button>("AccountSortButton")!;
            Assert.Equal(
                new Thickness(0, 2, 0, 0),
                Assert.IsType<SymbolIcon>(scanButton.Content).Margin);
            Assert.Equal(
                new Thickness(0, 2, 0, 0),
                Assert.IsType<SymbolIcon>(sortButton.Content).Margin);
            var trailingActions = window.FindControl<StackPanel>("ToolbarTrailingActions")!;
            Assert.Equal(4, trailingActions.Spacing);
            Assert.Same(trailingActions, languageSelector.Parent);
            Assert.Same(trailingActions, settingsButton.Parent);
            Assert.Same(trailingActions, sortButton.Parent);
            Assert.All(
                new Control[] { languageSelector, settingsButton, sortButton },
                control => Assert.Equal(new Thickness(0), control.Margin));
            Assert.Equal(2, titleBar.GetVisualDescendants().OfType<Button>()
                .Count(button => button.IsEffectivelyVisible));
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.Language],
                AutomationProperties.GetName(languageSelector));
            languageSelector.ItemsSource = new[] { new LanguageOption("en", "English") };
            languageSelector.SelectedIndex = 0;
            window.UpdateLayout();

            var languageFlag = Assert.Single(languageSelector.GetVisualDescendants().OfType<Image>());
            Assert.Equal(new Thickness(8, 0, 0, 0), languageFlag.Margin);
            Assert.Equal(380, window.Width);
            Assert.Equal(540, window.Height);
            Assert.Equal(360, window.MinWidth);
            Assert.Equal(200, window.MinHeight);
            var screen = window.Screens.ScreenFromWindow(window);
            Assert.NotNull(screen);
            Assert.Equal(Math.Floor(screen.WorkingArea.Width / screen.Scaling), window.MaxWidth);
            Assert.Equal(Math.Floor(screen.WorkingArea.Height / screen.Scaling), window.MaxHeight);
            Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AccountSortMenu_UsesFullWidthStructuredRows()
    {
        var window = new MainWindow();

        try
        {
            window.Show();
            var menu = window.FindControl<Border>("AccountSortMenu");
            Assert.NotNull(menu);
            menu.IsVisible = true;
            window.UpdateLayout();

            Assert.Equal(176, menu.Width);
            Assert.Equal(new Thickness(0, 48, 42, 0), menu.Margin);
            Assert.Equal(new Thickness(0), menu.Padding);
            Assert.True(menu.ClipToBounds);

            var rows = menu.GetLogicalDescendants()
                .OfType<Button>()
                .Where(button => button.Classes.Contains("sort-option"))
                .ToArray();
            Assert.Equal(4, rows.Length);
            Assert.All(rows, row =>
            {
                Assert.Equal(50, row.MinHeight);
                Assert.Equal(new Thickness(14, 0, 10, 0), row.Padding);
                Assert.Equal(HorizontalAlignment.Stretch, row.HorizontalContentAlignment);
                Assert.Equal(new CornerRadius(0), row.CornerRadius);
                Assert.Equal(menu.Background, row.Background);

                var checkmark = Assert.Single(
                    row.GetLogicalDescendants().OfType<TextBlock>(),
                    text => text.Text == "✓");
                var label = Assert.Single(
                    row.GetLogicalDescendants().OfType<TextBlock>(),
                    text => text.Text != "✓");
                Assert.Equal(14, label.FontSize);
                Assert.Equal(16, checkmark.FontSize);
                Assert.Equal(HorizontalAlignment.Right, checkmark.HorizontalAlignment);
                Assert.Equal(1, Grid.GetColumn(checkmark));
            });
            Assert.All(rows[..^1], row =>
                Assert.Equal(new Thickness(0, 0, 0, 1), row.BorderThickness));
            Assert.Equal(new Thickness(0), rows[^1].BorderThickness);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountSearchHighlight_PulsesTheExistingOutline(bool dark)
    {
        var window = new MainWindow { RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            Named<Grid>(window, "AuthorizedShell").IsVisible = true;
            Named<Border>(window, "MainToolbar").IsEnabled = true;
            var host = Named<Grid>(window, "AccountSearchHost");
            host.IsVisible = true;
            var search = Named<TextBox>(window, "AccountSearchBox");
            window.UpdateLayout();
            var outline = Named<Border>(search, "PART_BorderElement");
            var idleColor = Assert.IsAssignableFrom<ISolidColorBrush>(outline.BorderBrush).Color;
            Assert.True(search.Focus(NavigationMethod.Tab));
            var focusColor = Assert.IsAssignableFrom<ISolidColorBrush>(outline.BorderBrush).Color;
            Assert.NotEqual(idleColor, focusColor);
            var searchBounds = search.Bounds;
            var focusThickness = outline.BorderThickness;

            search.Classes.Set("search-active", true);
            window.UpdateLayout();
            Assert.True(window.TryFindResource("BrushAccountSearchPulsePeak", window.ActualThemeVariant, out var resource));
            var peak = Assert.IsAssignableFrom<ISolidColorBrush>(resource).Color;
            await WaitForOutlineAsync(color => color != focusColor &&
                Math.Abs(color.R - peak.R) + Math.Abs(color.G - peak.G) + Math.Abs(color.B - peak.B) <= 48);
            var pulseColor = Assert.IsAssignableFrom<ISolidColorBrush>(outline.BorderBrush).Color;
            await WaitForOutlineAsync(color => color != pulseColor);
            Assert.Equal(searchBounds, search.Bounds);
            Assert.Equal(focusThickness, outline.BorderThickness);
            Assert.DoesNotContain(host.Children, child => child is Border);

            var searchButton = Named<Button>(window, "ToggleSearchButton");
            searchButton.Command = new TestCommand(static () => { });
            Assert.True(searchButton.Focus(NavigationMethod.Tab));
            var unfocusedPulseColor = Assert.IsAssignableFrom<ISolidColorBrush>(outline.BorderBrush).Color;
            await WaitForOutlineAsync(color => color != unfocusedPulseColor);

            search.Classes.Set("search-active", false);
            Assert.Equal(idleColor, Assert.IsAssignableFrom<ISolidColorBrush>(outline.BorderBrush).Color);

            Task WaitForOutlineAsync(Func<Color, bool> matches) =>
                WaitUntilAsync(() =>
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    return outline.BorderBrush is ISolidColorBrush brush && matches(brush.Color);
                }, TimeSpan.FromSeconds(7));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MainToolbar_TabAndShiftTabFollowVisualWorkflowOrder()
    {
        var window = new MainWindow();

        try
        {
            window.Show();
            window.FindControl<Grid>("AuthorizedShell")!.IsVisible = true;
            window.FindControl<Border>("MainToolbar")!.IsEnabled = true;
            window.FindControl<Grid>("AccountSearchHost")!.IsVisible = true;
            window.FindControl<Button>("ClearSearchButton")!.IsVisible = true;
            window.FindControl<Button>("AccountSortButton")!.IsVisible = true;
            window.UpdateLayout();

            Control[] expectedOrder =
            [
                window.FindControl<Button>("ScanQrButton")!,
                window.FindControl<Button>("AddAccountButton")!,
                window.FindControl<Button>("ManageGroupsButton")!,
                window.FindControl<Button>("ToggleSearchButton")!,
                window.FindControl<TextBox>("AccountSearchBox")!,
                window.FindControl<Button>("ClearSearchButton")!,
                window.FindControl<ComboBox>("LanguageSelector")!,
                window.FindControl<Button>("AccountSortButton")!,
                window.FindControl<Button>("OpenSettingsButton")!
            ];
            foreach (var button in expectedOrder.OfType<Button>())
                button.Command = new TestCommand(static () => { });
            window.UpdateLayout();

            Assert.True(
                expectedOrder[0].IsEffectivelyVisible,
                "The scanner button must be effectively visible for focus traversal.");
            Assert.True(
                expectedOrder[0].IsEffectivelyEnabled,
                "The scanner button must be effectively enabled for focus traversal.");
            Assert.True(expectedOrder[0].Focusable);
            Assert.True(expectedOrder[0].Focus());
            Assert.True(expectedOrder[0].IsFocused);
            for (var index = 1; index < expectedOrder.Length; index++)
            {
                window.KeyPress(
                    Key.Tab,
                    RawInputModifiers.None,
                    PhysicalKey.Tab,
                    null);
                Assert.True(
                    expectedOrder[index].IsFocused,
                    $"Expected forward focus on {expectedOrder[index].Name}.");
            }

            for (var index = expectedOrder.Length - 2; index >= 0; index--)
            {
                window.KeyPress(
                    Key.Tab,
                    RawInputModifiers.Shift,
                    PhysicalKey.Tab,
                    null);
                Assert.True(
                    expectedOrder[index].IsFocused,
                    $"Expected reverse focus on {expectedOrder[index].Name}.");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertToolbarAutomationName(
        MainWindow window,
        string controlName,
        string resourceKey)
    {
        var button = window.FindControl<Button>(controlName);

        Assert.NotNull(button);
        Assert.Equal(
            Application.Current!.Resources[resourceKey],
            AutomationProperties.GetName(button));
    }

    [AvaloniaTheory]
    [InlineData(867, 1.5, 520)]
    [InlineData(867, 1, 680)]
    [InlineData(1040, 1, 680)]
    [InlineData(800, 2, 360)]
    public void DesktopOnboardingWindow_FitsInitialHeightBeforeShowing(int workHeight, double scale, int expected)
    {
        var window = new OnboardingWindow();
        try
        {
            var fit = typeof(OnboardingWindow).GetMethod("FitToWorkingArea", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            fit.Invoke(window, [new PixelRect(0, 0, 1440, workHeight), scale]);
            Assert.Equal(expected, window.Height);
            Assert.True(window.MinHeight <= window.Height && window.Height <= window.MaxHeight);
            Assert.True(window.Height * scale <= workHeight * 0.9);
            Assert.True(window.CanResize);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(720, 500, false)]
    [InlineData(1080, 680, true)]
    public void DesktopOnboardingWindow_UsesFourStepsAndKeepsNavigationReachable(int width, int height, bool dark)
    {
        var window = new OnboardingWindow { RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(dark ? "de" : "en");
        try
        {
            window.Show();
            window.Width = width;
            window.Height = height;
            window.UpdateLayout();
            var steps = window.FindControl<Grid>("OnboardingSteps")!;
            var stepButtons = steps.Children.Cast<RadioButton>().ToArray();
            Assert.Equal([0, 1, 2, 3], stepButtons.Select(button => Assert.IsType<int>(button.CommandParameter)));
            Assert.All(stepButtons, button =>
            {
                Assert.True(button.Focusable);
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)));
            });
            var body = window.FindControl<ScrollViewer>("OnboardingBodyScroll")!;
            var navigation = window.FindControl<Grid>("OnboardingNavigation")!;
            Assert.True(body.Viewport.Width > 0);
            Assert.True(body.Extent.Width <= body.Viewport.Width + 1);
            Assert.True(body.TranslatePoint(new Point(0, body.Bounds.Height), window)!.Value.Y <=
                        navigation.TranslatePoint(default, window)!.Value.Y);
            var fields = window.FindControl<StackPanel>("OnboardingAppearancePage")!;
            var organizePage = Named<StackPanel>(window, "OnboardingOrganizePage");
            var description = Assert.Single(organizePage.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Classes.Contains("onboarding-subtitle"));
            Assert.Equal(localization.GetString(AvaloniaStringKeys.OnboardingOrganizeAccountsDescription), description.Text);
            Assert.Equal(5, fields.GetVisualDescendants().OfType<RadioButton>().Count());
            Assert.NotNull(window.FindControl<ToggleSwitch>("OnboardingNextTokenSwitch"));
            var primary = window.FindControl<Button>("NextOnboardingButton")!;
            Assert.Equal(VerticalAlignment.Center, primary.VerticalContentAlignment);
            Assert.Equal(HorizontalAlignment.Center, primary.HorizontalContentAlignment);
            Assert.True(primary.Bounds.Height >= 42);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DesktopOnboardingWindow_FadesStepContentAndKeepsProgressVisible()
    {
        var window = new OnboardingWindow();
        try
        {
            window.Show();
            var steps = Named<Grid>(window, "OnboardingSteps");
            var first = window.FindControl<StackPanel>("OnboardingAddPage")!;
            var third = window.FindControl<StackPanel>("OnboardingSecurityPage")!;
            first.Classes.Add("current");
            var samples = new List<double>();
            third.PropertyChanged += (_, args) =>
            {
                if (args.Property == Visual.OpacityProperty) samples.Add(third.Opacity);
            };

            first.Classes.Remove("current");
            third.Classes.Add("current");
            window.UpdateLayout();
            window.CaptureRenderedFrame()?.Dispose();
            await WaitUntilAsync(() => samples.Any(value => value is > 0.25 and < 0.99));
            Assert.False(first.IsEffectivelyVisible);
            Assert.True(third.IsEffectivelyVisible);
            Assert.Equal(1d, steps.Opacity);
            await WaitUntilAsync(() => third.Opacity >= 0.999);

            third.Classes.Remove("current");
            first.Classes.Add("current");
            window.UpdateLayout();
            Assert.False(third.IsEffectivelyVisible);
            Assert.True(first.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(600, 500, 0)]
    [InlineData(936, 420, 0)]
    [InlineData(936, 420, 1)]
    [InlineData(936, 420, 2)]
    [InlineData(936, 420, 3)]
    [InlineData(1080, 630, 0)]
    [InlineData(1080, 630, 1)]
    [InlineData(1080, 630, 2)]
    [InlineData(1080, 630, 3)]
    [InlineData(720, 500, 0)]
    [InlineData(881, 570, 0)]
    [InlineData(1080, 680, 0)]
    [InlineData(600, 500, 1)]
    [InlineData(1080, 680, 1)]
    [InlineData(600, 500, 2)]
    [InlineData(1080, 680, 2)]
    [InlineData(600, 500, 3)]
    [InlineData(720, 500, 3)]
    [InlineData(1080, 680, 3)]
    public async Task DesktopOnboardingLanguagePicker_UsesFlagsAndKeepsLayoutStable(int width, int height, int step)
    {
        var window = new OnboardingWindow();
        using var flags = new AvaloniaLanguageFlagProvider();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog(), flags);
        localization.ApplyCulture("en");
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        using var accounts = new AccountListViewModel(Moq.Mock.Of<IAccountManager>(), Moq.Mock.Of<IAccountTotpService>(),
            Moq.Mock.Of<IAsyncClipboardService>(), Moq.Mock.Of<IAccountQrCodeService>(),
            Moq.Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences,
            TOTP.Avalonia.Desktop.Startup.AvaloniaStartupOutcome.ReadyForPasswordSetup);
        await shell.InitializeAsync();
        shell.SelectOnboardingStepCommand.Execute(step);
        window.DataContext = shell;

        try
        {
            window.Show();
            window.MinWidth = Math.Min(window.MinWidth, width);
            window.MinHeight = Math.Min(window.MinHeight, height);
            window.Width = width;
            window.Height = height;
            var finishButton = step == 3 ? Named<Button>(window, "FinishOnboardingButton") : null;
            if (width == 600 && finishButton is not null)
                finishButton.MaxWidth = 155; // Exercise more than two lines even with narrower font metrics.
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var picker = Named<ComboBox>(window, "OnboardingLanguagePicker");
            var steps = Named<Grid>(window, "OnboardingSteps");
            var body = Named<ScrollViewer>(window, "OnboardingBodyScroll");
            var artwork = Named<Grid>(window, "OnboardingArtworkLayer");
            var navigation = Named<Grid>(window, "OnboardingNavigation");
            var (pageName, headingKey, chineseHeading) = step switch
            {
                0 => ("OnboardingAddPage", AvaloniaStringKeys.DesktopOnboardingAddTitle, "添加账户"),
                1 => ("OnboardingOrganizePage", AvaloniaStringKeys.DesktopOnboardingOrganizeTitle, "整理账户"),
                2 => ("OnboardingSecurityPage", AvaloniaStringKeys.DesktopOnboardingSecurityTitle, "安全与备份"),
                3 => ("OnboardingAppearancePage", AvaloniaStringKeys.Appearance, "外观"),
                _ => throw new ArgumentOutOfRangeException(nameof(step))
            };
            var page = Named<StackPanel>(window, pageName);
            var heading = Assert.Single(page.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Classes.Contains("onboarding-heading"));
            var fixedControls = new Control[] { picker, steps, body, navigation, artwork };
            Rect BoundsInWindow(Control control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

            // Compare the actual card and image positions across both navigation and language changes.
            if (step is 1 or 2)
            {
                shell.SelectOnboardingStepCommand.Execute(1);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }
            var organizeCards = Named<UniformGrid>(window, "OnboardingOrganizeCards");
            var organizeArt = Named<Image>(window, "OnboardingOrganizeAccountsSlide");
            var cardOrigin = step is 1 or 2 ? organizeCards.TranslatePoint(default, window) : null;
            var artFrame = step is 1 or 2 ? BoundsInWindow(organizeArt) : default;
            shell.SelectOnboardingStepCommand.Execute(step);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var initialBounds = fixedControls.Select(BoundsInWindow).ToArray();
            var initialViewport = body.Viewport;
            var initialHeading = heading.TranslatePoint(default, window);
            Assert.True(picker.IsEffectivelyVisible && picker.Bounds.Height >= 44);
            Assert.True(heading.IsEffectivelyVisible);
            Assert.Same(localization.CurrentLanguage.Icon, Assert.Single(picker.GetVisualDescendants().OfType<Image>()).Source);

            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            var popup = Assert.Single(picker.GetVisualDescendants().OfType<Popup>());
            var menu = Assert.IsAssignableFrom<Control>(popup.Child);
            var options = menu.GetVisualDescendants().OfType<ComboBoxItem>().ToArray();
            Assert.Equal(localization.SupportedLanguages.Select(option => option.DisplayName), options.Select(AutomationProperties.GetName));
            Assert.Equal(localization.SupportedLanguages.Select(option => option.Icon), menu.GetVisualDescendants().OfType<Image>().Select(image => image.Source));
            Assert.DoesNotContain(menu.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible);
            picker.IsDropDownOpen = false;

            var maximumFinishLabelLines = 0;
            foreach (var language in localization.SupportedLanguages)
            {
                picker.SelectedItem = language;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal(language, localization.CurrentLanguage);
                Assert.Equal(language.DisplayName, ToolTip.GetTip(picker));
                Assert.Equal(localization.GetString(AvaloniaStringKeys.Language), AutomationProperties.GetName(picker));
                var selectedFlag = Assert.Single(picker.GetVisualDescendants().OfType<Image>(), image => image.IsEffectivelyVisible);
                Assert.Same(language.Icon, selectedFlag.Source);
                Assert.DoesNotContain(picker.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible);
                Assert.Equal(localization.GetString(headingKey), heading.Text);
                LocalizedButtonAssertions.Check(window, language.CultureName);
                Assert.Equal(step, shell.OnboardingSlideIndex);
                if (height is 420 or 630)
                {
                    Assert.True(body.Extent.Height <= body.Viewport.Height + 1,
                        $"Step {step}, {language.CultureName}: {body.Extent.Height} in {body.Viewport.Height}.");
                    Assert.False(body.GetVisualDescendants().OfType<ScrollBar>().Any(
                        bar => bar.Orientation == Orientation.Vertical && bar.IsEffectivelyVisible),
                        $"Step {step}, {language.CultureName}: vertical scrollbar at {body.Extent.Height} in {body.Viewport.Height}.");
                    var primary = Named<Button>(window, step == 3 ? "FinishOnboardingButton" : "NextOnboardingButton");
                    var skip = Named<Button>(window, "SkipOnboardingButton");
                    Assert.False(BoundsInWindow(primary).Intersects(BoundsInWindow(skip)));
                    Assert.True(BoundsInWindow(skip).Bottom <= window.ClientSize.Height + 1);
                }
                Assert.Equal(initialBounds, fixedControls.Select(BoundsInWindow));
                Assert.Equal(initialViewport, body.Viewport);
                Assert.Equal(initialHeading, heading.TranslatePoint(default, window));
                if (step is 1 or 2)
                {
                    var cards = step == 1 ? organizeCards : Named<UniformGrid>(window, "OnboardingSecurityCards");
                    var image = step == 1 ? organizeArt : Named<Image>(window, "OnboardingSecuritySlide");
                    Assert.Equal(cardOrigin, cards.TranslatePoint(default, window));
                    Assert.Equal(artFrame, BoundsInWindow(image));
                }
                Assert.All(steps.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Classes.Contains("onboarding-step-label")),
                    text => Assert.True(text.Bounds.Height >= text.TextLayout.Height - 1));
                if (finishButton is not null)
                {
                    var finishLabel = Assert.Single(finishButton.GetVisualDescendants().OfType<TextBlock>(),
                        text => text.IsEffectivelyVisible && AutomationProperties.GetAccessibilityView(text) != AccessibilityView.Raw);
                    Assert.Equal(localization.GetString(AvaloniaStringKeys.DesktopOnboardingFinish), finishLabel.Text);
                    Assert.Equal(finishLabel.Text, AutomationProperties.GetName(finishButton));
                    Assert.True(finishLabel.Bounds.Height >= finishLabel.TextLayout.Height - 1);
                    maximumFinishLabelLines = Math.Max(maximumFinishLabelLines, finishLabel.TextLayout.TextLines.Count);
                }
            }
            if (width == 600 && finishButton is not null)
                Assert.True(maximumFinishLabelLines >= 3);
            Assert.Equal(chineseHeading, heading.Text);
            await WaitUntilAsync(() => preferences.Current.CultureName == "zh-Hans");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(600, 500, "de", true, true)]
    [InlineData(720, 500, "fr", false, true)]
    [InlineData(720, 500, "zh-CN", true, true)]
    [InlineData(900, 500, "fr", false, false)]
    [InlineData(1080, 680, "en", false, false)]
    [InlineData(1080, 680, "en", true, false)]
    public async Task DesktopOnboardingWindow_PreviewsCompactAndExpandedAccountCards(
        int width, int height, string culture, bool dark, bool artworkBelowOptions)
    {
        var window = new OnboardingWindow();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(culture);
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        using var accounts = new AccountListViewModel(Moq.Mock.Of<IAccountManager>(), Moq.Mock.Of<IAccountTotpService>(),
            Moq.Mock.Of<IAsyncClipboardService>(), Moq.Mock.Of<IAccountQrCodeService>(),
            Moq.Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences,
            TOTP.Avalonia.Desktop.Startup.AvaloniaStartupOutcome.ReadyForPasswordSetup);
        await shell.InitializeAsync();
        Assert.True(shell.IsOnboardingVisible);
        if (dark) shell.OnboardingDarkTheme = true;
        else shell.OnboardingLightTheme = true;
        shell.OnboardingShowNextToken = true;
        window.DataContext = shell;
        try
        {
            window.Show();
            window.MinWidth = Math.Min(window.MinWidth, width);
            window.Width = width;
            window.Height = height;
            shell.SelectOnboardingStepCommand.Execute(3);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var selectedTheme = Named<RadioButton>(window, dark ? "OnboardingDarkOption" : "OnboardingLightOption");
            Assert.True(selectedTheme.IsChecked);
            Assert.True(window.TryFindResource("BrushButtonPrimary", window.ActualThemeVariant, out var selectedThemeBrush));
            Assert.Same(selectedThemeBrush, selectedTheme.Background);
            var art = Named<Grid>(window, "OnboardingArtworkLayer");
            var options = Named<StackPanel>(window, "OnboardingAppearancePage");
            var card = Named<Border>(window, "OnboardingAccountCard");
            var layout = Assert.IsType<Grid>(card.Child);
            var account = Named<AccountRow>(window, "OnboardingPreviewAccount");
            var favorite = Named<AvaloniaPath>(window, "OnboardingPreviewFavorite");
            var timer = Named<Grid>(window, "OnboardingPreviewTimer");
            var ring = Named<CountdownRing>(window, "OnboardingPreviewCountdown");
            var code = Named<TextBlock>(window, "OnboardingPreviewCode");
            var scroller = Named<ScrollViewer>(window, "OnboardingBodyScroll");
            var backdrop = Named<Image>(window, "OnboardingAppearanceBackdrop");
            var compactOption = Named<RadioButton>(window, "OnboardingCompactOption");
            var comfortableOption = Named<RadioButton>(window, "OnboardingComfortableOption");
            foreach (var compact in new[] { true, false })
            {
                var selected = compact ? compactOption : comfortableOption;
                var unselected = compact ? comfortableOption : compactOption;
                selected.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal(compact, shell.OnboardingCompact);
                Assert.True(card.IsEffectivelyVisible);
                Assert.True(account.Bounds.Width >= 60, $"The account label has only {account.Bounds.Width} pixels in the {card.Bounds.Width}-pixel card (compact: {compact}).");
                Assert.Equal(new PixelSize(960, 690), Assert.IsType<Bitmap>(backdrop.Source).PixelSize);
                var artOrigin = art.TranslatePoint(default, scroller)!.Value;
                var optionsEnd = options.TranslatePoint(new Point(options.Bounds.Width, options.Bounds.Height), scroller)!.Value;
                Assert.True(artworkBelowOptions ? artOrigin.Y >= optionsEnd.Y : artOrigin.X >= optionsEnd.X);
                if (artworkBelowOptions)
                {
                    card.BringIntoView();
                    window.UpdateLayout();
                    var cardLocation = card.TranslatePoint(default, scroller)!.Value;
                    Assert.InRange(cardLocation.Y, -1, scroller.Viewport.Height - card.Bounds.Height + 1);
                }
                Assert.Contains(selected.GetVisualDescendants().OfType<SymbolIcon>(),
                    icon => icon.Kind == SymbolIconKind.Check && icon.IsEffectivelyVisible);
                Assert.Contains(unselected.GetVisualDescendants().OfType<SymbolIcon>(),
                    icon => icon.Kind == (compact ? SymbolIconKind.Layers : SymbolIconKind.Folder) && icon.IsEffectivelyVisible);
                Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);
                var codeLocation = code.TranslatePoint(default, layout)!.Value;
                Assert.True(codeLocation.X + code.Bounds.Width <= layout.Bounds.Width + 1);
                Assert.Equal("738 265", code.Text);
                Assert.Equal(8, ring.Value);
                Assert.Equal(compact ? 34 : width >= 920 ? 76 : 52, timer.Bounds.Width);
                Assert.Equal(localization.GetString(AvaloniaStringKeys.OnboardingSampleAccount), account.PrimaryText);
                Assert.Equal("demo@example.test", account.AccountName);
                Assert.Equal(localization.GetString(AvaloniaStringKeys.DesktopOnboardingComfortable),
                    AutomationProperties.GetName(Named<RadioButton>(window, "OnboardingComfortableOption")));
                Assert.Equal(compact, favorite.Bounds.X < timer.Bounds.X);
                Assert.True(window.TryFindResource(compact ? "BrushTextSecondary" : "BrushWarning",
                    window.ActualThemeVariant, out var favoriteBrush));
                Assert.Same(favoriteBrush, favorite.Fill);
                Assert.Equal(!compact, codeLocation.Y >= account.Bounds.Bottom);
                if (!compact && width == 1080 && Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
                {
                    Directory.CreateDirectory(directory);
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    var theme = dark ? "dark" : "light";
                    frame.Save(System.IO.Path.Combine(directory, $"desktop-appearance-{theme}.png"), new PngBitmapEncoderOptions());
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(720, 500, "de", true)]
    [InlineData(1080, 680, "en", true)]
    [InlineData(720, 500, "zh-CN", false)]
    public void DesktopOnboardingWindow_ShowsLocalizedGenericGroupsAndOrganizingArt(
        int width, int height, string culture, bool dark)
    {
        var window = new OnboardingWindow
        {
            Width = width,
            Height = height,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(culture);
        try
        {
            window.Show();
            var groups = Named<StackPanel>(window, "OnboardingOrganizePage");
            var art = Named<Image>(window, "OnboardingOrganizeAccountsSlide");
            groups.Classes.Add("current");
            art.Classes.Add("current");
            window.UpdateLayout();

            var labels = groups.GetVisualDescendants().OfType<TextBlock>()
                .Where(text => text.Classes.Contains("onboarding-feature-title")).ToArray();
            var keys = new[] { AvaloniaStringKeys.FavoriteAccounts, AvaloniaStringKeys.DesktopOnboardingWork,
                AvaloniaStringKeys.DesktopOnboardingPersonal, AvaloniaStringKeys.OnboardingSampleProjects,
                AvaloniaStringKeys.OnboardingSampleShared };
            Assert.Equal(keys.Select(localization.GetString), labels.Select(label => label.Text));
            Assert.All(labels, label =>
            {
                Assert.True(label.IsEffectivelyVisible);
                Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1);
            });
            Assert.True(art.IsEffectivelyVisible);
            var cropped = Assert.IsType<CroppedBitmap>(art.Source);
            Assert.Equal(new PixelSize(1080, dark ? 720 : 741), Assert.IsType<Bitmap>(cropped.Source).PixelSize);
            var body = Named<ScrollViewer>(window, "OnboardingBodyScroll");
            Assert.True(body.Extent.Width <= body.Viewport.Width + 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1, "OnboardingOrganizePage", "OnboardingOrganizeAccountsSlide", 1080, 680, 530)]
    [InlineData(2, "OnboardingSecurityPage", "OnboardingSecuritySlide", 1080, 680, 530)]
    [InlineData(2, "OnboardingSecurityPage", "OnboardingSecuritySlide", 1080, 680, 530, true)]
    [InlineData(2, "OnboardingSecurityPage", "OnboardingSecuritySlide", 1080, 500, 350)]
    [InlineData(1, "OnboardingOrganizePage", "OnboardingOrganizeAccountsSlide", 720, 500, 300)]
    public async Task DesktopOnboardingWindow_UsesAvailableRoomForArtwork(
        int step, string pageName, string artworkName, int width, int height, int minimumArtworkWidth, bool dark = false)
    {
        var window = new OnboardingWindow();
        using var flags = new AvaloniaLanguageFlagProvider();
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog(), flags);
        localization.ApplyCulture("de");
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        using var accounts = new AccountListViewModel(Moq.Mock.Of<IAccountManager>(), Moq.Mock.Of<IAccountTotpService>(),
            Moq.Mock.Of<IAsyncClipboardService>(), Moq.Mock.Of<IAccountQrCodeService>(),
            Moq.Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences,
            TOTP.Avalonia.Desktop.Startup.AvaloniaStartupOutcome.ReadyForPasswordSetup);
        await shell.InitializeAsync();
        if (dark) shell.OnboardingDarkTheme = true;
        else shell.OnboardingLightTheme = true;
        shell.SelectOnboardingStepCommand.Execute(step);
        window.DataContext = shell;
        try
        {
            window.Show();
            window.Width = width;
            window.Height = height;
            var page = Named<StackPanel>(window, pageName);
            var artwork = Named<Image>(window, artworkName);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var body = Named<ScrollViewer>(window, "OnboardingBodyScroll");
            var cards = Named<UniformGrid>(window, step == 1 ? "OnboardingOrganizeCards" : "OnboardingSecurityCards");
            Assert.Equal(step == 1 ? 5 : 4, cards.Children.Count);
            Assert.All(cards.Children.OfType<Border>(), card => Assert.Equal(default, card.BoxShadow));
            Assert.Equal(width >= 920 ? 2 : 1, cards.Columns);
            var firstCard = cards.Children[0].Bounds;
            var secondCard = cards.Children[1].Bounds;
            if (width >= 920)
            {
                Assert.Equal(firstCard.Top, secondCard.Top, .5);
                Assert.True(secondCard.Left >= firstCard.Right);
            }
            else
            {
                Assert.Equal(firstCard.Left, secondCard.Left, .5);
                Assert.True(secondCard.Top >= firstCard.Bottom);
            }
            Assert.All(cards.GetVisualDescendants().OfType<TextBlock>(), label =>
            {
                Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1, label.Text);
                Assert.True(label.TextLayout.Height <= label.Bounds.Height + 1, label.Text);
            });
            var steps = Named<Grid>(window, "OnboardingSteps");
            var activeStep = Assert.Single(steps.Children.OfType<RadioButton>(), button => button.IsChecked == true);
            var pill = Assert.Single(activeStep.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("onboarding-step-pill"));
            Assert.True(window.TryFindResource("IntroBadge", window.ActualThemeVariant, out var pillBrush));
            Assert.Same(pillBrush, pill.Background);
            Assert.Equal(2, window.GetVisualDescendants().OfType<AvaloniaPath>().Count(path => path.Classes.Contains("onboarding-wave")));
            var sourceSize = Assert.IsAssignableFrom<IImage>(artwork.Source).Size;
            var renderedWidth = Math.Min(artwork.Bounds.Width, artwork.Bounds.Height * sourceSize.Width / sourceSize.Height);
            var topLeft = artwork.TranslatePoint(default, body)!.Value;
            var copyRight = page.TranslatePoint(new Point(page.Bounds.Width, 0), body)!.Value.X;
            Assert.InRange(renderedWidth, minimumArtworkWidth, body.Viewport.Width);
            Assert.True(topLeft.X >= copyRight);
            Assert.True(topLeft.Y + artwork.Bounds.Height <= body.Viewport.Height + 1,
                $"Artwork ends at {topLeft.Y + artwork.Bounds.Height:F1} in a {body.Viewport.Height:F1}-high viewport.");
            Assert.True(body.Extent.Width <= body.Viewport.Width + 1);

            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                window.CaptureRenderedFrame()?.Dispose();
                await WaitUntilAsync(() => artwork.Opacity >= .999);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                var themeSuffix = dark ? "-dark" : string.Empty;
                frame.Save(System.IO.Path.Combine(directory, $"desktop-{artworkName}-{width}-{height}{themeSuffix}.png"), new PngBitmapEncoderOptions());
            }

            foreach (var button in new[] { Named<Button>(window, "PreviousOnboardingButton"), Named<Button>(window, "NextOnboardingButton") })
            {
                var arrow = Assert.Single(button.GetVisualDescendants().OfType<SymbolIcon>());
                Assert.True(button.Bounds.Height >= 42);
                AssertCentered();
                window.MouseMove(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value);
                Assert.True(button.IsPointerOver);
                AssertCentered();
                Assert.True(button.Focus(NavigationMethod.Tab));
                AssertCentered();
                button.IsEnabled = false;
                AssertCentered();

                void AssertCentered()
                {
                    window.UpdateLayout();
                    Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);
                    Assert.Equal(button.Foreground, arrow.Foreground);
                    var center = arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), button)!.Value.Y;
                    Assert.Equal(button.Bounds.Height / 2, center, 1.0);
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DesktopOnboardingWindow_SwitchesArtworkWithTheActiveTheme()
    {
        var window = new OnboardingWindow { RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var artwork = new[] { "OnboardingAddAccountsSlide", "OnboardingOrganizeAccountsSlide", "OnboardingSecuritySlide", "OnboardingAppearanceBackdrop" }
                .Select(name => Assert.IsAssignableFrom<Image>(window.FindControl<Image>(name))).ToArray();
            var light = artwork.Select(image => Assert.IsAssignableFrom<IImage>(image.Source)).ToArray();
            window.RequestedThemeVariant = ThemeVariant.Dark;
            window.UpdateLayout();
            for (var index = 0; index < artwork.Length; index++)
                Assert.NotSame(light[index], Assert.IsAssignableFrom<IImage>(artwork[index].Source));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 480)]
    [InlineData(720, 540)]
    public void FirstAccountOnboardingCard_ProvidesDirectLocalizedAccountActions(double width, double height)
    {
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = width, Height = height };

        try
        {
            mainWindow.Show();
            var accountPage = mainWindow.FindControl<ContentControl>("AccountListPage");
            Assert.NotNull(accountPage?.ContentTemplate);
            templateHost.Content = accountPage.ContentTemplate.Build(null);
            templateHost.Show();
            templateHost.UpdateLayout();

            var card = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "FirstAccountOnboardingCard");
            Assert.Equal(320, card.MaxWidth);
            var addButton = Assert.Single(
                card.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "AddFirstAccountButton");
            var resources = Application.Current!.Resources;
            Assert.Equal(resources[AvaloniaStringKeys.AddAccount], addButton.Content);
            Assert.Equal(
                resources[AvaloniaStringKeys.AddAccount],
                AutomationProperties.GetName(addButton));
            var scanButton = Assert.Single(
                card.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "ScanFirstAccountButton");
            Assert.Equal(resources[AvaloniaStringKeys.ImportQrCode], scanButton.Content);
            Assert.Equal(resources[AvaloniaStringKeys.ImportQrCode], AutomationProperties.GetName(scanButton));
            Assert.Equal(HorizontalAlignment.Center, scanButton.HorizontalContentAlignment);
            Assert.Equal(VerticalAlignment.Center, scanButton.VerticalContentAlignment);
            Assert.True(scanButton.Bounds.Y >= addButton.Bounds.Bottom);
            Assert.True(scanButton.Bounds.Width > 0 && scanButton.Bounds.Width <= card.Bounds.Width);
            var importButton = Assert.Single(
                card.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "ImportFirstAccountButton");
            Assert.Equal(resources[AvaloniaStringKeys.ImportAccounts], importButton.Content);
            Assert.Equal(resources[AvaloniaStringKeys.ImportAccounts], AutomationProperties.GetName(importButton));
            Assert.Equal(HorizontalAlignment.Center, importButton.HorizontalContentAlignment);
            Assert.Equal(VerticalAlignment.Center, importButton.VerticalContentAlignment);
            Assert.True(importButton.Bounds.Y >= scanButton.Bounds.Bottom);
            Assert.True(importButton.Bounds.Width <= card.Bounds.Width);
            Assert.Contains(
                card.GetLogicalDescendants().OfType<TextBlock>(),
                text => Equals(
                    text.Text,
                    resources[AvaloniaStringKeys.SetUpFirstAccount]));
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaFact]
    public void MainWindow_UsesTitleBarLockAndAccountFooterLayersIcon()
    {
        var executed = false;
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = 360, Height = 200 };

        try
        {
            mainWindow.Show();
            templateHost.Content = Named<ContentControl>(mainWindow, "AccountListPage").ContentTemplate!.Build(null);
            templateHost.Show();
            var footer = Named<Border>((Control)templateHost.Content!, "AccountCountFooter");
            Assert.Empty(footer.GetVisualDescendants().OfType<Button>());
            var layers = Assert.Single(footer.GetVisualDescendants().OfType<SymbolIcon>());
            Assert.Equal(SymbolIconKind.Layers, layers.Kind);
            var titleBar = Assert.Single(mainWindow.GetVisualDescendants().OfType<ProductTitleBar>());
            var lockButton = Named<Button>(titleBar, "TitleBarLockButton");
            Assert.Equal(Application.Current!.Resources[AvaloniaStringKeys.Lock], AutomationProperties.GetName(lockButton));
            titleBar.LockCommand = new TestCommand(() => executed = true);
            Assert.False(lockButton.IsEffectivelyVisible);
            titleBar.ShowLockButton = true;
            mainWindow.UpdateLayout();
            Assert.Equal(VerticalAlignment.Center, lockButton.VerticalContentAlignment);
            Assert.True(lockButton.IsEffectivelyVisible);
            lockButton.Command!.Execute(null);

            Assert.True(executed);
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaFact]
    public void AccountEditorContent_FillsWidthAndScrollsWithoutVisibleBar()
    {
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = 380, Height = 540 };

        try
        {
            mainWindow.Show();
            var accountPage = mainWindow.FindControl<ContentControl>("AccountListPage");
            Assert.NotNull(accountPage);
            Assert.NotNull(accountPage.ContentTemplate);
            templateHost.Content = accountPage.ContentTemplate.Build(null);
            templateHost.Show();
            var flyout = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "AccountEditorFlyout");
            var advancedOptions = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Expander>(),
                expander => expander.Name == "AccountAdvancedOptions");
            var brandIconPicker = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<SearchableComboBox>(),
                comboBox => comboBox.Name == "AccountBrandIconComboBox");
            var customIconButton = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "AccountCustomIconButton");
            var customIconMessage = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<ValidationMessage>(),
                message => message.Name == "AccountCustomIconValidationMessage");
            var noPackCallout = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "NoBrandIconPackCallout");
            var customIconFileNameHost = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "SelectedEditorCustomIconFileNameHost");
            var periodInput = Assert.Single(
                advancedOptions.GetLogicalDescendants().OfType<NumericUpDown>());
            var algorithmInput = Assert.Single(
                advancedOptions.GetLogicalDescendants().OfType<ComboBox>(),
                control => control.Name == "AccountAlgorithmSelector");
            var digitsInput = Assert.Single(
                advancedOptions.GetLogicalDescendants().OfType<ComboBox>(),
                control => control.Name == "AccountDigitsSelector");
            Assert.Equal(3, algorithmInput.Items.Count);
            Assert.Equal(HorizontalAlignment.Stretch, algorithmInput.HorizontalAlignment);
            Assert.Equal(HorizontalAlignment.Stretch, digitsInput.HorizontalAlignment);
            var scrollViewer = Assert.Single(
                templateHost.GetVisualDescendants().OfType<ScrollViewer>(),
                viewer => viewer.Name == "AccountEditorScrollViewer");
            flyout.IsVisible = true;
            advancedOptions.IsExpanded = false;
            templateHost.UpdateLayout();
            var issuer = Assert.Single(
                templateHost.GetVisualDescendants().OfType<TextBox>(),
                textBox => textBox.Name == "AccountIssuerBox");
            Assert.Equal(HorizontalAlignment.Stretch, advancedOptions.HorizontalAlignment);
            Assert.InRange(
                Math.Abs(advancedOptions.Bounds.Width - issuer.Bounds.Width),
                0,
                0.5);

            advancedOptions.IsExpanded = true;
            templateHost.UpdateLayout();
            Assert.InRange(
                Math.Abs(advancedOptions.Bounds.Width - issuer.Bounds.Width),
                0,
                0.5);

            Assert.True(brandIconPicker.IsVisible);
            Assert.True(brandIconPicker.Bounds.Height > 0);
            Assert.Equal(HorizontalAlignment.Stretch, brandIconPicker.HorizontalAlignment);
            Assert.Equal(new Thickness(), brandIconPicker.Margin);
            Assert.InRange(
                Math.Abs(brandIconPicker.Bounds.Width - periodInput.Bounds.Width),
                0,
                0.5);
            var brandIconDropDownButton = Assert.Single(
                brandIconPicker.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PART_DropDownButton");
            Assert.InRange(
                Math.Abs(brandIconDropDownButton.Bounds.Width - periodInput.Bounds.Width),
                0,
                0.5);
            var pickerOrigin = brandIconPicker.TranslatePoint(new Point(0, 0), advancedOptions);
            var periodOrigin = periodInput.TranslatePoint(new Point(0, 0), advancedOptions);
            Assert.NotNull(pickerOrigin);
            Assert.NotNull(periodOrigin);
            Assert.InRange(Math.Abs(pickerOrigin.Value.X - periodOrigin.Value.X), 0, 0.5);
            Assert.Contains(brandIconPicker, advancedOptions.GetLogicalDescendants());
            Assert.Equal(new Thickness(8, 0), customIconButton.Margin);
            Assert.Contains("account-custom-icon", customIconButton.Classes);
            Assert.Equal(new Thickness(8, 0), noPackCallout.Margin);
            Assert.Contains(
                noPackCallout.GetLogicalDescendants().OfType<TextBlock>(),
                textBlock => Equals(
                    textBlock.Text,
                    Application.Current!.Resources[AvaloniaStringKeys.NoBrandIconPackInstalled]));
            Assert.Contains(
                noPackCallout.GetLogicalDescendants().OfType<TextBlock>(),
                textBlock => Equals(
                    textBlock.Text,
                    Application.Current!.Resources[AvaloniaStringKeys.NoBrandIconPackInstructions]));
            Assert.Equal(16, customIconFileNameHost.MinHeight);
            Assert.Contains(customIconFileNameHost, advancedOptions.GetLogicalDescendants());
            Assert.Equal(new Thickness(), customIconMessage.Margin);
            var advancedContent = Assert.IsType<StackPanel>(advancedOptions.Content);
            Assert.True(
                advancedContent.Children.IndexOf(customIconMessage)
                    > advancedContent.Children.IndexOf(customIconButton));

            var accountEditorContent = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<StackPanel>(),
                panel => panel.Name == "AccountEditorContent");
            Assert.Equal(new Thickness(0, 10), accountEditorContent.Margin);

            Assert.Equal(ScrollBarVisibility.Hidden, scrollViewer.VerticalScrollBarVisibility);
            Assert.DoesNotContain(scrollViewer.GetVisualDescendants().OfType<ScrollBar>(),
                scrollBar => scrollBar.Orientation == Orientation.Vertical && scrollBar.IsVisible);
            Assert.True(scrollViewer.Extent.Height > scrollViewer.Viewport.Height);
            periodInput.BringIntoView();
            templateHost.UpdateLayout();
            Assert.True(scrollViewer.Offset.Y > 0);
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(360, "123456", false)]
    [InlineData(360, "00123456", false)]
    [InlineData(360, "00123456", true)]
    [InlineData(640, "00123456", false)]
    [InlineData(640, "00123456", true)]
    public void AccountRow_UsesAndroidLayoutAndKeepsCodesReachable(int width, string code, bool expanded)
    {
        var window = new MainWindow { Width = width };
        try
        {
            window.Show();
            var accountPage = Named<ContentControl>(window, "AccountListPage");
            var accountPageContent = accountPage.ContentTemplate!.Build(null)!;
            var accountList = Assert.Single(accountPageContent.GetLogicalDescendants().OfType<ListBox>(),
                list => list.Name == "AccountsListBox");
            var statusBadge = Assert.Single(accountPageContent.GetLogicalDescendants().OfType<Border>(),
                border => border.Classes.Contains("account-status-badge"));
            Assert.IsType<global::Avalonia.Controls.Shapes.Path>(statusBadge.Child);

            var copies = 0;
            var favoriteChanges = 0;
            var account = new AccountListItemViewModel(Guid.NewGuid(), "Issuer", "account",
                configuredPeriodSeconds: 60, customPeriodLabel: "60 s",
                copyCodeCommand: new TestCommand(() => copies++),
                toggleFavoriteCommand: new TestCommand(() => favoriteChanges++));
            account.UpdateNextTokenPreference(true);
            account.UpdateCode(code, 11, 60, code);
            var row = Assert.IsType<Border>(accountList.ItemTemplate!.Build(account));
            row.DataContext = account;
            window.Content = new StackPanel { Children = { row } };
            window.UpdateLayout();
            var layout = Assert.IsType<Grid>(row.Child);
            Assert.DoesNotContain("expanded-account", layout.Classes);
            var compactHeight = row.Bounds.Height;
            if (expanded) layout.Classes.Add("expanded-account");
            window.UpdateLayout();
            var rowHeight = row.Bounds.Height;

            var codeButton = Assert.Single(row.GetVisualDescendants().OfType<Button>(),
                button => button.Classes.Contains("row-code"));
            var countdown = Assert.Single(row.GetVisualDescendants().OfType<CountdownRing>());
            var identity = Assert.Single(row.GetVisualDescendants().OfType<AccountRow>());
            var codeBlock = Assert.Single(codeButton.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Classes.Contains("account-current-code"));
            var nextLabel = Assert.Single(codeButton.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Classes.Contains("account-next-label"));
            var codeBand = Assert.Single(row.GetVisualDescendants().OfType<Border>(),
                border => border.Classes.Contains("account-code-band"));
            var favorite = Assert.Single(row.GetVisualDescendants().OfType<Button>(),
                button => button.IsEffectivelyVisible && ReferenceEquals(button.Command, account.ToggleFavoriteCommand));
            var identityOrigin = identity.TranslatePoint(default, row)!.Value;
            var codeOrigin = codeBlock.TranslatePoint(default, row)!.Value;
            var timerOrigin = countdown.TranslatePoint(default, row)!.Value;
            var favoriteOrigin = favorite.TranslatePoint(default, row)!.Value;
            Assert.Equal(34, countdown.Bounds.Width, precision: 2);
            Assert.Equal(60, countdown.Maximum);
            var issuer = Assert.Single(identity.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == account.Issuer);
            Assert.True(issuer.IsEffectivelyVisible);
            Assert.All(issuer.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
            Assert.True(codeBlock.TextLayout.Width <= codeBlock.Bounds.Width + 1);
            Assert.InRange(codeOrigin.X + codeBlock.Bounds.Width, 0, row.Bounds.Width);
            Assert.Equal(expanded, codeBand.IsEffectivelyVisible);
            Assert.Equal(expanded, nextLabel.IsEffectivelyVisible);
            if (expanded)
            {
                Assert.True(rowHeight > compactHeight);
                Assert.True(codeOrigin.Y >= identityOrigin.Y + identity.Bounds.Height);
                Assert.True(codeOrigin.X < timerOrigin.X);
                Assert.True(favoriteOrigin.X >= timerOrigin.X + countdown.Bounds.Width);
            }
            else
            {
                Assert.True(codeOrigin.X >= timerOrigin.X + countdown.Bounds.Width);
                Assert.True(codeOrigin.Y < identityOrigin.Y + identity.Bounds.Height);
                Assert.True(timerOrigin.X >= favoriteOrigin.X + favorite.Bounds.Width);
            }

            var placeholder = Assert.Single(codeButton.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == (code.Length == 8 ? "•••• ••••" : "••• •••"));
            Assert.True(placeholder.IsEffectivelyVisible);
            account.Tick();
            window.UpdateLayout();
            Assert.False(placeholder.IsEffectivelyVisible);
            Assert.Equal(rowHeight, row.Bounds.Height, precision: 2);
            account.ShowCopyConfirmation("Copied");
            window.UpdateLayout();
            Assert.Contains(codeButton.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == "Copied");
            Assert.Equal(rowHeight, row.Bounds.Height, precision: 2);

            codeButton.Command!.Execute(codeButton.CommandParameter);
            favorite.Command!.Execute(favorite.CommandParameter);
            Assert.Equal(1, copies);
            Assert.Equal(1, favoriteChanges);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(320)]
    [InlineData(640)]
    public void AccountNavigationCards_AlignWithAccountRows(int width)
    {
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = width, Height = 540 };

        try
        {
            mainWindow.Show();
            var accountPage = mainWindow.FindControl<ContentControl>("AccountListPage");
            templateHost.Content = accountPage!.ContentTemplate!.Build(null);
            templateHost.Show();
            var list = Named<ListBox>(templateHost, "AccountsListBox");
            list.ItemsSource = new[] { new AccountListItemViewModel(Guid.NewGuid(), "Issuer", "Account") };
            templateHost.UpdateLayout();

            var row = Assert.Single(list.GetVisualDescendants().OfType<Border>(),
                border => border.Classes.Contains("account-row-container"));
            var favorites = Named<Border>(templateHost, "FavoritesGroupCard");
            var rowLeft = row.TranslatePoint(default, templateHost)!.Value.X;
            Assert.Equal(rowLeft, favorites.TranslatePoint(default, templateHost)!.Value.X, 1);
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaFact]
    public void GroupEditorFlyout_ProvidesBoundedNameColorAndAccountSelection()
    {
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = 380, Height = 540 };

        try
        {
            mainWindow.Show();
            var accountPage = mainWindow.FindControl<ContentControl>("AccountListPage");
            Assert.NotNull(accountPage?.ContentTemplate);
            templateHost.Content = accountPage.ContentTemplate.Build(null);
            templateHost.Show();
            var groupScroller = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<ScrollViewer>(),
                viewer => viewer.Name == "GroupCardsScrollViewer");
            Assert.Equal(ScrollBarVisibility.Hidden, groupScroller.HorizontalScrollBarVisibility);
            Assert.Equal(52, groupScroller.MaxHeight);
            var groupStrip = Assert.IsType<StackPanel>(groupScroller.Content);
            Assert.Equal(Orientation.Horizontal, groupStrip.Orientation);
            var favorites = Assert.IsType<Border>(groupStrip.Children[0]);
            Assert.Equal("FavoritesGroupCard", favorites.Name);
            Assert.Equal(42, favorites.MinHeight);
            var favoritesButton = Assert.IsType<Button>(favorites.Child);
            var favoritesContent = Assert.IsType<Grid>(favoritesButton.Content);
            var favoritesLabelRow = Assert.IsType<Grid>(favoritesContent.Children[1]);
            Assert.Equal("FavoritesGroupLabelRow", favoritesLabelRow.Name);
            Assert.Equal(2, favoritesLabelRow.ColumnDefinitions.Count);
            Assert.True(favoritesLabelRow.ColumnDefinitions[0].Width.IsStar);
            Assert.True(favoritesLabelRow.ColumnDefinitions[1].Width.IsAuto);
            var favoriteLabels = favoritesLabelRow.Children.OfType<TextBlock>().ToArray();
            Assert.Equal(2, favoriteLabels.Length);
            Assert.Equal(0, Grid.GetColumn(favoriteLabels[0]));
            Assert.Equal(1, Grid.GetColumn(favoriteLabels[1]));
            Assert.Equal(HorizontalAlignment.Right, favoriteLabels[1].HorizontalAlignment);
            var favoritesMenu = Assert.IsType<ContextMenu>(favorites.ContextMenu);
            var favoriteEdit = Assert.Single(favoritesMenu.Items.Cast<MenuItem>());
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.EditFavorites],
                favoriteEdit.Header);
            var groupItems = Assert.IsType<ItemsControl>(groupStrip.Children[1]);
            var noOpCommand = new TestCommand(() => { });
            groupItems.ItemsSource = new[]
            {
                new AccountGroupListItemViewModel(
                    new AccountGroup(Guid.NewGuid(), "Test group", "#0078D4"),
                    12,
                    false,
                    noOpCommand,
                    noOpCommand,
                    noOpCommand),
            };
            templateHost.UpdateLayout();
            var groupCard = Assert.Single(
                groupItems.GetLogicalDescendants().OfType<Border>(),
                border => border.Classes.Contains("group-card"));
            Assert.Equal(42, groupCard.MinHeight);
            var groupLabelRow = Assert.Single(
                groupCard.GetLogicalDescendants().OfType<Grid>(),
                grid => grid.Name == "GroupCardLabelRow");
            var groupLabels = groupLabelRow.Children.OfType<TextBlock>().ToArray();
            Assert.Equal(2, groupLabels.Length);
            Assert.Equal(0, Grid.GetColumn(groupLabels[0]));
            Assert.Equal(1, Grid.GetColumn(groupLabels[1]));
            Assert.Equal(HorizontalAlignment.Right, groupLabels[1].HorizontalAlignment);
            Assert.Equal(2, groupStrip.Children.Count);
            Assert.DoesNotContain(
                templateHost.GetLogicalDescendants().OfType<Control>(),
                control => control.Name is "AllAccountsGroupCard" or "UngroupedGroupCard" or "GroupBackButton");
            var accountSort = mainWindow.FindControl<Button>("AccountSortButton");
            Assert.NotNull(accountSort);
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.SortAccounts],
                AutomationProperties.GetName(accountSort));
            Assert.Equal(
                SymbolIconKind.Sort,
                Assert.IsType<SymbolIcon>(accountSort.Content).Kind);
            var flyout = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "GroupEditorFlyout");
            flyout.IsVisible = true;
            templateHost.UpdateLayout();

            var name = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<TextBox>(),
                textBox => textBox.Name == "GroupNameBox");
            Assert.Equal(AccountGroupPolicy.MaximumNameLength, name.MaxLength);
            Assert.Single(
                flyout.GetLogicalDescendants().OfType<TextBox>(),
                textBox => textBox.Name == "GroupAccountSearchBox");
            var colorList = Assert.Single(
                flyout.GetLogicalDescendants().OfType<ListBox>(),
                listBox => listBox.Classes.Contains("group-color-picker"));
            var groupNameIcon = Assert.Single(
                flyout.GetLogicalDescendants().OfType<SymbolIcon>(),
                icon => icon.Kind == SymbolIconKind.Folder);
            Assert.Equal(SymbolIconKind.Folder, groupNameIcon.Kind);
            Assert.Equal(27, groupNameIcon.IconSize);
            var favoritesIcon = Assert.Single(
                flyout.GetLogicalDescendants().OfType<SymbolIcon>(),
                icon => icon.Kind == SymbolIconKind.Favorite);
            Assert.Equal(27, favoritesIcon.IconSize);
            Assert.Equal(SelectionMode.Single, colorList.SelectionMode);
            Assert.Equal(ScrollBarVisibility.Disabled, ScrollViewer.GetHorizontalScrollBarVisibility(colorList));
            Assert.Equal(ScrollBarVisibility.Disabled, ScrollViewer.GetVerticalScrollBarVisibility(colorList));
            var accountPicker = Assert.Single(
                flyout.GetLogicalDescendants().OfType<ListBox>(),
                listBox => listBox.Name == "GroupAccountPicker");
            Assert.Equal(240, Assert.IsType<Grid>(accountPicker.Parent).Height);
            Assert.Equal(
                ScrollBarVisibility.Hidden,
                ScrollViewer.GetVerticalScrollBarVisibility(accountPicker));
            Assert.Single(accountPicker.GetVisualDescendants().OfType<VirtualizingStackPanel>());
            Assert.True(flyout.Bounds.Height > 0);
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsWindow_UsesPlatformAppropriateResponsiveSizeWithWholeCategoryTabs()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Equal(900, window.Width);
            Assert.Equal(720, window.Height);
            Assert.Equal(520, window.MinWidth);
            var screen = window.Screens.Primary!;
            var scale = screen.Scaling > 0 ? screen.Scaling : 1;
            Assert.True(window.Height <= screen.WorkingArea.Height / scale);
            Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
            Assert.InRange(Math.Abs(window.Position.Y + window.Height * scale / 2 - (screen.WorkingArea.Y + screen.WorkingArea.Height / 2.0)), 0, 1);
            Assert.Equal(!OperatingSystem.IsLinux(), window.Topmost);
            Assert.Equal(WindowDecorations.None, window.WindowDecorations);
            Assert.Empty(window.GetVisualDescendants().OfType<ProductTitleBar>());
            var settingsTabs = Assert.Single(
                window.GetVisualDescendants().OfType<TabControl>(),
                tabControl => tabControl.Classes.Contains("settings-tabs"));
            var tabs = settingsTabs.GetVisualDescendants().OfType<TabItem>().ToArray();
            Assert.Equal(8, tabs.Length);
            var tabHeaders = tabs
                .Select(tab => Assert.IsType<Grid>(tab.Header))
                .ToArray();
            Assert.Equal(
                [
                    Application.Current!.Resources[AvaloniaStringKeys.Appearance],
                    Application.Current.Resources[AvaloniaStringKeys.IconPacks],
                    Application.Current.Resources[AvaloniaStringKeys.Security],
                    Application.Current.Resources[TOTP.Avalonia.Shared.Import.MigrationStringKeys.DataAndBackup],
                    Application.Current.Resources[AvaloniaStringKeys.Miscellaneous],
                    Application.Current.Resources[AvaloniaStringKeys.Faq],
                    Application.Current.Resources[AvaloniaStringKeys.About],
                    Application.Current.Resources[AvaloniaStringKeys.SyncTitle]
                ],
                tabHeaders.Select(header => Assert.Single(header.Children.OfType<TextBlock>()).Text));
            Assert.Equal(
                [
                    SymbolIconKind.Palette,
                    SymbolIconKind.ImageStack,
                    SymbolIconKind.ShieldCheck,
                    SymbolIconKind.BackupRestore,
                    SymbolIconKind.Diagnostics,
                    SymbolIconKind.Help,
                    SymbolIconKind.Information,
                    SymbolIconKind.Network
                ],
                tabHeaders.Select(header => Assert.Single(header.Children.OfType<SymbolIcon>()).Kind));
            Assert.Equal(Dock.Left, settingsTabs.TabStripPlacement);
            Assert.True(window.CanResize);
            foreach (var row in tabs.GroupBy(tab => Math.Round(tab.Bounds.Top, 2)))
            {
                var rowTabs = row.OrderBy(tab => tab.Bounds.Left).ToArray();
                Assert.All(rowTabs, tab => Assert.True(tab.Bounds.Left >= 0 && tab.Bounds.Right <= settingsTabs.Bounds.Width));
                for (var index = 1; index < rowTabs.Length; index++)
                    Assert.True(rowTabs[index - 1].Bounds.Right <= rowTabs[index].Bounds.Left + 0.5);
            }
            Assert.All(
                tabs,
                tabItem =>
                {
                    Assert.Equal(0, tabItem.MinWidth);
                    Assert.Equal(12, tabItem.FontSize);
                    Assert.Equal(FontWeight.Normal, tabItem.FontWeight);
                    Assert.Equal(
                        global::Avalonia.Layout.HorizontalAlignment.Stretch,
                        tabItem.HorizontalContentAlignment);
                });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsWindow_RepeatedOwnedDialogsKeepTheirPreparedSizeAndConstraints()
    {
        var owner = new Window { Width = 380, Height = 540 };
        try
        {
            owner.Show();
            Size? previousSize = null;
            for (var iteration = 0; iteration < 8; iteration++)
            {
                var window = new SettingsWindow();
                try
                {
                    window.FitToOwnerScreen(owner);
                    var preparedPosition = window.Position;
                    var preparedSize = new Size(window.Width, window.Height);
                    var preparedMinimum = new Size(window.MinWidth, window.MinHeight);
                    var preparedMaximum = new Size(window.MaxWidth, window.MaxHeight);
                    Assert.False(window.IsVisible);
                    var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
                    Assert.NotNull(screen);
                    var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
                    Assert.Equal(Math.Floor(Math.Max(1, screen.WorkingArea.Width / scaling - 24)), window.MaxWidth);
                    Assert.Equal(Math.Floor(Math.Max(1, screen.WorkingArea.Height / scaling)), window.MaxHeight);
                    Assert.Equal(Math.Min(900, window.MaxWidth), window.Width);
                    var automaticHeight = Math.Floor(window.MaxHeight * 0.9);
                    Assert.Equal(Math.Min(720, automaticHeight), window.Height);
                    Assert.Equal(Math.Min(520, window.MaxWidth), window.MinWidth);
                    Assert.Equal(Math.Min(480, automaticHeight), window.MinHeight);

                    var closed = window.ShowDialog(owner);
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();

                    Assert.Same(owner, window.Owner);
                    Assert.Equal(preparedPosition, window.Position);
                    Assert.True(window.CanResize);
                    Assert.Equal(preparedSize, new Size(window.Width, window.Height));
                    Assert.Equal(preparedSize, window.ClientSize);
                    Assert.Equal(preparedMinimum, new Size(window.MinWidth, window.MinHeight));
                    Assert.Equal(preparedMaximum, new Size(window.MaxWidth, window.MaxHeight));
                    Assert.Equal(previousSize ?? preparedSize, preparedSize);
                    previousSize = preparedSize;
                    window.Close();
                    Assert.True(closed.IsCompletedSuccessfully);
                }
                finally
                {
                    window.Close();
                }
            }
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("zh-Hans")]
    public void SettingsWindow_RegularViewportFitsCommonAppearanceCardsAndScrollsToPlatformOptions(string culture)
    {
        var window = new SettingsWindow
        {
            Width = 960,
            Height = 820
        };
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(culture);
        using var settingsPage = new SettingsPageViewModel(new TestSettingsService(), localization,
            supportsInterfaceScale: () => true);

        try
        {
            window.Show();
            var appearanceHost = Assert.Single(
                window.GetVisualDescendants().OfType<ContentControl>(),
                control => control.Name == "AppearanceSettingsHost");
            appearanceHost.Content = settingsPage;
            window.UpdateLayout();

            var scroller = Assert.Single(
                window.GetVisualDescendants().OfType<ScrollViewer>(),
                control => control.Name == "AppearanceSettingsScroll");
            Assert.True(scroller.Viewport.Height > 0);
            var panel = window.GetVisualDescendants().OfType<StackPanel>().Single(control => control.Name == "AppearanceSettingsPanel");
            var qrCard = panel.GetVisualDescendants().OfType<Border>().Single(control => control.Name == "AppearanceQrPreviewCard");
            var qrBottom = qrCard.TranslatePoint(new Point(0, qrCard.Bounds.Height), scroller)!.Value.Y;
            Assert.True(qrBottom <= scroller.Viewport.Height + .5,
                $"QR preview ends at {qrBottom:F1} in a {scroller.Viewport.Height:F1}-high Appearance viewport.");
            var interfaceCard = panel.GetVisualDescendants().OfType<Border>().Single(control => control.Name == "AppearanceInterfaceScaleCard");
            Assert.True(interfaceCard.IsVisible);
            window.UpdateLayout();
            interfaceCard.BringIntoView();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var position = interfaceCard.TranslatePoint(default, scroller)!.Value;
            Assert.True(position.Y >= -.5 && position.Y + interfaceCard.Bounds.Height <= scroller.Viewport.Height + .5);
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + .5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MasterPasswordChange_UsesNeutralActionStyle()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var settingsTabs = Assert.Single(
                window.GetVisualDescendants().OfType<TabControl>(),
                tabControl => tabControl.Classes.Contains("settings-tabs"));
            settingsTabs.SelectedIndex = 2;
            window.UpdateLayout();

            var authorizationHost = Assert.Single(
                window.GetVisualDescendants().OfType<ContentControl>(),
                control => control.Name == "AuthorizationSettingsHost");
            var contentTemplate = authorizationHost.ContentTemplate;
            Assert.NotNull(contentTemplate);
            using var authorization = new AuthorizationSettingsViewModel(new LayoutAuthorization(), new LayoutDialogs(),
                new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog()), new TOTP.Infrastructure.Security.PasswordValidationService());
            authorizationHost.Content = authorization;
            window.UpdateLayout();
            var changeButton = Assert.Single(
                authorizationHost.GetVisualDescendants().OfType<Button>(),
                control => control.Name == "MasterPasswordChangeButton");

            Assert.DoesNotContain("primary", changeButton.Classes);
            Assert.DoesNotContain("danger", changeButton.Classes);
            Assert.Contains("outline", changeButton.Classes);
            Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(changeButton.Background).Color);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void GroupEditorAccountPicker_RealizesOnlyViewportRowsForLargeVault()
    {
        var mainWindow = new MainWindow();
        var templateHost = new Window { Width = 380, Height = 540 };
        var accounts = Enumerable.Range(0, 800)
            .Select(index => new GroupAccountSelectionViewModel(
                Guid.NewGuid(),
                $"Issuer {index:000}",
                $"account-{index:000}",
                TOTP.Avalonia.Shared.Branding.BrandInfo.Generic($"Issuer {index:000}"),
                showIssuerLogo: true,
                isSelected: false))
            .ToArray();

        try
        {
            mainWindow.Show();
            var accountPage = mainWindow.FindControl<ContentControl>("AccountListPage");
            Assert.NotNull(accountPage?.ContentTemplate);
            templateHost.Content = accountPage.ContentTemplate.Build(null);
            templateHost.Show();

            var flyout = Assert.Single(
                templateHost.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "GroupEditorFlyout");
            flyout.IsVisible = true;
            var accountPicker = Assert.Single(
                flyout.GetLogicalDescendants().OfType<ListBox>(),
                listBox => listBox.Name == "GroupAccountPicker");
            accountPicker.ItemsSource = accounts;
            templateHost.UpdateLayout();

            var realizedRows = accountPicker.GetVisualDescendants().OfType<ListBoxItem>().Count();
            Assert.InRange(realizedRows, 1, 20);
            Assert.Equal(800, accountPicker.ItemCount);
        }
        finally
        {
            templateHost.Close();
            mainWindow.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsWindow_DarkFaqCardsUseConfiguredHeaderBackground()
    {
        var application = Assert.IsType<App>(Application.Current);
        var previousTheme = application.RequestedThemeVariant;
        application.RequestedThemeVariant = ThemeVariant.Dark;
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var settingsTabs = Assert.Single(
                window.GetVisualDescendants().OfType<TabControl>(),
                tabControl => tabControl.Classes.Contains("settings-tabs"));
            settingsTabs.SelectedIndex = 5;
            window.UpdateLayout();

            var faqCards = window
                .GetVisualDescendants()
                .OfType<Border>()
                .Where(border => border.Classes.Contains("faq-card"))
                .ToArray();
            Assert.Equal(7, faqCards.Length);
            Assert.All(faqCards, card => Assert.Equal(
                Color.Parse(card.Classes.Contains("expanded") ? "#12203A" : "#0E192D"),
                Assert.IsType<SolidColorBrush>(card.Background).Color));
            var renderedHeaders = faqCards
                .Select(card => Assert.Single(
                    card.GetVisualDescendants().OfType<ToggleButton>(),
                    toggle => toggle.Name == "ExpanderHeader"))
                .ToArray();
            Assert.All(renderedHeaders, header =>
            {
                Assert.Equal(
                    Brushes.Transparent.Color,
                    Assert.IsAssignableFrom<ISolidColorBrush>(header.Background).Color);
                var renderedHeaderSurface = Assert.Single(
                    header.GetVisualDescendants().OfType<Border>(),
                    border => border.Name == "ToggleButtonBackground");
                Assert.Equal(
                    Brushes.Transparent.Color,
                    Assert.IsAssignableFrom<ISolidColorBrush>(renderedHeaderSurface.Background).Color);
            });
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public void SettingsWindow_LongImportsUseCenteredOverlayProgressOutsideLayoutFlow()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            window.UpdateLayout();

            var overlay = window.FindControl<Border>("SettingsImportProgressOverlay");
            Assert.NotNull(overlay);
            Assert.Equal(100, overlay.GetValue(Panel.ZIndexProperty));
            var progress = Assert.Single(
                overlay.GetVisualDescendants().OfType<ProgressBar>());
            Assert.False(progress.IsIndeterminate);
            var panel = Assert.Single(
                overlay.GetVisualChildren().OfType<Border>());
            Assert.Equal(
                global::Avalonia.Layout.HorizontalAlignment.Center,
                panel.HorizontalAlignment);
            Assert.Equal(
                global::Avalonia.Layout.VerticalAlignment.Center,
                panel.VerticalAlignment);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsWindow_CloseButtonHasLocalizedAutomationName()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var closeButton = Assert.Single(
                window.GetVisualDescendants().OfType<Button>(),
                button => button.Classes.Contains("icon")
                    && button.Content is SymbolIcon { Kind: SymbolIconKind.Close });

            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.CloseSettings],
                AutomationProperties.GetName(closeButton));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void BackupAndImportSettings_AreSeparatedIntoDedicatedTabs()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var host = window.FindControl<ContentControl>("ImportExportSettingsHost");
            Assert.NotNull(host?.ContentTemplate);
            var content = Assert.IsAssignableFrom<Control>(host.ContentTemplate!.Build(null));

            var exportButton = Assert.Single(
                content.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "EncryptedBackupExportButton");
            var openFolderButton = Assert.Single(
                content.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "OpenLastBackupFolderButton");
            var openExportAfterCheckBox = Assert.Single(
                content.GetLogicalDescendants().OfType<CheckBox>(),
                checkBox => checkBox.Name == "OpenExportAfterCheckBox");
            var exportPanel = Assert.Single(
                content.GetLogicalDescendants().OfType<Border>(),
                border => border.Name == "EncryptedBackupExportPanel");
            Assert.Contains("primary", exportButton.Classes);
            Assert.Equal(HorizontalAlignment.Left, exportButton.HorizontalAlignment);
            Assert.Contains("secondary", openFolderButton.Classes);
            Assert.Equal(HorizontalAlignment.Left, openFolderButton.HorizontalAlignment);
            Assert.Contains(openFolderButton, exportPanel.GetLogicalDescendants());
            Assert.Contains(openExportAfterCheckBox, exportPanel.GetLogicalDescendants());
            Assert.DoesNotContain(content.GetLogicalDescendants().OfType<Button>(), button => button.Name == "EncryptedBackupRestoreButton");
            Assert.DoesNotContain(content.GetLogicalDescendants().OfType<Border>(), border => border.Name == "EncryptedBackupRestorePanel");
            Assert.DoesNotContain(content.GetLogicalDescendants().OfType<ComboBox>(), combo => combo.Name == "RestoreConflictStrategyComboBox");
            Assert.DoesNotContain(
                content.GetLogicalDescendants().OfType<Button>(),
                button => button.Name is "OtherFormatsImportButton" or "GoogleAuthenticatorImportButton");
            Assert.DoesNotContain(
                content.GetLogicalDescendants().OfType<Button>(),
                button => button.Name is "BrandIconsImportButton" or "BrandIconsResetButton");

            var migrationPanel = Assert.Single(content.GetLogicalDescendants().OfType<SettingsImportPanel>());
            Assert.Single(migrationPanel.GetLogicalDescendants().OfType<ComboBox>(), combo => combo.Name == "ExportHelpSource");

        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AppearanceAndBrandIconSettings_AreSeparatedIntoDedicatedTabs()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var appearanceHost = window.FindControl<ContentControl>("AppearanceSettingsHost");
            Assert.NotNull(appearanceHost?.ContentTemplate);
            var appearanceContent = Assert.IsAssignableFrom<Control>(
                appearanceHost.ContentTemplate!.Build(null));
            var appearancePanel = Assert.Single(
                appearanceContent.GetLogicalDescendants().OfType<StackPanel>(),
                panel => panel.Name == "AppearanceSettingsPanel");
            var appearanceSettingPanels = appearancePanel.Children
                .OfType<Border>()
                .ToArray();
            Assert.Equal(
                [
                    "AppearancePersonalizationCard",
                    "AppearanceAccountDisplayCard",
                    "AppearanceQrPreviewCard",
                    "AppearanceInterfaceScaleCard"
                ],
                appearanceSettingPanels.Select(panel => panel.Name));
            Assert.All(
                appearanceSettingPanels,
                panel => Assert.Contains("settings-card", panel.Classes));
            var appearanceIssuerLogoPanel = Assert.Single(
                appearancePanel.GetLogicalDescendants().OfType<Grid>(),
                panel => panel.Name == "AppearanceIssuerLogoPanel");
            var appearanceIssuerLogoCheckBox = Assert.Single(
                appearanceIssuerLogoPanel.GetLogicalDescendants().OfType<ToggleSwitch>());
            Assert.Equal(
                Application.Current!.Resources[AvaloniaStringKeys.ShowIssuerLogo],
                AutomationProperties.GetName(appearanceIssuerLogoCheckBox));

            var host = window.FindControl<ContentControl>("MiscSettingsHost");
            Assert.NotNull(host?.ContentTemplate);
            var content = Assert.IsAssignableFrom<Control>(host.ContentTemplate.Build(null));
            var panels = Assert.IsType<StackPanel>(content).Children.OfType<Border>().ToArray();
            var panel = Assert.Single(panels, border => border.Name == "MiscSettingsPanel");
            var reportPanel = Assert.Single(panels, border => border.Name == "ProblemReportSettingsPanel");
            Assert.Equal(2, panels.Length);
            Assert.Contains("settings-card", reportPanel.Classes);
            var loggingPicker = Assert.Single(
                panel.GetLogicalDescendants().OfType<ComboBox>(),
                comboBox => comboBox.Name == "MinimumLoggingLevelPicker");
            Assert.NotNull(loggingPicker);
            var emailLogButton = Assert.Single(
                panel.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "EmailDiagnosticLogButton");
            Assert.DoesNotContain("wide", emailLogButton.Classes);
            var logControls = Assert.IsType<Grid>(emailLogButton.Parent);
            Assert.Equal("SupportLogControls", logControls.Name);
            Assert.Same(logControls, loggingPicker.Parent);
            var githubReportButton = Assert.Single(reportPanel.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "ReportOnGitHubButton");
            Assert.DoesNotContain("wide", githubReportButton.Classes);
            Assert.Contains(reportPanel.GetLogicalDescendants().OfType<TextBlock>(), text =>
                Equals(text.Text, Application.Current!.Resources[AvaloniaStringKeys.SupportReportPublicHelp]));
            Assert.Contains(reportPanel.GetLogicalDescendants().OfType<TextBlock>(), text =>
                Equals(text.Text, Application.Current!.Resources[AvaloniaStringKeys.SupportReportWarning]));
            Assert.Contains(
                panel.GetLogicalDescendants().OfType<TextBlock>(),
                textBlock => Equals(
                    textBlock.Text,
                    Application.Current!.Resources[AvaloniaStringKeys.SupportLogsNotice]));
            Assert.DoesNotContain(
                panel.GetLogicalDescendants().OfType<Button>(),
                button => button.Name is "BrandIconsImportButton" or "BrandIconsResetButton");

            var brandIconHost = window.FindControl<ContentControl>("BrandIconSettingsHost");
            Assert.NotNull(brandIconHost?.ContentTemplate);
            var brandIconContent = Assert.IsAssignableFrom<Control>(
                brandIconHost.ContentTemplate!.Build(null));
            var brandIconsPanel = Assert.Single(
                brandIconContent.GetLogicalDescendants().OfType<StackPanel>(),
                border => border.Name == "BrandIconsPanel");
            Assert.Equal(new Thickness(4, 8, 4, 4), brandIconsPanel.Margin);
            var importButton = Assert.Single(
                brandIconsPanel.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "BrandIconsImportButton");
            var resetButton = Assert.Single(
                brandIconsPanel.GetLogicalDescendants().OfType<Button>(),
                button => button.Name == "BrandIconsResetButton");
            Assert.DoesNotContain("wide", importButton.Classes);
            Assert.Equal(HorizontalAlignment.Stretch, importButton.HorizontalAlignment);
            Assert.Contains("secondary", resetButton.Classes);
            Assert.DoesNotContain("wide", resetButton.Classes);
            Assert.Equal(HorizontalAlignment.Stretch, resetButton.HorizontalAlignment);
            Assert.Same(importButton.Parent, resetButton.Parent);
            Assert.Equal(HorizontalAlignment.Stretch, Assert.IsAssignableFrom<Control>(importButton.Parent).HorizontalAlignment);
            var resetButtonLabel = Assert.IsType<SymbolIconLabel>(resetButton.Content);
            Assert.Equal(SymbolIconKind.Delete, resetButtonLabel.Kind);
            var builderLink = Assert.Single(
                brandIconsPanel.GetLogicalDescendants().OfType<HyperlinkButton>());
            Assert.Equal(
                new Uri("https://github.com/Legends/otp-harbor-icon-pack-builder"),
                builderLink.NavigateUri);
            var builderLinkLabel = Assert.IsType<SymbolIconLabel>(builderLink.Content);
            Assert.Equal(SymbolIconKind.ExternalLink, builderLinkLabel.Kind);
            Assert.Contains(
                brandIconsPanel.GetLogicalDescendants().OfType<TextBlock>(),
                textBlock => Equals(
                    textBlock.Text,
                    Application.Current!.Resources[AvaloniaStringKeys.BrandIconsHelp]));
            Assert.Contains(
                brandIconsPanel.GetLogicalDescendants().OfType<ToggleSwitch>(),
                checkBox => Equals(
                    AutomationProperties.GetName(checkBox),
                    Application.Current!.Resources[AvaloniaStringKeys.ShowIssuerLogo]));
            Assert.DoesNotContain(
                panel.GetLogicalDescendants().OfType<CheckBox>(),
                checkBox => checkBox.Name == "OpenExportAfterCheckBox");
            Assert.DoesNotContain(
                panel.GetLogicalDescendants().OfType<TextBlock>(),
                textBlock => textBlock.Text is not null
                    && Equals(
                        textBlock.Text,
                        Application.Current!.Resources[AvaloniaStringKeys.SettingsAutoSaveHint]));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SettingsTabs_UseOneBottomOverlayOutsideTabContent()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            var settingsTabs = Assert.Single(
                window.GetVisualDescendants().OfType<TabControl>(),
                tabControl => tabControl.Classes.Contains("settings-tabs"));
            Assert.Equal(8, settingsTabs.ItemCount);
            NotificationBanner? overlay = null;
            for (var tabIndex = 0; tabIndex < settingsTabs.ItemCount; tabIndex++)
            {
                settingsTabs.SelectedIndex = tabIndex;
                window.UpdateLayout();

                var currentOverlay = Assert.Single(
                    window.GetVisualDescendants().OfType<NotificationBanner>(),
                    control => control.Name == "SettingsNotificationToast");
                overlay ??= currentOverlay;
                Assert.Same(overlay, currentOverlay);
                Assert.Equal(VerticalAlignment.Bottom, currentOverlay.VerticalAlignment);
                Assert.Equal(HorizontalAlignment.Center, currentOverlay.HorizontalAlignment);
                Assert.False(currentOverlay.IsHitTestVisible);
                Assert.Contains("toast", currentOverlay.Classes);
                Assert.Equal(new Thickness(16, 16, 16, 18), currentOverlay.Margin);
                Assert.DoesNotContain(
                    currentOverlay,
                    settingsTabs.GetVisualDescendants());
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(520, 480)]
    [InlineData(520, 620)]
    [InlineData(800, 620)]
    public void SecurityBehaviorSettings_ClipboardHasSeparateMatchingBorder(int width, int height)
    {
        var window = new SettingsWindow { Width = width, Height = height };
        var catalog = new AvaloniaStringCatalog();
        var localization = new AvaloniaLocalizationService(window.Resources, catalog);
        using var settingsPage = new SettingsPageViewModel(new TestSettingsService(), localization);

        try
        {
            window.Show();
            var settingsTabs = Assert.Single(
                window.GetVisualDescendants().OfType<TabControl>(),
                tabControl => tabControl.Classes.Contains("settings-tabs"));
            settingsTabs.SelectedIndex = 2;
            window.UpdateLayout();
            var settingsHost = Assert.Single(
                window.GetVisualDescendants().OfType<ContentControl>(),
                control => control.Name == "SecurityBehaviorSettingsHost");
            settingsHost.Content = settingsPage;
            window.UpdateLayout();

            var scrollViewer = Assert.Single(
                window.GetVisualDescendants().OfType<ScrollViewer>(),
                control => control.Name == "SecuritySettingsScroll");
            var behaviorSettings = Assert.Single(
                window.GetVisualDescendants().OfType<Border>(),
                control => control.Name == "SecurityBehaviorSettings");
            Assert.Contains(behaviorSettings, scrollViewer.GetVisualDescendants());
            var autoLockSelector = Assert.Single(
                behaviorSettings.GetVisualDescendants().OfType<ComboBox>(),
                control => control.Name == "AutoLockSelector");
            Assert.Equal(9, autoLockSelector.ItemCount);
            Assert.Equal(
                TimeSpan.FromMinutes(10),
                Assert.IsType<SettingsPageViewModel.AutoLockOption>(
                    autoLockSelector.SelectedItem).Timeout);
            var clipboardLifetimeSelector = Assert.Single(
                settingsHost.GetVisualDescendants().OfType<ComboBox>(),
                control => control.Name == "ClipboardLifetimeSelector");
            var clipboardSettings = Assert.Single(settingsHost.GetVisualDescendants().OfType<Border>(),
                control => control.Name == "ClipboardBehaviorSettings");
            Assert.Same(behaviorSettings.Parent, clipboardSettings.Parent);
            Assert.Contains("settings-card", behaviorSettings.Classes);
            Assert.Contains("settings-card", clipboardSettings.Classes);
            Assert.Equal(behaviorSettings.BorderThickness, clipboardSettings.BorderThickness);
            Assert.Equal(behaviorSettings.BorderBrush, clipboardSettings.BorderBrush);
            Assert.Equal(behaviorSettings.Background, clipboardSettings.Background);
            Assert.DoesNotContain(clipboardLifetimeSelector, behaviorSettings.GetVisualDescendants());
            Assert.Contains(clipboardLifetimeSelector, clipboardSettings.GetVisualDescendants());
            Assert.DoesNotContain(autoLockSelector, clipboardSettings.GetVisualDescendants());
            Assert.Equal(2, behaviorSettings.GetVisualDescendants().OfType<CheckBox>().Count());
            Assert.Empty(clipboardSettings.GetVisualDescendants().OfType<CheckBox>());
            Assert.Equal(6, clipboardLifetimeSelector.ItemCount);
            Assert.Equal(
                [5, 10, 15, 20, 30, 60],
                settingsPage.ClipboardLifetimeOptions.Select(option => option.Seconds));
            Assert.Empty(behaviorSettings.GetVisualDescendants().OfType<NumericUpDown>());
            var clipboardHeading = Assert.Single(clipboardSettings.GetVisualDescendants().OfType<TextBlock>(), text => text.Classes.Contains("settings-row-label"));
            foreach (var locale in new[] { "en", "de", "fr", "es" })
            {
                localization.ApplyCulture(locale);
                window.UpdateLayout();
                Assert.Equal(catalog.Get(AvaloniaStringKeys.SecurityClipboardTitle, CultureInfo.GetCultureInfo(locale)), clipboardHeading.Text);
                Assert.True(clipboardSettings.Bounds.Top > behaviorSettings.Bounds.Bottom);
                Assert.True(scrollViewer.Extent.Width <= scrollViewer.Viewport.Width + 1);
                Assert.True(clipboardHeading.Bounds.Width <= clipboardSettings.Bounds.Width);
                clipboardLifetimeSelector.BringIntoView();
                window.UpdateLayout();
                var bottom = clipboardLifetimeSelector.TranslatePoint(new Point(0, clipboardLifetimeSelector.Bounds.Height), scrollViewer);
                Assert.NotNull(bottom);
                Assert.InRange(bottom.Value.Y, 1, scrollViewer.Viewport.Height + 1);
            }
            clipboardLifetimeSelector.SelectedItem = settingsPage.ClipboardLifetimeOptions.Single(option => option.Seconds == 30);
            Assert.Equal(30, settingsPage.SelectedClipboardLifetime!.Seconds);
            Assert.Equal(TimeSpan.FromMinutes(10), settingsPage.SelectedAutoLock!.Timeout);
            autoLockSelector.SelectedItem = settingsPage.AutoLockOptions.Single(option => option.Timeout == TimeSpan.FromMinutes(5));
            Assert.Equal(TimeSpan.FromMinutes(5), settingsPage.SelectedAutoLock!.Timeout);
            Assert.Equal(30, settingsPage.SelectedClipboardLifetime.Seconds);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DarkVariant_UsesOriginalNavyAndPurplePalette()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Dark;
        var window = new MainWindow();

        try
        {
            window.Show();

            Assert.True(window.TryFindResource(
                "BrushWindowBackground",
                ThemeVariant.Dark,
                out var background));
            Assert.Equal(
                Color.Parse("#0C1C33"),
                Assert.IsType<SolidColorBrush>(background).Color);
            Assert.True(window.TryFindResource(
                "BrushAccent",
                ThemeVariant.Dark,
                out var accent));
            Assert.Equal(
                Color.Parse("#7D7FF4"),
                Assert.IsType<SolidColorBrush>(accent).Color);
            Assert.True(window.TryFindResource(
                "BrushToastBackground",
                ThemeVariant.Dark,
                out var toastBackground));
            Assert.Equal(
                Color.Parse("#243C63"),
                Assert.IsType<SolidColorBrush>(toastBackground).Color);
            Assert.NotEqual(
                Assert.IsType<SolidColorBrush>(background).Color,
                Assert.IsType<SolidColorBrush>(toastBackground).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    [AvaloniaFact]
    public void LightVariant_UsesBrightSurfaceAndMatchingBlueAccent()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Light;
        var window = new MainWindow();

        try
        {
            window.Show();

            Assert.True(window.TryFindResource(
                "BrushWindowBackground",
                ThemeVariant.Light,
                out var background));
            Assert.Equal(
                Colors.White,
                Assert.IsType<SolidColorBrush>(background).Color);
            Assert.True(window.TryFindResource(
                "BrushAccountItemBackground",
                ThemeVariant.Light,
                out var accountBackground));
            Assert.Equal(
                Color.Parse("#F2F4FB"),
                Assert.IsType<SolidColorBrush>(accountBackground).Color);
            Assert.True(window.TryFindResource(
                "BrushAccent",
                ThemeVariant.Light,
                out var accent));
            Assert.Equal(
                Color.Parse("#168AE0"),
                Assert.IsType<SolidColorBrush>(accent).Color);
            Assert.True(window.TryFindResource(
                "BrushToastBackground",
                ThemeVariant.Light,
                out var toastBackground));
            Assert.Equal(
                Color.Parse("#F7F8FC"),
                Assert.IsType<SolidColorBrush>(toastBackground).Color);
            Assert.NotEqual(
                Assert.IsType<SolidColorBrush>(background).Color,
                Assert.IsType<SolidColorBrush>(toastBackground).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    [AvaloniaFact]
    public void ExpiringAccountProgress_UsesThemeWarningBrush()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = ThemeVariant.Light;
        var progress = new ProgressBar { Maximum = 30, Value = 10 };
        progress.Classes.Add("account-countdown");
        progress.Classes.Add("expiring");
        var window = new Window { Content = progress };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.True(progress.TryFindResource("BrushCountdownExpiring", ThemeVariant.Light, out var expiring));
            Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(expiring).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(progress.Foreground).Color);
            progress.Classes.Remove("expiring");
            window.UpdateLayout();
            Assert.NotEqual(Assert.IsAssignableFrom<ISolidColorBrush>(expiring).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(progress.Foreground).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    [AvaloniaFact]
    public void AccountCountdownProgress_RendersAsOneDipHairline()
    {
        var progress = new ProgressBar
        {
            Width = 200,
            Maximum = 30,
            Value = 15
        };
        progress.Classes.Add("account-countdown");
        var window = new Window { Content = progress };

        try
        {
            window.Show();
            window.UpdateLayout();

            Assert.Equal(1, progress.Bounds.Height, precision: 2);
            Assert.Equal(0, progress.MinHeight);
            Assert.Equal(1, progress.MaxHeight);
            Assert.True(progress.ClipToBounds);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void HighContrastVariant_ResolvesDedicatedSemanticPalette()
    {
        var application = Assert.IsType<App>(Application.Current);
        application.RequestedThemeVariant = AvaloniaThemeVariants.HighContrast;
        var window = new MainWindow();

        try
        {
            window.Show();

            Assert.True(window.TryFindResource(
                "BrushWindowBackground",
                AvaloniaThemeVariants.HighContrast,
                out var background));
            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(background).Color);
            Assert.True(window.TryFindResource(
                "BrushFocus",
                AvaloniaThemeVariants.HighContrast,
                out var focus));
            Assert.Equal(Color.Parse("#00FFFF"), Assert.IsType<SolidColorBrush>(focus).Color);
        }
        finally
        {
            window.Close();
            application.RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    private sealed class TestCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }

    private sealed class TestSelectionModel(object? selectedItem, object? rejectedItem) :
        System.ComponentModel.INotifyPropertyChanged
    {
        private object? _selectedItem = selectedItem;
        private readonly object? _rejectedItem = rejectedItem;

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public object? SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (ReferenceEquals(value, _rejectedItem)) return;
                if (ReferenceEquals(_selectedItem, value)) return;
                _selectedItem = value;
                NotifySelectionChanged();
            }
        }

        public void RestorePreviousSelection()
        {
            var previous = _selectedItem;
            _selectedItem = null;
            NotifySelectionChanged();
            _selectedItem = previous;
            NotifySelectionChanged();
        }

        private void NotifySelectionChanged() => PropertyChanged?.Invoke(
            this,
            new System.ComponentModel.PropertyChangedEventArgs(nameof(SelectedItem)));
    }

    private sealed class TestSettingsService : ISettingsService
    {
        public IAppSettings Current { get; } = new AppSettings();

        public Task<Result<IAppSettings>> LoadAsync() =>
            Task.FromResult(Result.Ok(Current));

        public Task<Result> SaveAsync() => Task.FromResult(Result.Ok());
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan? maximumWait = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        timeout.CancelAfter(maximumWait ?? TimeSpan.FromSeconds(3));

        while (!predicate())
            await Task.Delay(10, timeout.Token);
    }
}
