using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Platform;

namespace TOTP.Avalonia.Desktop;

public partial class SettingsWindow : global::Avalonia.Controls.Window
{
    private const double PreferredWidth = 900;
    private const double PreferredHeight = 720;
    private const double WorkingAreaMargin = 24;
    private const double ScaleTolerance = 0.0001;
    private static readonly TimeSpan OpeningScaleTimeout = TimeSpan.FromMilliseconds(150);
    private double? _openingScale;
    private IDisposable? _openingLayoutFallback;

    public SettingsWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, SettingsWindowFrame, SettingsWindowSurface);
        FitToScreen(Screens.Primary);
    }

    public void FitToOwnerScreen(global::Avalonia.Controls.Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        FitToScreen(owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary);
        if (IsVisible) return;
        CompleteOpeningLayout();
        if (Math.Abs(owner.RenderScaling - RenderScaling) < ScaleTolerance) return;

        // An owned window may receive its monitor scale after its first layout.
        _openingScale = owner.RenderScaling;
        Opacity = 0;
        LayoutUpdated += OpeningLayoutUpdated;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Screens.Changed += ScreenChanged;
        ScalingChanged += ScreenChanged;
        PositionChanged += ScreenChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        CompleteOpeningLayout();
        Screens.Changed -= ScreenChanged;
        ScalingChanged -= ScreenChanged;
        PositionChanged -= ScreenChanged;
        base.OnClosed(e);
    }

    private void OpeningLayoutUpdated(object? sender, EventArgs e)
    {
        if (!IsVisible || _openingScale is not { } expectedScale) return;
        if (Math.Abs(RenderScaling - expectedScale) < ScaleTolerance)
        {
            CompleteOpeningLayout();
            return;
        }

        // The window manager may put the dialog on a different monitor.
        _openingLayoutFallback ??= DispatcherTimer.RunOnce(CompleteOpeningLayout, OpeningScaleTimeout);
    }

    private void CompleteOpeningLayout()
    {
        if (_openingScale is null) return;
        _openingScale = null;
        LayoutUpdated -= OpeningLayoutUpdated;
        _openingLayoutFallback?.Dispose();
        _openingLayoutFallback = null;
        Opacity = 1;
    }

    private void ScreenChanged(object? sender, EventArgs e)
    {
        var screen = Screens.ScreenFromWindow(this);
        if (screen is null) return;
        var placement = CalculatePlacement(screen.WorkingArea, screen.Scaling);
        if (MaxWidth == placement.Maximum.Width && MaxHeight == placement.Maximum.Height) return;
        ApplyLimits(placement.Minimum, placement.Maximum);
        Width = Math.Clamp(Width, MinWidth, MaxWidth);
        Height = Math.Clamp(Height, MinHeight, MaxHeight);
    }

    private void FitToScreen(global::Avalonia.Platform.Screen? screen)
    {
        if (screen is null) return;

        var placement = CalculatePlacement(screen.WorkingArea, screen.Scaling);
        ApplyLimits(placement.Minimum, placement.Maximum);
        Width = placement.Preferred.Width;
        Height = placement.Preferred.Height;
        Position = placement.Position;
    }

    private void ApplyLimits(Size minimum, Size maximum)
    {
        MaxWidth = maximum.Width;
        MaxHeight = maximum.Height;
        MinWidth = minimum.Width;
        MinHeight = minimum.Height;
    }

    private static (global::Avalonia.Size Preferred, global::Avalonia.Size Minimum,
        global::Avalonia.Size Maximum, global::Avalonia.PixelPoint Position) CalculatePlacement(
        global::Avalonia.PixelRect workArea, double scaling)
    {
        scaling = scaling > 0 ? scaling : 1;
        var available = DesktopWindowSizing.AvailableSize(workArea, scaling);
        var maximum = new global::Avalonia.Size(
            Math.Max(1, available.Width - WorkingAreaMargin), available.Height);
        var automaticHeight = DesktopWindowSizing.AutomaticHeightLimit(available.Height);
        var minimum = new global::Avalonia.Size(Math.Min(520, maximum.Width), Math.Min(480, automaticHeight));
        var preferred = new global::Avalonia.Size(Math.Min(PreferredWidth, maximum.Width), Math.Min(PreferredHeight, automaticHeight));
        var position = new global::Avalonia.PixelPoint(
            workArea.X + (int)Math.Floor((workArea.Width - preferred.Width * scaling) / 2),
            workArea.Y + (int)Math.Floor((workArea.Height - preferred.Height * scaling) / 2));
        return (preferred, minimum, maximum, position);
    }

    private void AppearancePreviewSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is not Border preview || Grid.GetRow(preview) != 1 || e.PreviousSize.Height <= 0
            || e.NewSize.Height <= e.PreviousSize.Height || !preview.IsEffectivelyVisible) return;

        var scroll = preview.FindAncestorOfType<ScrollViewer>();
        if (scroll is null || preview.TranslatePoint(default, scroll) is not { } origin
            || origin.Y < 0 || origin.Y >= scroll.Viewport.Height) return;

        preview.BringIntoView();
    }

    private void FaqSectionPropertyChanged(object? sender, global::Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Expander.IsExpandedProperty && e.NewValue is true)
            FaqSectionExpanded(sender, new global::Avalonia.Interactivity.RoutedEventArgs());
    }

    private void FaqSectionExpanded(
        object? sender,
        global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not global::Avalonia.Controls.Expander { IsExpanded: true } expanded) return;

        foreach (var section in new[]
                 {
                     FaqMasterPasswordRecoveryExpander,
                     FaqOlderVaultsExpander, FaqIconPacksExpander, FaqImportFormatsExpander,
                     FaqCreateBackupExpander, FaqBackupLocationsExpander, FaqForgottenPasswordExpander
                 })
        {
            if (section is not null && !ReferenceEquals(section, expanded)) section.IsExpanded = false;
        }
    }

    private void PasswordPanelTransitionCompleted(object? sender, global::Avalonia.Controls.TransitionCompletedEventArgs e)
    {
        if (sender is not global::Avalonia.Controls.TransitioningContentControl panel) return;
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(panel) is null || !panel.IsEffectivelyVisible || !ReferenceEquals(panel.Content, e.To)) return;
            var descendants = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel);
            if (e.To is Presentation.AuthorizationSettingsViewModel.PasswordEditorPresentation)
            {
                var input = descendants.OfType<TOTP.Avalonia.Shared.Controls.RevealableSecretInput>()
                    .FirstOrDefault(value => value.IsEffectivelyVisible);
                input?.BringIntoView();
                input?.FocusInput();
            }
            else if (e.From is Presentation.AuthorizationSettingsViewModel.PasswordEditorPresentation)
            {
                var button = descendants.OfType<global::Avalonia.Controls.Button>()
                    .FirstOrDefault(value => value.Name == "MasterPasswordChangeButton" && value.IsEffectivelyVisible);
                if (button is { IsEffectivelyEnabled: true })
                {
                    button.BringIntoView();
                    button.Focus();
                }
            }
        }, global::Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void FaqImportFormatSectionExpanded(
        object? sender,
        global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not global::Avalonia.Controls.Expander expanded) return;

        foreach (var section in new[]
                 {
                     FaqImportFormatsAegisExpander,
                     FaqImportFormatsTwoFasExpander,
                     FaqImportFormatsOtpAuthExpander
                 })
        {
            if (!ReferenceEquals(section, expanded)) section.IsExpanded = false;
        }

        e.Handled = true;
    }

    private void MoveWindow(
        object? sender,
        global::Avalonia.Input.PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.PointerUpdateKind
            != global::Avalonia.Input.PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        // Keep the custom, decoration-free title area reliably draggable while
        // leaving the close button and every other focusable control interactive.
        if (point.Position.Y > 80 || IsInteractiveSource(e.Source)) return;

        BeginMoveDrag(e);
    }

    private static bool IsInteractiveSource(object? source)
    {
        for (var visual = source as global::Avalonia.Visual;
             visual is not null;
             visual = global::Avalonia.VisualTree.VisualExtensions.GetVisualParent(visual))
        {
            if (visual is global::Avalonia.Controls.Control { Focusable: true }) return true;
            if (visual is SettingsWindow) break;
        }

        return false;
    }
}
