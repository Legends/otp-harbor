using FluentResults;
using TOTP.Core.Models;
using TOTP.Core.Services.Models;

namespace TOTP.Core.Services.Interfaces;

public interface IAccountImportService
{
    /// <summary>Previews a decoded backup against an empty vault without reading or writing vault state.</summary>
    Task<Result<AccountImportPreview>> PreviewNewVaultRestoreAsync(
        IReadOnlyList<Account> importedAccounts,
        CancellationToken cancellationToken = default);

    /// <summary>Applies reviewed backup-entry choices without accessing an active vault.</summary>
    Task<Result<NewVaultRestorePlan>> PrepareNewVaultRestoreAsync(
        IReadOnlyList<Account> importedAccounts,
        AccountImportResolution resolution,
        CancellationToken cancellationToken = default);

    Task<Result<AccountImportOutcome>> ImportAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy conflictStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>> confirmAsync,
        CancellationToken cancellationToken = default);

    Task<Result<AccountImportOutcome>> ImportWithConflictResolutionAsync(
        IReadOnlyList<Account> importedAccounts,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolveAsync,
        CancellationToken cancellationToken = default);

    Task<Result<AccountImportOutcome>> RestoreBackupAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy conflictStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>> confirmAsync,
        CancellationToken cancellationToken = default);

    Task<Result<AccountImportOutcome>> RestoreBackupWithConflictResolutionAsync(
        IReadOnlyList<Account> importedAccounts,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolveAsync,
        CancellationToken cancellationToken = default);
}
