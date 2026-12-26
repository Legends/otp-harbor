using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using FluentResults;
using Microsoft.Extensions.Logging;
using NSec.Cryptography;
using TOTP.Core.Common;
using TOTP.Core.Backup;
using System.IO.Compression;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Core.Validation;
using TOTP.Infrastructure.Common;
using TOTP.Infrastructure.Parser;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Serialization;

namespace TOTP.Infrastructure.Services;

public sealed class ExportService : IExportService
{
    private static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("TOTP");
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly AccountJsonContext ExportJsonContext = new(new JsonSerializerOptions { WriteIndented = true });
    private static readonly IReadOnlyDictionary<string, ExportFileFormat> UnencryptedImportFormats =
        new Dictionary<string, ExportFileFormat>(StringComparer.OrdinalIgnoreCase)
        {
            [".json"] = ExportFileFormat.Json,
            [".2fas"] = ExportFileFormat.Json,
            [".txt"] = ExportFileFormat.Txt,
            [".csv"] = ExportFileFormat.Csv
        };
    private const int SaltSize = 16;
    private const long MaxImportFileBytes = 5 * 1024 * 1024; // 5 MiB hard limit to reduce parser/DoS risk.

    public static IReadOnlyList<string> SupportedImportFileExtensions { get; } =
        Array.AsReadOnly(
            UnencryptedImportFormats.Keys
                .Prepend(BackupFileExtensions.LegacyEncryptedBackup)
                .Prepend(BackupFileExtensions.AutomaticBackup)
                .Prepend(BackupFileExtensions.EncryptedBackup)
                .ToArray());

    private static readonly Argon2Parameters _argonParameters = new()
    {
        DegreeOfParallelism = 1,
        MemorySize = 128 * 1024,
        NumberOfPasses = 4
    };

    private static readonly Argon2id _kdf = PasswordBasedKeyDerivationAlgorithm.Argon2id(in _argonParameters);
    private readonly ILogger<ExportService> _logger;
    private readonly IAutomaticBackupSnapshotService? _automaticBackupSnapshots;

    public ExportService(ILogger<ExportService> logger, IAutomaticBackupSnapshotService? automaticBackupSnapshots = null)
    {
        _logger = logger;
        _automaticBackupSnapshots = automaticBackupSnapshots;
    }

