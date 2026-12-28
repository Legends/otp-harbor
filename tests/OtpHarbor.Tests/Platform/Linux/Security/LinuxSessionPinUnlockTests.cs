using System.Security.Cryptography;
using TOTP.Core.Security.Models;
using TOTP.Platform.Linux.Security;

namespace TOTP.Tests.Platform.Linux.Security;

public sealed class LinuxSessionPinUnlockTests
{
    [Fact]
    public async Task RestartAndFiveFailedAttemptsRequireFullUnlock()
    {
        var ct = TestContext.Current.CancellationToken;
        var vaultKey = RandomNumberGenerator.GetBytes(32);
        const string correct = "023456";
        using var enrollment = new LinuxSessionPinUnlock((_, _) => Task.FromResult<string?>(correct));
        var wrapper = (await enrollment.RegisterAsync(vaultKey, ct)).Value;
        var promptCount = 0;
        string? input = correct;
        using var session = new LinuxSessionPinUnlock((_, _) =>
        {
            promptCount++;
            return Task.FromResult<string?>(input);
        });
        async Task<PlatformQuickUnlockStatus> Attempt()
        {
            using var attempt = (await session.TryUnlockAsync(wrapper, ct)).Value;
            if (attempt.IsSuccess) Assert.Equal(vaultKey, attempt.VaultKey!.Memory.ToArray());
            else Assert.Null(attempt.VaultKey);
            return attempt.Status;
        }

        Assert.Equal(PlatformQuickUnlockStatus.NotConfigured, await Attempt());
        Assert.Equal(0, promptCount);
        session.ArmAfterFullUnlock(vaultKey);
        Assert.Equal(PlatformQuickUnlockStatus.Succeeded, await Attempt());
        input = null;
        Assert.Equal(PlatformQuickUnlockStatus.Cancelled, await Attempt());
        input = "123456";
        for (var i = 0; i < 4; i++)
            Assert.Equal(PlatformQuickUnlockStatus.VerificationFailed, await Attempt());
        Assert.Equal(PlatformQuickUnlockStatus.RetriesExhausted, await Attempt());
        input = correct;
        Assert.Equal(PlatformQuickUnlockStatus.NotConfigured, await Attempt());
        Assert.Equal(7, promptCount);
        session.ArmAfterFullUnlock(RandomNumberGenerator.GetBytes(32));
        Assert.Equal(PlatformQuickUnlockStatus.VerificationFailed, await Attempt());
        session.ArmAfterFullUnlock(vaultKey);
        Assert.Equal(PlatformQuickUnlockStatus.Succeeded, await Attempt());
        session.ForgetSession();
        Assert.Equal(PlatformQuickUnlockStatus.NotConfigured, await Attempt());
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567890123")]
    [InlineData("12345x")]
    [InlineData(null)]
    public async Task InvalidOrCancelledEnrollmentProducesNoWrapper(string? input)
    {
        using var session = new LinuxSessionPinUnlock((_, _) => Task.FromResult(input));
        var result = await session.RegisterAsync(new byte[32], TestContext.Current.CancellationToken);
        Assert.True(result.IsFailed);
    }
}
