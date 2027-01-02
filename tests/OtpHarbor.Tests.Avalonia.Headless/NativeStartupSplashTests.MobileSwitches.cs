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
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Sync;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(320, "de")]
    [InlineData(360, "en")]
    [InlineData(360, "de")]
    [InlineData(360, "fr")]
    [InlineData(360, "es")]
    [InlineData(360, "zh-Hans")]
    [InlineData(430, "de")]
    [InlineData(360, "fr", true)]
    public async Task MobileSettings_KeepLocalizedHeadingsAndButtonWordsIntact(int width, string culture, bool dark = false)
    {
        var device = new Mock<TOTP.Core.Services.Interfaces.IDeviceSync>();
        var syncStatus = SyncStatus.Unpaired;
        device.Setup(service => service.GetStatusAsync()).ReturnsAsync(() => syncStatus);
        var promptRequested = new TaskCompletionSource<SyncPasswordPrompt>(TaskCreationOptions.RunContinuationsAsynchronously);
        var promptAnswer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pairingFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sync = new SyncPanelViewModel(device.Object,
            new TOTP.Avalonia.Mobile.Localization.MobileStringCatalog(System.Globalization.CultureInfo.GetCultureInfo(culture)).Get,
            Mock.Of<IQrCodeService>(), _ => Task.FromResult<(string?, bool)>(("synthetic-offer", false)),
            (request, token) =>
            {
                promptRequested.SetResult(request);
                return promptAnswer.Task.WaitAsync(token);
            });
        sync.PropertyChanged += (_, _) =>
        {
            if (sync.PairingCompleted) pairingFinished.TrySetResult();
        };
        device.Setup(service => service.RunAsync(null, "synthetic-offer", sync, It.IsAny<CancellationToken>()))
            .Returns(async (string? _, string? _, ISyncInteraction interaction, CancellationToken token) =>
            {
                if (!await interaction.ConfirmCodeAsync("ABC123", token)) return SyncStatus.Cancelled;
                var answer = await interaction.RequestPasswordAsync(true, token);
                if (answer is null) return SyncStatus.Cancelled;
                syncStatus = SyncStatus.Paired;
                return SyncStatus.Paired;
            });
        var account = new Account(Guid.NewGuid(), "Example", "AAAA", "test@example.invalid");
        var reviewPresented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        device.Setup(service => service.RunAsync(null, null, sync, It.IsAny<CancellationToken>()))
            .Returns(async (string? _, string? _, ISyncInteraction interaction, CancellationToken token) =>
            {
                interaction.ReportProgress(SyncProgress.ReviewingChanges);
                var changes = Enumerable.Range(1, 44)
                    .Select(id => new SyncChange(SyncSide.Android, SyncChangeKind.Added, $"Example {id}", false))
                    .ToArray();
                var review = interaction.ReviewAsync(new(changes,
                    [new(new(account.ID), account, null)]), token);
                reviewPresented.SetResult();
                await review;
                return SyncStatus.Complete;
            });
        var context = CreateContext(culture: culture, sync: sync);
        var model = context.Model;
        await model.InitializeAsync();
        await model.ShowSettingsAsync();
        var view = CreateView(model);
        var window = new Window
        {
            Width = width,
            Height = 640,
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
            Check();
            foreach (var command in new[]
            {
                model.ShowAppearanceSettingsCommand, model.ShowBrandIconSettingsCommand,
                model.ShowSecuritySettingsCommand, model.ShowBackupSettingsCommand, model.ShowSyncSettingsCommand,
                model.ShowMiscSettingsCommand, model.ShowFaqSettingsCommand, model.ShowInfoSettingsCommand
            })
            {
                Assert.True(command.CanExecute(null));
                command.Execute(null);
                Assert.True(model.IsSettingsCategoryDetailVisible);
                Check();
                if (model.IsBackupSettingsVisible) Capture("backup");
                if (model.IsSyncSettingsVisible)
                {
                    Assert.True(sync.CanStart);
                    Assert.Equal(model.SyncTitle, Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(),
                        text => text.Name == "SyncSettingsHeading").Text);
                    Assert.True(sync.IsPairingEntry);
                    Capture("sync-pairing");
                    var syncPanel = Assert.Single(view.GetVisualDescendants().OfType<SyncPanel>());
                    var pair = syncPanel.FindControl<Button>("SyncPairStart")!;
                    var pairCaption = Assert.Single(pair.GetVisualDescendants().OfType<TextBlock>());
                    var captionStart = pairCaption.TranslatePoint(default, pair)!.Value.X;
                    Assert.InRange(captionStart + pairCaption.Bounds.Width, 1, pair.Bounds.Width);
                    var token = TestContext.Current.CancellationToken;
                    pair.Command!.Execute(null);
                    Check();
                    Assert.True(sync.HasCode);
                    var code = syncPanel.FindControl<ItemsControl>("SyncCodeCells")!;
                    Assert.True(code.IsEffectivelyVisible);
                    var bodyViewport = syncPanel.FindControl<ScrollViewer>("SyncBodyScroll")!;
                    var codeTop = code.TranslatePoint(default, bodyViewport)!.Value.Y;
                    Assert.InRange(codeTop, 0, bodyViewport.Viewport.Height);
                    Assert.InRange(codeTop + code.Bounds.Height, codeTop + 1, bodyViewport.Viewport.Height);
                    Capture("sync-verify");
                    sync.Approve();
                    var prompt = await promptRequested.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                    Assert.Equal(sync.PasswordTitle, prompt.Title);
                    Assert.True(sync.NeedsPassword);
                    Assert.DoesNotContain(syncPanel.GetVisualDescendants().OfType<RevealableSecretInput>(),
                        field => field.IsEffectivelyVisible);
                    promptAnswer.SetResult("synthetic recovery password");
                    await pairingFinished.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                    Check();
                    Capture("sync");
                    sync.Start();
                    await reviewPresented.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                    Assert.False(sync.NeedsPassword);
                    Assert.True(sync.HasReview);
                    Assert.False(sync.CanApply);
                    Check();
                    var panel = Assert.Single(view.GetVisualDescendants().OfType<SyncPanel>());
                    var apply = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button =>
                        button.IsEffectivelyVisible && button.Content is TextBlock text && text.Text == sync.ApplyText);
                    var applyBottom = apply.TranslatePoint(default, window)!.Value.Y + apply.Bounds.Height;
                    Assert.InRange(applyBottom, 1, window.ClientSize.Height);
                    Assert.False(apply.IsEnabled);
                    Capture("sync-review");
                    var scroll = panel.FindControl<ScrollViewer>("SyncBodyScroll")!;
                    var pinnedPosition = apply.TranslatePoint(default, window);
                    scroll.ScrollToEnd();
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    Assert.True(scroll.Offset.Y > 0);
                    Assert.Equal(pinnedPosition, apply.TranslatePoint(default, window));
                    scroll.ScrollToHome();
                    sync.Conflicts[0].UseDesktop = true;
                    Assert.True(sync.CanApply);
                    Assert.True(apply.IsEnabled);
                    var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    sync.PropertyChanged += (_, _) =>
                    {
                        if (!sync.IsBusy) cancelled.TrySetResult();
                    };
                    sync.Stop();
                    await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                    Assert.Empty(sync.Conflicts);
                    Assert.Empty(sync.Changes);
                    device.Setup(service => service.RunAsync(null, null, sync, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(SyncStatus.NoChanges);
                    sync.Start();
                    Check();
                    Assert.True(sync.IsUpToDate);
                    Assert.True(panel.FindControl<Border>("SyncCompletionCard")!.IsEffectivelyVisible);
                    Capture("sync-completed");
                }
                if (model.IsSecuritySettingsVisible)
                {
                    var fields = Assert.Single(view.GetVisualDescendants().OfType<VerticalReveal>(),
                        reveal => reveal.Name == "MasterPasswordFieldsReveal");
                    fields.Transitions = null;
                    model.BeginMasterPasswordChangeCommand.Execute(null);
                    Check();
                    Assert.Equal(1, fields.RevealProgress);
                    var inputs = fields.GetVisualDescendants().OfType<RevealableSecretInput>().ToArray();
                    Assert.Equal(new[] { model.CurrentPasswordText, model.NewPasswordText, model.ConfirmPasswordText },
                        inputs.Select(input => input.AccessibleName));
                    Assert.Equal(model.NewPasswordPlaceholderText, inputs[1].PlaceholderText);
                    Assert.Equal(model.RepeatPasswordPlaceholderText, inputs[2].PlaceholderText);
                    SecretInputLayoutAssertions.PlaceholderFits(inputs[1]);
                    SecretInputLayoutAssertions.PlaceholderFits(inputs[2]);
                    Capture("password-change");
                    model.CancelMasterPasswordChangeCommand.Execute(null);
                }
                model.ShowSettingsCategoriesCommand.Execute(null);
                Assert.True(model.IsSettingsCategoryListVisible);
            }

            void Check()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var heading = model.IsSyncSettingsVisible
                    ? Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), text => text.Name == "SyncSettingsHeading")
                    : view.FindControl<TextBlock>("SettingsCategoryHeading")!;
                Assert.Equal(model.SettingsCategoryTitle, heading.Text);
                var typeface = new Typeface(heading.FontFamily, heading.FontStyle, heading.FontWeight, heading.FontStretch);
                using var singleLine = new TextLayout(heading.Text, typeface, heading.FontSize, heading.Foreground);
                if (singleLine.Width > heading.Bounds.Width + 1)
                    Assert.True(heading.TextLayout.TextLines.Count > 1, $"{culture}: '{heading.Text}' must wrap at {width} DIP.");
                Assert.True(heading.TextLayout.Height <= heading.Bounds.Height + 1);
                Assert.True(heading.TextLayout.Width <= heading.Bounds.Width + 1);
                LocalizedButtonAssertions.Check(view, culture);
            }

            void Capture(string page)
            {
                if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is not { Length: > 0 } directory)
                    return;
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                var theme = dark ? "dark" : "light";
                frame.Save(Path.Combine(directory, $"mobile-settings-{page}-{width}-{culture}-{theme}.png"),
                    new PngBitmapEncoderOptions());
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(320, 480, "en", false)]
    [InlineData(360, 640, "de", false)]
    [InlineData(390, 740, "fr", true)]
    [InlineData(412, 700, "zh-Hans", false)]
    [InlineData(430, 740, "es", true)]
    public async Task MobileAppearance_AccountLayoutPreviewsAreSelectable(int width, int height, string culture, bool dark)
    {
        var layout = new Mock<IMobileAccountLayoutPreference>();
        layout.Setup(preference => preference.ReadExpandedAsync()).ReturnsAsync(true);
        layout.Setup(preference => preference.SaveExpandedAsync(It.IsAny<bool>())).ReturnsAsync(true);
        var context = CreateContext(culture: culture, accountLayoutPreference: layout.Object);
        context.Settings.Setup(settings => settings.SaveAsync()).ReturnsAsync(Result.Ok());
        var model = context.Model;
        await model.InitializeAsync();
        await model.ShowSettingsAsync();
        model.ShowAppearanceSettingsCommand.Execute(null);
        var view = CreateView(model);
        var window = new Window
        {
            Width = width, Height = height, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            Arrange();
            var choices = view.GetVisualDescendants().OfType<RadioButton>()
                .Where(button => button.GroupName == "AppearanceAccountLayout").ToArray();
            Assert.Equal(2, choices.Length);
            var expanded = choices[0];
            var compact = choices[1];
            Assert.True(expanded.IsChecked);
            Assert.False(compact.IsChecked);
            var surface = compact.Background;
            Assert.NotNull(surface);
            Assert.Equal(surface, expanded.Background);
            var accent = expanded.BorderBrush;
            var outline = compact.BorderBrush;
            Assert.NotEqual(accent, outline);
            var expandedCard = CheckCard(expanded, model.ExpandedAccountLayoutText, model.ExpandedAccountLayoutHelpText, true);
            var compactCard = CheckCard(compact, model.CompactAccountLayoutText, model.CompactAccountLayoutHelpText, false);
            var scroll = view.FindControl<ScrollViewer>("MainScrollViewer")!;
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1);
            compact.BringIntoView();
            Arrange();
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(directory, $"mobile-layout-{width}-{culture}.png"), new PngBitmapEncoderOptions());
            }
            Tap(compactCard);
            Assert.True(model.UseCompactAccountLayout);
            Assert.True(compact.IsChecked);
            Assert.False(expanded.IsChecked);
            Assert.Equal(outline, expanded.BorderBrush);
            Assert.Equal(accent, compact.BorderBrush);
            Assert.Equal(surface, expanded.Background);
            Assert.Equal(surface, compact.Background);
            Tap(expandedCard);
            Assert.True(model.UseExpandedAccountLayout);
            Assert.True(expanded.IsChecked);
            Assert.False(compact.IsChecked);
            layout.Verify(preference => preference.SaveExpandedAsync(false), Times.Once);
            layout.Verify(preference => preference.SaveExpandedAsync(true), Times.Once);
            model.ShowNextToken = false;
            Arrange();
            Assert.All(choices, choice => Assert.DoesNotContain(choice.GetVisualDescendants().OfType<StackPanel>(),
                panel => panel.Classes.Contains("preview-next") && panel.IsEffectivelyVisible));

            Border CheckCard(RadioButton choice, string title, string help, bool isExpanded)
            {
                Assert.Equal(title, AutomationProperties.GetName(choice));
                var text = choice.GetVisualDescendants().OfType<TextBlock>().Where(item => item.IsEffectivelyVisible).ToArray();
                Assert.Contains(text, item => item.Text == title);
                Assert.Contains(text, item => item.Text == help);
                Assert.Equal(isExpanded, text.Any(item => item.Text == model.NextAccountTokenText));
                var card = Assert.Single(choice.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("account-row-container"));
                var logo = Assert.Single(card.GetVisualDescendants().OfType<Image>());
                Assert.NotNull(logo.Source);
                Assert.True(logo.IsEffectivelyVisible);
                var code = Assert.Single(text, item => item.Classes.Contains("preview-token"));
                Assert.True(code.TextLayout.Width <= code.Bounds.Width + 1);
                var issuer = Assert.Single(text, item => item.Text == model.AppTitle);
                Assert.All(issuer.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
                Assert.Equal(isExpanded, code.TranslatePoint(default, card)!.Value.Y >= issuer.TranslatePoint(default, card)!.Value.Y + issuer.Bounds.Height);
                Assert.True(card.TranslatePoint(default, window)!.Value.X + card.Bounds.Width <= width);
                return card;
            }

            void Tap(Border card)
            {
                card.BringIntoView();
                Arrange();
                var point = card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height / 2), window)!.Value;
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                Assert.All(choices, choice => Assert.Equal(surface, choice.Background));
                window.MouseUp(point, MouseButton.Left);
                Arrange();
            }

            void Arrange()
            {
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, false, true)]
    [InlineData(430, true, false)]
    public async Task MobileLanguagePicker_ClosesBeforeSavingFromSettings(int width, bool dark, bool saveSucceeds)
    {
        var context = CreateContext(culture: "en");
        var saved = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Settings.Setup(settings => settings.SaveAsync()).Returns(saved.Task);
        await context.Model.InitializeAsync();
        await context.Model.ShowSettingsAsync();
        context.Model.ShowAppearanceSettingsCommand.Execute(null);
        context.Model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MobileShellViewModel.SelectedLanguage) && saved.Task.IsCompleted)
                finished.TrySetResult();
        };
        var view = CreateView(context.Model);
        var window = new Window
        {
            Width = width, Height = 640, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var picker = Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(),
                control => ReferenceEquals(control.ItemsSource, context.Model.Languages));
            TapLanguageControl(picker);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(picker.IsDropDownOpen);
            var popup = Assert.Single(picker.GetVisualDescendants().OfType<Popup>());
            var option = Assert.Single(popup.Child!.GetVisualDescendants().OfType<ComboBoxItem>(),
                item => item.Content is MobileLanguageOption { CultureName: "fr" });
            TapLanguageControl(Assert.Single(option.GetVisualDescendants().OfType<LanguageFlagImage>()));

            Assert.False(picker.IsDropDownOpen);
            context.Settings.Verify(settings => settings.SaveAsync(), Times.Never);
            Dispatcher.UIThread.RunJobs();
            context.Settings.Verify(settings => settings.SaveAsync(), Times.Once);
            Assert.Equal("Appearance", context.Model.SettingsCategoryTitle);
            Assert.False(context.Model.IsBusy);
            Assert.True(context.Model.ShowSettingsCategoriesCommand.CanExecute(null));

            saved.SetResult(saveSucceeds ? Result.Ok() : Result.Fail("Synthetic preference write failure"));
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

            Assert.Equal(saveSucceeds ? "fr" : "en", context.Preferences.CultureName);
            Assert.Equal(saveSucceeds ? "Apparence" : "Appearance", context.Model.SettingsCategoryTitle);
            Assert.Equal(context.Model.SelectedLanguage, picker.SelectedItem);
            Assert.False(picker.IsDropDownOpen);
        }
        finally
        {
            saved.TrySetResult(Result.Ok());
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(360)]
    [InlineData(430)]
    public async Task MobileLanguagePicker_ShowsSimplifiedChineseFlagAndAccessibleName(int width)
    {
        var context = CreateContext(culture: "zh-Hans");
        await context.Model.InitializeAsync();
        await context.Model.ShowSettingsAsync();
        context.Model.ShowAppearanceSettingsCommand.Execute(null);
        var view = CreateView(context.Model);
        var window = new Window { Width = width, Height = 640, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var flag = Assert.Single(view.GetVisualDescendants().OfType<LanguageFlagImage>(),
                image => image.IsEffectivelyVisible && image.CultureName == "zh-Hans");
            Assert.NotNull(flag.Source);
            Assert.Equal("简体中文", AutomationProperties.GetName(flag));
            Assert.Equal("简体中文", ToolTip.GetTip(flag));
            var position = flag.TranslatePoint(default, window)!.Value;
            Assert.InRange(position.X, 0, width - flag.Bounds.Width + 1);
            Assert.True(flag.Bounds.Height > 0);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, "de")]
    [InlineData(430, "es")]
    public async Task MobileSecuritySwitch_WrapsLabelAndKeepsTwoWaySettingsBinding(int width, string culture)
    {
        var context = CreateContext(culture: culture);
        context.Settings.Setup(service => service.SaveAsync()).ReturnsAsync(Result.Ok());
        await context.Model.InitializeAsync();
        await context.Model.ShowSettingsAsync();
        context.Model.ShowSecuritySettingsCommand.Execute(null);
        var view = CreateView(context.Model);
        var window = new Window { Width = width, Height = 640, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var toggle = Assert.Single(view.GetVisualDescendants().OfType<ToggleSwitch>(),
                control => AutomationProperties.GetName(control) == context.Model.AllowScreenshotsText);
            Assert.True(toggle.Bounds.Width >= 44 && toggle.Bounds.Height >= 44);
            toggle.IsChecked = false;
            Assert.False(context.Model.AllowScreenshots);
            context.Model.AllowScreenshots = true;
            Assert.True(toggle.IsChecked);
            var label = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(),
                control => control.Text == context.Model.AllowScreenshotsText);
            Assert.All(label.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
            var position = label.TranslatePoint(default, window)!.Value;
            Assert.True(position.X >= 0 && position.X + label.Bounds.Width <= width + 1);
            Assert.DoesNotContain(view.GetVisualDescendants(), control => control is CheckBox);
        }
        finally { window.Close(); }
    }
}
