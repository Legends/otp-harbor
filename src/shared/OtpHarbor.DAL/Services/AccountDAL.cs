using FluentResults;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using TOTP.Core.Common;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.DAL.Common;
using TOTP.DAL.Storage;

namespace TOTP.DAL.Services;

public sealed class AccountDAL : IAccountDAL
{
    private readonly string _secretsPath;
    private readonly string _authorizationEnvelopePath;
    private readonly IVaultService _vaultService;
    private readonly ILogger<AccountDAL> _logger;
    private readonly IPlatformFileSecurity _fileSecurity;
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private readonly ISyncIdentity? _identity;

    public AccountDAL(
        ILogger<AccountDAL> logger,
        IVaultService vaultService,
        string storageFilePath,
        IPlatformFileSecurity fileSecurity,
        string? authorizationEnvelopePath = null, ISyncIdentity? identity = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _vaultService = vaultService ?? throw new ArgumentNullException(nameof(vaultService));
        _identity = identity;
        _fileSecurity = fileSecurity ?? throw new ArgumentNullException(nameof(fileSecurity));

        if (string.IsNullOrWhiteSpace(storageFilePath))
            throw new ArgumentException("Path required.", nameof(storageFilePath));

        _secretsPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(storageFilePath));
        _authorizationEnvelopePath = Path.GetFullPath(authorizationEnvelopePath
            ?? Path.Combine(Path.GetDirectoryName(_secretsPath)!, StringsConstants.AuthorizationEnvelopeFileName));
    }

    public async Task<Result<List<Account>>> GetAllAsync()
    {
        var result = await ReadAccountsWithLockAsync(includeRevision: false).ConfigureAwait(false);
        return result.Map(snapshot => snapshot.Accounts);
    }

    public async Task<Result<AccountVaultSnapshot>> ReadSnapshotAsync()
    {
        var result = await ReadAccountsWithLockAsync(includeRevision: true).ConfigureAwait(false);
        return result.Map(snapshot => new AccountVaultSnapshot(snapshot.Accounts.AsReadOnly(), snapshot.Revision, snapshot.History,
            snapshot.RequiresReview));
    }

    private async Task<Result<(List<Account> Accounts, string? Revision, VaultSyncHistory? History, bool RequiresReview)>> ReadAccountsWithLockAsync(bool includeRevision)
    {
        await _semaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            return Result.Ok(await ReadAccountsAsync(includeRevision).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load accounts.");
            return Result.Fail(AccountDalErrorMapper.MapReadError(ex));
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<Result> ExportEncryptedAsync(string targetPath)
    {
        await _semaphore.WaitAsync();
        byte[]? blob = null;
        try
        {
            targetPath = Path.GetFullPath(targetPath);
            var (accounts, _, history, _) = await ReadAccountsAsync(includeRevision: false);
            var activeVault = string.Equals(targetPath, _secretsPath, StringComparison.OrdinalIgnoreCase);
            var updated = activeVault && history is not null ? history with { Generation = Guid.NewGuid() } : null;
            blob = _vaultService.EncryptVault(accounts, updated);
            var targetDirectory = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory))
            {
                throw new DirectoryNotFoundException("The export directory was not found.");
            }

            if (activeVault)
                await CommitVaultAsync(blob, history, updated, false, CancellationToken.None);
            else
                await CommitEncryptedBlobAsync(targetPath, blob);

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export failed to {Path}", targetPath);
            return Result.Fail(AccountDalErrorMapper.MapExportError(ex));
        }
        finally
        {
            if (blob is not null) CryptographicOperations.ZeroMemory(blob);
            _semaphore.Release();
        }
    }

    private async Task<(List<Account> Accounts, string? Revision, VaultSyncHistory? History, bool RequiresReview)> ReadAccountsAsync(bool includeRevision)
    {
        if (!File.Exists(_secretsPath))
            return ([], null, null, false);

        SecureStorageDirectory();
        _fileSecurity.RestrictFileToCurrentUser(_secretsPath);
        byte[] blob = await File.ReadAllBytesAsync(_secretsPath).ConfigureAwait(false);
        try
        {
            return await DecryptAndMigrateLegacyVaultAsync(blob, includeRevision).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }

    private async Task<(List<Account> Accounts, string? Revision, VaultSyncHistory? History, bool RequiresReview)> DecryptAndMigrateLegacyVaultAsync(
        byte[] blob, bool includeRevision)
    {
        var (accounts, history) = await Task.Run(() => _vaultService.ReadVault(blob)).ConfigureAwait(false);
        if (!HasVaultHeader(blob, "TVLT"u8))
            return (accounts, includeRevision ? ComputeRevision(blob) : null, history,
                includeRevision && !await CheckWitnessAsync(history).ConfigureAwait(false));

        byte[]? migrated = null;
        try
        {
            await VerifyFileBytesAsync(_secretsPath, blob).ConfigureAwait(false);
            migrated = await Task.Run(() => _vaultService.EncryptVault(accounts)).ConfigureAwait(false);
            if (!HasVaultHeader(migrated, "TVL2"u8))
                throw new InvalidDataException("The legacy vault migration did not produce a current-format vault.");
            await CommitEncryptedBlobAsync(_secretsPath, migrated).ConfigureAwait(false);
            return (accounts, includeRevision ? ComputeRevision(migrated) : null, null, false);
        }
        finally
        {
            if (migrated is not null) CryptographicOperations.ZeroMemory(migrated);
        }
    }

    private async Task<bool> CheckWitnessAsync(VaultSyncHistory? history)
    {
        if (history is null or { Revoked: true } || _identity is null) return true;
        try
        {
            var witness = await _identity.ReadWitnessAsync(history.PairId).ConfigureAwait(false);
            if (witness is null || (witness.Current != history.Generation && witness.Pending != history.Generation))
                return false;
            if (witness.Pending is not null)
                await _identity.WriteWitnessAsync(history.PairId, new(history.Generation, null)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Sync witness check failed. failure_type={FailureType}", ex.GetType().Name);
            return false;
        }
    }

    private async Task CommitVaultAsync(byte[] blob, VaultSyncHistory? before, VaultSyncHistory? after,
        bool requireWitness, CancellationToken token)
    {
        var track = _identity is not null && after is { Revoked: false };
        if (track && !await CheckWitnessAsync(before).ConfigureAwait(false))
        {
            if (requireWitness) throw new InvalidDataException("Review the sync generation before writing.");
            track = false;
        }

        if (track)
        {
            try
            {
                await _identity!.WriteWitnessAsync(after!.PairId, new(before?.Generation ?? Guid.Empty, after.Generation))
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (!requireWitness)
            {
                // Local edits remain available. A missing or divergent witness suspends sync.
                _logger.LogWarning("Sync witness update failed. failure_type={FailureType}", ex.GetType().Name);
                track = false;
            }
        }

        await CommitEncryptedBlobAsync(_secretsPath, blob, token).ConfigureAwait(false);
        if (!track) return;
        try
        {
            await _identity!.WriteWitnessAsync(after!.PairId, new(after.Generation, null)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The pending generation still identifies the committed file. Reconcile on the next read.
            _logger.LogWarning("Sync witness finalization failed. failure_type={FailureType}", ex.GetType().Name);
        }
    }

    private static bool HasVaultHeader(ReadOnlySpan<byte> blob, ReadOnlySpan<byte> header) =>
        blob.Length >= header.Length && blob[..header.Length].SequenceEqual(header);

    private static string ComputeRevision(ReadOnlySpan<byte> encryptedVault)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(encryptedVault, digest);
        return Convert.ToHexString(digest);
    }

    private async Task<bool> MatchesCurrentRevisionAsync(string? expected)
    {
        if (!File.Exists(_secretsPath)) return expected is null;
        if (expected is null) return false;

        var digest = await ComputeFileHashAsync(_secretsPath).ConfigureAwait(false);
        try
        {
            return string.Equals(expected, Convert.ToHexString(digest), StringComparison.Ordinal);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    public async Task<Result> AddNewAsync(Account newItem) =>
        await ExecuteWriteAsync(list => list.Add(newItem), AppErrorCode.OtpCreateFailed, "Failed to create OTP entry.");

    public async Task<Result> CommitImportAsync(IReadOnlyCollection<Account> accounts)
    {
        var result = await ReplaceAccountsAsync(accounts, expected: null).ConfigureAwait(false);
        return result.ToResult();
    }

    public Task<Result<bool>> ReplaceIfUnchangedAsync(AccountVaultSnapshot expected, IReadOnlyCollection<Account> accounts)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return ReplaceAccountsAsync(accounts, expected);
    }

    public Task<Result<bool>> CommitSyncAsync(
        AccountVaultSnapshot expected, IReadOnlyCollection<Account> accounts, VaultSyncHistory history,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(history);
        return ReplaceAccountsAsync(accounts, expected, history, cancellationToken);
    }

    private async Task<Result<bool>> ReplaceAccountsAsync(
        IReadOnlyCollection<Account> accounts, AccountVaultSnapshot? expected, VaultSyncHistory? sync = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        await _semaphore.WaitAsync().ConfigureAwait(false);
        byte[]? blob = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (expected is not null && !await MatchesCurrentRevisionAsync(expected.Revision).ConfigureAwait(false))
                return Result.Ok(false);

            var snapshot = accounts.ToList();
            var (current, _, history, _) = await ReadAccountsAsync(includeRevision: false).ConfigureAwait(false);
            var syncCommit = sync is not null;
            if (sync is not null)
            {
                if (!sync.CanReplace(history, current, snapshot))
                    return Result.Fail(new AppError(AppErrorCode.OtpUpdateFailed, "Invalid sync transaction."));
                if (history is null && File.Exists(_secretsPath))
                {
                    await BackupCurrentVaultAsync().ConfigureAwait(false);
                    if (!await MatchesCurrentRevisionAsync(expected!.Revision).ConfigureAwait(false))
                        return Result.Ok(false);
                }
            }
            else
            {
                sync = history?.ApplyLocalChanges(current, snapshot);
            }

            if (sync is not null) sync = sync with { Generation = Guid.NewGuid() };
            blob = await Task.Run(() => _vaultService.EncryptVault(snapshot, sync)).ConfigureAwait(false);

            SecureStorageDirectory();
            await CommitVaultAsync(blob, history, sync, syncCommit && sync is { Revoked: false },
                cancellationToken).ConfigureAwait(false);
            return Result.Ok(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Atomic account replacement failed.");
            return Result.Fail(AccountDalErrorMapper.MapWriteError(
                ex,
                expected is null ? AppErrorCode.OtpCreateFailed : AppErrorCode.OtpUpdateFailed,
                expected is null ? "Failed to commit imported OTP entries." : "Failed to replace vault accounts."));
        }
        finally
        {
            if (blob is not null) CryptographicOperations.ZeroMemory(blob);
            _semaphore.Release();
        }
    }

    public async Task<Result> UpdateAsync(Account updated) =>
        await ExecuteWriteAsync(list =>
        {
            var idx = list.FindIndex(x => x.ID == updated.ID);
            if (idx != -1)
            {
                list[idx] = updated;
            }
        }, AppErrorCode.OtpUpdateFailed, "Failed to update OTP entry.");

    public async Task<Result> SaveFavoritesAsync(IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var selectedIds = accountIds.ToHashSet();
        return await ExecuteWriteAsync(list =>
        {
            if (!list.Any(account => selectedIds.Contains(account.ID)))
                throw new InvalidOperationException("No selected favorite account is available.");

            for (var index = 0; index < list.Count; index++)
            {
                var account = list[index];
                var isFavorite = selectedIds.Contains(account.ID);
                if (account.IsFavorite != isFavorite)
                    list[index] = account.WithFavorite(isFavorite);
            }
        }, AppErrorCode.OtpUpdateFailed, "Failed to save favorite accounts.");
    }

    public async Task<Result> SaveGroupAsync(
        AccountGroup group,
        IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(accountIds);
        var selectedIds = accountIds.ToHashSet();
        return await ExecuteWriteAsync(list =>
        {
            if (!list.Any(account => selectedIds.Contains(account.ID)))
                throw new InvalidOperationException("No selected group account is available.");

            for (var index = 0; index < list.Count; index++)
            {
                var account = list[index];
                if (selectedIds.Contains(account.ID))
                {
                    list[index] = account.WithGroupMembership(group, true);
                }
                else if (account.IsInGroup(group.Id))
                {
                    list[index] = account.WithGroupMembership(group, false);
                }
            }
        }, AppErrorCode.OtpUpdateFailed, "Failed to save account group.");
    }

    public async Task<Result> DeleteGroupAsync(Guid groupId) =>
        await ExecuteWriteAsync(list =>
        {
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index].IsInGroup(groupId))
                {
                    var stored = list[index].Groups.First(group => group.Id == groupId);
                    list[index] = list[index].WithGroupMembership(stored, false);
                }
            }
        }, AppErrorCode.OtpUpdateFailed, "Failed to delete account group.");

    public async Task<Result> DeleteAsync(Account account) =>
        await ExecuteWriteAsync(list => list.RemoveAll(x => x.ID == account.ID), AppErrorCode.OtpDeleteFailed, "Failed to delete OTP entry.");

    private async Task<Result> ExecuteWriteAsync(Action<List<Account>> action, AppErrorCode operationCode, string operationMessage)
    {
        await _semaphore.WaitAsync().ConfigureAwait(false);
        byte[]? blob = null;
        try
        {
            var (list, _, history, _) = await ReadAccountsAsync(includeRevision: false).ConfigureAwait(false);
            var before = history is null ? null : list.ToArray();
            action(list);
            var updated = history is null ? null : history.ApplyLocalChanges(before!, list) with { Generation = Guid.NewGuid() };
            blob = await Task.Run(() => _vaultService.EncryptVault(list, updated))
                .ConfigureAwait(false);

            SecureStorageDirectory();
            await CommitVaultAsync(blob, history, updated, false, CancellationToken.None).ConfigureAwait(false);

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Storage operation failed.");
            return Result.Fail(AccountDalErrorMapper.MapWriteError(ex, operationCode, operationMessage));
        }
        finally
        {
            if (blob is not null) CryptographicOperations.ZeroMemory(blob);
            _semaphore.Release();
        }
    }

    public async Task<Result> ReEncryptStorageAsync() => await ExportEncryptedAsync(_secretsPath);

    public async Task<Result> BackupOtpEntriesStorageFileAsync()
    {
        await _semaphore.WaitAsync();
        try
        {
            await BackupCurrentVaultAsync().ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, nameof(BackupOtpEntriesStorageFileAsync));
            return Result.Fail(new AppError(
                AppErrorCode.OtpStorageBackupFailed,
                "Failed to create OTP storage backup.",
                ex));
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private async Task BackupCurrentVaultAsync()
    {
        if (!File.Exists(_secretsPath))
        {
            return;
        }

        var dir = Path.GetDirectoryName(_secretsPath)
            ?? throw new DirectoryNotFoundException("The OTP backup directory is unavailable.");
        var fileName = Path.GetFileName(_secretsPath);
        var latestBackupPath = Path.Combine(dir, $"{fileName}.bak1");

        SecureStorageDirectory();
        _fileSecurity.RestrictFileToCurrentUser(_secretsPath);

        if (File.Exists(latestBackupPath))
        {
            _fileSecurity.RestrictFileToCurrentUser(latestBackupPath);
            if (await AreFilesIdenticalAsync(_secretsPath, latestBackupPath))
            {
                _logger.LogInformation("Backup skipped: No changes detected in storage file.");
                return;
            }
        }

        for (var generation = 5; generation >= 2; generation--)
        {
            var sourcePath = Path.Combine(dir, $"{fileName}.bak{generation - 1}");
            if (!File.Exists(sourcePath)) continue;

            var destinationPath = Path.Combine(dir, $"{fileName}.bak{generation}");
            await CopyEncryptedFileAsync(sourcePath, destinationPath);
        }

        await CopyEncryptedFileAsync(_secretsPath, latestBackupPath);
        if (!await AreFilesIdenticalAsync(_secretsPath, latestBackupPath))
            throw new InvalidDataException("Encrypted recovery copy verification failed.");
    }

    private static async Task<bool> AreFilesIdenticalAsync(string path1, string path2)
    {
        var hash1 = await ComputeFileHashAsync(path1);
        var hash2 = await ComputeFileHashAsync(path2);
        try
        {
            return CryptographicOperations.FixedTimeEquals(hash1, hash2);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash1);
            CryptographicOperations.ZeroMemory(hash2);
        }
    }

    public void Dispose()
    {
        _semaphore.Dispose();
    }

    private void SecureStorageDirectory()
    {
        var directory = Path.GetDirectoryName(_secretsPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new DirectoryNotFoundException("The OTP storage directory is unavailable.");
        }

        Directory.CreateDirectory(directory);
        _fileSecurity.RestrictDirectoryToCurrentUser(directory);
    }

    private static void TryDeleteTemporaryFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Best effort after the primary failure has already been captured.
        }
    }

    private static string CreateStagingPath(string destinationPath) =>
        $"{destinationPath}.{Guid.NewGuid():N}.tmp";

    private async Task CommitEncryptedBlobAsync(
        string destinationPath, byte[] encryptedBlob, CancellationToken cancellationToken = default)
    {
        var tempPath = CreateStagingPath(destinationPath);
        var rollbackPath = $"{destinationPath}.{Guid.NewGuid():N}.rollback";
        var hadExistingFile = false;
        var commitCompleted = false;
        var retainRollback = false;
        byte[]? previousHash = null;
        try
        {
            if (string.Equals(destinationPath, _secretsPath, StringComparison.Ordinal)
                && File.Exists(_secretsPath))
            {
                Span<byte> existingHeader = stackalloc byte[4];
                using (var stream = new FileStream(_secretsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Read(existingHeader) == existingHeader.Length
                        && existingHeader.SequenceEqual("TVLT"u8))
                    {
                        LegacyVaultRollbackSnapshot.EnsureForFormatMigration(
                            _secretsPath, _authorizationEnvelopePath, _fileSecurity);
                    }
                }
            }

            await WriteStagingFileAsync(tempPath, encryptedBlob);
            _fileSecurity.RestrictFileToCurrentUser(tempPath);
            await VerifyFileBytesAsync(tempPath, encryptedBlob);

            hadExistingFile = File.Exists(destinationPath);
            if (hadExistingFile)
            {
                previousHash = await ComputeFileHashAsync(destinationPath);
                cancellationToken.ThrowIfCancellationRequested();
                File.Replace(tempPath, destinationPath, rollbackPath, ignoreMetadataErrors: false);
            }
            else
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(tempPath, destinationPath);
            }

            commitCompleted = true;
            _fileSecurity.RestrictFileToCurrentUser(destinationPath);
            await VerifyFileBytesAsync(destinationPath, encryptedBlob);
        }
        catch (Exception ex)
        {
            if (commitCompleted)
            {
                try
                {
                    await RollBackCommitAsync(destinationPath, rollbackPath, hadExistingFile, previousHash);
                }
                catch (Exception rollbackException)
                {
                    retainRollback = true;
                    _logger.LogCritical(rollbackException, "Failed to roll back an encrypted-vault commit.");
                    throw new AggregateException(ex, rollbackException);
                }
            }

            throw;
        }
        finally
        {
            TryDeleteTemporaryFile(tempPath);
            if (!retainRollback) TryDeleteTemporaryFile(rollbackPath);
            if (previousHash is not null) CryptographicOperations.ZeroMemory(previousHash);
        }
    }

    private async Task CopyEncryptedFileAsync(string sourcePath, string destinationPath)
    {
        _fileSecurity.RestrictFileToCurrentUser(sourcePath);
        var encryptedBlob = await File.ReadAllBytesAsync(sourcePath);
        try
        {
            await CommitEncryptedBlobAsync(destinationPath, encryptedBlob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encryptedBlob);
        }
    }

    private async Task RollBackCommitAsync(
        string destinationPath,
        string rollbackPath,
        bool hadExistingFile,
        byte[]? previousHash)
    {
        if (!hadExistingFile)
        {
            if (File.Exists(destinationPath)) File.Delete(destinationPath);
            if (File.Exists(destinationPath))
                throw new IOException("The failed encrypted-vault commit could not be removed.");
            return;
        }

        if (previousHash is null || !File.Exists(rollbackPath))
            throw new FileNotFoundException("The previous encrypted file is unavailable for rollback.");

        _fileSecurity.RestrictFileToCurrentUser(rollbackPath);
        File.Replace(rollbackPath, destinationPath, destinationBackupFileName: null, ignoreMetadataErrors: false);
        var restoredHash = await ComputeFileHashAsync(destinationPath);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(previousHash, restoredHash))
                throw new InvalidDataException("Encrypted-vault rollback verification failed.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(restoredHash);
        }
    }

    private static async Task WriteStagingFileAsync(string path, byte[] data)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(data);
        stream.Flush(flushToDisk: true);
    }

    private static async Task VerifyFileBytesAsync(string path, ReadOnlyMemory<byte> expected)
    {
        var info = new FileInfo(path);
        if (info.Length != expected.Length)
            throw new InvalidDataException("Encrypted-vault write verification failed.");

        var actual = new byte[expected.Length];
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);
            await stream.ReadExactlyAsync(actual);
            if (!CryptographicOperations.FixedTimeEquals(expected.Span, actual))
                throw new InvalidDataException("Encrypted-vault write verification failed.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actual);
        }
    }

    private static async Task<byte[]> ComputeFileHashAsync(string path)
    {
        using var hash = SHA256.Create();
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            useAsync: true);
        return await hash.ComputeHashAsync(stream);
    }
}
