using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using TOTP.Core.Enums;
using TOTP.Core.Backup;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;

namespace TOTP.Infrastructure.Security;

/// <summary>
/// Desktop-facing authorization facade backed exclusively by the portable v2
/// envelope and preferences contracts.
/// </summary>
public sealed partial class PortableAuthorizationService : IAuthorizationService
{
    private readonly ISettingsService _settingsService;
    private readonly IAuthorizationEnvelopeSession _session;
    private readonly IAuthorizationEnvelopePasswordLifecycle _passwordLifecycle;
    private readonly IPlatformQuickUnlockEnrollment _quickUnlockEnrollment;
    private readonly IPlatformUnattendedUnlockEnrollment _unattendedUnlockEnrollment;
    private readonly IPlatformQuickUnlock _platformQuickUnlock;
    private readonly IPasswordValidationService _passwordValidation;
    private readonly ISecurityContext _securityContext;
    private readonly ILogger<PortableAuthorizationService> _logger;
    private readonly IAutomaticBackupCoordinator? _automaticBackup;

    public PortableAuthorizationService(
        ISettingsService settingsService,
        IAuthorizationEnvelopeSession session,
        IAuthorizationEnvelopePasswordLifecycle passwordLifecycle,
        IPlatformQuickUnlockEnrollment quickUnlockEnrollment,
        IPlatformQuickUnlock platformQuickUnlock,
        IPasswordValidationService passwordValidation,
        ISecurityContext securityContext,
        AuthorizationState state,
        ILogger<PortableAuthorizationService> logger,
        IPlatformUnattendedUnlockEnrollment? unattendedUnlockEnrollment = null,
        IAutomaticBackupCoordinator? automaticBackup = null,
        IEnumerable<IPlatformQuickUnlock>? platformQuickUnlockMethods = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _passwordLifecycle = passwordLifecycle ?? throw new ArgumentNullException(nameof(passwordLifecycle));
        _quickUnlockEnrollment = quickUnlockEnrollment ?? throw new ArgumentNullException(nameof(quickUnlockEnrollment));
        _unattendedUnlockEnrollment = unattendedUnlockEnrollment
            ?? new UnavailableUnattendedUnlockEnrollment();
        _platformQuickUnlock = platformQuickUnlock ?? throw new ArgumentNullException(nameof(platformQuickUnlock));
        _passwordValidation = passwordValidation ?? throw new ArgumentNullException(nameof(passwordValidation));
        _securityContext = securityContext ?? throw new ArgumentNullException(nameof(securityContext));
        State = state ?? throw new ArgumentNullException(nameof(state));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _automaticBackup = automaticBackup;
        _sensitiveAuthorizationAdapters = platformQuickUnlockMethods?.ToArray() ?? [platformQuickUnlock];
    }

    public AuthorizationState State { get; }

    public async Task InitializeAsync()
    {
        PinAdapter?.ForgetSession();
        Interlocked.Exchange(ref _initialQuickUnlockSetupPending, 0);
        var initialized = await _session.InitializeAsync();
        if (initialized.IsFailed)
        {
            _logger.LogError("Portable authorization session initialization failed.");
            State.SetConfiguration(false, PreferredUnlockMethod.Password);
            return;
        }

        ApplySessionState();
        _logger.LogDebug("Portable authorization initialized. Configured: {IsConfigured}.", State.IsConfigured);
    }

    public async Task<bool> IsHelloAvailableAsync() =>
        await _platformQuickUnlock.GetAvailabilityAsync() == PlatformQuickUnlockAvailability.Available;

    public async Task<bool> IsUnlockMethodAvailableAsync(
        PreferredUnlockMethod unlockMethod) => unlockMethod switch
        {
            PreferredUnlockMethod.Password => true,
            PreferredUnlockMethod.PlatformQuickUnlock or
                PreferredUnlockMethod.PlatformDeviceCredential or PreferredUnlockMethod.AppPin =>
                await _quickUnlockEnrollment.GetAvailabilityAsync(unlockMethod)
                    == PlatformQuickUnlockAvailability.Available,
            _ => false
        };

