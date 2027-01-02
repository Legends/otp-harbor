using Microsoft.Extensions.Logging;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Services;

namespace TOTP.Infrastructure.Sync;

/// <summary>Creates a password-recoverable checkpoint before the first format change.</summary>
public sealed class SyncRecovery(
    string vaultPath, AutomaticBackupSnapshotService snapshots, IVaultService vault,
    IPlatformFileSecurity files, ILogger<SyncRecovery> logger)
{
    private readonly string _checkpoint = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(vaultPath))!,
        "pre-sync-recovery.otphbackup");

    internal string? RecoveryFile => File.Exists(_checkpoint) ? _checkpoint : null;

    internal async Task<bool> CreateVerifiedAsync(AccountVaultSnapshot expected, string password, CancellationToken token)
    {
        var directory = Path.GetDirectoryName(_checkpoint)!;
        var stage = _checkpoint + $".{Guid.NewGuid():N}.tmp";
        var created = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var package = await snapshots.CreateRecoveryAsync(vault, expected.Revision is null, token);
            if (package.IsFailed) return false;
            using var snapshot = package.Value;
            Directory.CreateDirectory(directory);
            files.RestrictDirectoryToCurrentUser(directory);
            await using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                created = true;
                await output.WriteAsync(snapshot.Payload, token);
                output.Flush(flushToDisk: true);
            }
            files.RestrictFileToCurrentUser(stage);
            await using (var input = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var restored = await snapshots.ReadAccountsAsync(input, password, token);
                if (restored.IsFailed || restored.Value.Count != expected.Accounts.Count) return false;
                var byId = restored.Value.ToDictionary(account => account.ID);
                if (!expected.Accounts.All(account => byId.TryGetValue(account.ID, out var copy)
                    && VaultSyncHistory.SameContent(account, copy)))
                    return false;
            }
            token.ThrowIfCancellationRequested();
            // Keep a single private checkpoint. Only a verified, flushed copy can replace the prior one.
            File.Move(stage, _checkpoint, overwrite: true);
            created = false;
            files.RestrictFileToCurrentUser(_checkpoint);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Sync recovery checkpoint failed. failure_type={FailureType}", ex.GetType().Name);
            return false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(stage); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A failed cleanup can leave only an unpublished encrypted package.
                    logger.LogWarning("Sync recovery cleanup failed. failure_type={FailureType}", ex.GetType().Name);
                }
            }
        }
    }
}
