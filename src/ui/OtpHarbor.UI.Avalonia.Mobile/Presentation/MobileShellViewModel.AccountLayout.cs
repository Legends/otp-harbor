using System.Windows.Input;
using Microsoft.Extensions.Logging;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel
{
    private readonly IMobileAccountLayoutPreference? _accountLayoutPreference;
    private readonly MobileAsyncCommand _selectExpandedAccountLayoutCommand;
    private readonly MobileAsyncCommand _selectCompactAccountLayoutCommand;
    private bool _useExpandedAccountLayout;
    private bool _isSavingAccountLayout;

    public bool CanChooseAccountLayout => _accountLayoutPreference is not null;
    public bool UseExpandedAccountLayout => _useExpandedAccountLayout;
    public bool UseCompactAccountLayout => !UseExpandedAccountLayout;
    public ICommand SelectExpandedAccountLayoutCommand => _selectExpandedAccountLayoutCommand;
    public ICommand SelectCompactAccountLayoutCommand => _selectCompactAccountLayoutCommand;
    public string AccountLayoutText => Get(MobileStringKeys.AccountLayout);
    public string ExpandedAccountLayoutText => Get(MobileStringKeys.ExpandedAccountLayout);
    public string CompactAccountLayoutText => Get(MobileStringKeys.CompactAccountLayout);
    public string CompactAccountLayoutHelpText => Get(MobileStringKeys.CompactAccountLayoutHelp);
    public string ExpandedAccountLayoutHelpText => Get(MobileStringKeys.ExpandedAccountLayoutHelp);
    public string NextAccountTokenText => Get(MobileStringKeys.NextAccountToken);

    private bool CanSelectAccountLayout() => CanChooseAccountLayout
        && (IsAppearanceSettingsVisible || IsOnboardingPreferencesVisible) && !IsBusy && !_isSavingAccountLayout;

    private async Task LoadAccountLayoutAsync()
    {
        if (_accountLayoutPreference is not { } preference) return;
        try
        {
            var storedLayout = await preference.ReadExpandedAsync();
            _useExpandedAccountLayout = storedLayout ?? !_authorization.State.IsConfigured;
            if (storedLayout is null && _useExpandedAccountLayout && !await preference.SaveExpandedAsync(true))
                _logger.LogWarning("Saving the initial account layout failed.");
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Loading the account layout preference failed.");
        }
        NotifyAccountLayoutChanged();
    }

    public async Task SelectAccountLayoutAsync(bool expanded)
    {
        if (!CanSelectAccountLayout() || UseExpandedAccountLayout == expanded
            || _accountLayoutPreference is not { } preference) return;

        // Only the layout choices need to wait for this independent preference write.
        _isSavingAccountLayout = true;
        NotifyAccountLayoutCommands();
        ClearNotification();
        try
        {
            if (await preference.SaveExpandedAsync(expanded))
                _useExpandedAccountLayout = expanded;
            else
                SetError(MobileStringKeys.SettingsSaveFailed);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Saving the account layout preference failed.");
            SetError(MobileStringKeys.SettingsSaveFailed);
        }
        finally
        {
            NotifyAccountLayoutChanged();
            _isSavingAccountLayout = false;
            NotifyAccountLayoutCommands();
        }
    }

    private void NotifyAccountLayoutCommands()
    {
        _selectExpandedAccountLayoutCommand.NotifyCanExecuteChanged();
        _selectCompactAccountLayoutCommand.NotifyCanExecuteChanged();
    }

    private void NotifyAccountLayoutChanged()
    {
        OnPropertyChanged(nameof(UseExpandedAccountLayout));
        OnPropertyChanged(nameof(UseCompactAccountLayout));
    }
}