    public Task<AuthorizationResult> TryUnlockOnStartupAsync() =>
        TryUnlockOnStartupAsync(CancellationToken.None);

    public async Task<AuthorizationResult> TryUnlockOnStartupAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!State.IsConfigured) return AuthorizationResult.NotConfigured;

        if (!_settingsService.Current.AppLockEnabled)
        {
            if (!_session.State.HasUnattendedUnlock)
                return AuthorizationResult.PasswordRequired;

            var unattendedResult = await TryUnlockWithHelloAsync(ct);
            if (unattendedResult != AuthorizationResult.Success)
                await SetAppLockEnabledAsync(true, string.Empty);
            return unattendedResult;
        }

        if (State.PreferredUnlockMethod == PreferredUnlockMethod.AppPin)
            return AuthorizationResult.PasswordRequired;
        return (State.PreferredUnlockMethod is PreferredUnlockMethod.PlatformQuickUnlock
            or PreferredUnlockMethod.PlatformDeviceCredential)
            && _session.State.HasQuickUnlock
                ? await TryUnlockWithHelloAsync(ct)
                : AuthorizationResult.PasswordRequired;
    }

    public async Task<AuthorizationResult> TryUnlockWithPasswordAsync(string password)
    {
        var result = await _session.TryUnlockWithPasswordAsync(password);
        return CompletePasswordUnlock(result);
    }

    public async Task<AuthorizationResult> TryUnlockWithPasswordAsync(string password, CancellationToken cancellationToken)
    {
        var result = await _session.TryUnlockWithPasswordAsync(password, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return CompletePasswordUnlock(result);
    }

    private ISessionPinUnlock? PinAdapter => _sensitiveAuthorizationAdapters.OfType<ISessionPinUnlock>().FirstOrDefault();

    private AuthorizationResult CompletePasswordUnlock(FluentResults.Result<AuthorizationResult> result)
    {
        var outcome = CompleteUnlock(result, projectPasswordFallback: false);
        if (outcome == AuthorizationResult.Success && _settingsService.Current.PreferredUnlockMethod == PreferredUnlockMethod.AppPin
            && PinAdapter is { } pin)
        {
            var key = _securityContext.GetDekCopy();
            try { pin.ArmAfterFullUnlock(key); }
            finally { CryptographicOperations.ZeroMemory(key); }
            ApplySessionState();
        }
        return outcome;
    }

    public Task<AuthorizationResult> TryUnlockWithHelloAsync() =>
        TryUnlockWithHelloAsync(CancellationToken.None);

    public async Task<AuthorizationResult> TryUnlockWithHelloAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_session.State.PlatformUnlockMethod == PreferredUnlockMethod.AppPin &&
            (!_settingsService.Current.AppLockEnabled || State.IsUnlocked ||
             State.PreferredUnlockMethod != PreferredUnlockMethod.AppPin))
            return AuthorizationResult.PasswordRequired;
        var result = await _session.TryUnlockWithPlatformAsync(ct);
        return CompleteUnlock(result, projectPasswordFallback: true);
    }

    public async Task<AuthorizationResult> ConfigurePasswordAsync(
        string password,
        string confirmPassword)
    {
        if (!_passwordValidation.IsValidNewWithConfirmation(password, confirmPassword))
            return AuthorizationResult.InvalidCredentials;

        var configured = await _passwordLifecycle.ConfigureAsync(password);
        if (configured.IsFailed)
            return MapPasswordLifecycleFailure(configured);

        using var vaultKey = configured.Value;
        if (!await RefreshSessionAsync()) return AuthorizationResult.Failed;

        var previousPreference = _settingsService.Current.PreferredUnlockMethod;
        _settingsService.Current.PreferredUnlockMethod = PreferredUnlockMethod.Password;
        var saved = await _settingsService.SaveAsync();
        if (saved.IsFailed)
        {
            _settingsService.Current.PreferredUnlockMethod = previousPreference;
            ApplySessionState();
            return AuthorizationResult.Failed;
        }

        if (!ActivateContext(vaultKey)) return AuthorizationResult.Failed;
        ApplySessionState();
        State.Unlock();
        Interlocked.Exchange(ref _initialQuickUnlockSetupPending, 1);
        _automaticBackup?.RequestBackup();
        return AuthorizationResult.Success;
    }

    public Task<AuthorizationResult> ConfigureHelloAsync() =>
        Task.FromResult(AuthorizationResult.PasswordRequired);

    public async Task<AuthorizationResult> ConfigureHelloAsync(string recoveryPassword)
        => await ConfigureUnlockMethodAsync(
            PreferredUnlockMethod.PlatformQuickUnlock,
            recoveryPassword);

    public async Task<AuthorizationResult> ConfigureUnlockMethodAsync(
        PreferredUnlockMethod unlockMethod,
        string recoveryPassword)
    {
        if (unlockMethod == PreferredUnlockMethod.Password)
        {
            var verified = await TryUnlockWithPasswordAsync(recoveryPassword);
            return verified == AuthorizationResult.Success
                ? await SetGateAsync(AuthorizationGateKind.Password)
                : verified;
        }
        if (unlockMethod is not PreferredUnlockMethod.PlatformQuickUnlock
            and not PreferredUnlockMethod.PlatformDeviceCredential and not PreferredUnlockMethod.AppPin)
        {
            return AuthorizationResult.Failed;
        }

        var enrolled = unlockMethod == PreferredUnlockMethod.PlatformQuickUnlock
            ? await _quickUnlockEnrollment.EnableAsync(recoveryPassword)
            : await _quickUnlockEnrollment.EnableAsync(recoveryPassword, unlockMethod);
        if (enrolled.IsFailed)
            return MapEnrollmentFailure(enrolled);

        if (!await RefreshSessionAsync()) return AuthorizationResult.Failed;

        var previousPreference = _settingsService.Current.PreferredUnlockMethod;
        _settingsService.Current.PreferredUnlockMethod = unlockMethod;
        var saved = await _settingsService.SaveAsync();
        if (saved.IsFailed)
        {
            _settingsService.Current.PreferredUnlockMethod = previousPreference;
            ApplySessionState();
            return AuthorizationResult.Failed;
        }

        ApplySessionState();
        return AuthorizationResult.Success;
    }

    public async Task<AuthorizationResult> SetGateAsync(AuthorizationGateKind gate)
    {
        if (!State.IsConfigured) return AuthorizationResult.NotConfigured;

        var preference = gate switch
        {
            AuthorizationGateKind.Password => PreferredUnlockMethod.Password,
            AuthorizationGateKind.Hello when _session.State.HasQuickUnlock =>
                PreferredUnlockMethod.PlatformQuickUnlock,
            AuthorizationGateKind.DeviceCredential when _session.State.HasQuickUnlock =>
                PreferredUnlockMethod.PlatformDeviceCredential,
            AuthorizationGateKind.Hello => (PreferredUnlockMethod?)null,
            AuthorizationGateKind.DeviceCredential => (PreferredUnlockMethod?)null,
            _ => null
        };
        if (preference is null)
        {
            return gate is AuthorizationGateKind.Hello
                or AuthorizationGateKind.DeviceCredential
                ? AuthorizationResult.PasswordRequired
                : AuthorizationResult.Failed;
        }

        var previousPreference = _settingsService.Current.PreferredUnlockMethod;
        _settingsService.Current.PreferredUnlockMethod = preference.Value;
        var saved = await _settingsService.SaveAsync();
        if (saved.IsFailed)
        {
            _settingsService.Current.PreferredUnlockMethod = previousPreference;
            return AuthorizationResult.Failed;
        }

        ApplySessionState();
        return AuthorizationResult.Success;
    }

    public async Task<AuthorizationResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword)
    {
        if (!_passwordValidation.IsValidNew(newPassword))
            return AuthorizationResult.InvalidCredentials;

        var changed = await _passwordLifecycle.ChangePasswordAsync(currentPassword, newPassword);
        if (changed.IsFailed)
            return MapPasswordLifecycleFailure(changed);

        using var vaultKey = changed.Value;
        if (!await RefreshSessionAsync()) return AuthorizationResult.Failed;
        if (!ActivateContext(vaultKey)) return AuthorizationResult.Failed;

        ApplySessionState();
        State.Unlock();
        _automaticBackup?.RequestBackup();
        return AuthorizationResult.Success;
    }

    public Task<AuthorizationResult> SetAppLockEnabledAsync(
        bool enabled, string recoveryPassword, CancellationToken cancellationToken) =>
        SetAppLockEnabledCoreAsync(enabled, recoveryPassword, null, cancellationToken);

    public Task<AuthorizationResult> SetAppLockEnabledAsync(
        bool enabled,
        string recoveryPassword) =>
        SetAppLockEnabledCoreAsync(enabled, recoveryPassword, null, CancellationToken.None);

    private async Task<AuthorizationResult> SetAppLockEnabledCoreAsync(
        bool enabled, string recoveryPassword, ReadOnlyMemory<byte>? authenticatedKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!State.IsConfigured) return AuthorizationResult.NotConfigured;
        if (_settingsService.Current.AppLockEnabled == enabled)
        {
            if (!enabled) return AuthorizationResult.Success;

            var preferred = _settingsService.Current.PreferredUnlockMethod;
            return preferred is PreferredUnlockMethod.PlatformQuickUnlock
                    or PreferredUnlockMethod.PlatformDeviceCredential or PreferredUnlockMethod.AppPin
                && !_session.State.HasQuickUnlock
                ? authenticatedKey.HasValue
                    ? await ConfigureUnlockMethodFromAuthenticatedKeyAsync(preferred, authenticatedKey.Value, cancellationToken)
                    : string.IsNullOrWhiteSpace(recoveryPassword)
                    ? AuthorizationResult.InvalidCredentials
                    : await ConfigureUnlockMethodAsync(preferred, recoveryPassword)
                : AuthorizationResult.Success;
        }

        if (!enabled)
        {
            var enrolled = authenticatedKey.HasValue
                ? await _unattendedUnlockEnrollment.EnableWithAuthenticatedKeyAsync(authenticatedKey.Value, cancellationToken)
                : await _unattendedUnlockEnrollment.EnableAsync(recoveryPassword, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (enrolled.IsFailed) return MapEnrollmentFailure(enrolled);

            _settingsService.Current.AppLockEnabled = false;
            var saved = await _settingsService.SaveAsync();
            if (saved.IsFailed)
            {
                _settingsService.Current.AppLockEnabled = true;
                var previousPin = _settingsService.Current.PreferredUnlockMethod == PreferredUnlockMethod.AppPin
                    && !string.IsNullOrWhiteSpace(recoveryPassword)
                    ? await _unattendedUnlockEnrollment.RestorePinAsync(recoveryPassword)
                    : FluentResults.Result.Ok<SensitiveBuffer?>(null);
                using var restoredKey = previousPin.IsSuccess ? previousPin.Value : null;
                if (restoredKey is null) await _unattendedUnlockEnrollment.DisableAsync();
                await RefreshSessionAsync();
                ApplySessionState();
                if (restoredKey is not null && State.IsUnlocked) PinAdapter?.ArmAfterFullUnlock(restoredKey.Memory.Span);
                return AuthorizationResult.Failed;
            }

            if (!await RefreshSessionAsync()) return AuthorizationResult.Failed;
            ApplySessionState();
            return AuthorizationResult.Success;
        }

        var restoredPreference = _settingsService.Current.PreferredUnlockMethod;
        var pinRestoration = restoredPreference == PreferredUnlockMethod.AppPin
            && _session.State.HasUnattendedUnlock && !string.IsNullOrWhiteSpace(recoveryPassword)
            ? await _unattendedUnlockEnrollment.RestorePinAsync(recoveryPassword, cancellationToken)
            : FluentResults.Result.Ok<SensitiveBuffer?>(null);
        if (pinRestoration.IsFailed)
            return MapEnrollmentFailure(pinRestoration.ToResult());
        using var restoredPinKey = pinRestoration.Value;

        // Remove unattended access before saving the enabled preference.
        if (restoredPinKey is null)
        {
            var disabled = await _unattendedUnlockEnrollment.DisableAsync(cancellationToken);
            if (disabled.IsFailed) return AuthorizationResult.Failed;
        }

        _settingsService.Current.AppLockEnabled = true;
        var preferenceSaved = await _settingsService.SaveAsync();
        if (preferenceSaved.IsFailed)
        {
            // Fail closed in memory even when persistence is unavailable. The
            // unattended wrapper is already gone, so the next startup also
            // falls back to the password gate.
            if (restoredPinKey is not null) await RefreshSessionAsync();
            ApplySessionState();
            return AuthorizationResult.Failed;
        }

        if (!await RefreshSessionAsync()) return AuthorizationResult.Failed;
        ApplySessionState();
        if (restoredPinKey is not null)
        {
            if (State.IsUnlocked) PinAdapter?.ArmAfterFullUnlock(restoredPinKey.Memory.Span);
            return AuthorizationResult.Success;
        }

        if (restoredPreference is PreferredUnlockMethod.PlatformQuickUnlock
            or PreferredUnlockMethod.PlatformDeviceCredential or PreferredUnlockMethod.AppPin)
        {
            return authenticatedKey.HasValue
                ? await ConfigureUnlockMethodFromAuthenticatedKeyAsync(restoredPreference, authenticatedKey.Value, cancellationToken)
                : string.IsNullOrWhiteSpace(recoveryPassword)
                ? AuthorizationResult.InvalidCredentials
                : await ConfigureUnlockMethodAsync(restoredPreference, recoveryPassword);
        }

        return AuthorizationResult.Success;
    }

    public void Logout()
    {
        PinAdapter?.ForgetSession();
        Lock();
    }

    public void Lock()
    {
        Interlocked.Increment(ref _sensitiveAuthorizationGeneration);
        Interlocked.Exchange(ref _initialQuickUnlockSetupPending, 0);
        var wasUnlocked = State.IsUnlocked;
        _securityContext.Lock();
        State.Lock();
        CancelSensitiveAuthorizations();
        if (wasUnlocked) _logger.LogInformation("Vault locked.");
    }

    private AuthorizationResult CompleteUnlock(
        FluentResults.Result<AuthorizationResult> result,
        bool projectPasswordFallback)
    {
        if (result.IsFailed)
        {
            _logger.LogError("Portable authorization unlock failed.");
            return AuthorizationResult.Failed;
        }

        if (result.Value == AuthorizationResult.Success)
        {
            State.Unlock();
        }
        else if (projectPasswordFallback && (result.Value == AuthorizationResult.PasswordRequired
            || (result.Value == AuthorizationResult.TooManyAttempts && State.PreferredUnlockMethod == PreferredUnlockMethod.AppPin)))
        {
            State.SetConfiguration(State.IsConfigured, PreferredUnlockMethod.Password);
        }

        _logger.Log(result.Value == AuthorizationResult.Success ? LogLevel.Information
                : result.Value == AuthorizationResult.Cancelled ? LogLevel.Debug : LogLevel.Warning,
            "Vault unlock completed. Outcome: {Outcome}.", result.Value);
        return result.Value;
    }

    private async Task<bool> RefreshSessionAsync()
    {
        var initialized = await _session.InitializeAsync();
        if (initialized.IsSuccess) return true;
        _logger.LogError("Portable authorization session refresh failed.");
        return false;
    }

    private void ApplySessionState()
    {
        var preference = _settingsService.Current.PreferredUnlockMethod;
        if (!_settingsService.Current.AppLockEnabled
            && !_session.State.HasUnattendedUnlock)
        {
            _settingsService.Current.AppLockEnabled = true;
            preference = PreferredUnlockMethod.Password;
        }
        if (preference is PreferredUnlockMethod.PlatformQuickUnlock
            or PreferredUnlockMethod.PlatformDeviceCredential or PreferredUnlockMethod.AppPin)
        {
            preference = _session.State.PlatformUnlockMethod
                ?? (_session.State.HasQuickUnlock && !_session.State.HasUnattendedUnlock
                    ? preference
                    : PreferredUnlockMethod.Password);
            if (preference is PreferredUnlockMethod.PlatformQuickUnlock
                or PreferredUnlockMethod.PlatformDeviceCredential or PreferredUnlockMethod.AppPin)
            {
                _settingsService.Current.PreferredUnlockMethod = preference;
            }
        }

        State.SetConfiguration(_session.State.IsConfigured, preference);
        if (preference != PreferredUnlockMethod.AppPin || !_settingsService.Current.AppLockEnabled)
            PinAdapter?.ForgetSession();
    }

    private bool ActivateContext(SensitiveBuffer vaultKey)
    {
        var keyCopy = vaultKey.Memory.ToArray();
        try
        {
            _securityContext.SetDek(keyCopy);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to activate the verified vault key.");
            _securityContext.Lock();
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyCopy);
        }
    }

    private static AuthorizationResult MapPasswordLifecycleFailure(
        FluentResults.Result<SensitiveBuffer> result)
    {
        var error = result.Errors.OfType<AuthorizationEnvelopePasswordLifecycleError>().FirstOrDefault();
        if (error?.Code == AuthorizationEnvelopePasswordLifecycleErrorCode.ActivationFailed
            && result.Errors.OfType<AuthorizationEnvelopeActivationError>()
                .Any(value => value.Code == AuthorizationEnvelopeActivationErrorCode.VaultVerificationFailed))
        {
            return AuthorizationResult.ExistingVaultConflict;
        }

        return error?.Code switch
        {
            AuthorizationEnvelopePasswordLifecycleErrorCode.InvalidNewPassword or
            AuthorizationEnvelopePasswordLifecycleErrorCode.CurrentPasswordRequired or
            AuthorizationEnvelopePasswordLifecycleErrorCode.InvalidCurrentPassword =>
                AuthorizationResult.InvalidCredentials,
            AuthorizationEnvelopePasswordLifecycleErrorCode.NotConfigured => AuthorizationResult.NotConfigured,
            _ => AuthorizationResult.Failed
        };
    }

    private static AuthorizationResult MapEnrollmentFailure(FluentResults.Result result)
    {
        var error = result.Errors.OfType<PlatformQuickUnlockEnrollmentError>().FirstOrDefault();
        return error?.Code switch
        {
            PlatformQuickUnlockEnrollmentErrorCode.RecoveryPasswordRequired or
            PlatformQuickUnlockEnrollmentErrorCode.InvalidRecoveryPassword =>
                AuthorizationResult.InvalidCredentials,
            PlatformQuickUnlockEnrollmentErrorCode.NotConfigured => AuthorizationResult.NotConfigured,
            PlatformQuickUnlockEnrollmentErrorCode.PlatformUnavailable => AuthorizationResult.NotAvailable,
            PlatformQuickUnlockEnrollmentErrorCode.RegistrationFailed
                when result.Errors.OfType<PlatformQuickUnlockError>()
                    .Any(value => value.Code == PlatformQuickUnlockErrorCode.Unavailable) =>
                AuthorizationResult.NotAvailable,
            PlatformQuickUnlockEnrollmentErrorCode.RegistrationFailed
                when result.Errors.OfType<PlatformQuickUnlockError>()
                    .Any(value => value.Code == PlatformQuickUnlockErrorCode.Cancelled) =>
                AuthorizationResult.Cancelled,
            PlatformQuickUnlockEnrollmentErrorCode.RegistrationFailed
                when result.Errors.OfType<PlatformQuickUnlockError>()
                    .Any(value => value.Code == PlatformQuickUnlockErrorCode.DisabledByPolicy) =>
                AuthorizationResult.DisabledByPolicy,
            PlatformQuickUnlockEnrollmentErrorCode.RegistrationFailed
                when result.Errors.OfType<PlatformQuickUnlockError>()
                    .Any(value => value.Code == PlatformQuickUnlockErrorCode.RetriesExhausted) =>
                AuthorizationResult.TooManyAttempts,
            _ => AuthorizationResult.Failed
        };
    }

    private sealed class UnavailableUnattendedUnlockEnrollment :
        IPlatformUnattendedUnlockEnrollment
    {
        public Task<FluentResults.Result> EnableAsync(
            string recoveryPassword,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(FluentResults.Result.Fail(
                "Unattended unlock is unavailable."));

        public Task<FluentResults.Result> DisableAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(FluentResults.Result.Ok());

        public void Dispose()
        {
        }
    }
}
