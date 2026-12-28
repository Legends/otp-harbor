using System.Collections.Concurrent;
using System.Globalization;
using TOTP.Tests.Common;

namespace TOTP.Tests.Updater;

[Collection(NonParallelCollectionDefinition.NonParallel)]
public sealed class UpdateInstallerViewModelTests
{
    [Fact]
    public async Task RunInstallAsync_WhenInstallationFails_DoesNotExposeExceptionDetails()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        var directory = Directory.CreateTempSubdirectory("otp-harbor-updater-test-");
        const string sensitiveMarker = "sensitive-package-name.zip";

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var arguments = new TOTP.Updater.UpdateInstallArguments
            {
                PackagePath = Path.Combine(directory.FullName, sensitiveMarker),
                TargetDirectory = directory.FullName,
                ExecutablePath = Path.Combine(directory.FullName, "nonexistent-otp-harbor.exe"),
                ParentProcessId = 0,
                LogPath = Path.Combine(directory.FullName, "updater.log")
            };
            var viewModel = new TOTP.Updater.UpdateInstallerViewModel(
                new TOTP.Updater.UpdateInstallerService(arguments));

            var context = new DeferredInstallerProgressContext();
            var previousContext = SynchronizationContext.Current;
            Task install;
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                install = viewModel.RunInstallAsync();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }

            await install;
            Assert.True(context.ApplyPendingProgress() > 0);

            Assert.Equal(TOTP.Updater.UpdaterText.UpdateFailedDetail, viewModel.DetailText);
            Assert.DoesNotContain(sensitiveMarker, viewModel.DetailText, StringComparison.Ordinal);
            Assert.DoesNotContain(
                sensitiveMarker,
                await File.ReadAllTextAsync(arguments.LogPath, TestContext.Current.CancellationToken),
                StringComparison.Ordinal);
            Assert.True(viewModel.IsCloseEnabled);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
            directory.Delete(recursive: true);
        }
    }

    private sealed class DeferredInstallerProgressContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object State)> _pending = new();

        public override void Post(SendOrPostCallback callback, object? state)
        {
            if (state is TOTP.Updater.InstallerProgressState progress)
            {
                _pending.Enqueue((callback, progress));
            }
            else
            {
                base.Post(callback, state);
            }
        }

        public int ApplyPendingProgress()
        {
            var completed = 0;
            while (_pending.TryDequeue(out var item))
            {
                item.Callback(item.State);
                completed++;
            }

            return completed;
        }
    }
}
