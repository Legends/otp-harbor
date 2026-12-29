using TOTP.Core.Platform;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Infrastructure.Services;

public sealed class NamedMutexInstanceLockTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Acquire_BlocksAnotherThreadUsingCurrentOrLegacyLock(bool primaryIsLegacy, bool secondaryIsLegacy)
    {
        var name = $"totp-test-{Guid.NewGuid():N}";
        var legacyName = name + "-legacy";
        var acquired = new TaskCompletionSource<InstanceLockAcquireResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var primaryTask = Task.Run(
            () =>
            {
                using var primary = primaryIsLegacy
                    ? new NamedMutexInstanceLock(legacyName)
                    : new NamedMutexInstanceLock(name, legacyName);
                acquired.SetResult(primary.Acquire());
                release.Task.GetAwaiter().GetResult();
            },
            TestContext.Current.CancellationToken);
        Assert.Contains(
            await acquired.Task.WaitAsync(
                TimeSpan.FromSeconds(2),
                TestContext.Current.CancellationToken),
            new[] { InstanceLockAcquireResult.Acquired, InstanceLockAcquireResult.Recovered });

        try
        {
            using var secondary = secondaryIsLegacy
                ? new NamedMutexInstanceLock(legacyName)
                : new NamedMutexInstanceLock(name, legacyName);
            Assert.Equal(InstanceLockAcquireResult.AlreadyRunning, secondary.Acquire());
        }
        finally
        {
            release.TrySetResult();
            await primaryTask.WaitAsync(
                TimeSpan.FromSeconds(2),
                TestContext.Current.CancellationToken);
        }
    }
}
