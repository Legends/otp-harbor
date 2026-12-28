using System.Diagnostics;
using TOTP.Core.Platform;
using TOTP.Infrastructure.Services;
using TOTP.Platform.Linux;

namespace TOTP.Tests.Unix.Infrastructure;

public sealed class SingleInstanceTransportTests
{
    [Fact]
    public async Task NamedPipe_RoundTripsActivationWithinCurrentUser()
    {
        var pipeName = $"totp-test-{Guid.NewGuid():N}";
        var received = new TaskCompletionSource<ApplicationActivationRequest>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var listener = new NamedPipeActivationListener(pipeName);
        listener.Start(request => received.TrySetResult(request));

        Assert.True(new NamedPipeActivationDispatcher(pipeName)
            .TryDispatch(ApplicationActivationRequest.ActivateMainWindow()));
        var request = await received.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        Assert.Equal(ApplicationActivationKind.ActivateMainWindow, request.Kind);
    }

    [Fact]
    public async Task NamedMutex_BlocksAnotherThread()
    {
        var name = $"totp-test-{Guid.NewGuid():N}";
        var acquired = new TaskCompletionSource<InstanceLockAcquireResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var primaryTask = Task.Run(
            () =>
            {
                using var primary = new NamedMutexInstanceLock(name);
                acquired.SetResult(primary.Acquire());
                release.Task.GetAwaiter().GetResult();
            },
            TestContext.Current.CancellationToken);
        Assert.NotEqual(
            InstanceLockAcquireResult.AlreadyRunning,
            await acquired.Task.WaitAsync(
                TimeSpan.FromSeconds(2),
                TestContext.Current.CancellationToken));

        try
        {
            using var secondaryLock = new NamedMutexInstanceLock(name);
            Assert.Equal(InstanceLockAcquireResult.AlreadyRunning, secondaryLock.Acquire());
        }
        finally
        {
            release.TrySetResult();
            await primaryTask.WaitAsync(
                TimeSpan.FromSeconds(2),
                TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task LinuxSharedDirectory_RedirectsAnotherLaunchAndAllowsRestart()
    {
        if (!OperatingSystem.IsLinux()) return;

        var directory = Directory.CreateTempSubdirectory("otp-instance-");
        var pipePath = Path.Combine(directory.FullName, "activation");
        var request = ApplicationActivationRequest.ActivateMainWindow();
        try
        {
            using (var primary = CreateCoordinator())
            {
                Assert.Equal(SingleInstanceOutcome.Primary, primary.Start(request));

                var startInfo = new ProcessStartInfo("setsid")
                {
                    ArgumentList = { "--wait", "flock", "--nonblock", directory.FullName, "true" }
                };
                using var separateSession = Process.Start(startInfo)!;
                await separateSession.WaitForExitAsync(TestContext.Current.CancellationToken)
                    .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                Assert.Equal(1, separateSession.ExitCode);

                using (var earlyLaunch = CreateCoordinator())
                    Assert.Equal(SingleInstanceOutcome.ActivationFailed, earlyLaunch.Start(request));

                var received = new TaskCompletionSource<ApplicationActivationRequest>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                using (var listener = new NamedPipeActivationListener(pipePath))
                {
                    listener.Start(activation => received.TrySetResult(activation));
                    using var secondary = CreateCoordinator();
                    Assert.Equal(SingleInstanceOutcome.ActivationRedirected, secondary.Start(request));
                    Assert.Equal(request, await received.Task.WaitAsync(
                        TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));
                }

                Assert.False(Path.Exists(pipePath));
            }

            using var restarted = CreateCoordinator();
            Assert.Equal(SingleInstanceOutcome.Primary, restarted.Start(request));
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        SingleInstanceCoordinator CreateCoordinator() =>
            new(new LinuxDirectoryInstanceLock(directory.FullName), new NamedPipeActivationDispatcher(pipePath));
    }
}
