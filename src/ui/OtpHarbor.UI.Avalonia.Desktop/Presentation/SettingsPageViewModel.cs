using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Avalonia.Shared.Diagnostics;
using TOTP.Avalonia.Shared.Storage;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed class SettingsPageViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IAvaloniaLocalizationService? _localization;
    private readonly AvaloniaStringCatalog _fallbackLocalization = new();
    private readonly IPlatformApplicationPaths? _applicationPaths;
    private readonly IPlatformFolderLauncher? _folderLauncher;
    private readonly IDiagnosticLogEmailService? _diagnosticLogEmail;
    private readonly IDiagnosticEnvironmentProvider? _diagnosticEnvironment;
    private readonly ILogSwitchService? _logSwitchService;
    private readonly IGitHubIssueReporter? _gitHubIssueReporter;
    private readonly AsyncCommand _reportOnGitHubCommand;
    private readonly IBrandIconPackService? _brandIconPackService;
    private readonly IAppearanceSettingsService? _appearanceSettingsService;
    private readonly AsyncCommand _openLogFolderCommand;
    private readonly AsyncCommand _emailDiagnosticLogCommand;
    private readonly TimeSpan _autoSaveDelay;
    private readonly Func<bool>? _supportsInterfaceScale;
    private CancellationTokenSource? _autoSaveCts;
    private AutoLockOption? _selectedAutoLock;
    private bool _lockOnMinimize;
    private bool _lockOnSessionLock;
    private ClipboardLifetimeOption? _selectedClipboardLifetime;
    private decimal _qrPreviewScaleFactor;
    private InterfaceScaleOption? _selectedInterfaceScale;
    private IReadOnlyList<InterfaceScaleOption> _interfaceScales;
    private bool _openExportFileAfterExport;
    private bool _showIssuerLogo;
    private bool _showNextToken;
    private bool _useCompactAccountLayout = true;
    private AppLogLevel _minimumLogLevel;
    private LogLevelOption? _selectedLogLevel;
    private bool _isBusy;
    private bool _isReloading;
    private bool _saveRequested;
    private bool _disposed;
    private LanguageOption? _selectedLanguage;
    private ThemeOption? _selectedTheme;
    private IReadOnlyList<ThemeOption> _themes = [];
    private IReadOnlyList<AutoLockOption> _autoLockOptions = [];
    private IReadOnlyList<ClipboardLifetimeOption> _clipboardLifetimeOptions = [];
    private IReadOnlyList<LogLevelOption> _logLevelOptions = [];

    public SettingsPageViewModel(
        ISettingsService settingsService,
        IAvaloniaLocalizationService? localization = null,
        IPlatformApplicationPaths? applicationPaths = null,
        IPlatformFolderLauncher? folderLauncher = null,
        TimeSpan? autoSaveDelay = null,
        TimeSpan? transientMessageDuration = null,
        IBrandIconPackService? brandIconPackService = null,
        IAppearanceSettingsService? appearanceSettingsService = null,
        IDiagnosticLogEmailService? diagnosticLogEmail = null,
        IDiagnosticEnvironmentProvider? diagnosticEnvironment = null,
        ILogSwitchService? logSwitchService = null,
        IGitHubIssueReporter? gitHubIssueReporter = null,
        StorageLocationsViewModel? storageLocations = null,
        TOTP.Avalonia.Shared.About.AboutViewModel? about = null,
        ISessionLogReader? sessionLogReader = null,
        Func<bool>? supportsInterfaceScale = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _supportsInterfaceScale = supportsInterfaceScale;
        StorageLocations = storageLocations;
        About = about;
        if (sessionLogReader is not null)
            SessionLog = new(sessionLogReader, Localize);
        _localization = localization;
        _applicationPaths = applicationPaths;
        _folderLauncher = folderLauncher;
        _diagnosticLogEmail = diagnosticLogEmail;
        _diagnosticEnvironment = diagnosticEnvironment;
        _logSwitchService = logSwitchService;
        _gitHubIssueReporter = gitHubIssueReporter;
        _brandIconPackService = brandIconPackService;
        _appearanceSettingsService = appearanceSettingsService;
        _autoSaveDelay = autoSaveDelay ?? TimeSpan.FromMilliseconds(200);
        SettingsNotification = new NotificationState(transientMessageDuration);
        LogFolderNotification = new NotificationState(transientMessageDuration);
        Languages = localization?.SupportedLanguages ?? [];
        LogLevels = Enum.GetValues<AppLogLevel>();
        _logLevelOptions = CreateLogLevelOptions();
        _interfaceScales = CreateInterfaceScaleOptions();
        _autoLockOptions = CreateAutoLockOptions(_settingsService.Current.IdleTimeout);
        _clipboardLifetimeOptions = CreateClipboardLifetimeOptions();
        _themes = CreateThemeOptions();
        _selectedLanguage = localization?.CurrentLanguage;
        if (_localization is not null)
            _localization.CultureChanged += LocalizationCultureChanged;
        _openLogFolderCommand = new AsyncCommand(
            OpenLogFolderAsync,
            () => !_isBusy && _applicationPaths is not null && _folderLauncher is not null);
        _emailDiagnosticLogCommand = new AsyncCommand(
            EmailDiagnosticLogAsync,
            () => !_isBusy && _applicationPaths is not null && _diagnosticLogEmail is not null);
        _reportOnGitHubCommand = new AsyncCommand(ReportOnGitHubAsync,
            () => !_isBusy && _gitHubIssueReporter is not null);
        Reload();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? SettingsSaved;
    public StorageLocationsViewModel? StorageLocations { get; }
    public TOTP.Avalonia.Shared.About.AboutViewModel? About { get; }
    public SessionLogViewModel? SessionLog { get; }
    public bool HasSessionLog => SessionLog is not null;

    public IReadOnlyList<LanguageOption> Languages { get; }
    public IReadOnlyList<AppLogLevel> LogLevels { get; }
    public IReadOnlyList<LogLevelOption> LogLevelOptions => _logLevelOptions;
    public LogLevelOption? SelectedLogLevel
    {
        get => _selectedLogLevel;
        set { if (value is not null) MinimumLogLevel = value.Level; }
    }
    public IReadOnlyList<InterfaceScaleOption> InterfaceScales => _interfaceScales;
    public IReadOnlyList<AutoLockOption> AutoLockOptions => _autoLockOptions;
    public IReadOnlyList<ClipboardLifetimeOption> ClipboardLifetimeOptions =>
        _clipboardLifetimeOptions;
    public IReadOnlyList<ThemeOption> Themes => _themes;
    public bool IsInterfaceScaleAvailable => _supportsInterfaceScale?.Invoke() == true;
    public ICommand OpenLogFolderCommand => _openLogFolderCommand;
    public ICommand EmailDiagnosticLogCommand => _emailDiagnosticLogCommand;
    public ICommand ReportOnGitHubCommand => _reportOnGitHubCommand;
    public NotificationState SettingsNotification { get; }
    public NotificationState LogFolderNotification { get; }

    public LanguageOption? SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (!SetField(ref _selectedLanguage, value) || value is null) return;
            _localization?.ApplyCulture(value.CultureName);
            QueueAutoSave();
        }
    }

    public AutoLockOption? SelectedAutoLock
    {
        get => _selectedAutoLock;
        set
        {
            if (!SetField(ref _selectedAutoLock, value)) return;
            QueueAutoSave();
        }
    }

    public bool LockOnMinimize
    {
        get => _lockOnMinimize;
        set
        {
            if (!SetField(ref _lockOnMinimize, value)) return;
            QueueAutoSave();
        }
    }

    public bool LockOnSessionLock
    {
        get => _lockOnSessionLock;
        set
        {
            if (!SetField(ref _lockOnSessionLock, value)) return;
            QueueAutoSave();
        }
    }

    public ClipboardLifetimeOption? SelectedClipboardLifetime
    {
        get => _selectedClipboardLifetime;
        set
        {
            if (!SetField(ref _selectedClipboardLifetime, value)) return;
            QueueAutoSave();
        }
    }

    public decimal QrPreviewScaleFactor
    {
        get => _qrPreviewScaleFactor;
        set
        {
            if (!SetField(ref _qrPreviewScaleFactor, value)) return;
            QueueAutoSave();
        }
    }

    public InterfaceScaleOption? SelectedInterfaceScale
    {
        get => _selectedInterfaceScale;
        set
        {
            if (!SetField(ref _selectedInterfaceScale, value)) return;
            QueueAutoSave();
        }
    }

    public bool OpenExportFileAfterExport
    {
        get => _openExportFileAfterExport;
        set
        {
            if (!SetField(ref _openExportFileAfterExport, value)) return;
            QueueAutoSave();
        }
    }

    public ThemeOption? SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (!SetField(ref _selectedTheme, value) || value is null) return;
            QueueAutoSave();
        }
    }

    public bool ShowIssuerLogo
    {
        get => _showIssuerLogo;
        set
        {
            if (!SetField(ref _showIssuerLogo, value)) return;
            QueueAutoSave();
        }
    }

    public bool ShowNextToken
    {
        get => _showNextToken;
        set
        {
            if (!SetField(ref _showNextToken, value)) return;
            QueueAutoSave();
        }
    }

    public bool UseCompactAccountLayout
    {
        get => _useCompactAccountLayout;
        set
        {
            if (SetField(ref _useCompactAccountLayout, value)) QueueAutoSave();
        }
    }

    public AppLogLevel MinimumLogLevel
    {
        get => _minimumLogLevel;
        set
        {
            var changed = SetField(ref _minimumLogLevel, value);
            SetField(ref _selectedLogLevel, LogLevelOptions.FirstOrDefault(option => option.Level == value), nameof(SelectedLogLevel));
            if (changed) QueueAutoSave();
        }
    }

    public string Message => SettingsNotification.Text;
    public NotificationSeverity MessageSeverity => SettingsNotification.Severity;
    public string LogFolderMessage => LogFolderNotification.Text;
    public NotificationSeverity LogFolderMessageSeverity => LogFolderNotification.Severity;

    public void Reload()
    {
        if (_saveRequested || _isBusy) return;
        StorageLocations?.Refresh();

        _isReloading = true;
        try
        {
            _autoLockOptions = CreateAutoLockOptions(_settingsService.Current.IdleTimeout);
            OnPropertyChanged(nameof(AutoLockOptions));
            SelectedAutoLock = _autoLockOptions.First(option =>
                option.Timeout == _settingsService.Current.IdleTimeout);
            LockOnMinimize = _settingsService.Current.LockOnMinimize;
            LockOnSessionLock = _settingsService.Current.LockOnSessionLock;
            SelectedClipboardLifetime = FindClipboardLifetimeOption(
                _settingsService.Current.ClearClipboardSeconds);
            QrPreviewScaleFactor = (decimal)_settingsService.Current.QrPreviewScaleFactor;
            SelectedInterfaceScale = InterfaceScales.FirstOrDefault(
                option => option.Percent == _settingsService.Current.InterfaceScalePercent)
                ?? InterfaceScales[0];
            OpenExportFileAfterExport = _settingsService.Current.OpenExportFileAfterExport;
            ShowIssuerLogo = _brandIconPackService?.ShowIssuerLogo ?? true;
            ShowNextToken = _settingsService.Current.ShowNextToken;
            UseCompactAccountLayout = _appearanceSettingsService?.UseCompactAccountLayout ?? true;
            var themePreference = _appearanceSettingsService?.ThemePreference
                ?? AppThemePreference.System;
            SelectedTheme = Themes.First(option => option.Preference == themePreference);
            MinimumLogLevel = _settingsService.Current.MinimumLogLevel;
            SettingsNotification.Clear();
            LogFolderNotification.Clear();
        }
        finally
        {
            _isReloading = false;
        }
    }

    public async Task SaveAsync()
    {
        if (SelectedAutoLock is null
            || SelectedAutoLock.Timeout < TimeSpan.Zero
            || SelectedAutoLock.Timeout > TimeSpan.FromDays(1)
            || !AutoLockOptions.Contains(SelectedAutoLock)
            || SelectedClipboardLifetime is null
            || !ClipboardLifetimeOptions.Contains(SelectedClipboardLifetime)
            || QrPreviewScaleFactor is < 1.0m or > 6.0m
            || QrPreviewScaleFactor * 2 != decimal.Truncate(QrPreviewScaleFactor * 2)
            || (IsInterfaceScaleAvailable && SelectedInterfaceScale is null)
            || SelectedTheme is null) return;

        CancelAutoSaveDelay();
        if (_isBusy)
        {
            _saveRequested = true;
            return;
        }

        _isBusy = true;
        _saveRequested = false;
        NotifyLogCommandsCanExecuteChanged();
        var previous = TOTP.Core.Models.AppPreferencesMapper.FromSettings(_settingsService.Current);
        try
        {
            _settingsService.Current.IdleTimeout = SelectedAutoLock.Timeout;
            _settingsService.Current.LockOnMinimize = LockOnMinimize;
            _settingsService.Current.LockOnSessionLock = LockOnSessionLock;
            _settingsService.Current.ClearClipboardEnabled = true;
            _settingsService.Current.ClearClipboardSeconds = SelectedClipboardLifetime.Seconds;
            _settingsService.Current.QrPreviewScaleFactor = (double)QrPreviewScaleFactor;
            if (IsInterfaceScaleAvailable && SelectedInterfaceScale is { } scale)
                _settingsService.Current.InterfaceScalePercent = scale.Percent;
            _settingsService.Current.OpenExportFileAfterExport = OpenExportFileAfterExport;
            _settingsService.Current.ShowNextToken = ShowNextToken;
            var savedLogLevel = MinimumLogLevel;
            _settingsService.Current.MinimumLogLevel = savedLogLevel;
            if (SelectedLanguage is not null)
                _settingsService.Current.CultureName = SelectedLanguage.CultureName;
            var result = await _settingsService.SaveAsync();
            if (result.IsSuccess && _logSwitchService is { IsCliOverrideActive: false })
                _logSwitchService.SetLevel(savedLogLevel);
            var brandResult = result.IsSuccess && _brandIconPackService is not null
                ? await _brandIconPackService.SetShowIssuerLogoAsync(ShowIssuerLogo)
                : FluentResults.Result.Ok();
            var appearanceResult = result.IsSuccess
                                   && brandResult.IsSuccess
                                   && _appearanceSettingsService is not null
                                   && SelectedTheme is not null
                ? UseCompactAccountLayout == _appearanceSettingsService.UseCompactAccountLayout
                    ? await _appearanceSettingsService.SetThemePreferenceAsync(SelectedTheme.Preference)
                    : await _appearanceSettingsService.SetAppearancePreferencesAsync(
                        SelectedTheme.Preference, UseCompactAccountLayout)
                : FluentResults.Result.Ok();
            if (result.IsSuccess && brandResult.IsSuccess && appearanceResult.IsSuccess)
            {
                if (previous.InterfaceScalePercent != _settingsService.Current.InterfaceScalePercent)
                {
                    ShowTransientMessage(
                        Localize(AvaloniaStringKeys.InterfaceScaleRestartRequired),
                        NotificationSeverity.Information);
                }
                else
                {
                    ShowTransientMessage(
                        Localize(AvaloniaStringKeys.SettingsSavedAutomatically),
                        NotificationSeverity.Success);
                }
                SettingsSaved?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (result.IsFailed)
                TOTP.Core.Models.AppPreferencesMapper.ApplyTo(previous, _settingsService.Current);
            if (brandResult.IsFailed && _brandIconPackService is not null)
                SetField(ref _showIssuerLogo, _brandIconPackService.ShowIssuerLogo, nameof(ShowIssuerLogo));
            if (appearanceResult.IsFailed && _appearanceSettingsService is not null)
            {
                RestoreSelectedTheme();
                SetField(ref _useCompactAccountLayout, _appearanceSettingsService.UseCompactAccountLayout, nameof(UseCompactAccountLayout));
            }
            ShowTransientMessage(
                Localize(AvaloniaStringKeys.SettingsSaveFailed),
                NotificationSeverity.Error);
        }
        catch (Exception)
        {
            TOTP.Core.Models.AppPreferencesMapper.ApplyTo(previous, _settingsService.Current);
            if (_brandIconPackService is not null)
                SetField(ref _showIssuerLogo, _brandIconPackService.ShowIssuerLogo, nameof(ShowIssuerLogo));
            RestoreSelectedTheme();
            SetField(ref _useCompactAccountLayout, _appearanceSettingsService?.UseCompactAccountLayout ?? true, nameof(UseCompactAccountLayout));
            ShowTransientMessage(
                Localize(AvaloniaStringKeys.SettingsSaveFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            _isBusy = false;
            NotifyLogCommandsCanExecuteChanged();
            if (_saveRequested) QueueAutoSave();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_localization is not null)
            _localization.CultureChanged -= LocalizationCultureChanged;
        CancelAutoSaveDelay();
        SettingsNotification.Dispose();
        LogFolderNotification.Dispose();
        StorageLocations?.Dispose();
        if (SessionLog is not null) SessionLog.IsExpanded = false;
    }

    private void LocalizationCultureChanged(object? sender, EventArgs args)
    {
        if (_disposed || _localization is null) return;
        StorageLocations?.RefreshLanguage();
        About?.RefreshLanguage();
        SessionLog?.RefreshLanguage();
        var scalePercent = _selectedInterfaceScale?.Percent ?? _settingsService.Current.InterfaceScalePercent;
        _interfaceScales = CreateInterfaceScaleOptions();
        OnPropertyChanged(nameof(InterfaceScales));
        SetField(ref _selectedInterfaceScale,
            InterfaceScales.FirstOrDefault(option => option.Percent == scalePercent) ?? InterfaceScales[0],
            nameof(SelectedInterfaceScale));
        _logLevelOptions = CreateLogLevelOptions();
        OnPropertyChanged(nameof(LogLevelOptions));
        SetField(ref _selectedLogLevel, LogLevelOptions.FirstOrDefault(option => option.Level == MinimumLogLevel), nameof(SelectedLogLevel));
        SetField(
            ref _selectedLanguage,
            _localization.CurrentLanguage,
            nameof(SelectedLanguage));
        var preference = _selectedTheme?.Preference
            ?? _appearanceSettingsService?.ThemePreference
            ?? AppThemePreference.System;
        var selectedAutoLock = _selectedAutoLock?.Timeout
            ?? _settingsService.Current.IdleTimeout;
        _autoLockOptions = CreateAutoLockOptions(selectedAutoLock);
        OnPropertyChanged(nameof(AutoLockOptions));
        SetField(
            ref _selectedAutoLock,
            _autoLockOptions.First(option => option.Timeout == selectedAutoLock),
            nameof(SelectedAutoLock));
        var selectedClipboardLifetime = _selectedClipboardLifetime?.Seconds
            ?? TOTP.Core.Validation.ClipboardLifetimePolicy.NormalizeSeconds(
                _settingsService.Current.ClearClipboardSeconds);
        _clipboardLifetimeOptions = CreateClipboardLifetimeOptions();
        OnPropertyChanged(nameof(ClipboardLifetimeOptions));
        SetField(
            ref _selectedClipboardLifetime,
            FindClipboardLifetimeOption(selectedClipboardLifetime),
            nameof(SelectedClipboardLifetime));
        _themes = CreateThemeOptions();
        OnPropertyChanged(nameof(Themes));
        SetField(
            ref _selectedTheme,
            _themes.First(option => option.Preference == preference),
            nameof(SelectedTheme));
    }

    public async Task OpenLogFolderAsync()
    {
        if (_isBusy || _applicationPaths is null || _folderLauncher is null) return;
        _isBusy = true;
        NotifyLogCommandsCanExecuteChanged();
        try
        {
            var opened = await _folderLauncher.OpenFolderAsync(_applicationPaths.LogDirectory);
            if (opened.IsSuccess)
            {
                ShowTransientLogFolderMessage(
                    Localize(AvaloniaStringKeys.LogFolderOpened),
                    NotificationSeverity.Success);
            }
            else
            {
                ShowTransientLogFolderMessage(
                    Localize(AvaloniaStringKeys.LogFolderOpenFailed),
                    NotificationSeverity.Error);
            }
        }
        catch (Exception)
        {
            ShowTransientLogFolderMessage(
                Localize(AvaloniaStringKeys.LogFolderOpenFailedSafely),
                NotificationSeverity.Error);
        }
        finally
        {
            _isBusy = false;
            NotifyLogCommandsCanExecuteChanged();
        }
    }

    public async Task ReportOnGitHubAsync()
    {
        if (_isBusy || _gitHubIssueReporter is null) return;
        _isBusy = true;
        NotifyLogCommandsCanExecuteChanged();
        try
        {
            var opened = await _gitHubIssueReporter.OpenAsync();
            ShowTransientLogFolderMessage(Localize(opened ? AvaloniaStringKeys.GitHubReportOpened
                : AvaloniaStringKeys.GitHubReportFailed), opened ? NotificationSeverity.Success : NotificationSeverity.Error);
        }
        catch
        {
            ShowTransientLogFolderMessage(Localize(AvaloniaStringKeys.GitHubReportFailed), NotificationSeverity.Error);
        }
        finally
        {
            _isBusy = false;
            NotifyLogCommandsCanExecuteChanged();
        }
    }

    public async Task EmailDiagnosticLogAsync()
    {
        if (_isBusy || _applicationPaths is null || _diagnosticLogEmail is null) return;
        var sourcePath = TryGetCurrentLogFilePath();
        if (sourcePath is null)
        {
            ShowTransientLogFolderMessage(
                Localize(AvaloniaStringKeys.DiagnosticLogUnavailable),
                NotificationSeverity.Warning);
            return;
        }

        _isBusy = true;
        NotifyLogCommandsCanExecuteChanged();
        try
        {
            var attachmentName = $"otp-harbor-diagnostic-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.log";
            var result = await _diagnosticLogEmail.OpenDraftAsync(new DiagnosticLogEmailRequest(
                sourcePath,
                attachmentName,
                DiagnosticSupportContact.EmailAddress,
                Localize(AvaloniaStringKeys.DiagnosticLogEmailSubject),
                DiagnosticEmailBody.Format(
                    Localize(AvaloniaStringKeys.DiagnosticLogEmailBody),
                    Localize(AvaloniaStringKeys.DiagnosticSystemSummary),
                    Localize(AvaloniaStringKeys.DiagnosticDeviceSummary),
                    Localize(AvaloniaStringKeys.ThemeDark), Localize(AvaloniaStringKeys.ThemeLight),
                    MinimumLogLevel.ToString(), _diagnosticEnvironment,
                    _localization?.CurrentLanguage.CultureName ?? CultureInfo.CurrentUICulture.Name,
                    Localize(AvaloniaStringKeys.DiagnosticPortrait), Localize(AvaloniaStringKeys.DiagnosticLandscape)),
                Localize(AvaloniaStringKeys.EmailDiagnosticLog)));
            if (result.IsFailed)
            {
                ShowTransientLogFolderMessage(
                    Localize(AvaloniaStringKeys.DiagnosticLogEmailFailed),
                    NotificationSeverity.Error);
                return;
            }

            if (result.Value == DiagnosticLogEmailOutcome.ManualAttachmentRequired)
            {
                var opened = _folderLauncher is not null
                    ? await _folderLauncher.OpenFolderAsync(_applicationPaths.LogDirectory)
                    : FluentResults.Result.Fail("The log folder launcher is unavailable.");
                ShowTransientLogFolderMessage(
                    Localize(opened.IsSuccess
                        ? AvaloniaStringKeys.DiagnosticLogEmailManualAttachment
                        : AvaloniaStringKeys.DiagnosticLogEmailManualAttachmentFolderFailed),
                    opened.IsSuccess ? NotificationSeverity.Information : NotificationSeverity.Warning);
                return;
            }

            ShowTransientLogFolderMessage(
                Localize(AvaloniaStringKeys.DiagnosticLogEmailDraftOpened),
                NotificationSeverity.Success);
        }
        catch (Exception)
        {
            ShowTransientLogFolderMessage(
                Localize(AvaloniaStringKeys.DiagnosticLogEmailFailed),
                NotificationSeverity.Error);
        }
        finally
        {
            _isBusy = false;
            NotifyLogCommandsCanExecuteChanged();
        }
    }

    private string? TryGetCurrentLogFilePath()
    {
        try
        {
            var logDirectory = Path.GetFullPath(_applicationPaths!.LogDirectory);
            if (!Directory.Exists(logDirectory)) return null;
            var configuredName = Path.GetFileNameWithoutExtension(_applicationPaths.LogFilePath);
            var extension = Path.GetExtension(_applicationPaths.LogFilePath);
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

    private void NotifyLogCommandsCanExecuteChanged()
    {
        _openLogFolderCommand.NotifyCanExecuteChanged();
        _emailDiagnosticLogCommand.NotifyCanExecuteChanged();
        _reportOnGitHubCommand.NotifyCanExecuteChanged();
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void QueueAutoSave()
    {
        if (_isReloading || _disposed) return;

        _saveRequested = true;
        CancelAutoSaveDelay();
        var cts = new CancellationTokenSource();
        _autoSaveCts = cts;
        _ = SaveAfterDelayAsync(cts.Token);
    }

    private async Task SaveAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_autoSaveDelay, cancellationToken);
            await SaveAsync();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void CancelAutoSaveDelay()
    {
        var cts = _autoSaveCts;
        _autoSaveCts = null;
        if (cts is null) return;
        cts.Cancel();
        cts.Dispose();
    }

    private void ShowTransientMessage(string message, NotificationSeverity severity)
        => SettingsNotification.ShowTransient(message, severity);

    private void ShowTransientLogFolderMessage(string message, NotificationSeverity severity)
        => LogFolderNotification.ShowTransient(message, severity);

    private string Localize(string key) =>
        _localization?.GetString(key)
        ?? _fallbackLocalization.Get(key, CultureInfo.CurrentUICulture);

    private IReadOnlyList<InterfaceScaleOption> CreateInterfaceScaleOptions() =>
    [
        new(
            TOTP.Core.Models.AppSettings.DefaultInterfaceScalePercent,
            Localize(AvaloniaStringKeys.SystemInterfaceScale),
            AvaloniaStringKeys.SystemInterfaceScale),
        .. Enumerable.Range(4, 9).Select(index =>
        {
            var percent = index * 25;
            return new InterfaceScaleOption(percent, $"{percent}%");
        })
    ];

    private IReadOnlyList<AutoLockOption> CreateAutoLockOptions(TimeSpan currentTimeout)
    {
        var timeouts = new List<TimeSpan>
        {
            TimeSpan.Zero,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(2),
            TimeSpan.FromMinutes(3),
            TimeSpan.FromMinutes(4),
            TimeSpan.FromMinutes(5),
            AppSettings.DefaultIdleTimeout
        };
        if (!timeouts.Contains(currentTimeout)) timeouts.Add(currentTimeout);

        return timeouts
            .Distinct()
            .Order()
            .Select(timeout => new AutoLockOption(timeout, FormatAutoLockTimeout(timeout)))
            .ToArray();
    }

    private IReadOnlyList<ClipboardLifetimeOption> CreateClipboardLifetimeOptions() =>
        TOTP.Core.Validation.ClipboardLifetimePolicy.AllowedSeconds
            .Select(seconds => new ClipboardLifetimeOption(
                seconds,
                string.Format(
                    CultureInfo.CurrentUICulture,
                    Localize(AvaloniaStringKeys.AutoLockSecondsFormat),
                    seconds)))
            .ToArray();

    private ClipboardLifetimeOption FindClipboardLifetimeOption(int seconds)
    {
        var normalized = TOTP.Core.Validation.ClipboardLifetimePolicy.NormalizeSeconds(seconds);
        return _clipboardLifetimeOptions.First(option => option.Seconds == normalized);
    }

    private string FormatAutoLockTimeout(TimeSpan timeout)
    {
        if (timeout == TimeSpan.Zero) return Localize(AvaloniaStringKeys.AutoLockDisabled);
        if (timeout.TotalSeconds < 60)
        {
            return string.Format(
                CultureInfo.CurrentUICulture,
                Localize(AvaloniaStringKeys.AutoLockSecondsFormat),
                (int)timeout.TotalSeconds);
        }

        return string.Format(
            CultureInfo.CurrentUICulture,
            Localize(AvaloniaStringKeys.AutoLockMinutesFormat),
            (int)timeout.TotalMinutes);
    }

    private IReadOnlyList<LogLevelOption> CreateLogLevelOptions() => LogLevels.Select(level =>
        new LogLevelOption(level, Localize(level switch
        {
            AppLogLevel.Verbose => AvaloniaStringKeys.DiagnosticLogLevelVerbose,
            AppLogLevel.Debug => AvaloniaStringKeys.DiagnosticLogLevelDebug,
            AppLogLevel.Information => AvaloniaStringKeys.DiagnosticLogLevelInformation,
            AppLogLevel.Warning => AvaloniaStringKeys.DiagnosticLogLevelWarning,
            AppLogLevel.Error => AvaloniaStringKeys.DiagnosticLogLevelError,
            AppLogLevel.Fatal => AvaloniaStringKeys.DiagnosticLogLevelFatal,
            _ => AvaloniaStringKeys.DiagnosticValueUnavailable
        }))).ToArray();

    private IReadOnlyList<ThemeOption> CreateThemeOptions()
    {
        ThemeOption Create(AppThemePreference preference, string resourceKey) =>
            new(preference, Localize(resourceKey), resourceKey);

        return
        [
            Create(AppThemePreference.System, AvaloniaStringKeys.ThemeFollowSystem),
            Create(AppThemePreference.Dark, AvaloniaStringKeys.ThemeDark),
            Create(AppThemePreference.Light, AvaloniaStringKeys.ThemeLight)
        ];
    }

    private void RestoreSelectedTheme()
    {
        if (_appearanceSettingsService is null) return;
        SetField(
            ref _selectedTheme,
            Themes.First(option =>
                option.Preference == _appearanceSettingsService.ThemePreference),
            nameof(SelectedTheme));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public sealed record InterfaceScaleOption(int Percent, string Label, string? ResourceKey = null);
    public sealed record AutoLockOption(TimeSpan Timeout, string Label);
    public sealed record ClipboardLifetimeOption(int Seconds, string Label);
    public sealed record LogLevelOption(AppLogLevel Level, string Label);
    public sealed record ThemeOption(AppThemePreference Preference, string Label, string ResourceKey)
    {
        public TOTP.Avalonia.Shared.Controls.SymbolIconKind Icon => Preference switch
        {
            AppThemePreference.Dark => TOTP.Avalonia.Shared.Controls.SymbolIconKind.Moon,
            AppThemePreference.Light => TOTP.Avalonia.Shared.Controls.SymbolIconKind.Sun,
            _ => TOTP.Avalonia.Shared.Controls.SymbolIconKind.Monitor
        };
    }
}
