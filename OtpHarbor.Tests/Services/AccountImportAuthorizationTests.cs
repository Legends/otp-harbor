using Moq;
using TOTP.Core.Enums;
using TOTP.Core.Security;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Services;

public sealed class AccountImportAuthorizationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ImportServices_RequireBothConfigurationAndAnUnlockedSession(bool configured, bool unlocked)
    {
        var state = new AuthorizationState();
        state.SetConfiguration(configured, PreferredUnlockMethod.Password);
        if (unlocked) state.Unlock();
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        var file = new AccountImportService(accounts.Object, authorization: state);
        var qr = new QrAccountImportService(accounts.Object, authorization: state);

        var cancellationToken = TestContext.Current.CancellationToken;
        var qrResult = await qr.ImportWithConflictResolutionAsync("invalid payload",
            (_, _) => throw new InvalidOperationException("Authorization should precede review."), cancellationToken);
        var fileResult = await file.ImportWithConflictResolutionAsync([],
            (_, _) => throw new InvalidOperationException("Authorization should precede review."), cancellationToken);
        var restoreResult = await file.RestoreBackupWithConflictResolutionAsync([],
            (_, _) => throw new InvalidOperationException("Authorization should precede restore."), cancellationToken);

        Assert.All(new[] { qrResult.Errors, fileResult.Errors, restoreResult.Errors },
            errors => Assert.Equal("An unlocked vault is required for account import.", Assert.Single(errors).Message));
        accounts.VerifyNoOtherCalls();
    }
}