    public async Task<Result<List<Account>>> ImportFromFileAsync(string filePath, string? password = null)
    {
        try
        {
            var sizeValidation = ValidateImportFileSize(filePath);
            if (sizeValidation.IsFailed)
            {
                return Result.Fail(sizeValidation.Errors);
            }

            await using var stream = new FileStream(
                filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            return await ImportFromStreamAsync(stream, Path.GetFileName(filePath), password);
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("path import", ex);
            return Result.Fail(ExportServiceErrorMapper.MapImportError(ex));
        }
    }

    public async Task<Result> ExportToFileAsync(IEnumerable<Account> accounts, string filePath, ExportFileFormat format)
    {
        try
        {
            await using var stream = new FileStream(
                filePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            return await ExportToStreamAsync(accounts, stream, format);
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("path export", ex);
            return Result.Fail(ExportServiceErrorMapper.MapExportError(ex));
        }
    }

    public async Task<Result> ExportToEncryptedFileAsync(IEnumerable<Account> accounts, string password, string filePath, ExportFileFormat format)
    {
        string? pendingPath = null;
        try
        {
            var destinationPath = Path.GetFullPath(filePath);
            var temporaryPath = Path.Combine(Path.GetDirectoryName(destinationPath)!, $".otp-harbor-{Guid.NewGuid():N}.tmp");
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            await using (var stream = new FileStream(temporaryPath, options))
            {
                pendingPath = temporaryPath;
                var result = await ExportToEncryptedStreamAsync(accounts, password, stream, format);
                if (result.IsFailed) return result;
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, destinationPath, overwrite: true);
            pendingPath = null;
            return Result.Ok();
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("encrypted path export", ex);
            return Result.Fail(ExportServiceErrorMapper.MapExportError(ex));
        }
        finally
        {
            if (pendingPath is not null)
            {
                try { File.Delete(pendingPath); }
                catch (Exception ex) { LogBoundaryFailure("encrypted export staging cleanup", ex); }
            }
        }
    }

    public async Task<Result<List<Account>>> ImportFromEncryptedFileAsync(string password, string filePath)
    {
        try
        {
            var sizeValidation = ValidateImportFileSize(filePath);
            if (sizeValidation.IsFailed)
            {
                return Result.Fail(sizeValidation.Errors);
            }

            await using var stream = new FileStream(
                filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            return await ImportFromEncryptedStreamAsync(password, stream);
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("encrypted path import", ex);
            return Result.Fail(ExportServiceErrorMapper.MapImportError(ex));
        }
    }

    public async Task<Result> ExportToStreamAsync(
        IEnumerable<Account> accounts,
        Stream destination,
        ExportFileFormat format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(destination);
        byte[]? payloadBytes = null;

        try
        {
            payloadBytes = Encoding.UTF8.GetBytes(SerializeTokens(accounts, format));
            _logger.LogDebug("Account export prepared. Format: {Format}; encrypted: {Encrypted}.", format, false);
            await destination.WriteAsync(payloadBytes, cancellationToken);
            await destination.FlushAsync(cancellationToken);
            _logger.LogInformation("Account export completed. Format: {Format}; encrypted: {Encrypted}.", format, false);
            return Result.Ok();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("stream export", ex);
            return Result.Fail(ExportServiceErrorMapper.MapExportError(ex));
        }
        finally
        {
            Clear(payloadBytes);
        }
    }

    public async Task<Result> ExportToEncryptedStreamAsync(
        IEnumerable<Account> accounts,
        string password,
        Stream destination,
        ExportFileFormat format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(destination);
        byte[]? plaintext = null;
        byte[]? passwordBytes = null;
        byte[]? salt = null;
        byte[]? nonce = null;
        byte[]? keyBytes = null;
        byte[]? ciphertextWithTag = null;

        try
        {
            plaintext = Encoding.UTF8.GetBytes(SerializeTokens(accounts, format));
            var envelopeBytes = MagicBytes.Length + 1 + SaltSize + VaultAesGcm.NonceSize + VaultAesGcm.TagSize;
            if (plaintext.LongLength + envelopeBytes > MaxImportFileBytes)
                return Result.Fail(new AppError(AppErrorCode.ExportFileWriteFailed, "Encrypted export exceeds the import size limit."));

            _logger.LogDebug("Account export prepared. Format: {Format}; encrypted: {Encrypted}.", format, true);
            passwordBytes = Encoding.UTF8.GetBytes(password);
            salt = RandomNumberGenerator.GetBytes(SaltSize);
            nonce = RandomNumberGenerator.GetBytes(VaultAesGcm.NonceSize);

            keyBytes = _kdf.DeriveBytes(passwordBytes, salt, VaultAesGcm.KeySize);
            ciphertextWithTag = VaultAesGcm.Encrypt(
                keyBytes,
                nonce,
                default,
                plaintext);

            await destination.WriteAsync(MagicBytes, cancellationToken);
            await destination.WriteAsync(new byte[] { (byte)format }, cancellationToken);
            await destination.WriteAsync(salt, cancellationToken);
            await destination.WriteAsync(nonce, cancellationToken);
            await destination.WriteAsync(ciphertextWithTag, cancellationToken);
            await destination.FlushAsync(cancellationToken);
            _logger.LogInformation("Account export completed. Format: {Format}; encrypted: {Encrypted}.", format, true);
            return Result.Ok();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("encrypted stream export", ex);
            return Result.Fail(ExportServiceErrorMapper.MapExportError(ex));
        }
        finally
        {
            Clear(plaintext);
            Clear(passwordBytes);
            Clear(salt);
            Clear(nonce);
            Clear(keyBytes);
            Clear(ciphertextWithTag);
        }
    }

    public Task<Result<List<Account>>> ImportFromStreamAsync(Stream source, string fileName,
        string? password = null, CancellationToken cancellationToken = default) =>
        ImportFromStreamCoreAsync(source, fileName, password, null, cancellationToken);

    public Task<Result<List<Account>>> ImportFromStreamWithFormatSelectionAsync(Stream source, string fileName,
        Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> chooseFormat,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chooseFormat);
        return ImportFromStreamCoreAsync(source, fileName, null, chooseFormat, cancellationToken);
    }

    public Task<Result<List<Account>>> ImportFromStreamWithFormatSelectionAsync(Stream source, string fileName,
        Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> chooseFormat,
        Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlockBackup,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chooseFormat);
        ArgumentNullException.ThrowIfNull(unlockBackup);
        return ImportFromStreamCoreAsync(source, fileName, null, chooseFormat, cancellationToken, unlockBackup);
    }

    private async Task<Result<List<Account>>> ImportFromStreamCoreAsync(Stream source, string fileName, string? password,
        Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>? chooseFormat,
        CancellationToken cancellationToken,
        Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>? unlockBackup = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var extension = Path.GetExtension(Path.GetFileName(fileName));

        if (chooseFormat is null && BackupFileExtensions.IsEncryptedBackup(extension))
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                return Result.Fail(new AppError(
                    AppErrorCode.ImportWrongPasswordOrTampered,
                    "Password is required for encrypted import."));
            }

            return await ImportFromEncryptedStreamAsync(password, source, cancellationToken);
        }

