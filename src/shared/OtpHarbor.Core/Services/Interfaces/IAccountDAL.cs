using FluentResults;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TOTP.Core.Models;

namespace TOTP.Core.Services.Interfaces;

public interface IAccountDAL : IDisposable
{
    Task<Result<List<Account>>> GetAllAsync();
    Task<Result<AccountVaultSnapshot>> ReadSnapshotAsync();
    /// <summary>Returns false on a stale snapshot and preserves the current vault.</summary>
    Task<Result<bool>> ReplaceIfUnchangedAsync(AccountVaultSnapshot expected, IReadOnlyCollection<Account> accounts);
    /// <summary>Atomically enroll, apply a reviewed merge, or revoke the current pair.</summary>
    Task<Result<bool>> CommitSyncAsync(AccountVaultSnapshot expected, IReadOnlyCollection<Account> accounts, VaultSyncHistory history, CancellationToken cancellationToken = default);
    Task<Result> AddNewAsync(Account newItem);
    Task<Result> CommitImportAsync(IReadOnlyCollection<Account> accounts);
    Task<Result> UpdateAsync(Account updated);
    Task<Result> SaveFavoritesAsync(IReadOnlyCollection<Guid> accountIds);
    Task<Result> SaveGroupAsync(AccountGroup group, IReadOnlyCollection<Guid> accountIds);
    Task<Result> DeleteGroupAsync(Guid groupId);
    Task<Result> DeleteAsync(Account otp);
    Task<Result> BackupOtpEntriesStorageFileAsync();
    // Added for professional key rotation
    Task<Result> ReEncryptStorageAsync();
}
