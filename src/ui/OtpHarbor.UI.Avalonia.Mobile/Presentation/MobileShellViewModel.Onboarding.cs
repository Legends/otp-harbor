using System.Windows.Input;
using FluentResults;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Import;
using TOTP.Core.Common;
using TOTP.Core.Models;
using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel
{
    private readonly MobileAsyncCommand _restoreInitialBackupCommand;
    private TaskCompletionSource<string?>? _initialRestoreNewPassword;
    private TaskCompletionSource? _initialRestoreResultDismissed;
    private bool _isInitialRestoreReadingBackup;

    public int OnboardingSlideIndex
    {
        get => _onboardingSlideIndex;
        private set
        {
            if (!SetField(ref _onboardingSlideIndex, value)) return;
            OnPropertyChanged(nameof(IsOnboardingAddAccountsVisible));
            OnPropertyChanged(nameof(IsOnboardingOrganizeAccountsVisible));
            OnPropertyChanged(nameof(IsOnboardingPreferencesVisible));
            OnPropertyChanged(nameof(IsOnboardingProtectionVisible));
            OnPropertyChanged(nameof(IsLastOnboardingSlide));
            OnPropertyChanged(nameof(IsFirstOnboardingSlide));
            OnPropertyChanged(nameof(CanHandleSystemBack));
            NotifyCommands();
        }
    }

    public bool IsOnboardingAddAccountsVisible => OnboardingSlideIndex == 0;
    public bool IsOnboardingOrganizeAccountsVisible => OnboardingSlideIndex == 1;
    public bool IsOnboardingPreferencesVisible => IsOnboardingVisible && IsLastOnboardingSlide;
    public bool IsOnboardingProtectionVisible => OnboardingSlideIndex == 2;
    public bool IsFirstOnboardingSlide => OnboardingSlideIndex == 0;
    public bool IsLastOnboardingSlide => OnboardingSlideIndex == 3;

    public bool IsInitialRestorePasswordSetupVisible => _initialRestoreNewPassword is not null;
    public ICommand RestoreInitialBackupCommand => _restoreInitialBackupCommand;
    public ICommand CancelInitialRestorePasswordSetupCommand { get; }

    public string OnboardingPersonalizeDetailText => Get(MobileStringKeys.OnboardingPersonalizeDetail);
    public string OnboardingSystemThemeText => Get(MobileStringKeys.OnboardingSystemTheme);
    public string OnboardingProtectTitleText => Get(MobileStringKeys.OnboardingProtectTitle);
    public string OnboardingOrganizeAccountsDescriptionText => Get(MobileStringKeys.OnboardingOrganizeAccountsDescription);
    public string OnboardingNextTokenHelpText => Get(MobileStringKeys.OnboardingNextTokenHelp);
    public string OnboardingSampleAccountText => Get(MobileStringKeys.OnboardingSampleAccount);

    public IReadOnlyList<OnboardingFeature> OnboardingIntakeFeatures =>
    [
        new(SymbolIconKind.Camera, ScanQrText),
        new(SymbolIconKind.ImageStack, Get(MobileStringKeys.OnboardingImportImage)),
        new(SymbolIconKind.Import, Get(MobileStringKeys.OnboardingImportTitle),
            Detail: Get(MobileStringKeys.OnboardingImportDetail))
    ];

    public IReadOnlyList<OnboardingFeature> OnboardingExampleGroups =>
    [
        new(SymbolIconKind.Favorite, FavoritesText, Count: 8),
        new(SymbolIconKind.Folder, Get(MobileStringKeys.OnboardingSampleWork), Count: 12),
        new(SymbolIconKind.People, Get(MobileStringKeys.OnboardingSamplePrivate), Count: 16),
        new(SymbolIconKind.ImageStack, Get(MobileStringKeys.OnboardingSampleProjects), Count: 4),
        new(SymbolIconKind.Layers, Get(MobileStringKeys.OnboardingSampleShared), Count: 2)
    ];

    public IReadOnlyList<OnboardingFeature> OnboardingSecurityFeatures =>
    [
        new(SymbolIconKind.ShieldCheck, Get(MobileStringKeys.OnboardingBiometricTitle),
            Detail: Get(MobileStringKeys.OnboardingBiometricDetail), ShowCheck: true),
        new(SymbolIconKind.Key, Get(MobileStringKeys.OnboardingMasterPasswordProtection), ShowCheck: true),
        new(SymbolIconKind.Vault, Get(MobileStringKeys.OnboardingEncryptedVault), ShowCheck: true),
        new(SymbolIconKind.BackupRestore, AutomaticBackupsText,
            Detail: Get(MobileStringKeys.OnboardingBackupDetail), ShowCheck: true)
    ];

    public string InitialRestoreTitleText => Get(MobileStringKeys.InitialRestoreTitle);
    public string InitialRestoreSetupDetailText => Get(MobileStringKeys.InitialRestoreSetupDetail);
    public string InitialRestoreNewPasswordHelpText => Get(MobileStringKeys.InitialRestoreNewPasswordHelp);

    private bool CanSelectTheme() =>
        (IsSettingsVisible || IsOnboardingPreferencesVisible) && !IsBusy && _appearanceSettingsService is not null;

    private bool CanImportEncryptedBackup() =>
        IsSettingsVisible && !IsBusy && _authorization.State.IsUnlocked;

    private bool CanConfigureAutomaticBackup() =>
        IsBackupSettingsVisible
        && !IsBusy && _authorization.State.IsUnlocked && _automaticBackup is not null;

    private bool CanRestoreInitialBackup() =>
        !_disposed && IsSetupVisible && !IsBusy && !_authorization.State.IsConfigured;

    public async Task RestoreInitialBackupAsync()
    {
        if (!CanRestoreInitialBackup()) return;

        ClearNotification();
        SetupPassword = string.Empty;
        SetupConfirmation = string.Empty;
        IsBusy = true;
        var password = string.Empty;
        var promptedForPassword = false;
        var vaultConfigured = false;
        using var operation = BeginSensitiveOperation();
        try
        {
            Result<List<Account>> decoded;
            string fileName;
            using (var document = await _documents.OpenEncryptedBackupAsync(operation.Token))
            {
                if (document is null) return;
                fileName = document.Name;
                _isInitialRestoreReadingBackup = true;
                if (!BackupFileExtensions.IsSupportedBackup(Path.GetExtension(document.Name)))
                {
                    SetError(MobileStringKeys.BackupImportRejected);
                    return;
                }

                BeginImportProgress(MobileStringKeys.ImportingAccounts);
                decoded = await _exportService.ImportFromStreamWithFormatSelectionAsync(
                    document.Stream, document.Name, (_, _) => Task.FromResult<AccountImportFormat?>(null),
                    (request, token) =>
                    {
                        promptedForPassword = true;
                        var restoreRequest = request with
                        {
                            TryReadAsync = async (candidate, readToken) =>
                            {
                                var result = await request.TryReadAsync(candidate, readToken);
                                if (result.IsSuccess) password = candidate;
                                return result;
                            }
                        };
                        return ShowImportBackupPasswordAsync(restoreRequest, token, isInitialRestore: true);
                    }, operation.Token);
            }

            operation.Token.ThrowIfCancellationRequested();
            if (promptedForPassword && decoded.HasError<AccountImportReadCancelled>()) return;
            if (decoded.IsFailed || password.Length == 0)
            {
                SetError(MobileStringKeys.BackupImportRejected);
                return;
            }
            if (!HasBackupAccounts(decoded.Value)) return;

            var needsNewPassword = !_passwordValidation.IsValidNew(password);
            if (needsNewPassword) password = string.Empty;
            var preview = await _accountImport.PreviewNewVaultRestoreAsync(decoded.Value, operation.Token);
            if (preview.IsFailed)
            {
                SetError(MobileStringKeys.BackupImportRejected);
                return;
            }

            NewVaultRestorePlan? restorePlan = null;
            if (preview.Value.InputDuplicateCount > 0)
            {
                var review = new ImportReviewViewModel(preview.Value, null,
                    MigrationImport.GetFormatName(AccountImportFormat.EncryptedOtpHarborBackup), fileName,
                    _strings.Get, allowKeepBoth: false, isNewVaultBackup: true);
                var resolution = await ShowExternalImportReviewAsync(review, operation.Token);
                if (resolution is null) return;
                var plan = await _accountImport.PrepareNewVaultRestoreAsync(decoded.Value, resolution, operation.Token);
                if (plan.IsFailed)
                {
                    SetError(MobileStringKeys.BackupImportRejected);
                    return;
                }
                restorePlan = plan.Value;
            }

            if (needsNewPassword)
            {
                password = await RequestInitialRestoreNewPasswordAsync(operation.Token) ?? string.Empty;
                if (password.Length == 0) return;
            }

            operation.Token.ThrowIfCancellationRequested();
            if (_disposed || !IsSetupVisible || _authorization.State.IsConfigured) return;
            vaultConfigured = await ConfigureInitialVaultAsync(password);
            password = string.Empty;
            if (!vaultConfigured) return;

            operation.Token.ThrowIfCancellationRequested();
            if (!_authorization.State.IsUnlocked) return;
            BeginImportProgress(MobileStringKeys.ImportingAccounts);
            var outcome = await RestoreBackupAccountsAsync(restorePlan?.Accounts ?? decoded.Value, (existingPreview, token) =>
                existingPreview.ConflictCount == 0
                    ? Task.FromResult<AccountImportResolution?>(new AccountImportResolution([]))
                    : ResolveBackupImportAsync(existingPreview, token), operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (outcome is not null)
                await ShowInitialRestoreResultAsync(
                    ImportResultSummary.FromAccounts(restorePlan?.IncludeSkippedEntries(outcome) ?? outcome), operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.BackupImportFailed);
        }
        finally
        {
            password = string.Empty;
            _isInitialRestoreReadingBackup = false;
            EndImportProgress();
            EndSensitiveOperation(operation);
            CompleteBackupConflictResolution(null);
            if (!_disposed && IsSetupVisible && _authorization.State.IsConfigured)
            {
                if (vaultConfigured && _authorization.State.IsUnlocked)
                {
                    ShowInitialQuickUnlockOffer();
                    SetScreen(MobileScreen.Accounts);
                }
                else
                {
                    SetScreen(MobileScreen.Unlock);
                }
            }
            IsBusy = false;
        }
    }

    private async Task ShowInitialRestoreResultAsync(ImportResultSummary result, CancellationToken token)
    {
        EndImportProgress();
        _isInitialRestoreReadingBackup = false;
        var dismissed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _initialRestoreResultDismissed = dismissed;
        try
        {
            ShowImportResult(result);
            await dismissed.Task.WaitAsync(token);
        }
        finally
        {
            _initialRestoreResultDismissed = null;
            ShowImportResult(null);
        }
    }

    private async Task<string?> RequestInitialRestoreNewPasswordAsync(CancellationToken token)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _initialRestoreNewPassword = completion;
        NotifyInitialRestorePasswordSetup();
        try
        {
            return await completion.Task.WaitAsync(token);
        }
        finally
        {
            SetupPassword = string.Empty;
            SetupConfirmation = string.Empty;
            _initialRestoreNewPassword = null;
            NotifyInitialRestorePasswordSetup();
        }
    }

    private void NotifyInitialRestorePasswordSetup()
    {
        OnPropertyChanged(nameof(IsInitialRestorePasswordSetupVisible));
        OnPropertyChanged(nameof(CanHandleSystemBack));
        _configureCommand.NotifyCanExecuteChanged();
        ((MobileAsyncCommand)CancelInitialRestorePasswordSetupCommand).NotifyCanExecuteChanged();
    }

    private void ShowInitialQuickUnlockOffer()
    {
        ApplyBiometricEnrollmentOutcome(null);
        IsInitialQuickUnlockOfferVisible = true;
    }

    private async Task LoadInitialAccountsAsync()
    {
        try { await LoadAccountsAsync(); }
        catch (Exception) { SetError(MobileStringKeys.LoadingAccountsFailed); }
    }
}

public sealed record OnboardingFeature(
    SymbolIconKind Icon,
    string Title,
    string? Detail = null,
    int? Count = null,
    bool ShowCheck = false)
{
    public bool HasDetail => Detail is not null;
    public bool HasCount => Count.HasValue;
    public bool IsFavorite => Icon == SymbolIconKind.Favorite;
}
