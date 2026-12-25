using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using System.ComponentModel;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Shared.Styles;
using TOTP.Core.Enums;
using TOTP.Localization;

namespace TOTP.Avalonia.Desktop;

public partial class OnboardingWindow : Window
{
    private const double DesiredWidth = 1080;
    private const double DesiredHeight = 680;
    private const double DesiredMinimumWidth = 720;
    private const double DesiredMinimumHeight = 500;
    private const double WorkingAreaMargin = 24;
    private MainWindowViewModel? _viewModel;

    public static IReadOnlyList<string> FinishLabelTranslations { get; } = LoadFinishLabelTranslations();

    public OnboardingWindow()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private static IReadOnlyList<string> LoadFinishLabelTranslations()
    {
        var catalog = new AvaloniaStringCatalog();
        return Array.AsReadOnly(LocalizationCulture.Supported
            .Select(culture => catalog.Get(AvaloniaStringKeys.DesktopOnboardingFinish, culture))
            .ToArray());
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FitToWorkingArea();
        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is null) return;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        if (Application.Current?.PlatformSettings is { } settings) settings.ColorValuesChanged += OnColorValuesChanged;
        ApplyPreviewTheme();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (Application.Current?.PlatformSettings is { } settings) settings.ColorValuesChanged -= OnColorValuesChanged;
        _viewModel = null;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.OnboardingTheme)) ApplyPreviewTheme();
        if (e.PropertyName == nameof(MainWindowViewModel.OnboardingSlideIndex))
            this.FindControl<ScrollViewer>("OnboardingBodyScroll")?.ScrollToHome();
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues values) =>
        Dispatcher.UIThread.Post(ApplyPreviewTheme);

    private void ApplyPreviewTheme()
    {
        if (_viewModel is null) return;
        var colors = Application.Current?.PlatformSettings?.GetColorValues();
        RequestedThemeVariant = colors?.ContrastPreference == ColorContrastPreference.High
            ? AvaloniaThemeVariants.HighContrast
            : _viewModel.OnboardingTheme switch
            {
                AppThemePreference.Light => ThemeVariant.Light,
                AppThemePreference.Dark => ThemeVariant.Dark,
                _ => colors?.ThemeVariant == PlatformThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light
            };
    }

    private void FitToWorkingArea()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;

        var availableWidth = Math.Max(1, screen.WorkingArea.Width / screen.Scaling - WorkingAreaMargin);
        var availableHeight = Math.Max(1, screen.WorkingArea.Height / screen.Scaling - WorkingAreaMargin);
        MaxWidth = availableWidth;
        MaxHeight = availableHeight;
        MinWidth = Math.Min(DesiredMinimumWidth, availableWidth);
        MinHeight = Math.Min(DesiredMinimumHeight, availableHeight);
        Width = Math.Min(DesiredWidth, availableWidth);
        Height = Math.Min(DesiredHeight, availableHeight);
    }
}
