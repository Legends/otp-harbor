using FluentResults;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Shared.Import;
using TOTP.Core.Common;
using TOTP.Core.Models;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed partial class NativeFilePickerViewModel
{
    internal async Task<bool> RestoreInitialBackupAsync(
        Func<string, CancellationToken, Task<AuthorizationResult>> configureVault,
        CancellationToken cancellationToken)
    {
        if (_disposed || cancellationToken.IsCancellationRequested || !BeginOperation()) return false;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _fileImportLifetime = lifetime;
        var token = lifetime.Token;
        string? password = null;
        try
        {
            string fileName;
            Result<List<Account>> decoded;
            var promptedForPassword = false;
            await using (var file = await _filePicker.PickEncryptedBackupFileAsync(token))
            {
                if (file is null) return false;
                fileName = file.Name;
                if (!BackupFileExtensions.IsSupportedBackup(Path.GetExtension(fileName)))
                {
                    SetMessage(Localized(AvaloniaStringKeys.BackupInvalidOrUnavailable), NotificationSeverity.Error);
                    return false;
                }

                BeginImportProgress(AvaloniaStringKeys.ImportingAccounts);
                await using var input = await file.OpenReadAsync(token);
                decoded = await _exportService.ImportFromStreamWithFormatSelectionAsync(input, fileName,
                    (_, _) => Task.FromResult<AccountImportFormat?>(null),
                    (request, readToken) =>
                    {
                        promptedForPassword = true;
                        return PromptForBackupPasswordAsync(request, readToken, accepted => password = accepted);
                    }, token);
            }

            token.ThrowIfCancellationRequested();
            EndImportProgress();
            if (promptedForPassword && decoded.HasError<AccountImportReadCancelled>()) return false;
            if (decoded.IsFailed || password is null)
            {
                SetMessage(Localized(AvaloniaStringKeys.BackupInvalidOrUnavailable), NotificationSeverity.Error);
                return false;
            }
            if (decoded.Value.Count == 0)
            {
                SetMessage(Localized(AvaloniaStringKeys.ImportFileEmpty), NotificationSeverity.Warning);
                return false;
            }

            if (!_passwordValidation.IsValidNew(password)) password = null;
            var preview = await _accountImportService.PreviewNewVaultRestoreAsync(decoded.Value, token);
            if (preview.IsFailed)
            {
                SetMessage(Localized(AvaloniaStringKeys.BackupInvalidOrUnavailable), NotificationSeverity.Error);
                return false;
            }
            NewVaultRestorePlan? restorePlan = null;
            if (preview.Value.InputDuplicateCount > 0)
            {
                var resolution = await _dialogs.ReviewImportAsync(
                    new ImportReviewViewModel(preview.Value, null,
                        MigrationImport.GetFormatName(AccountImportFormat.EncryptedOtpHarborBackup), fileName,
                        _localization.GetString, allowKeepBoth: false, isNewVaultBackup: true), token);
                if (resolution is null) return false;
                var plan = await _accountImportService.PrepareNewVaultRestoreAsync(decoded.Value, resolution, token);
                if (plan.IsFailed)
                {
                    SetMessage(Localized(AvaloniaStringKeys.BackupInvalidOrUnavailable), NotificationSeverity.Error);
                    return false;
                }
                restorePlan = plan.Value;
            }

            password ??= await PromptForRestoredVaultPasswordAsync(token);
            token.ThrowIfCancellationRequested();
            if (password is null || !_passwordValidation.IsValidNew(password)) return false;
            var configured = await configureVault(password, token);
            password = null;
            token.ThrowIfCancellationRequested();
            if (configured != AuthorizationResult.Success)
            {
                if (configured != AuthorizationResult.Cancelled)
                    SetMessage(Localized(configured == AuthorizationResult.ExistingVaultConflict
                        ? AvaloniaStringKeys.ExistingVaultConflict : AvaloniaStringKeys.PasswordSetupFailed), NotificationSeverity.Error);
                return false;
            }

            BeginImportProgress(AvaloniaStringKeys.ImportingAccounts);
            var restored = await _accountImportService.RestoreBackupWithConflictResolutionAsync(restorePlan?.Accounts ?? decoded.Value,
                (preview, reviewToken) => ReviewInitialRestoreAsync(preview, fileName, reviewToken), token);
            token.ThrowIfCancellationRequested();
            if (restored.IsFailed || restored.Value.Status != AccountImportStatus.Completed) return false;
            await ShowCompletedImportAsync(restorePlan?.IncludeSkippedEntries(restored.Value) ?? restored.Value, token, isInitialRestore: true);
            return restored.Value.Failed == 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return false; }
        catch (Exception)
        {
            if (!_disposed && !token.IsCancellationRequested)
                SetMessage(Localized(AvaloniaStringKeys.ImportWorkflowFailed), NotificationSeverity.Error);
            return false;
        }
        finally
        {
            password = null;
            if (ReferenceEquals(_fileImportLifetime, lifetime)) _fileImportLifetime = null;
            EndOperation();
        }
    }

    private Task<string?> PromptForRestoredVaultPasswordAsync(CancellationToken token)
    {
        var required = Localized(AvaloniaStringKeys.PasswordRequired);
        return _dialogs.PromptForPasswordAsync(new PasswordDialogRequest(
            Localized(AvaloniaStringKeys.CreatePasswordHeading), Localized(AvaloniaStringKeys.InitialRestoreNewPasswordHelp),
            Localized(AvaloniaStringKeys.RestoreBackup), Localized(AvaloniaStringKeys.Cancel), required,
            Localized(AvaloniaStringKeys.PasswordSetupFailed),
            (candidate, _) => Task.FromResult(_passwordValidation.ValidateNew(candidate, required,
                Localized(AvaloniaStringKeys.PasswordMinimumLength)).PasswordError),
            RequireConfirmation: true, ConfirmationRequiredMessage: required,
            MismatchMessage: Localized(AvaloniaStringKeys.PasswordMismatch),
            InputLabel: Localized(AvaloniaStringKeys.NewPassword), ConfirmationLabel: Localized(AvaloniaStringKeys.ConfirmPassword),
            ConfirmationPlaceholder: Localized(AvaloniaStringKeys.RepeatPasswordPlaceholder)), token);
    }

    private Task<AccountImportResolution?> ReviewInitialRestoreAsync(
        AccountImportPreview preview, string fileName, CancellationToken token)
    {
        if (preview.ConflictCount == 0) return Task.FromResult<AccountImportResolution?>(new AccountImportResolution([]));
        EndImportProgress();
        return _dialogs.ReviewImportAsync(new ImportReviewViewModel(preview, null,
            MigrationImport.GetFormatName(AccountImportFormat.EncryptedOtpHarborBackup), fileName,
            _localization.GetString, allowKeepBoth: false), token);
    }
}
