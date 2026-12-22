using System.Windows.Input;
using Avalonia.Styling;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed partial class MainWindowViewModel
{
    private readonly IAppearanceSettingsService? _appearanceSettings;
    private AppThemePreference _onboardingTheme;
    private bool _onboardingCompact;
    private bool _onboardingShowNextToken;
    private bool _isSavingOnboarding;
    private bool _showOnboardingSaveError;

    public ICommand CompleteOnboardingCommand => _completeOnboardingCommand;
    public bool UseCompactAccountLayout => _appearanceSettings?.UseCompactAccountLayout ?? true;

    public AppThemePreference OnboardingTheme
    {
        get => _onboardingTheme;
        private set
        {
            if (!SetField(ref _onboardingTheme, value)) return;
            OnPropertyChanged(nameof(OnboardingLightTheme));
            OnPropertyChanged(nameof(OnboardingDarkTheme));
            OnPropertyChanged(nameof(OnboardingSystemTheme));
        }
    }

    public bool OnboardingLightTheme
    {
        get => OnboardingTheme == AppThemePreference.Light;
        set { if (value) OnboardingTheme = AppThemePreference.Light; }
    }

    public bool OnboardingDarkTheme
    {
        get => OnboardingTheme == AppThemePreference.Dark;
        set { if (value) OnboardingTheme = AppThemePreference.Dark; }
    }

    public bool OnboardingSystemTheme
    {
        get => OnboardingTheme == AppThemePreference.System;
        set { if (value) OnboardingTheme = AppThemePreference.System; }
    }

    public bool OnboardingCompact
    {
        get => _onboardingCompact;
        set
        {
            if (SetField(ref _onboardingCompact, value))
                OnPropertyChanged(nameof(OnboardingComfortable));
        }
    }

    public bool OnboardingComfortable
    {
        get => !OnboardingCompact;
        set { if (value) OnboardingCompact = false; }
    }

    public bool OnboardingShowNextToken
    {
        get => _onboardingShowNextToken;
        set => SetField(ref _onboardingShowNextToken, value);
    }

    public bool IsSavingOnboarding
    {
        get => _isSavingOnboarding;
        private set
        {
            if (SetField(ref _isSavingOnboarding, value)) NotifyOnboardingCommands();
        }
    }

    public bool ShowOnboardingSaveError
    {
        get => _showOnboardingSaveError;
        private set => SetField(ref _showOnboardingSaveError, value);
    }

    private void ResetOnboardingAppearance()
    {
        var previewTheme = _onboardingPreviewOptions.ThemeOverride;
        OnboardingTheme = previewTheme == ThemeVariant.Light ? AppThemePreference.Light
            : previewTheme == ThemeVariant.Dark ? AppThemePreference.Dark
            : _appearanceSettings?.ThemePreference ?? AppThemePreference.System;
        OnboardingCompact = UseCompactAccountLayout;
        OnboardingShowNextToken = _settingsService?.Current?.ShowNextToken ?? AppSettings.DefaultShowNextToken;
        ShowOnboardingSaveError = false;
    }

    public async Task CompleteOnboardingAsync()
    {
        if (!IsOnboardingVisible || !IsLastOnboardingSlide || IsSavingOnboarding) return;
        if (IsOnboardingPreview)
        {
            CloseOnboarding();
            return;
        }

        ShowOnboardingSaveError = false;
        IsSavingOnboarding = true;
        try
        {
            if (!await SaveOnboardingNextTokenAsync())
            {
                ShowOnboardingSaveError = true;
                return;
            }

            if (_appearanceSettings is not null &&
                (await _appearanceSettings.SetAppearancePreferencesAsync(OnboardingTheme, OnboardingCompact)).IsFailed)
            {
                ShowOnboardingSaveError = true;
                return;
            }

            OnPropertyChanged(nameof(UseCompactAccountLayout));
            CloseOnboarding();
        }
        catch (Exception)
        {
            ShowOnboardingSaveError = true;
        }
        finally
        {
            IsSavingOnboarding = false;
        }
    }

    private async Task<bool> SaveOnboardingNextTokenAsync()
    {
        if (_settingsService is null) return true;
        var settings = _settingsService.Current;
        var previous = settings.ShowNextToken;
        if (previous == OnboardingShowNextToken) return true;

        settings.ShowNextToken = OnboardingShowNextToken;
        var saved = false;
        try
        {
            saved = (await _settingsService.SaveAsync()).IsSuccess;
            return saved;
        }
        finally
        {
            if (!saved) settings.ShowNextToken = previous;
        }
    }
}
