using System.ComponentModel;
using System.Windows.Input;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed partial class MainWindowViewModel
{
    private readonly AsyncCommand _restoreInitialBackupCommand;

    public ICommand RestoreInitialBackupCommand => _restoreInitialBackupCommand;

    private bool CanRestoreInitialBackup() =>
        CanConfigureRestoredVault() && !PasswordSetup.IsBusy;

    private bool CanConfigureRestoredVault() =>
        !_disposed && !_shutdownPrepared && IsPasswordSetupVisible && _authorizationService.State is { IsConfigured: false };

    private void PasswordSetupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PasswordSetupViewModel.IsBusy))
            _restoreInitialBackupCommand.NotifyCanExecuteChanged();
    }

    public Task RestoreInitialBackupAsync() => CanRestoreInitialBackup()
        ? PasswordSetup.RunRestoreAsync(RestoreWithinSetupAsync)
        : Task.CompletedTask;

    private async Task RestoreWithinSetupAsync()
    {
        var configuredHere = false;
        var completed = await NativeFilePicker.RestoreInitialBackupAsync(ConfigureVaultAsync, _lifetime.Token);
        if (_disposed || _shutdownPrepared || !IsPasswordSetupVisible || !_authorizationService.State.IsConfigured)
            return;

        if (!configuredHere || !_authorizationService.State.IsUnlocked)
        {
            _authorizationService.Lock();
            ApplyLockedUiState();
            return;
        }

        try
        {
            await OnConfigured();
            if (!completed && IsShellVisible)
                Notification.ShowPersistent(_localization.GetString(AvaloniaStringKeys.InitialRestoreIncomplete), NotificationSeverity.Warning);
        }
        catch (Exception)
        {
            if (_disposed || _shutdownPrepared) return;
            _authorizationService.Lock();
            ApplyLockedUiState();
            Notification.ShowPersistent(_localization.GetString(AvaloniaStringKeys.InitialRestoreIncomplete), NotificationSeverity.Warning);
        }

        async Task<AuthorizationResult> ConfigureVaultAsync(string password, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!CanConfigureRestoredVault()) return AuthorizationResult.Cancelled;
            var result = await _authorizationService.ConfigurePasswordAsync(password, password);
            configuredHere = result == AuthorizationResult.Success;
            if (token.IsCancellationRequested)
            {
                if (configuredHere && _authorizationService.State.IsUnlocked) _authorizationService.Lock();
                return AuthorizationResult.Cancelled;
            }
            return configuredHere && !_authorizationService.State.IsUnlocked ? AuthorizationResult.Failed : result;
        }
    }
}
