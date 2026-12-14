using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using FluentResults;
using Microsoft.Extensions.Logging;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;

namespace TOTP.Platform.Linux.Security;

public sealed class LinuxSecretServiceStore(
    ILinuxSecretServiceRuntime runtime,
    ILogger<LinuxSecretServiceStore> logger) : IPlatformSecretStore
{
    private const int MaximumReferenceLength = 256;
    private const int MaximumSecretLength = 4096;
    private const int MaximumEncodedSecretLength = 8192;

    public string ProviderId => "linux-secret-service";

    public async Task<PlatformSecretStoreAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!runtime.IsPlatformSupported)
            return PlatformSecretStoreAvailability.NotSupported;
        return runtime.HasSessionBus && await runtime.IsSecretStoreReachableAsync(cancellationToken)
            ? PlatformSecretStoreAvailability.Available
            : PlatformSecretStoreAvailability.NotConfigured;
    }

    public async Task<Result> StoreAsync(
        string secretReference,
        ReadOnlyMemory<byte> secret,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidReference(secretReference))
            return Fail(PlatformSecretStoreErrorCode.InvalidReference, "The Secret Service reference is invalid.");
        if (secret.IsEmpty || secret.Length > MaximumSecretLength)
            return Fail(PlatformSecretStoreErrorCode.InvalidSecret, "The Secret Service secret is invalid.");
        if (!IsRuntimeAvailable()) return Unavailable();

        byte[]? encoded = null;
        try
        {
            encoded = EncodeForKeyring(secret.Span);
            return await runtime.StoreAsync(secretReference, encoded, cancellationToken)
                ? Result.Ok()
                : Fail(PlatformSecretStoreErrorCode.StoreFailed, "The Secret Service secret could not be stored.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailure("store", exception);
            return Fail(PlatformSecretStoreErrorCode.StoreFailed, "The Secret Service secret could not be stored.");
        }
        finally
        {
            Clear(encoded);
        }
    }

    public async Task<Result<SensitiveBuffer?>> RetrieveAsync(
        string secretReference,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidReference(secretReference))
            return Fail<SensitiveBuffer?>(
                PlatformSecretStoreErrorCode.InvalidReference,
                "The Secret Service reference is invalid.");
        if (!IsRuntimeAvailable()) return Unavailable<SensitiveBuffer?>();

        byte[]? output = null;
        byte[]? decoded = null;
        try
        {
            output = await runtime.RetrieveAsync(secretReference, MaximumEncodedSecretLength, cancellationToken);
            if (output is null)
                return Result.Ok<SensitiveBuffer?>(null);

            var encoded = TrimTrailingWhitespace(output);
            if (encoded.IsEmpty)
                return Fail<SensitiveBuffer?>(
                    PlatformSecretStoreErrorCode.InvalidSecret,
                    "The Secret Service returned invalid secret material.");
            decoded = ArrayPool<byte>.Shared.Rent(MaximumSecretLength);
            var status = Base64.DecodeFromUtf8(encoded, decoded, out var consumed, out var written);
            if (status != OperationStatus.Done || consumed != encoded.Length || written is <= 0 or > MaximumSecretLength)
                return Fail<SensitiveBuffer?>(
                    PlatformSecretStoreErrorCode.InvalidSecret,
                    "The Secret Service returned invalid secret material.");

            return Result.Ok<SensitiveBuffer?>(SensitiveBuffer.CopyFrom(decoded.AsSpan(0, written)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailure("retrieve", exception);
            return Fail<SensitiveBuffer?>(
                PlatformSecretStoreErrorCode.RetrieveFailed,
                "The Secret Service secret could not be retrieved.");
        }
        finally
        {
            Clear(output);
            if (decoded is not null)
            {
                CryptographicOperations.ZeroMemory(decoded);
                ArrayPool<byte>.Shared.Return(decoded);
            }
        }
    }

    public async Task<Result> DeleteAsync(
        string secretReference,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidReference(secretReference))
            return Fail(PlatformSecretStoreErrorCode.InvalidReference, "The Secret Service reference is invalid.");
        if (!IsRuntimeAvailable()) return Unavailable();

        try
        {
            await runtime.DeleteAsync(secretReference, cancellationToken);
            return Result.Ok();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailure("delete", exception);
            return Fail(PlatformSecretStoreErrorCode.DeleteFailed, "The Secret Service secret could not be removed.");
        }
    }

    private bool IsRuntimeAvailable() =>
        runtime.IsPlatformSupported && runtime.HasSessionBus;

    private static byte[] EncodeForKeyring(ReadOnlySpan<byte> secret)
    {
        var length = Base64.GetMaxEncodedToUtf8Length(secret.Length);
        var encoded = new byte[length + 1];
        var status = Base64.EncodeToUtf8(secret, encoded, out var consumed, out var written);
        if (status != OperationStatus.Done || consumed != secret.Length || written + 1 != encoded.Length)
            throw new InvalidOperationException("Secret encoding failed.");
        // Earlier releases sent a base64 line to secret-tool. Keep the stored bytes readable by those releases.
        encoded[written] = (byte)'\n';
        return encoded;
    }

    private static ReadOnlySpan<byte> TrimTrailingWhitespace(byte[] value)
    {
        var length = value.Length;
        while (length > 0 && value[length - 1] is (byte)'\r' or (byte)'\n' or (byte)' ' or (byte)'\t')
            length--;
        return value.AsSpan(0, length);
    }

    private static bool IsValidReference(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= MaximumReferenceLength
        && !value.Any(char.IsControl);

    private static void Clear(byte[]? value)
    {
        if (value is not null) CryptographicOperations.ZeroMemory(value);
    }

    private void LogFailure(string operation, Exception exception) =>
        logger.LogWarning(
            "Linux Secret Service operation failed safely. operation={Operation} failure_type={FailureType}",
            operation,
            exception.GetType().Name);

    private static Result Unavailable() =>
        Fail(PlatformSecretStoreErrorCode.Unavailable, "Secret Service is unavailable.");

    private static Result<T> Unavailable<T>() =>
        Fail<T>(PlatformSecretStoreErrorCode.Unavailable, "Secret Service is unavailable.");

    private static Result Fail(PlatformSecretStoreErrorCode code, string message) =>
        Result.Fail(new PlatformSecretStoreError(code, message));

    private static Result<T> Fail<T>(PlatformSecretStoreErrorCode code, string message) =>
        Result.Fail<T>(new PlatformSecretStoreError(code, message));
}
