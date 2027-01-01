using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Sync;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(360, "de", true)]
    [InlineData(430, "es", false)]
    public async Task MobileDeviceSync_OpensReviewFromAccountsAndStopsInBackground(int width, string culture, bool dark)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
        var service = new Mock<IDeviceSync>();
        var sync = new SyncPanelViewModel(service.Object, catalog.Get, new QrCodeService());
        service.Setup(value => value.GetStatusAsync()).ReturnsAsync(SyncStatus.Paired);
        var incoming = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Setup(value => value.ReceiveAsync(sync, It.IsAny<CancellationToken>()))
            .Returns(async (ISyncInteraction interaction, CancellationToken token) =>
            {
                try
                {
                    await incoming.Task.WaitAsync(token);
                    interaction.ReportProgress(SyncProgress.ExchangingAccounts);
                    interaction.ReportProgress(SyncProgress.ReviewingChanges);
                    var changes = Enumerable.Range(1, 44)
                        .Select(id => new SyncChange(SyncSide.Android, SyncChangeKind.Added, $"Example {id}", false))
                        .ToArray();
                    await interaction.ReviewAsync(new(changes, []), token);
                    return SyncStatus.Complete;
                }
                finally
                {
                    stopped.TrySetResult();
                }
            });
        sync.PropertyChanged += (_, _) =>
        {
            if (sync.HasReview) shown.TrySetResult();
        };
        var context = CreateContext(culture: culture, sync: sync);
        var view = CreateView(context.Model);
        var window = new Window
        {
            Width = width, Height = 640, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        var token = TestContext.Current.CancellationToken;
        try
        {
            await context.Model.InitializeAsync();
            window.Show();
            Assert.True(context.Model.IsAccountListVisible);
            incoming.SetResult();
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(context.Model.IsSyncSettingsVisible);
            var panel = Assert.Single(view.GetVisualDescendants().OfType<SyncPanel>());
            var progress = panel.FindControl<ProgressBar>("SyncProgressBar")!;
            var percentage = panel.FindControl<TextBlock>("SyncProgressPercentage")!;
            Assert.True(progress.IsEffectivelyVisible);
            Assert.False(progress.IsIndeterminate);
            Assert.Equal(50d, progress.Value);
            Assert.Equal(sync.ProgressText, percentage.Text);
            var apply = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button =>
                button.IsEffectivelyVisible && button.Content is TextBlock text && text.Text == sync.ApplyText);
            Assert.True(apply.IsEnabled);
            Assert.True(apply.Bounds.Height >= 48);
            Assert.InRange(apply.Bounds.Width, 1, width);
            var stop = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button =>
                button.IsEffectivelyVisible && button.Content is TextBlock text && text.Text == sync.StopText);
            var firstChange = panel.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Text == sync.ChangeLabels[0]);
            var stopBottom = stop.TranslatePoint(default, window)!.Value.Y + stop.Bounds.Height;
            Assert.InRange(stopBottom, 1, window.ClientSize.Height);
            Assert.True(apply.TranslatePoint(default, window)!.Value.Y < stopBottom);
            Assert.True(stopBottom <= firstChange.TranslatePoint(default, window)!.Value.Y);
            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(directory, $"mobile-sync-incoming-{width}-{culture}.png"), new PngBitmapEncoderOptions());
            }

            context.Model.OnEnteredBackground(lockImmediately: false);
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Dispatcher.UIThread.RunJobs();
            Assert.False(sync.HasReview);
            Assert.False(sync.HasProgress);
        }
        finally
        {
            context.Model.Dispose();
            window.Close();
        }
    }
}