        byte[]? fileBytes = null;
        try
        {
            (fileBytes, var length) = await ReadBoundedAsync(source, cancellationToken,
                unlockBackup is null ? MaxImportFileBytes : AutomaticBackupPackageV1Codec.MaximumPayloadSize);
            var automatic = unlockBackup is not null && await Task.Run(() => IsAutomaticBackup(fileBytes, length), cancellationToken);
            if (unlockBackup is not null && (automatic || HasEncryptedBackupHeader(fileBytes.AsSpan(0, length))))
            {
                if (!automatic && length > MaxImportFileBytes) return ImportSizeFailure<List<Account>>();
                var encryptedBuffer = fileBytes;
                var active = true;
                try
                {
                    var unlocked = await unlockBackup(new AccountImportPasswordRequest(automatic, async (candidate, token) =>
                    {
                        if (!active) return Result.Fail<List<Account>>("The encrypted import is no longer active.");
                        token.ThrowIfCancellationRequested();
                        return await Task.Run(async () =>
                        {
                            using var encrypted = new MemoryStream(encryptedBuffer, 0, length, writable: false);
                            if (!automatic) return await ImportFromEncryptedStreamAsync(candidate, encrypted, token);
                            if (_automaticBackupSnapshots is null) return Result.Fail<List<Account>>("Automatic backup reader unavailable.");
                            var restored = await _automaticBackupSnapshots.ReadAccountsAsync(encrypted, candidate, token);
                            return restored.IsSuccess ? Result.Ok(restored.Value.ToList()) : Result.Fail<List<Account>>(restored.Errors);
                        }, token);
                    }), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    return unlocked.IsSuccess ? unlocked.WithSuccess(new AccountImportReadSummary(unlocked.Value.Count)
                        { Format = AccountImportFormat.EncryptedOtpHarborBackup }) : unlocked;
                }
                finally { active = false; }
            }
            if (length > MaxImportFileBytes) return ImportSizeFailure<List<Account>>();
            if (HasEncryptedBackupHeader(fileBytes.AsSpan(0, length)))
                return Result.Fail<List<Account>>(new AccountImportReadError(new(0, unsupportedCount: 1) { Format = AccountImportFormat.EncryptedOtpHarborBackup }))
                    .WithError(new AppError(AppErrorCode.ImportInvalidPayload, "Use the separate OTP Harbor backup restore workflow."));
            var content = StrictUtf8.GetString(fileBytes, 0, length);
            using var dispatcher = new AccountImportDispatcher(content, DeserializeTokens, SplitCsvRows, ValidateImportedAccounts);
            var formats = await Task.Run(dispatcher.Detect, cancellationToken);
            if (formats.Count == 0)
                return Result.Fail<List<Account>>(new AppError(TryGetUnencryptedFormat(extension, out _)
                    ? AppErrorCode.ImportInvalidPayload : AppErrorCode.ImportInvalidFile, "Unrecognized authenticator export format."));
            AccountImportFormat? selected = formats[0];
            if (formats.Count > 1)
            {
                if (chooseFormat is null)
                    return Result.Fail<List<Account>>(new AppError(AppErrorCode.ImportInvalidPayload, "Ambiguous export requires an explicit format selection."));
                selected = await chooseFormat(formats, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (selected is null) return Result.Fail<List<Account>>(new AccountImportReadCancelled());
                if (!formats.Contains(selected.Value))
                    return Result.Fail<List<Account>>(new AppError(AppErrorCode.ImportInvalidPayload, "The selected format is not a recognized candidate."));
            }
            var imported = await Task.Run(() => dispatcher.Parse(selected.Value), cancellationToken);
            if (imported.IsFailed) return imported;
            _logger.LogInformation("Account import file decoded. Format: {Format}; encrypted: {Encrypted}; account count: {AccountCount}.",
                "content-detected", false, imported.Value.Count);
            return imported;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ImportSizeLimitExceededException)
        {
            return ImportSizeFailure<List<Account>>();
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("stream import", ex);
            return Result.Fail(ExportServiceErrorMapper.MapImportError(ex));
        }
        finally
        {
            Clear(fileBytes);
        }
    }

    public async Task<Result<List<Account>>> ImportFromEncryptedStreamAsync(
        string password,
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(source);
        byte[]? passwordBytes = null;
        byte[]? keyBytes = null;
        byte[]? decryptedBytes = null;
        byte[]? fileBytes = null;

        try
        {
            (fileBytes, var fileLength) = await ReadBoundedAsync(source, cancellationToken);
            int nonceSize = VaultAesGcm.NonceSize;
            int legacyHeaderSize = MagicBytes.Length + SaltSize + nonceSize;
            int versionedHeaderSize = MagicBytes.Length + 1 + SaltSize + nonceSize;

            if (fileLength < legacyHeaderSize + VaultAesGcm.TagSize)
            {
                return Result.Fail(new AppError(AppErrorCode.ImportInvalidFile, "Encrypted import file is invalid."));
            }

            if (!fileBytes.AsSpan(0, MagicBytes.Length).SequenceEqual(MagicBytes))
            {
                return Result.Fail(new AppError(AppErrorCode.ImportInvalidFile, "Encrypted import file header is invalid."));
            }

            ExportFileFormat format = ExportFileFormat.Json;
            int offset = MagicBytes.Length;

            if (fileLength >= versionedHeaderSize + VaultAesGcm.TagSize)
            {
                var marker = fileBytes[offset];
                if (marker is (byte)ExportFileFormat.Json or (byte)ExportFileFormat.Txt or (byte)ExportFileFormat.Csv)
                {
                    format = (ExportFileFormat)marker;
                    offset += 1;
                }
            }

            var salt = fileBytes.AsSpan(offset, SaltSize);
            var nonce = fileBytes.AsSpan(offset + SaltSize, nonceSize);
            var encryptedData = fileBytes.AsSpan(offset + SaltSize + nonceSize, fileLength - offset - SaltSize - nonceSize);

            passwordBytes = Encoding.UTF8.GetBytes(password);
            keyBytes = _kdf.DeriveBytes(passwordBytes, salt, VaultAesGcm.KeySize);
            try
            {
                decryptedBytes = VaultAesGcm.Decrypt(
                    keyBytes,
                    nonce,
                    default,
                    encryptedData);
            }
            catch (CryptographicException)
            {
                _logger.LogWarning("Encrypted account import could not be authenticated.");
                return Result.Fail(new AppError(
                    AppErrorCode.ImportWrongPasswordOrTampered,
                    "Import decryption failed."));
            }

            var content = StrictUtf8.GetString(decryptedBytes);
            var imported = DeserializeTokens(content, format);
            _logger.LogInformation("Account import file decoded. Format: {Format}; encrypted: {Encrypted}; account count: {AccountCount}.",
                format, true, imported.Count);
            return Result.Ok(imported);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ImportSizeLimitExceededException)
        {
            return ImportSizeFailure<List<Account>>();
        }
        catch (Exception ex)
        {
            LogBoundaryFailure("encrypted stream import", ex);
            return Result.Fail(ExportServiceErrorMapper.MapImportError(ex));
        }
        finally
        {
            Clear(passwordBytes);
            Clear(keyBytes);
            Clear(decryptedBytes);
            Clear(fileBytes);
        }
    }

    private async Task<(byte[] Buffer, int Length)> ReadBoundedAsync(
        Stream source,
        CancellationToken cancellationToken, long maximumBytes = MaxImportFileBytes)
    {
        var buffer = new byte[Math.Min(maximumBytes + 1, 64 * 1024)];
        var totalRead = 0;
        try
        {
            while (totalRead <= maximumBytes)
            {
                if (totalRead == buffer.Length)
                {
                    var expanded = new byte[Math.Min(maximumBytes + 1, buffer.Length * 2L)];
                    buffer.CopyTo(expanded, 0);
                    Clear(buffer);
                    buffer = expanded;
                }
                var read = await source.ReadAsync(buffer.AsMemory(totalRead), cancellationToken);
                if (read == 0)
                {
                    return (buffer, totalRead);
                }

                totalRead += read;
            }

            throw new ImportSizeLimitExceededException();
        }
        catch
        {
            Clear(buffer);
            throw;
        }
    }

    private static Result<T> ImportSizeFailure<T>() => Result.Fail<T>(new AppError(
        AppErrorCode.ImportInvalidFile,
        $"Import file exceeds maximum allowed size ({MaxImportFileBytes / (1024 * 1024)} MiB)."));

    private void LogBoundaryFailure(string operation, Exception exception) =>
        _logger.LogError(
            "Export service {Operation} failed with exception type {ExceptionType}.",
            operation,
            exception.GetType().Name);

    private static void Clear(byte[]? buffer)
    {
        if (buffer is not null)
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static bool HasEncryptedBackupHeader(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith(MagicBytes)) return false;
        try
        {
            var text = StrictUtf8.GetString(data);
            return !text.Contains('|') || text.Any(value => value < 32 && value is not '\t' and not '\n' and not '\r');
        }
        catch (DecoderFallbackException) { return true; }
    }

    private static bool IsAutomaticBackup(byte[] fileBuffer, int fileLength)
    {
        var data = fileBuffer.AsMemory(0, fileLength);
        try
        {
            if (AutomaticBackupPackageV2Codec.IsContainer(data.Span))
            {
                using var stream = new MemoryStream(fileBuffer, 0, fileLength, writable: false);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                var manifest = zip.GetEntry("manifest.json");
                if (manifest is null || manifest.Length > 64 * 1024) return false;
                using var input = manifest.Open();
                var buffer = new byte[64 * 1024 + 1];
                try
                {
                    var length = 0;
                    while (length < buffer.Length)
                    {
                        var read = input.Read(buffer, length, buffer.Length - length);
                        if (read == 0) break;
                        length += read;
                    }
                    if (length > 64 * 1024) return false;
                    using var document = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 24 });
                    return document.RootElement.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String
                        && format.GetString() == AutomaticBackupPackageV2Codec.FormatIdentifier;
                }
                finally { Clear(buffer); }
            }
            using var json = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 24 });
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("format", out var marker)
                && marker.ValueKind == JsonValueKind.String && marker.GetString() == AutomaticBackupPackageV1.FormatIdentifier;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or IOException or ArgumentException) { return false; }
    }

    private sealed class ImportSizeLimitExceededException : Exception;

    private static string SerializeTokens(IEnumerable<Account> accounts, ExportFileFormat format)
    {
        return format switch
        {
            ExportFileFormat.Json => JsonSerializer.Serialize(accounts, ExportJsonContext.IEnumerableAccount),
            ExportFileFormat.Txt => BuildTxt(accounts),
            ExportFileFormat.Csv => BuildCsv(accounts),
            _ => JsonSerializer.Serialize(accounts, ExportJsonContext.IEnumerableAccount)
        };
    }

    private static List<Account> DeserializeTokens(string content, ExportFileFormat format)
    {
        content = content.TrimStart('\uFEFF');
        var parsed = format switch
        {
            ExportFileFormat.Json => ParseJson(content),
            ExportFileFormat.Txt => ParseTxt(content),
            ExportFileFormat.Csv => ParseCsv(content),
            _ => JsonSerializer.Deserialize(content, AccountJsonContext.Default.ListAccount) ?? []
        };
        return ValidateImportedAccounts(parsed);
    }

    private static List<Account> ValidateImportedAccounts(List<Account> parsed)
    {
        if (parsed.Any(account => account is null
                || !SecretValidation.IsValidBase32Secret(account.Secret)
                || !TotpConfigurationPolicy.IsSupported(account.Algorithm, account.Digits)
                || !TotpPeriodPolicy.IsSupported(account.PeriodSeconds)))
            throw new FormatException("The import contains unsupported TOTP parameters.");
        return parsed;
    }

    private static List<Account> ParseJson(string content)
    {
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        return root.ValueKind switch
        {
            JsonValueKind.Array => JsonSerializer.Deserialize(content, AccountJsonContext.Default.ListAccount) ?? [],
            JsonValueKind.Object when root.TryGetProperty("db", out _) => AegisVaultParser.Parse(root),
            JsonValueKind.Object when root.TryGetProperty("services", out _)
                || root.TryGetProperty("schemaVersion", out _) => TwoFasBackupParser.Parse(root),
            _ => throw new FormatException("The JSON import payload is unsupported.")
        };
    }

    private static string BuildCsv(IEnumerable<Account> accounts)
    {
        static string Escape(string? value)
        {
            var v = value ?? string.Empty;
            if (v.Contains('"') || v.Contains(',') || v.Contains('\n') || v.Contains('\r'))
            {
                return "\"" + v.Replace("\"", "\"\"") + "\"";
            }

            return v;
        }

        var lines = new List<string> { "id,issuer,account_name,secret,period_seconds,algorithm,digits" };
        lines.AddRange(accounts.Select(a =>
            $"{a.ID},{Escape(a.Issuer)},{Escape(a.AccountName)},{Escape(a.Secret)},{a.PeriodSeconds},{a.Algorithm},{a.Digits}"));
        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildTxt(IEnumerable<Account> accounts)
    {
        var lines = new List<string> { "issuer|account_name|secret|id|period_seconds|algorithm|digits" };
        lines.AddRange(accounts.Select(a =>
            $"{a.Issuer}|{a.AccountName}|{a.Secret}|{a.ID}|{a.PeriodSeconds}|{a.Algorithm}|{a.Digits}"));
        return string.Join(Environment.NewLine, lines);
    }

    private static List<Account> ParseTxt(string content)
    {
        var result = new List<Account>();
        var lines = content
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !string.IsNullOrWhiteSpace(line)
                && !line.TrimStart().StartsWith('#'))
            .ToArray();
        if (lines.Length > 0
            && lines[0].TrimStart().StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
        {
            return ParseOtpAuthLines(lines.Select(line => line.Trim()));
        }

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (index == 0
                && (line.Equals(
                        "issuer|account_name|secret|id",
                        StringComparison.OrdinalIgnoreCase)
                    || line.Equals(
                        "issuer|account_name|secret|id|period_seconds",
                        StringComparison.OrdinalIgnoreCase)
                    || line.Equals("issuer|account_name|secret|id|period_seconds|algorithm|digits", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var parts = line.Split('|');
            if (parts.Length is not (3 or 4 or 5 or 7))
                throw new FormatException("The text import contains a malformed account row.");

            var issuer = parts[0];
            var accountName = string.IsNullOrWhiteSpace(parts[1]) ? null : parts[1];
            var secret = parts[2];
            var id = parts.Length >= 4 && Guid.TryParse(parts[3], out var parsedId) ? parsedId : Guid.NewGuid();
            var periodSeconds = ParsePeriod(parts.Length >= 5 ? parts[4] : null);
            result.Add(new Account(id, issuer, secret, accountName, periodSeconds,
                algorithm: parts.Length == 7 ? parts[5] : TotpConfigurationPolicy.DefaultAlgorithm,
                digits: parts.Length == 7 ? ParseDigits(parts[6]) : TotpConfigurationPolicy.DefaultDigits));
        }

        return result;
    }

    private static List<Account> ParseOtpAuthLines(IEnumerable<string> lines)
    {
        var result = new List<Account>();
        foreach (var line in lines)
        {
            if (!line.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("The text import mixes incompatible account formats.");

            var parsed = OtpauthParser.Parse(line);
            if (!OtpAuthSupportPolicy.TryResolveSupportedIdentity(
                    parsed,
                    out var issuer,
                    out var accountName))
            {
                throw new FormatException("The text import contains unsupported TOTP parameters.");
            }

            result.Add(new Account(
                Guid.NewGuid(),
                issuer,
                parsed.SecretBase32,
                EmptyToNull(accountName),
                parsed.Period, algorithm: parsed.Algorithm, digits: parsed.Digits));
        }

        return result;
    }

    private static string? EmptyToNull(string value) => value.Length == 0 ? null : value;

    private static List<Account> ParseCsv(string content)
    {
        var result = new List<Account>();
        var rows = SplitCsvRows(content);
        if (rows.Count == 0) return result;

        var header = rows[0];
        if (header.Count is not (4 or 5 or 7)
            || !header[0].Equals("id", StringComparison.OrdinalIgnoreCase)
            || !header[1].Equals("issuer", StringComparison.OrdinalIgnoreCase)
            || !header[2].Equals("account_name", StringComparison.OrdinalIgnoreCase)
            || !header[3].Equals("secret", StringComparison.OrdinalIgnoreCase)
            || header.Count >= 5
            && !header[4].Equals("period_seconds", StringComparison.OrdinalIgnoreCase)
            || header.Count == 7 && (!header[5].Equals("algorithm", StringComparison.OrdinalIgnoreCase)
                || !header[6].Equals("digits", StringComparison.OrdinalIgnoreCase)))
        {
            throw new FormatException("The CSV import header is invalid.");
        }

        for (var i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Count != header.Count)
                throw new FormatException("The CSV import contains a malformed account row.");

            var id = Guid.TryParse(row[0], out var parsedId) ? parsedId : Guid.NewGuid();
            var issuer = row[1];
            var accountName = string.IsNullOrWhiteSpace(row[2]) ? null : row[2];
            var secret = row[3];
            var periodSeconds = ParsePeriod(row.Count >= 5 ? row[4] : null);
            result.Add(new Account(id, issuer, secret, accountName, periodSeconds,
                algorithm: row.Count == 7 ? row[5] : TotpConfigurationPolicy.DefaultAlgorithm,
                digits: row.Count == 7 ? ParseDigits(row[6]) : TotpConfigurationPolicy.DefaultDigits));
        }

        return result;
    }

    private static int ParseDigits(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var digits)
            ? digits : 0;

    private static int ParsePeriod(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? TotpPeriodPolicy.DefaultSeconds
            : int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var periodSeconds)
                ? periodSeconds
                : 0;

    private static List<List<string>> SplitCsvRows(string content)
    {
        var rows = new List<List<string>>();
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var quoteClosed = false;

        void CompleteField()
        {
            values.Add(current.ToString());
            current.Clear();
            quoteClosed = false;
        }

        void CompleteRow()
        {
            var hasRowSyntax = current.Length > 0 || values.Count > 0 || quoteClosed;
            CompleteField();
            if (hasRowSyntax) rows.Add([.. values]);
            values.Clear();
        }

        for (var index = 0; index < content.Length; index++)
        {
            var c = content[index];
            if (c == '"')
            {
                if (inQuotes && index + 1 < content.Length && content[index + 1] == '"')
                {
                    current.Append('"');
                    index++;
                    continue;
                }

                if (inQuotes)
                {
                    inQuotes = false;
                    quoteClosed = true;
                    continue;
                }

                if (current.Length > 0 || quoteClosed)
                    throw new FormatException("The CSV import contains an invalid quote.");
                inQuotes = true;
                continue;
            }

            if (inQuotes)
            {
                current.Append(c);
                continue;
            }

            if (c == ',')
            {
                CompleteField();
                continue;
            }

            if (c is '\r' or '\n')
            {
                CompleteRow();
                if (c == '\r' && index + 1 < content.Length && content[index + 1] == '\n')
                    index++;
                continue;
            }

            if (quoteClosed)
                throw new FormatException("The CSV import contains characters after a closing quote.");
            current.Append(c);
        }

        if (inQuotes)
            throw new FormatException("The CSV import contains an unterminated quote.");
        if (current.Length > 0 || values.Count > 0 || quoteClosed)
            CompleteRow();
        return rows;
    }

    private static bool TryGetUnencryptedFormat(string extension, out ExportFileFormat format)
        => UnencryptedImportFormats.TryGetValue(extension, out format);

    private static Result ValidateImportFileSize(string filePath)
    {
        var info = new FileInfo(filePath);
        if (info.Exists && info.Length > MaxImportFileBytes)
        {
            return Result.Fail(new AppError(
                AppErrorCode.ImportInvalidFile,
                $"Import file exceeds maximum allowed size ({MaxImportFileBytes / (1024 * 1024)} MiB)."));
        }

        return Result.Ok();
    }
}
