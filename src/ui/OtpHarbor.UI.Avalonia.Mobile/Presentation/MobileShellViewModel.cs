using TOTP.Avalonia.Shared.Sync;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Core.Backup;
using TOTP.Core.Common;
using TOTP.Core.Icons;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Avalonia.Shared.Diagnostics;
using TOTP.Core.Validation;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Shared.Presentation;
using TOTP.Avalonia.Shared.Storage;
using TOTP.Avalonia.Shared.Import;
using TOTP.Localization;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel :
    INotifyPropertyChanged,
    IMobileLifecycleSink,
    IDisposable
{
    private static readonly TimeSpan BackgroundLockGracePeriod = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NotificationDuration = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CopyConfirmationDuration = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan ImportProgressDelay = TimeSpan.FromMilliseconds(1500);
    private static readonly IReadOnlyList<MobileLanguageOption> LanguageOptions = CreateLanguageOptions();
    private const int BackgroundBrandSearchThreshold = 250;
    private const int FullListCodeRefreshLimit = 50;
    private const int MaximumPendingCustomIconBytes = 1024 * 1024;
    private const string PendingCustomIconId = "custom_pending";

    private readonly IAuthorizationService _authorization;
    private readonly IPasswordValidationService _passwordValidation;
    private readonly IAccountManager _accountManager;
    private readonly IAccountTotpService _accountTotp;
    private readonly IAccountListSnapshotService? _accountListSnapshots;
    private readonly IAsyncClipboardService _clipboard;
    private readonly IMobileQrScanner _qrScanner;
    private readonly IQrPayloadValidator _qrPayloadValidator;
    private readonly IQrAccountImportService _qrImport;
    private readonly IAccountQrCodeService _accountQrCode;
    private readonly IMobileQrImageFactory _qrImageFactory;
    private readonly IMobileDocumentService _documents;
    private readonly IExportService _exportService;
    private readonly IAccountImportService _accountImport;
    private readonly ISettingsService _settings;
    private readonly IPlatformApplicationPaths _paths;
    private readonly MobileStringCatalog _strings;
    private readonly TimeProvider _timeProvider;
    private readonly IBrandIconResolver _brandIconResolver;
    private readonly IBrandIconPackService? _brandIconPackService;
    private readonly IAppearanceSettingsService? _appearanceSettingsService;
    private readonly ILogSwitchService? _logSwitchService;
    private readonly IAutomaticBackupCoordinator? _automaticBackup;
    private readonly IAutomaticBackupSnapshotService? _automaticBackupSnapshots;
    private readonly IDiagnosticLogEmailService? _diagnosticLogEmail;
    private readonly IDiagnosticEnvironmentProvider? _diagnosticEnvironment;
    private readonly IGitHubIssueReporter? _gitHubIssueReporter;
    private readonly ILogger<MobileShellViewModel> _logger;
    private Task _brandIconInitializationTask = Task.CompletedTask;
    private Task _automaticBackupInitializationTask = Task.CompletedTask;
    private readonly MobileAsyncCommand _initializeCommand;
    private readonly MobileAsyncCommand _previousOnboardingCommand;
    private readonly MobileAsyncCommand _nextOnboardingCommand;
    private readonly MobileAsyncCommand<int> _selectOnboardingStepCommand;
    private readonly MobileAsyncCommand _finishOnboardingCommand;
    private readonly MobileAsyncCommand _configureCommand;
    private readonly MobileAsyncCommand _unlockCommand;
    private readonly MobileAsyncCommand _biometricUnlockCommand;
    private readonly MobileAsyncCommand _beginBiometricEnrollmentCommand;
    private readonly MobileAsyncCommand _beginDeviceCredentialEnrollmentCommand;
    private readonly MobileAsyncCommand _selectPasswordUnlockCommand;
    private readonly MobileAsyncCommand _enableBiometricCommand;
    private readonly MobileAsyncCommand _cancelBiometricEnrollmentCommand;
    private readonly MobileAsyncCommand _toggleAppLockCommand;
    private readonly MobileAsyncCommand _beginDisableAppLockCommand;
    private readonly MobileAsyncCommand _confirmDisableAppLockCommand;
    private readonly MobileAsyncCommand _cancelDisableAppLockCommand;
    private readonly MobileAsyncCommand _enableAppLockCommand;
    private readonly MobileAsyncCommand _changeMasterPasswordCommand;
    private readonly MobileAsyncCommand _lockCommand;
    private readonly MobileAsyncCommand _showAccountsCommand;
    private readonly MobileAsyncCommand _showSettingsCommand;
    private readonly MobileAsyncCommand _showSettingsCategoriesCommand;
    private readonly MobileAsyncCommand _showAppearanceSettingsCommand;
    private readonly MobileAsyncCommand _showBrandIconSettingsCommand;
    private readonly MobileAsyncCommand _showSecuritySettingsCommand;
    private readonly MobileAsyncCommand _showBackupSettingsCommand;
    private readonly MobileAsyncCommand _showSyncSettingsCommand;
    private readonly MobileAsyncCommand _showImportExportSettingsCommand;
    private readonly MobileAsyncCommand _showMiscSettingsCommand;
    private readonly MobileAsyncCommand _showFaqSettingsCommand;
    private readonly MobileAsyncCommand _showInfoSettingsCommand;
    private readonly MobileAsyncCommand _showImportFormatsFaqCommand;
    private readonly MobileAsyncCommand _clearSearchCommand;
    private readonly MobileAsyncCommand _clearGroupEditorSearchCommand;
    private readonly MobileAsyncCommand _toggleFavoritesFilterCommand;
    private readonly MobileAsyncCommand _clearGroupFilterCommand;
    private readonly MobileAsyncCommand _beginAddGroupCommand;
    private readonly MobileAsyncCommand _saveGroupCommand;
    private readonly MobileAsyncCommand _cancelGroupEditCommand;
    private readonly MobileAsyncCommand _beginDeleteGroupCommand;
    private readonly MobileAsyncCommand _confirmDeleteGroupCommand;
    private readonly MobileAsyncCommand _cancelDeleteGroupCommand;
    private readonly MobileAsyncCommand _beginAddCommand;
    private readonly MobileAsyncCommand _saveAccountCommand;
    private readonly MobileAsyncCommand _cancelEditCommand;
    private readonly MobileAsyncCommand _saveAccountAndNavigateBackCommand;
    private readonly MobileAsyncCommand _discardAccountChangesCommand;
    private readonly MobileAsyncCommand _cancelAccountNavigationCommand;
    private readonly MobileAsyncCommand _clearEditorPeriodCommand;
    private readonly MobileAsyncCommand _authorizeEditorSecretCommand;
    private readonly MobileAsyncCommand _confirmEditorSecretAuthorizationCommand;
    private readonly MobileAsyncCommand _cancelEditorSecretAuthorizationCommand;
    private readonly MobileAsyncCommand _openAccountBrandIconPickerCommand;
    private readonly MobileAsyncCommand _closeAccountBrandIconPickerCommand;
    private readonly MobileAsyncCommand _clearAccountBrandIconSearchCommand;
    private readonly MobileAsyncCommand<MobileBrandIconOption> _selectAccountBrandIconCommand;
    private readonly MobileAsyncCommand _importCustomIconCommand;
    private readonly MobileAsyncCommand _confirmDeleteCommand;
    private readonly MobileAsyncCommand _cancelDeleteCommand;
    private readonly MobileAsyncCommand _scanQrCommand;
    private readonly MobileAsyncCommand _importGoogleQrCommand;
    private readonly MobileAsyncCommand _importQrImageCommand;
    private readonly MobileAsyncCommand _skipAllQrConflictsCommand;
    private readonly MobileAsyncCommand _replaceAllQrConflictsCommand;
    private readonly MobileAsyncCommand _keepBothAllQrConflictsCommand;
    private readonly MobileAsyncCommand _confirmQrImportResolutionCommand;
    private readonly MobileAsyncCommand _cancelQrImportResolutionCommand;
    private readonly MobileAsyncCommand _dismissImportResultCommand;
    private readonly MobileAsyncCommand _dismissQrCommand;
    private readonly MobileAsyncCommand _exportBackupCommand;
    private readonly MobileAsyncCommand _configureAutomaticBackupCommand;
    private readonly MobileAsyncCommand _automaticBackupNowCommand;
    private readonly MobileAsyncCommand _disableAutomaticBackupCommand;
    private readonly MobileAsyncCommand _exportDiagnosticLogCommand;
    private readonly MobileAsyncCommand _emailDiagnosticLogCommand;
    private readonly MobileAsyncCommand _reportOnGitHubCommand;
    private readonly MobileAsyncCommand _importBackupCommand;
    private readonly MobileAsyncCommand _importAccountFileCommand;
    private readonly MobileAsyncCommand _importBrandIconsCommand;
    private readonly MobileAsyncCommand _resetBrandIconsCommand;
    private readonly MobileAsyncCommand _confirmImportCommand;
    private readonly MobileAsyncCommand _cancelImportCommand;
    private readonly MobileAsyncCommand _skipAllBackupConflictsCommand;
    private readonly MobileAsyncCommand _replaceAllBackupConflictsCommand;
    private readonly MobileAsyncCommand _confirmBackupConflictResolutionCommand;
    private readonly MobileAsyncCommand _cancelBackupConflictResolutionCommand;
    private readonly MobileAsyncCommand _selectEnglishLanguageCommand;
    private readonly MobileAsyncCommand _selectGermanLanguageCommand;
    private readonly MobileAsyncCommand _selectFrenchLanguageCommand;
    private readonly MobileAsyncCommand _selectSpanishLanguageCommand;
    private readonly MobileAsyncCommand _selectSystemThemeCommand;
    private readonly MobileAsyncCommand _selectDarkThemeCommand;
    private readonly MobileAsyncCommand _selectLightThemeCommand;

    private MobileScreen _screen = MobileScreen.Starting;
    private MobileScreen? _onboardingPreviewResumeScreen;
    private bool _onboardingPreviewRequested;
    private int _onboardingSlideIndex;
    private bool _isBusy;
    private MobileLanguageOption? _pendingLanguageSelection;
    private MobileLanguageOption? _queuedLanguageSelection;
    private bool _hasLoadedAccounts;
    private bool _startupFailed;
    private string _notificationText = string.Empty;
    private NotificationSeverity _notificationSeverity = NotificationSeverity.Information;
    private string _setupPassword = string.Empty;
    private string _setupConfirmation = string.Empty;
    private string _unlockPassword = string.Empty;
    private bool _isBiometricAvailable;
    private bool _isDeviceCredentialAvailable;
    private bool _isBiometricEnabled;
    private bool _isBiometricEnrollmentVisible;
    private string _biometricRecoveryPassword = string.Empty;
    private string _appLockRecoveryPassword = string.Empty;
    private string _currentMasterPassword = string.Empty;
    private string _newMasterPassword = string.Empty;
    private string _newMasterPasswordConfirmation = string.Empty;
    private bool _isDisableAppLockConfirmationVisible;
    private PreferredUnlockMethod _pendingUnlockMethod =
        PreferredUnlockMethod.PlatformQuickUnlock;
    private bool _isReenablingAppLock;
    private bool _isSettingsVisible;
    private MobileSettingsCategory _settingsCategory;
    private bool _showIssuerLogo = true;
    private bool _brandIconCatalogInitialized;
    private bool _brandIconInitializationStarted;
    private long _accountBrandCatalogRevision;
    private bool _automaticBackupInitializationStarted;
    private long _showIssuerLogoRevision;
    private string _searchText = string.Empty;
    private bool _showFavoritesOnly;
    private int _favoriteCount;
    private Guid? _selectedGroupId;
    private readonly List<MobileAccountItem> _allAccounts = [];
    private readonly RangeObservableCollection<MobileAccountItem> _accounts = [];
    private readonly RangeObservableCollection<MobileAccountGroupItem> _groups = [];
    private readonly HashSet<Guid> _realizedAccountIds = [];
    private bool _isGroupEditorVisible;
    private bool _isDeleteGroupConfirmationVisible;
    private Guid? _editingGroupId;
    private string _groupEditorName = string.Empty;
    private string _groupEditorSearchText = string.Empty;
    private string _groupEditorMessage = string.Empty;
    private readonly List<MobileGroupAccountSelection> _allGroupEditorAccounts = [];
    private readonly RangeObservableCollection<MobileGroupAccountSelection> _groupEditorAccounts = [];
    private IReadOnlyList<MobileGroupColorOption> _groupColorOptions = [];
    private MobileGroupColorOption? _selectedGroupColor;
    private MobileAccountItem? _selectedAccount;
    private MobileAccountRevealRequest? _accountRevealRequest;
    private int _accountRevealRevision;
    private MobileAccountGroupRevealRequest? _groupRevealRequest;
    private int _groupRevealRevision;
    private MobileResumeTarget _resumeTarget;
    private MobileSettingsCategory _resumeSettingsCategory;
    private Guid? _resumeEntityId;
    private Guid? _resumeSelectedGroupId;
    private bool _resumeFavoritesFilter;
    private bool _isEditorVisible;
    private bool _isAccountEditorExitConfirmationVisible;
    private bool _isDeleteConfirmationVisible;
    private bool _usesNativeDeleteConfirmation;
    private bool _isDeleteWithoutBackupWarning;
    private Guid? _pendingDeleteAccountId;
    private string _pendingDeleteDisplayName = string.Empty;
    private Guid? _editingAccountId;
    private string _editorIssuer = string.Empty;
    private string _editorAccountName = string.Empty;
    private string _editorSecret = string.Empty;
    private bool _isEditorSecretAuthorized;
    private bool _isEditorSecretRevealed;
    private bool _isEditorSecretPasswordPromptVisible;
    private string _editorSecretAuthorizationPassword = string.Empty;
    private int _editorAlgorithmIndex;
    private int _editorDigits = TotpConfigurationPolicy.DefaultDigits;
    private int? _editorPeriodSeconds = TotpPeriodPolicy.DefaultSeconds;
    private bool _editorIsFavorite;
    private bool _isAdvancedOptionsExpanded;
    private IReadOnlyList<MobileBrandIconOption> _editorBrandIconOptions = [];
    private IReadOnlyList<MobileBrandIconOption> _filteredEditorBrandIconOptions = [];
    private MobileBrandIconOption? _selectedEditorBrandIconOption;
    private bool _isAccountBrandIconPickerVisible;
    private string _accountBrandIconSearchText = string.Empty;
    private MobileBrandIconOption? _brandIconSelectionBeforeCustomPicker;
    private bool _isCustomIconPickerSelectionPending;
    private byte[]? _pendingCustomIconBytes;
    private string? _pendingCustomIconFileName;
    private AccountEditorSnapshot? _accountEditorBaseline;
    private string _editorIssuerMessage = string.Empty;
    private string _editorSecretMessage = string.Empty;
    private string _editorPeriodMessage = string.Empty;
    private bool _isQrImportResolutionVisible;
    private string _qrImportResolutionText = string.Empty;
    private MobileQrImageHandle? _qrImage;
    private string _backupPassword = string.Empty;
    private string _backupPasswordConfirmation = string.Empty;
    private string _importPassword = string.Empty;
    private bool _isImportConfirmationVisible;
    private string _importConfirmationText = string.Empty;
    private bool _isImportConfirmationAcknowledgementOnly;
    private bool _isImportProgressVisible;
    private string _importProgressText = string.Empty;
    private TaskCompletionSource<bool>? _importConfirmationCompletion;
    private string? _importConfirmationTitleKey;
    private bool _isBackupConflictResolutionVisible;
    private string _backupConflictResolutionText = string.Empty;
    private TaskCompletionSource<AccountImportResolution?>? _backupConflictResolutionCompletion;
    private CancellationTokenSource? _sensitiveOperationLifetime;
    private CancellationTokenSource? _codeLifetime;
    private CancellationTokenSource? _notificationLifetime;
    private CancellationTokenSource? _copyConfirmationLifetime;
    private CancellationTokenSource? _importProgressLifetime;
    private CancellationTokenSource? _brandIconSearchLifetime;
    private MobileAccountItem? _copyConfirmationAccount;
    private long? _backgroundedAtTimestamp;
    private bool _syncForeground = true;
    private ITimer? _backgroundLockTimer;
    private bool _automaticBiometricUnlockPending;
    private bool _showUnlockPasswordEntry;
    private bool _startupSurfaceReady = true;
    private bool _isAccountListScrolling;
    private bool _isFavoriteUpdateInProgress;
    private bool _disposed;

    public MobileShellViewModel(
        IAuthorizationService authorization,
        IPasswordValidationService passwordValidation,
        IAccountManager accountManager,
        IAccountTotpService accountTotp,
        IAsyncClipboardService clipboard,
        IMobileQrScanner qrScanner,
        IQrPayloadValidator qrPayloadValidator,
        IQrAccountImportService qrImport,
        IAccountQrCodeService accountQrCode,
        IMobileQrImageFactory qrImageFactory,
        IMobileDocumentService documents,
        IExportService exportService,
        IAccountImportService accountImport,
        ISettingsService settings,
        IPlatformApplicationPaths paths,
        MobileStringCatalog strings,
        TimeProvider timeProvider,
        IBrandIconResolver? brandIconResolver = null,
        IBrandIconPackService? brandIconPackService = null,
        IAppearanceSettingsService? appearanceSettingsService = null,
        ILogSwitchService? logSwitchService = null,
        IAutomaticBackupCoordinator? automaticBackup = null,
        IAutomaticBackupSnapshotService? automaticBackupSnapshots = null,
        IAccountListSnapshotService? accountListSnapshots = null,
        IDiagnosticLogEmailService? diagnosticLogEmail = null,
        IDiagnosticEnvironmentProvider? diagnosticEnvironment = null,
        ILogger<MobileShellViewModel>? logger = null,
        IGitHubIssueReporter? gitHubIssueReporter = null,
        StorageLocationsViewModel? storageLocations = null,
        TOTP.Avalonia.Shared.About.AboutViewModel? about = null,
        IMobileAccountLayoutPreference? accountLayoutPreference = null,
        ISessionLogReader? sessionLogReader = null,
        SyncPanelViewModel? sync = null)
    {
        Sync = sync;
        if (Sync is not null)
        {
            Sync.AccountsChanged += OnSyncAccountsChanged;
            Sync.RecoveryRequested += OnSyncRecoveryRequested;
            Sync.OpenIncomingReviewAsync = OpenIncomingSyncReviewAsync;
        }
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        StorageLocations = storageLocations;
        About = about;
        if (sessionLogReader is not null)
            SessionLog = new(sessionLogReader, strings.Get);
        _passwordValidation = passwordValidation
            ?? throw new ArgumentNullException(nameof(passwordValidation));
        _accountManager = accountManager ?? throw new ArgumentNullException(nameof(accountManager));
        _accountTotp = accountTotp ?? throw new ArgumentNullException(nameof(accountTotp));
        _accountListSnapshots = accountListSnapshots;
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _qrScanner = qrScanner ?? throw new ArgumentNullException(nameof(qrScanner));
        _qrPayloadValidator = qrPayloadValidator
            ?? throw new ArgumentNullException(nameof(qrPayloadValidator));
        _qrImport = qrImport ?? throw new ArgumentNullException(nameof(qrImport));
        _accountQrCode = accountQrCode ?? throw new ArgumentNullException(nameof(accountQrCode));
        _qrImageFactory = qrImageFactory ?? throw new ArgumentNullException(nameof(qrImageFactory));
        _documents = documents ?? throw new ArgumentNullException(nameof(documents));
        _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        _accountImport = accountImport ?? throw new ArgumentNullException(nameof(accountImport));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _strings = strings ?? throw new ArgumentNullException(nameof(strings));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _brandIconResolver = brandIconResolver ?? FallbackBrandIconResolver.Instance;
        _brandIconPackService = brandIconPackService;
        _appearanceSettingsService = appearanceSettingsService;
        _logSwitchService = logSwitchService;
        _automaticBackup = automaticBackup;
        _automaticBackupSnapshots = automaticBackupSnapshots;
        _diagnosticLogEmail = diagnosticLogEmail;
        _diagnosticEnvironment = diagnosticEnvironment;
        _gitHubIssueReporter = gitHubIssueReporter;
        _logger = logger ?? NullLogger<MobileShellViewModel>.Instance;
        _accountLayoutPreference = accountLayoutPreference;
        _selectExpandedAccountLayoutCommand = new MobileAsyncCommand(() => SelectAccountLayoutAsync(true), CanSelectAccountLayout);
        _selectCompactAccountLayoutCommand = new MobileAsyncCommand(() => SelectAccountLayoutAsync(false), CanSelectAccountLayout);
        _brandIconResolver.CatalogChanged += BrandCatalogChanged;
        if (_automaticBackup is not null)
            _automaticBackup.StatusChanged += AutomaticBackupStatusChanged;

        _initializeCommand = new MobileAsyncCommand(InitializeAsync, () => !IsBusy && !IsInitialized);
        _previousOnboardingCommand = new MobileAsyncCommand(
            PreviousOnboardingAsync,
            () => IsOnboardingVisible && !IsFirstOnboardingSlide && !IsBusy);
        _nextOnboardingCommand = new MobileAsyncCommand(
            NextOnboardingAsync,
            () => IsOnboardingVisible && !IsLastOnboardingSlide && !IsBusy);
        _selectOnboardingStepCommand = new MobileAsyncCommand<int>(SelectOnboardingStepAsync, CanSelectOnboardingStep);
        _finishOnboardingCommand = new MobileAsyncCommand(
            FinishOnboardingAsync,
            () => IsOnboardingVisible && !IsBusy);
        _configureCommand = new MobileAsyncCommand(ConfigureAsync,
            () => IsSetupVisible && (!IsBusy || IsInitialRestorePasswordSetupVisible));
        _restoreInitialBackupCommand = new MobileAsyncCommand(RestoreInitialBackupAsync, CanRestoreInitialBackup);
        CancelInitialRestorePasswordSetupCommand = new MobileAsyncCommand(() =>
        {
            _initialRestoreNewPassword?.TrySetResult(null);
            return Task.CompletedTask;
        }, () => IsInitialRestorePasswordSetupVisible);
        _unlockCommand = new MobileAsyncCommand(
            UnlockAsync,
            () => IsUnlockVisible && !IsBusy && UnlockPassword.Length > 0);
        ToggleUnlockPasswordCommand = new MobileAsyncCommand(() =>
        {
            _showUnlockPasswordEntry = !_showUnlockPasswordEntry;
            if (_showUnlockPasswordEntry) _automaticBiometricUnlockPending = false;
            else UnlockPassword = string.Empty;
            NotifyPlatformUnlockVisibilityChanged();
            return Task.CompletedTask;
        }, () => IsBiometricUnlockVisible && !IsBusy);
        _biometricUnlockCommand = new MobileAsyncCommand(
            BiometricUnlockAsync,
            () => IsBiometricUnlockVisible && !IsBusy);
        _beginBiometricEnrollmentCommand = new MobileAsyncCommand(
            BeginBiometricEnrollmentAsync,
            () => CanSelectUnlockMethod(PreferredUnlockMethod.PlatformQuickUnlock));
        _chooseInitialBiometricCommand = new MobileAsyncCommand(
            () => CompleteInitialQuickUnlockChoiceAsync(PreferredUnlockMethod.PlatformQuickUnlock),
            () => IsInitialQuickUnlockOfferVisible && IsBiometricAvailable && !IsBusy);
        _chooseInitialDeviceCredentialCommand = new MobileAsyncCommand(
            () => CompleteInitialQuickUnlockChoiceAsync(PreferredUnlockMethod.PlatformDeviceCredential),
            () => IsInitialQuickUnlockOfferVisible && IsDeviceCredentialAvailable && !IsBusy);
        _skipInitialQuickUnlockCommand = new MobileAsyncCommand(
            () => CompleteInitialQuickUnlockChoiceAsync(null),
            () => IsInitialQuickUnlockOfferVisible && !IsBusy);
        _disableInitialAppLockCommand = new MobileAsyncCommand(
            () => CompleteInitialQuickUnlockChoiceAsync(null, disableAppLock: true),
            () => IsInitialQuickUnlockOfferVisible && !IsBusy);
        _beginDeviceCredentialEnrollmentCommand = new MobileAsyncCommand(
            BeginDeviceCredentialEnrollmentAsync,
            () => CanSelectUnlockMethod(PreferredUnlockMethod.PlatformDeviceCredential));
        _selectPasswordUnlockCommand = new MobileAsyncCommand(
            SelectPasswordUnlockAsync,
            () => CanSelectUnlockMethod(PreferredUnlockMethod.Password));
        _enableBiometricCommand = new MobileAsyncCommand(
            EnableBiometricAsync,
            () => IsBiometricEnrollmentVisible
                && !IsBusy
                && CanConfirmSensitiveAuthorization(BiometricRecoveryPassword));
        _cancelBiometricEnrollmentCommand = new MobileAsyncCommand(
            CancelBiometricEnrollmentAsync,
            () => IsBiometricEnrollmentVisible && !IsBusy);
        _toggleAppLockCommand = new MobileAsyncCommand(
            ToggleAppLockAsync,
            () => IsSettingsVisible && !IsBusy);
        _beginDisableAppLockCommand = new MobileAsyncCommand(
            BeginDisableAppLockAsync,
            () => !IsBusy);
        _confirmDisableAppLockCommand = new MobileAsyncCommand(
            ConfirmDisableAppLockAsync,
            () => IsDisableAppLockConfirmationVisible
                && AppLockRecoveryPassword.Length > 0
                && !IsBusy);
        _cancelDisableAppLockCommand = new MobileAsyncCommand(
            CancelDisableAppLockAsync,
            () => IsDisableAppLockConfirmationVisible && !IsBusy);
        _enableAppLockCommand = new MobileAsyncCommand(
            EnableAppLockAsync,
            () => IsSettingsVisible && !IsAppLockEnabled && !IsBusy);
        _changeMasterPasswordCommand = new MobileAsyncCommand(
            ChangeMasterPasswordAsync,
            () => IsSecuritySettingsVisible && IsMasterPasswordChangeExpanded && !IsBusy);
        _beginMasterPasswordChangeCommand = new MobileAsyncCommand(
            BeginMasterPasswordChangeAsync,
            () => IsSecuritySettingsVisible && !IsMasterPasswordChangeExpanded && !IsBusy);
        _cancelMasterPasswordChangeCommand = new MobileAsyncCommand(
            CancelMasterPasswordChangeAsync,
            () => IsSecuritySettingsVisible && IsMasterPasswordChangeExpanded && !IsBusy);
        _lockCommand = new MobileAsyncCommand(
            LockAsync,
            () => IsAccountsVisible && IsAppLockEnabled);
        _showAccountsCommand = new MobileAsyncCommand(
            ShowAccountsAsync,
            () => IsAccountsVisible && IsSettingsVisible && !IsBusy);
        _showSettingsCommand = new MobileAsyncCommand(
            ShowSettingsAsync,
            () => IsAccountsVisible
                && !IsSettingsVisible
                && !IsEditorVisible
                && !IsGroupEditorVisible
                && !IsBusy);
        _showSettingsCategoriesCommand = new MobileAsyncCommand(
            ShowSettingsCategoriesAsync,
            () => IsSettingsCategoryDetailVisible && !IsBusy);
        _showAppearanceSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Appearance);
        _showBrandIconSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.BrandIcons);
        _showSecuritySettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Security);
        _showBackupSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Backups);
        _showSyncSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Sync);
        _showImportExportSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Backups);
        _showMiscSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Miscellaneous);
        _showFaqSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Faq);
        _showInfoSettingsCommand = SettingsCategoryCommand(MobileSettingsCategory.Info);
        _showImportFormatsFaqCommand = new MobileAsyncCommand(
            () => ShowSettingsCategoryAsync(MobileSettingsCategory.Faq),
            () => IsImportExportSettingsVisible && !IsBusy);
        _clearSearchCommand = new MobileAsyncCommand(
            ClearSearchAsync,
            () => HasSearchText && IsAccountListVisible && !IsBusy);
        _clearGroupEditorSearchCommand = new MobileAsyncCommand(
            ClearGroupEditorSearchAsync,
            () => HasGroupEditorSearchText && IsGroupEditorVisible && !IsBusy);
        _toggleFavoritesFilterCommand = new MobileAsyncCommand(
            ToggleFavoritesFilterAsync,
            () => (HasFavoriteAccounts || IsFavoritesFilterSelected) && IsAccountListVisible && !IsBusy);
        _clearGroupFilterCommand = new MobileAsyncCommand(
            ClearGroupFilterAsync,
            () => HasSelectedGroup && IsAccountListVisible && !IsBusy);
        _searchAllAccountsCommand = new MobileAsyncCommand(
            SearchAllAccountsAsync,
            () => ShowSearchAllAccounts && IsAccountListVisible && !IsBusy);
        _beginAddGroupCommand = new MobileAsyncCommand(
            BeginAddGroupAsync,
            () => IsAccountListVisible && _allAccounts.Count > 0 && !IsBusy);
        _saveGroupCommand = new MobileAsyncCommand(
            SaveGroupAsync,
            () => IsGroupEditorVisible && !IsBusy);
        _cancelGroupEditCommand = new MobileAsyncCommand(
            CancelGroupEditAsync,
            () => IsGroupEditorVisible && !IsBusy);
        _beginDeleteGroupCommand = new MobileAsyncCommand(
            BeginDeleteGroupAsync,
            () => IsGroupEditorVisible && IsEditingGroup && !IsBusy);
        _confirmDeleteGroupCommand = new MobileAsyncCommand(
            ConfirmDeleteGroupAsync,
            () => IsDeleteGroupConfirmationVisible && !IsBusy);
        _cancelDeleteGroupCommand = new MobileAsyncCommand(
            CancelDeleteGroupAsync,
            () => IsDeleteGroupConfirmationVisible && !IsBusy);
        _beginAddCommand = new MobileAsyncCommand(BeginAddAsync, CanEditAccounts);
        _saveAccountCommand = new MobileAsyncCommand(
            SaveAccountAsync,
            () => IsEditorVisible && !IsBusy);
        _cancelEditCommand = new MobileAsyncCommand(
            CancelEditAsync,
            () => IsEditorVisible && !IsBusy);
        _saveAccountAndNavigateBackCommand = new MobileAsyncCommand(
            SaveAccountAndNavigateBackAsync,
            () => IsAccountEditorExitConfirmationVisible && !IsBusy);
        _discardAccountChangesCommand = new MobileAsyncCommand(
            DiscardAccountChangesAsync,
            () => IsAccountEditorExitConfirmationVisible && !IsBusy);
        _cancelAccountNavigationCommand = new MobileAsyncCommand(
            CancelAccountNavigationAsync,
            () => IsAccountEditorExitConfirmationVisible && !IsBusy);
        _clearEditorPeriodCommand = new MobileAsyncCommand(
            ClearEditorPeriodAsync,
            () => IsEditorVisible && !IsBusy && EditorPeriodSeconds.HasValue);
        _authorizeEditorSecretCommand = new MobileAsyncCommand(
            AuthorizeEditorSecretAsync,
            () => RequiresEditorSecretAuthorization && !IsBusy);
        _confirmEditorSecretAuthorizationCommand = new MobileAsyncCommand(
            ConfirmEditorSecretAuthorizationAsync,
            () => IsEditorSecretPasswordPromptVisible
                && CanConfirmSensitiveAuthorization(EditorSecretAuthorizationPassword)
                && !IsBusy);
        _cancelEditorSecretAuthorizationCommand = new MobileAsyncCommand(
            CancelEditorSecretAuthorizationAsync,
            () => IsEditorSecretPasswordPromptVisible && !IsBusy);
        _openAccountBrandIconPickerCommand = new MobileAsyncCommand(
            OpenAccountBrandIconPickerAsync,
            () => IsEditorVisible && HasSearchableBrandIcons && !IsBusy);
        _closeAccountBrandIconPickerCommand = new MobileAsyncCommand(
            CloseAccountBrandIconPickerAsync,
            () => IsAccountBrandIconPickerVisible);
        _clearAccountBrandIconSearchCommand = new MobileAsyncCommand(
            ClearAccountBrandIconSearchAsync,
            () => IsAccountBrandIconPickerVisible && HasAccountBrandIconSearchText);
        _selectAccountBrandIconCommand = new MobileAsyncCommand<MobileBrandIconOption>(
            SelectAccountBrandIconAsync,
            _ => IsAccountBrandIconPickerVisible && !IsBusy);
        _importCustomIconCommand = new MobileAsyncCommand(
            ImportCustomIconAsync,
            () => IsEditorVisible
                && !IsBusy
                && _brandIconPackService is not null);
        _confirmDeleteCommand = new MobileAsyncCommand(
            ConfirmDeleteAsync,
            () => IsDeleteConfirmationVisible && !IsBusy);
        _cancelDeleteCommand = new MobileAsyncCommand(
            CancelDeleteAsync,
            () => IsDeleteConfirmationVisible && !IsBusy);
        _scanQrCommand = new MobileAsyncCommand(ScanQrAsync, CanEditAccounts);
        _importGoogleQrCommand = new MobileAsyncCommand(
            ImportGoogleQrAsync,
            () => IsSettingsVisible && !IsBusy);
        _importQrImageCommand = new MobileAsyncCommand(
            ImportQrImageAsync,
            () => IsSettingsVisible && !IsBusy);
        _skipAllQrConflictsCommand = new MobileAsyncCommand(
            () => SelectAllQrConflictsAsync(QrAccountConflictDecision.Skip),
            () => IsQrImportResolutionVisible && HasQrImportConflicts);
        _replaceAllQrConflictsCommand = new MobileAsyncCommand(
            () => SelectAllQrConflictsAsync(QrAccountConflictDecision.UpdateExisting),
            () => IsQrImportResolutionVisible && HasQrImportConflicts);
        _keepBothAllQrConflictsCommand = new MobileAsyncCommand(
            () => SelectAllQrConflictsAsync(QrAccountConflictDecision.KeepBoth),
            () => IsQrImportResolutionVisible && HasQrImportConflicts);
        _confirmQrImportResolutionCommand = new MobileAsyncCommand(
            ConfirmQrImportResolutionAsync,
            () => IsQrImportResolutionVisible);
        _cancelQrImportResolutionCommand = new MobileAsyncCommand(
            CancelQrImportResolutionAsync,
            () => IsQrImportResolutionVisible);
        _dismissImportResultCommand = new MobileAsyncCommand(
            DismissImportResultAsync,
            () => IsImportResultVisible);
        _dismissQrCommand = new MobileAsyncCommand(
            DismissQrAsync,
            () => HasQrImage);
        _exportBackupCommand = new MobileAsyncCommand(
            ExportBackupAsync,
            () => IsSettingsVisible && !IsBusy);
        _configureAutomaticBackupCommand = new MobileAsyncCommand(
            ConfigureAutomaticBackupAsync,
            CanConfigureAutomaticBackup);
        _automaticBackupNowCommand = new MobileAsyncCommand(
            AutomaticBackupNowAsync,
            () => IsBackupSettingsVisible
                && !IsBusy
                && _automaticBackup?.Status.IsConfigured == true);
        _disableAutomaticBackupCommand = new MobileAsyncCommand(
            DisableAutomaticBackupAsync,
            () => IsBackupSettingsVisible
                && !IsBusy
                && _automaticBackup?.Status.IsConfigured == true);
        _exportDiagnosticLogCommand = new MobileAsyncCommand(
            ExportDiagnosticLogAsync,
            () => IsMiscSettingsVisible && !IsBusy);
        _emailDiagnosticLogCommand = new MobileAsyncCommand(
            EmailDiagnosticLogAsync,
            () => IsMiscSettingsVisible && !IsBusy && _diagnosticLogEmail is not null);
        _reportOnGitHubCommand = new MobileAsyncCommand(ReportOnGitHubAsync,
            () => IsMiscSettingsVisible && !IsBusy && _gitHubIssueReporter is not null);
        _importBackupCommand = new MobileAsyncCommand(
            ImportBackupAsync,
            CanImportEncryptedBackup);
        _importAccountFileCommand = new MobileAsyncCommand(
            ImportAccountFileAsync,
            CanImportAccountFile);
        MigrationImport = new TOTP.Avalonia.Shared.Import.AuthenticatorImportViewModel(
            _strings.Get, _importAccountFileCommand, _importGoogleQrCommand, _importQrImageCommand);
        MigrationImport.PropertyChanged += MigrationImportPropertyChanged;
        _importBrandIconsCommand = new MobileAsyncCommand(
            ImportBrandIconsAsync,
            () => IsSettingsVisible && !IsBusy && _brandIconPackService is not null);
        _resetBrandIconsCommand = new MobileAsyncCommand(
            ResetBrandIconsAsync,
            () => IsSettingsVisible
                && !IsBusy
                && _brandIconCatalogInitialized
                && _brandIconPackService?.Status.IsInstalled == true);
        _confirmImportCommand = new MobileAsyncCommand(
            () => ResolveImportConfirmationAsync(true),
            () => IsImportConfirmationVisible);
        _cancelImportCommand = new MobileAsyncCommand(
            () => ResolveImportConfirmationAsync(false),
            () => IsImportConfirmationVisible);
        UnlockImportBackupCommand = new MobileAsyncCommand(UnlockImportBackupAsync,
            () => IsImportBackupPasswordVisible && _importBackupUnlockAttempt is null);
        CancelImportBackupUnlockCommand = new MobileAsyncCommand(() =>
        {
            _importBackupPasswordCompletion?.TrySetResult(Result.Fail<List<Account>>(new AccountImportReadCancelled()));
            return Task.CompletedTask;
        }, () => IsImportBackupPasswordVisible);
        _skipAllBackupConflictsCommand = new MobileAsyncCommand(
            () => SelectAllBackupConflictsAsync(AccountImportConflictAction.Skip),
            () => IsBackupConflictResolutionVisible);
        _replaceAllBackupConflictsCommand = new MobileAsyncCommand(
            () => SelectAllBackupConflictsAsync(AccountImportConflictAction.Replace),
            () => IsBackupConflictResolutionVisible);
        _confirmBackupConflictResolutionCommand = new MobileAsyncCommand(
            ConfirmBackupConflictResolutionAsync,
            () => IsBackupConflictResolutionVisible
                && BackupImportConflicts.Any(value => value.IsReplaceSelected));
        _cancelBackupConflictResolutionCommand = new MobileAsyncCommand(
            CancelBackupConflictResolutionAsync,
            () => IsBackupConflictResolutionVisible);
        _selectEnglishLanguageCommand = new MobileAsyncCommand(
            () => SelectLanguageAsync("en"),
            () => IsSettingsVisible && !IsBusy);
        _selectGermanLanguageCommand = new MobileAsyncCommand(
            () => SelectLanguageAsync("de"),
            () => IsSettingsVisible && !IsBusy);
        _selectFrenchLanguageCommand = new MobileAsyncCommand(
            () => SelectLanguageAsync("fr"),
            () => IsSettingsVisible && !IsBusy);
        _selectSpanishLanguageCommand = new MobileAsyncCommand(
            () => SelectLanguageAsync("es"),
            () => IsSettingsVisible && !IsBusy);
        _selectSystemThemeCommand = new MobileAsyncCommand(
            () => SelectThemeAsync(AppThemePreference.System),
            CanSelectTheme);
        _selectDarkThemeCommand = new MobileAsyncCommand(
            () => SelectThemeAsync(AppThemePreference.Dark),
            CanSelectTheme);
        _selectLightThemeCommand = new MobileAsyncCommand(
            () => SelectThemeAsync(AppThemePreference.Light),
            CanSelectTheme);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<MobileAccountItem> Accounts => _accounts;
    public long AccountBrandCatalogRevision => _accountBrandCatalogRevision;
    public ObservableCollection<MobileAccountGroupItem> Groups => _groups;
    public ObservableCollection<MobileGroupAccountSelection> GroupEditorAccounts =>
        _groupEditorAccounts;

    public ObservableCollection<BackupImportConflictItem> BackupImportConflicts { get; } = [];
    private ImportReviewViewModel? _externalImportReview;
    public ImportReviewViewModel? ExternalImportReview
    {
        get => _externalImportReview;
        private set
        {
            if (ReferenceEquals(_externalImportReview, value)) return;
            _externalImportReview = value;
            if (value is not null) StopCodeRefresh();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsExternalImportReviewVisible));
            OnPropertyChanged(nameof(IsAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(CanHandleSystemBack));
        }
    }
    public bool IsExternalImportReviewVisible => ExternalImportReview is not null;
    public ObservableCollection<QrImportConflictItem> QrImportConflicts { get; } = [];

    public ICommand InitializeCommand => _initializeCommand;
    public ICommand PreviousOnboardingCommand => _previousOnboardingCommand;
    public ICommand NextOnboardingCommand => _nextOnboardingCommand;
    public ICommand SelectOnboardingStepCommand => _selectOnboardingStepCommand;
    public ICommand FinishOnboardingCommand => _finishOnboardingCommand;
    public ICommand ConfigureCommand => _configureCommand;
    public ICommand UnlockCommand => _unlockCommand;
    public ICommand BiometricUnlockCommand => _biometricUnlockCommand;
    public ICommand BeginBiometricEnrollmentCommand => _beginBiometricEnrollmentCommand;
    public ICommand BeginDeviceCredentialEnrollmentCommand =>
        _beginDeviceCredentialEnrollmentCommand;
    public ICommand SelectPasswordUnlockCommand => _selectPasswordUnlockCommand;
    public ICommand EnableBiometricCommand => _enableBiometricCommand;
    public ICommand CancelBiometricEnrollmentCommand => _cancelBiometricEnrollmentCommand;
    public ICommand ToggleAppLockCommand => _toggleAppLockCommand;
    public ICommand BeginDisableAppLockCommand => _beginDisableAppLockCommand;
    public ICommand ConfirmDisableAppLockCommand => _confirmDisableAppLockCommand;
    public ICommand CancelDisableAppLockCommand => _cancelDisableAppLockCommand;
    public ICommand EnableAppLockCommand => _enableAppLockCommand;
    public ICommand ChangeMasterPasswordCommand => _changeMasterPasswordCommand;
    public ICommand LockCommand => _lockCommand;
    public ICommand ShowAccountsCommand => _showAccountsCommand;
    public ICommand ShowSettingsCommand => _showSettingsCommand;
    public ICommand ShowSettingsCategoriesCommand => _showSettingsCategoriesCommand;
    public ICommand ShowAppearanceSettingsCommand => _showAppearanceSettingsCommand;
    public ICommand ShowBrandIconSettingsCommand => _showBrandIconSettingsCommand;
    public ICommand ShowSecuritySettingsCommand => _showSecuritySettingsCommand;
    public ICommand ShowBackupSettingsCommand => _showBackupSettingsCommand;
    public ICommand ShowSyncSettingsCommand => _showSyncSettingsCommand;
    public SyncPanelViewModel? Sync { get; }
    public bool IsSyncSettingsVisible => IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Sync;
    public string SyncTitle => Get(TOTP.Localization.CommonStringKeys.SyncTitle);
    public string SyncDescription => Get(TOTP.Localization.CommonStringKeys.SyncDescription);
    public ICommand ShowImportExportSettingsCommand => _showImportExportSettingsCommand;
    public ICommand ShowMiscSettingsCommand => _showMiscSettingsCommand;
    public ICommand ShowFaqSettingsCommand => _showFaqSettingsCommand;
    public ICommand ShowInfoSettingsCommand => _showInfoSettingsCommand;
    public StorageLocationsViewModel? StorageLocations { get; }
    public TOTP.Avalonia.Shared.Import.AuthenticatorImportViewModel MigrationImport { get; }
    public string InfoText => Get(StorageLocationStringKeys.Info);
    public TOTP.Avalonia.Shared.About.AboutViewModel? About { get; }
    public SessionLogViewModel? SessionLog { get; }
    public bool HasSessionLog => SessionLog is not null;
    public string InfoDescriptionText => Get(MobileStringKeys.InfoDescription);
    public bool IsInfoSettingsVisible => IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Info;
    public ICommand ShowImportFormatsFaqCommand => _showImportFormatsFaqCommand;
    public ICommand ClearSearchCommand => _clearSearchCommand;
    public ICommand ClearGroupEditorSearchCommand => _clearGroupEditorSearchCommand;
    public ICommand ToggleFavoritesFilterCommand => _toggleFavoritesFilterCommand;
    public ICommand ClearGroupFilterCommand => _clearGroupFilterCommand;
    public ICommand BeginAddGroupCommand => _beginAddGroupCommand;
    public ICommand SaveGroupCommand => _saveGroupCommand;
    public ICommand CancelGroupEditCommand => _cancelGroupEditCommand;
    public ICommand BeginDeleteGroupCommand => _beginDeleteGroupCommand;
    public ICommand ConfirmDeleteGroupCommand => _confirmDeleteGroupCommand;
    public ICommand CancelDeleteGroupCommand => _cancelDeleteGroupCommand;
    public ICommand BeginAddCommand => _beginAddCommand;
    public ICommand SaveAccountCommand => _saveAccountCommand;
    public ICommand CancelEditCommand => _cancelEditCommand;
    public ICommand SaveAccountAndNavigateBackCommand => _saveAccountAndNavigateBackCommand;
    public ICommand DiscardAccountChangesCommand => _discardAccountChangesCommand;
    public ICommand CancelAccountNavigationCommand => _cancelAccountNavigationCommand;
    public ICommand ClearEditorPeriodCommand => _clearEditorPeriodCommand;
    public ICommand AuthorizeEditorSecretCommand => _authorizeEditorSecretCommand;
    public ICommand ConfirmEditorSecretAuthorizationCommand =>
        _confirmEditorSecretAuthorizationCommand;
    public ICommand CancelEditorSecretAuthorizationCommand =>
        _cancelEditorSecretAuthorizationCommand;
    public ICommand OpenAccountBrandIconPickerCommand => _openAccountBrandIconPickerCommand;
    public ICommand CloseAccountBrandIconPickerCommand => _closeAccountBrandIconPickerCommand;
    public ICommand ClearAccountBrandIconSearchCommand => _clearAccountBrandIconSearchCommand;
    public ICommand SelectAccountBrandIconCommand => _selectAccountBrandIconCommand;
    public ICommand ImportCustomIconCommand => _importCustomIconCommand;
    public ICommand ConfirmDeleteCommand => _confirmDeleteCommand;
    public ICommand CancelDeleteCommand => _cancelDeleteCommand;
    public ICommand ScanQrCommand => _scanQrCommand;
    public ICommand ImportGoogleQrCommand => _importGoogleQrCommand;
    public ICommand SkipAllQrConflictsCommand => _skipAllQrConflictsCommand;
    public ICommand ReplaceAllQrConflictsCommand => _replaceAllQrConflictsCommand;
    public ICommand KeepBothAllQrConflictsCommand => _keepBothAllQrConflictsCommand;
    public ICommand ConfirmQrImportResolutionCommand => _confirmQrImportResolutionCommand;
    public ICommand CancelQrImportResolutionCommand => _cancelQrImportResolutionCommand;
    public ICommand DismissImportResultCommand => _dismissImportResultCommand;
    public ICommand DismissQrCommand => _dismissQrCommand;
    public ICommand ExportBackupCommand => _exportBackupCommand;
    public ICommand ConfigureAutomaticBackupCommand => _configureAutomaticBackupCommand;
    public ICommand AutomaticBackupNowCommand => _automaticBackupNowCommand;
    public ICommand DisableAutomaticBackupCommand => _disableAutomaticBackupCommand;
    public ICommand ExportDiagnosticLogCommand => _exportDiagnosticLogCommand;
    public ICommand EmailDiagnosticLogCommand => _emailDiagnosticLogCommand;
    public ICommand ReportOnGitHubCommand => _reportOnGitHubCommand;
    public ICommand ImportBackupCommand => _importBackupCommand;
    public ICommand ImportAccountFileCommand => _importAccountFileCommand;
    public ICommand ImportBrandIconsCommand => _importBrandIconsCommand;
    public ICommand ResetBrandIconsCommand => _resetBrandIconsCommand;
    public bool HasImportedBrandIcons => _brandIconCatalogInitialized
        && _brandIconPackService?.Status.IsInstalled == true;
    public string BrandIconPackStatusText
    {
        get
        {
            if (!_brandIconCatalogInitialized) return string.Empty;
            var status = _brandIconPackService?.Status;
            if (status?.IsInstalled != true) return string.Empty;
            var installedPacks = status.InstalledPacks ?? [];
            if (installedPacks.Count > 1)
            {
                return string.Format(
                    CultureInfo.CurrentCulture,
                    Get(MobileStringKeys.BrandIconPacksStatus),
                    status.BrandCount,
                    installedPacks.Count,
                    string.Join(", ", installedPacks.Select(value => value.ProviderDisplayName)));
            }
            var providerName = string.IsNullOrWhiteSpace(status.ProviderDisplayName)
                ? "Simple Icons"
                : status.ProviderDisplayName;
            return status.Format == BrandIconPackFormat.FilenameIndexed
                || string.Equals(status.Version, "filename-indexed", StringComparison.OrdinalIgnoreCase)
                    ? string.Format(
                        CultureInfo.CurrentCulture,
                        Get(MobileStringKeys.FilenameIndexedBrandIconPackStatus),
                        status.BrandCount,
                        providerName)
                    : string.Format(
                        CultureInfo.CurrentCulture,
                        Get(MobileStringKeys.BrandIconPackStatus),
                        status.BrandCount,
                        providerName,
                        status.Version ?? string.Empty);
        }
    }
    public bool ShowIssuerLogo
    {
        get => _showIssuerLogo;
        set
        {
            if (_showIssuerLogo == value) return;
            var previous = _showIssuerLogo;
            _showIssuerLogo = value;
            var revision = ++_showIssuerLogoRevision;
            UpdateLogoVisibility();
            _ = SaveShowIssuerLogoAsync(value, previous, revision);
        }
    }
    public ICommand ConfirmImportCommand => _confirmImportCommand;
    public ICommand CancelImportCommand => _cancelImportCommand;
    public ICommand SkipAllBackupConflictsCommand => _skipAllBackupConflictsCommand;
    public ICommand ReplaceAllBackupConflictsCommand => _replaceAllBackupConflictsCommand;
    public ICommand ConfirmBackupConflictResolutionCommand =>
        _confirmBackupConflictResolutionCommand;
    public ICommand CancelBackupConflictResolutionCommand =>
        _cancelBackupConflictResolutionCommand;
    public ICommand SelectEnglishLanguageCommand => _selectEnglishLanguageCommand;
    public ICommand SelectGermanLanguageCommand => _selectGermanLanguageCommand;
    public ICommand SelectFrenchLanguageCommand => _selectFrenchLanguageCommand;
    public ICommand SelectSpanishLanguageCommand => _selectSpanishLanguageCommand;
    public ICommand SelectSystemThemeCommand => _selectSystemThemeCommand;
    public ICommand SelectDarkThemeCommand => _selectDarkThemeCommand;
    public ICommand SelectLightThemeCommand => _selectLightThemeCommand;

    public bool IsStartingVisible => _screen == MobileScreen.Starting;
    public bool IsOnboardingVisible => _screen == MobileScreen.Onboarding;
    public bool IsSetupVisible => _screen == MobileScreen.Setup;
    public bool IsUnlockVisible => _screen == MobileScreen.Unlock;
    public bool IsAccountsVisible => _screen == MobileScreen.Accounts;
    public bool IsAccountListVisible => IsAccountsVisible
        && !IsInitialQuickUnlockOfferVisible
        && !IsSettingsVisible
        && !IsEditorVisible
        && !IsGroupEditorVisible
        && !IsExternalImportReviewVisible;
    public bool CanHandleSystemBack =>
        IsOnboardingVisible && !IsFirstOnboardingSlide
        || IsInitialQuickUnlockOfferVisible || IsAccountBrandIconPickerVisible || IsSettingsVisible || IsEditorVisible
        || IsImportBackupPasswordVisible || IsImportConfirmationVisible || IsInitialRestorePasswordSetupVisible
        || IsImportResultVisible
        || ExternalImportReview is not null
        || MigrationImport.HasSelectedFile || MigrationImport.HasFormatChoice;
    public bool IsNativeAccountListVisible => CanShowNativeAccountSurfaces && HasAccounts;
    private bool CanShowNativeAccountSurfaces => IsAccountListVisible
        && !MigrationImport.HasSelectedFile
        && !MigrationImport.HasFormatChoice
        && !IsImportBackupPasswordVisible
        && !IsImportProgressVisible
        && !IsImportConfirmationVisible
        && !IsBackupConflictResolutionVisible
        && !IsQrImportResolutionVisible
        && !IsImportResultVisible
        && !IsInitialQuickUnlockOfferVisible
        && (!IsDeleteConfirmationVisible || _usesNativeDeleteConfirmation);
    public bool IsNativeAccountGroupsVisible =>
        CanShowNativeAccountSurfaces && HasAccountNavigationCards;

    private void MigrationImportPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(AuthenticatorImportViewModel.HasSelectedFile)
                or nameof(AuthenticatorImportViewModel.HasFormatChoice))
        {
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            OnPropertyChanged(nameof(CanHandleSystemBack));
        }
    }
    public bool IsSharedDeleteConfirmationVisible =>
        IsDeleteConfirmationVisible && !_usesNativeDeleteConfirmation;
    public bool IsScreenCaptureProtectionRequired => !AllowScreenshots;
    public bool IsSettingsVisible => IsAccountsVisible && _isSettingsVisible;
    public bool IsSettingsCategoryListVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.None;
    public bool IsSettingsCategoryDetailVisible =>
        IsSettingsVisible && _settingsCategory != MobileSettingsCategory.None;
    public bool IsAppearanceSettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Appearance;
    public bool IsBrandIconSettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.BrandIcons;
    public bool IsSecuritySettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Security;
    public bool IsBackupSettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Backups;
    public bool IsImportExportSettingsVisible =>
        IsBackupSettingsVisible;
    public bool IsMiscSettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Miscellaneous;
    public bool IsFaqSettingsVisible =>
        IsSettingsVisible && _settingsCategory == MobileSettingsCategory.Faq;
    public string SettingsCategoryTitle => _settingsCategory switch
    {
        MobileSettingsCategory.Appearance => AppearanceText,
        MobileSettingsCategory.BrandIcons => BrandIconsText,
        MobileSettingsCategory.Security => SecurityText,
        MobileSettingsCategory.Backups => BackupTitle,
        MobileSettingsCategory.Sync => SyncTitle,
        MobileSettingsCategory.ImportExport => ImportExportText,
        MobileSettingsCategory.Miscellaneous => MiscellaneousText,
        MobileSettingsCategory.Faq => FaqText,
        MobileSettingsCategory.Info => InfoText,
        _ => SettingsText
    };
    public bool HasAccounts => Accounts.Count > 0;
    public bool IsInitialAccountLoadComplete => _hasLoadedAccounts;
    public bool HasNoAccounts => _hasLoadedAccounts && _allAccounts.Count == 0;
    public bool HasNoSearchResults => _allAccounts.Count > 0 && Accounts.Count == 0;
    public bool HasSearchText => SearchText.Length > 0;
    public bool HasGroupEditorSearchText => GroupEditorSearchText.Length > 0;
    public int FavoriteCount => _favoriteCount;
    public bool HasFavoriteAccounts => FavoriteCount > 0;
    public bool IsFavoritesFilterSelected => _showFavoritesOnly;
    public bool HasGroups => Groups.Count > 0;
    public bool HasAccountNavigationCards => ShowFavoritesTile || VisibleGroups.Count > 0;
    public bool HasSelectedGroup => _selectedGroupId.HasValue;
    public bool HasActiveAccountFilter =>
        HasSearchText || IsFavoritesFilterSelected || HasSelectedGroup;
    public string SearchResultSummary => string.Format(
        Get(MobileStringKeys.SearchResultsFormat),
        Accounts.Count,
        _allAccounts.Count);
    public IImage? QrImage => _qrImage?.Image;
    public bool HasQrImage => QrImage is not null;
    public bool CanRetry => _startupFailed && !IsBusy;
    public bool IsBiometricUnlockVisible => IsUnlockVisible
        && IsSelectedPlatformUnlockAvailable
        && (IsBiometricEnabled || IsDeviceCredentialEnabled);
    public bool IsFingerprintUnlockVisible =>
        IsBiometricUnlockVisible && IsBiometricUnlockSelected;
    public bool IsDeviceCredentialUnlockVisible =>
        IsBiometricUnlockVisible && IsDeviceCredentialUnlockSelected;
    public bool IsUnlockPasswordEntryVisible => !IsBiometricUnlockVisible || _showUnlockPasswordEntry;
    public ICommand ToggleUnlockPasswordCommand { get; }
    public string UnlockAlternativeText => IsUnlockPasswordEntryVisible
        ? PlatformUnlockActionText : Get(MobileStringKeys.LockScreenPasswordAction);
    public string PlatformUnlockActionText => Get(IsDeviceCredentialUnlockSelected
        ? MobileStringKeys.LockScreenDeviceAction : MobileStringKeys.LockScreenBiometricAction);
    public bool IsBiometricSetupAvailable =>
        IsSettingsVisible && IsAppLockEnabled && IsBiometricAvailable && !IsBiometricEnabled;
    public bool IsBiometricUnavailable => IsSettingsVisible && !IsBiometricAvailable;
    public bool IsDeviceCredentialUnavailable =>
        IsSettingsVisible && !IsDeviceCredentialAvailable;
    public bool IsPasswordUnlockSelected =>
        DisplayedUnlockMethod == PreferredUnlockMethod.Password;
    public bool IsBiometricUnlockSelected =>
        DisplayedUnlockMethod == PreferredUnlockMethod.PlatformQuickUnlock;
    public bool IsDeviceCredentialUnlockSelected =>
        DisplayedUnlockMethod == PreferredUnlockMethod.PlatformDeviceCredential;
    public bool IsBiometricUnlockOptionEnabled =>
        IsBiometricAvailable || IsBiometricUnlockSelected;
    public bool IsDeviceCredentialUnlockOptionEnabled =>
        IsDeviceCredentialAvailable || IsDeviceCredentialUnlockSelected;
    public bool IsDeviceCredentialEnabled => IsAppLockEnabled
        && IsDeviceCredentialUnlockSelected
        && _authorization.State.ConfiguredGate == AuthorizationGateKind.DeviceCredential;
    public bool IsSelectedPlatformUnlockAvailable =>
        IsBiometricUnlockSelected && IsBiometricAvailable
        || IsDeviceCredentialUnlockSelected && IsDeviceCredentialAvailable;
    public bool IsUnlockMethodSelectionEnabled => IsSettingsVisible && IsAppLockEnabled;
    public bool IsQrImportResolutionVisible
    {
        get => _isQrImportResolutionVisible;
        private set
        {
            if (!SetField(ref _isQrImportResolutionVisible, value)) return;
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            NotifyCommands();
        }
    }
    public bool HasQrImportConflicts => QrImportConflicts.Count > 0;
    public bool IsAllQrConflictsSkipped =>
        HasQrImportConflicts && QrImportConflicts.All(value => value.IsSkipSelected);
    public bool IsAllQrConflictsReplaced =>
        HasQrImportConflicts && QrImportConflicts.All(value => value.IsReplaceSelected);
    public bool IsAllQrConflictsKeptBoth =>
        HasQrImportConflicts && QrImportConflicts.All(value => value.IsKeepBothSelected);
    public string QrImportResolutionText
    {
        get => _qrImportResolutionText;
        private set => SetField(ref _qrImportResolutionText, value);
    }
    public bool IsImportConfirmationVisible
    {
        get => _isImportConfirmationVisible;
        private set
        {
            if (!SetField(ref _isImportConfirmationVisible, value)) return;
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            NotifyCommands();
        }
    }
    public bool IsImportConfirmationAcknowledgementOnly =>
        _isImportConfirmationAcknowledgementOnly;
    public bool IsImportConfirmationCancelVisible =>
        !_isImportConfirmationAcknowledgementOnly;
    public bool IsImportProgressVisible
    {
        get => _isImportProgressVisible;
        private set
        {
            if (!SetField(ref _isImportProgressVisible, value)) return;
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        }
    }
    public string ImportProgressText
    {
        get => _importProgressText;
        private set => SetField(ref _importProgressText, value);
    }
    public bool IsBackupConflictResolutionVisible
    {
        get => _isBackupConflictResolutionVisible;
        private set
        {
            if (!SetField(ref _isBackupConflictResolutionVisible, value)) return;
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            NotifyCommands();
        }
    }
    public bool IsAllBackupConflictsSkipped =>
        BackupImportConflicts.Count > 0
        && BackupImportConflicts.All(value => value.IsSkipSelected);
    public bool IsAllBackupConflictsReplaced =>
        BackupImportConflicts.Count > 0
        && BackupImportConflicts.All(value => value.IsReplaceSelected);
    public bool IsBiometricEnrollmentStartVisible =>
        IsBiometricSetupAvailable && !IsBiometricEnrollmentVisible;
    public bool IsAppLockEnabled => _settings.Current.AppLockEnabled;
    public bool IsAppLockDisabled => !IsAppLockEnabled;
    public bool IsManualLockVisible => IsAccountsVisible && IsAppLockEnabled;

    public bool IsDisableAppLockConfirmationVisible
    {
        get => _isDisableAppLockConfirmationVisible;
        private set
        {
            if (!SetField(ref _isDisableAppLockConfirmationVisible, value)) return;
            NotifyCommands();
        }
    }
    public bool IsEnglishLanguageSelected => _strings.Culture.TwoLetterISOLanguageName == "en";
    public bool IsGermanLanguageSelected => _strings.Culture.TwoLetterISOLanguageName == "de";
    public bool IsFrenchLanguageSelected => _strings.Culture.TwoLetterISOLanguageName == "fr";
    public bool IsSpanishLanguageSelected => _strings.Culture.TwoLetterISOLanguageName == "es";
    public IReadOnlyList<MobileLanguageOption> Languages => LanguageOptions;
    public IReadOnlyList<AppLogLevel> LogLevels { get; } = Enum.GetValues<AppLogLevel>();
    public AppLogLevel MinimumLogLevel
    {
        get => _settings.Current.MinimumLogLevel;
        set
        {
            if (value == MinimumLogLevel) return;
            if (IsBusy)
            {
                OnPropertyChanged();
                return;
            }

            _ = SelectMinimumLogLevelAsync(value);
        }
    }
    public MobileLanguageOption SelectedLanguage
    {
        get => _queuedLanguageSelection ?? _pendingLanguageSelection ?? Languages.First(option => string.Equals(
            option.CultureName,
            _strings.Culture.Name,
            StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is null || value == SelectedLanguage) return;

            // Let the picker close and render before refreshing the localized surface.
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                if (IsBusy)
                {
                    OnPropertyChanged(nameof(SelectedLanguage));
                    return;
                }

                _ = SelectLanguageAsync(value.CultureName);
            }, DispatcherPriority.Background);
        }
    }

    private static IReadOnlyList<MobileLanguageOption> CreateLanguageOptions()
    {
        var catalog = new LocalizationCatalog();
        MobileLanguageOption Create(string culture, string key) =>
            new(culture, catalog.Get(key, LocalizationCulture.Resolve(culture)));

        return Array.AsReadOnly(new[]
        {
            Create("en", CommonStringKeys.EnglishLanguage),
            Create("de", CommonStringKeys.GermanLanguage),
            Create("fr", CommonStringKeys.FrenchLanguage),
            Create("es", CommonStringKeys.SpanishLanguage),
            Create(LocalizationCulture.SimplifiedChinese.Name, CommonStringKeys.SimplifiedChineseLanguage)
        });
    }
    public bool IsSystemThemeSelected =>
        _appearanceSettingsService?.ThemePreference == AppThemePreference.System;
    public bool IsDarkThemeSelected =>
        _appearanceSettingsService?.ThemePreference == AppThemePreference.Dark;
    public bool IsLightThemeSelected =>
        _appearanceSettingsService?.ThemePreference == AppThemePreference.Light;
    public bool ShowNextToken
    {
        get => _settings.Current.ShowNextToken;
        set
        {
            if (value == ShowNextToken) return;
            _ = SetShowNextTokenAsync(value);
        }
    }
    public bool AllowScreenshots
    {
        get => _settings.Current.AllowScreenshots;
        set
        {
            if (value == AllowScreenshots) return;
            _ = SetAllowScreenshotsAsync(value);
        }
    }

    public bool IsInitialized { get; private set; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetField(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanRetry));
            NotifyCommands();
        }
    }

    public string NotificationText
    {
        get => _notificationText;
        private set => SetField(ref _notificationText, value);
    }

    public NotificationSeverity NotificationSeverity
    {
        get => _notificationSeverity;
        private set => SetField(ref _notificationSeverity, value);
    }

    public string SetupPassword
    {
        get => _setupPassword;
        set
        {
            if (!SetField(ref _setupPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string SetupConfirmation
    {
        get => _setupConfirmation;
        set
        {
            if (!SetField(ref _setupConfirmation, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string UnlockPassword
    {
        get => _unlockPassword;
        set
        {
            if (!SetField(ref _unlockPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
            _unlockCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsBiometricAvailable
    {
        get => _isBiometricAvailable;
        private set
        {
            if (!SetField(ref _isBiometricAvailable, value)) return;
            OnPropertyChanged(nameof(IsBiometricSetupAvailable));
            OnPropertyChanged(nameof(IsBiometricEnrollmentStartVisible));
            OnPropertyChanged(nameof(IsBiometricUnavailable));
            OnPropertyChanged(nameof(IsBiometricUnlockOptionEnabled));
            OnPropertyChanged(nameof(IsSelectedPlatformUnlockAvailable));
            NotifyPlatformUnlockVisibilityChanged();
            NotifyCommands();
        }
    }

    public bool IsBiometricEnabled
    {
        get => _isBiometricEnabled;
        private set
        {
            if (!SetField(ref _isBiometricEnabled, value)) return;
            NotifyPlatformUnlockVisibilityChanged();
            OnPropertyChanged(nameof(IsBiometricSetupAvailable));
            OnPropertyChanged(nameof(IsBiometricEnrollmentStartVisible));
            NotifyCommands();
        }
    }

    public bool IsBiometricEnrollmentVisible
    {
        get => _isBiometricEnrollmentVisible;
        private set
        {
            if (!SetField(ref _isBiometricEnrollmentVisible, value)) return;
            OnPropertyChanged(nameof(IsBiometricEnrollmentStartVisible));
            NotifyCommands();
        }
    }

    public bool IsAppLockReactivationPending
    {
        get => _isReenablingAppLock;
        private set
        {
            if (!SetField(ref _isReenablingAppLock, value)) return;
            OnPropertyChanged(nameof(UnlockMethodPasswordPromptText));
        }
    }

    public string BiometricRecoveryPassword
    {
        get => _biometricRecoveryPassword;
        set
        {
            if (!SetField(ref _biometricRecoveryPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
            _enableBiometricCommand.NotifyCanExecuteChanged();
        }
    }

    public string AppLockRecoveryPassword
    {
        get => _appLockRecoveryPassword;
        set
        {
            if (!SetField(ref _appLockRecoveryPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
            _confirmDisableAppLockCommand.NotifyCanExecuteChanged();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            var hadEffectiveSearch = HasEffectiveAccountSearch;
            var previousFirstAccountId = Accounts.FirstOrDefault()?.Id;
            if (!SetField(ref _searchText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasSearchText));
            OnPropertyChanged(nameof(HasActiveAccountFilter));
            _clearSearchCommand.NotifyCanExecuteChanged();
            ApplyAccountFilter(notifyCommands: false);
            var firstAccount = Accounts.FirstOrDefault();
            if (HasEffectiveAccountSearch
                && firstAccount is not null
                && (!hadEffectiveSearch || previousFirstAccountId != firstAccount.Id))
            {
                RequestAccountReveal(
                    firstAccount.Id,
                    highlight: false,
                    alignToTop: true);
            }
        }
    }

    public string CurrentMasterPassword
    {
        get => _currentMasterPassword;
        set
        {
            if (!SetField(ref _currentMasterPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string NewMasterPassword
    {
        get => _newMasterPassword;
        set
        {
            if (!SetField(ref _newMasterPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string NewMasterPasswordConfirmation
    {
        get => _newMasterPasswordConfirmation;
        set
        {
            if (!SetField(ref _newMasterPasswordConfirmation, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public Task ClearSearchAsync()
    {
        if (HasSearchText) SearchText = string.Empty;
        return Task.CompletedTask;
    }

    public Task ClearGroupEditorSearchAsync()
    {
        if (HasGroupEditorSearchText) GroupEditorSearchText = string.Empty;
        return Task.CompletedTask;
    }

    public Task ToggleFavoritesFilterAsync()
    {
        if (!HasFavoriteAccounts && !IsFavoritesFilterSelected) return Task.CompletedTask;
        _showFavoritesOnly = !_showFavoritesOnly;
        _selectedGroupId = null;
        RefreshGroups();
        OnPropertyChanged(nameof(IsFavoritesFilterSelected));
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
        ApplyAccountFilter();
        return Task.CompletedTask;
    }

    public Task ClearGroupFilterAsync()
    {
        if (!_selectedGroupId.HasValue) return Task.CompletedTask;
        _selectedGroupId = null;
        RefreshGroups();
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
        ApplyAccountFilter();
        return Task.CompletedTask;
    }

#if DEBUG
    private const string DebugSyntheticAccountMarker = "otp-harbor-debug-load-test:";

    public async Task<bool> AddDebugSyntheticAccountsAsync(int count = 600)
    {
        if (!_authorization.State.IsUnlocked || IsBusy || count is < 1 or > 5000)
            return false;

        IsBusy = true;
        CancelCodeRefresh();
        var completed = false;
        try
        {
            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            if (loaded.IsFailed) return false;

            var accounts = loaded.Value
                .Where(account => !IsDebugSyntheticAccount(account))
                .ToList();
            var groups = new[]
            {
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000001"), "Load Test 1", "#4C956C"),
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000002"), "Load Test 2", "#18A999"),
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000003"), "Load Test 3", "#4F6BED"),
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000004"), "Load Test 4", "#F59E0B"),
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000005"), "Load Test 5", "#E45757"),
                new AccountGroup(new Guid("10000000-0000-0000-0000-000000000006"), "Load Test 6", "#B455C7")
            };
            for (var index = 1; index <= count; index++)
            {
                accounts.Add(new Account(
                    Guid.NewGuid(),
                    $"Debug Service {index:0000}",
                    "JBSWY3DPEHPK3PXP",
                    $"{DebugSyntheticAccountMarker}{index:0000}",
                    index % 10 == 0 ? 60 : TotpPeriodPolicy.DefaultSeconds,
                    groups[(index - 1) % groups.Length],
                    isFavorite: index % 8 == 0));
            }

            var saved = await _accountManager.CommitImportAsync(accounts);
            if (saved.IsFailed) return false;
            await LoadAccountsAsync();
            completed = true;
            return true;
        }
        finally
        {
            IsBusy = false;
            if (!completed) StartCodeRefresh();
        }
    }

    public async Task<bool> DeleteDebugSyntheticAccountsAsync()
    {
        if (!_authorization.State.IsUnlocked || IsBusy) return false;

        IsBusy = true;
        CancelCodeRefresh();
        var completed = false;
        try
        {
            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            if (loaded.IsFailed) return false;
            var retained = loaded.Value
                .Where(account => !IsDebugSyntheticAccount(account))
                .ToArray();
            if (retained.Length == loaded.Value.Count)
            {
                completed = true;
                StartCodeRefresh();
                return true;
            }

            var saved = await _accountManager.CommitImportAsync(retained);
            if (saved.IsFailed) return false;
            _showFavoritesOnly = false;
            _selectedGroupId = null;
            await LoadAccountsAsync();
            completed = true;
            return true;
        }
        finally
        {
            IsBusy = false;
            if (!completed) StartCodeRefresh();
        }
    }

    public async Task<bool> ImportAccountsAsync(
        Stream jsonStream,
        string fileName = "otp-harbor-load-test-500.json",
        CancellationToken cancellationToken = default)
    {
        if (!_authorization.State.IsUnlocked
            || IsBusy
            || !Path.GetExtension(fileName).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ArgumentNullException.ThrowIfNull(jsonStream);
        IsBusy = true;
        CancelCodeRefresh();
        BeginImportProgress(MobileStringKeys.ImportingAccounts);
        var completed = false;
        try
        {
            var decoded = await _exportService.ImportFromStreamAsync(
                jsonStream,
                fileName,
                cancellationToken: cancellationToken);
            if (decoded.IsFailed || decoded.Value.Count == 0) return false;
            var imported = await _accountImport.ImportAsync(
                decoded.Value,
                ImportConflictStrategy.SkipExisting,
                (_, _) => Task.FromResult(true),
                cancellationToken);
            if (imported.IsFailed
                || imported.Value.Status != AccountImportStatus.Completed)
            {
                return false;
            }

            await LoadAccountsAsync();
            completed = true;
            return true;
        }
        finally
        {
            EndImportProgress();
            IsBusy = false;
            if (!completed) StartCodeRefresh();
        }
    }

    public async Task<bool> DeleteAllAccountsAsync()
    {
        if (!_authorization.State.IsUnlocked || IsBusy) return false;

        IsBusy = true;
        CancelCodeRefresh();
        var completed = false;
        try
        {
            var saved = await _accountManager.CommitImportAsync([]);
            if (saved.IsFailed) return false;
            _showFavoritesOnly = false;
            _selectedGroupId = null;
            await LoadAccountsAsync();
            completed = true;
            return true;
        }
        finally
        {
            IsBusy = false;
            if (!completed) StartCodeRefresh();
        }
    }

    private static bool IsDebugSyntheticAccount(Account account) =>
        account.AccountName?.StartsWith(
            DebugSyntheticAccountMarker,
            StringComparison.Ordinal) == true;
#endif

    public string BackupPassword
    {
        get => _backupPassword;
        set
        {
            if (!SetField(ref _backupPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string BackupPasswordConfirmation
    {
        get => _backupPasswordConfirmation;
        set
        {
            if (!SetField(ref _backupPasswordConfirmation, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string ImportPassword
    {
        get => _importPassword;
        set
        {
            if (!SetField(ref _importPassword, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public MobileAccountItem? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (IsDeleteConfirmationVisible && value?.Id != _pendingDeleteAccountId) return;
            if (!SetField(ref _selectedAccount, value)) return;
            ClearQrImage();
            NotifyCommands();
        }
    }

    public MobileAccountRevealRequest? AccountRevealRequest
    {
        get => _accountRevealRequest;
        private set => SetField(ref _accountRevealRequest, value);
    }

    public MobileAccountGroupRevealRequest? GroupRevealRequest
    {
        get => _groupRevealRequest;
        private set => SetField(ref _groupRevealRequest, value);
    }

    public bool IsGroupEditorVisible
    {
        get => _isGroupEditorVisible;
        private set
        {
            if (!SetField(ref _isGroupEditorVisible, value)) return;
            OnPropertyChanged(nameof(IsAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            OnPropertyChanged(nameof(GroupEditorTitle));
            OnPropertyChanged(nameof(IsCreatingGroup));
            OnPropertyChanged(nameof(IsEditingGroup));
            NotifyCommands();
        }
    }

    public bool IsCreatingGroup => IsGroupEditorVisible && !_editingGroupId.HasValue;
    public bool IsEditingGroup => IsGroupEditorVisible && _editingGroupId.HasValue;

    public bool IsDeleteGroupConfirmationVisible
    {
        get => _isDeleteGroupConfirmationVisible;
        private set
        {
            if (!SetField(ref _isDeleteGroupConfirmationVisible, value)) return;
            OnPropertyChanged(nameof(GroupDeletePrompt));
            NotifyCommands();
        }
    }

    public string GroupEditorName
    {
        get => _groupEditorName;
        set
        {
            if (!SetField(ref _groupEditorName, value ?? string.Empty)) return;
            GroupEditorMessage = string.Empty;
            ClearErrorNotification();
        }
    }

    public string GroupEditorSearchText
    {
        get => _groupEditorSearchText;
        set
        {
            if (!SetField(ref _groupEditorSearchText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasGroupEditorSearchText));
            _clearGroupEditorSearchCommand.NotifyCanExecuteChanged();
            ApplyGroupEditorSearch();
        }
    }

    public string GroupEditorMessage
    {
        get => _groupEditorMessage;
        private set => SetField(ref _groupEditorMessage, value);
    }

    public IReadOnlyList<MobileGroupColorOption> GroupColorOptions
    {
        get => _groupColorOptions;
        private set => SetField(ref _groupColorOptions, value);
    }

    public MobileGroupColorOption? SelectedGroupColor
    {
        get => _selectedGroupColor;
        set => SetField(ref _selectedGroupColor, value);
    }

    public string GroupEditorTitle => Get(IsEditingGroup
        ? MobileStringKeys.EditGroup
        : MobileStringKeys.CreateGroup);

    public string GroupDeletePrompt => string.Format(
        Get(MobileStringKeys.DeleteGroupPrompt),
        GroupEditorName);

    public bool IsEditorVisible
    {
        get => _isEditorVisible;
        private set
        {
            if (!SetField(ref _isEditorVisible, value)) return;
            OnPropertyChanged(nameof(IsAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            OnPropertyChanged(nameof(CanHandleSystemBack));
            OnPropertyChanged(nameof(EditorTitle));
            OnPropertyChanged(nameof(EditorSecretPlaceholder));
            NotifyCommands();
        }
    }

    public bool IsAccountEditorExitConfirmationVisible
    {
        get => _isAccountEditorExitConfirmationVisible;
        private set
        {
            if (!SetField(ref _isAccountEditorExitConfirmationVisible, value)) return;
            NotifyCommands();
        }
    }

    public bool HasUnsavedAccountChanges =>
        IsEditorVisible
        && _accountEditorBaseline is not null
        && _accountEditorBaseline != CaptureAccountEditorSnapshot();

    public bool IsDeleteConfirmationVisible
    {
        get => _isDeleteConfirmationVisible;
        private set
        {
            if (!SetField(ref _isDeleteConfirmationVisible, value)) return;
            OnPropertyChanged(nameof(IsNativeAccountListVisible));
            OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
            OnPropertyChanged(nameof(IsSharedDeleteConfirmationVisible));
            if (!value)
            {
                _isDeleteWithoutBackupWarning = false;
                _pendingDeleteAccountId = null;
                _pendingDeleteDisplayName = string.Empty;
                OnPropertyChanged(nameof(DeleteConfirmTitle));
                OnPropertyChanged(nameof(DeletePrompt));
                OnPropertyChanged(nameof(DeleteConfirmationActionText));
            }
            NotifyCommands();
        }
    }

    public void UseNativeDeleteConfirmation()
    {
        if (_usesNativeDeleteConfirmation) return;
        _usesNativeDeleteConfirmation = true;
        OnPropertyChanged(nameof(IsNativeAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(IsSharedDeleteConfirmationVisible));
    }

    public string EditorIssuer
    {
        get => _editorIssuer;
        set
        {
            if (!SetField(ref _editorIssuer, value ?? string.Empty)) return;
            EditorIssuerMessage = string.Empty;
            ClearErrorNotification();
        }
    }

    public string EditorAccountName
    {
        get => _editorAccountName;
        set
        {
            if (!SetField(ref _editorAccountName, value ?? string.Empty)) return;
            ClearErrorNotification();
        }
    }

    public string EditorSecret
    {
        get => _editorSecret;
        set
        {
            if (!SetField(ref _editorSecret, value ?? string.Empty)) return;
            EditorSecretMessage = string.Empty;
            ClearErrorNotification();
        }
    }

    public string EditorSecretAuthorizationPassword
    {
        get => _editorSecretAuthorizationPassword;
        set
        {
            if (!SetField(ref _editorSecretAuthorizationPassword, value ?? string.Empty)) return;
            EditorSecretMessage = string.Empty;
            _confirmEditorSecretAuthorizationCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsEditorSecretPasswordPromptVisible
    {
        get => _isEditorSecretPasswordPromptVisible;
        private set
        {
            if (!SetField(ref _isEditorSecretPasswordPromptVisible, value)) return;
            _confirmEditorSecretAuthorizationCommand.NotifyCanExecuteChanged();
            _cancelEditorSecretAuthorizationCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsEditorSecretRevealed
    {
        get => _isEditorSecretRevealed;
        set => SetField(ref _isEditorSecretRevealed, value);
    }

    public int EditorAlgorithmIndex
    {
        get => _editorAlgorithmIndex;
        set => SetField(ref _editorAlgorithmIndex, value);
    }

    public string EditorAlgorithm => EditorAlgorithmIndex switch
    {
        0 => "SHA1",
        1 => "SHA256",
        2 => "SHA512",
        _ => string.Empty
    };

    public IReadOnlyList<int> DigitOptions { get; } = [6, 8];

    public int EditorDigits
    {
        get => _editorDigits;
        set => SetField(ref _editorDigits, value);
    }

    public int? EditorPeriodSeconds
    {
        get => _editorPeriodSeconds;
        set
        {
            if (!SetField(ref _editorPeriodSeconds, value)) return;
            OnPropertyChanged(nameof(HasEditorPeriodSeconds));
            _clearEditorPeriodCommand.NotifyCanExecuteChanged();
            EditorPeriodMessage = string.Empty;
            ClearErrorNotification();
        }
    }

    public bool HasEditorPeriodSeconds => EditorPeriodSeconds.HasValue;

    public bool EditorIsFavorite
    {
        get => _editorIsFavorite;
        set => SetField(ref _editorIsFavorite, value);
    }

    public IReadOnlyList<MobileBrandIconOption> EditorBrandIconOptions
    {
        get => _editorBrandIconOptions;
        private set
        {
            if (!SetField(ref _editorBrandIconOptions, value)) return;
            ApplyAccountBrandIconFilter();
            OnPropertyChanged(nameof(HasBrandIconChoices));
            OnPropertyChanged(nameof(HasSearchableBrandIcons));
            OnPropertyChanged(nameof(HasNoInstalledBrandIconPack));
            OnPropertyChanged(nameof(AccountBrandIconResultsMaxHeight));
            _openAccountBrandIconPickerCommand.NotifyCanExecuteChanged();
        }
    }

    public IReadOnlyList<MobileBrandIconOption> FilteredEditorBrandIconOptions
    {
        get => _filteredEditorBrandIconOptions;
        private set
        {
            if (!SetField(ref _filteredEditorBrandIconOptions, value)) return;
            OnPropertyChanged(nameof(HasNoBrandIconSearchResults));
        }
    }

    public bool IsAccountBrandIconPickerVisible
    {
        get => _isAccountBrandIconPickerVisible;
        private set
        {
            if (!SetField(ref _isAccountBrandIconPickerVisible, value)) return;
            OnPropertyChanged(nameof(CanHandleSystemBack));
            _closeAccountBrandIconPickerCommand.NotifyCanExecuteChanged();
            _clearAccountBrandIconSearchCommand.NotifyCanExecuteChanged();
            _selectAccountBrandIconCommand.NotifyCanExecuteChanged();
        }
    }

    public string AccountBrandIconSearchText
    {
        get => _accountBrandIconSearchText;
        set
        {
            if (!SetField(ref _accountBrandIconSearchText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasAccountBrandIconSearchText));
            OnPropertyChanged(nameof(HasNoBrandIconSearchResults));
            ApplyAccountBrandIconFilter();
            _clearAccountBrandIconSearchCommand.NotifyCanExecuteChanged();
        }
    }

    public bool HasAccountBrandIconSearchText =>
        !string.IsNullOrWhiteSpace(AccountBrandIconSearchText);
    public bool HasSearchableBrandIcons => _brandIconCatalogInitialized
        && _brandIconPackService?.AvailableBrands.Count > 0;
    public bool HasNoInstalledBrandIconPack => !HasSearchableBrandIcons;
    public bool HasNoBrandIconSearchResults =>
        HasSearchableBrandIcons
        && HasAccountBrandIconSearchText
        && FilteredEditorBrandIconOptions.Count == 0;
    public double AccountBrandIconResultsMaxHeight =>
        HasSearchableBrandIcons ? 360d : 66d;

    public MobileBrandIconOption? SelectedEditorBrandIconOption
    {
        get => _selectedEditorBrandIconOption;
        set
        {
            if (value?.IsCustomPickerAction == true)
            {
                _brandIconSelectionBeforeCustomPicker = _selectedEditorBrandIconOption;
                _isCustomIconPickerSelectionPending = true;
                if (_importCustomIconCommand.CanExecute(null))
                    _importCustomIconCommand.Execute(null);
                else
                    RestoreBrandIconSelectionAfterCustomPicker();
                return;
            }
            CompleteCustomIconPickerSelection();
            if (!SetField(ref _selectedEditorBrandIconOption, value)) return;
            NotifySelectedBrandIconProperties();
        }
    }

    public bool HasBrandIconChoices => EditorBrandIconOptions.Count > 1;
    public string SelectedEditorBrandIconDisplayName =>
        SelectedEditorBrandIconOption?.DisplayNameForDisplay
        ?? Get(MobileStringKeys.AutomaticBrandIcon);
    public string SelectedEditorBrandIconFileName =>
        SelectedEditorBrandIconOption?.FileName ?? string.Empty;
    public bool HasSelectedEditorBrandIconFileName =>
        !string.IsNullOrWhiteSpace(SelectedEditorBrandIconFileName);
    public bool HasSelectedEditorCustomIconFileName =>
        (SelectedEditorBrandIconOption?.IsPendingCustomIcon == true
            || SelectedEditorBrandIconOption?.Id?.StartsWith("custom_", StringComparison.Ordinal) == true)
        && HasSelectedEditorBrandIconFileName;
    public string SelectedEditorCustomIconFileName =>
        HasSelectedEditorCustomIconFileName
            ? string.Format(
                CultureInfo.CurrentCulture,
                Get(MobileStringKeys.CustomIconFileName),
                Shared.Presentation.IconNameDisplayPolicy.Truncate(
                    SelectedEditorBrandIconFileName))
            : string.Empty;

    public Task ClearEditorPeriodAsync()
    {
        EditorPeriodSeconds = null;
        return Task.CompletedTask;
    }

    public Task OpenAccountBrandIconPickerAsync()
    {
        if (!IsEditorVisible || !HasSearchableBrandIcons || IsBusy)
            return Task.CompletedTask;

        AccountBrandIconSearchText = string.Empty;
        IsAccountBrandIconPickerVisible = true;
        return Task.CompletedTask;
    }

    public Task CloseAccountBrandIconPickerAsync()
    {
        CloseAccountBrandIconPicker();
        return Task.CompletedTask;
    }

    public Task ClearAccountBrandIconSearchAsync()
    {
        AccountBrandIconSearchText = string.Empty;
        return Task.CompletedTask;
    }

    public Task SelectAccountBrandIconAsync(MobileBrandIconOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (!IsAccountBrandIconPickerVisible || IsBusy)
            return Task.CompletedTask;

        CloseAccountBrandIconPicker();
        SelectedEditorBrandIconOption = option;
        return Task.CompletedTask;
    }

    public string EditorIssuerMessage
    {
        get => _editorIssuerMessage;
        private set => SetField(ref _editorIssuerMessage, value);
    }

    public string EditorSecretMessage
    {
        get => _editorSecretMessage;
        private set => SetField(ref _editorSecretMessage, value);
    }

    public string EditorPeriodMessage
    {
        get => _editorPeriodMessage;
        private set => SetField(ref _editorPeriodMessage, value);
    }

    public bool IsAdvancedOptionsExpanded
    {
        get => _isAdvancedOptionsExpanded;
        set => SetField(ref _isAdvancedOptionsExpanded, value);
    }

    public string EditorTitle => Get(_editingAccountId.HasValue
        ? MobileStringKeys.EditorEditTitle
        : MobileStringKeys.EditorAddTitle);

    public bool IsEditingExistingAccount => _editingAccountId.HasValue;

    public bool RequiresEditorSecretAuthorization =>
        IsEditingExistingAccount && !_isEditorSecretAuthorized;

    public bool IsEditorSecretRevealAuthorized =>
        !IsEditingExistingAccount || _isEditorSecretAuthorized;

    public string EditorSecretPlaceholder => Get(_editingAccountId.HasValue
        ? MobileStringKeys.SecretOptionalOnEdit
        : MobileStringKeys.Secret);

    public string AuthorizeAccountSecretEditText =>
        Get(MobileStringKeys.AuthorizeAccountSecretEdit);

    public string AccountSecretAuthorizationPromptText =>
        Get(MobileStringKeys.AccountSecretAuthorizationPrompt);

    public string DeletePrompt => _isDeleteWithoutBackupWarning
        ? Get(MobileStringKeys.DeleteWithoutBackupPrompt)
        : string.Format(Get(MobileStringKeys.DeleteAccountPrompt), _pendingDeleteDisplayName);
    public string DeleteWarningText => _isDeleteWithoutBackupWarning
        ? DeletePrompt
        : Get(MobileStringKeys.DeleteAccountWarning);

    public string StartingText => Get(MobileStringKeys.Starting);
    public string AppTitle => Get(MobileStringKeys.AppTitle);
    public string RetryText => Get(MobileStringKeys.Retry);
    public string OnboardingAddAccountsTitleText => Get(MobileStringKeys.OnboardingAddTitle);
    public string OnboardingOrganizeAccountsTitleText => Get(MobileStringKeys.OnboardingOrganizeTitle);
    public string OnboardingSkipText => Get(MobileStringKeys.OnboardingSkip);
    public string OnboardingBackText => Get(MobileStringKeys.OnboardingBack);
    public string OnboardingNextText => Get(MobileStringKeys.OnboardingContinue);
    public string OnboardingFinishText => Get(MobileStringKeys.OnboardingSetUpVault);
    public string SetupTitle => Get(MobileStringKeys.SetupTitle);
    public string SetupDescription => Get(MobileStringKeys.SetupDescription);
    public string SetupPasswordHeadingText => Get(MobileStringKeys.CreatePasswordHeading);
    public string SetupPasswordWarningText => Get(MobileStringKeys.SetupPasswordWarning);
    public string SetupExistingBackupText => Get(MobileStringKeys.SetupExistingBackup);
    public string SetupBackupAdviceText => Get(MobileStringKeys.SetupBackupAdvice);
    public string MasterPasswordText => Get(MobileStringKeys.MasterPassword);
    public string ConfirmPasswordText => Get(MobileStringKeys.ConfirmPassword);
    public string ChangeMasterPasswordText => Get(MobileStringKeys.ChangeMasterPassword);
    public string ChangeMasterPasswordDescriptionText =>
        Get(MobileStringKeys.ChangeMasterPasswordDescription);
    public string CurrentPasswordText => Get(MobileStringKeys.CurrentPassword);
    public string NewPasswordText => Get(MobileStringKeys.NewPassword);
    public string NewPasswordPlaceholderText => Get(CommonStringKeys.NewPasswordPlaceholder);
    public string RepeatPasswordPlaceholderText => Get(CommonStringKeys.RepeatPasswordPlaceholder);
    public string RevealPasswordText => Get(MobileStringKeys.RevealPassword);
    public string RevealPasswordHelpText => Get(MobileStringKeys.RevealPasswordHelp);
    public string CreateVaultText => Get(MobileStringKeys.CreateVault);
    public string UnlockTitle => Get(MobileStringKeys.UnlockTitle);
    public string UnlockDescription => Get(IsUnlockPasswordEntryVisible ? MobileStringKeys.UnlockDescription
        : IsDeviceCredentialUnlockSelected ? MobileStringKeys.LockScreenDeviceDescription : MobileStringKeys.LockScreenBiometricDescription);
    public string UnlockText => Get(MobileStringKeys.Unlock);
    public string AccountsTitle => Get(MobileStringKeys.AccountsTitle);
    public string NoAccountsText => Get(MobileStringKeys.NoAccounts);
    public string SetUpFirstAccountText => Get(MobileStringKeys.SetUpFirstAccount);
    public string AddAccountText => Get(MobileStringKeys.AddAccount);
    public string EditAccountText => Get(MobileStringKeys.EditAccount);
    public string DeleteAccountText => Get(MobileStringKeys.DeleteAccount);
    public string LockText => Get(MobileStringKeys.Lock);
    public string IssuerText => Get(MobileStringKeys.Issuer);
    public string IssuerPlaceholderText => Get(MobileStringKeys.IssuerPlaceholder);
    public string AccountNameText => Get(MobileStringKeys.AccountName);
    public string AdvancedOptionsText => Get(MobileStringKeys.AdvancedOptions);
    public string TotpAlgorithmText => Get(MobileStringKeys.TotpAlgorithm);
    public string TotpDigitsText => Get(MobileStringKeys.TotpDigits);
    public string TotpSha1Text => Get(MobileStringKeys.TotpSha1);
    public string TotpSha256Text => Get(MobileStringKeys.TotpSha256);
    public string TotpSha512Text => Get(MobileStringKeys.TotpSha512);
    public string TotpPeriodText => Get(MobileStringKeys.TotpPeriod);
    public string ClearPeriodText => Get(MobileStringKeys.ClearPeriod);
    public string TotpPeriodHelpText => Get(MobileStringKeys.TotpPeriodHelp);
    public string SaveText => Get(MobileStringKeys.Save);
    public string CancelText => Get(MobileStringKeys.Cancel);
    public string CopyCodeText => Get(MobileStringKeys.CopyCode);
    public string DeleteConfirmTitle => Get(_isDeleteWithoutBackupWarning
        ? MobileStringKeys.DeleteWithoutBackupTitle
        : MobileStringKeys.DeleteConfirmTitle);
    public string DeleteConfirmationActionText => Get(_isDeleteWithoutBackupWarning
        ? MobileStringKeys.DeleteAnyway
        : MobileStringKeys.Delete);
    public string DeleteText => Get(MobileStringKeys.Delete);
    public string BiometricUnlockText => IsDeviceCredentialUnlockSelected
        ? Get(MobileStringKeys.UnlockWithDevicePin)
        : Get(MobileStringKeys.BiometricUnlock);
    public string BiometricSetupTitle => Get(MobileStringKeys.BiometricSetupTitle);
    public string BiometricSetupDescription => Get(MobileStringKeys.BiometricSetupDescription);
    public string BiometricEnableText => Get(MobileStringKeys.BiometricEnable);
    public string BiometricEnabledText => Get(MobileStringKeys.BiometricEnabled);
    public string BiometricUnavailableText => Get(MobileStringKeys.BiometricUnavailable);
    public string UnlockMethodTitleText => Get(MobileStringKeys.UnlockMethodTitle);
    public string UnlockMethodDescriptionText => Get(MobileStringKeys.UnlockMethodDescription);
    public string UnlockWithPasswordText => Get(MobileStringKeys.UnlockWithPassword);
    public string UnlockWithBiometricsText => Get(MobileStringKeys.UnlockWithBiometrics);
    public string UnlockWithDevicePinText => Get(MobileStringKeys.UnlockWithDevicePin);
    public string DeviceCredentialUnlockButtonText =>
        Get(MobileStringKeys.DeviceCredentialUnlockButton);
    public string DevicePinUnavailableText => Get(MobileStringKeys.DevicePinUnavailable);
    public string UnlockMethodPasswordPromptText => Get(
        IsAppLockReactivationPending
            ? MobileStringKeys.EnableAppLockPasswordPrompt
            : MobileStringKeys.UnlockMethodPasswordPrompt);
    public string ApplyUnlockMethodText => Get(MobileStringKeys.ApplyUnlockMethod);
    public string CodesText => Get(MobileStringKeys.Codes);
    public string SettingsText => Get(MobileStringKeys.Settings);
    public string CloseSettingsText => Get(MobileStringKeys.CloseSettings);
    public string BackToSettingsText => Get(MobileStringKeys.BackToSettings);
    public string AppearanceSettingsDescriptionText =>
        Get(MobileStringKeys.AppearanceSettingsDescription);
    public string BrandIconSettingsDescriptionText =>
        Get(MobileStringKeys.BrandIconSettingsDescription);
    public string SecuritySettingsDescriptionText =>
        Get(MobileStringKeys.SecuritySettingsDescription);
    public string BackupSettingsDescriptionText =>
        Get(MobileStringKeys.BackupSettingsDescription);
    public string ImportExportSettingsDescriptionText =>
        Get(MobileStringKeys.ImportExportSettingsDescription);
    public string MiscellaneousText => Get(MobileStringKeys.Miscellaneous);
    public string MiscSettingsDescriptionText => Get(MobileStringKeys.MiscSettingsDescription);
    public string LoggingLevelText => Get(MobileStringKeys.LoggingLevel);
    public string ExportDiagnosticLogText => Get(MobileStringKeys.ExportDiagnosticLog);
    public string EmailDiagnosticLogText => Get(MobileStringKeys.EmailDiagnosticLog);
    public string ReportProblemTitleText => Get(MobileStringKeys.ReportProblemTitle);
    public string ReportOnGitHubText => Get(MobileStringKeys.ReportOnGitHub);
    public string GitHubReportNoticeText => Get(MobileStringKeys.GitHubReportNotice);
    public string DiagnosticLogSharingNoticeText =>
        Get(MobileStringKeys.DiagnosticLogSharingNotice);
    public string FaqText => Get(MobileStringKeys.Faq);
    public string FaqSettingsDescriptionText => Get(MobileStringKeys.FaqSettingsDescription);
    public string FaqMasterPasswordRecoveryQuestionText => Get(MobileStringKeys.FaqMasterPasswordRecoveryQuestion);
    public string FaqMasterPasswordRecoveryAnswerText => Get(MobileStringKeys.FaqMasterPasswordRecoveryAnswer);
    public string FaqOlderVaultsQuestionText => Get(MobileStringKeys.FaqOlderVaultsQuestion);
    public string FaqOlderVaultsAnswerText => Get(MobileStringKeys.FaqOlderVaultsAnswer);
    public string FaqImportIconPacksIntroText => Get(MobileStringKeys.FaqImportIconPacksIntro);
    public string FaqImportIconPacksStepsTitleText => Get(MobileStringKeys.FaqImportIconPacksStepsTitle);
    public string FaqImportIconPacksDownloadTitleText => Get(MobileStringKeys.FaqImportIconPacksDownloadTitle);
    public string FaqImportIconPacksBuildTitleText => Get(MobileStringKeys.FaqImportIconPacksBuildTitle);
    public string FaqImportIconPacksImportTitleText => Get(MobileStringKeys.FaqImportIconPacksImportTitle);
    public string FaqImportIconPacksCustomTitleText => Get(MobileStringKeys.FaqImportIconPacksCustomTitle);
    public string FaqIconPackFileExtensionText => Get(MobileStringKeys.FaqIconPackFileExtension);
    public string FaqCreateBackupQuestionText => Get(MobileStringKeys.FaqCreateBackupQuestion);
    public string FaqCreateBackupAnswerText => Get(MobileStringKeys.FaqCreateBackupAnswer);
    public string FaqImportIconPacksQuestionText =>
        Get(MobileStringKeys.FaqImportIconPacksQuestion);
    public string FaqImportIconPacksStepDownloadText =>
        Get(MobileStringKeys.FaqImportIconPacksStepDownload);
    public string FaqImportIconPacksDownloadLinkText =>
        Get(MobileStringKeys.FaqImportIconPacksDownloadLink);
    public string FaqImportIconPacksStepBuildText =>
        Get(MobileStringKeys.FaqImportIconPacksStepBuild);
    public string FaqImportIconPacksStepImportText =>
        Get(MobileStringKeys.FaqImportIconPacksStepImport);
    public string FaqImportIconPacksCustomIconTipText =>
        Get(MobileStringKeys.FaqImportIconPacksCustomIconTip);
    public string FaqImportIconPacksSourcesText => Get(MobileStringKeys.FaqImportIconPacksSources);
    public string FaqSimpleIconsOfficialLinkText => Get(MobileStringKeys.FaqSimpleIconsOfficialLink);
    public string FaqAegisIconPackDocsLinkText => Get(MobileStringKeys.FaqAegisIconPackDocsLink);
    public string FaqDashboardIconsLegalLinkText => Get(MobileStringKeys.FaqDashboardIconsLegalLink);
    public string FaqImportIconPacksDisclaimerText => Get(MobileStringKeys.FaqImportIconPacksDisclaimer);
    public string FaqImportFormatsQuestionText => Get(MobileStringKeys.FaqImportFormatsQuestion);
    public string FaqImportFormatsIntroText => Get(MobileStringKeys.FaqImportFormatsIntro);
    public string FaqImportFormatsSupportedText => Get(MobileStringKeys.FaqImportFormatsSupported);
    public string FaqImportFormatsAegisTitleText => Get(MobileStringKeys.FaqImportFormatsAegisTitle);
    public string FaqImportFormatsAegisDescriptionText => Get(MobileStringKeys.FaqImportFormatsAegisDescription);
    public string FaqImportFormatsAegisExampleText => Get(MobileStringKeys.FaqImportFormatsAegisExample);
    public string FaqImportFormatsTwoFasTitleText => Get(MobileStringKeys.FaqImportFormatsTwoFasTitle);
    public string FaqImportFormatsTwoFasDescriptionText => Get(MobileStringKeys.FaqImportFormatsTwoFasDescription);
    public string FaqImportFormatsTwoFasExampleText => Get(MobileStringKeys.FaqImportFormatsTwoFasExample);
    public string FaqImportFormatsOtpAuthTitleText => Get(MobileStringKeys.FaqImportFormatsOtpAuthTitle);
    public string FaqImportFormatsOtpAuthDescriptionText => Get(MobileStringKeys.FaqImportFormatsOtpAuthDescription);
    public string FaqImportFormatsOtpAuthExampleText => Get(MobileStringKeys.FaqImportFormatsOtpAuthExample);
    public string LanguageText => Get(MobileStringKeys.Language);
    public string AppearanceText => Get(MobileStringKeys.Appearance);
    public string ThemeText => Get(MobileStringKeys.Theme);
    public string ThemeFollowSystemText => Get(MobileStringKeys.ThemeFollowSystem);
    public string ThemeDarkText => Get(MobileStringKeys.ThemeDark);
    public string ThemeLightText => Get(MobileStringKeys.ThemeLight);
    public string ShowNextTokenText => Get(MobileStringKeys.ShowNextToken);
    public string ShowNextTokenHelpText => Get(MobileStringKeys.ShowNextTokenHelp);
    public string AllowScreenshotsText => Get(MobileStringKeys.AllowScreenshots);
    public string AllowScreenshotsHelpText => Get(MobileStringKeys.AllowScreenshotsHelp);
    public string SecurityText => Get(MobileStringKeys.Security);
    public string AppLockTitleText => Get(MobileStringKeys.AppLockTitle);
    public string AppLockEnabledDescriptionText =>
        Get(MobileStringKeys.AppLockEnabledDescription);
    public string AppLockDisabledDescriptionText =>
        Get(MobileStringKeys.AppLockDisabledDescription);
    public string DisableAppLockText => Get(MobileStringKeys.DisableAppLock);
    public string DeactivateAppLockConfirmationText => Get(MobileStringKeys.AppLockDeactivateAction);
    public string EnableAppLockText => Get(MobileStringKeys.EnableAppLock);
    public string AppLockActionText => IsAppLockEnabled
        ? DisableAppLockText
        : EnableAppLockText;
    public string DisableAppLockWarningText => Get(MobileStringKeys.DisableAppLockWarning);
    public string SearchAccountsText => Get(MobileStringKeys.SearchAccounts);
    public string SearchBrandIconsText => Get(MobileStringKeys.SearchBrandIcons);
    public string ClearSearchText => Get(MobileStringKeys.ClearSearch);
    public string FavoritesText => Get(MobileStringKeys.Favorites);
    public string FavoriteAccountText => Get(MobileStringKeys.FavoriteAccount);
    public string AddToFavoritesText => Get(MobileStringKeys.AddToFavorites);
    public string RemoveFromFavoritesText => Get(MobileStringKeys.RemoveFromFavorites);
    public string CreateGroupText => Get(MobileStringKeys.CreateGroup);
    public string EditGroupText => Get(MobileStringKeys.EditGroup);
    public string DeleteGroupText => Get(MobileStringKeys.DeleteGroup);
    public string GroupNameText => Get(MobileStringKeys.GroupName);
    public string GroupColorText => Get(MobileStringKeys.GroupColor);
    public string GroupAccountsText => Get(MobileStringKeys.GroupAccounts);
    public string NoSearchResultsText => HasEffectiveAccountSearch && SearchScopeName is { } scope
        ? string.Format(Get(MobileStringKeys.NoMatchesInScope), scope)
        : Get(MobileStringKeys.NoSearchResults);
    public string AccountSwipeHintText => Get(MobileStringKeys.AccountSwipeHint);
    public string ScanQrText => Get(MobileStringKeys.ScanQr);
    public string FormatAccountTimeRemaining(int seconds) =>
        string.Format(_strings.Culture, Get(MobileStringKeys.AccountTimeRemaining), seconds);
    public string ImportExportText => Get(MobileStringKeys.ImportExport);
    public string ImportSectionText => Get(MobileStringKeys.ImportSection);
    public string ExportSectionText => Get(MobileStringKeys.ExportSection);
    public string ImportGoogleQrText => Get(MobileStringKeys.ImportGoogleQr);
    public string ImportGoogleQrDescriptionText =>
        Get(MobileStringKeys.ImportGoogleQrDescription);
    public string QrImportReviewTitle => Get(MobileStringKeys.QrImportReviewTitle);
    public string QrImportChangedAccountsText =>
        Get(MobileStringKeys.QrImportChangedAccounts);
    public string ImportCancelText => Get(MobileStringKeys.ImportCancel);
    public string CloseText => Get(MobileStringKeys.Close);
    public string KeepBothAllText => Get(MobileStringKeys.KeepBothAll);
    public string UpdateExistingText => Get(MobileStringKeys.UpdateExisting);
    public string KeepBothText => Get(MobileStringKeys.KeepBoth);
    public string ShowQrText => Get(MobileStringKeys.ShowQr);
    public string DismissQrText => Get(MobileStringKeys.DismissQr);
    public string QrPrivacyNoticeText => Get(MobileStringKeys.QrPrivacyNotice);
    public string BackupTitle => Get(TOTP.Avalonia.Shared.Import.MigrationStringKeys.DataAndBackup);
    public bool IsAutomaticBackupConfigured => _automaticBackup?.Status.IsConfigured == true;
    public string AutomaticBackupsText => Get(MobileStringKeys.AutomaticBackups);
    public string AutomaticBackupDescriptionText => Get(MobileStringKeys.AutomaticBackupDescription);
    public string AutomaticBackupStatusText => (_automaticBackup?.Status.Kind ?? AutomaticBackupStatusKind.NotConfigured) switch
    {
        AutomaticBackupStatusKind.BackingUp => Get(MobileStringKeys.AutomaticBackupRunning),
        AutomaticBackupStatusKind.UpToDate => Get(MobileStringKeys.AutomaticBackupUpToDate),
        AutomaticBackupStatusKind.Succeeded => Get(MobileStringKeys.AutomaticBackupCreated),
        AutomaticBackupStatusKind.Failed => Get(MobileStringKeys.AutomaticBackupFailed),
        AutomaticBackupStatusKind.DestinationUnavailable => Get(MobileStringKeys.AutomaticBackupDestinationUnavailable),
        AutomaticBackupStatusKind.Ready => Get(MobileStringKeys.AutomaticBackupReady),
        _ => Get(MobileStringKeys.AutomaticBackupNotConfigured)
    };
    public string AutomaticBackupDestinationText => IsAutomaticBackupConfigured
        ? string.Format(
            CultureInfo.CurrentCulture,
            Get(MobileStringKeys.AutomaticBackupDestinationFormat),
            _automaticBackup?.Status.DestinationDisplayName ?? string.Empty)
        : string.Empty;
    public string AutomaticBackupLastSuccessText => _automaticBackup?.Status.LastSuccessfulUtc is { } lastSuccess
        ? string.Format(
            CultureInfo.CurrentCulture,
            Get(MobileStringKeys.AutomaticBackupLastSuccessFormat),
            lastSuccess.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        : Get(MobileStringKeys.AutomaticBackupNever);
    public bool HasAutomaticBackupFailure => _automaticBackup?.Status.LastFailureKind.HasValue == true;
    public string AutomaticBackupDestinationAccessText => (_automaticBackup?.Status.DestinationAccess
        ?? AutomaticBackupDestinationAccess.Unknown) switch
    {
        AutomaticBackupDestinationAccess.Accessible => Get(MobileStringKeys.AutomaticBackupDestinationAccessible),
        AutomaticBackupDestinationAccess.Unavailable => Get(MobileStringKeys.AutomaticBackupDestinationUnavailableHealth),
        _ => Get(MobileStringKeys.AutomaticBackupDestinationUnknown)
    };
    public string AutomaticBackupLastFailureText => _automaticBackup?.Status is
        { LastFailureKind: { } failure, LastFailureUtc: { } failedUtc }
        ? string.Format(
            CultureInfo.CurrentCulture,
            Get(MobileStringKeys.AutomaticBackupLastFailureFormat),
            failedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
            Get(AutomaticBackupFailureTextKey(failure)))
        : string.Empty;
    public string AutomaticBackupActionText => Get(HasAutomaticBackupFailure
        ? MobileStringKeys.RetryAutomaticBackup
        : MobileStringKeys.AutomaticBackupNow);
    public string AutomaticBackupFolderGuidanceTitleText => Get(MobileStringKeys.AutomaticBackupFolderGuidanceTitle);
    public string AutomaticBackupFolderGuidanceText => Get(MobileStringKeys.AutomaticBackupFolderGuidance);
    public string ConfigureAutomaticBackupText => Get(MobileStringKeys.ConfigureAutomaticBackup);
    public string ChangeAutomaticBackupFolderText => Get(MobileStringKeys.ChangeAutomaticBackupFolder);
    public string AutomaticBackupNowText => Get(MobileStringKeys.AutomaticBackupNow);
    public string DisableAutomaticBackupText => Get(MobileStringKeys.DisableAutomaticBackup);
    public string BackupSectionText => Get(MobileStringKeys.BackupSection);
    public string RestoreSectionText => Get(MobileStringKeys.RestoreSection);
    public string BackupDescription => Get(MobileStringKeys.BackupDescription);
    public string ImportBackupDescriptionText =>
        Get(MobileStringKeys.ImportBackupDescription);
    public string ImportAccountFileText => Get(MobileStringKeys.ImportAccountFile);
    public string ImportAccountFileDescriptionText =>
        Get(MobileStringKeys.ImportAccountFileDescription);
    public string ImportFormatAegisText => Get(MobileStringKeys.ImportFormatAegis);
    public string ImportFormatTwoFasText => Get(MobileStringKeys.ImportFormatTwoFas);
    public string ImportFormatOtpAuthText => Get(MobileStringKeys.ImportFormatOtpAuth);
    public string ViewImportFormatsFaqText => Get(MobileStringKeys.ViewImportFormatsFaq);
    public string ExportBackupDescriptionText =>
        Get(MobileStringKeys.ExportBackupDescription);
    public string BackupPasswordText => Get(MobileStringKeys.BackupPassword);
    public string ConfirmBackupPasswordText => Get(MobileStringKeys.ConfirmBackupPassword);
    public string ExportBackupText => Get(MobileStringKeys.ExportBackup);
    public string ImportBackupText => Get(MobileStringKeys.ImportBackup);
    public string BrandIconsText => Get(MobileStringKeys.BrandIcons);
    public string BrandIconsDescriptionText => Get(MobileStringKeys.BrandIconsDescription);
    public string IconPackBuilderLinkText => Get(MobileStringKeys.IconPackBuilderLink);
    public string ChooseCustomIconText => Get(MobileStringKeys.ChooseCustomIcon);
    public string OrText => Get(MobileStringKeys.Or);
    public string UnsavedAccountChangesTitleText =>
        Get(MobileStringKeys.UnsavedAccountChangesTitle);
    public string UnsavedAccountChangesPromptText =>
        Get(MobileStringKeys.UnsavedAccountChangesPrompt);
    public string DiscardChangesText => Get(MobileStringKeys.DiscardChanges);
    public string BrandIconText => Get(MobileStringKeys.BrandIcon);
    public string BrandIconHelpText => Get(MobileStringKeys.BrandIconHelp);
    public string NoBrandIconPackInstalledText =>
        Get(MobileStringKeys.NoBrandIconPackInstalled);
    public string NoBrandIconPackInstructionsText =>
        Get(MobileStringKeys.NoBrandIconPackInstructions);
    public string NoBrandIconsMatchSearchText =>
        Get(MobileStringKeys.NoBrandIconsMatchSearch);
    public string ImportSimpleIconsPackText => Get(MobileStringKeys.ImportSimpleIconsPack);
    public string ShowIssuerLogoText => Get(MobileStringKeys.ShowIssuerLogo);
    public string ShowIssuerLogoDescriptionText => Get(MobileStringKeys.ShowIssuerLogoDescription);
    public string ResetBrandIconsText => Get(MobileStringKeys.ResetBrandIcons);
    public string ImportConfirmationTitle => Get(_isImportConfirmationAcknowledgementOnly
        ? MobileStringKeys.NoImportTitle
        : _importConfirmationTitleKey ?? MobileStringKeys.ImportConfirmationTitle);
    public string ImportConfirmationText
    {
        get => _importConfirmationText;
        private set => SetField(ref _importConfirmationText, value);
    }

    public bool IsDeviceCredentialAvailable
    {
        get => _isDeviceCredentialAvailable;
        private set
        {
            if (!SetField(ref _isDeviceCredentialAvailable, value)) return;
            OnPropertyChanged(nameof(IsDeviceCredentialUnavailable));
            OnPropertyChanged(nameof(IsSelectedPlatformUnlockAvailable));
            NotifyPlatformUnlockVisibilityChanged();
            OnPropertyChanged(nameof(IsDeviceCredentialUnlockOptionEnabled));
            NotifyCommands();
        }
    }
    public string ConfirmImportText => Get(_isImportConfirmationAcknowledgementOnly
        ? MobileStringKeys.Ok
        : MobileStringKeys.ConfirmImport);
    public string BackupConflictResolutionTitle =>
        Get(MobileStringKeys.BackupConflictResolutionTitle);
    public string BackupConflictResolutionText
    {
        get => _backupConflictResolutionText;
        private set => SetField(ref _backupConflictResolutionText, value);
    }
    public string ConflictAccountText => Get(MobileStringKeys.ConflictAccount);
    public string SkipText => Get(MobileStringKeys.Skip);
    public string OverrideText => Get(MobileStringKeys.Override);
    public string SkipAllText => Get(MobileStringKeys.SkipAll);
    public string OverrideAllText => Get(MobileStringKeys.OverrideAll);
    public string ApplyToAllText => Get(MobileStringKeys.ApplyToAll);
    public string CurrentAccountFormat => Get(MobileStringKeys.CurrentAccountFormat);
    public string BackupAccountFormat => Get(MobileStringKeys.BackupAccountFormat);
    public string ChangedFieldsFormat => Get(MobileStringKeys.ChangedFieldsFormat);
    public string IssuerFieldText => Get(MobileStringKeys.IssuerField);
    public string AccountNameFieldText => Get(MobileStringKeys.AccountNameField);
    public string SecretFieldText => Get(MobileStringKeys.SecretField);
    public string PeriodFieldText => Get(MobileStringKeys.PeriodField);
    public string FavoriteFieldText => Get(MobileStringKeys.FavoriteField);
    public string GroupMembershipFieldText => Get(MobileStringKeys.GroupMembershipField);
    public string KeepAccountAutomationFormat =>
        Get(MobileStringKeys.KeepAccountAutomationFormat);
    public string RestoreAccountAutomationFormat =>
        Get(MobileStringKeys.RestoreAccountAutomationFormat);

    public Task PreviousOnboardingAsync() => SelectOnboardingStepAsync(OnboardingSlideIndex - 1);

    public Task NextOnboardingAsync() => SelectOnboardingStepAsync(OnboardingSlideIndex + 1);

    private bool CanSelectOnboardingStep(int index) => IsOnboardingVisible && !IsBusy && index is >= 0 and <= 3;

    private Task SelectOnboardingStepAsync(int index)
    {
        if (CanSelectOnboardingStep(index)) OnboardingSlideIndex = index;
        return Task.CompletedTask;
    }

    public Task FinishOnboardingAsync()
    {
        if (IsOnboardingVisible)
        {
            var destination = _onboardingPreviewResumeScreen ?? MobileScreen.Setup;
            _onboardingPreviewResumeScreen = null;
            SetScreen(destination);
            NotifyCommands();
        }
        return Task.CompletedTask;
    }

    public bool ShowOnboardingPreview()
    {
        if (_disposed) return false;
        if (IsBusy || _screen == MobileScreen.Starting)
        {
            _onboardingPreviewRequested = true;
            return true;
        }

        OnboardingSlideIndex = 0;
        if (!IsOnboardingVisible)
        {
            _onboardingPreviewResumeScreen = _screen;
            SetScreen(MobileScreen.Onboarding);
        }

        NotifyCommands();
        return true;
    }

    public async Task InitializeAsync()
    {
        if (IsInitialized || IsBusy || _disposed) return;

        IsBusy = true;
        _startupFailed = false;
        _hasLoadedAccounts = false;
        OnPropertyChanged(nameof(IsInitialAccountLoadComplete));
        OnPropertyChanged(nameof(HasNoAccounts));
        OnboardingSlideIndex = 0;
        SetScreen(MobileScreen.Starting);
        SetNotification(Get(MobileStringKeys.Starting), NotificationSeverity.Information);
        try
        {
            var settingsResult = await _settings.LoadAsync();
            if (settingsResult.IsFailed)
            {
                FailStartup();
                return;
            }

            // ISettingsService keeps a stable mutable Current instance. Notify bindings after
            // LoadAsync applies persisted values so the UI cannot retain constructor defaults.
            NotifyAppLockChanged();
            OnPropertyChanged(nameof(ShowNextToken));
            OnPropertyChanged(nameof(AllowScreenshots));
            OnPropertyChanged(nameof(IsScreenCaptureProtectionRequired));
            _logSwitchService?.SetLevel(_settings.Current.MinimumLogLevel);
            _logger.LogDebug("Mobile startup preferences loaded. Log level: {LogLevel}.", _settings.Current.MinimumLogLevel);
            _strings.ApplyCulture(_settings.Current.CultureName);
            NotifyLocalizedTextChanged();
            SetNotification(Get(MobileStringKeys.Starting), NotificationSeverity.Information);

            if (_settings.Current.AppLockEnabled || _brandIconPackService is not IAccountBrandIconInitializer)
                StartBrandIconInitialization();

            await _authorization.InitializeAsync();
            if (!_authorization.State.IsConfigured
                && File.Exists(_paths.AuthorizationEnvelopeFilePath))
            {
                FailStartup();
                return;
            }

            await LoadAccountLayoutAsync();
            ClearNotification();
            if (_authorization.State.IsConfigured && !_settings.Current.AppLockEnabled)
            {
                var automaticUnlock = await _authorization.TryUnlockOnStartupAsync();
                if (automaticUnlock == AuthorizationResult.Success)
                {
                    RefreshUnlockMethodState();
                    SetScreen(MobileScreen.Accounts);
                    await LoadAccountsAsync();
                    if (!_hasLoadedAccounts) FailStartup();
                    return;
                }
            }

            await RefreshStartupUnlockMethodAvailabilityAsync();
            RefreshUnlockMethodState();
            SetScreen(_authorization.State.IsConfigured
                ? MobileScreen.Unlock
                : MobileScreen.Onboarding);
        }
        catch (Exception exception)
        {
            _logger.LogError("Mobile startup failed with exception type {ExceptionType}.", exception.GetType().Name);
            FailStartup();
        }
        finally
        {
            IsInitialized = !_startupFailed;
            if (IsInitialized) _logger.LogInformation("Mobile application startup completed.");
            IsBusy = false;
            if (_onboardingPreviewRequested)
            {
                _onboardingPreviewRequested = false;
                ShowOnboardingPreview();
            }
            TryStartAutomaticBiometricUnlock();
            StartAutomaticBackupInitialization();
        }
    }

    private void StartBrandIconInitialization()
    {
        if (_brandIconInitializationStarted || _brandIconPackService is null) return;
        _brandIconInitializationStarted = true;
        _brandIconInitializationTask = InitializeBrandIconsCoreAsync();
    }

    private async Task InitializeBrandIconsCoreAsync()
    {
        try
        {
            await _brandIconPackService!.InitializeAsync();
        }
        catch (Exception)
        {
            // The icon pack is optional. Accounts remain usable with generated initials.
        }
        finally
        {
            if (!_disposed)
            {
                _brandIconCatalogInitialized = true;
                BrandCatalogChanged(this, EventArgs.Empty);
                OnPropertyChanged(nameof(HasSearchableBrandIcons));
            }
        }
    }

    private async Task EnsureBrandIconCatalogInitializedAsync()
    {
        StartBrandIconInitialization();
        await _brandIconInitializationTask;
    }

    public void PreloadSecondaryResources()
    {
        if (!_disposed) StartBrandIconInitialization();
    }

    public void ReportSecondaryViewPreloadFailure(Exception exception) =>
        _logger.LogWarning("Mobile view preloading failed with exception type {ExceptionType}.",
            exception.GetType().Name);

    private async Task PrepareAccountBrandIconsAsync(IReadOnlyCollection<string> issuers)
    {
        if (!_brandIconInitializationStarted
            && _brandIconPackService is IAccountBrandIconInitializer accountIcons)
        {
            try
            {
                await accountIcons.InitializeForAccountsAsync(issuers);
            }
            catch (Exception exception)
            {
                _logger.LogWarning("Account icon preparation failed with exception type {ExceptionType}.",
                    exception.GetType().Name);
            }
            if (!_disposed) BrandCatalogChanged(this, EventArgs.Empty);
            return;
        }
        await EnsureBrandIconCatalogInitializedAsync();
    }

    private void StartAutomaticBackupInitialization()
    {
        if (_automaticBackupInitializationStarted || _automaticBackup is null) return;
        _automaticBackupInitializationStarted = true;
        _automaticBackupInitializationTask = InitializeAutomaticBackupCoreAsync();
    }

    private async Task InitializeAutomaticBackupCoreAsync()
    {
        try
        {
            await _automaticBackup!.InitializeAsync();
        }
        catch (Exception)
        {
            // StatusChanged and the coordinator's status expose recoverable failures.
        }
        finally
        {
            if (!_disposed) NotifyAutomaticBackupChanged();
        }
    }

    public async Task ConfigureAsync()
    {
        if (!IsSetupVisible || (IsBusy && !IsInitialRestorePasswordSetupVisible)) return;
        if (!TryTakeSetupPassword(out var password)) return;

        if (_initialRestoreNewPassword is { } restore)
        {
            restore.TrySetResult(password);
            return;
        }

        IsBusy = true;
        try
        {
            if (!await ConfigureInitialVaultAsync(password)) return;
            ShowInitialQuickUnlockOffer();
            SetScreen(MobileScreen.Accounts);
        }
        finally
        {
            password = string.Empty;
            IsBusy = false;
        }
    }

    private bool TryTakeSetupPassword(out string password)
    {
        password = string.Empty;
        var candidate = SetupPassword;
        var confirmation = SetupConfirmation;
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(confirmation))
        {
            SetupPassword = string.Empty;
            SetupConfirmation = string.Empty;
            SetError(MobileStringKeys.PasswordRequired);
            return false;
        }

        if (candidate.Length < _passwordValidation.MinimumLength)
        {
            SetupPassword = string.Empty;
            SetupConfirmation = string.Empty;
            SetNotification(
                string.Format(Get(MobileStringKeys.PasswordMinimumLength), _passwordValidation.MinimumLength),
                NotificationSeverity.Error);
            return false;
        }

        if (!string.Equals(candidate, confirmation, StringComparison.Ordinal))
        {
            SetError(MobileStringKeys.PasswordMismatch);
            return false;
        }

        SetupPassword = string.Empty;
        SetupConfirmation = string.Empty;
        ClearNotification();
        password = candidate;
        return true;
    }

    private async Task<bool> ConfigureInitialVaultAsync(string password)
    {
        try
        {
            var result = await _authorization.ConfigurePasswordAsync(password, password);
            if (result != AuthorizationResult.Success)
            {
                SetError(result == AuthorizationResult.ExistingVaultConflict
                    ? MobileStringKeys.ExistingVaultConflict
                    : MobileStringKeys.SetupFailed);
                return false;
            }

            // Recheck capabilities after password setup, when the activity is ready.
            await RefreshUnlockMethodAvailabilityAsync();
            return !_disposed && _authorization.State.IsConfigured && _authorization.State.IsUnlocked;
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.SetupFailed);
            return false;
        }
    }

    public async Task UnlockAsync()
    {
        if (!IsUnlockVisible || IsBusy || UnlockPassword.Length == 0) return;

        var password = UnlockPassword;
        UnlockPassword = string.Empty;
        var unlocked = false;
        IsBusy = true;
        try
        {
            var result = await _authorization.TryUnlockWithPasswordAsync(password);
            if (result != AuthorizationResult.Success)
            {
                SetError(result == AuthorizationResult.InvalidCredentials
                    ? MobileStringKeys.UnlockRejected
                    : MobileStringKeys.UnlockFailed);
                return;
            }

            SetScreen(MobileScreen.Accounts);
            await LoadAccountsAsync();
            unlocked = true;
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.UnlockFailed);
        }
        finally
        {
            password = string.Empty;
            IsBusy = false;
        }

        if (unlocked) await RestorePostUnlockNavigationAsync();
    }

    public async Task BiometricUnlockAsync()
    {
        if (!IsBiometricUnlockVisible || IsBusy) return;

        var unlocked = false;
        IsBusy = true;
        ClearNotification();
        try
        {
            var result = await _authorization.TryUnlockWithHelloAsync();
            if (result == AuthorizationResult.Success)
            {
                ClearNotification();
                SetScreen(MobileScreen.Accounts);
                await LoadAccountsAsync();
                unlocked = true;
            }
            else if (result != AuthorizationResult.Cancelled)
            {
                SetError(result switch
                {
                    AuthorizationResult.PasswordRequired =>
                        MobileStringKeys.BiometricRecoveryRequired,
                    AuthorizationResult.TooManyAttempts =>
                        MobileStringKeys.BiometricRetriesExhausted,
                    AuthorizationResult.DisabledByPolicy =>
                        MobileStringKeys.BiometricDisabledByPolicy,
                    _ => MobileStringKeys.BiometricUnlockFailed
                });
            }
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.BiometricUnlockFailed);
        }
        finally
        {
            IsBusy = false;
        }

        if (unlocked) await RestorePostUnlockNavigationAsync();
    }

    public Task BeginBiometricEnrollmentAsync()
        => BeginPlatformUnlockEnrollmentAsync(
            PreferredUnlockMethod.PlatformQuickUnlock);

    public Task BeginDeviceCredentialEnrollmentAsync()
        => BeginPlatformUnlockEnrollmentAsync(
            PreferredUnlockMethod.PlatformDeviceCredential);

    private async Task BeginPlatformUnlockEnrollmentAsync(PreferredUnlockMethod method)
    {
        if (!CanSelectUnlockMethod(method) || DisplayedUnlockMethod == method) return;
        var authenticateImmediately = false;
        IsBusy = true;
        try
        {
            await PrepareSensitiveAuthenticationAsync(useConfiguredMethod: true);
            if (!IsSettingsVisible || !_authorization.State.IsUnlocked) return;
            _pendingUnlockMethod = method;
            IsAppLockReactivationPending = false;
            authenticateImmediately = IsPlatformAuthorizationSelected;
            IsBiometricEnrollmentVisible = !authenticateImmediately;
            ClearNotification();
        }
        finally { IsBusy = false; }
        if (authenticateImmediately) await ApplyUnlockMethodChangeAsync(fromMethodSelection: true);
    }

    public Task SelectPasswordUnlockAsync() =>
        BeginPlatformUnlockEnrollmentAsync(PreferredUnlockMethod.Password);

    public Task EnableBiometricAsync() => ApplyUnlockMethodChangeAsync(fromMethodSelection: false);

    private async Task ApplyUnlockMethodChangeAsync(bool fromMethodSelection)
    {
        if ((!IsBiometricEnrollmentVisible && !fromMethodSelection)
            || IsBusy
            || !CanConfirmSensitiveAuthorization(BiometricRecoveryPassword))
        {
            return;
        }

        var recoveryPassword = BiometricRecoveryPassword;
        BiometricRecoveryPassword = string.Empty;
        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            AuthorizationResult result;
            if (IsPasswordAuthorizationSelected)
            {
                if (IsAppLockReactivationPending)
                {
                    result = await _authorization.TryUnlockWithPasswordAsync(recoveryPassword);
                    if (result == AuthorizationResult.Success)
                        result = await _authorization.SetAppLockEnabledAsync(true, recoveryPassword);
                }
                else result = _pendingUnlockMethod == PreferredUnlockMethod.PlatformQuickUnlock
                    ? await _authorization.ConfigureHelloAsync(recoveryPassword)
                    : await _authorization.ConfigureUnlockMethodAsync(_pendingUnlockMethod, recoveryPassword);
            }
            else result = IsAppLockReactivationPending
                ? await _authorization.ReactivateAppLockWithPlatformAsync(SelectedAuthorizationMethod, operation.Token)
                : await _authorization.ConfigureUnlockMethodWithPlatformAsync(
                    _pendingUnlockMethod, SelectedAuthorizationMethod, operation.Token);
            if (!_authorization.State.IsUnlocked) { LockCore(); return; }
            if (operation.IsCancellationRequested) return;
            if (result == AuthorizationResult.Cancelled) return;
            if (result != AuthorizationResult.Success)
            {
                if (result == AuthorizationResult.PasswordRequired
                    || fromMethodSelection && result == AuthorizationResult.NotAvailable)
                {
                    SelectPasswordAuthorizationFallback();
                    IsBiometricEnrollmentVisible = true;
                }
                SetError(GetUnlockMethodErrorKey(result, _pendingUnlockMethod));
                if (IsAppLockReactivationPending && IsAppLockEnabled)
                {
                    RefreshUnlockMethodState();
                    NotifyAppLockChanged();
                    LockCore();
                }
                return;
            }

            IsBiometricEnrollmentVisible = false;
            BiometricRecoveryPassword = string.Empty;
            RefreshUnlockMethodState();
            NotifyAppLockChanged();
            NotifyUnlockMethodChanged();
            if (IsAppLockReactivationPending)
            {
                IsAppLockReactivationPending = false;
                if (_backgroundedAtTimestamp.HasValue) OnEnteredBackground(lockImmediately: false);
                SetSuccess(MobileStringKeys.AppLockEnabled);
            }
            else
                SetSuccess(MobileStringKeys.UnlockMethodChanged);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            SetError(MobileStringKeys.UnlockMethodChangeFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            if (!IsBiometricEnrollmentVisible) IsAppLockReactivationPending = false;
            recoveryPassword = string.Empty;
            IsBusy = false;
            NotifyUnlockMethodChanged();
        }
    }

    private async Task RefreshUnlockMethodAvailabilityAsync()
    {
        var biometric = QueryBiometricAvailabilityAsync();
        var deviceCredential = QueryDeviceCredentialAvailabilityAsync();
        await Task.WhenAll(biometric, deviceCredential);
        IsBiometricAvailable = biometric.Result;
        IsDeviceCredentialAvailable = deviceCredential.Result;
    }

    private async Task RefreshStartupUnlockMethodAvailabilityAsync()
    {
        if (!_authorization.State.IsConfigured)
        {
            await RefreshUnlockMethodAvailabilityAsync();
            return;
        }

        switch (_authorization.State.PreferredUnlockMethod)
        {
            case PreferredUnlockMethod.PlatformQuickUnlock:
                IsBiometricAvailable = await QueryBiometricAvailabilityAsync();
                break;
            case PreferredUnlockMethod.PlatformDeviceCredential:
                IsDeviceCredentialAvailable = await QueryDeviceCredentialAvailabilityAsync();
                break;
        }
    }

    private async Task<bool> QueryBiometricAvailabilityAsync()
    {
        try
        {
            return await _authorization.IsHelloAvailableAsync();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task<bool> QueryDeviceCredentialAvailabilityAsync()
    {
        try
        {
            return await _authorization.IsUnlockMethodAvailableAsync(
                PreferredUnlockMethod.PlatformDeviceCredential);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ApplyBiometricEnrollmentOutcome(AuthorizationResult? result)
    {
        if (result == AuthorizationResult.Success)
        {
            SetSuccess(MobileStringKeys.BiometricEnabled);
            return;
        }

        if (result.HasValue && result != AuthorizationResult.Cancelled)
            SetError(GetBiometricEnrollmentErrorKey(result.Value));
    }

    private static string GetBiometricEnrollmentErrorKey(AuthorizationResult result) =>
        result switch
        {
            AuthorizationResult.InvalidCredentials => MobileStringKeys.UnlockRejected,
            AuthorizationResult.DisabledByPolicy => MobileStringKeys.BiometricDisabledByPolicy,
            AuthorizationResult.TooManyAttempts => MobileStringKeys.BiometricRetriesExhausted,
            _ => MobileStringKeys.BiometricEnableFailed
        };

    private static string GetUnlockMethodErrorKey(
        AuthorizationResult result,
        PreferredUnlockMethod method) => result switch
        {
            AuthorizationResult.InvalidCredentials => MobileStringKeys.UnlockRejected,
            AuthorizationResult.DisabledByPolicy =>
                method == PreferredUnlockMethod.PlatformDeviceCredential
                    ? MobileStringKeys.DevicePinUnavailable
                    : MobileStringKeys.BiometricDisabledByPolicy,
            AuthorizationResult.TooManyAttempts => MobileStringKeys.BiometricRetriesExhausted,
            _ => MobileStringKeys.UnlockMethodChangeFailed
        };

    public Task CancelBiometricEnrollmentAsync()
    {
        if (IsBusy) return Task.CompletedTask;
        BiometricRecoveryPassword = string.Empty;
        IsBiometricEnrollmentVisible = false;
        IsAppLockReactivationPending = false;
        NotifyUnlockMethodChanged();
        ClearNotification();
        return Task.CompletedTask;
    }

    public async Task BeginDisableAppLockAsync()
    {
        if (!IsSettingsVisible || !IsAppLockEnabled || IsBusy)
            return;
        var requiredMethod = PreferredUnlockMethod.Password;
        var authenticateImmediately = false;
        IsBusy = true;
        try
        {
            await PrepareSensitiveAuthenticationAsync(useConfiguredMethod: true);
            if (_disposed || !IsSettingsVisible || !_authorization.State.IsUnlocked || !IsAppLockEnabled) return;
            // Resolve the operation from the authorization policy, not a mutable
            // ComboBox selection shared by several sensitive-operation views.
            requiredMethod = _authorization.State.PreferredUnlockMethod;
            authenticateImmediately = requiredMethod is PreferredUnlockMethod.PlatformQuickUnlock
                or PreferredUnlockMethod.PlatformDeviceCredential;
            _logger.LogInformation(new EventId(4101, "AppLockAuthentication"),
                "App-lock deactivation selected authentication.");
            if (!authenticateImmediately && requiredMethod != PreferredUnlockMethod.Password)
            {
                SetError(MobileStringKeys.AppLockChangeFailed);
                return;
            }
            IsDisableAppLockConfirmationVisible = !authenticateImmediately;
            ClearNotification();
            if (!authenticateImmediately && (_settings.Current.PreferredUnlockMethod is
                PreferredUnlockMethod.PlatformQuickUnlock or PreferredUnlockMethod.PlatformDeviceCredential))
                SetNotification(Get(MobileStringKeys.AppLockPlatformRecoveryRequired), NotificationSeverity.Warning);
        }
        finally { IsBusy = false; }
        if (authenticateImmediately) await ApplyAppLockDeactivationAsync(requiredMethod, fromToggle: true);
    }

    public async Task ToggleAppLockAsync()
    {
        if (!IsSettingsVisible || IsBusy) return;

        if (IsAppLockEnabled)
            await BeginDisableAppLockAsync();
        else
            await EnableAppLockAsync();
    }

    public Task ConfirmDisableAppLockAsync() =>
        ApplyAppLockDeactivationAsync(PreferredUnlockMethod.Password, fromToggle: false);

    private async Task ApplyAppLockDeactivationAsync(PreferredUnlockMethod authorizationMethod, bool fromToggle)
    {
        if (_disposed || !IsSettingsVisible || !IsAppLockEnabled || !_authorization.State.IsUnlocked || IsBusy)
            return;

        var usePassword = authorizationMethod == PreferredUnlockMethod.Password;
        if (fromToggle
            ? usePassword || authorizationMethod != _authorization.State.PreferredUnlockMethod
            : !usePassword || !IsDisableAppLockConfirmationVisible || AppLockRecoveryPassword.Length == 0)
        {
            return;
        }

        var recoveryPassword = usePassword ? AppLockRecoveryPassword : string.Empty;
        AppLockRecoveryPassword = string.Empty;
        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            var result = usePassword
                ? await _authorization.SetAppLockEnabledAsync(false, recoveryPassword)
                : await _authorization.SetAppLockEnabledWithPlatformAsync(false, authorizationMethod, operation.Token);
            _logger.LogInformation(new EventId(4101, "AppLockAuthentication"),
                "App-lock deactivation authorization completed.");
            if (!_authorization.State.IsUnlocked) { LockCore(); return; }
            if (operation.IsCancellationRequested || result == AuthorizationResult.Cancelled) return;
            if (result != AuthorizationResult.Success)
            {
                if (!usePassword &&
                    (result is AuthorizationResult.PasswordRequired or AuthorizationResult.NotAvailable))
                {
                    SelectPasswordAuthorizationFallback();
                    IsDisableAppLockConfirmationVisible = true;
                    SetNotification(Get(MobileStringKeys.AppLockPlatformRecoveryRequired), NotificationSeverity.Warning);
                    return;
                }
                SetError(result == AuthorizationResult.InvalidCredentials
                    ? MobileStringKeys.UnlockRejected
                    : MobileStringKeys.AppLockChangeFailed);
                return;
            }

            IsDisableAppLockConfirmationVisible = false;
            RefreshUnlockMethodState();
            NotifyAppLockChanged();
            NotifyUnlockMethodChanged();
            SetNotification(
                Get(MobileStringKeys.AppLockDisabled),
                NotificationSeverity.Warning);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            SetError(MobileStringKeys.AppLockChangeFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            recoveryPassword = string.Empty;
            IsBusy = false;
        }
    }

    public Task CancelDisableAppLockAsync()
    {
        if (IsBusy) return Task.CompletedTask;
        AppLockRecoveryPassword = string.Empty;
        IsDisableAppLockConfirmationVisible = false;
        ClearNotification();
        return Task.CompletedTask;
    }

    public async Task EnableAppLockAsync()
    {
        if (!IsSettingsVisible || IsAppLockEnabled || IsBusy) return;
        var authenticateImmediately = false;
        IsBusy = true;
        try
        {
            await PrepareSensitiveAuthenticationAsync(useConfiguredMethod: true);
            if (_disposed || !IsSettingsVisible || !_authorization.State.IsUnlocked) return;
            _pendingUnlockMethod = _settings.Current.PreferredUnlockMethod;
            IsAppLockReactivationPending = true;
            authenticateImmediately = IsPlatformAuthorizationSelected;
            IsBiometricEnrollmentVisible = !authenticateImmediately;
            ClearNotification();
        }
        catch (Exception)
        {
            NotifyAppLockChanged();
            if (IsAppLockEnabled)
            {
                LockCore();
                return;
            }

            SetError(MobileStringKeys.AppLockChangeFailed);
        }
        finally
        {
            IsBusy = false;
        }
        if (authenticateImmediately) await ApplyUnlockMethodChangeAsync(fromMethodSelection: true);
    }

    public async Task ChangeMasterPasswordAsync()
    {
        if (!IsSecuritySettingsVisible || !IsMasterPasswordChangeExpanded || IsBusy) return;

        var currentPassword = CurrentMasterPassword;
        var newPassword = NewMasterPassword;
        var confirmation = NewMasterPasswordConfirmation;
        ClearMasterPasswordChangeInputs();

        if (string.IsNullOrWhiteSpace(currentPassword))
        {
            SetError(MobileStringKeys.CurrentPasswordRequired);
            return;
        }

        if (string.IsNullOrWhiteSpace(newPassword)
            || string.IsNullOrWhiteSpace(confirmation))
        {
            SetError(MobileStringKeys.PasswordRequired);
            return;
        }

        if (newPassword.Length < _passwordValidation.MinimumLength)
        {
            SetNotification(
                string.Format(
                    Get(MobileStringKeys.PasswordMinimumLength),
                    _passwordValidation.MinimumLength),
                NotificationSeverity.Error);
            return;
        }

        if (!string.Equals(newPassword, confirmation, StringComparison.Ordinal))
        {
            SetError(MobileStringKeys.PasswordMismatch);
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _authorization.ChangePasswordAsync(currentPassword, newPassword);
            if (_disposed || !_authorization.State.IsUnlocked || !IsSecuritySettingsVisible) return;
            if (result == AuthorizationResult.Success)
            {
                CloseMasterPasswordChangeEditor();
                SetSuccess(MobileStringKeys.PasswordChanged);
                return;
            }

            SetError(result == AuthorizationResult.InvalidCredentials
                ? MobileStringKeys.PasswordVerificationFailed
                : MobileStringKeys.PasswordChangeFailed);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.PasswordChangeFailed);
        }
        finally
        {
            currentPassword = string.Empty;
            newPassword = string.Empty;
            confirmation = string.Empty;
            IsBusy = false;
        }
    }

    public Task LockAsync()
    {
        if (!IsAppLockEnabled) return Task.CompletedTask;
        LockCore();
        return Task.CompletedTask;
    }

    public Task ShowAccountsAsync()
    {
        if (!IsSettingsVisible || IsBusy) return Task.CompletedTask;

        Sync?.Stop();
        _isSettingsVisible = false;
        _settingsCategory = MobileSettingsCategory.None;
        ResetPendingUnlockMethodChange();
        IsDisableAppLockConfirmationVisible = false;
        ClearPasswordInputs();
        ClearNotification();
        NotifyUnlockedSectionChanged();
        StartCodeRefresh();
        return Task.CompletedTask;
    }

    public async Task ShowSettingsAsync()
    {
        if (!IsAccountListVisible || IsBusy)
            return;

        _isSettingsVisible = true;
        _settingsCategory = MobileSettingsCategory.None;
        ResetPendingUnlockMethodChange();
        IsDeleteConfirmationVisible = false;
        IsDisableAppLockConfirmationVisible = false;
        CancelCodeRefresh();
        ClearQrImage();
        ClearNotification();
        NotifyUnlockedSectionChanged();
        await RefreshUnlockMethodAvailabilityAsync();
        if (_disposed || !IsSettingsVisible) return;
        RefreshUnlockMethodState();
        NotifyAppLockChanged();
    }

    public Task ShowSettingsCategoriesAsync()
    {
        if (!IsSettingsVisible || IsBusy) return Task.CompletedTask;
        CloseMasterPasswordChangeEditor();
        _settingsCategory = MobileSettingsCategory.None;
        ClearNotification();
        NotifySettingsCategoryChanged();
        return Task.CompletedTask;
    }

    private Task ShowSettingsCategoryAsync(MobileSettingsCategory category)
    {
        if (!IsSettingsVisible || IsBusy || category == MobileSettingsCategory.None)
            return Task.CompletedTask;
        if (_settingsCategory == MobileSettingsCategory.Security
            && category != MobileSettingsCategory.Security)
        {
            CloseMasterPasswordChangeEditor();
        }
        _settingsCategory = category;
        if (category == MobileSettingsCategory.Sync && Sync is not null) _ = Sync.ActivateAsync();
        if (category == MobileSettingsCategory.Miscellaneous)
        {
            StorageLocations?.Refresh();
            OnPropertyChanged(nameof(MinimumLogLevel));
        }
        ClearNotification();
        NotifySettingsCategoryChanged();
        return Task.CompletedTask;
    }

    public Task NavigateBackAsync() => IsSettingsCategoryDetailVisible
        ? ShowSettingsCategoriesAsync()
        : IsSettingsVisible
            ? ShowAccountsAsync()
            : Task.CompletedTask;

    public async Task<bool> TryHandleBackNavigationAsync()
    {
        if (IsOnboardingVisible && !IsFirstOnboardingSlide)
        {
            if (!IsBusy) await PreviousOnboardingAsync();
            return true;
        }
        if (IsImportResultVisible)
        {
            await DismissImportResultAsync();
            return true;
        }
        if (IsInitialQuickUnlockOfferVisible)
        {
            await CompleteInitialQuickUnlockChoiceAsync(null);
            return true;
        }
        if (IsDisableAppLockConfirmationVisible)
        {
            if (!IsBusy) await CancelDisableAppLockAsync();
            return true;
        }
        if (IsBiometricEnrollmentVisible)
        {
            if (!IsBusy) await CancelBiometricEnrollmentAsync();
            return true;
        }
        if (IsEditorSecretPasswordPromptVisible)
        {
            if (!IsBusy) await CancelEditorSecretAuthorizationAsync();
            return true;
        }
        if (IsImportBackupPasswordVisible)
        {
            _importBackupPasswordCompletion?.TrySetResult(Result.Fail<List<Account>>(new AccountImportReadCancelled()));
            return true;
        }
        if (IsImportConfirmationVisible)
        {
            await ResolveImportConfirmationAsync(false);
            return true;
        }
        if (_initialRestoreNewPassword is { } restore)
        {
            restore.TrySetResult(null);
            return true;
        }
        if (ExternalImportReview is { } review)
        {
            review.Cancel();
            return true;
        }
        if (MigrationImport.HasSelectedFile || MigrationImport.HasFormatChoice)
        {
            MigrationImport.CancelPendingFile();
            return true;
        }
        if (IsAccountBrandIconPickerVisible)
        {
            CloseAccountBrandIconPicker();
            return true;
        }

        if (IsAccountEditorExitConfirmationVisible)
        {
            await CancelAccountNavigationAsync();
            return true;
        }

        if (IsEditorVisible)
        {
            if (IsBusy) return true;
            if (HasUnsavedAccountChanges)
            {
                IsAccountEditorExitConfirmationVisible = true;
                return true;
            }

            await CancelEditAsync();
            return true;
        }

        if (!IsSettingsVisible) return false;
        if (!IsBusy) await NavigateBackAsync();
        return true;
    }

    public async Task SelectLanguageAsync(string cultureName)
    {
        if (_disposed || (!IsSettingsVisible && !IsOnboardingVisible) || IsBusy) return;

        var selectedCulture = LocalizationCulture.Resolve(cultureName).Name;
        var selection = Languages.First(option => option.CultureName == selectedCulture);
        if (_pendingLanguageSelection is not null)
        {
            _queuedLanguageSelection = selection;
            OnPropertyChanged(nameof(SelectedLanguage));
            return;
        }

        for (MobileLanguageOption? next = selection; next is not null; next = _queuedLanguageSelection)
        {
            _queuedLanguageSelection = null;
            if (next.CultureName == _strings.Culture.Name) continue;

            _pendingLanguageSelection = next;
            await SaveLanguageAsync(next.CultureName);
            if (_disposed || IsBusy) break;
        }

        _queuedLanguageSelection = null;
        _pendingLanguageSelection = null;
        if (!_disposed) OnPropertyChanged(nameof(SelectedLanguage));
    }

    private async Task SaveLanguageAsync(string selectedCulture)
    {
        var previousCulture = _settings.Current.CultureName;
        var applyImmediately = IsOnboardingVisible;
        var previousNotification = NotificationText;
        try
        {
            _settings.Current.CultureName = selectedCulture;
            if (applyImmediately)
                ApplySelectedLanguage(selectedCulture);
            else
                OnPropertyChanged(nameof(SelectedLanguage));

            var saved = await _settings.SaveAsync();
            if (_disposed) return;
            if (saved.IsFailed)
            {
                ReportLanguageSaveFailure(previousCulture, applyImmediately);
                return;
            }

            if (!applyImmediately) ApplySelectedLanguage(selectedCulture);
            if (NotificationText == previousNotification) ClearNotification();
        }
        catch (Exception)
        {
            if (!_disposed) ReportLanguageSaveFailure(previousCulture, applyImmediately);
        }
    }

    private void ApplySelectedLanguage(string cultureName)
    {
        _strings.ApplyCulture(cultureName);
        NotifyLocalizedTextChanged();
    }

    private void ReportLanguageSaveFailure(string previousCulture, bool keepSelection)
    {
        SetError(MobileStringKeys.LanguageSaveFailed);
        if (keepSelection) return;

        _settings.Current.CultureName = previousCulture;
    }

    public async Task SelectMinimumLogLevelAsync(AppLogLevel level)
    {
        if (!IsSettingsVisible || IsBusy || _settings.Current.MinimumLogLevel == level)
            return;

        var previousLevel = _settings.Current.MinimumLogLevel;
        IsBusy = true;
        try
        {
            _settings.Current.MinimumLogLevel = level;
            OnPropertyChanged(nameof(MinimumLogLevel));
            var saved = await _settings.SaveAsync();
            if (saved.IsSuccess)
            {
                _logSwitchService?.SetLevel(level);
                _logger.LogInformation("Mobile diagnostic log level changed to {LogLevel}.", level);
                ClearNotification();
                return;
            }

            _settings.Current.MinimumLogLevel = previousLevel;
            OnPropertyChanged(nameof(MinimumLogLevel));
            SetError(MobileStringKeys.SettingsSaveFailed);
        }
        catch (Exception)
        {
            _settings.Current.MinimumLogLevel = previousLevel;
            OnPropertyChanged(nameof(MinimumLogLevel));
            SetError(MobileStringKeys.SettingsSaveFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SetShowNextTokenAsync(bool value)
    {
        var previous = _settings.Current.ShowNextToken;
        _settings.Current.ShowNextToken = value;
        OnPropertyChanged(nameof(ShowNextToken));
        foreach (var account in _allAccounts)
            account.UpdateNextTokenPreference(value);

        try
        {
            var saved = await _settings.SaveAsync();
            if (saved.IsSuccess) return;
        }
        catch (Exception)
        {
        }

        _settings.Current.ShowNextToken = previous;
        OnPropertyChanged(nameof(ShowNextToken));
        foreach (var account in _allAccounts)
            account.UpdateNextTokenPreference(previous);
        SetError(MobileStringKeys.SettingsSaveFailed);
    }

    private async Task SetAllowScreenshotsAsync(bool value)
    {
        var previous = _settings.Current.AllowScreenshots;
        _settings.Current.AllowScreenshots = value;
        OnPropertyChanged(nameof(AllowScreenshots));
        OnPropertyChanged(nameof(IsScreenCaptureProtectionRequired));

        try
        {
            var saved = await _settings.SaveAsync();
            if (saved.IsSuccess) return;
        }
        catch (Exception)
        {
        }

        _settings.Current.AllowScreenshots = previous;
        OnPropertyChanged(nameof(AllowScreenshots));
        OnPropertyChanged(nameof(IsScreenCaptureProtectionRequired));
        SetError(MobileStringKeys.SettingsSaveFailed);
    }

    public Task ScanQrAsync() => ScanQrCoreAsync(fromSettings: false);

    public Task ImportGoogleQrAsync() => ScanQrCoreAsync(fromSettings: true);

    public Task ImportQrImageAsync() => ScanQrCoreAsync(fromSettings: true, imageOnly: true);

    private async Task ScanQrCoreAsync(bool fromSettings, bool imageOnly = false)
    {
        if (!_authorization.State.IsConfigured || !_authorization.State.IsUnlocked
            || (fromSettings ? !IsSettingsVisible || IsBusy : !CanEditAccounts()))
        {
            return;
        }

        IsBusy = true;
        ClearNotification();
        string? payload = null;
        using var operation = BeginSensitiveOperation();
        try
        {
            var scanned = imageOnly
                ? await _qrScanner.PickImageAsync(operation.Token)
                : await _qrScanner.ScanAsync(operation.Token);
            if (scanned.Status == MobileQrScanStatus.Cancelled) return;
            if (scanned.Status == MobileQrScanStatus.Unavailable)
            {
                SetError(MobileStringKeys.QrScannerUnavailable);
                return;
            }

            if (scanned.Status != MobileQrScanStatus.Success
                || string.IsNullOrWhiteSpace(scanned.Payload))
            {
                SetError(MobileStringKeys.QrScanFailed);
                return;
            }

            if (!_authorization.State.IsUnlocked
                || fromSettings && !IsSettingsVisible
                || !fromSettings && !IsAccountListVisible)
            {
                SetError(MobileStringKeys.QrScanRetryAfterUnlock);
                return;
            }

            payload = scanned.Payload;
            var validation = _qrPayloadValidator.Validate(payload);
            if (!validation.IsValid)
            {
                SetError(MobileStringKeys.QrInvalid);
                return;
            }

            var imported = await _qrImport.ImportWithConflictResolutionAsync(
                payload,
                ResolveQrImportAsync,
                operation.Token);
            if (imported.IsFailed)
            {
                SetError(MobileStringKeys.QrInvalid);
                return;
            }

            var outcome = imported.Value;
            payload = null;
            switch (outcome.Status)
            {
                case QrAccountImportStatus.Added:
                case QrAccountImportStatus.Updated:
                case QrAccountImportStatus.KeptBoth:
                case QrAccountImportStatus.DuplicateUnchanged:
                    ClearAccountFiltersForReveal();
                    await LoadAccountsAsync(outcome.AccountId);
                    RequestAccountReveal(outcome.AccountId);
                    break;
                case QrAccountImportStatus.Cancelled:
                    return;
                case QrAccountImportStatus.BulkImported when outcome.ImportedCount > 0:
                    await LoadAccountsAsync(outcome.AccountId);
                    break;
            }

            ShowImportResult(ImportResultSummary.FromQr(outcome));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.QrScanFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            payload = null;
            CancelQrImportReview();
            CompleteImportConfirmation(false);
            IsBusy = false;
            ResumeCodeRefreshIfStopped();
            TryStartAutomaticBiometricUnlock();
        }
    }

    public async Task ShowQrAsync()
    {
        if (!CanEditAccounts() || SelectedAccount is null || HasQrImage) return;

        IsBusy = true;
        ClearNotification();
        ClearQrImage();
        try
        {
            var generated = await _accountQrCode.GenerateAsync(SelectedAccount.Id);
            if (generated.IsFailed)
            {
                SetError(MobileStringKeys.QrDisplayFailed);
                return;
            }

            using var png = generated.Value;
            _qrImage = _qrImageFactory.Create(png.Memory);
            OnPropertyChanged(nameof(QrImage));
            OnPropertyChanged(nameof(HasQrImage));
        }
        catch (Exception)
        {
            ClearQrImage();
            SetError(MobileStringKeys.QrDisplayFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task ShowQrForAccountAsync(MobileAccountItem? account)
    {
        if (account is null || !CanEditAccounts() || !TrySelectAccount(account))
            return Task.CompletedTask;

        return ShowQrAsync();
    }

    public Task DismissQrAsync()
    {
        ClearQrImage();
        return Task.CompletedTask;
    }

    public async Task ConfigureAutomaticBackupAsync()
    {
        if (!CanConfigureAutomaticBackup() || _automaticBackup is null) return;

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            var result = await _automaticBackup.ConfigureAsync(operation.Token);
            if (result.IsFailed)
            {
                SetError(MobileStringKeys.AutomaticBackupFailed);
            }
            else if (result.Value.Status == AutomaticBackupRunStatus.NotConfigured)
            {
                SetNotification(
                    Get(MobileStringKeys.AutomaticBackupSetupCancelled),
                    NotificationSeverity.Information);
            }
            else
            {
                SetNotification(
                    Get(result.Value.Status == AutomaticBackupRunStatus.Created
                        ? MobileStringKeys.AutomaticBackupConfigured
                        : MobileStringKeys.AutomaticBackupUpToDate),
                    NotificationSeverity.Success);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        finally
        {
            EndSensitiveOperation(operation);
            NotifyAutomaticBackupChanged();
            IsBusy = false;
            TryStartAutomaticBiometricUnlock();
        }
    }

    public async Task AutomaticBackupNowAsync()
    {
        if (_automaticBackup is null || !IsBackupSettingsVisible || IsBusy) return;

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            var result = await _automaticBackup.BackupNowAsync(operation.Token);
            SetNotification(
                Get(result.IsSuccess && result.Value.Status == AutomaticBackupRunStatus.UpToDate
                    ? MobileStringKeys.AutomaticBackupUpToDate
                    : result.IsSuccess
                        ? MobileStringKeys.AutomaticBackupCreated
                        : MobileStringKeys.AutomaticBackupFailed),
                result.IsSuccess ? NotificationSeverity.Success : NotificationSeverity.Error);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        finally
        {
            EndSensitiveOperation(operation);
            NotifyAutomaticBackupChanged();
            IsBusy = false;
            TryStartAutomaticBiometricUnlock();
        }
    }

    public async Task DisableAutomaticBackupAsync()
    {
        if (_automaticBackup is null || !IsBackupSettingsVisible || IsBusy) return;

        IsBusy = true;
        try
        {
            var result = await _automaticBackup.DisableAsync();
            SetNotification(
                Get(result.IsSuccess
                    ? MobileStringKeys.AutomaticBackupDisabled
                    : MobileStringKeys.AutomaticBackupFailed),
                result.IsSuccess ? NotificationSeverity.Information : NotificationSeverity.Error);
        }
        finally
        {
            NotifyAutomaticBackupChanged();
            IsBusy = false;
        }
    }

    public async Task ExportBackupAsync()
    {
        if (!IsSettingsVisible || IsBusy) return;

        var password = BackupPassword;
        var confirmation = BackupPasswordConfirmation;
        BackupPassword = string.Empty;
        BackupPasswordConfirmation = string.Empty;
        if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(confirmation))
        {
            SetError(MobileStringKeys.BackupPasswordRequired);
            return;
        }

        if (password.Length < _passwordValidation.MinimumLength)
        {
            SetNotification(
                string.Format(
                    Get(MobileStringKeys.BackupPasswordMinimumLength),
                    _passwordValidation.MinimumLength),
                NotificationSeverity.Error);
            return;
        }

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            SetError(MobileStringKeys.BackupPasswordMismatch);
            return;
        }

        IsBusy = true;
        MobileWritableDocument? document = null;
        using var operation = BeginSensitiveOperation();
        try
        {
            var accounts = await _accountManager.GetAllOtpEntriesSortedAsync();
            if (accounts.IsFailed)
            {
                SetError(MobileStringKeys.BackupExportFailed);
                return;
            }

            var suggestedFileName = string.Format(
                Get(MobileStringKeys.BackupFileName),
                _timeProvider.GetUtcNow().ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            document = await _documents.CreateEncryptedBackupAsync(
                suggestedFileName,
                operation.Token);
            if (document is null) return;
            if (!_authorization.State.IsUnlocked || !IsSettingsVisible)
            {
                await document.DiscardAsync();
                SetError(MobileStringKeys.BackupRetryAfterUnlock);
                return;
            }

            var exported = await _exportService.ExportToEncryptedStreamAsync(
                accounts.Value,
                password,
                document.Stream,
                ExportFileFormat.Json,
                operation.Token);
            if (exported.IsFailed)
            {
                await document.DiscardAsync();
                SetError(MobileStringKeys.BackupExportFailed);
                return;
            }

            document.Dispose();
            operation.Token.ThrowIfCancellationRequested();
            SetNotification(
                string.Format(
                    Get(MobileStringKeys.BackupExported),
                    string.IsNullOrWhiteSpace(document.Name) ? suggestedFileName : document.Name),
                NotificationSeverity.Success);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            if (document is not null) await TryDiscardAsync(document);
        }
        catch (Exception)
        {
            var cleanupSucceeded = document is null || await TryDiscardAsync(document);
            SetError(cleanupSucceeded
                ? MobileStringKeys.BackupExportFailed
                : MobileStringKeys.BackupExportCleanupFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            document?.Dispose();
            password = string.Empty;
            confirmation = string.Empty;
            IsBusy = false;
            TryStartAutomaticBiometricUnlock();
        }
    }

    public async Task ImportBackupAsync()
    {
        if (!CanImportEncryptedBackup()) return;

        var password = ImportPassword;
        ImportPassword = string.Empty;
        if (string.IsNullOrWhiteSpace(password))
        {
            SetError(MobileStringKeys.BackupPasswordRequired);
            return;
        }

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            using var document = await _documents.OpenEncryptedBackupAsync(operation.Token);
            if (document is null) return;
            var extension = Path.GetExtension(document.Name);
            if (!BackupFileExtensions.IsSupportedBackup(extension))
            {
                SetError(MobileStringKeys.BackupImportRejected);
                return;
            }
            operation.Token.ThrowIfCancellationRequested();
            BeginImportProgress(MobileStringKeys.ImportingAccounts);
            if (!_authorization.State.IsUnlocked || !IsSettingsVisible)
            {
                SetError(MobileStringKeys.BackupRetryAfterUnlock);
                return;
            }

            Result<IReadOnlyList<Account>> decoded;
            if (extension.Equals(
                    BackupFileExtensions.AutomaticBackup,
                    StringComparison.OrdinalIgnoreCase))
            {
                decoded = _automaticBackupSnapshots is null
                    ? Result.Fail<IReadOnlyList<Account>>("Automatic backup restore is unavailable.")
                    : await _automaticBackupSnapshots.ReadAccountsAsync(
                        document.Stream,
                        password,
                        operation.Token);
            }
            else
            {
                var importedBackup = await _exportService.ImportFromEncryptedStreamAsync(
                    password,
                    document.Stream,
                    operation.Token);
                decoded = importedBackup.IsSuccess
                    ? Result.Ok<IReadOnlyList<Account>>(importedBackup.Value)
                    : Result.Fail<IReadOnlyList<Account>>(importedBackup.Errors);
            }
            if (decoded.IsFailed)
            {
                SetError(MobileStringKeys.BackupImportRejected);
                return;
            }

            if (!HasBackupAccounts(decoded.Value)) return;
            var outcome = await RestoreBackupAccountsAsync(decoded.Value,
                (preview, token) => ResolveBackupImportAsync(preview, token), operation.Token);
            if (outcome is null) return;
            if (outcome.Added + outcome.Replaced > 0) await LoadAccountsAsync();
            operation.Token.ThrowIfCancellationRequested();
            ClearNotification();
            ShowImportResult(ImportResultSummary.FromAccounts(outcome));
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
            EndImportProgress();
            EndSensitiveOperation(operation);
            password = string.Empty;
            CompleteImportConfirmation(false);
            CompleteBackupConflictResolution(null);
            IsBusy = false;
            TryStartAutomaticBiometricUnlock();
        }
    }

    private bool HasBackupAccounts(IReadOnlyList<Account> accounts)
    {
        if (accounts.Count > 0) return true;
        SetNotification(Get(MobileStringKeys.BackupContainsNoAccounts), NotificationSeverity.Information);
        return false;
    }

    private async Task<AccountImportOutcome?> RestoreBackupAccountsAsync(
        IReadOnlyList<Account> accounts,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve,
        CancellationToken token)
    {
        var imported = await _accountImport.RestoreBackupWithConflictResolutionAsync(accounts, resolve, token);
        if (imported.IsSuccess && imported.Value.Status == AccountImportStatus.Cancelled)
        {
            SetNotification(Get(MobileStringKeys.BackupImportCancelled), NotificationSeverity.Information);
            return null;
        }

        if (imported.IsFailed || imported.Value.Status != AccountImportStatus.Completed)
        {
            SetError(MobileStringKeys.BackupImportFailed);
            return null;
        }

        return imported.Value;
    }

    public async Task ExportDiagnosticLogAsync()
    {
        if (!IsMiscSettingsVisible || IsBusy) return;
        var sourcePath = TryGetCurrentLogFilePath();
        if (sourcePath is null)
        {
            SetError(MobileStringKeys.DiagnosticLogUnavailable);
            return;
        }

        IsBusy = true;
        MobileWritableDocument? document = null;
        try
        {
            var suggestedFileName = $"otp-harbor-diagnostic-{_timeProvider.GetUtcNow():yyyyMMdd-HHmmss}.log";
            document = await _documents.CreateDiagnosticLogAsync(suggestedFileName);
            if (document is null) return;

            await using var source = new FileStream(
                sourcePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            await source.CopyToAsync(document.Stream);
            await document.Stream.FlushAsync();
            SetSuccess(MobileStringKeys.DiagnosticLogExported);
        }
        catch (Exception)
        {
            if (document is not null) await TryDiscardAsync(document);
            SetError(MobileStringKeys.DiagnosticLogExportFailed);
        }
        finally
        {
            document?.Dispose();
            IsBusy = false;
        }
    }

    public async Task ReportOnGitHubAsync()
    {
        if (!IsMiscSettingsVisible || IsBusy || _gitHubIssueReporter is null) return;
        IsBusy = true;
        try
        {
            if (await _gitHubIssueReporter.OpenAsync()) SetSuccess(MobileStringKeys.GitHubReportOpened);
            else SetError(MobileStringKeys.GitHubReportFailed);
        }
        catch { SetError(MobileStringKeys.GitHubReportFailed); }
        finally { IsBusy = false; }
    }

    public async Task EmailDiagnosticLogAsync()
    {
        if (!IsMiscSettingsVisible || IsBusy || _diagnosticLogEmail is null) return;
        var sourcePath = TryGetCurrentLogFilePath();
        if (sourcePath is null)
        {
            SetError(MobileStringKeys.DiagnosticLogUnavailable);
            return;
        }

        IsBusy = true;
        try
        {
            var attachmentName =
                $"otp-harbor-diagnostic-{_timeProvider.GetUtcNow():yyyyMMdd-HHmmss}.log";
            var result = await _diagnosticLogEmail.OpenDraftAsync(new DiagnosticLogEmailRequest(
                sourcePath,
                attachmentName,
                DiagnosticSupportContact.EmailAddress,
                Get(MobileStringKeys.DiagnosticLogEmailSubject),
                DiagnosticEmailBody.Format(
                    Get(MobileStringKeys.DiagnosticLogEmailBody),
                    Get(MobileStringKeys.DiagnosticSystemSummary),
                    Get(MobileStringKeys.DiagnosticDeviceSummary),
                    Get(MobileStringKeys.ThemeDark), Get(MobileStringKeys.ThemeLight),
                    MinimumLogLevel.ToString(), _diagnosticEnvironment, _strings.Culture.Name,
                    Get(MobileStringKeys.DiagnosticPortrait), Get(MobileStringKeys.DiagnosticLandscape)),
                Get(MobileStringKeys.DiagnosticLogEmailChooser)));
            if (result.IsSuccess)
                SetSuccess(MobileStringKeys.DiagnosticLogEmailDraftOpened);
            else
                SetError(MobileStringKeys.DiagnosticLogEmailFailed);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.DiagnosticLogEmailFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string? TryGetCurrentLogFilePath()
    {
        try
        {
            var logDirectory = Path.GetFullPath(_paths.LogDirectory);
            if (!Directory.Exists(logDirectory)) return null;

            var configuredName = Path.GetFileNameWithoutExtension(_paths.LogFilePath);
            var extension = Path.GetExtension(_paths.LogFilePath);
            return Directory
                .EnumerateFiles(logDirectory, $"{configuredName}*{extension}", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFullPath)
                .Where(path => string.Equals(
                    Path.GetDirectoryName(path),
                    logDirectory,
                    OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async void OnSyncRecoveryRequested(object? sender, string path)
    {
        if (IsSyncSettingsVisible && _authorization.State.IsUnlocked)
            await ImportAccountFileAsync(path);
    }

    public Task ImportAccountFileAsync() => ImportAccountFileAsync(null);

    private async Task ImportAccountFileAsync(string? recoveryPath)
    {
        if (!CanImportAccountFile()) return;

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            using var document = recoveryPath is null
                ? await _documents.OpenAccountImportAsync(operation.Token)
                : new MobileReadableDocument(File.OpenRead(recoveryPath), Path.GetFileName(recoveryPath));
            if (document is null) return;
            BeginImportProgress(MobileStringKeys.ImportingAccounts);
            if (!_authorization.State.IsUnlocked || !(IsSettingsVisible || IsAccountListVisible))
            {
                SetError(MobileStringKeys.BackupRetryAfterUnlock);
                return;
            }

            if (string.IsNullOrWhiteSpace(document.Name))
            {
                SetError(MobileStringKeys.AccountFileImportRejected);
                return;
            }

            var decoded = await _exportService.ImportFromStreamWithFormatSelectionAsync(
                document.Stream,
                document.Name,
                (formats, token) =>
                {
                    EndImportProgress();
                    return MigrationImport.ChooseDetectedFormatAsync(formats, document.Name, token);
                }, (request, token) => ShowImportBackupPasswordAsync(request, token, isInitialRestore: false),
                operation.Token);
            if (decoded.IsFailed && decoded.Errors.OfType<AccountImportReadCancelled>().Any()) return;
            if (recoveryPath is not null && decoded.IsSuccess && !HasBackupAccounts(decoded.Value)) return;
            if (decoded.IsSuccess && decoded.Value.Count == 0
                && decoded.Successes.OfType<AccountImportReadSummary>().FirstOrDefault() is { TrashedCount: > 0 })
            {
                EndImportProgress();
                await ShowImportConfirmationAsync(Get(FileImportStringKeys.NoActiveAccounts), operation.Token, acknowledgementOnly: true);
                return;
            }
            if (decoded.IsFailed || decoded.Value.Count == 0)
            {
                var summary = decoded.IsFailed
                    ? decoded.Errors.OfType<AccountImportReadError>().FirstOrDefault()?.Summary
                    : decoded.Successes.OfType<AccountImportReadSummary>().FirstOrDefault();
                if (summary is not null)
                {
                    EndImportProgress();
                    while (await MigrationImport.WaitForFileReviewAsync(summary, document.Name, operation.Token))
                        await ReviewExternalImportAsync(new AccountImportPreview(0, 0, ImportConflictStrategy.SkipExisting), summary, document.Name, operation.Token);
                    SetNotification(TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Blocked(_strings.Get, summary), NotificationSeverity.Error);
                }
                else SetError(MobileStringKeys.AccountFileImportRejected);
                return;
            }

            EndImportProgress();
            var fileSummary = decoded.Successes.OfType<AccountImportReadSummary>().FirstOrDefault() ?? new AccountImportReadSummary(decoded.Value.Count);
            var duplicatesOnly = false;
            Task<AccountImportResolution?> ResolveAsync(AccountImportPreview preview, CancellationToken token) =>
                ResolveExternalImportAsync(preview, fileSummary, document.Name, token, () => duplicatesOnly = true);
            var imported = fileSummary.Format == AccountImportFormat.EncryptedOtpHarborBackup
                ? await _accountImport.RestoreBackupWithConflictResolutionAsync(decoded.Value, ResolveAsync, operation.Token)
                : await _accountImport.ImportWithConflictResolutionAsync(decoded.Value, ResolveAsync, operation.Token);
            if (imported.IsFailed)
            {
                SetError(MobileStringKeys.AccountFileImportFailed);
                return;
            }

            var outcome = imported.Value;
            if (outcome.Status == AccountImportStatus.Cancelled)
            {
                if (duplicatesOnly) return;
                SetNotification(
                    Get(MobileStringKeys.AccountFileImportCancelled),
                    NotificationSeverity.Information);
                return;
            }

            if (outcome.Status != AccountImportStatus.Completed)
            {
                SetError(MobileStringKeys.AccountFileImportFailed);
                return;
            }

            if (outcome.Added + outcome.Replaced > 0) await LoadAccountsAsync();
            operation.Token.ThrowIfCancellationRequested();
            ClearNotification();
            ShowImportResult(ImportResultSummary.FromAccounts(outcome));
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.AccountFileImportFailed);
        }
        finally
        {
            EndImportProgress();
            EndSensitiveOperation(operation);
            CompleteImportConfirmation(false);
            CompleteBackupConflictResolution(null);
            IsBusy = false;
            ResumeCodeRefreshIfStopped();
            TryStartAutomaticBiometricUnlock();
        }
    }

    public async Task SelectThemeAsync(AppThemePreference preference)
    {
        if (!CanSelectTheme()
            || _appearanceSettingsService is null
            || _appearanceSettingsService.ThemePreference == preference)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var saved = await _appearanceSettingsService.SetThemePreferenceAsync(preference);
            if (saved.IsFailed)
            {
                SetError(MobileStringKeys.SettingsSaveFailed);
                return;
            }

            NotifyThemeSelectionChanged();
            ClearNotification();
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.SettingsSaveFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private MobileAsyncCommand SettingsCategoryCommand(MobileSettingsCategory category) =>
        new(
            () => ShowSettingsCategoryAsync(category),
            () => IsSettingsCategoryListVisible && !IsBusy);

    private void NotifySettingsCategoryChanged()
    {
        CloseSessionLogWhenHidden();
        OnPropertyChanged(nameof(IsSettingsCategoryListVisible));
        OnPropertyChanged(nameof(IsSettingsCategoryDetailVisible));
        OnPropertyChanged(nameof(IsAppearanceSettingsVisible));
        OnPropertyChanged(nameof(IsBrandIconSettingsVisible));
        OnPropertyChanged(nameof(IsSecuritySettingsVisible));
        OnPropertyChanged(nameof(IsBackupSettingsVisible));
        OnPropertyChanged(nameof(IsSyncSettingsVisible));
        if (!IsSyncSettingsVisible) Sync?.Stop();
        OnPropertyChanged(nameof(IsImportExportSettingsVisible));
        OnPropertyChanged(nameof(IsMiscSettingsVisible));
        OnPropertyChanged(nameof(IsFaqSettingsVisible));
        OnPropertyChanged(nameof(IsInfoSettingsVisible));
        OnPropertyChanged(nameof(SettingsCategoryTitle));
        NotifyCommands();
    }

    private void CloseSessionLogWhenHidden()
    {
        if (SessionLog is { IsExpanded: true } log && !IsMiscSettingsVisible)
            log.IsExpanded = false;
    }

    public Task ImportBrandIconsAsync() =>
        IsSettingsVisible && !IsBusy && _brandIconPackService is not null
            ? ImportBrandIconsCoreAsync(_documents.OpenBrandIconPackAsync, fromAttachment: false)
            : Task.CompletedTask;

    public bool CanReviewBrandIconAttachment =>
        !_disposed && _brandIconPackService is not null && _authorization.State.IsUnlocked
        && IsAccountsVisible && !IsBusy && !IsWaitingForStartupSurface
        && !IsEditorVisible && !IsGroupEditorVisible && !IsInitialQuickUnlockOfferVisible
        && !IsImportConfirmationVisible && !IsDeleteConfirmationVisible;

    public Task ReviewBrandIconAttachmentAsync(Func<CancellationToken, Task<MobileReadableDocument?>> openDocument) =>
        CanReviewBrandIconAttachment
            ? ImportBrandIconsCoreAsync(openDocument, fromAttachment: true)
            : Task.CompletedTask;

    private async Task ImportBrandIconsCoreAsync(
        Func<CancellationToken, Task<MobileReadableDocument?>> openDocument, bool fromAttachment)
    {
        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            using var document = await openDocument(operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (document is null)
            {
                if (fromAttachment)
                    SetError(MobileStringKeys.BrandIconPackImportFailed);
                else
                    SetNotification(Get(MobileStringKeys.NoBrandIconPackSelected), NotificationSeverity.Information);
                return;
            }

            if (fromAttachment)
            {
                if (!string.Equals(Path.GetExtension(document.Name), ".otphicons", StringComparison.OrdinalIgnoreCase))
                {
                    SetError(MobileStringKeys.BrandIconPackImportFailed);
                    return;
                }

                var message = Get(MobileStringKeys.ConfirmAttachedIconPack) + "\n\n"
                    + Get(MobileStringKeys.FaqImportIconPacksDisclaimer);
                if (!await ShowImportConfirmationAsync(message, operation.Token,
                        titleKey: MobileStringKeys.ImportSimpleIconsPack)) return;
                operation.Token.ThrowIfCancellationRequested();
                if (!_authorization.State.IsUnlocked || !IsAccountsVisible) return;
            }

            BeginImportProgress(MobileStringKeys.ImportingBrandIcons, showImmediately: true);
            await Task.Yield();
            var imported = await _brandIconPackService!.ImportAsync(document.Stream, document.Name, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (imported.IsFailed)
            {
                SetError(MobileStringKeys.BrandIconPackImportFailed);
                return;
            }

            SetNotification(
                string.Format(
                    Get(MobileStringKeys.BrandIconPackImported),
                    imported.Value.BrandCount,
                    imported.Value.ProviderDisplayName,
                    imported.Value.Version),
                NotificationSeverity.Success);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.BrandIconPackImportFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            EndImportProgress();
            IsBusy = false;
        }
    }

    public async Task ResetBrandIconsAsync()
    {
        if (!IsSettingsVisible || IsBusy || _brandIconPackService is null) return;
        IsBusy = true;
        try
        {
            BeginImportProgress(MobileStringKeys.RemovingBrandIcons, showImmediately: true);
            await Task.Yield();
            var result = await _brandIconPackService.ResetAsync();
            SetNotification(
                Get(result.IsSuccess
                    ? MobileStringKeys.BrandIconPackReset
                    : MobileStringKeys.BrandIconPackResetFailed),
                result.IsSuccess ? NotificationSeverity.Success : NotificationSeverity.Error);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.BrandIconPackResetFailed);
        }
        finally
        {
            EndImportProgress();
            IsBusy = false;
        }
    }

    public Task ResolveImportConfirmationAsync(bool confirmed)
    {
        CompleteImportConfirmation(confirmed);
        return Task.CompletedTask;
    }

    public Task SelectAllBackupConflictsAsync(AccountImportConflictAction action)
    {
        if (!IsBackupConflictResolutionVisible) return Task.CompletedTask;
        foreach (var conflict in BackupImportConflicts)
            conflict.Select(action);
        OnPropertyChanged(nameof(IsAllBackupConflictsSkipped));
        OnPropertyChanged(nameof(IsAllBackupConflictsReplaced));
        _confirmBackupConflictResolutionCommand.NotifyCanExecuteChanged();
        return Task.CompletedTask;
    }

    public Task ConfirmBackupConflictResolutionAsync()
    {
        if (!IsBackupConflictResolutionVisible
            || BackupImportConflicts.All(value => value.IsSkipSelected))
        {
            return Task.CompletedTask;
        }
        CompleteBackupConflictResolution(new AccountImportResolution(
            BackupImportConflicts.Select(value => value.ToResolution()).ToList()));
        return Task.CompletedTask;
    }

    public Task CancelBackupConflictResolutionAsync()
    {
        CompleteBackupConflictResolution(null);
        return Task.CompletedTask;
    }

    public Task SelectAllQrConflictsAsync(QrAccountConflictDecision decision)
    {
        if (!IsQrImportResolutionVisible) return Task.CompletedTask;
        foreach (var conflict in QrImportConflicts)
            conflict.Select(decision);
        NotifyQrImportSelectionChanged();
        return Task.CompletedTask;
    }

    public Task ConfirmQrImportResolutionAsync()
    {
        ExternalImportReview?.ImportCommand.Execute(null);
        return Task.CompletedTask;
    }

    public Task CancelQrImportResolutionAsync()
    {
        CancelQrImportReview();
        return Task.CompletedTask;
    }

    public Task DismissImportResultAsync()
    {
        ShowImportResult(null);
        _initialRestoreResultDismissed?.TrySetResult();
        return Task.CompletedTask;
    }

    public Task BeginAddGroupAsync()
    {
        if (!IsAccountListVisible || IsBusy || _allAccounts.Count == 0)
            return Task.CompletedTask;

        ClearGroupEditor();
        RefreshGroupColorOptions(null);
        PopulateGroupEditorAccounts(null);
        CancelCodeRefresh();
        IsGroupEditorVisible = true;
        ClearNotification();
        return Task.CompletedTask;
    }

    public Task BeginEditGroupAsync(Guid groupId)
    {
        if (!IsAccountListVisible || IsBusy) return Task.CompletedTask;

        var group = Groups.FirstOrDefault(item => item.Id == groupId)?.Group;
        if (group is null) return Task.CompletedTask;

        ClearGroupEditor();
        _editingGroupId = group.Id;
        GroupEditorName = group.Name;
        RefreshGroupColorOptions(group.Color);
        PopulateGroupEditorAccounts(group.Id);
        CancelCodeRefresh();
        IsGroupEditorVisible = true;
        ClearNotification();
        return Task.CompletedTask;
    }

    public async Task SaveGroupAsync()
    {
        if (!IsGroupEditorVisible || IsBusy) return;

        var name = GroupEditorName.Trim();
        if (name.Length == 0)
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupNameRequired);
            return;
        }

        if (Groups.Any(group => group.Id != _editingGroupId
                && string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupNameDuplicate);
            return;
        }

        var selectedAccountIds = _allGroupEditorAccounts
            .Where(account => account.IsSelected)
            .Select(account => account.AccountId)
            .ToArray();
        if (selectedAccountIds.Length == 0)
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupAccountRequired);
            return;
        }

        var color = SelectedGroupColor ?? GroupColorOptions.FirstOrDefault();
        if (color is null)
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupSaveFailed);
            return;
        }

        var group = new AccountGroup(_editingGroupId ?? Guid.NewGuid(), name, color.Hex);
        IsBusy = true;
        try
        {
            var result = await _accountManager.SaveGroupAsync(group, selectedAccountIds);
            if (result.IsFailed)
            {
                GroupEditorMessage = Get(MobileStringKeys.GroupSaveFailed);
                return;
            }

            _selectedGroupId = group.Id;
            _showFavoritesOnly = false;
            var selectedIds = selectedAccountIds.ToHashSet();
            foreach (var account in _allAccounts)
            {
                account.UpdateGroupMembership(group, selectedIds.Contains(account.Id));
            }

            ClearGroupEditor();
            IsGroupEditorVisible = false;
            RefreshGroups();
            ApplyAccountFilter();
            RequestGroupReveal(group.Id);
            StartCodeRefresh();
        }
        catch (Exception)
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupSaveFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task CancelGroupEditAsync()
    {
        if (!IsGroupEditorVisible || IsBusy) return Task.CompletedTask;
        ClearGroupEditor();
        IsGroupEditorVisible = false;
        ClearNotification();
        StartCodeRefresh();
        return Task.CompletedTask;
    }

    public Task BeginDeleteGroupAsync()
    {
        if (!IsGroupEditorVisible || !IsEditingGroup || IsBusy)
            return Task.CompletedTask;

        IsDeleteGroupConfirmationVisible = true;
        return Task.CompletedTask;
    }

    public async Task ConfirmDeleteGroupAsync()
    {
        if (!IsDeleteGroupConfirmationVisible || !_editingGroupId.HasValue || IsBusy)
            return;

        var groupId = _editingGroupId.Value;
        IsBusy = true;
        try
        {
            var result = await _accountManager.DeleteGroupAsync(groupId);
            if (result.IsFailed)
            {
                GroupEditorMessage = Get(MobileStringKeys.GroupDeleteFailed);
                IsDeleteGroupConfirmationVisible = false;
                return;
            }

            if (_selectedGroupId == groupId) _selectedGroupId = null;
            ClearGroupEditor();
            IsGroupEditorVisible = false;
            await LoadAccountsAsync();
        }
        catch (Exception)
        {
            GroupEditorMessage = Get(MobileStringKeys.GroupDeleteFailed);
            IsDeleteGroupConfirmationVisible = false;
        }
        finally
        {
            IsBusy = false;
            ResumeCodeRefreshIfStopped();
        }
    }

    public Task CancelDeleteGroupAsync()
    {
        if (!IsBusy) IsDeleteGroupConfirmationVisible = false;
        return Task.CompletedTask;
    }

    public Task BeginAddAsync()
    {
        if (!CanEditAccounts()) return Task.CompletedTask;
        ClearEditor();
        IsAdvancedOptionsExpanded = true;
        RefreshBrandIconOptions(null);
        IsDeleteConfirmationVisible = false;
        IsEditorVisible = true;
        CaptureAccountEditorBaseline();
        ClearNotification();
        return Task.CompletedTask;
    }

    public async Task BeginEditAsync()
    {
        if (!CanEditAccounts() || SelectedAccount is null) return;
        var selectedAccountId = SelectedAccount.Id;
        IsBusy = true;
        try
        {
            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            var account = loaded.IsSuccess
                ? loaded.Value.FirstOrDefault(value => value.ID == selectedAccountId)
                : null;
            if (account is null)
            {
                SetError(MobileStringKeys.LoadingAccountsFailed);
                return;
            }

            ClearQrImage();
            _editingAccountId = account.ID;
            OnPropertyChanged(nameof(IsEditingExistingAccount));
            NotifyEditorSecretAuthorizationChanged();
            EditorIssuer = account.Issuer;
            EditorAccountName = account.AccountName ?? string.Empty;
            EditorSecret = account.Secret;
            EditorPeriodSeconds = account.PeriodSeconds;
            EditorAlgorithmIndex = account.Algorithm?.ToUpperInvariant() switch { "SHA1" => 0, "SHA256" => 1, "SHA512" => 2, _ => -1 };
            EditorDigits = account.Digits;
            EditorIsFavorite = account.IsFavorite;
            RefreshBrandIconOptions(_brandIconPackService?.GetAccountBrandId(account.ID));
            IsDeleteConfirmationVisible = false;
            IsAdvancedOptionsExpanded = true;
            IsEditorVisible = true;
            CaptureAccountEditorBaseline();
            ClearNotification();
        }
        catch (Exception)
        {
            ClearEditor();
            SetError(MobileStringKeys.LoadingAccountsFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task BeginEditForAccountAsync(MobileAccountItem? account)
    {
        if (account is null || !CanEditAccounts() || !TrySelectAccount(account))
            return Task.CompletedTask;

        return BeginEditAsync();
    }

    public async Task AuthorizeEditorSecretAsync()
    {
        if (!RequiresEditorSecretAuthorization || IsBusy) return;

        EditorSecretMessage = string.Empty;
        IsBusy = true;
        try { await PrepareSensitiveAuthenticationAsync(); }
        finally { IsBusy = false; }
        if (!RequiresEditorSecretAuthorization) return;
        if (IsPasswordAuthorizationSelected || !IsAppLockEnabled)
        {
            EditorSecretAuthorizationPassword = string.Empty;
            IsEditorSecretPasswordPromptVisible = true;
            return;
        }

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            var result = await _authorization.AuthorizeSensitiveOperationAsync(SelectedAuthorizationMethod, operation.Token);
            if (!_authorization.State.IsUnlocked) { LockCore(); return; }
            if (operation.IsCancellationRequested) return;
            if (result == AuthorizationResult.Success)
            {
                await GrantEditorSecretAccessAsync();
            }
            else if (result == AuthorizationResult.PasswordRequired)
            {
                SelectPasswordAuthorizationFallback();
                EditorSecretAuthorizationPassword = string.Empty;
                IsEditorSecretPasswordPromptVisible = true;
            }
            else if (result != AuthorizationResult.Cancelled)
            {
                EditorSecretMessage = Get(MobileStringKeys.AccountSecretAuthorizationFailed);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            EditorSecretMessage = Get(MobileStringKeys.AccountSecretAuthorizationFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            IsBusy = false;
        }
    }

    public async Task ConfirmEditorSecretAuthorizationAsync()
    {
        if (!IsEditorSecretPasswordPromptVisible
            || !CanConfirmSensitiveAuthorization(EditorSecretAuthorizationPassword)
            || IsBusy)
        {
            return;
        }

        var password = EditorSecretAuthorizationPassword;
        EditorSecretAuthorizationPassword = string.Empty;
        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            var result = IsPasswordAuthorizationSelected
                ? await _authorization.TryUnlockWithPasswordAsync(password)
                : await _authorization.AuthorizeSensitiveOperationAsync(SelectedAuthorizationMethod, operation.Token);
            if (!_authorization.State.IsUnlocked) { LockCore(); return; }
            if (operation.IsCancellationRequested || result == AuthorizationResult.Cancelled) return;
            if (result == AuthorizationResult.Success)
            {
                IsEditorSecretPasswordPromptVisible = false;
                await GrantEditorSecretAccessAsync();
            }
            else
            {
                if (result == AuthorizationResult.PasswordRequired) SelectPasswordAuthorizationFallback();
                EditorSecretMessage = Get(MobileStringKeys.AccountSecretAuthorizationFailed);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            EditorSecretMessage = Get(MobileStringKeys.AccountSecretAuthorizationFailed);
        }
        finally
        {
            EndSensitiveOperation(operation);
            password = string.Empty;
            IsBusy = false;
        }
    }

    public Task CancelEditorSecretAuthorizationAsync()
    {
        if (IsBusy) return Task.CompletedTask;
        EditorSecretAuthorizationPassword = string.Empty;
        IsEditorSecretPasswordPromptVisible = false;
        EditorSecretMessage = string.Empty;
        return Task.CompletedTask;
    }

    private Task GrantEditorSecretAccessAsync()
    {
        if (!_editingAccountId.HasValue) return Task.CompletedTask;

        SetEditorSecretAuthorized(true);
        IsEditorSecretRevealed = true;
        return Task.CompletedTask;
    }

    public async Task SaveAccountAsync()
    {
        if (!IsEditorVisible || IsBusy) return;

        var issuer = EditorIssuer.Trim();
        var accountName = EditorAccountName.Trim();
        var enteredSecret = EditorSecret;
        EditorSecret = string.Empty;
        if (issuer.Length == 0)
        {
            EditorIssuerMessage = Get(MobileStringKeys.IssuerRequired);
            return;
        }

        IsBusy = true;
        string? secret = null;
        try
        {
            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            if (loaded.IsFailed)
            {
                SetError(MobileStringKeys.AccountSaveFailed);
                return;
            }

            var existing = _editingAccountId.HasValue
                ? loaded.Value.FirstOrDefault(account => account.ID == _editingAccountId.Value)
                : null;
            if (_editingAccountId.HasValue && existing is null)
            {
                SetError(MobileStringKeys.AccountSaveFailed);
                return;
            }
            if (existing is not null
                && enteredSecret.Length > 0
                && !_isEditorSecretAuthorized
                && !string.Equals(existing.Secret, enteredSecret, StringComparison.Ordinal))
            {
                EditorSecretMessage = Get(MobileStringKeys.AccountSecretAuthorizationRequired);
                return;
            }

            secret = existing is not null && (enteredSecret.Length == 0 || enteredSecret == existing.Secret)
                ? existing.Secret
                : SecretValidation.NormalizeBase32Secret(enteredSecret);
            if (string.IsNullOrWhiteSpace(secret))
            {
                EditorSecretMessage = Get(MobileStringKeys.SecretRequired);
                return;
            }

            var isSecretValid = existing is not null && string.Equals(secret, existing.Secret, StringComparison.Ordinal)
                ? SecretValidation.IsValidStoredBase32Secret(secret)
                : SecretValidation.IsValidNewAccountBase32Secret(secret);
            if (!isSecretValid)
            {
                EditorSecretMessage = Get(MobileStringKeys.SecretInvalid);
                return;
            }
            if (!TotpConfigurationPolicy.IsSupported(EditorAlgorithm, EditorDigits))
            {
                IsAdvancedOptionsExpanded = true;
                EditorPeriodMessage = Get(MobileStringKeys.TotpConfigurationInvalid);
                return;
            }

            if (EditorPeriodSeconds is not int periodSeconds
                || !TotpPeriodPolicy.IsSupported(periodSeconds))
            {
                IsAdvancedOptionsExpanded = true;
                EditorPeriodMessage = Get(MobileStringKeys.TotpPeriodInvalid);
                return;
            }

            if (loaded.Value.Any(account =>
                    account.ID != _editingAccountId
                    && string.Equals(account.Issuer.Trim(), issuer, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        (account.AccountName ?? string.Empty).Trim(),
                        accountName,
                        StringComparison.OrdinalIgnoreCase)))
            {
                SetError(MobileStringKeys.DuplicateAccount);
                return;
            }

            var updated = new Account(
                _editingAccountId ?? Guid.NewGuid(),
                issuer,
                secret,
                accountName.Length == 0 ? null : accountName,
                periodSeconds,
                isFavorite: EditorIsFavorite,
                groups: existing?.Groups,
                algorithm: EditorAlgorithm, digits: EditorDigits);
            var saved = existing is null
                ? await _accountManager.AddNewAsync(updated)
                : await _accountManager.UpdateAsync(existing, updated);
            if (saved.IsFailed)
            {
                SetError(MobileStringKeys.AccountSaveFailed);
                return;
            }

            var iconPreferenceSaved = true;
            if (_brandIconPackService is not null)
            {
                try
                {
                    if (SelectedEditorBrandIconOption?.IsPendingCustomIcon == true
                        && _pendingCustomIconBytes is { Length: > 0 })
                    {
                        await using var pendingIcon = new MemoryStream(
                            _pendingCustomIconBytes,
                            writable: false);
                        iconPreferenceSaved = (await _brandIconPackService.ImportCustomIconAsync(
                            updated.ID,
                            pendingIcon,
                            _pendingCustomIconFileName)).IsSuccess;
                    }
                    else
                    {
                        iconPreferenceSaved = (await _brandIconPackService.SetAccountBrandIdAsync(
                            updated.ID,
                            SelectedEditorBrandIconOption?.Id)).IsSuccess;
                    }
                }
                catch (Exception)
                {
                    iconPreferenceSaved = false;
                }
            }

            var savedId = updated.ID;
            var refreshCode = existing is null
                || !string.Equals(existing.Secret, updated.Secret, StringComparison.Ordinal)
                || existing.PeriodSeconds != updated.PeriodSeconds
                || existing.Algorithm != updated.Algorithm
                || existing.Digits != updated.Digits;
            ApplySavedAccount(updated);
            // If refresh stopped while editing, returning to the list will refresh every row once.
            if (refreshCode && _codeLifetime is not null)
                await RefreshSavedAccountCodeAsync(savedId);
#if DEBUG
            TraceCodeRefresh(refreshCode ? "save-totp-updated" : "save-metadata-only");
#endif
            ClearEditor();
            IsEditorVisible = false;
            ResumeCodeRefreshIfStopped();
            RequestAccountReveal(savedId);
            SetSuccess(iconPreferenceSaved
                ? MobileStringKeys.AccountSaved
                : MobileStringKeys.AccountSavedIconPreferenceFailed);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.AccountSaveFailed);
        }
        finally
        {
            enteredSecret = string.Empty;
            secret = null;
            IsBusy = false;
        }
    }

    public Task CancelEditAsync()
    {
        if (IsBusy) return Task.CompletedTask;
        ClearEditor();
        IsEditorVisible = false;
        ClearNotification();
        ResumeCodeRefreshIfStopped();
        return Task.CompletedTask;
    }

    public async Task SaveAccountAndNavigateBackAsync()
    {
        if (!IsAccountEditorExitConfirmationVisible || IsBusy) return;
        IsAccountEditorExitConfirmationVisible = false;
        await SaveAccountAsync();
    }

    public Task DiscardAccountChangesAsync()
    {
        if (!IsAccountEditorExitConfirmationVisible || IsBusy) return Task.CompletedTask;
        IsAccountEditorExitConfirmationVisible = false;
        return CancelEditAsync();
    }

    public Task CancelAccountNavigationAsync()
    {
        if (!IsBusy) IsAccountEditorExitConfirmationVisible = false;
        return Task.CompletedTask;
    }

    public Task BeginDeleteAsync()
    {
        if (!CanEditAccounts() || SelectedAccount is null) return Task.CompletedTask;
        ClearQrImage();
        _pendingDeleteAccountId = SelectedAccount.Id;
        _pendingDeleteDisplayName = SelectedAccount.DisplayName;
        IsDeleteConfirmationVisible = true;
        OnPropertyChanged(nameof(DeletePrompt));
        OnPropertyChanged(nameof(DeleteWarningText));
        ClearNotification();
        return Task.CompletedTask;
    }

    public Task BeginDeleteForAccountAsync(MobileAccountItem? account)
    {
        if (account is null || !CanEditAccounts() || !TrySelectAccount(account))
            return Task.CompletedTask;

        return BeginDeleteAsync();
    }

    public async Task ConfirmDeleteAsync()
    {
        if (!IsDeleteConfirmationVisible || !_pendingDeleteAccountId.HasValue || IsBusy) return;

        var accountId = _pendingDeleteAccountId.Value;
        IsBusy = true;
        try
        {
            if (!_isDeleteWithoutBackupWarning && _automaticBackup?.Status.IsConfigured == true)
            {
                var checkpointSucceeded = false;
                try
                {
                    var checkpoint = await _automaticBackup.EnsureCurrentCheckpointAsync();
                    checkpointSucceeded = checkpoint.IsSuccess
                        && checkpoint.Value.Status is AutomaticBackupRunStatus.Created
                            or AutomaticBackupRunStatus.UpToDate
                            or AutomaticBackupRunStatus.NotConfigured;
                }
                catch (Exception)
                {
                    checkpointSucceeded = false;
                }

                if (!checkpointSucceeded)
                {
                    _isDeleteWithoutBackupWarning = true;
                    OnPropertyChanged(nameof(DeleteConfirmTitle));
                    OnPropertyChanged(nameof(DeletePrompt));
                    OnPropertyChanged(nameof(DeleteWarningText));
                    OnPropertyChanged(nameof(DeleteConfirmationActionText));
                    return;
                }
            }

            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            var account = loaded.IsSuccess
                ? loaded.Value.FirstOrDefault(value => value.ID == accountId)
                : null;
            if (account is null || (await _accountManager.DeleteAsync(account)).IsFailed)
            {
                SetError(MobileStringKeys.AccountDeleteFailed);
                return;
            }

            if (_brandIconPackService is not null)
            {
                try
                {
                    await _brandIconPackService.SetAccountBrandIdAsync(accountId, null);
                }
                catch (Exception)
                {
                    // Account deletion is authoritative; a stale local display preference is harmless.
                }
            }

            IsDeleteConfirmationVisible = false;
            ApplyDeletedAccount(accountId);
            SetSuccess(MobileStringKeys.AccountDeleted);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.AccountDeleteFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task CancelDeleteAsync()
    {
        if (!IsBusy) IsDeleteConfirmationVisible = false;
        return Task.CompletedTask;
    }

    public async Task CopyAccountCodeAsync(MobileAccountItem? account)
    {
        if (account is null || HasQrImage || !CanEditAccounts() || !TrySelectAccount(account)) return;

        IsBusy = true;
        ClearNotification();
        var code = account.Code;
        try
        {
            if (code.Length == 0)
            {
                SetError(MobileStringKeys.CodeUnavailable);
                return;
            }

            if (await CopyCodeCoreAsync(code))
                ShowCopyConfirmation(account);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.CodeCopyFailed);
        }
        finally
        {
            code = string.Empty;
            IsBusy = false;
        }
    }

    public async Task ToggleAccountFavoriteAsync(MobileAccountItem? account)
    {
        if (account is null
            || !CanEditAccounts()
            || _isFavoriteUpdateInProgress
            || !_allAccounts.Contains(account))
        {
            return;
        }

        _isFavoriteUpdateInProgress = true;
        ClearNotification();
        try
        {
            var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
            var existing = loaded.IsSuccess
                ? loaded.Value.FirstOrDefault(value => value.ID == account.Id)
                : null;
            if (existing is null)
            {
                SetError(MobileStringKeys.FavoriteUpdateFailed);
                return;
            }

            var isFavorite = !account.IsFavorite;
            var saved = await _accountManager.UpdateAsync(
                existing,
                existing.WithFavorite(isFavorite));
            if (saved.IsFailed)
            {
                SetError(MobileStringKeys.FavoriteUpdateFailed);
                return;
            }

            var wasFilteringFavorites = _showFavoritesOnly;
            account.UpdateFavorite(isFavorite);
            RefreshFavoriteState();
            if (wasFilteringFavorites || HasEffectiveAccountSearch)
                ApplyAccountFilter(wasFilteringFavorites ? account.Id : null, notifyCommands: wasFilteringFavorites);
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.FavoriteUpdateFailed);
        }
        finally
        {
            _isFavoriteUpdateInProgress = false;
        }
    }

    public void SetAccountListScrolling(bool isScrolling)
    {
        if (_isAccountListScrolling == isScrolling) return;
        _isAccountListScrolling = isScrolling;
    }

    public BrandInfo MaterializeBrand(BrandInfo brand) =>
        _brandIconResolver.MaterializeIconData(brand);

    public bool TryGetMaterializedBrand(BrandInfo brand, out BrandInfo materialized) =>
        _brandIconResolver.TryGetMaterializedIconData(brand, out materialized);

    public void SetRealizedAccounts(IReadOnlyCollection<MobileAccountItem> realizedAccounts)
    {
        ArgumentNullException.ThrowIfNull(realizedAccounts);
        if (realizedAccounts.Count == 0)
        {
            _realizedAccountIds.Clear();
            return;
        }
        if (!IsAccountListVisible || _isAccountListScrolling || Accounts.Count <= FullListCodeRefreshLimit) return;

        var realizedIds = realizedAccounts
            .Where(Accounts.Contains)
            .Select(account => account.Id)
            .ToHashSet();
        if (_realizedAccountIds.SetEquals(realizedIds)) return;

        _realizedAccountIds.Clear();
        _realizedAccountIds.UnionWith(realizedIds);
        foreach (var account in realizedAccounts)
            account.RefreshCodeBindings();
    }

    public void OnEnteredBackground(bool lockImmediately)
    {
        _syncForeground = false;
        Sync?.SetReceptionEnabled(false);
        Sync?.Stop();
        _automaticBiometricUnlockPending = false;
        CloseAccountBrandIconPicker();
        if (_isInitialRestoreReadingBackup) _sensitiveOperationLifetime?.Cancel();
        if (!_authorization.State.IsUnlocked || _disposed) return;

        // A brief background trip can leave the same native rows on screen without another layout.
        CancelCodeRefresh(resetRealizedAccounts: false);
        ClearQrImage();
        if (!IsAppLockEnabled)
        {
            CancelBackgroundLockTimer();
            _backgroundedAtTimestamp = _timeProvider.GetTimestamp();
            return;
        }
        if (lockImmediately)
        {
            LockCore();
            return;
        }

        CancelBackgroundLockTimer();
        _backgroundedAtTimestamp = _timeProvider.GetTimestamp();
        _backgroundLockTimer = _timeProvider.CreateTimer(
            static state => ((MobileShellViewModel)state!).PostBackgroundLockCheck(),
            this,
            BackgroundLockGracePeriod,
            Timeout.InfiniteTimeSpan);
    }

    public void OnReturnedToForeground()
    {
        if (_disposed) return;
        _syncForeground = true;
        if (!IsAppLockEnabled)
        {
            _backgroundedAtTimestamp = null;
            CancelBackgroundLockTimer();
            if (_authorization.State.IsUnlocked) StartCodeRefresh();
            UpdateSyncReception();
            return;
        }
        if (!_backgroundedAtTimestamp.HasValue)
        {
            UpdateSyncReception();
            RequestAutomaticBiometricUnlock();
            return;
        }

        var elapsed = _timeProvider.GetElapsedTime(_backgroundedAtTimestamp.Value);
        _backgroundedAtTimestamp = null;
        CancelBackgroundLockTimer();
        if (elapsed >= BackgroundLockGracePeriod)
        {
            LockCore();
            RequestAutomaticBiometricUnlock();
            return;
        }

        if (_authorization.State.IsUnlocked)
            StartCodeRefresh();
        UpdateSyncReception();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Sync is not null)
        {
            Sync.SetReceptionEnabled(false);
            Sync.Stop();
            Sync.AccountsChanged -= OnSyncAccountsChanged;
            Sync.RecoveryRequested -= OnSyncRecoveryRequested;
            Sync.OpenIncomingReviewAsync = null;
        }
        MigrationImport.PropertyChanged -= MigrationImportPropertyChanged;
        StorageLocations?.Dispose();
        if (SessionLog is not null) SessionLog.IsExpanded = false;
        _brandIconResolver.CatalogChanged -= BrandCatalogChanged;
        if (_automaticBackup is not null)
            _automaticBackup.StatusChanged -= AutomaticBackupStatusChanged;
        _sensitiveOperationLifetime?.Cancel();
        CancelBrandIconSearch();
        EndImportProgress();
        CancelNotificationLifetime();
        ClearCopyConfirmation();
        CancelBackgroundLockTimer();
        CancelCodeRefresh();
        ClearQrImage();
        ClearEditor();
        ClearGroupEditor();
        ClearPasswordInputs();
        Accounts.Clear();
        Groups.Clear();
        VisibleGroups = [];
        _authorization.Lock();
        CancelQrImportReview();
        ShowImportResult(null);
        CompleteImportConfirmation(false);
        CompleteBackupConflictResolution(null);
    }

    private async void OnSyncAccountsChanged(object? sender, EventArgs args)
    {
        if (!_disposed && _authorization.State.IsUnlocked) await LoadAccountsAsync();
    }

    private async Task<bool> OpenIncomingSyncReviewAsync()
    {
        if (_disposed || !_syncForeground || !_authorization.State.IsUnlocked || IsBusy)
            return false;
        if (IsSyncSettingsVisible) return true;
        if (!IsAccountListVisible && !IsSettingsCategoryListVisible) return false;
        if (!IsSettingsVisible) await ShowSettingsAsync();
        if (!_syncForeground || !_authorization.State.IsUnlocked || !IsSettingsCategoryListVisible) return false;
        await ShowSettingsCategoryAsync(MobileSettingsCategory.Sync);
        return IsSyncSettingsVisible;
    }

    private void UpdateSyncReception() =>
        Sync?.SetReceptionEnabled(!_disposed && _syncForeground && IsAccountsVisible && _authorization.State.IsUnlocked);

    private async Task LoadAccountsAsync(Guid? selectedId = null)
    {
        if (_accountListSnapshots is not null)
        {
            await LoadAccountSnapshotsAsync(selectedId);
            return;
        }

        var loaded = await _accountManager.GetAllOtpEntriesSortedAsync();
        if (loaded.IsFailed)
        {
            SetError(MobileStringKeys.LoadingAccountsFailed);
            return;
        }

        await PrepareAccountBrandIconsAsync(loaded.Value.Select(account => account.Issuer).ToArray());

        var existingAccounts = _allAccounts.ToDictionary(account => account.Id);
        var refreshedAccounts = new List<MobileAccountItem>(loaded.Value.Count);
        foreach (var account in loaded.Value)
        {
            AccountGroupPolicy.TryNormalizeStoredGroups(account.Groups, out var groups);
            var accountName = account.AccountName ?? string.Empty;
            MobileAccountItem item;
            if (existingAccounts.TryGetValue(account.ID, out var existing)
                && string.Equals(existing.Issuer, account.Issuer, StringComparison.Ordinal)
                && string.Equals(existing.AccountName, accountName, StringComparison.Ordinal)
                && existing.ConfiguredPeriodSeconds == account.PeriodSeconds)
            {
                item = existing;
                item.UpdateCustomPeriodLabel(FormatCustomPeriod(account.PeriodSeconds));
                item.UpdateFavorite(account.IsFavorite);
                item.UpdateFavoriteLocalization(AddToFavoritesText, RemoveFromFavoritesText);
                item.UpdateGroups(groups);
            }
            else
            {
                item = new MobileAccountItem(
                    account.ID,
                    account.Issuer,
                    accountName,
                    account.PeriodSeconds,
                    FormatCustomPeriod(account.PeriodSeconds),
                    _brandIconResolver.ResolveAccountMetadata(
                        account.ID,
                        account.Issuer,
                        account.AccountName),
                    account.IsFavorite,
                    AddToFavoritesText,
                    RemoveFromFavoritesText,
                    groups: groups);
            }

            item.UpdateLogoVisibility(ShowIssuerLogo);
            item.UpdateNextTokenPreference(ShowNextToken);
            refreshedAccounts.Add(item);
        }
        _allAccounts.Clear();
        _allAccounts.AddRange(refreshedAccounts);

        if (_showFavoritesOnly && !HasEffectiveAccountSearch
            && selectedId.HasValue
            && _allAccounts.FirstOrDefault(account => account.Id == selectedId.Value)?.IsFavorite != true)
        {
            _showFavoritesOnly = false;
        }
        RefreshFavoriteState();
        RefreshGroups();
        _hasLoadedAccounts = true;
        OnPropertyChanged(nameof(IsInitialAccountLoadComplete));
        ApplyAccountFilter(selectedId);
        StartCodeRefresh();
    }

    private async Task LoadAccountSnapshotsAsync(Guid? selectedId)
    {
        var loaded = await _accountListSnapshots!.LoadAsync();
        if (loaded.IsFailed)
        {
            SetError(MobileStringKeys.LoadingAccountsFailed);
            return;
        }

        await PrepareAccountBrandIconsAsync(loaded.Value.Accounts.Select(account => account.Issuer).ToArray());

        var existingAccounts = _allAccounts.ToDictionary(account => account.Id);
        var refreshedAccounts = new List<MobileAccountItem>(loaded.Value.Accounts.Count);
        foreach (var snapshot in loaded.Value.Accounts)
        {
            AccountGroupPolicy.TryNormalizeStoredGroups(snapshot.Groups, out var groups);
            MobileAccountItem item;
            if (existingAccounts.TryGetValue(snapshot.Id, out var existing)
                && string.Equals(existing.Issuer, snapshot.Issuer, StringComparison.Ordinal)
                && string.Equals(existing.AccountName, snapshot.AccountName, StringComparison.Ordinal)
                && existing.ConfiguredPeriodSeconds == snapshot.PeriodSeconds)
            {
                item = existing;
                item.UpdateCustomPeriodLabel(FormatCustomPeriod(snapshot.PeriodSeconds));
                item.UpdateFavorite(snapshot.IsFavorite);
                item.UpdateFavoriteLocalization(AddToFavoritesText, RemoveFromFavoritesText);
                item.UpdateGroups(groups);
            }
            else
            {
                item = new MobileAccountItem(
                    snapshot.Id,
                    snapshot.Issuer,
                    snapshot.AccountName,
                    snapshot.PeriodSeconds,
                    FormatCustomPeriod(snapshot.PeriodSeconds),
                    _brandIconResolver.ResolveAccountMetadata(
                        snapshot.Id,
                        snapshot.Issuer,
                        snapshot.AccountName),
                    snapshot.IsFavorite,
                    AddToFavoritesText,
                    RemoveFromFavoritesText,
                    groups: groups);
            }

            item.UpdateLogoVisibility(ShowIssuerLogo);
            item.UpdateNextTokenPreference(ShowNextToken);
            if (snapshot.Totp is { } generated)
            {
                item.UpdateCode(
                    generated.Code,
                    Math.Max(1, generated.RemainingSeconds),
                    generated.PeriodSeconds,
                    generated.NextCode,
                    notifyBindings: ShouldNotifyCodeBindings(item));
            }
            else
            {
                item.ClearCode(notifyBindings: ShouldNotifyCodeBindings(item));
            }
            refreshedAccounts.Add(item);
        }

        _allAccounts.Clear();
        _allAccounts.AddRange(refreshedAccounts);

        if (_showFavoritesOnly && !HasEffectiveAccountSearch
            && selectedId.HasValue
            && _allAccounts.FirstOrDefault(account => account.Id == selectedId.Value)?.IsFavorite != true)
        {
            _showFavoritesOnly = false;
        }
        RefreshFavoriteState();
        RefreshGroups();
        _hasLoadedAccounts = true;
        OnPropertyChanged(nameof(IsInitialAccountLoadComplete));
        ApplyAccountFilter(selectedId);
        StartCodeRefresh(refreshImmediately: false);

        if (loaded.Value.FailedAccountIds.Count > 0)
            SetError(MobileStringKeys.CodeUnavailable);
    }

    private void ApplySavedAccount(Account account)
    {
        AccountGroupPolicy.TryNormalizeStoredGroups(account.Groups, out var groups);
        var accountName = account.AccountName ?? string.Empty;
        var item = _allAccounts.FirstOrDefault(value => value.Id == account.ID);
        var previousIssuer = item?.Issuer;
        if (item is null)
        {
            item = new MobileAccountItem(
                account.ID,
                account.Issuer,
                accountName,
                account.PeriodSeconds,
                FormatCustomPeriod(account.PeriodSeconds),
                _brandIconResolver.ResolveAccount(
                    account.ID,
                    account.Issuer,
                    account.AccountName),
                account.IsFavorite,
                AddToFavoritesText,
                RemoveFromFavoritesText,
                groups: groups);
            item.UpdateLogoVisibility(ShowIssuerLogo);
            item.UpdateNextTokenPreference(ShowNextToken);
            _allAccounts.Add(item);
        }
        else
        {
            item.UpdateAccountDetails(
                account.Issuer,
                accountName,
                account.PeriodSeconds,
                FormatCustomPeriod(account.PeriodSeconds),
                _brandIconResolver.ResolveAccount(
                    account.ID,
                    account.Issuer,
                    account.AccountName));
            item.UpdateFavorite(account.IsFavorite);
            item.UpdateGroups(groups);
        }

        if (previousIssuer is null
            || !string.Equals(previousIssuer, account.Issuer, StringComparison.OrdinalIgnoreCase))
        {
            RepositionAccountByIssuer(item);
        }
        if (_showFavoritesOnly && !HasEffectiveAccountSearch && !account.IsFavorite)
            _showFavoritesOnly = false;
        RefreshFavoriteState();
        ApplyAccountFilter(account.ID);
    }

    private void ApplyDeletedAccount(Guid accountId)
    {
        var item = _allAccounts.FirstOrDefault(account => account.Id == accountId);
        if (item is not null)
        {
            _allAccounts.Remove(item);
            var visibleIndex = _accounts.IndexOf(item);
            if (visibleIndex >= 0)
                _accounts.RemoveAt(visibleIndex);
        }
        _realizedAccountIds.Remove(accountId);
        RefreshFavoriteState();
        RefreshGroups();
        ApplyAccountFilter();
    }

    private void RepositionAccountByIssuer(MobileAccountItem item)
    {
        _allAccounts.Remove(item);
        var insertionIndex = _allAccounts.FindLastIndex(candidate =>
            string.Compare(
                candidate.Issuer,
                item.Issuer,
                StringComparison.OrdinalIgnoreCase) <= 0) + 1;
        _allAccounts.Insert(insertionIndex, item);
    }

    private void ApplyAccountFilter(
        Guid? preferredSelection = null,
        bool notifyCommands = true)
    {
        var selectedId = preferredSelection ?? SelectedAccount?.Id;
        var queryMatches = RankedTextFilter.ApplyTermsByFieldPriority(
            _allAccounts,
            SearchText,
            static account => 2 + account.Groups.Count,
            static (account, index) => index switch
            {
                0 => account.Issuer,
                1 => account.AccountName,
                _ => account.Groups[index - 2].Name
            },
            prioritizedFieldCount: 2);
        var matches = ApplySearchScope(queryMatches);
        UpdateSearchTiles(queryMatches);

        var visibleSequenceChanged = _accounts.Count != matches.Count;
        for (var index = 0; !visibleSequenceChanged && index < matches.Count; index++)
            visibleSequenceChanged = !ReferenceEquals(_accounts[index], matches[index]);
        if (visibleSequenceChanged)
        {
            _realizedAccountIds.Clear();
            _accounts.ReplaceAll(matches);
        }

        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(IsNativeAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(HasNoAccounts));
        OnPropertyChanged(nameof(HasNoSearchResults));
        OnPropertyChanged(nameof(NoSearchResultsText));
        OnPropertyChanged(nameof(ShowSearchAllAccounts));
        _searchAllAccountsCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SearchResultSummary));
        var previousSelection = SelectedAccount;
        SelectedAccount = selectedId.HasValue
            ? Accounts.FirstOrDefault(account => account.Id == selectedId.Value)
                ?? Accounts.FirstOrDefault()
            : Accounts.FirstOrDefault();
        if (notifyCommands && ReferenceEquals(previousSelection, SelectedAccount))
            NotifyCommands();
    }

    private Task SelectGroupAsync(Guid groupId)
    {
        _selectedGroupId = _selectedGroupId == groupId ? null : groupId;
        _showFavoritesOnly = false;
        RefreshGroups();
        OnPropertyChanged(nameof(IsFavoritesFilterSelected));
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
        ApplyAccountFilter();
        return Task.CompletedTask;
    }

    public async Task ImportCustomIconAsync()
    {
        if (!IsEditorVisible
            || IsBusy
            || _brandIconPackService is null)
        {
            return;
        }

        IsBusy = true;
        using var operation = BeginSensitiveOperation();
        try
        {
            using var document = await _documents.OpenCustomIconAsync(operation.Token);
            if (document is null) return;
            if (!_editingAccountId.HasValue)
            {
                var pending = await ReadPendingCustomIconAsync(
                    document.Stream,
                    operation.Token);
                if (pending.TooLarge)
                {
                    SetError(MobileStringKeys.CustomIconImportTooLarge);
                    return;
                }
                if (pending.Data is not { Length: > 0 })
                {
                    SetError(MobileStringKeys.CustomIconImportEmpty);
                    return;
                }

                _pendingCustomIconBytes = pending.Data;
                _pendingCustomIconFileName = document.Name;
                RefreshBrandIconOptions(PendingCustomIconId);
                return;
            }

            var imported = await _brandIconPackService.ImportCustomIconAsync(
                _editingAccountId.Value,
                document.Stream,
                document.Name,
                operation.Token);
            if (imported.IsFailed)
            {
                SetError(CustomIconFailureKey(imported.Errors));
                return;
            }

            RefreshBrandIconOptions(imported.Value.Id, imported.Value);
            SetSuccess(MobileStringKeys.CustomIconImported);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.CustomIconImportFailed);
        }
        finally
        {
            RestoreBrandIconSelectionAfterCustomPicker();
            EndSensitiveOperation(operation);
            IsBusy = false;
        }
    }

    private static string CustomIconFailureKey(IReadOnlyCollection<FluentResults.IError> errors)
    {
        var reason = errors.OfType<CustomIconImportError>().FirstOrDefault()?.Reason;
        return reason switch
        {
            CustomIconImportFailureReason.Empty => MobileStringKeys.CustomIconImportEmpty,
            CustomIconImportFailureReason.TooLarge => MobileStringKeys.CustomIconImportTooLarge,
            CustomIconImportFailureReason.MalformedXml => MobileStringKeys.CustomIconImportMalformed,
            CustomIconImportFailureReason.MissingVectorPath => MobileStringKeys.CustomIconImportMissingPath,
            CustomIconImportFailureReason.UnsafeContent => MobileStringKeys.CustomIconImportUnsafe,
            CustomIconImportFailureReason.InvalidPng => MobileStringKeys.CustomIconImportInvalidPng,
            CustomIconImportFailureReason.UnsupportedFormat => MobileStringKeys.CustomIconImportUnsupportedFormat,
            CustomIconImportFailureReason.Unreadable => MobileStringKeys.CustomIconImportUnreadable,
            _ => MobileStringKeys.CustomIconImportFailed
        };
    }

    private void RefreshGroups()
    {
        var groups = _allAccounts
            .SelectMany(account => account.Groups.Select(group => (Account: account, Group: group)))
            .GroupBy(membership => membership.Group.Id)
            .Select(group =>
            {
                var stored = group.First().Group;
                var normalized = new AccountGroup(
                    stored.Id,
                    stored.Name,
                    AccountGroupPolicy.NormalizeColor(stored.Color));
                return new MobileAccountGroupItem(
                    normalized,
                    group.Count(),
                    normalized.Id == _selectedGroupId,
                    new MobileAsyncCommand(
                        () => SelectGroupAsync(normalized.Id),
                        () => IsAccountListVisible && !IsBusy),
                    new MobileAsyncCommand(
                        () => BeginEditGroupAsync(normalized.Id),
                        () => IsAccountListVisible && !IsBusy));
            })
            .OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        if (_selectedGroupId.HasValue && groups.All(group => group.Id != _selectedGroupId))
            _selectedGroupId = null;

        _groups.ReplaceAll(groups);
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(HasAccountNavigationCards));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
    }

    private bool TrySelectAccount(MobileAccountItem account)
    {
        if (!Accounts.Any(value => value.Id == account.Id)) return false;
        SelectedAccount = account;
        return true;
    }

    private async Task<bool> CopyCodeCoreAsync(string code)
    {
        try
        {
            var seconds = TOTP.Core.Validation.ClipboardLifetimePolicy.NormalizeSeconds(
                _settings.Current.ClearClipboardSeconds);
            var result = await _clipboard.CopyAndScheduleClearAsync(
                code,
                TimeSpan.FromSeconds(seconds));
            if (result.IsFailed)
            {
                SetError(MobileStringKeys.CodeCopyFailed);
                return false;
            }

            return true;
        }
        catch (Exception)
        {
            SetError(MobileStringKeys.CodeCopyFailed);
            return false;
        }
    }

    private void ResumeCodeRefreshIfStopped()
    {
        if (_codeLifetime is null && _backgroundedAtTimestamp is null
            && _authorization.State.IsUnlocked && IsAccountListVisible)
            StartCodeRefresh();
    }

    private void StartCodeRefresh(Guid? initialAccountId = null, bool refreshImmediately = true)
    {
        StopCodeRefresh();
        if (_disposed || _allAccounts.Count == 0 || !IsAccountListVisible) return;

        var refreshAccounts = _allAccounts.ToArray();
        if (refreshAccounts.Length == 0) return;
        var initialAccounts = !refreshImmediately
            ? []
            : initialAccountId.HasValue
                ? refreshAccounts.Where(account => account.Id == initialAccountId.Value).ToArray()
                : refreshAccounts;
        foreach (var account in initialAccounts)
            account.BeginCodeRefresh(ShouldNotifyCodeBindings(account));

        var lifetime = new CancellationTokenSource();
        _codeLifetime = lifetime;
#if DEBUG
        TraceCodeRefresh($"loop-start total={refreshAccounts.Length} initial={initialAccounts.Length}");
#endif
        _ = RunCodeRefreshAsync(initialAccounts, lifetime);
    }

    private async Task RunCodeRefreshAsync(
        MobileAccountItem[] initialAccounts,
        CancellationTokenSource lifetime)
    {
        try
        {
            if (initialAccounts.Length > 0)
                await RefreshAccountCodesAsync(initialAccounts, lifetime.Token);
            var expiringAccounts = new List<MobileAccountItem>(_allAccounts.Count);

            while (!lifetime.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), lifetime.Token);
                lifetime.Token.ThrowIfCancellationRequested();
                if (!IsAccountListVisible) return;
                var refreshAccounts = _allAccounts.ToArray();
                expiringAccounts.Clear();
                foreach (var account in refreshAccounts)
                {
                    if (account.RemainingSeconds <= 1)
                        expiringAccounts.Add(account);
                    else
                        account.Tick(notifyBindings: ShouldNotifyCodeBindings(account));
                }

                if (expiringAccounts.Count > 0)
                    await RefreshAccountCodesAsync(expiringAccounts, lifetime.Token);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            foreach (var account in Accounts)
                account.ClearCode(notifyBindings: ShouldNotifyCodeBindings(account));
            SetError(MobileStringKeys.CodeUnavailable);
        }
        finally
        {
            if (ReferenceEquals(_codeLifetime, lifetime)) _codeLifetime = null;
            lifetime.Dispose();
        }
    }

    private async Task RefreshSavedAccountCodeAsync(Guid accountId)
    {
        var account = _allAccounts.FirstOrDefault(item => item.Id == accountId);
        if (account is null) return;

        account.BeginCodeRefresh(ShouldNotifyCodeBindings(account));
        var cancellationToken = _codeLifetime?.Token ?? CancellationToken.None;
        await RefreshAccountCodesAsync([account], cancellationToken);
    }

    private async Task<bool> RefreshAccountCodesAsync(
        IReadOnlyList<MobileAccountItem> accounts,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || IsExternalImportReviewVisible || accounts.Count == 0) return false;
#if DEBUG
        TraceCodeRefresh($"generate count={accounts.Count} editor={IsEditorVisible}");
#endif

        FluentResults.Result<AccountTotpGenerationBatch> refreshed;
        try
        {
            refreshed = await _accountTotp.GenerateManyAsync(
                accounts.Select(account => account.Id).ToArray());
        }
        catch (Exception)
        {
            if (cancellationToken.IsCancellationRequested || IsExternalImportReviewVisible) return false;
            foreach (var account in accounts)
                account.ClearCode(notifyBindings: ShouldNotifyCodeBindings(account));
            SetError(MobileStringKeys.CodeUnavailable);
            return false;
        }

        if (cancellationToken.IsCancellationRequested) return false;
        if (refreshed.IsFailed)
        {
            foreach (var account in accounts)
                account.ClearCode(notifyBindings: ShouldNotifyCodeBindings(account));
            SetError(MobileStringKeys.CodeUnavailable);
            return false;
        }

        var refreshFailed = refreshed.Value.FailedAccountIds.Count > 0;
        foreach (var account in accounts)
        {
            if (!refreshed.Value.Codes.TryGetValue(account.Id, out var generated))
            {
                account.ClearCode(notifyBindings: !_isAccountListScrolling);
                refreshFailed = true;
                continue;
            }

            account.UpdateCode(
                generated.Code,
                Math.Max(1, generated.RemainingSeconds),
                generated.PeriodSeconds,
                generated.NextCode,
                notifyBindings: ShouldNotifyCodeBindings(account));
        }

        if (refreshFailed)
            SetError(MobileStringKeys.CodeUnavailable);
        return true;
    }

#if DEBUG
    private static void TraceCodeRefresh(string message) =>
        Console.WriteLine($"OTP-HARBOR-REFRESH {DateTimeOffset.UtcNow:O} {message}");
#endif

    private void LockCore()
    {
        if (_disposed || !IsAppLockEnabled) return;
        CloseAccountBrandIconPicker();
        CapturePostUnlockNavigation();
        _backgroundedAtTimestamp = null;
        CancelBackgroundLockTimer();
        _sensitiveOperationLifetime?.Cancel();
        CancelNotificationLifetime();
        ClearCopyConfirmation();
        _authorization.Lock();
        CancelCodeRefresh();
        ClearEditor();
        IsEditorVisible = false;
        ClearGroupEditor();
        IsGroupEditorVisible = false;
        IsDeleteConfirmationVisible = false;
        ShowImportResult(null);
        ClearPasswordInputs();
        SelectedAccount = null;
        Accounts.Clear();
        _allAccounts.Clear();
        _hasLoadedAccounts = false;
        OnPropertyChanged(nameof(IsInitialAccountLoadComplete));
        Groups.Clear();
        VisibleGroups = [];
        _showFavoritesOnly = false;
        _selectedGroupId = null;
        SearchText = string.Empty;
        RefreshFavoriteState();
        Sync?.Stop();
        _isSettingsVisible = false;
        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(HasNoAccounts));
        OnPropertyChanged(nameof(HasNoSearchResults));
        OnPropertyChanged(nameof(NoSearchResultsText));
        OnPropertyChanged(nameof(ShowSearchAllAccounts));
        IsBiometricEnrollmentVisible = false;
        ClearNotification();
        SetScreen(_authorization.State.IsConfigured
            ? MobileScreen.Unlock
            : MobileScreen.Setup);
    }

    private void CapturePostUnlockNavigation()
    {
        _resumeSelectedGroupId = _selectedGroupId;
        _resumeFavoritesFilter = _showFavoritesOnly;
        _resumeSettingsCategory = _settingsCategory;
        _resumeEntityId = null;
        _resumeTarget = IsSettingsVisible
            ? MobileResumeTarget.Settings
            : IsEditorVisible && _editingAccountId.HasValue
                ? MobileResumeTarget.AccountEditor
                : IsGroupEditorVisible && _editingGroupId.HasValue
                    ? MobileResumeTarget.GroupEditor
                    : MobileResumeTarget.Accounts;

        if (_resumeTarget == MobileResumeTarget.AccountEditor)
            _resumeEntityId = _editingAccountId;
        else if (_resumeTarget == MobileResumeTarget.GroupEditor)
            _resumeEntityId = _editingGroupId;
    }

    private async Task RestorePostUnlockNavigationAsync()
    {
        var target = _resumeTarget;
        var entityId = _resumeEntityId;
        var selectedGroupId = _resumeSelectedGroupId;
        var favoritesFilter = _resumeFavoritesFilter;
        var settingsCategory = _resumeSettingsCategory;
        ClearPostUnlockNavigation();

        _selectedGroupId = selectedGroupId.HasValue
            && Groups.Any(group => group.Id == selectedGroupId.Value)
                ? selectedGroupId
                : null;
        _showFavoritesOnly = favoritesFilter && HasFavoriteAccounts;
        if (_showFavoritesOnly) _selectedGroupId = null;
        RefreshGroups();
        ApplyAccountFilter();
        OnPropertyChanged(nameof(IsFavoritesFilterSelected));
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();

        switch (target)
        {
            case MobileResumeTarget.Settings:
                await ShowSettingsAsync();
                if (settingsCategory != MobileSettingsCategory.None)
                    await ShowSettingsCategoryAsync(settingsCategory);
                break;
            case MobileResumeTarget.AccountEditor when entityId.HasValue:
                SelectedAccount = Accounts.FirstOrDefault(account => account.Id == entityId.Value);
                await BeginEditAsync();
                break;
            case MobileResumeTarget.GroupEditor when entityId.HasValue:
                await BeginEditGroupAsync(entityId.Value);
                break;
        }
    }

    private void ClearPostUnlockNavigation()
    {
        _resumeTarget = MobileResumeTarget.None;
        _resumeSettingsCategory = MobileSettingsCategory.None;
        _resumeEntityId = null;
        _resumeSelectedGroupId = null;
        _resumeFavoritesFilter = false;
    }

    private void RequestAutomaticBiometricUnlock()
    {
        _automaticBiometricUnlockPending = true;
        TryStartAutomaticBiometricUnlock();
    }

    public bool IsWaitingForStartupSurface => !_startupSurfaceReady;

    public void DeferAutomaticBiometricUnlockUntilStartupSurfaceReady()
    {
        _startupSurfaceReady = false;
        OnPropertyChanged(nameof(IsWaitingForStartupSurface));
    }

    public void NotifyStartupSurfaceReady()
    {
        if (_startupSurfaceReady || _disposed) return;
        _startupSurfaceReady = true;
        TryStartAutomaticBiometricUnlock();
        OnPropertyChanged(nameof(IsWaitingForStartupSurface));
    }

    private void TryStartAutomaticBiometricUnlock()
    {
        if (!_automaticBiometricUnlockPending
            || !_startupSurfaceReady
            || !IsBiometricUnlockVisible
            || IsBusy
            || _disposed)
        {
            return;
        }

        _automaticBiometricUnlockPending = false;
        _ = BiometricUnlockAsync();
    }

    private void CancelCodeRefresh(bool resetRealizedAccounts = true)
    {
        StopCodeRefresh();
        foreach (var account in _allAccounts)
        {
            account.ClearCode(notifyBindings:
                IsAccountListVisible
                && (_realizedAccountIds.Contains(account.Id)
                    || Accounts.Count <= FullListCodeRefreshLimit));
        }
        if (resetRealizedAccounts) _realizedAccountIds.Clear();
    }

    private void StopCodeRefresh()
    {
        var lifetime = _codeLifetime;
        _codeLifetime = null;
        lifetime?.Cancel();
    }

    private bool ShouldNotifyCodeBindings(MobileAccountItem account) =>
        IsAccountListVisible
        && !_isAccountListScrolling
        && (Accounts.Count <= FullListCodeRefreshLimit && Accounts.Contains(account)
            || _realizedAccountIds.Contains(account.Id));

    private void PostBackgroundLockCheck()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || !_backgroundedAtTimestamp.HasValue) return;
            if (_timeProvider.GetElapsedTime(_backgroundedAtTimestamp.Value)
                >= BackgroundLockGracePeriod)
            {
                LockCore();
            }
        });
    }

    private void CancelBackgroundLockTimer()
    {
        _backgroundLockTimer?.Dispose();
        _backgroundLockTimer = null;
    }

    private void ClearEditor()
    {
        CloseAccountBrandIconPicker();
        _accountEditorBaseline = null;
        IsAccountEditorExitConfirmationVisible = false;
        _editingAccountId = null;
        OnPropertyChanged(nameof(IsEditingExistingAccount));
        SetEditorSecretAuthorized(false);
        NotifyEditorSecretAuthorizationChanged();
        EditorSecretAuthorizationPassword = string.Empty;
        IsEditorSecretPasswordPromptVisible = false;
        EditorIssuer = string.Empty;
        EditorAccountName = string.Empty;
        EditorSecret = string.Empty;
        EditorPeriodSeconds = TotpPeriodPolicy.DefaultSeconds;
        EditorAlgorithmIndex = 0;
        EditorDigits = TotpConfigurationPolicy.DefaultDigits;
        EditorIsFavorite = false;
        IsAdvancedOptionsExpanded = false;
        EditorBrandIconOptions = [];
        CompleteCustomIconPickerSelection();
        SelectedEditorBrandIconOption = null;
        _pendingCustomIconBytes = null;
        _pendingCustomIconFileName = null;
        EditorIssuerMessage = string.Empty;
        EditorSecretMessage = string.Empty;
        EditorPeriodMessage = string.Empty;
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(EditorSecretPlaceholder));
    }

    private void SetEditorSecretAuthorized(bool value)
    {
        if (_isEditorSecretAuthorized == value) return;
        _isEditorSecretAuthorized = value;
        if (!value) IsEditorSecretRevealed = false;
        NotifyEditorSecretAuthorizationChanged();
    }

    private void NotifyEditorSecretAuthorizationChanged()
    {
        OnPropertyChanged(nameof(RequiresEditorSecretAuthorization));
        OnPropertyChanged(nameof(IsEditorSecretRevealAuthorized));
        _authorizeEditorSecretCommand.NotifyCanExecuteChanged();
    }

    private void CaptureAccountEditorBaseline() =>
        _accountEditorBaseline = CaptureAccountEditorSnapshot();

    private AccountEditorSnapshot CaptureAccountEditorSnapshot() => new(
        EditorIssuer,
        EditorAccountName,
        EditorSecret,
        EditorPeriodSeconds,
        EditorAlgorithmIndex,
        EditorDigits,
        EditorIsFavorite,
        SelectedEditorBrandIconOption?.Id);

    private void RefreshBrandIconOptions(
        string? selectedBrandId,
        BrandDefinition? selectedDefinition = null)
    {
        var automatic = new MobileBrandIconOption(
            null,
            Get(MobileStringKeys.AutomaticBrandIcon));
        var chooseCustom = new MobileBrandIconOption(
            null,
            Get(MobileStringKeys.ChooseCustomIcon),
            IsCustomPickerAction: true);
        var pendingCustom = _pendingCustomIconBytes is { Length: > 0 }
            ? new MobileBrandIconOption(
                PendingCustomIconId,
                Get(MobileStringKeys.CustomAccountIcon),
                _pendingCustomIconFileName,
                IsPendingCustomIcon: true)
            : null;
        var available = _brandIconPackService?.AvailableBrands ?? [];
        var selectedCustom = selectedDefinition ?? (!string.IsNullOrWhiteSpace(selectedBrandId)
            && !string.Equals(selectedBrandId, PendingCustomIconId, StringComparison.Ordinal)
            ? _brandIconPackService?.Resolve(null, selectedBrandId)
            : null);
        EditorBrandIconOptions =
        [
            .. (available.Count > 0
                ? [automatic]
                : Array.Empty<MobileBrandIconOption>()),
            .. (_brandIconPackService is not null
                ? [chooseCustom]
                : Array.Empty<MobileBrandIconOption>()),
            .. (pendingCustom is not null
                ? [pendingCustom]
                : Array.Empty<MobileBrandIconOption>()),
            .. available.Select(brand => new MobileBrandIconOption(
                brand.Id,
                brand.DisplayName,
                brand.SourceFileName)),
            .. (selectedCustom is not null
                && available.All(brand => !string.Equals(
                    brand.Id,
                    selectedCustom.Id,
                    StringComparison.OrdinalIgnoreCase))
                    ? [new MobileBrandIconOption(
                        selectedCustom.Id,
                        Get(MobileStringKeys.CustomAccountIcon),
                        selectedCustom.SourceFileName
                            ?? selectedCustom.DisplayName + ".svg")]
                    : Array.Empty<MobileBrandIconOption>())
        ];
        SelectedEditorBrandIconOption = EditorBrandIconOptions.FirstOrDefault(option =>
            !option.IsCustomPickerAction
            && string.Equals(option.Id, selectedBrandId, StringComparison.OrdinalIgnoreCase))
            ?? EditorBrandIconOptions.FirstOrDefault(option => !option.IsCustomPickerAction);
    }

    private void ApplyAccountBrandIconFilter()
    {
        CancelBrandIconSearch();
        var options = EditorBrandIconOptions;
        var query = AccountBrandIconSearchText;
        if (options.Count < BackgroundBrandSearchThreshold || string.IsNullOrWhiteSpace(query))
        {
            FilteredEditorBrandIconOptions = FilterBrandIconOptions(options, query);
            return;
        }

        var lifetime = new CancellationTokenSource();
        _brandIconSearchLifetime = lifetime;
        _ = ApplyAccountBrandIconFilterAsync(options, query, lifetime);
    }

    private async Task ApplyAccountBrandIconFilterAsync(
        IReadOnlyList<MobileBrandIconOption> options,
        string query,
        CancellationTokenSource lifetime)
    {
        try
        {
            var filtered = await Task.Run(
                () => FilterBrandIconOptions(options, query, lifetime.Token),
                lifetime.Token).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!lifetime.IsCancellationRequested
                    && ReferenceEquals(Volatile.Read(ref _brandIconSearchLifetime), lifetime)
                    && string.Equals(AccountBrandIconSearchText, query, StringComparison.Ordinal))
                {
                    FilteredEditorBrandIconOptions = filtered;
                }
            });
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            Interlocked.CompareExchange(ref _brandIconSearchLifetime, null, lifetime);
            lifetime.Dispose();
        }
    }

    private static IReadOnlyList<MobileBrandIconOption> FilterBrandIconOptions(
        IReadOnlyList<MobileBrandIconOption> options,
        string query,
        CancellationToken cancellationToken = default) =>
        RankedTextFilter.Apply(
            options,
            query,
            static _ => 3,
            static (option, index) => index switch
            {
                0 => option.DisplayName,
                1 => option.Id,
                _ => option.FileName
            },
            cancellationToken);

    private void CancelBrandIconSearch()
    {
        var lifetime = Interlocked.Exchange(ref _brandIconSearchLifetime, null);
        lifetime?.Cancel();
    }

    private void CloseAccountBrandIconPicker()
    {
        IsAccountBrandIconPickerVisible = false;
        AccountBrandIconSearchText = string.Empty;
    }

    private void RestoreBrandIconSelectionAfterCustomPicker()
    {
        if (!_isCustomIconPickerSelectionPending) return;

        var previousSelection = _brandIconSelectionBeforeCustomPicker;
        _selectedEditorBrandIconOption = null;
        OnPropertyChanged(nameof(SelectedEditorBrandIconOption));
        _selectedEditorBrandIconOption = previousSelection;
        CompleteCustomIconPickerSelection();
        OnPropertyChanged(nameof(SelectedEditorBrandIconOption));
        NotifySelectedBrandIconProperties();
    }

    private void CompleteCustomIconPickerSelection()
    {
        _brandIconSelectionBeforeCustomPicker = null;
        _isCustomIconPickerSelectionPending = false;
    }

    private void NotifySelectedBrandIconProperties()
    {
        OnPropertyChanged(nameof(SelectedEditorBrandIconDisplayName));
        OnPropertyChanged(nameof(SelectedEditorBrandIconFileName));
        OnPropertyChanged(nameof(HasSelectedEditorBrandIconFileName));
        OnPropertyChanged(nameof(SelectedEditorCustomIconFileName));
        OnPropertyChanged(nameof(HasSelectedEditorCustomIconFileName));
    }

    private static async Task<(byte[]? Data, bool TooLarge)> ReadPendingCustomIconAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        await using var destination = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            if (destination.Length + read > MaximumPendingCustomIconBytes)
                return (null, true);
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return (destination.ToArray(), false);
    }

    private void ClearGroupEditor()
    {
        _editingGroupId = null;
        GroupEditorName = string.Empty;
        GroupEditorSearchText = string.Empty;
        GroupEditorMessage = string.Empty;
        GroupColorOptions = [];
        SelectedGroupColor = null;
        _allGroupEditorAccounts.Clear();
        if (_groupEditorAccounts.Count > 0) _groupEditorAccounts.Clear();
        IsDeleteGroupConfirmationVisible = false;
        OnPropertyChanged(nameof(GroupEditorTitle));
        OnPropertyChanged(nameof(IsCreatingGroup));
        OnPropertyChanged(nameof(IsEditingGroup));
    }

    private void PopulateGroupEditorAccounts(Guid? groupId)
    {
        _allGroupEditorAccounts.Clear();
        foreach (var account in _allAccounts)
        {
            _allGroupEditorAccounts.Add(new MobileGroupAccountSelection(
                account.Id,
                account.Issuer,
                account.AccountName,
                account.Brand,
                account.ShowIssuerLogo,
                groupId.HasValue && account.Groups.Any(group => group.Id == groupId)));
        }

        ApplyGroupEditorSearch();
    }

    private void ApplyGroupEditorSearch()
    {
        var matches = RankedTextFilter.ApplyTerms(
            _allGroupEditorAccounts,
            GroupEditorSearchText,
            static _ => 2,
            static (account, index) => index == 0 ? account.Issuer : account.AccountName);

        _groupEditorAccounts.ReplaceAll(matches);
    }

    private void RefreshGroupColorOptions(string? selectedColor)
    {
        GroupColorOptions =
        [
            new("#4C956C", Get(MobileStringKeys.GroupColorGreen)),
            new("#18A999", Get(MobileStringKeys.GroupColorTurquoise)),
            new("#4F6BED", Get(MobileStringKeys.GroupColorBlue)),
            new("#F59E0B", Get(MobileStringKeys.GroupColorOrange)),
            new("#E45757", Get(MobileStringKeys.GroupColorRed)),
            new("#B455C7", Get(MobileStringKeys.GroupColorPurple))
        ];
        SelectedGroupColor = GroupColorOptions.FirstOrDefault(option =>
            string.Equals(option.Hex, selectedColor, StringComparison.OrdinalIgnoreCase))
            ?? GroupColorOptions[0];
    }

    private void RefreshFavoriteState()
    {
        _favoriteCount = _allAccounts.Count(account => account.IsFavorite);
        if (_showFavoritesOnly && !HasFavoriteAccounts && !HasEffectiveAccountSearch)
            _showFavoritesOnly = false;
        OnPropertyChanged(nameof(FavoriteCount));
        OnPropertyChanged(nameof(HasFavoriteAccounts));
        OnPropertyChanged(nameof(FavoriteTileCount));
        OnPropertyChanged(nameof(ShowFavoritesTile));
        OnPropertyChanged(nameof(IsFavoritesFilterSelected));
        OnPropertyChanged(nameof(HasAccountNavigationCards));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _toggleFavoritesFilterCommand.NotifyCanExecuteChanged();
    }

    private void ClearPasswordInputs()
    {
        SetupPassword = string.Empty;
        SetupConfirmation = string.Empty;
        UnlockPassword = string.Empty;
        BiometricRecoveryPassword = string.Empty;
        AppLockRecoveryPassword = string.Empty;
        CloseMasterPasswordChangeEditor();
        BackupPassword = string.Empty;
        BackupPasswordConfirmation = string.Empty;
        ImportPassword = string.Empty;
    }

    private void ClearMasterPasswordChangeInputs()
    {
        CurrentMasterPassword = string.Empty;
        NewMasterPassword = string.Empty;
        NewMasterPasswordConfirmation = string.Empty;
    }

    private void ClearQrImage()
    {
        var image = _qrImage;
        _qrImage = null;
        image?.Dispose();
        OnPropertyChanged(nameof(QrImage));
        OnPropertyChanged(nameof(HasQrImage));
        _dismissQrCommand?.NotifyCanExecuteChanged();
    }

    private bool CanImportAccountFile() =>
        _authorization.State.IsConfigured && _authorization.State.IsUnlocked
        && !IsBusy
        && (IsSettingsVisible || CanEditAccounts());

    private bool CanEditAccounts() =>
        _authorization.State.IsConfigured && _authorization.State.IsUnlocked
        && IsAccountListVisible
        && !IsBusy
        && !_isFavoriteUpdateInProgress
        && !IsDeleteConfirmationVisible
        && !IsQrImportResolutionVisible
        && !IsImportResultVisible;

    private async Task<QrAccountImportResolution?> ResolveQrImportAsync(
        QrAccountImportPreview preview,
        CancellationToken cancellationToken)
    {
        var accountPreview = QrImportReviewAdapter.ToAccountPreview(preview);
        var summary = new AccountImportReadSummary(preview.TotalCount) { Format = AccountImportFormat.QrCode };
        var sourceName = MigrationImport.GetFormatName(AccountImportFormat.QrCode);
        return QrImportReviewAdapter.ToQrResolution(
            await ResolveExternalImportAsync(accountPreview, summary, sourceName, cancellationToken));
    }

    private void CancelQrImportReview()
    {
        MigrationImport.CancelPendingFile();
        ExternalImportReview?.Cancel();
    }

    private void OnQrImportConflictSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(QrImportConflictItem.IsSkipSelected)
            or nameof(QrImportConflictItem.IsReplaceSelected)
            or nameof(QrImportConflictItem.IsKeepBothSelected))
        {
            NotifyQrImportSelectionChanged();
        }
    }

    private void NotifyQrImportSelectionChanged()
    {
        OnPropertyChanged(nameof(HasQrImportConflicts));
        OnPropertyChanged(nameof(IsAllQrConflictsSkipped));
        OnPropertyChanged(nameof(IsAllQrConflictsReplaced));
        OnPropertyChanged(nameof(IsAllQrConflictsKeptBoth));
        _skipAllQrConflictsCommand.NotifyCanExecuteChanged();
        _replaceAllQrConflictsCommand.NotifyCanExecuteChanged();
        _keepBothAllQrConflictsCommand.NotifyCanExecuteChanged();
    }

    private void ClearQrImportConflicts()
    {
        foreach (var conflict in QrImportConflicts)
            conflict.PropertyChanged -= OnQrImportConflictSelectionChanged;
        QrImportConflicts.Clear();
        NotifyQrImportSelectionChanged();
    }

    private TaskCompletionSource<Result<List<Account>>>? _importBackupPasswordCompletion;
    private AccountImportPasswordRequest? _pendingImportBackupPassword;
    private CancellationToken _importBackupPasswordToken;
    private TaskCompletionSource? _importBackupUnlockAttempt;
    private bool _isInitialRestorePasswordPrompt;
    private string _importBackupPasswordError = string.Empty;
    public ICommand UnlockImportBackupCommand { get; }
    public ICommand CancelImportBackupUnlockCommand { get; }
    public bool IsImportBackupPasswordVisible => _importBackupPasswordCompletion is not null;
    public string ImportBackupPasswordTitle => Get(FileImportStringKeys.BackupPasswordTitle);
    public string ImportBackupPasswordHelp => Get((_isInitialRestorePasswordPrompt, _pendingImportBackupPassword?.UsesMasterPassword) switch
    {
        (true, true) => MobileStringKeys.InitialRestoreMasterPasswordHelp,
        (true, _) => MobileStringKeys.InitialRestoreExportPasswordHelp,
        (_, true) => FileImportStringKeys.SnapshotPasswordHelp,
        _ => FileImportStringKeys.BackupPasswordHelp
    });
    public string ImportBackupPasswordLabel => _pendingImportBackupPassword?.UsesMasterPassword == true
        ? MasterPasswordText : BackupPasswordText;
    public string ImportBackupUnlockText => Get(_isInitialRestorePasswordPrompt ? MobileStringKeys.ImportBackup : MobileStringKeys.Unlock);
    public string ImportBackupPasswordError => _importBackupPasswordError.Length == 0 ? string.Empty : Get(_importBackupPasswordError);

    private void NotifyImportBackupPassword()
    {
        OnPropertyChanged(nameof(IsImportBackupPasswordVisible));
        OnPropertyChanged(nameof(IsNativeAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(CanHandleSystemBack));
        OnPropertyChanged(nameof(ImportBackupPasswordHelp));
        OnPropertyChanged(nameof(ImportBackupPasswordLabel));
        OnPropertyChanged(nameof(ImportBackupPasswordTitle));
        OnPropertyChanged(nameof(ImportBackupUnlockText));
        OnPropertyChanged(nameof(ImportBackupPasswordError));
        ((MobileAsyncCommand)UnlockImportBackupCommand).NotifyCanExecuteChanged();
        ((MobileAsyncCommand)CancelImportBackupUnlockCommand).NotifyCanExecuteChanged();
    }

    private async Task<Result<List<Account>>> ShowImportBackupPasswordAsync(
        AccountImportPasswordRequest request, CancellationToken token, bool isInitialRestore)
    {
        EndImportProgress();
        var completion = new TaskCompletionSource<Result<List<Account>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingImportBackupPassword = request;
        _importBackupPasswordToken = token;
        _isInitialRestorePasswordPrompt = isInitialRestore;
        _importBackupPasswordCompletion = completion;
        _importBackupPasswordError = string.Empty;
        ImportPassword = string.Empty;
        NotifyImportBackupPassword();
        using var cancellation = token.Register(() => completion.TrySetCanceled(token));
        try { return await completion.Task; }
        finally
        {
            // The import reader owns the encrypted bytes until the last password attempt finishes.
            if (_importBackupUnlockAttempt is { } attempt) await attempt.Task;
            _importBackupPasswordCompletion = null;
            _pendingImportBackupPassword = null;
            _importBackupPasswordToken = default;
            _isInitialRestorePasswordPrompt = false;
            _importBackupPasswordError = string.Empty;
            ImportPassword = string.Empty;
            NotifyImportBackupPassword();
        }
    }

    public async Task UnlockImportBackupAsync()
    {
        if (_pendingImportBackupPassword is not { } request
            || _importBackupPasswordCompletion is not { Task.IsCompleted: false } completion
            || _importBackupUnlockAttempt is not null) return;
        var token = _importBackupPasswordToken;
        var password = ImportPassword;
        ImportPassword = string.Empty;
        if (string.IsNullOrWhiteSpace(password))
        {
            _importBackupPasswordError = request.UsesMasterPassword
                ? MobileStringKeys.PasswordRequired : MobileStringKeys.BackupPasswordRequired;
            NotifyImportBackupPassword();
            return;
        }
        var attempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _importBackupUnlockAttempt = attempt;
        NotifyImportBackupPassword();
        try
        {
            var result = await request.TryReadAsync(password, token);
            if (completion.Task.IsCompleted) return;
            if (result.IsSuccess) completion.TrySetResult(result);
            else _importBackupPasswordError = FileImportStringKeys.BackupUnlockFailed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { _importBackupPasswordError = FileImportStringKeys.BackupUnlockFailed; }
        finally
        {
            password = string.Empty;
            _importBackupUnlockAttempt = null;
            attempt.TrySetResult();
            NotifyImportBackupPassword();
        }
    }

    private async Task<AccountImportResolution?> ResolveExternalImportAsync(AccountImportPreview preview,
        AccountImportReadSummary summary, string fileName, CancellationToken cancellationToken, Action? onlyDuplicates = null)
    {
        EndImportProgress();
        if (ImportReviewPolicy.IsOnlyExactDuplicates(preview, summary))
        {
            await ShowImportConfirmationAsync(Get(ReviewStringKeys.OnlyDuplicates), cancellationToken, acknowledgementOnly: true);
            onlyDuplicates?.Invoke();
            return null;
        }
        var confirmation = ImportReviewPolicy.FileConfirmationText(_strings.Get, preview, summary);
        if (confirmation is not null)
        {
            var confirmed = await ShowImportConfirmationAsync(confirmation, cancellationToken);
            return confirmed ? new AccountImportResolution([]) : null;
        }
        while (await MigrationImport.WaitForFileReviewAsync(summary, fileName, cancellationToken))
        {
            var review = new ImportReviewViewModel(preview, summary, MigrationImport.GetFormatName(summary.Format), fileName, _strings.Get,
                allowKeepBoth: summary.Format != AccountImportFormat.EncryptedOtpHarborBackup);
            var resolution = await ShowExternalImportReviewAsync(review, cancellationToken);
            if (resolution is null && review.BackRequested) continue;
            return resolution;
        }
        return null;
    }

    private Task<AccountImportResolution?> ReviewExternalImportAsync(AccountImportPreview preview,
        AccountImportReadSummary? summary, string fileName, CancellationToken cancellationToken)
    {
        var review = new ImportReviewViewModel(preview, summary, MigrationImport.GetFormatName(summary?.Format ?? AccountImportFormat.Unknown), fileName, _strings.Get);
        return ShowExternalImportReviewAsync(review, cancellationToken);
    }

    private async Task<AccountImportResolution?> ShowExternalImportReviewAsync(ImportReviewViewModel review,
        CancellationToken cancellationToken)
    {
        EndImportProgress();
        var completion = new TaskCompletionSource<AccountImportResolution?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Close(AccountImportResolution? result) => completion.TrySetResult(result);
        review.CloseRequested += Close;
        ExternalImportReview = review;
        using var cancellation = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        try { return await completion.Task; }
        finally
        {
            review.CloseRequested -= Close;
            if (ReferenceEquals(ExternalImportReview, review)) ExternalImportReview = null;
        }
    }

    private Task<bool> ConfirmImportAsync(
        AccountImportPreview preview,
        CancellationToken cancellationToken,
        AccountImportReadSummary? summary = null)
        => ShowImportConfirmationAsync(
            preview.Entries.Count > 0 || summary is not null
                ? TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Format(_strings.Get, preview, summary)
                : string.Format(
                Get(MobileStringKeys.ImportConfirmation),
                preview.TotalCount,
                preview.ConflictCount),
            cancellationToken);

    private async Task<AccountImportResolution?> ResolveBackupImportAsync(
        AccountImportPreview preview,
        CancellationToken cancellationToken,
        AccountImportReadSummary? summary = null)
    {
        if (preview.ChangedConflicts.Count == 0)
        {
            if (preview.NewCount == 0 && preview.UnchangedCount == preview.TotalCount)
            {
                var message = Get(MobileStringKeys.NoImportIdentical);
                if (summary is { NonOtpCount: > 0 })
                    message += Environment.NewLine + TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Format(_strings.Get, preview, summary);
                await ShowImportConfirmationAsync(
                    message,
                    cancellationToken,
                    acknowledgementOnly: true);
                return new AccountImportResolution([]);
            }

            var confirmed = await ConfirmImportAsync(preview, cancellationToken, summary);
            return confirmed ? new AccountImportResolution([]) : null;
        }

        var completion = new TaskCompletionSource<AccountImportResolution?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _backupConflictResolutionCompletion = completion;
        ClearBackupImportConflicts();
        foreach (var conflict in preview.ChangedConflicts)
        {
            var item = new BackupImportConflictItem(
                conflict,
                CurrentAccountFormat,
                BackupAccountFormat,
                ChangedFieldsFormat,
                IssuerFieldText,
                AccountNameFieldText,
                SecretFieldText,
                PeriodFieldText,
                FavoriteFieldText,
                GroupMembershipFieldText,
                KeepAccountAutomationFormat,
                RestoreAccountAutomationFormat,
                TotpAlgorithmText,
                TotpDigitsText);
            item.PropertyChanged += OnBackupConflictSelectionChanged;
            BackupImportConflicts.Add(item);
        }
        OnPropertyChanged(nameof(IsAllBackupConflictsSkipped));
        OnPropertyChanged(nameof(IsAllBackupConflictsReplaced));
        _confirmBackupConflictResolutionCommand.NotifyCanExecuteChanged();
        BackupConflictResolutionText = string.Format(
            Get(MobileStringKeys.BackupConflictResolution),
            preview.TotalCount,
            preview.NewCount,
            preview.UnchangedCount,
            preview.ChangedConflictCount);
        if (preview.Entries.Count > 0 || summary is not null)
            BackupConflictResolutionText += Environment.NewLine
                + TOTP.Avalonia.Shared.Import.ImportReviewFormatter.Format(_strings.Get, preview, summary);
        IsBackupConflictResolutionVisible = true;

        using var cancellation = cancellationToken.Register(() =>
            completion.TrySetCanceled(cancellationToken));
        try
        {
            return await completion.Task;
        }
        finally
        {
            if (ReferenceEquals(_backupConflictResolutionCompletion, completion))
            {
                _backupConflictResolutionCompletion = null;
                ClearBackupImportConflicts();
                BackupConflictResolutionText = string.Empty;
                IsBackupConflictResolutionVisible = false;
            }
        }
    }

    private void BrandCatalogChanged(object? sender, EventArgs args)
    {
        OnPropertyChanged(nameof(HasImportedBrandIcons));
        OnPropertyChanged(nameof(BrandIconPackStatusText));
        if (_brandIconPackService is not null
            && _showIssuerLogo != _brandIconPackService.ShowIssuerLogo)
        {
            _showIssuerLogo = _brandIconPackService.ShowIssuerLogo;
            OnPropertyChanged(nameof(ShowIssuerLogo));
        }
        _resetBrandIconsCommand.NotifyCanExecuteChanged();
        if (IsEditorVisible)
        {
            RefreshBrandIconOptions(_editingAccountId.HasValue
                ? _brandIconPackService?.GetAccountBrandId(_editingAccountId.Value)
                : SelectedEditorBrandIconOption?.Id);
        }
        foreach (var account in _allAccounts)
            account.UpdateBrand(_brandIconResolver.ResolveAccountMetadata(
                account.Id,
                account.Issuer,
                account.AccountName));
        _accountBrandCatalogRevision++;
        OnPropertyChanged(nameof(AccountBrandCatalogRevision));
    }

    private void AutomaticBackupStatusChanged(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess())
            NotifyAutomaticBackupChanged();
        else
            Dispatcher.UIThread.Post(NotifyAutomaticBackupChanged);
    }

    private void NotifyAutomaticBackupChanged()
    {
        OnPropertyChanged(nameof(IsAutomaticBackupConfigured));
        OnPropertyChanged(nameof(AutomaticBackupStatusText));
        OnPropertyChanged(nameof(AutomaticBackupDestinationText));
        OnPropertyChanged(nameof(AutomaticBackupLastSuccessText));
        OnPropertyChanged(nameof(HasAutomaticBackupFailure));
        OnPropertyChanged(nameof(AutomaticBackupDestinationAccessText));
        OnPropertyChanged(nameof(AutomaticBackupLastFailureText));
        OnPropertyChanged(nameof(AutomaticBackupActionText));
        _configureAutomaticBackupCommand.NotifyCanExecuteChanged();
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
    }

    private static string AutomaticBackupFailureTextKey(AutomaticBackupFailureKind failure) => failure switch
    {
        AutomaticBackupFailureKind.DestinationUnavailable => MobileStringKeys.AutomaticBackupFailureDestinationUnavailable,
        AutomaticBackupFailureKind.VaultUnavailable => MobileStringKeys.AutomaticBackupFailureVaultUnavailable,
        AutomaticBackupFailureKind.WriteFailed => MobileStringKeys.AutomaticBackupFailureWriteFailed,
        AutomaticBackupFailureKind.ConfigurationFailed => MobileStringKeys.AutomaticBackupFailureConfigurationFailed,
        AutomaticBackupFailureKind.RecoveryPointMissing => MobileStringKeys.AutomaticBackupFailureRecoveryPointMissing,
        _ => MobileStringKeys.AutomaticBackupFailureUnexpected
    };

    private void UpdateLogoVisibility()
    {
        foreach (var account in _allAccounts)
            account.UpdateLogoVisibility(ShowIssuerLogo);
        OnPropertyChanged(nameof(ShowIssuerLogo));
    }

    private async Task SaveShowIssuerLogoAsync(bool requested, bool previous, long revision)
    {
        try
        {
            if (_brandIconPackService is null
                || (await _brandIconPackService.SetShowIssuerLogoAsync(requested)).IsFailed)
            {
                RestoreShowIssuerLogoAfterSaveFailure(previous, revision);
                SetError(MobileStringKeys.SettingsSaveFailed);
            }
        }
        catch (Exception)
        {
            RestoreShowIssuerLogoAfterSaveFailure(previous, revision);
            SetError(MobileStringKeys.SettingsSaveFailed);
        }
    }

    private void RestoreShowIssuerLogoAfterSaveFailure(bool previous, long revision)
    {
        if (_showIssuerLogoRevision != revision) return;
        _showIssuerLogo = previous;
        UpdateLogoVisibility();
    }

    private void CompleteBackupConflictResolution(AccountImportResolution? resolution) =>
        _backupConflictResolutionCompletion?.TrySetResult(resolution);

    private void OnBackupConflictSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(BackupImportConflictItem.IsSkipSelected)
            or nameof(BackupImportConflictItem.IsReplaceSelected)))
        {
            return;
        }

        OnPropertyChanged(nameof(IsAllBackupConflictsSkipped));
        OnPropertyChanged(nameof(IsAllBackupConflictsReplaced));
        _confirmBackupConflictResolutionCommand.NotifyCanExecuteChanged();
    }

    private void ClearBackupImportConflicts()
    {
        foreach (var conflict in BackupImportConflicts)
            conflict.PropertyChanged -= OnBackupConflictSelectionChanged;
        BackupImportConflicts.Clear();
        OnPropertyChanged(nameof(IsAllBackupConflictsSkipped));
        OnPropertyChanged(nameof(IsAllBackupConflictsReplaced));
        _confirmBackupConflictResolutionCommand.NotifyCanExecuteChanged();
    }

    private async Task<bool> ShowImportConfirmationAsync(
        string message,
        CancellationToken cancellationToken,
        bool acknowledgementOnly = false,
        string? titleKey = null)
    {
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _importConfirmationCompletion = completion;
        _isImportConfirmationAcknowledgementOnly = acknowledgementOnly;
        _importConfirmationTitleKey = titleKey;
        OnPropertyChanged(nameof(IsImportConfirmationAcknowledgementOnly));
        OnPropertyChanged(nameof(IsImportConfirmationCancelVisible));
        OnPropertyChanged(nameof(ImportConfirmationTitle));
        OnPropertyChanged(nameof(ConfirmImportText));
        ImportConfirmationText = message;
        IsImportConfirmationVisible = true;

        using var cancellation = cancellationToken.Register(() =>
            completion.TrySetCanceled(cancellationToken));
        try
        {
            return await completion.Task;
        }
        finally
        {
            if (ReferenceEquals(_importConfirmationCompletion, completion))
            {
                _importConfirmationCompletion = null;
                _isImportConfirmationAcknowledgementOnly = false;
                _importConfirmationTitleKey = null;
                OnPropertyChanged(nameof(IsImportConfirmationAcknowledgementOnly));
                OnPropertyChanged(nameof(IsImportConfirmationCancelVisible));
                OnPropertyChanged(nameof(ImportConfirmationTitle));
                OnPropertyChanged(nameof(ConfirmImportText));
                ImportConfirmationText = string.Empty;
                IsImportConfirmationVisible = false;
            }
        }
    }

    private void CompleteImportConfirmation(bool confirmed) =>
        _importConfirmationCompletion?.TrySetResult(confirmed);

    private static async Task<bool> TryDiscardAsync(MobileWritableDocument document)
    {
        try
        {
            await document.DiscardAsync();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private CancellationTokenSource BeginSensitiveOperation()
    {
        var lifetime = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _sensitiveOperationLifetime, lifetime);
        previous?.Cancel();
        return lifetime;
    }

    private void EndSensitiveOperation(CancellationTokenSource lifetime)
    {
        if (ReferenceEquals(
            Interlocked.CompareExchange(ref _sensitiveOperationLifetime, null, lifetime),
            lifetime))
        {
            return;
        }
    }

    private void NotifyUnlockedSectionChanged()
    {
        CloseSessionLogWhenHidden();
        OnPropertyChanged(nameof(IsAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountListVisible));
        OnPropertyChanged(nameof(IsNativeAccountGroupsVisible));
        OnPropertyChanged(nameof(IsSettingsVisible));
        OnPropertyChanged(nameof(CanHandleSystemBack));
        OnPropertyChanged(nameof(IsSettingsCategoryListVisible));
        OnPropertyChanged(nameof(IsSettingsCategoryDetailVisible));
        OnPropertyChanged(nameof(IsAppearanceSettingsVisible));
        OnPropertyChanged(nameof(IsBrandIconSettingsVisible));
        OnPropertyChanged(nameof(IsSecuritySettingsVisible));
        OnPropertyChanged(nameof(IsBackupSettingsVisible));
        OnPropertyChanged(nameof(IsSyncSettingsVisible));
        if (!IsSyncSettingsVisible) Sync?.Stop();
        OnPropertyChanged(nameof(IsImportExportSettingsVisible));
        OnPropertyChanged(nameof(IsMiscSettingsVisible));
        OnPropertyChanged(nameof(IsFaqSettingsVisible));
        OnPropertyChanged(nameof(SettingsCategoryTitle));
        OnPropertyChanged(nameof(IsBiometricSetupAvailable));
        OnPropertyChanged(nameof(IsBiometricEnrollmentStartVisible));
        OnPropertyChanged(nameof(IsBiometricUnavailable));
        OnPropertyChanged(nameof(IsDeviceCredentialUnavailable));
        OnPropertyChanged(nameof(IsUnlockMethodSelectionEnabled));
        NotifyCommands();
    }

    private void RequestAccountReveal(
        Guid accountId,
        bool highlight = true,
        bool alignToTop = false)
    {
        if (accountId == Guid.Empty || Accounts.All(account => account.Id != accountId)) return;
        AccountRevealRequest = new MobileAccountRevealRequest(
            accountId,
            ++_accountRevealRevision,
            highlight,
            alignToTop);
    }

    private void RequestGroupReveal(Guid groupId)
    {
        if (groupId == Guid.Empty || Groups.All(group => group.Id != groupId)) return;
        GroupRevealRequest = new MobileAccountGroupRevealRequest(
            groupId,
            ++_groupRevealRevision);
    }

    private void ClearAccountFiltersForReveal()
    {
        _showFavoritesOnly = false;
        _selectedGroupId = null;
        if (HasSearchText) SearchText = string.Empty;
        RefreshGroups();
        OnPropertyChanged(nameof(IsFavoritesFilterSelected));
        OnPropertyChanged(nameof(HasSelectedGroup));
        OnPropertyChanged(nameof(HasActiveAccountFilter));
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
    }

    private void NotifyAppLockChanged()
    {
        OnPropertyChanged(nameof(IsAppLockEnabled));
        OnPropertyChanged(nameof(IsAppLockDisabled));
        OnPropertyChanged(nameof(AppLockActionText));
        OnPropertyChanged(nameof(IsManualLockVisible));
        OnPropertyChanged(nameof(IsBiometricSetupAvailable));
        OnPropertyChanged(nameof(IsBiometricEnrollmentStartVisible));
        OnPropertyChanged(nameof(IsUnlockMethodSelectionEnabled));
        NotifyUnlockMethodChanged();
        NotifyCommands();
    }

    private bool CanSelectUnlockMethod(PreferredUnlockMethod method)
    {
        if (!IsSettingsVisible || !IsAppLockEnabled || IsBusy) return false;
        if (DisplayedUnlockMethod == method) return true;
        return method switch
        {
            PreferredUnlockMethod.Password => true,
            PreferredUnlockMethod.PlatformQuickUnlock => IsBiometricAvailable,
            PreferredUnlockMethod.PlatformDeviceCredential => IsDeviceCredentialAvailable,
            _ => false
        };
    }

    private void RefreshUnlockMethodState()
    {
        IsBiometricEnabled = IsAppLockEnabled
            && IsBiometricUnlockSelected
            && _authorization.State.ConfiguredGate == AuthorizationGateKind.Hello;
        NotifyUnlockMethodChanged();
    }

    private void NotifyUnlockMethodChanged()
    {
        OnPropertyChanged(nameof(IsPasswordUnlockSelected));
        OnPropertyChanged(nameof(IsBiometricUnlockSelected));
        OnPropertyChanged(nameof(IsDeviceCredentialUnlockSelected));
        OnPropertyChanged(nameof(IsDeviceCredentialEnabled));
        OnPropertyChanged(nameof(IsBiometricUnlockOptionEnabled));
        OnPropertyChanged(nameof(IsDeviceCredentialUnlockOptionEnabled));
        OnPropertyChanged(nameof(IsSelectedPlatformUnlockAvailable));
        NotifyPlatformUnlockVisibilityChanged();
        OnPropertyChanged(nameof(BiometricUnlockText));
        NotifyCommands();
    }

    private void NotifyPlatformUnlockVisibilityChanged()
    {
        OnPropertyChanged(nameof(IsBiometricUnlockVisible));
        OnPropertyChanged(nameof(IsFingerprintUnlockVisible));
        OnPropertyChanged(nameof(IsDeviceCredentialUnlockVisible));
        OnPropertyChanged(nameof(IsUnlockPasswordEntryVisible));
        OnPropertyChanged(nameof(UnlockDescription));
        OnPropertyChanged(nameof(UnlockAlternativeText));
        OnPropertyChanged(nameof(PlatformUnlockActionText));
        ((MobileAsyncCommand)ToggleUnlockPasswordCommand).NotifyCanExecuteChanged();
    }

    private void ResetPendingUnlockMethodChange()
    {
        _pendingUnlockMethod = DisplayedUnlockMethod;
        IsAppLockReactivationPending = false;
        BiometricRecoveryPassword = string.Empty;
        IsBiometricEnrollmentVisible = false;
        NotifyUnlockMethodChanged();
    }

    private PreferredUnlockMethod DisplayedUnlockMethod =>
        IsAppLockEnabled && _authorization.State.IsConfigured
            ? _authorization.State.PreferredUnlockMethod
            : _settings.Current.PreferredUnlockMethod;

    private void NotifyLocalizedTextChanged()
    {
        RefreshSensitiveAuthenticationTexts();
        Sync?.Refresh();
        OnPropertyChanged(nameof(SyncTitle));
        OnPropertyChanged(nameof(SyncDescription));
        MigrationImport?.RefreshLanguage();
        ExternalImportReview?.RefreshLanguage();
        StorageLocations?.RefreshLanguage();
        About?.RefreshLanguage();
        SessionLog?.RefreshLanguage();
        foreach (var propertyName in LocalizedTextProperties)
            OnPropertyChanged(propertyName);

        foreach (var account in _allAccounts)
        {
            account.UpdateCustomPeriodLabel(FormatCustomPeriod(account.ConfiguredPeriodSeconds));
            account.UpdateFavoriteLocalization(AddToFavoritesText, RemoveFromFavoritesText);
        }

        if (IsGroupEditorVisible)
            RefreshGroupColorOptions(SelectedGroupColor?.Hex);
        if (IsEditorVisible)
            RefreshBrandIconOptions(SelectedEditorBrandIconOption?.Id);

        // Language buttons bind to these computed selection properties. They are
        // state, not localized text, but must refresh together with the catalog.
        OnPropertyChanged(nameof(IsEnglishLanguageSelected));
        OnPropertyChanged(nameof(IsGermanLanguageSelected));
        OnPropertyChanged(nameof(IsFrenchLanguageSelected));
        OnPropertyChanged(nameof(IsSpanishLanguageSelected));
        OnPropertyChanged(nameof(SelectedLanguage));

        NotifyCommands();
    }

    private string FormatCustomPeriod(int periodSeconds) => string.Format(
        Get(MobileStringKeys.CustomPeriodFormat),
        periodSeconds);

    private void FailStartup()
    {
        _logger.LogError("Mobile application startup failed safely.");
        _startupFailed = true;
        SetScreen(MobileScreen.Starting);
        SetError(MobileStringKeys.StartupFailed);
        OnPropertyChanged(nameof(CanRetry));
    }

    private void SetScreen(MobileScreen screen)
    {
        if (_screen == screen) return;
        if (screen == MobileScreen.Unlock) _showUnlockPasswordEntry = false;
        _screen = screen;
        OnPropertyChanged(nameof(IsStartingVisible));
        OnPropertyChanged(nameof(IsOnboardingVisible));
        OnPropertyChanged(nameof(IsOnboardingPreferencesVisible));
        OnPropertyChanged(nameof(IsSetupVisible));
        OnPropertyChanged(nameof(IsUnlockVisible));
        OnPropertyChanged(nameof(IsAccountsVisible));
        OnPropertyChanged(nameof(IsInitialQuickUnlockOfferVisible));
        OnPropertyChanged(nameof(IsManualLockVisible));
        UpdateSyncReception();
        NotifyUnlockedSectionChanged();
        NotifyPlatformUnlockVisibilityChanged();
        OnPropertyChanged(nameof(IsSelectedPlatformUnlockAvailable));
    }

    private void SetError(string key) =>
        SetNotification(Get(key), NotificationSeverity.Error);

    private void BeginImportProgress(string textKey, bool showImmediately = false)
    {
        EndImportProgress();
        ImportProgressText = Get(textKey);
        if (showImmediately)
        {
            IsImportProgressVisible = true;
            return;
        }

        var lifetime = new CancellationTokenSource();
        _importProgressLifetime = lifetime;
        _ = ShowImportProgressAfterDelayAsync(lifetime);
    }

    private async Task ShowImportProgressAfterDelayAsync(CancellationTokenSource lifetime)
    {
        try
        {
            await Task.Delay(ImportProgressDelay, lifetime.Token);
            if (ReferenceEquals(_importProgressLifetime, lifetime) && !_disposed)
                IsImportProgressVisible = true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_importProgressLifetime, lifetime))
                _importProgressLifetime = null;
            lifetime.Dispose();
        }
    }

    private void EndImportProgress()
    {
        var lifetime = _importProgressLifetime;
        _importProgressLifetime = null;
        lifetime?.Cancel();
        IsImportProgressVisible = false;
        ImportProgressText = string.Empty;
    }

    private void SetSuccess(string key) =>
        SetNotification(Get(key), NotificationSeverity.Success);

    private void SetNotification(string text, NotificationSeverity severity) =>
        SetTransientNotification(text, severity, NotificationDuration);

    private void SetTransientNotification(
        string text,
        NotificationSeverity severity,
        TimeSpan duration)
    {
        CancelNotificationLifetime();
        NotificationSeverity = severity;
        NotificationText = text;
        if (string.IsNullOrWhiteSpace(text)) return;

        var lifetime = new CancellationTokenSource();
        _notificationLifetime = lifetime;
        _ = ClearNotificationAfterDelayAsync(text, duration, lifetime);
    }

    private void ClearNotification()
    {
        CancelNotificationLifetime();
        NotificationText = string.Empty;
        NotificationSeverity = NotificationSeverity.Information;
    }

    private async Task ClearNotificationAfterDelayAsync(
        string expectedText,
        TimeSpan duration,
        CancellationTokenSource lifetime)
    {
        try
        {
            await Task.Delay(duration, lifetime.Token);
            if (ReferenceEquals(_notificationLifetime, lifetime)
                && string.Equals(NotificationText, expectedText, StringComparison.Ordinal))
            {
                NotificationText = string.Empty;
                NotificationSeverity = NotificationSeverity.Information;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_notificationLifetime, lifetime))
                _notificationLifetime = null;
            lifetime.Dispose();
        }
    }

    private void CancelNotificationLifetime()
    {
        var lifetime = _notificationLifetime;
        _notificationLifetime = null;
        lifetime?.Cancel();
    }

    private void ShowCopyConfirmation(MobileAccountItem account)
    {
        ClearCopyConfirmation();
        account.ShowCopyConfirmation(Get(MobileStringKeys.CodeCopied));
        _copyConfirmationAccount = account;
        var lifetime = new CancellationTokenSource();
        _copyConfirmationLifetime = lifetime;
        _ = ClearCopyConfirmationAfterDelayAsync(account, lifetime);
    }

    private async Task ClearCopyConfirmationAfterDelayAsync(
        MobileAccountItem account,
        CancellationTokenSource lifetime)
    {
        try
        {
            await Task.Delay(CopyConfirmationDuration, lifetime.Token);
            if (ReferenceEquals(_copyConfirmationLifetime, lifetime))
            {
                account.ClearCopyConfirmation();
                _copyConfirmationAccount = null;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_copyConfirmationLifetime, lifetime))
                _copyConfirmationLifetime = null;
            lifetime.Dispose();
        }
    }

    private void ClearCopyConfirmation()
    {
        var lifetime = _copyConfirmationLifetime;
        _copyConfirmationLifetime = null;
        lifetime?.Cancel();
        _copyConfirmationAccount?.ClearCopyConfirmation();
        _copyConfirmationAccount = null;
    }

    private void ClearErrorNotification()
    {
        if (NotificationSeverity == NotificationSeverity.Error) ClearNotification();
    }

    private string Get(string key) => _strings.Get(key);

    private void NotifyCommands()
    {
        NotifySensitiveAuthenticationCommands();
        _initializeCommand.NotifyCanExecuteChanged();
        _previousOnboardingCommand.NotifyCanExecuteChanged();
        _nextOnboardingCommand.NotifyCanExecuteChanged();
        _selectOnboardingStepCommand.NotifyCanExecuteChanged();
        _finishOnboardingCommand.NotifyCanExecuteChanged();
        _configureCommand.NotifyCanExecuteChanged();
        _restoreInitialBackupCommand.NotifyCanExecuteChanged();
        _unlockCommand.NotifyCanExecuteChanged();
        ((MobileAsyncCommand)ToggleUnlockPasswordCommand).NotifyCanExecuteChanged();
        _biometricUnlockCommand.NotifyCanExecuteChanged();
        _beginBiometricEnrollmentCommand.NotifyCanExecuteChanged();
        _beginDeviceCredentialEnrollmentCommand.NotifyCanExecuteChanged();
        _selectPasswordUnlockCommand.NotifyCanExecuteChanged();
        _enableBiometricCommand.NotifyCanExecuteChanged();
        _cancelBiometricEnrollmentCommand.NotifyCanExecuteChanged();
        _toggleAppLockCommand.NotifyCanExecuteChanged();
        _beginDisableAppLockCommand.NotifyCanExecuteChanged();
        _confirmDisableAppLockCommand.NotifyCanExecuteChanged();
        _cancelDisableAppLockCommand.NotifyCanExecuteChanged();
        _enableAppLockCommand.NotifyCanExecuteChanged();
        _changeMasterPasswordCommand.NotifyCanExecuteChanged();
        _beginMasterPasswordChangeCommand.NotifyCanExecuteChanged();
        _cancelMasterPasswordChangeCommand.NotifyCanExecuteChanged();
        _lockCommand.NotifyCanExecuteChanged();
        _showAccountsCommand.NotifyCanExecuteChanged();
        _showSettingsCommand.NotifyCanExecuteChanged();
        _showSettingsCategoriesCommand.NotifyCanExecuteChanged();
        _showAppearanceSettingsCommand.NotifyCanExecuteChanged();
        _showBrandIconSettingsCommand.NotifyCanExecuteChanged();
        _showSecuritySettingsCommand.NotifyCanExecuteChanged();
        _showBackupSettingsCommand.NotifyCanExecuteChanged();
        _showSyncSettingsCommand.NotifyCanExecuteChanged();
        _showImportExportSettingsCommand.NotifyCanExecuteChanged();
        _showMiscSettingsCommand.NotifyCanExecuteChanged();
        _showFaqSettingsCommand.NotifyCanExecuteChanged();
        _showInfoSettingsCommand.NotifyCanExecuteChanged();
        _showImportFormatsFaqCommand.NotifyCanExecuteChanged();
        _clearSearchCommand.NotifyCanExecuteChanged();
        _clearGroupEditorSearchCommand.NotifyCanExecuteChanged();
        _toggleFavoritesFilterCommand.NotifyCanExecuteChanged();
        _clearGroupFilterCommand.NotifyCanExecuteChanged();
        _searchAllAccountsCommand.NotifyCanExecuteChanged();
        _beginAddGroupCommand.NotifyCanExecuteChanged();
        _saveGroupCommand.NotifyCanExecuteChanged();
        _cancelGroupEditCommand.NotifyCanExecuteChanged();
        _beginDeleteGroupCommand.NotifyCanExecuteChanged();
        _confirmDeleteGroupCommand.NotifyCanExecuteChanged();
        _cancelDeleteGroupCommand.NotifyCanExecuteChanged();
        _beginAddCommand.NotifyCanExecuteChanged();
        _saveAccountCommand.NotifyCanExecuteChanged();
        _cancelEditCommand.NotifyCanExecuteChanged();
        _saveAccountAndNavigateBackCommand.NotifyCanExecuteChanged();
        _discardAccountChangesCommand.NotifyCanExecuteChanged();
        _cancelAccountNavigationCommand.NotifyCanExecuteChanged();
        _clearEditorPeriodCommand.NotifyCanExecuteChanged();
        _authorizeEditorSecretCommand.NotifyCanExecuteChanged();
        _confirmEditorSecretAuthorizationCommand.NotifyCanExecuteChanged();
        _cancelEditorSecretAuthorizationCommand.NotifyCanExecuteChanged();
        _openAccountBrandIconPickerCommand.NotifyCanExecuteChanged();
        _closeAccountBrandIconPickerCommand.NotifyCanExecuteChanged();
        _clearAccountBrandIconSearchCommand.NotifyCanExecuteChanged();
        _selectAccountBrandIconCommand.NotifyCanExecuteChanged();
        _importCustomIconCommand.NotifyCanExecuteChanged();
        _confirmDeleteCommand.NotifyCanExecuteChanged();
        _cancelDeleteCommand.NotifyCanExecuteChanged();
        _scanQrCommand.NotifyCanExecuteChanged();
        _importGoogleQrCommand.NotifyCanExecuteChanged();
        _importQrImageCommand.NotifyCanExecuteChanged();
        _skipAllQrConflictsCommand.NotifyCanExecuteChanged();
        _replaceAllQrConflictsCommand.NotifyCanExecuteChanged();
        _keepBothAllQrConflictsCommand.NotifyCanExecuteChanged();
        _confirmQrImportResolutionCommand.NotifyCanExecuteChanged();
        _cancelQrImportResolutionCommand.NotifyCanExecuteChanged();
        _dismissImportResultCommand.NotifyCanExecuteChanged();
        _dismissQrCommand.NotifyCanExecuteChanged();
        _exportBackupCommand.NotifyCanExecuteChanged();
        _configureAutomaticBackupCommand.NotifyCanExecuteChanged();
        _automaticBackupNowCommand.NotifyCanExecuteChanged();
        _disableAutomaticBackupCommand.NotifyCanExecuteChanged();
        _exportDiagnosticLogCommand.NotifyCanExecuteChanged();
        _emailDiagnosticLogCommand.NotifyCanExecuteChanged();
        _reportOnGitHubCommand.NotifyCanExecuteChanged();
        _importBackupCommand.NotifyCanExecuteChanged();
        _importAccountFileCommand.NotifyCanExecuteChanged();
        _importBrandIconsCommand.NotifyCanExecuteChanged();
        _resetBrandIconsCommand.NotifyCanExecuteChanged();
        _confirmImportCommand.NotifyCanExecuteChanged();
        _cancelImportCommand.NotifyCanExecuteChanged();
        _skipAllBackupConflictsCommand.NotifyCanExecuteChanged();
        _replaceAllBackupConflictsCommand.NotifyCanExecuteChanged();
        _confirmBackupConflictResolutionCommand.NotifyCanExecuteChanged();
        _cancelBackupConflictResolutionCommand.NotifyCanExecuteChanged();
        _selectEnglishLanguageCommand.NotifyCanExecuteChanged();
        _selectGermanLanguageCommand.NotifyCanExecuteChanged();
        _selectFrenchLanguageCommand.NotifyCanExecuteChanged();
        _selectSpanishLanguageCommand.NotifyCanExecuteChanged();
        _selectSystemThemeCommand.NotifyCanExecuteChanged();
        _selectDarkThemeCommand.NotifyCanExecuteChanged();
        _selectLightThemeCommand.NotifyCanExecuteChanged();
        NotifyAccountLayoutCommands();
    }

    private void NotifyThemeSelectionChanged()
    {
        OnPropertyChanged(nameof(IsSystemThemeSelected));
        OnPropertyChanged(nameof(IsDarkThemeSelected));
        OnPropertyChanged(nameof(IsLightThemeSelected));
    }

    private bool SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private static readonly string[] LocalizedTextProperties =
    [
        nameof(StartingText),
        nameof(AppTitle),
        nameof(RetryText),
        nameof(OnboardingAddAccountsTitleText),
        nameof(OnboardingOrganizeAccountsTitleText),
        nameof(OnboardingSkipText),
        nameof(OnboardingBackText),
        nameof(OnboardingNextText),
        nameof(OnboardingFinishText),
        nameof(OnboardingOrganizeAccountsDescriptionText),
        nameof(OnboardingIntakeFeatures),
        nameof(OnboardingExampleGroups),
        nameof(OnboardingSampleAccountText),
        nameof(OnboardingSecurityFeatures),
        nameof(OnboardingPersonalizeDetailText),
        nameof(OnboardingNextTokenHelpText),
        nameof(OnboardingSystemThemeText),
        nameof(OnboardingProtectTitleText),
        nameof(InitialRestoreTitleText),
        nameof(InitialRestoreSetupDetailText),
        nameof(InitialRestoreNewPasswordHelpText),
        nameof(SetupTitle),
        nameof(SetupDescription),
        nameof(SetupPasswordHeadingText),
        nameof(SetupPasswordWarningText),
        nameof(SetupExistingBackupText),
        nameof(SetupBackupAdviceText),
        nameof(MasterPasswordText),
        nameof(ConfirmPasswordText),
        nameof(ChangeMasterPasswordText),
        nameof(ChangeText),
        nameof(ChangeMasterPasswordDescriptionText),
        nameof(CurrentPasswordText),
        nameof(NewPasswordText),
        nameof(NewPasswordPlaceholderText),
        nameof(RepeatPasswordPlaceholderText),
        nameof(RevealPasswordText),
        nameof(RevealPasswordHelpText),
        nameof(CreateVaultText),
        nameof(UnlockTitle),
        nameof(UnlockDescription),
        nameof(UnlockAlternativeText),
        nameof(PlatformUnlockActionText),
        nameof(UnlockText),
        nameof(AccountsTitle),
        nameof(NoAccountsText),
        nameof(SetUpFirstAccountText),
        nameof(AddAccountText),
        nameof(EditAccountText),
        nameof(DeleteAccountText),
        nameof(LockText),
        nameof(IssuerText),
        nameof(IssuerPlaceholderText),
        nameof(AccountNameText),
        nameof(AdvancedOptionsText),
        nameof(TotpAlgorithmText),
        nameof(TotpDigitsText),
        nameof(TotpSha1Text),
        nameof(TotpSha256Text),
        nameof(TotpSha512Text),
        nameof(TotpPeriodText),
        nameof(ClearPeriodText),
        nameof(TotpPeriodHelpText),
        nameof(SaveText),
        nameof(CancelText),
        nameof(CopyCodeText),
        nameof(DeleteConfirmTitle),
        nameof(DeleteText),
        nameof(DeletePrompt),
        nameof(DeleteWarningText),
        nameof(BiometricUnlockText),
        nameof(BiometricSetupTitle),
        nameof(BiometricSetupDescription),
        nameof(BiometricEnableText),
        nameof(BiometricEnabledText),
        nameof(BiometricUnavailableText),
        nameof(UnlockMethodTitleText),
        nameof(UnlockMethodDescriptionText),
        nameof(UnlockWithPasswordText),
        nameof(UnlockWithBiometricsText),
        nameof(UnlockWithDevicePinText),
        nameof(DeviceCredentialUnlockButtonText),
        nameof(DevicePinUnavailableText),
        nameof(UnlockMethodPasswordPromptText),
        nameof(ApplyUnlockMethodText),
        nameof(ShowNextTokenText),
        nameof(ShowNextTokenHelpText),
        nameof(AccountLayoutText),
        nameof(ExpandedAccountLayoutText),
        nameof(CompactAccountLayoutText),
        nameof(CompactAccountLayoutHelpText),
        nameof(ExpandedAccountLayoutHelpText),
        nameof(NextAccountTokenText),
        nameof(AllowScreenshotsText),
        nameof(AllowScreenshotsHelpText),
        nameof(CodesText),
        nameof(SettingsText),
        nameof(CloseSettingsText),
        nameof(BackToSettingsText),
        nameof(AppearanceSettingsDescriptionText),
        nameof(BrandIconSettingsDescriptionText),
        nameof(SecuritySettingsDescriptionText),
        nameof(BackupSettingsDescriptionText),
        nameof(ImportExportSettingsDescriptionText),
        nameof(MiscellaneousText),
        nameof(MiscSettingsDescriptionText),
        nameof(LoggingLevelText),
        nameof(ExportDiagnosticLogText),
        nameof(EmailDiagnosticLogText),
        nameof(ReportProblemTitleText),
        nameof(ReportOnGitHubText),
        nameof(GitHubReportNoticeText),
        nameof(DiagnosticLogSharingNoticeText),
        nameof(FaqText),
        nameof(FaqSettingsDescriptionText),
        nameof(InfoText),
        nameof(InfoDescriptionText),
        nameof(FaqMasterPasswordRecoveryQuestionText),
        nameof(FaqMasterPasswordRecoveryAnswerText),
        nameof(FaqOlderVaultsQuestionText),
        nameof(FaqOlderVaultsAnswerText),
        nameof(FaqImportIconPacksIntroText),
        nameof(FaqImportIconPacksStepsTitleText),
        nameof(FaqImportIconPacksDownloadTitleText),
        nameof(FaqImportIconPacksBuildTitleText),
        nameof(FaqImportIconPacksImportTitleText),
        nameof(FaqImportIconPacksCustomTitleText),
        nameof(FaqIconPackFileExtensionText),
        nameof(FaqCreateBackupQuestionText),
        nameof(FaqCreateBackupAnswerText),
        nameof(FaqImportIconPacksQuestionText),
        nameof(FaqImportIconPacksStepDownloadText),
        nameof(FaqImportIconPacksDownloadLinkText),
        nameof(FaqImportIconPacksStepBuildText),
        nameof(FaqImportIconPacksStepImportText),
        nameof(FaqImportIconPacksCustomIconTipText),
        nameof(FaqImportIconPacksSourcesText),
        nameof(FaqSimpleIconsOfficialLinkText),
        nameof(FaqAegisIconPackDocsLinkText),
        nameof(FaqDashboardIconsLegalLinkText),
        nameof(FaqImportIconPacksDisclaimerText),
        nameof(FaqImportFormatsQuestionText),
        nameof(FaqImportFormatsIntroText),
        nameof(FaqImportFormatsSupportedText),
        nameof(FaqImportFormatsAegisTitleText),
        nameof(FaqImportFormatsAegisDescriptionText),
        nameof(FaqImportFormatsAegisExampleText),
        nameof(FaqImportFormatsTwoFasTitleText),
        nameof(FaqImportFormatsTwoFasDescriptionText),
        nameof(FaqImportFormatsTwoFasExampleText),
        nameof(FaqImportFormatsOtpAuthTitleText),
        nameof(FaqImportFormatsOtpAuthDescriptionText),
        nameof(FaqImportFormatsOtpAuthExampleText),
        nameof(SettingsCategoryTitle),
        nameof(LanguageText),
        nameof(AppearanceText),
        nameof(ThemeText),
        nameof(ThemeFollowSystemText),
        nameof(ThemeDarkText),
        nameof(ThemeLightText),
        nameof(SecurityText),
        nameof(AppLockTitleText),
        nameof(AppLockEnabledDescriptionText),
        nameof(AppLockDisabledDescriptionText),
        nameof(DisableAppLockText),
        nameof(DeactivateAppLockConfirmationText),
        nameof(EnableAppLockText),
        nameof(AppLockActionText),
        nameof(DisableAppLockWarningText),
        nameof(SearchAccountsText),
        nameof(SearchBrandIconsText),
        nameof(ClearSearchText),
        nameof(FavoritesText),
        nameof(FavoriteAccountText),
        nameof(AddToFavoritesText),
        nameof(RemoveFromFavoritesText),
        nameof(CreateGroupText),
        nameof(EditGroupText),
        nameof(DeleteGroupText),
        nameof(GroupNameText),
        nameof(GroupColorText),
        nameof(GroupAccountsText),
        nameof(GroupEditorTitle),
        nameof(GroupDeletePrompt),
        nameof(SearchResultSummary),
        nameof(NoSearchResultsText),
        nameof(SearchAllAccountsText),
        nameof(AccountSwipeHintText),
        nameof(ScanQrText),
        nameof(ImportExportText),
        nameof(ImportSectionText),
        nameof(ExportSectionText),
        nameof(ImportGoogleQrText),
        nameof(ImportGoogleQrDescriptionText),
        nameof(QrImportReviewTitle),
        nameof(QrImportChangedAccountsText),
        nameof(ImportResult),
        nameof(ImportCancelText),
        nameof(CloseText),
        nameof(KeepBothAllText),
        nameof(UpdateExistingText),
        nameof(KeepBothText),
        nameof(ShowQrText),
        nameof(DismissQrText),
        nameof(QrPrivacyNoticeText),
        nameof(BackupTitle),
        nameof(AutomaticBackupsText),
        nameof(AutomaticBackupDescriptionText),
        nameof(AutomaticBackupStatusText),
        nameof(AutomaticBackupDestinationText),
        nameof(AutomaticBackupLastSuccessText),
        nameof(HasAutomaticBackupFailure),
        nameof(AutomaticBackupDestinationAccessText),
        nameof(AutomaticBackupLastFailureText),
        nameof(AutomaticBackupActionText),
        nameof(AutomaticBackupFolderGuidanceTitleText),
        nameof(AutomaticBackupFolderGuidanceText),
        nameof(ConfigureAutomaticBackupText),
        nameof(ChangeAutomaticBackupFolderText),
        nameof(AutomaticBackupNowText),
        nameof(DisableAutomaticBackupText),
        nameof(BackupSectionText),
        nameof(RestoreSectionText),
        nameof(BackupDescription),
        nameof(ImportBackupDescriptionText),
        nameof(ImportAccountFileText),
        nameof(ImportAccountFileDescriptionText),
        nameof(ImportFormatAegisText),
        nameof(ImportFormatTwoFasText),
        nameof(ImportFormatOtpAuthText),
        nameof(ViewImportFormatsFaqText),
        nameof(ExportBackupDescriptionText),
        nameof(BackupPasswordText),
        nameof(ConfirmBackupPasswordText),
        nameof(ExportBackupText),
        nameof(ImportBackupText),
        nameof(BrandIconsText),
        nameof(BrandIconsDescriptionText),
        nameof(IconPackBuilderLinkText),
        nameof(ChooseCustomIconText),
        nameof(OrText),
        nameof(SelectedEditorCustomIconFileName),
        nameof(UnsavedAccountChangesTitleText),
        nameof(UnsavedAccountChangesPromptText),
        nameof(DiscardChangesText),
        nameof(BrandIconText),
        nameof(BrandIconHelpText),
        nameof(NoBrandIconPackInstalledText),
        nameof(NoBrandIconPackInstructionsText),
        nameof(NoBrandIconsMatchSearchText),
        nameof(ImportSimpleIconsPackText),
        nameof(ResetBrandIconsText),
        nameof(ShowIssuerLogoText),
        nameof(ShowIssuerLogoDescriptionText),
        nameof(ImportBackupPasswordTitle), nameof(ImportBackupPasswordHelp), nameof(ImportBackupPasswordLabel),
        nameof(ImportBackupUnlockText), nameof(ImportBackupPasswordError),
        nameof(ImportConfirmationTitle),
        nameof(ConfirmImportText),
        nameof(BackupConflictResolutionTitle),
        nameof(ConflictAccountText),
        nameof(SkipText),
        nameof(OverrideText),
        nameof(SkipAllText),
        nameof(OverrideAllText),
        nameof(ApplyToAllText),
        nameof(CurrentAccountFormat),
        nameof(BackupAccountFormat),
        nameof(ChangedFieldsFormat),
        nameof(IssuerFieldText),
        nameof(AccountNameFieldText),
        nameof(SecretFieldText),
        nameof(PeriodFieldText),
        nameof(FavoriteFieldText),
        nameof(GroupMembershipFieldText),
        nameof(KeepAccountAutomationFormat),
        nameof(RestoreAccountAutomationFormat),
        nameof(EditorTitle),
        nameof(EditorSecretPlaceholder),
        nameof(AuthorizeAccountSecretEditText),
        nameof(AccountSecretAuthorizationPromptText)
    ];

    private sealed record AccountEditorSnapshot(
        string Issuer,
        string AccountName,
        string Secret,
        int? PeriodSeconds,
        int AlgorithmIndex,
        int Digits,
        bool IsFavorite,
        string? BrandIconId);

    private enum MobileScreen
    {
        Starting,
        Onboarding,
        Setup,
        Unlock,
        Accounts
    }

    private enum MobileSettingsCategory
    {
        None,
        Appearance,
        BrandIcons,
        Security,
        Backups,
        Sync,
        ImportExport,
        Miscellaneous,
        Faq,
        Info
    }

    private enum MobileResumeTarget
    {
        None,
        Accounts,
        Settings,
        AccountEditor,
        GroupEditor
    }
}
