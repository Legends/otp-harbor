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
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Sync;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class DeviceSyncPanelTests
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
            _ => Task.FromResult<string?>("synthetic-offer"));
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
        Assert.Equal(TOTP.Localization.CommonStringKeys.SyncPocSyncNow, sync.StartText);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Receiver_OpensReviewWithoutStartingSyncFromThePanel(bool apply)
    {
        var service = new Mock<IDeviceSync>();
        var receiverReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peerRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reviewShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sync = new SyncPanelViewModel(service.Object, key => key, new QrCodeService());
        var opened = false;
        sync.OpenIncomingReviewAsync = () => Task.FromResult(opened = true);
        service.Setup(value => value.ReceiveAsync(sync, It.IsAny<CancellationToken>()))
            .Returns(async (ISyncInteraction interaction, CancellationToken token) =>
            {
                receiverReady.TrySetResult();
                await peerRequested.Task.WaitAsync(token);
                var result = await interaction.ReviewAsync(
                    new([new(SyncSide.Desktop, SyncChangeKind.Added, "Example", false)], []), token);
                Assert.NotNull(result);
                return SyncStatus.Complete;
            });
        sync.PropertyChanged += (_, _) =>
        {
            if (sync.HasReview) reviewShown.TrySetResult();
            else if (reviewShown.Task.IsCompleted && !sync.IsBusy) finished.TrySetResult();
        };
        var token = TestContext.Current.CancellationToken;
        sync.SetReceptionEnabled(true);
        try
        {
            await receiverReady.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.False(sync.IsBusy);
            Assert.False(opened);
            peerRequested.SetResult();
            await reviewShown.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.True(opened);
            Assert.True(sync.CanApply);
            Assert.False(sync.NeedsPassword);
            if (apply) sync.Apply();
            else sync.SetReceptionEnabled(false);
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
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
        service.Setup(value => value.GetStatusAsync()).ReturnsAsync(SyncStatus.Paired);
        const string preferredAddress = "192.168.1.1";
        const string alternateAddress = "172.20.0.1";
        service.Setup(value => value.GetDesktopAddressesAsync()).ReturnsAsync([preferredAddress, alternateAddress]);
        var sync = new SyncPanelViewModel(service.Object, localization.GetString, new QrCodeService());
        var token = TestContext.Current.CancellationToken;
        var account = new Account(Guid.NewGuid(), "Example", "AAAA", "test@example.invalid");
        var second = new Account(Guid.NewGuid(), "Test", "BBBB", "mobile@example.invalid");
        var reviewed = new TaskCompletionSource<IReadOnlyDictionary<SyncKey, SyncSide>?>();
        service.Setup(value => value.RunAsync(preferredAddress, null, sync, It.IsAny<CancellationToken>()))
            .Returns(async (string? _, string? _, ISyncInteraction interaction, CancellationToken ct) =>
            {
                interaction.ShowStatus(SyncStatus.Waiting, "192.168.1.1:1234");
                Capture("waiting");
                interaction.ShowStatus(SyncStatus.Reviewing);
                var choices = await interaction.ReviewAsync(
                    new([new(SyncSide.Desktop, SyncChangeKind.Added, "Example", false)],
                        [new(new(account.ID), account, null), new(new(second.ID), second, second.WithFavorite(true))]), ct);
                reviewed.SetResult(choices);
                return SyncStatus.Complete;
            });
        try
        {
            window.FindControl<Border>("SettingsImportProgressOverlay")!.IsVisible = false;
            window.Show();
            window.FindControl<TabControl>("SettingsCategories")!.SelectedIndex = 7;
            window.UpdateLayout();
            var panel = window.GetVisualDescendants().OfType<SyncPanel>().Single();
            panel.DataContext = sync;
            await sync.ActivateAsync();
            Capture("idle");
            Assert.Equal(preferredAddress, sync.Address);
            var addressOptions = panel.FindControl<Expander>("SyncAddressOptions")!;
            Assert.True(addressOptions.IsVisible);
            Assert.False(addressOptions.IsExpanded);
            addressOptions.IsExpanded = true;
            Capture("address-options");
            var picker = Assert.Single(addressOptions.GetVisualDescendants().OfType<ComboBox>());
            Assert.Equal(preferredAddress, picker.SelectedItem);
            picker.SelectedItem = alternateAddress;
            Assert.Equal(alternateAddress, sync.Address);
            picker.SelectedItem = preferredAddress;
            addressOptions.IsExpanded = false;
            var start = panel.GetVisualDescendants().OfType<Button>().Single(button =>
                button.IsVisible && button.Content is TextBlock text && text.Text == sync.StartText);
            Assert.NotNull(start.Command);
            start.Command.Execute(null);
            Assert.True(sync.HasReview);
            Capture("review");
            Assert.False(sync.CanApply);
            Assert.Equal(4, panel.GetVisualDescendants().OfType<RadioButton>().Count());
            Assert.DoesNotContain(panel.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == account.Secret);
            sync.Conflicts[0].UseDesktop = true;
            Assert.False(sync.CanApply);
            sync.Conflicts[1].UseAndroid = true;
            Assert.True(sync.CanApply);
            sync.Apply();
            var choices = await reviewed.Task.WaitAsync(token);
            Assert.Equal(SyncSide.Desktop, choices![new(account.ID)]);
            Assert.Equal(SyncSide.Android, choices[new(second.ID)]);
            Assert.Empty(sync.Conflicts);
            sync.Stop();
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
