using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Sync;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class MainWindowSmokeTests
{
    [AvaloniaTheory]
    [InlineData(SyncStatus.ReviewRequired)]
    [InlineData(SyncStatus.CleanupPending)]
    [InlineData(SyncStatus.HistoryFull)]
    public async Task SuspendedPair_AllowsRecoveryAndRevocationButBlocksTransfer(SyncStatus state)
    {
        var device = new Mock<IDeviceSync>();
        device.Setup(value => value.GetStatusAsync()).ReturnsAsync(state);
        device.SetupGet(value => value.RecoveryFile).Returns("pre-sync-recovery.otphbackup");
        var sync = new SyncPanelViewModel(device.Object, key => key, new QrCodeService());
        string? path = null;
        sync.RecoveryRequested += (_, value) => path = value;
        await sync.ActivateAsync();
        Assert.False(sync.CanStart);
        Assert.True(sync.CanForget);
        Assert.True(sync.CanReviewBackup);
        sync.ReviewBackup();
        Assert.Equal(device.Object.RecoveryFile, path);
        sync.AskForget();
        Assert.False(sync.CanReviewBackup);
        sync.Stop();
        Assert.True(sync.CanForget);
    }

    [AvaloniaFact]
    public async Task Pairing_ApprovalClearsCodeAndVerificationMessage()
    {
        var device = new Mock<IDeviceSync>();
        device.Setup(value => value.GetStatusAsync()).ReturnsAsync(SyncStatus.Unpaired);
        var sync = new SyncPanelViewModel(device.Object, key => key, new QrCodeService(),
            _ => Task.FromResult<(string?, bool)>(("synthetic-offer", false)));
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        device.Setup(value => value.RunAsync(null, "synthetic-offer", sync, It.IsAny<CancellationToken>()))
            .Returns(async (string? _, string? _, ISyncInteraction interaction, CancellationToken token) =>
            {
                Assert.True(await interaction.ConfirmCodeAsync("ABC123", token));
                return SyncStatus.Paired;
            });
        sync.PropertyChanged += (_, _) =>
        {
            if (!sync.IsBusy && sync.CanForget) completed.TrySetResult();
        };
        await sync.ActivateAsync();
        sync.Start();
        Assert.True(sync.HasCode);
        Assert.True(sync.IsBusy);
        sync.Approve();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Null(sync.Feedback);
        Assert.Null(sync.Code);
        Assert.True(sync.ShowManual);
        Assert.True(sync.CanForget);
        Assert.True(sync.PairingCompleted);
        Assert.Equal(TOTP.Localization.CommonStringKeys.SyncPocSyncNow, sync.StartText);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pairing_ScanCancellationReturnsToGuideWithoutAnError(bool cancelled)
    {
        var device = new Mock<IDeviceSync>();
        device.Setup(value => value.GetStatusAsync()).ReturnsAsync(SyncStatus.Unpaired);
        var sync = new SyncPanelViewModel(device.Object, key => key, new QrCodeService(),
            _ => Task.FromResult<(string?, bool)>((null, cancelled)));
        await sync.ActivateAsync();
        sync.Start();
        Assert.True(sync.IsPairingEntry);
        Assert.Equal(cancelled ? null : TOTP.Localization.CommonStringKeys.SyncScanFailed, sync.Feedback);
        device.Verify(value => value.RunAsync(It.IsAny<string?>(), It.IsAny<string?>(), sync,
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [AvaloniaTheory]
    [InlineData(SyncStatus.Complete, TOTP.Localization.CommonStringKeys.SyncComplete)]
    [InlineData(SyncStatus.Cancelled, TOTP.Localization.CommonStringKeys.SyncCancelled)]
    [InlineData(SyncStatus.Interrupted, TOTP.Localization.CommonStringKeys.SyncInterrupted)]
    public async Task Receiver_ShowsProgressWithoutReviewAndCanStop(SyncStatus outcome, string outcomeKey)
    {
        var service = new Mock<IDeviceSync>();
        var receiverReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peerRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var progressShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peerApproved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sync = new SyncPanelViewModel(service.Object, key => key, new QrCodeService());
        var opened = false;
        sync.OpenIncomingSyncAsync = () => Task.FromResult(opened = true);
        service.Setup(value => value.ReceiveAsync(sync, It.IsAny<CancellationToken>()))
            .Returns(async (ISyncInteraction interaction, CancellationToken token) =>
            {
                if (!receiverReady.TrySetResult())
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return SyncStatus.Cancelled;
                }
                await peerRequested.Task.WaitAsync(token);
                Assert.True(await interaction.BeginIncomingAsync(token));
                interaction.ReportProgress(SyncProgress.ReviewingChanges);
                interaction.ShowStatus(SyncStatus.WaitingForInitiator);
                progressShown.SetResult();
                try { await peerApproved.Task.WaitAsync(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return outcome; }
                return SyncStatus.Complete;
            });
        sync.PropertyChanged += (_, _) =>
        {
            if (progressShown.Task.IsCompleted && !sync.IsBusy) finished.TrySetResult();
        };
        var token = TestContext.Current.CancellationToken;
        sync.SetReceptionEnabled(true);
        try
        {
            await receiverReady.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.False(sync.IsBusy);
            Assert.False(opened);
            peerRequested.SetResult();
            await progressShown.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.True(opened);
            Assert.True(sync.IsBusy);
            Assert.False(sync.CanApply);
            Assert.False(sync.HasReview);
            Assert.Equal(TOTP.Localization.CommonStringKeys.SyncWaitingForInitiator, sync.Feedback);
            Assert.False(sync.NeedsPassword);
            var complete = outcome == SyncStatus.Complete;
            if (complete) peerApproved.SetResult();
            else sync.Stop();
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(outcomeKey, sync.Feedback);
            Assert.Equal(complete, sync.HasProgress);
            if (complete) Assert.Equal(TOTP.Localization.CommonStringKeys.SyncStageComplete, sync.StageTitle);
            Assert.Empty(sync.Changes);
            service.Verify(value => value.RunAsync(It.IsAny<string?>(), It.IsAny<string?>(), sync,
                It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            sync.SetReceptionEnabled(false);
        }
    }

    [AvaloniaTheory]
    [InlineData(520, 480, "de", true)]
    [InlineData(900, 720, "en", false)]
    [InlineData(900, 720, "fr", true)]
    [InlineData(520, 480, "zh-Hans", false)]
    public async Task DesktopSync_RequiresEveryChoiceAndClearsReviewOnCancel(int width, int height, string culture, bool dark)
    {
        var window = new SettingsWindow { Width = width, Height = height,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture(culture);
        var service = new Mock<IDeviceSync>();
        service.SetupGet(value => value.IsDesktop).Returns(true);
        var status = SyncStatus.Unpaired;
        service.Setup(value => value.GetStatusAsync()).ReturnsAsync(() => status);
        var passwordPrompt = new TaskCompletionSource<SyncPasswordPrompt>(TaskCreationOptions.RunContinuationsAsynchronously);
        var passwordAnswer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sync = new SyncPanelViewModel(service.Object, localization.GetString, new QrCodeService(),
            promptForPassword: (request, ct) =>
            {
                passwordPrompt.SetResult(request);
                return passwordAnswer.Task.WaitAsync(ct);
            });
        var dialogs = new LayoutDialogs();
        var preferences = new TestSettingsService();
        using var accounts = new AccountListViewModel(Mock.Of<IAccountManager>(), Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(), Mock.Of<IAccountQrCodeService>(),
            Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(accounts, localization, dialogs, preferences, sync: sync);
        var token = TestContext.Current.CancellationToken;
        var account = new Account(Guid.NewGuid(), "Example", "AAAA", "test@example.invalid");
        var second = new Account(Guid.NewGuid(), "Test", "BBBB", "mobile@example.invalid");
        var reviewed = new TaskCompletionSource<IReadOnlyDictionary<SyncKey, SyncSide>?>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        (double Top, double Bottom, double ViewportHeight)? qrBounds = null;
        sync.PropertyChanged += (_, _) =>
        {
            if (reviewed.Task.IsCompleted && !sync.IsBusy) completed.TrySetResult();
            if (sync.PairingCompleted) paired.TrySetResult();
        };
        service.Setup(value => value.RunAsync(null, null, sync, It.IsAny<CancellationToken>()))
            .Returns(async (string? _, string? _, ISyncInteraction interaction, CancellationToken ct) =>
            {
                if (status == SyncStatus.Unpaired)
                {
                    interaction.ShowStatus(SyncStatus.Waiting, "synthetic pairing offer");
                    Capture("pairing-qr");
                    var syncPanel = window.GetVisualDescendants().OfType<SyncPanel>().Single();
                    var qrSurface = syncPanel.FindControl<Border>("SyncOfferQrSurface")!;
                    var body = syncPanel.FindControl<ScrollViewer>("SyncBodyScroll")!;
                    var qrTop = qrSurface.TranslatePoint(default, body)!.Value.Y;
                    qrBounds = (qrTop, qrTop + qrSurface.Bounds.Height, body.Viewport.Height);
                    await interaction.ConfirmCodeAsync("ABC123", ct);
                    await interaction.RequestPasswordAsync(true, ct);
                    status = SyncStatus.Paired;
                    return SyncStatus.Paired;
                }
                interaction.ReportProgress(SyncProgress.WaitingForPeer);
                interaction.ShowStatus(SyncStatus.Waiting, "192.168.1.1:1234");
                Capture("waiting");
                interaction.ReportProgress(SyncProgress.ExchangingAccounts);
                interaction.ShowStatus(SyncStatus.Reviewing);
                interaction.ReportProgress(SyncProgress.ReviewingChanges);
                var changes = Enumerable.Range(1, 44)
                    .Select(id => new SyncChange(SyncSide.Desktop, SyncChangeKind.Added, $"Example {id}", false))
                    .ToArray();
                var choices = await interaction.ReviewAsync(
                    new(changes,
                        [new(new(account.ID), account, null), new(new(second.ID), second, second.WithFavorite(true))]), ct);
                reviewed.SetResult(choices);
                return SyncStatus.Complete;
            });
        try
        {
            window.FindControl<Border>("SettingsImportProgressOverlay")!.IsVisible = false;
            using var unsupported = CreateStoreShell(accounts, localization, dialogs, preferences);
            window.DataContext = unsupported;
            window.Show();
            window.FindControl<TabControl>("SettingsCategories")!.SelectedIndex = 7;
            window.UpdateLayout();
            var panel = window.GetVisualDescendants().OfType<SyncPanel>().Single();
            Assert.False(panel.IsEffectivelyVisible);
            var warning = window.FindControl<TextBlock>("SyncAvailabilityMessage")!;
            Assert.True(warning.IsEffectivelyVisible);
            window.DataContext = shell;
            window.FindControl<TabControl>("SettingsCategories")!.SelectedIndex = 7;
            window.UpdateLayout();
            Assert.Same(sync, panel.DataContext);
            Assert.True(panel.IsEffectivelyVisible);
            Assert.False(warning.IsEffectivelyVisible);
            await sync.ActivateAsync();
            Capture("pairing");
            Assert.True(sync.IsPairingEntry);
            var diagram = panel.FindControl<Border>("SyncPairDiagram")!;
            var intro = panel.FindControl<StackPanel>("SyncPairCopy")!;
            Assert.False(diagram.Bounds.Intersects(intro.Bounds));
            var pair = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button =>
                button.IsEffectivelyVisible && (button.Classes.Contains("sync-pair-wide") || button.Classes.Contains("sync-pair-docked")));
            panel.FindControl<ScrollViewer>("SyncBodyScroll")!.ScrollToEnd();
            pair.Command!.Execute(null);
            Assert.NotNull(qrBounds);
            var (qrTop, qrBottom, viewportHeight) = qrBounds.Value;
            Assert.InRange(qrTop, 0, viewportHeight);
            Assert.InRange(qrBottom, qrTop + 1, viewportHeight);
            Capture("pairing-verify");
            Assert.False(sync.HasQr);
            Assert.Equal(new[] { "A", "B", "C", "1", "2", "3" }, sync.CodeCharacters);
            Assert.Equal(localization.GetString(TOTP.Localization.CommonStringKeys.SyncStepVerify),
                Assert.Single(sync.Timeline, step => step.Current).Label);
            var code = panel.FindControl<ItemsControl>("SyncCodeCells")!;
            Assert.True(code.IsEffectivelyVisible);
            Assert.Equal(6, code.ItemCount);
            var bodyViewport = panel.FindControl<ScrollViewer>("SyncBodyScroll")!;
            var codeTop = code.TranslatePoint(default, bodyViewport)!.Value.Y;
            Assert.InRange(codeTop, 0, bodyViewport.Viewport.Height);
            Assert.InRange(codeTop + code.Bounds.Height, codeTop + 1, bodyViewport.Viewport.Height);
            sync.Approve();
            var prompt = await passwordPrompt.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Capture("pairing-recovery");
            Assert.Equal(sync.PasswordTitle, prompt.Title);
            Assert.Equal(localization.GetString(TOTP.Localization.CommonStringKeys.SyncStepRecovery),
                Assert.Single(sync.Timeline, step => step.Current).Label);
            Assert.DoesNotContain(panel.GetVisualDescendants().OfType<RevealableSecretInput>(), field => field.IsEffectivelyVisible);
            passwordAnswer.SetResult("synthetic recovery password");
            await paired.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Capture("idle");
            Assert.Empty(panel.GetVisualDescendants().OfType<ComboBox>());
            Assert.Null(sync.Address);
            var start = panel.GetVisualDescendants().OfType<Button>().Single(button =>
                button.IsEffectivelyVisible && button.Content is SymbolIconLabel label && label.Text == sync.StartText);
            Assert.NotNull(start.Command);
            start.Command.Execute(null);
            Assert.True(sync.HasReview);
            Capture("review");
            Assert.Equal(localization.GetString(TOTP.Localization.CommonStringKeys.SyncStageReview), sync.StageTitle);
            Assert.False(sync.CanApply);
            var apply = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button =>
                button.IsEffectivelyVisible && button.Content is TextBlock text && text.Text == sync.ApplyText);
            Assert.False(apply.IsEnabled);
            var firstChoice = panel.GetVisualDescendants().OfType<RadioButton>().First();
            var firstChange = panel.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Text == sync.ChangeLabels[0]);
            Assert.InRange(apply.TranslatePoint(default, window)!.Value.Y + apply.Bounds.Height, 1, window.ClientSize.Height);
            Assert.True(firstChoice.IsEffectivelyVisible);
            Assert.True(firstChange.IsEffectivelyVisible);
            Assert.Equal(new[] { 46, 44, 0, 0, 2 }, sync.ReviewMetrics.Select(metric => metric.Count));
            sync.FilterChanges(SyncReviewFilter.Conflicts);
            Assert.Empty(sync.ChangeLabels);
            Assert.True(sync.ShowConflicts);
            Assert.False(sync.ShowChanges);
            Assert.False(apply.IsEnabled);
            sync.FilterChanges(SyncReviewFilter.Added);
            Assert.Equal(44, sync.ChangeLabels.Count);
            Assert.False(sync.ShowConflicts);
            Assert.False(apply.IsEnabled);
            sync.FilterChanges(SyncReviewFilter.All);
            var scroll = panel.FindControl<ScrollViewer>("SyncBodyScroll")!;
            var pinnedPosition = apply.TranslatePoint(default, window);
            scroll.ScrollToEnd();
            Capture("review-scrolled");
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(pinnedPosition, apply.TranslatePoint(default, window));
            var search = panel.FindControl<TextBox>("SyncChangeSearch")!;
            search.Text = "Example 44";
            Dispatcher.UIThread.RunJobs();
            Assert.Single(sync.ChangeLabels);
            Assert.Contains("Example 44", sync.ChangeLabels[0], StringComparison.Ordinal);
            search.Text = "no matching synthetic record";
            Dispatcher.UIThread.RunJobs();
            Assert.True(sync.HasNoMatchingChanges);
            search.Text = string.Empty;
            scroll.ScrollToHome();
            Assert.Equal(4, panel.GetVisualDescendants().OfType<RadioButton>().Count());
            var highlights = panel.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("review-value") && border.Classes.Contains("changed")).ToArray();
            Assert.NotEmpty(highlights);
            Assert.All(highlights, border =>
            {
                Assert.Contains("neutral", border.Classes);
                Assert.Equal(highlights[0].Background, border.Background);
                Assert.Equal(((TextBlock)highlights[0].Child!).Foreground, ((TextBlock)border.Child!).Foreground);
            });
            Assert.DoesNotContain(panel.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == account.Secret);
            sync.Conflicts[0].UseDesktop = true;
            Assert.False(sync.CanApply);
            sync.Conflicts[1].UseAndroid = true;
            Assert.True(sync.CanApply);
            Assert.True(apply.IsEnabled);
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0);
            sync.Apply();
            var choices = await reviewed.Task.WaitAsync(token);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(SyncSide.Desktop, choices![new(account.ID)]);
            Assert.Equal(SyncSide.Android, choices[new(second.ID)]);
            Assert.Empty(sync.Conflicts);
            Assert.Equal(localization.GetString(TOTP.Localization.CommonStringKeys.SyncStageComplete), sync.StageTitle);
            Assert.True(sync.HasProgress);
            Capture("completed");
            Assert.Equal(sync.StageTitle, panel.FindControl<TextBlock>("SyncCompletionTitle")!.Text);
            var statusCard = panel.FindControl<Border>("SyncCompletionCard")!;
            Assert.True(statusCard.IsEffectivelyVisible);
            var statusBottom = statusCard.TranslatePoint(default, window)!.Value.Y + statusCard.Bounds.Height;
            Assert.InRange(statusBottom, 1, window.ClientSize.Height);
            Assert.Equal(0, scroll.Offset.Y);
            sync.Stop();
            Assert.False(sync.HasProgress);
            Assert.Null(sync.Endpoint);
            Assert.Null(sync.Code);
            Assert.Null(sync.QrImage);
        }
        finally { window.Close(); }

        void Capture(string state)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(directory, $"sync-{state}-{width}-{culture}.png"), new PngBitmapEncoderOptions());
        }
    }
}
