using System.Security.Cryptography;
using System.Text;
using FluentResults;
using Microsoft.Extensions.Logging;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;

namespace TOTP.Platform.Linux.Security;

/// <summary>
/// Linux user-presence quick unlock backed by an application-specific PAM
/// profile and the existing Secret Service store. The PAM profile is expected
/// to use a presence-capable module such as pam_u2f or pam_fprintd and must not
/// be used as a password transport.
/// </summary>
public sealed class LinuxPamQuickUnlock(
    ILinuxPamAuthenticationRuntime authentication,
    IPlatformSecretStore store,
    ILogger<LinuxPamQuickUnlock> logger) : IPlatformQuickUnlock
{
    private const int VaultKeySize = 32;
    private const int GcmNonceSize = 12;
    private const int GcmTagSize = 16;

    public string ProviderId => authentication is LinuxSystemAuthentication
        ? PlatformQuickUnlockContract.LinuxSystemProvider : PlatformQuickUnlockContract.LinuxPamProvider;

    public async Task<PlatformQuickUnlockAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!authentication.IsPlatformSupported) return PlatformQuickUnlockAvailability.NotSupported;
        try
        {
            var system = authentication as LinuxSystemAuthentication;
            if (system?.IsFlatpak == true)
            {
                var policyKit = await FlatpakPolicyKit.GetAvailabilityAsync(cancellationToken);
                if (policyKit != PlatformQuickUnlockAvailability.Available)
                    return policyKit;
            }
            else if (!authentication.IsConfigured)
            {
                return PlatformQuickUnlockAvailability.NotConfigured;
            }

            var storeAvailability = await store.GetAvailabilityAsync(cancellationToken);
            if (storeAvailability != PlatformSecretStoreAvailability.Available)
                logger.LogWarning("Linux quick-unlock keyring unavailable. provider={Provider} status={Status}",
                    ProviderId, storeAvailability);

            var availability = storeAvailability switch
            {
                PlatformSecretStoreAvailability.Available => PlatformQuickUnlockAvailability.Available,
                PlatformSecretStoreAvailability.NotSupported => PlatformQuickUnlockAvailability.NotSupported,
                PlatformSecretStoreAvailability.NotConfigured => PlatformQuickUnlockAvailability.NotConfigured,
                PlatformSecretStoreAvailability.DisabledByPolicy => PlatformQuickUnlockAvailability.DisabledByPolicy,
                _ => PlatformQuickUnlockAvailability.TemporarilyUnavailable
            };
            if (availability == PlatformQuickUnlockAvailability.Available &&
                system is { IsFlatpak: false } &&
                !await system.IsChallengeAvailableAsync(cancellationToken))
                return PlatformQuickUnlockAvailability.TemporarilyUnavailable;

            return availability;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Linux quick-unlock availability check failed. provider={Provider} failure_type={FailureType}",
                ProviderId, exception.GetType().Name);
            return PlatformQuickUnlockAvailability.TemporarilyUnavailable;
        }
    }

    public async Task<Result<PlatformQuickUnlockWrapperV2>> RegisterAsync(
        ReadOnlyMemory<byte> vaultKey,
        CancellationToken cancellationToken = default)
    {
        if (vaultKey.Length != VaultKeySize)
            return Fail<PlatformQuickUnlockWrapperV2>(PlatformQuickUnlockErrorCode.InvalidKeyMaterial);

        var availability = await GetAvailabilityAsync(cancellationToken);
        if (availability != PlatformQuickUnlockAvailability.Available)
            return Fail<PlatformQuickUnlockWrapperV2>(PlatformQuickUnlockErrorCode.Unavailable);

        var verification = await authentication.AuthenticateAsync(cancellationToken);
        if (verification != LinuxPamAuthenticationStatus.Succeeded)
        {
            if (verification != LinuxPamAuthenticationStatus.Cancelled)
                logger.LogWarning("Linux quick-unlock enrollment authentication failed. provider={Provider} status={Status}",
                    ProviderId, verification);
            return Fail<PlatformQuickUnlockWrapperV2>(MapVerificationError(verification));
        }

        var reference = (ProviderId == PlatformQuickUnlockContract.LinuxSystemProvider
            ? "OTP_HARBOR_SYSTEM_" : PlatformQuickUnlockContract.LinuxPamReferencePrefix)
            + Guid.NewGuid().ToString("N");
        var wrappingKey = RandomNumberGenerator.GetBytes(VaultKeySize);
        var nonce = RandomNumberGenerator.GetBytes(GcmNonceSize);
        var ciphertext = new byte[VaultKeySize + GcmTagSize];
        var committed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var aes = new AesGcm(wrappingKey, GcmTagSize))
            {
                aes.Encrypt(
                    nonce,
                    vaultKey.Span,
                    ciphertext.AsSpan(0, VaultKeySize),
                    ciphertext.AsSpan(VaultKeySize, GcmTagSize),
                    Binding(reference));
            }

            var stored = await store.StoreAsync(reference, wrappingKey, cancellationToken);
            if (stored.IsFailed)
            {
                logger.LogWarning("Linux quick-unlock enrollment could not store wrapping material. provider={Provider}",
                    ProviderId);
                return Fail<PlatformQuickUnlockWrapperV2>(PlatformQuickUnlockErrorCode.RegistrationFailed);
            }

            cancellationToken.ThrowIfCancellationRequested();
            committed = true;
            return Result.Ok(new PlatformQuickUnlockWrapperV2
            {
                Provider = ProviderId,
                ProviderVersion = PlatformQuickUnlockContract.LinuxPamProviderVersion,
                AuthenticationPolicy = PlatformQuickUnlockContract.UserVerificationRequired,
                KeyReference = reference,
                WrappedKey = new PlatformWrappedKeyV2
                {
                    Algorithm = AesGcmWrappedKeyV2.AlgorithmIdentifier,
                    Nonce = nonce,
                    Ciphertext = ciphertext
                }
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Linux PAM quick-unlock registration failed safely. failure_type={FailureType}",
                exception.GetType().Name);
            return Fail<PlatformQuickUnlockWrapperV2>(PlatformQuickUnlockErrorCode.RegistrationFailed);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
            if (!committed)
            {
                CryptographicOperations.ZeroMemory(ciphertext);
                CryptographicOperations.ZeroMemory(nonce);
                try { await store.DeleteAsync(reference, CancellationToken.None); }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "Linux PAM quick-unlock cleanup failed safely. failure_type={FailureType}",
                        exception.GetType().Name);
                }
            }
        }
    }

    public async Task<Result<PlatformQuickUnlockAttempt>> TryUnlockAsync(
        PlatformQuickUnlockWrapperV2 wrapper,
        CancellationToken cancellationToken = default)
    {
        if (!IsOwned(wrapper))
            return Fail<PlatformQuickUnlockAttempt>(PlatformQuickUnlockErrorCode.InvalidMetadata);

        var verification = await authentication.AuthenticateAsync(cancellationToken);
        if (verification != LinuxPamAuthenticationStatus.Succeeded)
            return Result.Ok(PlatformQuickUnlockAttempt.WithoutKey(MapStatus(verification)));

        SensitiveBuffer? secret = null;
        byte[]? vaultKey = null;
        try
        {
            var retrieved = await store.RetrieveAsync(wrapper.KeyReference, cancellationToken);
            if (retrieved.IsFailed)
                return Fail<PlatformQuickUnlockAttempt>(PlatformQuickUnlockErrorCode.UnlockFailed);
            secret = retrieved.Value;
            if (secret is null)
                return Result.Ok(PlatformQuickUnlockAttempt.WithoutKey(PlatformQuickUnlockStatus.KeyNotFound));
            if (secret.Length != VaultKeySize)
                return Fail<PlatformQuickUnlockAttempt>(PlatformQuickUnlockErrorCode.InvalidKeyMaterial);

            vaultKey = new byte[VaultKeySize];
            using (var aes = new AesGcm(secret.Memory.Span, GcmTagSize))
            {
                aes.Decrypt(
                    wrapper.WrappedKey.Nonce!,
                    wrapper.WrappedKey.Ciphertext.AsSpan(0, VaultKeySize),
                    wrapper.WrappedKey.Ciphertext.AsSpan(VaultKeySize, GcmTagSize),
                    vaultKey,
                    Binding(wrapper.KeyReference));
            }

            return Result.Ok(PlatformQuickUnlockAttempt.Successful(SensitiveBuffer.CopyFrom(vaultKey)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CryptographicException exception)
        {
            logger.LogWarning(
                "Linux PAM quick-unlock verification failed safely. failure_type={FailureType}",
                exception.GetType().Name);
            return Fail<PlatformQuickUnlockAttempt>(PlatformQuickUnlockErrorCode.UnlockFailed);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Linux PAM quick-unlock failed safely. failure_type={FailureType}",
                exception.GetType().Name);
            return Fail<PlatformQuickUnlockAttempt>(PlatformQuickUnlockErrorCode.UnlockFailed);
        }
        finally
        {
            secret?.Dispose();
            if (vaultKey is not null) CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    public async Task<Result> RemoveAsync(
        PlatformQuickUnlockWrapperV2 wrapper,
        CancellationToken cancellationToken = default)
    {
        if (!IsOwned(wrapper))
            return Result.Fail(new PlatformQuickUnlockError(
                PlatformQuickUnlockErrorCode.InvalidMetadata,
                "Linux PAM quick-unlock metadata is invalid."));

        try
        {
            var removed = await store.DeleteAsync(wrapper.KeyReference, cancellationToken);
            return removed.IsSuccess
                ? Result.Ok()
                : Result.Fail(new PlatformQuickUnlockError(
                    PlatformQuickUnlockErrorCode.RemoveFailed,
                    "Linux PAM quick-unlock material could not be removed."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Linux PAM quick-unlock removal failed safely. failure_type={FailureType}",
                exception.GetType().Name);
            return Result.Fail(new PlatformQuickUnlockError(
                PlatformQuickUnlockErrorCode.RemoveFailed,
                "Linux PAM quick-unlock material could not be removed."));
        }
    }

    private bool IsOwned(PlatformQuickUnlockWrapperV2? wrapper) =>
        wrapper?.Provider == ProviderId
        && PlatformQuickUnlockContract.IsSupported(wrapper);

    private static PlatformQuickUnlockErrorCode MapVerificationError(
        LinuxPamAuthenticationStatus status) => status switch
        {
            LinuxPamAuthenticationStatus.Cancelled => PlatformQuickUnlockErrorCode.Cancelled,
            LinuxPamAuthenticationStatus.NotConfigured or LinuxPamAuthenticationStatus.Unavailable =>
                PlatformQuickUnlockErrorCode.Unavailable,
            _ => PlatformQuickUnlockErrorCode.RegistrationFailed
        };

    private static PlatformQuickUnlockStatus MapStatus(LinuxPamAuthenticationStatus status) => status switch
    {
        LinuxPamAuthenticationStatus.Cancelled => PlatformQuickUnlockStatus.Cancelled,
        LinuxPamAuthenticationStatus.NotConfigured => PlatformQuickUnlockStatus.NotConfigured,
        LinuxPamAuthenticationStatus.Unavailable => PlatformQuickUnlockStatus.NotAvailable,
        _ => PlatformQuickUnlockStatus.VerificationFailed
    };

    private byte[] Binding(string reference) => Encoding.UTF8.GetBytes(
        "otp-harbor/authorization-envelope/v2/" + ProviderId + "/" + reference);

    private static Result<T> Fail<T>(PlatformQuickUnlockErrorCode code) => Result.Fail<T>(
        new PlatformQuickUnlockError(code, "Linux PAM quick-unlock operation failed safely."));
}
