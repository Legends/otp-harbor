using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Desktop.Presentation.Dialogs;

public sealed record ConfirmationDialogRequest(
    string Title,
    string Message,
    NotificationSeverity Severity,
    string ConfirmText,
    string CancelText,
    bool ShowCancel = true,
    bool IsDestructive = false,
    bool StackActions = false)
{
    public string? AccountIssuer { get; init; }
    public string? AccountName { get; init; }
    public string? MessageDetail { get; init; }
}
