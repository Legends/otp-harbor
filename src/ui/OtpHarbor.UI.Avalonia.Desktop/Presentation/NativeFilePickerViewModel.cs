using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FluentResults;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Shared.Import;
using TOTP.Localization;
using TOTP.Core.Backup;
using TOTP.Core.Common;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed partial class NativeFilePickerViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IAvaloniaFilePicker _filePicker;
    private readonly IExportService _exportService;
    private readonly IAccountManager _accountManager;
    private readonly IAccountImportService _accountImportService;
    private readonly IAvaloniaDialogService _dialogs;
    private readonly IPasswordValidationService _passwordValidation;
    private readonly IPlatformFileSecurity _fileSecurity;
    private readonly ISettingsService _settings;
    private readonly IPlatformFolderLauncher _folderLauncher;
    private readonly IAvaloniaLocalizationService _localization;
    private readonly AsyncCommand _importCommand;
    private readonly AsyncCommand _restoreBackupCommand;
    private readonly AsyncCommand _importGoogleQrCommand;
    private readonly AsyncCommand _exportCommand;
    private readonly AsyncCommand _openLastBackupFolderCommand;
    private readonly AsyncCommand _configureAutomaticBackupCommand;
    private readonly AsyncCommand _automaticBackupNowCommand;
    private readonly AsyncCommand _disableAutomaticBackupCommand;
    private readonly AsyncCommand _importBrandIconsCommand;
    private readonly AsyncCommand _resetBrandIconsCommand;
    private readonly IBrandIconPackService? _brandIconPackService;
    private readonly CameraScannerViewModel? _cameraScanner;
    private readonly IAutomaticBackupCoordinator? _automaticBackup;
    private readonly IAutomaticBackupSnapshotService? _automaticBackupSnapshots;
    private readonly IUiScheduler? _uiScheduler;
    private bool _isBusy;
    private bool _isOpeningLastBackupFolder;
    private bool _useNetworkBackupFolder;
    private string? _lastAutomaticBackupFolder;
    private bool _isImportProgressVisible;
    private string _importProgressText = string.Empty;
    private bool _disposed;
    private CancellationTokenSource? _fileImportLifetime;
    private string? _lastBackupPath;
    private string? _lastBackupFolder;
    private bool _lastBackupUsesProviderLocation;
    private string _backupLocationText;
    private ImportConflictStrategy _conflictStrategy = ImportConflictStrategy.SkipExisting;
    private ImportStrategyOption? _selectedConflictStrategyOption;

    public NativeFilePickerViewModel(
        IAvaloniaFilePicker filePicker,
        IExportService exportService,
        IAccountManager accountManager,
        IAccountImportService accountImportService,
        IAvaloniaDialogService dialogs,
        IPasswordValidationService passwordValidation,
        IPlatformFileSecurity fileSecurity,
        ISettingsService settings,
        IPlatformFolderLauncher folderLauncher,
        IAvaloniaLocalizationService localization,
        TimeSpan? transientMessageDuration = null,
        CameraScannerViewModel? cameraScanner = null,
        IBrandIconPackService? brandIconPackService = null,
        IAutomaticBackupCoordinator? automaticBackup = null,
        IAutomaticBackupSnapshotService? automaticBackupSnapshots = null,
        IUiScheduler? uiScheduler = null)
    {
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _accountManager = accountManager ?? throw new ArgumentNullException(nameof(accountManager));
        _accountImportService = accountImportService ?? throw new ArgumentNullException(nameof(accountImportService));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _passwordValidation = passwordValidation ?? throw new ArgumentNullException(nameof(passwordValidation));
        _fileSecurity = fileSecurity ?? throw new ArgumentNullException(nameof(fileSecurity));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _folderLauncher = folderLauncher ?? throw new ArgumentNullException(nameof(folderLauncher));
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _cameraScanner = cameraScanner;
        _brandIconPackService = brandIconPackService;
        _automaticBackup = automaticBackup;
        _lastAutomaticBackupFolder = AutomaticBackupFolderPath;
        _useNetworkBackupFolder = _lastAutomaticBackupFolder.StartsWith(@"\\", StringComparison.Ordinal);
        _automaticBackupSnapshots = automaticBackupSnapshots;
        _uiScheduler = uiScheduler;
        Notification = new NotificationState(transientMessageDuration);
        _backupLocationText = Localized(AvaloniaStringKeys.BackupDestinationBeforeExport);
        ConflictStrategies = CreateConflictStrategies();
        _selectedConflictStrategyOption = ConflictStrategies[0];
        _localization.CultureChanged += LocalizationCultureChanged;
        _importCommand = new AsyncCommand(ImportAsync, () => !_isBusy);
        _restoreBackupCommand = new AsyncCommand(RestoreEncryptedBackupAsync, () => !_isBusy);
        _importGoogleQrCommand = new AsyncCommand(
            ImportGoogleQrAsync,
            () => !_isBusy && _cameraScanner is not null);
        _exportCommand = new AsyncCommand(ExportEncryptedAsync, () => !_isBusy);
        _openLastBackupFolderCommand = new AsyncCommand(
            OpenLastBackupFolderAsync,
            () => !_isBusy && _lastBackupFolder is not null);
        _configureAutomaticBackupCommand = new AsyncCommand(
            ConfigureAutomaticBackupAsync,
            () => !_isBusy && _automaticBackup is not null);
        _automaticBackupNowCommand = new AsyncCommand(
            AutomaticBackupNowAsync,
            () => !_isBusy && _automaticBackup?.Status.IsConfigured == true);
        _disableAutomaticBackupCommand = new AsyncCommand(
            DisableAutomaticBackupAsync,
            () => !_isBusy && _automaticBackup?.Status.IsConfigured == true);
        _importBrandIconsCommand = new AsyncCommand(
            ImportBrandIconsAsync,
            () => !_isBusy && _brandIconPackService is not null);
        _resetBrandIconsCommand = new AsyncCommand(
            ResetBrandIconsAsync,
            () => !_isBusy && _brandIconPackService?.Status.IsInstalled == true);
        MigrationImport = new TOTP.Avalonia.Shared.Import.AuthenticatorImportViewModel(
            _localization.GetString, _importCommand, _importGoogleQrCommand);
        if (_brandIconPackService is not null)
            _brandIconPackService.CatalogChanged += BrandCatalogChanged;
        if (_automaticBackup is not null)
            _automaticBackup.StatusChanged += AutomaticBackupStatusChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? AccountsChanged;
    public TOTP.Avalonia.Shared.Import.AuthenticatorImportViewModel MigrationImport { get; }

    public IReadOnlyList<ImportStrategyOption> ConflictStrategies { get; private set; }

    public ImportConflictStrategy ConflictStrategy
    {
        get => _conflictStrategy;
        set => SetField(ref _conflictStrategy, value);
    }

    public ImportStrategyOption? SelectedConflictStrategyOption
    {
        get => _selectedConflictStrategyOption;
        set
        {
            if (!SetField(ref _selectedConflictStrategyOption, value) || value is null) return;
            ConflictStrategy = value.Strategy;
        }
    }

    public NotificationState Notification { get; }
    public string Message => Notification.Text;
    public NotificationSeverity MessageSeverity => Notification.Severity;
    public string BackupLocationText
    {
        get => _backupLocationText;
        private set => SetField(ref _backupLocationText, value);
    }
    public bool HasLastBackupFolder => _lastBackupFolder is not null;
    public bool IsImportProgressVisible
    {
        get => _isImportProgressVisible;
        private set => SetField(ref _isImportProgressVisible, value);
    }
    public string ImportProgressText
    {
        get => _importProgressText;
        private set => SetField(ref _importProgressText, value);
    }

    public ICommand ImportCommand => _importCommand;
    public ICommand RestoreBackupCommand => _restoreBackupCommand;
    public ICommand ImportGoogleQrCommand => _importGoogleQrCommand;
    public ICommand ExportCommand => _exportCommand;
    public ICommand OpenLastBackupFolderCommand => _openLastBackupFolderCommand;
    public ICommand ConfigureAutomaticBackupCommand => _configureAutomaticBackupCommand;
    public ICommand AutomaticBackupNowCommand => _automaticBackupNowCommand;
    public ICommand DisableAutomaticBackupCommand => _disableAutomaticBackupCommand;
    public ICommand ImportBrandIconsCommand => _importBrandIconsCommand;
    public ICommand ResetBrandIconsCommand => _resetBrandIconsCommand;
    public bool HasImportedBrandIcons => _brandIconPackService?.Status.IsInstalled == true;
    public bool IsAutomaticBackupConfigured => _automaticBackup?.Status.IsConfigured == true;
    public ICommand ToggleAutomaticBackupCommand => IsAutomaticBackupConfigured
        ? DisableAutomaticBackupCommand : ConfigureAutomaticBackupCommand;
    public bool UseNetworkBackupFolder
    {
        // This selects picker guidance; the operating system handles mounted shares and sign-in.
        get => _useNetworkBackupFolder;
        set => SetField(ref _useNetworkBackupFolder, value);
    }
    public string AutomaticBackupFolderPath => _automaticBackup?.Destination?.Location
        ?? _automaticBackup?.Status.DestinationDisplayName ?? string.Empty;
    public string AutomaticBackupEnabledText => Localized(IsAutomaticBackupConfigured
        ? AvaloniaStringKeys.DataBackupEnabled : AvaloniaStringKeys.DataBackupDisabled);
    public string AutomaticBackupStatusText => (_automaticBackup?.Status.Kind ?? AutomaticBackupStatusKind.NotConfigured) switch
    {
        AutomaticBackupStatusKind.BackingUp => Localized(AvaloniaStringKeys.AutomaticBackupRunning),
        AutomaticBackupStatusKind.UpToDate => Localized(AvaloniaStringKeys.AutomaticBackupUpToDate),
        AutomaticBackupStatusKind.Succeeded => Localized(AvaloniaStringKeys.AutomaticBackupCreated),
        AutomaticBackupStatusKind.Failed => Localized(AvaloniaStringKeys.AutomaticBackupFailed),
        AutomaticBackupStatusKind.DestinationUnavailable => Localized(AvaloniaStringKeys.AutomaticBackupDestinationUnavailable),
        AutomaticBackupStatusKind.Ready => Localized(AvaloniaStringKeys.AutomaticBackupReady),
        _ => Localized(AvaloniaStringKeys.AutomaticBackupNotConfigured)
    };
    public string AutomaticBackupDestinationText => IsAutomaticBackupConfigured
        ? Localized(
            AvaloniaStringKeys.AutomaticBackupDestinationFormat,
            _automaticBackup?.Status.DestinationDisplayName ?? string.Empty)
        : string.Empty;
    public string AutomaticBackupLastSuccessText => _automaticBackup?.Status.LastSuccessfulUtc is { } lastSuccess
        ? Localized(
            AvaloniaStringKeys.AutomaticBackupLastSuccessFormat,
            lastSuccess.ToLocalTime().ToString("g"))
        : Localized(AvaloniaStringKeys.AutomaticBackupNever);
    public bool HasAutomaticBackupFailure => _automaticBackup?.Status.LastFailureKind.HasValue == true;
    public bool IsAutomaticBackupHealthy => _automaticBackup?.Status is
        { IsConfigured: true, LastFailureKind: null, Kind: AutomaticBackupStatusKind.UpToDate or AutomaticBackupStatusKind.Succeeded };
    public bool IsAutomaticBackupHealthPending => !IsAutomaticBackupHealthy && !HasAutomaticBackupFailure;
    public string AutomaticBackupHealthTitle => IsAutomaticBackupHealthy && _automaticBackup?.Status.Kind == AutomaticBackupStatusKind.UpToDate
        ? Localized(AvaloniaStringKeys.AutomaticBackupHealthUpToDate) : AutomaticBackupStatusText;
    public string AutomaticBackupLastSuccessValue => _automaticBackup?.Status.LastSuccessfulUtc is { } lastSuccess
        ? lastSuccess.ToLocalTime().ToString("g") : Localized(AvaloniaStringKeys.AutomaticBackupNever);
    public bool IsAutomaticBackupDestinationAvailable =>
        _automaticBackup?.Status.DestinationAccess == AutomaticBackupDestinationAccess.Accessible;
    public bool IsAutomaticBackupDestinationUnavailable =>
        _automaticBackup?.Status.DestinationAccess == AutomaticBackupDestinationAccess.Unavailable;
    public string AutomaticBackupDestinationAccessValue => Localized(IsAutomaticBackupDestinationAvailable
        ? AvaloniaStringKeys.AutomaticBackupAccessAvailable
        : IsAutomaticBackupDestinationUnavailable ? AvaloniaStringKeys.AutomaticBackupAccessUnavailable
        : AvaloniaStringKeys.AutomaticBackupAccessUnknown);
    public string AutomaticBackupDestinationAccessText => (_automaticBackup?.Status.DestinationAccess
        ?? AutomaticBackupDestinationAccess.Unknown) switch
    {
        AutomaticBackupDestinationAccess.Accessible => Localized(AvaloniaStringKeys.AutomaticBackupDestinationAccessible),
        AutomaticBackupDestinationAccess.Unavailable => Localized(AvaloniaStringKeys.AutomaticBackupDestinationUnavailableHealth),
        _ => Localized(AvaloniaStringKeys.AutomaticBackupDestinationUnknown)
    };
    public string AutomaticBackupLastFailureText => _automaticBackup?.Status is
        { LastFailureKind: { } failure, LastFailureUtc: { } failedUtc }
        ? Localized(
            AvaloniaStringKeys.AutomaticBackupLastFailureFormat,
            failedUtc.ToLocalTime().ToString("g"),
            Localized(FailureTextKey(failure)))
        : string.Empty;
    public string AutomaticBackupActionText => HasAutomaticBackupFailure
        ? Localized(AvaloniaStringKeys.RetryAutomaticBackup)
        : Localized(AvaloniaStringKeys.AutomaticBackupNow);
    public string BrandIconPackStatusText
    {
        get
        {
            var status = _brandIconPackService?.Status;
            if (status?.IsInstalled != true)
                return Localized(AvaloniaStringKeys.BrandIconPackNotInstalled);

            var installedPacks = status.InstalledPacks ?? [];
            if (installedPacks.Count > 1)
            {
                return Localized(
                    AvaloniaStringKeys.BrandIconPacksStatus,
                    status.BrandCount,
                    installedPacks.Count,
                    string.Join(", ", installedPacks.Select(value => value.ProviderDisplayName)));
            }

            var providerName = string.IsNullOrWhiteSpace(status.ProviderDisplayName)
                ? "Simple Icons"
                : status.ProviderDisplayName;
            return status.Format == BrandIconPackFormat.FilenameIndexed
                || string.Equals(status.Version, "filename-indexed", StringComparison.OrdinalIgnoreCase)
                ? Localized(
                    AvaloniaStringKeys.FilenameIndexedBrandIconPackStatus,
                    status.BrandCount,
                    providerName)
                : Localized(
                    AvaloniaStringKeys.BrandIconPackStatus,
                    status.BrandCount,
                    providerName,
                    status.Version ?? string.Empty);
        }
    }

    public async Task ImportBrandIconsAsync()
    {
        if (_brandIconPackService is null || !BeginOperation()) return;
        try
        {
            await using var file = await _filePicker.PickBrandIconPackAsync();
            if (file is null)
            {
                ShowTransientMessage(
                    Localized(AvaloniaStringKeys.NoBrandIconPackSelected),
                    NotificationSeverity.Information);
                return;
            }

            BeginImportProgress(AvaloniaStringKeys.ImportingBrandIcons);
            await Task.Yield();
            await using var stream = await file.OpenReadAsync();
            var imported = await _brandIconPackService.ImportAsync(stream, file.Name);
            if (imported.IsFailed)
            {
                SetMessage(
                    Localized(AvaloniaStringKeys.BrandIconPackImportFailed),
                    NotificationSeverity.Error);
                return;
            }
            var successMessage = imported.Value.Format == BrandIconPackFormat.FilenameIndexed
                ? Localized(
                    AvaloniaStringKeys.FilenameIndexedBrandIconPackImported,
                    imported.Value.BrandCount)
                : Localized(
                    AvaloniaStringKeys.BrandIconPackImported,
                    imported.Value.BrandCount,
                    imported.Value.ProviderDisplayName,
                    imported.Value.Version);
            SetMessage(successMessage, NotificationSeverity.Success);
        }
        catch (Exception)
        {
            SetMessage(
                Localized(AvaloniaStringKeys.BrandIconPackImportFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    public async Task ResetBrandIconsAsync()
    {
        if (_brandIconPackService is null || !BeginOperation()) return;
        try
        {
            var confirmed = await _dialogs.ConfirmAsync(new ConfirmationDialogRequest(
                Localized(AvaloniaStringKeys.ResetBrandIcons),
                Localized(AvaloniaStringKeys.ResetBrandIconsConfirmation),
                NotificationSeverity.Warning,
                Localized(AvaloniaStringKeys.ResetBrandIcons),
                Localized(AvaloniaStringKeys.Cancel),
                IsDestructive: true));
            if (!confirmed) return;

            BeginImportProgress(AvaloniaStringKeys.RemovingBrandIcons);
            await Task.Yield();
            var result = await _brandIconPackService.ResetAsync();
            SetMessage(
                result.IsSuccess
                    ? Localized(AvaloniaStringKeys.BrandIconPackReset)
                    : Localized(AvaloniaStringKeys.BrandIconPackResetFailed),
                result.IsSuccess ? NotificationSeverity.Success : NotificationSeverity.Error);
        }
        catch (Exception)
        {
            SetMessage(Localized(AvaloniaStringKeys.BrandIconPackResetFailed), NotificationSeverity.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    public async Task ImportGoogleQrAsync()
    {
        if (_cameraScanner is null || !BeginOperation()) return;

        try
        {
            await _cameraScanner.OpenImageAsync();
            if (!string.IsNullOrWhiteSpace(_cameraScanner.Message))
            {
                var severity = _cameraScanner.LastImageNotificationSeverity;
                if (severity == NotificationSeverity.Error)
                    SetMessage(_cameraScanner.Message, severity);
                else
                    ShowTransientMessage(_cameraScanner.Message, severity);
            }
        }
        catch (Exception)
        {
            SetMessage(
                Localized(AvaloniaStringKeys.QrImageReadFailedSafely),
                NotificationSeverity.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    public Task ImportAsync() => ImportSelectedFileAsync(
        _filePicker.PickImportFileAsync,
        AvaloniaStringKeys.NoImportFileSelected,
        isBackupRestore: false);

    public Task RestoreEncryptedBackupAsync() => ImportSelectedFileAsync(
        _filePicker.PickEncryptedBackupFileAsync,
        AvaloniaStringKeys.NoBackupFileSelected,
        isBackupRestore: true);

    public async Task<OlderVaultReviewOutcome> RecoverOlderVaultAsync(
        ILegacyVaultRecoveryService recoveryService,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recoveryService);
        if (!BeginOperation()) return OlderVaultReviewOutcome.Cancelled;
        string? password = null;
        try
        {
            password = await _dialogs.PromptForPasswordAsync(new PasswordDialogRequest(
                Localized(AvaloniaStringKeys.OlderVaultRecoveryTitle),
                Localized(AvaloniaStringKeys.OlderVaultPasswordPrompt),
                Localized(AvaloniaStringKeys.Continue),
                Localized(AvaloniaStringKeys.Cancel),
                Localized(AvaloniaStringKeys.OlderVaultPasswordRequired),
                Localized(AvaloniaStringKeys.OlderVaultPasswordRequired)), cancellationToken);
            if (password is null) return OlderVaultReviewOutcome.Cancelled;

            BeginImportProgress(AvaloniaStringKeys.ImportingAccounts);
            await Task.Yield();
            var olderAccounts = await recoveryService.ReadOlderAccountsAsync(password, cancellationToken);
            if (olderAccounts.IsFailed)
            {
                await ShowOlderVaultMessageAsync(
                    AvaloniaStringKeys.OlderVaultRecoveryFailed, NotificationSeverity.Error);
                return OlderVaultReviewOutcome.Failed;
            }

            var restored = await _accountImportService.RestoreBackupWithConflictResolutionAsync(
                olderAccounts.Value,
                async (preview, token) =>
                {
                    var accountList = string.Join(Environment.NewLine,
                        olderAccounts.Value.Select(account =>
                        {
                            var issuer = SafePreviewText(account.Issuer);
                            var name = SafePreviewText(account.AccountName);
                            return string.IsNullOrEmpty(name) ? $"• {issuer}" : $"• {issuer}: {name}";
                        }));
                    if (preview.ChangedConflictCount == 0)
                    {
                        if (preview.NewCount == 0)
                            return new AccountImportResolution([]);

                        var importNew = await _dialogs.ConfirmAsync(new ConfirmationDialogRequest(
                            Localized(AvaloniaStringKeys.OlderVaultReviewTitle),
                            Localized(AvaloniaStringKeys.OlderVaultImportAllMessage,
                                preview.NewCount, preview.UnchangedCount, accountList),
                            NotificationSeverity.Information,
                            Localized(AvaloniaStringKeys.ImportAccounts),
                            Localized(AvaloniaStringKeys.Cancel)), token);
                        return importNew ? new AccountImportResolution([]) : null;
                    }

                    var choice = await _dialogs.ChooseAsync(new ChoiceDialogRequest(
                        Localized(AvaloniaStringKeys.OlderVaultReviewTitle),
                        Localized(AvaloniaStringKeys.OlderVaultReviewMessage,
                            preview.TotalCount, preview.ConflictCount, preview.NewCount, accountList),
                        NotificationSeverity.Warning,
                        Localized(AvaloniaStringKeys.OlderVaultKeepCurrentMatches),
                        Localized(AvaloniaStringKeys.OlderVaultUseOlderMatches),
                        Localized(AvaloniaStringKeys.Cancel)), token);
                    if (choice == ChoiceDialogResult.Cancel) return null;

                    var strategy = choice == ChoiceDialogResult.Primary
                        ? ImportConflictStrategy.SkipExisting
                        : ImportConflictStrategy.ReplaceExisting;
                    var confirmed = await _dialogs.ConfirmAsync(new ConfirmationDialogRequest(
                        Localized(AvaloniaStringKeys.OlderVaultRecoveryTitle),
                        ImportConfirmationMessage(preview with { ConflictStrategy = strategy }),
                        NotificationSeverity.Warning,
                        Localized(AvaloniaStringKeys.RestoreBackup),
                        Localized(AvaloniaStringKeys.Cancel)), token);
                    if (!confirmed) return null;

                    var action = strategy == ImportConflictStrategy.ReplaceExisting
                        ? AccountImportConflictAction.Replace
                        : AccountImportConflictAction.Skip;
                    return new AccountImportResolution(preview.ChangedConflicts
                        .Select(conflict => new AccountImportConflictResolution(conflict.ImportIndex, action))
                        .ToList());
                },
                cancellationToken);
            if (restored.IsFailed)
            {
                await ShowOlderVaultMessageAsync(
                    AvaloniaStringKeys.ImportWorkflowFailed, NotificationSeverity.Error);
                return OlderVaultReviewOutcome.Failed;
            }

            var outcome = restored.Value;
            var changed = outcome.Status == AccountImportStatus.Completed
                && outcome.Added + outcome.Replaced > 0;
            if (changed) AccountsChanged?.Invoke(this, EventArgs.Empty);
            await ShowOlderVaultOutcomeAsync(outcome, cancellationToken);
            return outcome.Status switch
            {
                AccountImportStatus.Completed when changed => OlderVaultReviewOutcome.ReviewedWithChanges,
                AccountImportStatus.Completed => OlderVaultReviewOutcome.ReviewedWithoutChanges,
                AccountImportStatus.Cancelled => OlderVaultReviewOutcome.Cancelled,
                _ => OlderVaultReviewOutcome.Failed
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OlderVaultReviewOutcome.Cancelled;
        }
        catch (Exception)
        {
            await ShowOlderVaultMessageAsync(
                AvaloniaStringKeys.OlderVaultRecoveryFailed, NotificationSeverity.Error);
            return OlderVaultReviewOutcome.Failed;
        }
        finally
        {
            password = null;
            EndOperation();
        }

        async Task ShowOlderVaultOutcomeAsync(
            AccountImportOutcome outcome, CancellationToken token)
        {
            if (outcome.Status == AccountImportStatus.Completed)
            {
                await ShowCompletedImportAsync(outcome, token);
                return;
            }

            var message = OutcomeMessage(outcome);
            const NotificationSeverity severity = NotificationSeverity.Warning;
            try
            {
                await _dialogs.ShowMessageAsync(new MessageDialogRequest(
                    Localized(AvaloniaStringKeys.OlderVaultRecoveryTitle),
                    message, severity, Localized(AvaloniaStringKeys.Ok)), token);
            }
            catch (Exception)
            {
                SetMessage(message, severity);
            }
        }

        async Task ShowOlderVaultMessageAsync(string messageKey, NotificationSeverity severity)
        {
            var message = Localized(messageKey);
            try
            {
                await _dialogs.ShowMessageAsync(new MessageDialogRequest(
                    Localized(AvaloniaStringKeys.OlderVaultRecoveryTitle),
                    message, severity, Localized(AvaloniaStringKeys.Ok)));
            }
            catch (Exception)
            {
                SetMessage(message, severity);
            }
        }
    }

    internal Task ReviewSyncRecoveryAsync(string path) => ImportSelectedFileAsync(
        null, AvaloniaStringKeys.NoBackupFileSelected, isBackupRestore: false, recoveryPath: path);

    private async Task ImportSelectedFileAsync(
        Func<CancellationToken, Task<INativeStorageFile?>>? pickFile,
        string noSelectionMessageKey,
        bool isBackupRestore, string? recoveryPath = null)
    {
        if (!BeginOperation()) return;
        using var lifetime = new CancellationTokenSource();
        _fileImportLifetime = lifetime;
        try
        {
            await using var file = pickFile is null ? null : await pickFile(lifetime.Token);
            if (file is null && recoveryPath is null)
            {
                ShowTransientMessage(
                    Localized(noSelectionMessageKey),
                    NotificationSeverity.Information);
                return;
            }

            var name = file?.Name ?? Path.GetFileName(recoveryPath!);
            var selectedExtension = Path.GetExtension(name);
            if (isBackupRestore && !BackupFileExtensions.IsSupportedBackup(selectedExtension))
            {
                SetMessage(
                    Localized(AvaloniaStringKeys.BackupInvalidOrUnavailable),
                    NotificationSeverity.Error);
                return;
            }

            BeginImportProgress(AvaloniaStringKeys.ImportingAccounts);
            await Task.Yield();
            var imported = await ReadImportAsync(name, file is null
                ? token => Task.FromResult<Stream>(File.OpenRead(recoveryPath!))
                : file.OpenReadAsync, isBackupRestore, lifetime.Token, isRecovery: recoveryPath is not null);
            lifetime.Token.ThrowIfCancellationRequested();
            if (imported is null) return;
            var duplicatesOnly = false;
            var importResult = isBackupRestore
                ? await _accountImportService.RestoreBackupAsync(imported.Value.Accounts, ConflictStrategy,
                    (preview, token) => _dialogs.ConfirmAsync(new ConfirmationDialogRequest(
                        Localized(AvaloniaStringKeys.RestoreBackup), ImportConfirmationMessage(preview, imported.Value.Summary),
                        NotificationSeverity.Warning, Localized(AvaloniaStringKeys.RestoreBackup), Localized(AvaloniaStringKeys.Cancel)), token), lifetime.Token)
                : await ReviewExternalFileAsync(imported.Value.Accounts, imported.Value.Summary,
                    name, lifetime.Token, () => duplicatesOnly = true);
            if (importResult.IsFailed)
            {
                SetMessage(
                    Localized(AvaloniaStringKeys.ImportWorkflowFailed),
                    NotificationSeverity.Error);
                return;
            }

            var outcome = importResult.Value;
            if (outcome.Status == AccountImportStatus.Completed)
            {
                if (outcome.Added + outcome.Replaced > 0) AccountsChanged?.Invoke(this, EventArgs.Empty);
                await ShowCompletedImportAsync(outcome, lifetime.Token);
            }
            else if (outcome.Status == AccountImportStatus.Cancelled)
            {
                if (!duplicatesOnly) ShowTransientMessage(OutcomeMessage(outcome), NotificationSeverity.Information);
            }
            else
            {
                SetMessage(OutcomeMessage(outcome), NotificationSeverity.Error);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            SetMessage(
                Localized(AvaloniaStringKeys.ImportWorkflowFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            if (ReferenceEquals(_fileImportLifetime, lifetime)) _fileImportLifetime = null;
            EndOperation();
        }
    }

    private async Task<Result<AccountImportOutcome>> ReviewExternalFileAsync(List<Account> accounts,
        AccountImportReadSummary? summary, string fileName, CancellationToken cancellationToken, Action onlyDuplicates)
    {
        summary ??= new AccountImportReadSummary(accounts.Count);
        EndImportProgress();
        var backup = summary.Format == AccountImportFormat.EncryptedOtpHarborBackup;
        return await (backup ? _accountImportService.RestoreBackupWithConflictResolutionAsync(accounts, ResolveAsync, cancellationToken)
            : _accountImportService.ImportWithConflictResolutionAsync(accounts, ResolveAsync, cancellationToken));

        async Task<AccountImportResolution?> ResolveAsync(AccountImportPreview preview, CancellationToken token)
        {
            if (TOTP.Avalonia.Shared.Import.ImportReviewPolicy.IsOnlyExactDuplicates(preview, summary))
            {
                await _dialogs.ShowMessageAsync(new MessageDialogRequest(Localized(AvaloniaStringKeys.ImportAccounts),
                    Localized(TOTP.Avalonia.Shared.Import.ReviewStringKeys.OnlyDuplicates), NotificationSeverity.Information, Localized(AvaloniaStringKeys.Ok)), token);
                onlyDuplicates();
                return null;
            }
            var confirmation = ImportReviewPolicy.FileConfirmationText(_localization.GetString, preview, summary);
            if (confirmation is not null)
            {
                var confirmed = await _dialogs.ConfirmAsync(new ConfirmationDialogRequest(
                    Localized(AvaloniaStringKeys.ImportAccounts),
                    confirmation,
                    NotificationSeverity.Information, Localized(AvaloniaStringKeys.ImportAccounts), Localized(AvaloniaStringKeys.Cancel)), token);
                return confirmed ? new AccountImportResolution([]) : null;
            }
            while (await _dialogs.ConfirmImportFileAsync(MigrationImport, summary, fileName, token))
            {
                var review = new TOTP.Avalonia.Shared.Import.ImportReviewViewModel(
                    preview, summary, MigrationImport.GetFormatName(summary.Format), fileName, _localization.GetString, allowKeepBoth: !backup);
                var resolution = await _dialogs.ReviewImportAsync(review, token);
                if (resolution is null && review.BackRequested) continue;
                return resolution;
            }
            return null;
        }
    }

    public void CancelPendingImports()
    {
        _fileImportLifetime?.Cancel();
        MigrationImport.CancelPendingFile();
    }

    public async Task ExportEncryptedAsync()
    {
        if (!BeginOperation()) return;
        string? password = null;
        try
        {
            var accounts = await _accountManager.GetAllOtpEntriesSortedAsync();
            if (accounts.IsFailed)
            {
                SetMessage(
                    Localized(AvaloniaStringKeys.ExportAccountsLoadFailed),
                    NotificationSeverity.Error);
                return;
            }

            password = await _dialogs.PromptForPasswordAsync(new PasswordDialogRequest(
                Localized(AvaloniaStringKeys.EncryptedExportTitle),
                Localized(AvaloniaStringKeys.ExportPasswordHelp),
                Localized(AvaloniaStringKeys.Continue),
                Localized(AvaloniaStringKeys.Cancel),
                Localized(AvaloniaStringKeys.ExportPasswordRequired),
                Localized(AvaloniaStringKeys.ExportPasswordValidationFailed),
                (candidate, _) => Task.FromResult<string?>(
                    _passwordValidation.IsValidNew(candidate)
                        ? null
                        : Localized(
                            AvaloniaStringKeys.PasswordMinimumCharacters,
                            _passwordValidation.MinimumLength)),
                RequireConfirmation: true,
                ConfirmationRequiredMessage: Localized(
                    AvaloniaStringKeys.ExportPasswordConfirmationRequired),
                MismatchMessage: Localized(AvaloniaStringKeys.ExportPasswordsMismatch)));
            if (password is null)
            {
                ShowTransientMessage(
                    _localization.GetString(AvaloniaStringKeys.ExportCancelled),
                    NotificationSeverity.Information);
                return;
            }

            var suggestedName =
                $"totp-backup-{DateTime.UtcNow:yyyy-MM-dd}{BackupFileExtensions.EncryptedBackup}";
            await using var file = await _filePicker.PickEncryptedExportFileAsync(suggestedName);
            if (file is null)
            {
                ShowTransientMessage(
                    _localization.GetString(AvaloniaStringKeys.NoExportFileSelected),
                    NotificationSeverity.Information);
                return;
            }

            var exportPath = file.LocalPathForAtomicWrite;
            var result = exportPath is not null
                ? await _exportService.ExportToEncryptedFileAsync(accounts.Value, password, exportPath, ExportFileFormat.Json)
                : await ExportToDocumentProviderAsync(accounts.Value, password, file);
            if (result.IsFailed)
            {
                SetMessage(
                    Localized(exportPath is null ? AvaloniaStringKeys.EncryptedBackupWriteFailed : AvaloniaStringKeys.EncryptedExportFailed),
                    NotificationSeverity.Error);
                return;
            }

            UpdateLastBackupLocation(file);

            if (file.LocalPath is { } localPath)
            {
                try
                {
                    _fileSecurity.RestrictFileToCurrentUser(localPath);
                }
                catch (Exception)
                {
                    SetMessage(
                        Localized(AvaloniaStringKeys.BackupPermissionsUnverified),
                        NotificationSeverity.Warning);
                    return;
                }

                if (_settings.Current.OpenExportFileAfterExport
                    && Path.GetDirectoryName(localPath) is { } folder)
                {
                    await _folderLauncher.OpenFolderAsync(folder);
                }
            }

            SetMessage(
                Localized(AvaloniaStringKeys.EncryptedBackupCreated, file.Name),
                NotificationSeverity.Success);
        }
        catch (Exception)
        {
            SetMessage(
                Localized(AvaloniaStringKeys.EncryptedExportFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            password = null;
            EndOperation();
        }
    }

    private async Task<Result> ExportToDocumentProviderAsync(
        IReadOnlyList<Account> accounts, string password, INativeStorageFile file)
    {
        await using var payload = new MemoryStream();
        var result = await _exportService.ExportToEncryptedStreamAsync(accounts, password, payload, ExportFileFormat.Json);
        if (result.IsFailed) return result;

        payload.Position = 0;
        await using var destination = await file.OpenWriteAsync();
        await payload.CopyToAsync(destination);
        await destination.FlushAsync();
        return result;
    }

    public async Task OpenLastBackupFolderAsync()
    {
        if (_isBusy || _isOpeningLastBackupFolder || _lastBackupFolder is not { } folder) return;

        // Opening an existing folder only needs to guard against duplicate launches.
        _isOpeningLastBackupFolder = true;
        try
        {
            Notification.Clear();
            var result = await _folderLauncher.OpenFolderAsync(folder);
            if (result.IsFailed)
            {
                SetMessage(
                    Localized(AvaloniaStringKeys.BackupFolderOpenFailed),
                    NotificationSeverity.Error);
            }
        }
        catch (Exception)
        {
            SetMessage(
                Localized(AvaloniaStringKeys.BackupFolderOpenFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            _isOpeningLastBackupFolder = false;
        }
    }

    public async Task InitializeAutomaticBackupsAsync()
    {
        if (_automaticBackup is null) return;
        await _automaticBackup.InitializeAsync();
        RefreshAutomaticBackupState();
    }

    public async Task ConfigureAutomaticBackupAsync()
    {
        if (_automaticBackup is null || !BeginOperation()) return;
        try
        {
            var result = await _automaticBackup.ConfigureAsync();
            if (result.IsFailed)
            {
                SetMessage(Localized(AvaloniaStringKeys.AutomaticBackupFailed), NotificationSeverity.Error);
                return;
            }

            if (result.Value.Status == AutomaticBackupRunStatus.NotConfigured)
            {
                ShowTransientMessage(Localized(AvaloniaStringKeys.AutomaticBackupSetupCancelled), NotificationSeverity.Information);
                return;
            }

            SetMessage(
                Localized(result.Value.Status == AutomaticBackupRunStatus.Created
                    ? AvaloniaStringKeys.AutomaticBackupConfigured
                    : AvaloniaStringKeys.AutomaticBackupUpToDate),
                NotificationSeverity.Success);
        }
        finally
        {
            RefreshAutomaticBackupState();
            EndOperation();
        }
    }

    public async Task AutomaticBackupNowAsync()
    {
        if (_automaticBackup is null || !BeginOperation()) return;
        try
        {
            var result = await _automaticBackup.BackupNowAsync();
            SetMessage(
                Localized(result.IsSuccess && result.Value.Status == AutomaticBackupRunStatus.UpToDate
                    ? AvaloniaStringKeys.AutomaticBackupUpToDate
                    : result.IsSuccess
                        ? AvaloniaStringKeys.AutomaticBackupCreated
                        : AvaloniaStringKeys.AutomaticBackupFailed),
                result.IsSuccess ? NotificationSeverity.Success : NotificationSeverity.Error);
        }
        finally
        {
            RefreshAutomaticBackupState();
            EndOperation();
        }
    }

    public async Task DisableAutomaticBackupAsync()
    {
        if (_automaticBackup is null || !BeginOperation()) return;
        try
        {
            var result = await _automaticBackup.DisableAsync();
            SetMessage(
                Localized(result.IsSuccess
                    ? AvaloniaStringKeys.AutomaticBackupDisabled
                    : AvaloniaStringKeys.AutomaticBackupFailed),
                result.IsSuccess ? NotificationSeverity.Information : NotificationSeverity.Error);
        }
        finally
        {
            RefreshAutomaticBackupState();
            EndOperation();
        }
    }

    private void UpdateLastBackupLocation(INativeStorageFile file)
    {
        _lastBackupPath = file.LocalPath;
        _lastBackupFolder = file.LocalPath is { } localPath
            ? Path.GetDirectoryName(localPath)
            : null;
        _lastBackupUsesProviderLocation = file.LocalPath is null;
        RefreshBackupLocationText();
        OnPropertyChanged(nameof(HasLastBackupFolder));
        _openLastBackupFolderCommand.NotifyCanExecuteChanged();
        _configureAutomaticBackupCommand.NotifyCanExecuteChanged();
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
    }

    private void RefreshBackupLocationText()
    {
        BackupLocationText = _lastBackupPath is { } path
            ? Localized(AvaloniaStringKeys.LastBackupLocation, path)
            : _lastBackupUsesProviderLocation
                ? Localized(AvaloniaStringKeys.ProviderManagedBackupLocation)
                : Localized(AvaloniaStringKeys.BackupDestinationBeforeExport);
    }

    private async Task<(List<Account> Accounts, AccountImportReadSummary? Summary)?> ReadImportAsync(string name,
        Func<CancellationToken, Task<Stream>> openRead, bool isBackupRestore, CancellationToken cancellationToken,
        bool isRecovery)
    {
        Result<List<Account>> result;
        if (isBackupRestore)
        {
            var automatic = Path.GetExtension(name).Equals(BackupFileExtensions.AutomaticBackup, StringComparison.OrdinalIgnoreCase);
            result = await UnlockImportedBackupAsync(new AccountImportPasswordRequest(automatic, async (candidate, token) =>
            {
                await using var input = await openRead(token);
                if (!automatic) return await _exportService.ImportFromStreamAsync(input, name, candidate, token);
                if (_automaticBackupSnapshots is null) return Result.Fail<List<Account>>("Automatic backup reader unavailable.");
                var decoded = await _automaticBackupSnapshots.ReadAccountsAsync(input, candidate, token);
                return decoded.IsSuccess ? Result.Ok(decoded.Value.ToList()) : Result.Fail<List<Account>>(decoded.Errors);
            }), cancellationToken);
        }
        else
        {
            await using var stream = await openRead(cancellationToken);
            result = await _exportService.ImportFromStreamWithFormatSelectionAsync(stream, name,
                (formats, token) =>
                {
                    EndImportProgress();
                    return MigrationImport.ChooseDetectedFormatAsync(formats, name, token);
                }, UnlockImportedBackupAsync, cancellationToken);
        }

        if (result.IsFailed)
        {
            if (result.Errors.OfType<AccountImportReadCancelled>().Any()) return null;
            var report = result.Errors.OfType<AccountImportReadError>().FirstOrDefault();
            if (report is not null)
                await ReviewBlockedFileAsync(report.Summary, name, cancellationToken);
            SetMessage(
                report is null ? Localized(AvaloniaStringKeys.ImportFileInvalid)
                    : TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Blocked(_localization.GetString, report.Summary),
                NotificationSeverity.Error);
            return null;
        }

        if (result.Value.Count == 0)
        {
            var report = result.Successes.OfType<AccountImportReadSummary>().FirstOrDefault();
            if (report is { TrashedCount: > 0 })
            {
                EndImportProgress();
                await _dialogs.ShowMessageAsync(new MessageDialogRequest(Localized(AvaloniaStringKeys.ImportAccounts),
                    Localized(TOTP.Avalonia.Shared.Import.FileImportStringKeys.NoActiveAccounts),
                    NotificationSeverity.Information, Localized(AvaloniaStringKeys.Ok)), cancellationToken);
                return null;
            }
            if (report is not null && !isRecovery)
                await ReviewBlockedFileAsync(report, name, cancellationToken);
            SetMessage(
                report?.NonOtpCount > 0
                    ? TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Blocked(_localization.GetString, report)
                    : Localized(AvaloniaStringKeys.ImportFileEmpty),
                NotificationSeverity.Warning);
            return null;
        }

        return (result.Value, result.Successes.OfType<AccountImportReadSummary>().FirstOrDefault());
    }

    private Task<Result<List<Account>>> UnlockImportedBackupAsync(AccountImportPasswordRequest request, CancellationToken token) =>
        PromptForBackupPasswordAsync(request, token);

    private async Task<Result<List<Account>>> PromptForBackupPasswordAsync(
        AccountImportPasswordRequest request, CancellationToken token, Action<string>? acceptedPassword = null)
    {
        EndImportProgress();
        Result<List<Account>>? validated = null;
        var helpKey = acceptedPassword is null
            ? request.UsesMasterPassword ? FileImportStringKeys.SnapshotPasswordHelp : FileImportStringKeys.BackupPasswordHelp
            : request.UsesMasterPassword ? AvaloniaStringKeys.InitialRestoreMasterPasswordHelp : AvaloniaStringKeys.InitialRestoreExportPasswordHelp;
        var password = await _dialogs.PromptForPasswordAsync(new PasswordDialogRequest(
            Localized(FileImportStringKeys.BackupPasswordTitle), Localized(helpKey),
            Localized(acceptedPassword is null ? AvaloniaStringKeys.UnlockBackup : AvaloniaStringKeys.RestoreBackup),
            Localized(AvaloniaStringKeys.Cancel),
            Localized(AvaloniaStringKeys.ImportPasswordRequired), Localized(AvaloniaStringKeys.BackupValidationFailed),
            async (candidate, validationToken) =>
            {
                validated = await request.TryReadAsync(candidate, validationToken);
                return validated.IsSuccess ? null : Localized(AvaloniaStringKeys.BackupWrongPasswordOrModified);
            }, IsBackupUnlock: true), token);
        try
        {
            token.ThrowIfCancellationRequested();
            if (password is null || validated is not { IsSuccess: true })
                return Result.Fail<List<Account>>(new AccountImportReadCancelled());
            acceptedPassword?.Invoke(password);
            return validated;
        }
        finally { password = null; }
    }

    private async Task ReviewBlockedFileAsync(AccountImportReadSummary summary, string fileName, CancellationToken cancellationToken)
    {
        EndImportProgress();
        while (await _dialogs.ConfirmImportFileAsync(MigrationImport, summary, fileName, cancellationToken))
        {
            var review = new TOTP.Avalonia.Shared.Import.ImportReviewViewModel(
                new AccountImportPreview(0, 0, ImportConflictStrategy.SkipExisting), summary,
                MigrationImport.GetFormatName(summary.Format), fileName, _localization.GetString);
            await _dialogs.ReviewImportAsync(review, cancellationToken);
            if (!review.BackRequested) return;
        }
    }

    private string OutcomeMessage(AccountImportOutcome outcome) => outcome.Status switch
    {
        AccountImportStatus.Completed =>
            Localized(
                AvaloniaStringKeys.ImportOutcomeComplete,
                outcome.Added,
                outcome.Replaced,
                outcome.Skipped,
                outcome.Failed),
        AccountImportStatus.Cancelled => Localized(AvaloniaStringKeys.ImportCancelledNoChanges),
        AccountImportStatus.InvalidTargets =>
            Localized(AvaloniaStringKeys.ImportInvalidTargets),
        AccountImportStatus.ExistingAccountsUnavailable =>
            Localized(AvaloniaStringKeys.ImportExistingAccountsUnavailable),
        AccountImportStatus.RecoveryBackupFailed =>
            Localized(AvaloniaStringKeys.ImportRecoveryBackupFailed),
        _ => Localized(AvaloniaStringKeys.ImportOutcomeFailed)
    };

    private string Localized(string key, params object[] arguments) =>
        arguments.Length == 0
            ? _localization.GetString(key)
            : string.Format(_localization.GetString(key), arguments);

    private bool BeginOperation()
    {
        if (_isBusy) return false;
        _isBusy = true;
        Notification.Clear();
        _importCommand.NotifyCanExecuteChanged();
        _restoreBackupCommand.NotifyCanExecuteChanged();
        _importGoogleQrCommand.NotifyCanExecuteChanged();
        _exportCommand.NotifyCanExecuteChanged();
        _openLastBackupFolderCommand.NotifyCanExecuteChanged();
        _configureAutomaticBackupCommand.NotifyCanExecuteChanged();
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
        _importBrandIconsCommand.NotifyCanExecuteChanged();
        _resetBrandIconsCommand.NotifyCanExecuteChanged();
        return true;
    }

    private void EndOperation()
    {
        EndImportProgress();
        _isBusy = false;
        _importCommand.NotifyCanExecuteChanged();
        _restoreBackupCommand.NotifyCanExecuteChanged();
        _importGoogleQrCommand.NotifyCanExecuteChanged();
        _exportCommand.NotifyCanExecuteChanged();
        _openLastBackupFolderCommand.NotifyCanExecuteChanged();
        _configureAutomaticBackupCommand.NotifyCanExecuteChanged();
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
        _importBrandIconsCommand.NotifyCanExecuteChanged();
        _resetBrandIconsCommand.NotifyCanExecuteChanged();
    }

    private string StrategyLabel(ImportConflictStrategy strategy) =>
        ConflictStrategies.First(option => option.Strategy == strategy).Label;

    private static string SafePreviewText(string? value) =>
        string.Concat((value ?? string.Empty).Select(character =>
            char.IsControl(character) ? ' ' : character)).Trim();

    private string ImportConfirmationMessage(AccountImportPreview preview, AccountImportReadSummary? summary = null)
    {
        var review = preview.Entries.Count > 0 || summary is not null
            ? Environment.NewLine + Environment.NewLine
                + TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Format(_localization.GetString, preview, summary)
            : string.Empty;
        if (preview.ConflictStrategy != ImportConflictStrategy.SkipExisting)
        {
            return Localized(
                AvaloniaStringKeys.ImportConfirmationMessage,
                preview.TotalCount,
                preview.ConflictCount,
                StrategyLabel(preview.ConflictStrategy)) + review;
        }

        var newAccountCount = preview.InputDuplicateCount > 0 ? preview.NewCount : preview.TotalCount - preview.ConflictCount;
        return (preview.ConflictCount == 0
            ? Localized(
                AvaloniaStringKeys.ImportNewAccountsConfirmation,
                newAccountCount)
            : Localized(
                AvaloniaStringKeys.ImportSkipExistingConfirmation,
                preview.ConflictCount,
                newAccountCount)) + review;
    }

    private async Task ShowCompletedImportAsync(AccountImportOutcome outcome, CancellationToken token, bool isInitialRestore = false)
    {
        EndImportProgress();
        try
        {
            var result = new ImportResultPresentation(
                ImportResultSummary.FromAccounts(outcome), _localization.GetString,
                LocalizationCulture.Resolve(_localization.CurrentLanguage?.CultureName));
            await (isInitialRestore
                ? _dialogs.ShowInitialRestoreResultAsync(result, token)
                : _dialogs.ShowImportResultAsync(result, token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            SetMessage(OutcomeMessage(outcome),
                outcome.Failed > 0 ? NotificationSeverity.Warning : NotificationSeverity.Success);
        }
    }

    private IReadOnlyList<ImportStrategyOption> CreateConflictStrategies() =>
    [
        new(ImportConflictStrategy.SkipExisting, _localization.GetString(AvaloniaStringKeys.ImportSkipExisting)),
        new(ImportConflictStrategy.ReplaceExisting, _localization.GetString(AvaloniaStringKeys.ImportReplaceExisting)),
        new(ImportConflictStrategy.KeepBoth, _localization.GetString(AvaloniaStringKeys.ImportKeepBoth))
    ];

    private void LocalizationCultureChanged(object? sender, EventArgs e)
    {
        MigrationImport.RefreshLanguage();
        var selectedStrategy = ConflictStrategy;
        ConflictStrategies = CreateConflictStrategies();
        OnPropertyChanged(nameof(ConflictStrategies));
        SelectedConflictStrategyOption = ConflictStrategies.First(option => option.Strategy == selectedStrategy);
        RefreshBackupLocationText();
        OnPropertyChanged(nameof(BrandIconPackStatusText));
        RefreshAutomaticBackupState();
    }

    public void Dispose()
    {
        if (_brandIconPackService is not null)
            _brandIconPackService.CatalogChanged -= BrandCatalogChanged;
        if (_automaticBackup is not null)
            _automaticBackup.StatusChanged -= AutomaticBackupStatusChanged;
        if (_disposed) return;
        CancelPendingImports();
        _disposed = true;
        EndImportProgress();
        _localization.CultureChanged -= LocalizationCultureChanged;
        Notification.Dispose();
    }

    private void BrandCatalogChanged(object? sender, EventArgs args)
    {
        OnPropertyChanged(nameof(HasImportedBrandIcons));
        OnPropertyChanged(nameof(BrandIconPackStatusText));
        _resetBrandIconsCommand.NotifyCanExecuteChanged();
    }

    private void AutomaticBackupStatusChanged(object? sender, EventArgs args)
    {
        if (_uiScheduler is null || _uiScheduler.CheckAccess())
            RefreshAutomaticBackupState();
        else
            _uiScheduler.Post(RefreshAutomaticBackupState);
    }

    private void RefreshAutomaticBackupState()
    {
        if (_lastAutomaticBackupFolder != AutomaticBackupFolderPath)
        {
            _lastAutomaticBackupFolder = AutomaticBackupFolderPath;
            if (_lastAutomaticBackupFolder.StartsWith(@"\\", StringComparison.Ordinal)) UseNetworkBackupFolder = true;
        }
        OnPropertyChanged(nameof(IsAutomaticBackupConfigured));
        OnPropertyChanged(nameof(ToggleAutomaticBackupCommand));
        OnPropertyChanged(nameof(AutomaticBackupFolderPath));
        OnPropertyChanged(nameof(AutomaticBackupEnabledText));
        OnPropertyChanged(nameof(AutomaticBackupStatusText));
        OnPropertyChanged(nameof(AutomaticBackupDestinationText));
        OnPropertyChanged(nameof(AutomaticBackupLastSuccessText));
        OnPropertyChanged(nameof(AutomaticBackupLastSuccessValue));
        OnPropertyChanged(nameof(HasAutomaticBackupFailure));
        OnPropertyChanged(nameof(IsAutomaticBackupHealthy));
        OnPropertyChanged(nameof(IsAutomaticBackupHealthPending));
        OnPropertyChanged(nameof(AutomaticBackupHealthTitle));
        OnPropertyChanged(nameof(IsAutomaticBackupDestinationAvailable));
        OnPropertyChanged(nameof(IsAutomaticBackupDestinationUnavailable));
        OnPropertyChanged(nameof(AutomaticBackupDestinationAccessValue));
        OnPropertyChanged(nameof(AutomaticBackupDestinationAccessText));
        OnPropertyChanged(nameof(AutomaticBackupLastFailureText));
        OnPropertyChanged(nameof(AutomaticBackupActionText));
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
    }

    private static string FailureTextKey(AutomaticBackupFailureKind failure) => failure switch
    {
        AutomaticBackupFailureKind.DestinationUnavailable => AvaloniaStringKeys.AutomaticBackupFailureDestinationUnavailable,
        AutomaticBackupFailureKind.VaultUnavailable => AvaloniaStringKeys.AutomaticBackupFailureVaultUnavailable,
        AutomaticBackupFailureKind.WriteFailed => AvaloniaStringKeys.AutomaticBackupFailureWriteFailed,
        AutomaticBackupFailureKind.ConfigurationFailed => AvaloniaStringKeys.AutomaticBackupFailureConfigurationFailed,
        AutomaticBackupFailureKind.RecoveryPointMissing => AvaloniaStringKeys.AutomaticBackupFailureRecoveryPointMissing,
        _ => AvaloniaStringKeys.AutomaticBackupFailureUnexpected
    };

    private void BeginImportProgress(string textKey)
    {
        EndImportProgress();
        ImportProgressText = Localized(textKey);
        IsImportProgressVisible = true;
    }

    private void EndImportProgress()
    {
        IsImportProgressVisible = false;
        ImportProgressText = string.Empty;
    }

    private void SetMessage(string message, NotificationSeverity severity)
        => Notification.ShowForSeverity(message, severity);

    private void ShowTransientMessage(string message, NotificationSeverity severity)
        => Notification.ShowTransient(message, severity);

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public sealed record ImportStrategyOption(ImportConflictStrategy Strategy, string Label);

}
