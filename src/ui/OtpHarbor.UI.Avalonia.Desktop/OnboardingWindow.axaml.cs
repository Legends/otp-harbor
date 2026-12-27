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
    private const double InitialScreenHeightRatio = 0.7;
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
        if (Owner is null) FitToOwnerScreen(this);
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

    internal void FitToOwnerScreen(Window owner)
    {
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen is null) return;

        FitToWorkingArea(screen.Bounds.Height, screen.WorkingArea, screen.Scaling);
    }

    private void FitToWorkingArea(int screenHeight, PixelRect workingArea, double scaling)
    {
        scaling = scaling > 0 ? scaling : 1;
        MaxWidth = Math.Max(1, Math.Floor(workingArea.Width / scaling - WorkingAreaMargin));
        MaxHeight = Math.Max(1, Math.Floor(workingArea.Height / scaling - WorkingAreaMargin));
        var initialHeight = Math.Max(1, Math.Floor(screenHeight * InitialScreenHeightRatio / scaling));
        Width = Math.Min(Width, MaxWidth);
        Height = Math.Min(Height, Math.Min(initialHeight, MaxHeight));
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
    }
}
