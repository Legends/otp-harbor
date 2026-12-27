using System.Globalization;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Services.Models;
using TOTP.Localization;

namespace TOTP.Avalonia.Shared.Import;

public sealed record ImportResultSummary(int Added, int Updated, int KeptBoth, int Unchanged, int Skipped, int Failed)
{
    public bool IsQr { get; init; }
    public int Batch { get; init; }
    public int TotalBatches { get; init; }
    public int SkippedDuplicateEntries { get; init; }
    public int SkippedExistingConflicts { get; init; }
    public int SkippedByReview { get; init; }

    public static ImportResultSummary FromAccounts(AccountImportOutcome outcome) =>
        new(outcome.Added - outcome.KeptBoth, outcome.Replaced, outcome.KeptBoth,
            outcome.Unchanged, outcome.Skipped - outcome.Unchanged, outcome.Failed)
        {
            SkippedDuplicateEntries = outcome.SkippedDuplicateEntries,
            SkippedExistingConflicts = outcome.SkippedExistingConflicts,
            SkippedByReview = outcome.SkippedByReview
        };

    public static ImportResultSummary FromQr(QrAccountImportOutcome outcome) =>
        outcome.Status == QrAccountImportStatus.BulkImported
            ? new(outcome.AddedCount, outcome.UpdatedCount, outcome.KeptBothCount,
                outcome.DuplicateCount, outcome.SkippedCount, outcome.FailedCount)
            {
                IsQr = true, Batch = outcome.BatchIndex + 1, TotalBatches = outcome.BatchSize
            }
            : new(
                outcome.Status == QrAccountImportStatus.Added ? 1 : 0,
                outcome.Status == QrAccountImportStatus.Updated ? 1 : 0,
                outcome.Status == QrAccountImportStatus.KeptBoth ? 1 : 0,
                outcome.Status == QrAccountImportStatus.DuplicateUnchanged ? 1 : 0,
                outcome.Status == QrAccountImportStatus.Skipped ? 1 : 0,
                0) { IsQr = true };
}

public sealed class ImportResultPresentation(
    ImportResultSummary summary,
    Func<string, string> localize,
    CultureInfo culture)
{
    public bool Warning => summary.Failed > 0;
    public bool Success => !Warning && summary.Added + summary.Updated + summary.KeptBoth > 0;
    public SymbolIconKind Icon => Warning ? SymbolIconKind.Warning
        : Success ? SymbolIconKind.Check : SymbolIconKind.Information;

    public string Title => localize((summary.IsQr, Success) switch
    {
        (true, true) => CommonStringKeys.ImportResultQrComplete,
        (true, false) => CommonStringKeys.ImportResultQrTitle,
        (false, true) => CommonStringKeys.ImportResultComplete,
        _ => CommonStringKeys.ImportResultTitle
    });

    public string Subtitle => localize(Warning ? CommonStringKeys.ImportResultFailures
        : Success ? CommonStringKeys.ImportResultSaved : CommonStringKeys.ImportResultNoChanges);

    public string DesktopSubtitle => NextBatchText ?? Subtitle;

    public string CloseText => localize(CommonStringKeys.Close);

    public string SkippedDetails { get; } = string.Join(Environment.NewLine, new[]
    {
        (CommonStringKeys.ImportResultSkippedDuplicateEntries, summary.SkippedDuplicateEntries),
        (CommonStringKeys.ImportResultSkippedExistingConflicts, summary.SkippedExistingConflicts),
        (CommonStringKeys.ImportResultSkippedByReview, summary.SkippedByReview)
    }.Where(reason => reason.Item2 > 0)
     .Select(reason => string.Format(culture, localize(reason.Item1), reason.Item2)));

    public string? NextBatchText => summary.Batch < summary.TotalBatches
        ? string.Format(culture, localize(CommonStringKeys.ImportResultNextBatch), summary.Batch, summary.TotalBatches)
        : null;

    public IReadOnlyList<ImportResultMetric> Metrics =>
    [
        Metric(CommonStringKeys.ImportResultAdded, summary.Added, SymbolIconKind.Add, success: true),
        Metric(CommonStringKeys.ImportResultUpdated, summary.Updated, SymbolIconKind.Edit, success: true),
        Metric(CommonStringKeys.ImportResultKeptBoth, summary.KeptBoth, SymbolIconKind.Copy, success: true),
        Metric(CommonStringKeys.ImportResultUnchanged, summary.Unchanged, SymbolIconKind.EqualsSign),
        Metric(CommonStringKeys.ImportResultSkipped, summary.Skipped, SymbolIconKind.SkipForward),
        Metric(CommonStringKeys.ImportResultFailed, summary.Failed, SymbolIconKind.Warning, warning: true)
    ];

    private ImportResultMetric Metric(string key, int count, SymbolIconKind icon, bool success = false, bool warning = false) =>
        new(localize(key), count.ToString("N0", culture), icon, success && count > 0, warning && count > 0);
}

public sealed record ImportResultMetric(string Label, string Count, SymbolIconKind Icon, bool Success, bool Warning)
{
    public SymbolIconKind DesktopIcon => Icon switch
    {
        SymbolIconKind.Edit => SymbolIconKind.Refresh,
        SymbolIconKind.Copy => SymbolIconKind.Bookmark,
        SymbolIconKind.EqualsSign => SymbolIconKind.Edit,
        SymbolIconKind.SkipForward => SymbolIconKind.BranchArrows,
        _ => Icon
    };
}
