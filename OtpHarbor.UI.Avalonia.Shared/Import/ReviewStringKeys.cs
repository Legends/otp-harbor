using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Shared.Import;

public static class ReviewStringKeys
{
    public const string Breadcrumb = global::TOTP.Localization.CommonStringKeys.ImportReviewBreadcrumb;
    public const string ImportNewOne = global::TOTP.Localization.CommonStringKeys.ImportReviewImportNewOne;
    public const string ImportNewMany = global::TOTP.Localization.CommonStringKeys.ImportReviewImportNewMany;
    public const string ImportWithFileDuplicates = global::TOTP.Localization.CommonStringKeys.ImportReviewImportWithFileDuplicates;
    public const string OnlyDuplicates = global::TOTP.Localization.CommonStringKeys.ImportReviewOnlyDuplicates;
    public const string Title = global::TOTP.Localization.CommonStringKeys.ImportReviewTitle;
    public const string Description = global::TOTP.Localization.CommonStringKeys.ImportReviewDescription;
    public const string Summary = global::TOTP.Localization.CommonStringKeys.ImportReviewSummary;
    public const string Total = global::TOTP.Localization.CommonStringKeys.ImportReviewTotal;
    public const string Ready = global::TOTP.Localization.CommonStringKeys.ImportReviewReady;
    public const string Conflicts = global::TOTP.Localization.CommonStringKeys.ImportReviewConflicts;
    public const string Duplicates = global::TOTP.Localization.CommonStringKeys.ImportReviewDuplicates;
    public const string Unsupported = global::TOTP.Localization.CommonStringKeys.ImportReviewUnsupported;
    public const string Invalid = global::TOTP.Localization.CommonStringKeys.ImportReviewInvalid;
    public const string All = global::TOTP.Localization.CommonStringKeys.ImportReviewAll;
    public const string ImportCount = global::TOTP.Localization.CommonStringKeys.ImportReviewImportCount;
    public const string ImportOne = global::TOTP.Localization.CommonStringKeys.ImportReviewImportOne;
    public const string Unresolved = global::TOTP.Localization.CommonStringKeys.ImportReviewUnresolved;
    public const string UnresolvedOne = global::TOTP.Localization.CommonStringKeys.ImportReviewUnresolvedOne;
    public const string CompareAlgorithm = global::TOTP.Localization.CommonStringKeys.ImportReviewCompareAlgorithm;
    public const string CompareDigits = global::TOTP.Localization.CommonStringKeys.ImportReviewCompareDigits;
    public const string ComparePeriod = global::TOTP.Localization.CommonStringKeys.ImportReviewComparePeriod;
    public const string PeriodValue = global::TOTP.Localization.CommonStringKeys.ImportReviewPeriodValue;
    public const string ReplaceHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewReplaceHelp;
    public const string KeepBothHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewKeepBothHelp;
    public const string SkipHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewSkipHelp;
    public const string SkipEntryHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewSkipEntryHelp;
    public const string Excluded = global::TOTP.Localization.CommonStringKeys.ImportReviewExcluded;
    public const string ApplyToAll = global::TOTP.Localization.CommonStringKeys.ImportReviewApplyToAll;
    public const string BulkHint = global::TOTP.Localization.CommonStringKeys.ImportReviewBulkHint;
    public const string KeepExisting = global::TOTP.Localization.CommonStringKeys.ImportReviewKeepExisting;
    public const string Search = global::TOTP.Localization.CommonStringKeys.ImportReviewSearch;
    public const string Filter = global::TOTP.Localization.CommonStringKeys.ImportReviewFilter;
    public const string Apply = global::TOTP.Localization.CommonStringKeys.ImportReviewApply;
    public const string Back = global::TOTP.Localization.CommonStringKeys.ImportReviewBack;
    public const string Cancel = global::TOTP.Localization.CommonStringKeys.ImportReviewCancel;
    public const string Account = global::TOTP.Localization.CommonStringKeys.ImportReviewAccount;
    public const string Issue = global::TOTP.Localization.CommonStringKeys.ImportReviewIssue;
    public const string Existing = global::TOTP.Localization.CommonStringKeys.ImportReviewExisting;
    public const string Incoming = global::TOTP.Localization.CommonStringKeys.ImportReviewIncoming;
    public const string Action = global::TOTP.Localization.CommonStringKeys.ImportReviewAction;
    public const string NoResults = global::TOTP.Localization.CommonStringKeys.ImportReviewNoResults;
    public const string CategoryCount = global::TOTP.Localization.CommonStringKeys.ImportReviewCategoryCount;
    public const string Identity = global::TOTP.Localization.CommonStringKeys.ImportReviewIdentity;
    public const string Parameters = global::TOTP.Localization.CommonStringKeys.ImportReviewParameters;
    public const string ExistingParameters = "ImportReviewExistingParameters";
    public const string NoExisting = global::TOTP.Localization.CommonStringKeys.ImportReviewNoExisting;
    public const string ExactDuplicate = global::TOTP.Localization.CommonStringKeys.ImportReviewExactDuplicate;
    public const string NewAccount = global::TOTP.Localization.CommonStringKeys.ImportReviewNewAccount;
    public const string SecretDiffers = global::TOTP.Localization.CommonStringKeys.ImportReviewSecretDiffers;
    public const string LabelDiffers = global::TOTP.Localization.CommonStringKeys.ImportReviewLabelDiffers;
    public const string IssuerDiffers = global::TOTP.Localization.CommonStringKeys.ImportReviewIssuerDiffers;
    public const string AccountNameDiffers = global::TOTP.Localization.CommonStringKeys.ImportReviewAccountNameDiffers;
    public const string ParametersDiffer = global::TOTP.Localization.CommonStringKeys.ImportReviewParametersDiffer;
    public const string SecretDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewSecretDescription;
    public const string ChangeDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewChangeDescription;
    public const string DuplicateDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewDuplicateDescription;
    public const string ReadyDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewReadyDescription;
    public const string ChooseAction = global::TOTP.Localization.CommonStringKeys.ImportReviewChooseAction;
    public const string Replace = global::TOTP.Localization.CommonStringKeys.ImportReviewReplace;
    public const string KeepBoth = global::TOTP.Localization.CommonStringKeys.ImportReviewKeepBoth;
    public const string Skip = global::TOTP.Localization.CommonStringKeys.ImportReviewSkip;
    public const string Add = global::TOTP.Localization.CommonStringKeys.ImportReviewAdd;
    public const string Steps = global::TOTP.Localization.CommonStringKeys.ImportReviewSteps;
    public const string BackupChoicesHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewBackupChoicesHelp;
    public const string ChoicesHelp = global::TOTP.Localization.CommonStringKeys.ImportReviewChoicesHelp;
    public const string ExcludedNonOtp = global::TOTP.Localization.CommonStringKeys.ImportReviewExcludedNonOtp;
    public const string ExcludedTrashed = global::TOTP.Localization.CommonStringKeys.ImportReviewExcludedTrashed;
    public const string Changes = global::TOTP.Localization.CommonStringKeys.ImportReviewChanges;
    public const string FieldIssuer = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldIssuer;
    public const string FieldAccount = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldAccount;
    public const string FieldSecret = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldSecret;
    public const string FieldAlgorithm = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldAlgorithm;
    public const string FieldDigits = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldDigits;
    public const string FieldPeriod = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldPeriod;
    public const string FieldFavorite = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldFavorite;
    public const string FieldGroups = global::TOTP.Localization.CommonStringKeys.ImportReviewFieldGroups;
    public const string StepSource = global::TOTP.Localization.CommonStringKeys.ImportReviewStepSource;
    public const string StepExport = global::TOTP.Localization.CommonStringKeys.ImportReviewStepExport;
    public const string StepReview = global::TOTP.Localization.CommonStringKeys.ImportReviewStepReview;
    public const string StepImport = global::TOTP.Localization.CommonStringKeys.ImportReviewStepImport;
    public const string EarlierExport = global::TOTP.Localization.CommonStringKeys.ImportReviewEarlierExport;
    public const string EarlierDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewEarlierDescription;
    public const string NewVaultBackupTitle = global::TOTP.Localization.CommonStringKeys.ImportReviewNewVaultBackupTitle;
    public const string NewVaultBackupDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewNewVaultBackupDescription;
    public const string EarlierBackupMatch = global::TOTP.Localization.CommonStringKeys.ImportReviewEarlierBackupMatch;
    public const string EarlierBackupMatchDescription = global::TOTP.Localization.CommonStringKeys.ImportReviewEarlierBackupMatchDescription;
    public static string Category(ImportReviewCategory category) => category switch
    {
        ImportReviewCategory.All => All, ImportReviewCategory.Ready => Ready, ImportReviewCategory.Conflicts => Conflicts,
        ImportReviewCategory.Duplicates => Duplicates, ImportReviewCategory.Unsupported => Unsupported, _ => Invalid
    };
    public static string ActionKey(AccountImportConflictAction action) => action switch
    {
        AccountImportConflictAction.Replace => Replace, AccountImportConflictAction.KeepBoth => KeepBoth, _ => Skip
    };
    public static IReadOnlyList<string> AllKeys { get; } =
    [
        ExcludedTrashed, BackupChoicesHelp, ImportNewOne, ImportNewMany, ImportWithFileDuplicates, OnlyDuplicates, EarlierExport, EarlierDescription,
        NewVaultBackupTitle, NewVaultBackupDescription, EarlierBackupMatch, EarlierBackupMatchDescription,
        StepSource, StepExport, StepReview, StepImport, ExcludedNonOtp, Changes, FieldIssuer, FieldAccount, FieldSecret,
        FieldAlgorithm, FieldDigits, FieldPeriod, FieldFavorite, FieldGroups, Breadcrumb, Title, Description, Summary, Total,
        Ready, Conflicts, Duplicates, Unsupported, Invalid, All, ImportCount, ImportOne, Unresolved, UnresolvedOne,
        Excluded, ApplyToAll, BulkHint, KeepExisting, Search, Filter, Apply, Back, Cancel, Account, Issue, Existing, Incoming,
        Action, NoResults, CategoryCount, Identity, Parameters, ExistingParameters, NoExisting, ExactDuplicate, NewAccount,
        SecretDiffers, LabelDiffers, IssuerDiffers, AccountNameDiffers, ParametersDiffer, SecretDescription, ChangeDescription,
        DuplicateDescription, ReadyDescription, ChooseAction, Replace, KeepBoth, Skip, Add, Steps, ChoicesHelp,
        CompareAlgorithm, CompareDigits, ComparePeriod, PeriodValue, ReplaceHelp, KeepBothHelp, SkipHelp, SkipEntryHelp
    ];
}
