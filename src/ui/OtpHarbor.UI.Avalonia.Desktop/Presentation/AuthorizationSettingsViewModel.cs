using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Core.Enums;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed partial class AuthorizationSettingsViewModel : INotifyPropertyChanged, IDisposable
{
    private const string FlatpakAuthenticationHelpPage =
        "https://github.com/Legends/otp-harbor/blob/master/platforms/linux/packaging/flatpak/SYSTEM_AUTHENTICATION.md";
    private static readonly Uri FlatpakPolicyInstallationHelp = new(FlatpakAuthenticationHelpPage + "#install-the-policykit-action");
    private static readonly Uri FlatpakPolicyPermissionHelp = new(FlatpakAuthenticationHelpPage + "#allow-policykit-access");

    private readonly IAuthorizationService _authorization;
    private readonly IAvaloniaDialogService _dialogs;
    private readonly IAvaloniaLocalizationService _localization;
    private readonly IPasswordValidationService _passwordValidation;
    private readonly IPlatformQuickUnlock? _quickUnlock;
    private readonly AsyncCommand _refreshCommand;
    private readonly AsyncCommand _enableQuickUnlockCommand;
    private readonly AsyncCommand _usePasswordCommand;
    private readonly AsyncCommand _enablePinCommand;
    public ICommand EnablePinCommand => _enablePinCommand;
    public bool IsPinAvailable { get; private set; }
    public bool IsPinPreferred => _authorization.State.PreferredUnlockMethod == PreferredUnlockMethod.AppPin;
    public bool IsPasswordPreferred => !IsPinPreferred && !IsQuickUnlockEnabled;
    private readonly AsyncCommand _changePasswordCommand;
    private bool _isBusy;
    private bool _isQuickUnlockAvailable;
    private bool _isQuickUnlockEnabled;
    private bool _showQuickUnlockRetry;
    private PlatformQuickUnlockAvailability _quickUnlockAvailability;
    private string? _messageKey;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;
    private CancellationTokenSource? _unlockMethodChangeLifetime;
    private bool _disposed;

    public AuthorizationSettingsViewModel(
        IAuthorizationService authorization,
        IAvaloniaDialogService dialogs,
        IAvaloniaLocalizationService localization,
        IPasswordValidationService passwordValidation,
        TimeSpan? transientMessageDuration = null,
        ISettingsService? settingsService = null,
        IPlatformUnattendedUnlock? unattendedUnlock = null,
        IPlatformQuickUnlock? quickUnlock = null)
    {
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        Notification = new NotificationState(transientMessageDuration);
        _localization.CultureChanged += LocalizationCultureChanged;
        _passwordValidation = passwordValidation ?? throw new ArgumentNullException(nameof(passwordValidation));
        _quickUnlock = quickUnlock;
        _refreshCommand = new AsyncCommand(RefreshAsync, () => !_disposed && !IsBusy);
        _enableQuickUnlockCommand = new AsyncCommand(
            EnableQuickUnlockAsync,
            () => CanChangeUnlockMethod && IsQuickUnlockAvailable);
        _enablePinCommand = new AsyncCommand(() => EnableMethodAsync(PreferredUnlockMethod.AppPin),
            () => CanChangeUnlockMethod && IsPinAvailable);
        _usePasswordCommand = new AsyncCommand(
            UsePasswordAsync,
            () => CanChangeUnlockMethod);
        _changePasswordCommand = new AsyncCommand(ChangePasswordAsync, () => CanEditPassword && IsPasswordEditorOpen);
        _beginPasswordChangeCommand = new AsyncCommand(BeginPasswordChangeAsync, () => CanEditPassword && !IsPasswordEditorOpen);
        _cancelPasswordChangeCommand = new AsyncCommand(CancelPasswordChangeAsync, () => !_disposed && !IsBusy && IsPasswordEditorOpen);
        _settingsService = settingsService;
        _unattendedUnlock = unattendedUnlock;
        _toggleAppLockCommand = new AsyncCommand(ToggleAppLockAsync, () =>
            CanToggleAppLock && (!IsAppLockEnabled || IsUnattendedUnlockAvailable));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand RefreshCommand => _refreshCommand;
    public ICommand EnableQuickUnlockCommand => _enableQuickUnlockCommand;
    public ICommand UsePasswordCommand => _usePasswordCommand;
    public ICommand ChangePasswordCommand => _changePasswordCommand;

    public string NewPassword
    {
        get => _newPassword;
        set
        {
            if (!SetField(ref _newPassword, value ?? string.Empty)) return;
            Notification.Clear();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PasswordLengthProgress)));
        }
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set
        {
            if (!SetField(ref _confirmPassword, value ?? string.Empty)) return;
            Notification.Clear();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetField(ref _isBusy, value)) return;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPasswordEditorEnabled)));
            NotifyCommands();
        }
    }

    public bool IsQuickUnlockAvailable
    {
        get => _isQuickUnlockAvailable;
        private set
        {
            if (!SetField(ref _isQuickUnlockAvailable, value)) return;
            _enableQuickUnlockCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsQuickUnlockEnabled
    {
        get => _isQuickUnlockEnabled;
        private set
        {
            if (!SetField(ref _isQuickUnlockEnabled, value)) return;
            _enableQuickUnlockCommand.NotifyCanExecuteChanged();
            _usePasswordCommand.NotifyCanExecuteChanged();
        }
    }

    public bool ShowQuickUnlockRetry
    {
        get => _showQuickUnlockRetry;
        private set => SetField(ref _showQuickUnlockRetry, value);
    }

    public NotificationState Notification { get; }
    public string Message => Notification.Text;
    public NotificationSeverity MessageSeverity => Notification.Severity;
    public string QuickUnlockUnavailableText => _localization.GetString(QuickUnlockUnavailableKey);

    public bool ShowFlatpakAuthenticationSetup => FlatpakAuthenticationSetupUri is not null;

    public Uri? FlatpakAuthenticationSetupUri => _quickUnlockAvailability switch
    {
        PlatformQuickUnlockAvailability.SandboxPermissionMissing => FlatpakPolicyPermissionHelp,
        PlatformQuickUnlockAvailability.HostAuthenticationPolicyMissing => FlatpakPolicyInstallationHelp,
        _ => null
    };

    private string QuickUnlockUnavailableKey => _quickUnlockAvailability switch
    {
        PlatformQuickUnlockAvailability.SandboxPermissionMissing => AvaloniaStringKeys.FlatpakPolicyKitPermissionMissing,
        PlatformQuickUnlockAvailability.HostAuthenticationPolicyMissing => AvaloniaStringKeys.FlatpakPolicyKitActionMissing,
        _ => OperatingSystem.IsLinux()
            ? AvaloniaStringKeys.LinuxQuickUnlockUnavailable
            : AvaloniaStringKeys.QuickUnlockUnavailable
    };

    public async Task RefreshAsync()
    {
        if (_disposed || IsBusy) return;
        IsBusy = true;
        ShowQuickUnlockRetry = false;
        try
        {
            await RefreshAppLockAvailabilityAsync();
            IsPinAvailable = await _authorization.IsUnlockMethodAvailableAsync(PreferredUnlockMethod.AppPin);
            PropertyChanged?.Invoke(this, new(nameof(IsPinAvailable)));
            IsQuickUnlockEnabled = IsQuickUnlockPreferred();
            var availability = _quickUnlock is not null
                ? await _quickUnlock.GetAvailabilityAsync()
                : await _authorization.IsHelloAvailableAsync()
                    ? PlatformQuickUnlockAvailability.Available
                    : PlatformQuickUnlockAvailability.Unknown;
            if (_disposed) return;
            SetQuickUnlockAvailability(availability);
            _messageKey = null;
            Notification.Clear();
        }
        catch (Exception)
        {
            SetQuickUnlockAvailability(PlatformQuickUnlockAvailability.Unknown);
            ShowQuickUnlockRetry = true;
            SetMessage(QuickUnlockUnavailableKey, NotificationSeverity.Warning);
        }
        finally
        {
            IsBusy = false;
            NotifyAppLockState();
        }
    }

    private void SetQuickUnlockAvailability(PlatformQuickUnlockAvailability availability)
    {
        _quickUnlockAvailability = availability;
        IsQuickUnlockAvailable = availability == PlatformQuickUnlockAvailability.Available;
        PropertyChanged?.Invoke(this, new(nameof(QuickUnlockUnavailableText)));
        PropertyChanged?.Invoke(this, new(nameof(FlatpakAuthenticationSetupUri)));
        PropertyChanged?.Invoke(this, new(nameof(ShowFlatpakAuthenticationSetup)));
    }

    public Task EnableQuickUnlockAsync() => EnableMethodAsync(PreferredUnlockMethod.PlatformQuickUnlock);

    private async Task EnableMethodAsync(PreferredUnlockMethod method)
    {
        if (!CanChangeUnlockMethod || (method == PreferredUnlockMethod.AppPin
            ? !IsPinAvailable || IsPinPreferred : !IsQuickUnlockAvailable || IsQuickUnlockEnabled)) return;
        IsBusy = true;
        try
        {
            var selected = await ChangePreferredUnlockMethodAsync(method);
            if (selected is null || _disposed || !_authorization.State.IsUnlocked) return;
            if (selected == AuthorizationResult.Cancelled)
            {
                SetMessage(AvaloniaStringKeys.QuickUnlockEnrollmentCancelled, NotificationSeverity.Information);
                return;
            }

            if (selected == AuthorizationResult.Success)
            {
                IsQuickUnlockEnabled = IsQuickUnlockPreferred();
                SetMessage(AvaloniaStringKeys.QuickUnlockEnabled, NotificationSeverity.Success);
                return;
            }

            var messageKey = selected is not (AuthorizationResult.NotAvailable or AuthorizationResult.DisabledByPolicy)
                ? AvaloniaStringKeys.QuickUnlockEnrollmentFailed
                : method == PreferredUnlockMethod.AppPin ? AvaloniaStringKeys.QuickUnlockUnavailable : QuickUnlockUnavailableKey;
            SetMessage(messageKey, NotificationSeverity.Error);
        }
        catch (Exception)
        {
            SetMessage(AvaloniaStringKeys.QuickUnlockEnrollmentFailed, NotificationSeverity.Error);
        }
        finally
        {
            IsBusy = false;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsQuickUnlockEnabled)));
        }
    }

    public async Task UsePasswordAsync()
    {
        if (!CanChangeUnlockMethod || IsPasswordPreferred) return;
        IsBusy = true;
        try
        {
            var selected = await ChangePreferredUnlockMethodAsync(PreferredUnlockMethod.Password);
            if (selected is null || _disposed || !_authorization.State.IsUnlocked) return;
            if (selected == AuthorizationResult.Cancelled)
            {
                SetMessage(AvaloniaStringKeys.PasswordPreferenceUnchanged, NotificationSeverity.Information);
                return;
            }

            if (selected == AuthorizationResult.Success)
            {
                IsQuickUnlockEnabled = IsQuickUnlockPreferred();
                SetMessage(AvaloniaStringKeys.PasswordPreferred, NotificationSeverity.Success);
                return;
            }

            SetMessage(AvaloniaStringKeys.PasswordPreferenceFailed, NotificationSeverity.Error);
        }
        catch (Exception)
        {
            SetMessage(AvaloniaStringKeys.PasswordPreferenceFailed, NotificationSeverity.Error);
        }
        finally
        {
            IsBusy = false;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsQuickUnlockEnabled)));
        }
    }

    public async Task ChangePasswordAsync()
    {
        if (!CanEditPassword || !IsPasswordEditorOpen) return;

        var currentPassword = CurrentPassword;
        var newPassword = NewPassword;
        var confirmation = ConfirmPassword;
        ClearPasswordFields();
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword) || string.IsNullOrWhiteSpace(confirmation))
        {
            SetMessage(AvaloniaStringKeys.PasswordRequired, NotificationSeverity.Error);
            return;
        }

        if (newPassword.Length < _passwordValidation.MinimumLength)
        {
            Notification.ShowTransient(
                string.Format(
                    _localization.GetString(AvaloniaStringKeys.PasswordMinimumLength),
                    _passwordValidation.MinimumLength),
                NotificationSeverity.Error);
            return;
        }

        if (!string.Equals(newPassword, confirmation, StringComparison.Ordinal))
        {
            SetMessage(AvaloniaStringKeys.PasswordMismatch, NotificationSeverity.Error);
            return;
        }

        IsBusy = true;
        var sessionLocked = !_authorization.State.IsUnlocked;
        void TrackSessionLock(object? sender, EventArgs args)
        {
            if (!_authorization.State.IsUnlocked) sessionLocked = true;
        }
        _authorization.State.Changed += TrackSessionLock;
        try
        {
            if (!_authorization.State.IsUnlocked) sessionLocked = true;
            if (_disposed || sessionLocked || !IsPasswordEditorOpen) return;
            var changed = await _authorization.ChangePasswordAsync(currentPassword, newPassword);
            // Rotation can finish after a session lock; it must not leave the session reopened.
            if (sessionLocked)
            {
                return;
            }
            if (_disposed || !_authorization.State.IsUnlocked) return;
            if (changed == AuthorizationResult.Success) IsPasswordEditorOpen = false;
            SetMessage(
                changed == AuthorizationResult.Success
                    ? AvaloniaStringKeys.PasswordChanged
                    : changed == AuthorizationResult.InvalidCredentials
                        ? AvaloniaStringKeys.PasswordVerificationFailed
                        : AvaloniaStringKeys.PasswordChangeFailed,
                changed == AuthorizationResult.Success
                    ? NotificationSeverity.Success
                    : NotificationSeverity.Error);
        }
        catch (Exception)
        {
            SetMessage(AvaloniaStringKeys.PasswordChangeFailed, NotificationSeverity.Error);
        }
        finally
        {
            _authorization.State.Changed -= TrackSessionLock;
            if (sessionLocked) _authorization.Lock();
            currentPassword = string.Empty;
            newPassword = string.Empty;
            confirmation = string.Empty;
            IsBusy = false;
        }
    }

    public void ClearSensitiveInputs()
    {
        _unlockMethodChangeLifetime?.Cancel();
        ClearPasswordFields();
        IsPasswordEditorOpen = false;
    }

    private bool CanChangeUnlockMethod => !_disposed && !IsBusy && _authorization.State.IsUnlocked && IsAppLockEnabled;

    private async Task<AuthorizationResult?> ChangePreferredUnlockMethodAsync(PreferredUnlockMethod requested)
    {
        using var operation = new CancellationTokenSource();
        _unlockMethodChangeLifetime = operation;
        var state = _authorization.State;
        state.Changed += AuthorizationStateChanged;
        string? password = null;
        try
        {
            var current = _authorization.State.PreferredUnlockMethod;
            if (current is PreferredUnlockMethod.PlatformQuickUnlock or PreferredUnlockMethod.PlatformDeviceCredential)
            {
                var result = await _authorization.ConfigureUnlockMethodWithPlatformAsync(requested, current, operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (_disposed || !_authorization.State.IsUnlocked) return AuthorizationResult.Cancelled;
                if (result is not (AuthorizationResult.PasswordRequired or AuthorizationResult.NotAvailable
                    or AuthorizationResult.DisabledByPolicy)) return result;
            }

            password = await _dialogs.PromptForPasswordAsync(requested == PreferredUnlockMethod.Password
                ? CreateVerificationRequest() : CreateRecoveryPasswordRequest() with
                { Title = requested == PreferredUnlockMethod.AppPin ? _localization.GetString(AvaloniaStringKeys.AppPinTitle) : QuickUnlockTitle }, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (password is null || _disposed || !_authorization.State.IsUnlocked) return AuthorizationResult.Cancelled;
            var changed = requested == PreferredUnlockMethod.PlatformQuickUnlock
                ? await _authorization.ConfigureHelloAsync(password)
                : await _authorization.ConfigureUnlockMethodAsync(requested, password);
            operation.Token.ThrowIfCancellationRequested();
            return changed;
        }
        catch (Exception) when (operation.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            password = null;
            state.Changed -= AuthorizationStateChanged;
            _unlockMethodChangeLifetime = null;
        }
    }

    private void AuthorizationStateChanged(object? sender, EventArgs args)
    {
        if (!_authorization.State.IsUnlocked) _unlockMethodChangeLifetime?.Cancel();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _unlockMethodChangeLifetime?.Cancel();
        _localization.CultureChanged -= LocalizationCultureChanged;
        ClearSensitiveInputs();
        Notification.Dispose();
    }

    private PasswordDialogRequest CreateRecoveryPasswordRequest() => new(
        QuickUnlockTitle,
        _localization.GetString(AvaloniaStringKeys.QuickUnlockRecoveryPrompt),
        _localization.GetString(AvaloniaStringKeys.Enable),
        _localization.GetString(AvaloniaStringKeys.Cancel),
        _localization.GetString(AvaloniaStringKeys.PasswordRequired),
        _localization.GetString(AvaloniaStringKeys.PasswordVerificationFailed));

    private PasswordDialogRequest CreateVerificationRequest() => new(
        _localization.GetString(AvaloniaStringKeys.UsePasswordAtStartup),
        _localization.GetString(AvaloniaStringKeys.PasswordPreferencePrompt),
        _localization.GetString(AvaloniaStringKeys.Confirm),
        _localization.GetString(AvaloniaStringKeys.Cancel),
        _localization.GetString(AvaloniaStringKeys.PasswordRequired),
        _localization.GetString(AvaloniaStringKeys.PasswordVerificationFailed),
        async (candidate, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await _authorization.TryUnlockWithPasswordAsync(candidate);
            cancellationToken.ThrowIfCancellationRequested();
            return result == AuthorizationResult.Success ? null
                : _localization.GetString(AvaloniaStringKeys.PasswordVerificationFailed);
        });

    private bool IsQuickUnlockPreferred() =>
        (IsAppLockEnabled ? _authorization.State.PreferredUnlockMethod
            : _settingsService?.Current.PreferredUnlockMethod) is PreferredUnlockMethod.PlatformQuickUnlock
            or PreferredUnlockMethod.PlatformDeviceCredential;

    private void SetMessage(string key, NotificationSeverity severity)
    {
        if (_disposed) return;
        _messageKey = key;
        Notification.ShowForSeverity(_localization.GetString(key), severity);
    }

    private void LocalizationCultureChanged(object? sender, EventArgs e)
    {
        NotifyAppLockState();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PasswordMinimumLengthHelp)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuickUnlockTitle)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuickUnlockOptionHelp)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuickUnlockUnavailableText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuickUnlockRecoveryNoticeText)));
        if (_messageKey is not null && Notification.HasMessage)
            Notification.ShowForSeverity(_localization.GetString(_messageKey), Notification.Severity);
    }

    private void NotifyCommands()
    {
        _refreshCommand.NotifyCanExecuteChanged();
        _enableQuickUnlockCommand.NotifyCanExecuteChanged();
        _usePasswordCommand.NotifyCanExecuteChanged();
        _changePasswordCommand.NotifyCanExecuteChanged();
        _beginPasswordChangeCommand.NotifyCanExecuteChanged();
        _cancelPasswordChangeCommand.NotifyCanExecuteChanged();
        _toggleAppLockCommand.NotifyCanExecuteChanged();
        _enablePinCommand.NotifyCanExecuteChanged();
        PropertyChanged?.Invoke(this, new(nameof(IsPinPreferred)));
        PropertyChanged?.Invoke(this, new(nameof(IsPasswordPreferred)));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
