using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Services.Models;
using TOTP.Avalonia.Mobile.Localization;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel
{
    private QrImportSummary? _qrImportSummary;
    private bool _qrImportSucceeded;

    public bool IsBulkQrImportResult => _qrImportSummary is not null;
    public bool IsQrImportResultWarning => _qrImportSummary is { Failed: > 0 };
    public bool IsQrImportResultSuccess => _qrImportSucceeded && !IsQrImportResultWarning;
    public SymbolIconKind QrImportResultIcon => IsQrImportResultSuccess
        ? SymbolIconKind.Check : IsQrImportResultWarning ? SymbolIconKind.Warning : SymbolIconKind.Information;

    public string QrImportResultSubtitle => _qrImportSummary is null
        ? QrImportResultText
        : Get(IsQrImportResultWarning ? MobileStringKeys.QrResultFailures
            : IsQrImportResultSuccess ? MobileStringKeys.QrResultSaved : MobileStringKeys.QrResultNoChanges);

    public string? QrImportNextBatchText => _qrImportSummary is { } summary && summary.Batch < summary.TotalBatches
        ? string.Format(_strings.Culture, Get(MobileStringKeys.QrResultNextBatch), summary.Batch, summary.TotalBatches)
        : null;

    public IReadOnlyList<QrImportMetric> QrImportMetrics => _qrImportSummary is { } summary
        ?
        [
            Metric(MobileStringKeys.QrResultAdded, summary.Added, SymbolIconKind.Add, success: true),
            Metric(MobileStringKeys.QrResultUpdated, summary.Updated, SymbolIconKind.Edit, success: true),
            Metric(MobileStringKeys.QrResultKeptBoth, summary.KeptBoth, SymbolIconKind.Copy, success: true),
            Metric(MobileStringKeys.QrResultUnchanged, summary.Unchanged, SymbolIconKind.EqualsSign),
            Metric(MobileStringKeys.QrResultSkipped, summary.Skipped, SymbolIconKind.SkipForward),
            Metric(MobileStringKeys.QrResultFailed, summary.Failed, SymbolIconKind.Warning, warning: true)
        ]
        : [];

    private QrImportMetric Metric(string key, int count, SymbolIconKind icon, bool success = false, bool warning = false) =>
        new(Get(key), count.ToString("N0", _strings.Culture), icon, success && count > 0, warning && count > 0);

    private sealed record QrImportSummary(int Added, int Updated, int KeptBoth, int Unchanged,
        int Skipped, int Failed, int Batch, int TotalBatches);

    public bool IsFileImportResult => _fileImportResult is not null;
    public string FileImportResultSubtitleText => Get(MobileStringKeys.FileImportResultSubtitle);
    public string ImportAccountsAddedText => Get(MobileStringKeys.ImportAccountsAdded);
    public string ImportAccountsOverwrittenText => Get(MobileStringKeys.ImportAccountsOverwritten);
    public string ImportAccountsUnchangedText => Get(MobileStringKeys.ImportAccountsUnchanged);
    public string ImportResultDismissText => IsFileImportResult ? Get(MobileStringKeys.ImportResultDone) : CloseText;
    public string ImportAccountsAddedCount => (_fileImportResult?.Added ?? 0).ToString("N0", _strings.Culture);
    public string ImportAccountsOverwrittenCount => (_fileImportResult?.Replaced ?? 0).ToString("N0", _strings.Culture);
    public string ImportAccountsUnchangedCount => (_fileImportResult?.Skipped ?? 0).ToString("N0", _strings.Culture);

    private void NotifyImportResultChanged()
    {
        OnPropertyChanged(nameof(IsFileImportResult));
        OnPropertyChanged(nameof(IsBulkQrImportResult));
        OnPropertyChanged(nameof(IsQrImportResultSuccess));
        OnPropertyChanged(nameof(IsQrImportResultWarning));
        OnPropertyChanged(nameof(QrImportResultIcon));
        OnPropertyChanged(nameof(QrImportResultSubtitle));
        OnPropertyChanged(nameof(QrImportNextBatchText));
        OnPropertyChanged(nameof(QrImportMetrics));
        OnPropertyChanged(nameof(QrImportResultTitle));
        OnPropertyChanged(nameof(ImportResultDismissText));
        OnPropertyChanged(nameof(ImportAccountsAddedCount));
        OnPropertyChanged(nameof(ImportAccountsOverwrittenCount));
        OnPropertyChanged(nameof(ImportAccountsUnchangedCount));
    }

    private void ClearImportResult()
    {
        IsQrImportResultVisible = false;
        QrImportResultText = string.Empty;
        _fileImportResult = null;
        _qrImportSummary = null;
        _qrImportSucceeded = false;
        NotifyImportResultChanged();
    }
}

public sealed record QrImportMetric(string Label, string Count, SymbolIconKind Icon, bool Success, bool Warning);
