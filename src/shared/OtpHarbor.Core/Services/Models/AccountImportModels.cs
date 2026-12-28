using TOTP.Core.Models;

namespace TOTP.Core.Services.Models;

public enum AccountImportStatus
{
    Completed,
    Cancelled,
    InvalidTargets,
    ExistingAccountsUnavailable,
    RecoveryBackupFailed
}

public enum AccountImportConflictAction
{
    Skip,
    Replace,
    KeepBoth
}

public sealed record AccountImportConflict(
    int ImportIndex,
    string CurrentIssuer,
    string CurrentAccountName,
    string BackupIssuer,
    string BackupAccountName,
    bool IssuerChanged,
    bool AccountNameChanged,
    bool SecretChanged,
    bool PeriodChanged,
    bool FavoriteChanged = false,
    bool GroupMembershipChanged = false,
    bool AlgorithmChanged = false,
    bool DigitsChanged = false);

public sealed record AccountImportConflictResolution(
    int ImportIndex,
    AccountImportConflictAction Action);

public sealed record AccountImportResolution(
    IReadOnlyList<AccountImportConflictResolution> Conflicts);

public sealed record NewVaultRestorePlan(IReadOnlyList<Account> Accounts, int ExactDuplicates, int OtherDuplicates)
{
    public AccountImportOutcome IncludeSkippedEntries(AccountImportOutcome outcome) => outcome with
    {
        Skipped = outcome.Skipped + ExactDuplicates + OtherDuplicates,
        Unchanged = outcome.Unchanged + ExactDuplicates,
        SkippedDuplicateEntries = outcome.SkippedDuplicateEntries + OtherDuplicates
    };
}

public sealed record AccountImportPreview(
    int TotalCount,
    int ConflictCount,
    ImportConflictStrategy ConflictStrategy)
{
    public IReadOnlyList<AccountImportEntryPreview> Entries { get; init; } = [];
    public int NewCount { get; init; }
    public int InputDuplicateCount { get; init; }

    public int UnchangedCount { get; init; }

    public IReadOnlyList<AccountImportConflict> ChangedConflicts { get; init; } = [];

    public int ChangedConflictCount => ChangedConflicts.Count;
}

public sealed record AccountImportEntryPreview(string Issuer, string? AccountName, string Algorithm, int Digits, int PeriodSeconds)
{
    public int ImportIndex { get; init; } = -1;
    public AccountImportEntryPreview? Existing { get; init; }
    public bool ExistingIsFromExport { get; init; }
}

public sealed record AccountImportOutcome(
    AccountImportStatus Status,
    int Added = 0,
    int Replaced = 0,
    int Skipped = 0,
    int Failed = 0)
{
    // Added and Skipped retain their inclusive totals for existing callers.
    public int KeptBoth { get; init; }
    public int Unchanged { get; init; }
    public int SkippedDuplicateEntries { get; init; }
    public int SkippedExistingConflicts { get; init; }
    public int SkippedByReview { get; init; }
}
