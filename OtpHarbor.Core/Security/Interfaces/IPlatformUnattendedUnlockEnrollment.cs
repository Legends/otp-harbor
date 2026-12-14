using FluentResults;
using TOTP.Core.Security.Models;

namespace TOTP.Core.Security.Interfaces;

public interface IPlatformUnattendedUnlockEnrollment : IDisposable
{
    /// <summary>Used by the authorization facade after fresh authentication; still verifies the vault key.</summary>
    Task<Result> EnableWithAuthenticatedKeyAsync(
        ReadOnlyMemory<byte> vaultKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Fail("Authenticated-key enrollment is unavailable."));

    Task<Result> EnableAsync(
        string recoveryPassword,
        CancellationToken cancellationToken = default);

    Task<Result> DisableAsync(CancellationToken cancellationToken = default);

    /// <summary>Ends unattended access and restores a retained PIN after fresh recovery-password verification.</summary>
    Task<Result<SensitiveBuffer?>> RestorePinAsync(
        string recoveryPassword, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Ok<SensitiveBuffer?>(null));
}
