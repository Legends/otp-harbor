using TOTP.Avalonia.Shared.Import;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel
{
    private ImportResultSummary? _importResult;

    public bool IsImportResultVisible => _importResult is not null;
    public ImportResultPresentation? ImportResult => _importResult is { } result
        ? new ImportResultPresentation(result, _strings.Get, _strings.Culture)
        : null;

    private void ShowImportResult(ImportResultSummary? result)
    {
        if (!SetField(ref _importResult, result, nameof(ImportResult))) return;
        OnPropertyChanged(nameof(IsImportResultVisible));
        OnPropertyChanged(nameof(IsNativeAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(CanHandleSystemBack));
        NotifyCommands();
    }
}
