using System.Security.Cryptography;
using System.Text;
using FluentResults;
using TOTP.Core.Enums;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;

namespace TOTP.Platform.Linux.Security;

public sealed class LinuxSessionPinUnlock(Func<bool, CancellationToken, Task<string?>> prompt)
    : ISessionPinUnlock, IDisposable
{
    private readonly object _sync = new();
    private byte[]? _sessionSecret;
    private int _failures;
    private long _generation;
    public string ProviderId => PlatformQuickUnlockContract.LinuxPinProvider;
    public PreferredUnlockMethod UnlockMethod => PreferredUnlockMethod.AppPin;
    public Task<PlatformQuickUnlockAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(PlatformQuickUnlockAvailability.Available);

    public static bool IsValidPin(string? pin) => pin is { Length: >= 6 and <= 12 } && pin.All(char.IsAsciiDigit);

    public void ArmAfterFullUnlock(ReadOnlySpan<byte> verifiedVaultKey)
    {
        if (verifiedVaultKey.Length != 32) throw new ArgumentException("Expected a vault key.");
        lock (_sync)
        {
            ForgetSession();
            _sessionSecret = SessionSecret(verifiedVaultKey);
        }
    }

    public void ForgetSession()
    {
        lock (_sync)
        {
            if (_sessionSecret != null) CryptographicOperations.ZeroMemory(_sessionSecret);
            _sessionSecret = null;
            _failures = 0;
            _generation++;
        }
    }
    public void Dispose() => ForgetSession();

    private static byte[] SessionSecret(ReadOnlySpan<byte> key) =>
        HMACSHA256.HashData(key, "otp-harbor/session-pin/v1"u8);

    private static byte[] WrappingKey(string pin, byte[] secret, string reference)
    {
        var salt = HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(reference));
        try { return Rfc2898DeriveBytes.Pbkdf2(pin, salt, 600_000, HashAlgorithmName.SHA256, 32); }
        finally { CryptographicOperations.ZeroMemory(salt); }
    }

    public async Task<Result<PlatformQuickUnlockWrapperV2>> RegisterAsync(ReadOnlyMemory<byte> vaultKey, CancellationToken cancellationToken = default)
    {
        if (vaultKey.Length != 32) return Result.Fail("Invalid vault key length.");
        var pin = await prompt(true, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidPin(pin)) return Result.Fail(new PlatformQuickUnlockError(
            pin is null ? PlatformQuickUnlockErrorCode.Cancelled : PlatformQuickUnlockErrorCode.RegistrationFailed, "PIN enrollment incomplete."));
        var reference = "OTP_HARBOR_PIN_" + Guid.NewGuid().ToString("N");
        var secret = SessionSecret(vaultKey.Span);
        try
        {
            var key = await Task.Run(() => WrappingKey(pin!, secret, reference), cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var nonce = RandomNumberGenerator.GetBytes(12);
                var ciphertext = new byte[48];
                using var aes = new AesGcm(key, 16);
                aes.Encrypt(nonce, vaultKey.Span, ciphertext.AsSpan(0, 32), ciphertext.AsSpan(32));
                return Result.Ok(new PlatformQuickUnlockWrapperV2 { Provider = ProviderId, ProviderVersion = 1,
                    AuthenticationPolicy = PlatformQuickUnlockContract.UserVerificationRequired, KeyReference = reference,
                    WrappedKey = new() { Algorithm = AesGcmWrappedKeyV2.AlgorithmIdentifier, Nonce = nonce, Ciphertext = ciphertext } });
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public async Task<Result<PlatformQuickUnlockAttempt>> TryUnlockAsync(PlatformQuickUnlockWrapperV2 wrapper, CancellationToken cancellationToken = default)
    {
        if (wrapper?.Provider != ProviderId || !PlatformQuickUnlockContract.IsSupported(wrapper))
            return Result.Fail("Invalid PIN wrapper.");
        long generation;
        lock (_sync)
        {
            if (_sessionSecret == null) return Without(PlatformQuickUnlockStatus.NotConfigured);
            generation = _generation;
        }
        var pin = await prompt(false, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (pin == null) return Without(PlatformQuickUnlockStatus.Cancelled);
        return await Task.Run(() =>
        {
            lock (_sync)
            {
                if (_sessionSecret == null || generation != _generation) return Without(PlatformQuickUnlockStatus.NotConfigured);
                if (!IsValidPin(pin)) return FailedAttempt();
                var key = WrappingKey(pin, _sessionSecret, wrapper.KeyReference);
                Span<byte> plaintext = stackalloc byte[32];
                try
                {
                    using var aes = new AesGcm(key, 16);
                    var wrapped = wrapper.WrappedKey;
                    aes.Decrypt(wrapped.Nonce!, wrapped.Ciphertext.AsSpan(0, 32), wrapped.Ciphertext.AsSpan(32), plaintext);
                    cancellationToken.ThrowIfCancellationRequested();
                    _failures = 0;
                    return Result.Ok(PlatformQuickUnlockAttempt.Successful(SensitiveBuffer.CopyFrom(plaintext)));
                }
                catch (AuthenticationTagMismatchException) { return FailedAttempt(); }
                finally { CryptographicOperations.ZeroMemory(plaintext); CryptographicOperations.ZeroMemory(key); }
            }
        }, cancellationToken);
    }

    private Result<PlatformQuickUnlockAttempt> FailedAttempt()
    {
        if (++_failures < 5) return Without(PlatformQuickUnlockStatus.VerificationFailed);
        ForgetSession();
        return Without(PlatformQuickUnlockStatus.RetriesExhausted);
    }

    private static Result<PlatformQuickUnlockAttempt> Without(PlatformQuickUnlockStatus status) =>
        Result.Ok(PlatformQuickUnlockAttempt.WithoutKey(status));

    public Task<Result> RemoveAsync(PlatformQuickUnlockWrapperV2 wrapper, CancellationToken cancellationToken = default)
    {
        // All enrollment-specific data is in the replaced envelope.
        return Task.FromResult(Result.Ok());
    }
}
