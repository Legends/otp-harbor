using Avalonia.Controls;
using Avalonia.Input;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Presentation;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportResultWindow : Window
{
    private const double ScreenHorizontalMargin = 24;
    private const double OwnerWidthRatio = 0.9;

    public ImportResultWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, ResultFrame, ResultSurface);
        ResultPanel.CloseCommand = new AsyncCommand(() =>
        {
            Close();
            return Task.CompletedTask;
        }, () => true);
    }

    internal void FitToScreen(Window owner)
    {
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen is null) return;

        // Wayland reports the working area in logical coordinates, even when the surface renders at a higher scale.
        LimitWidth(Math.Floor(screen.WorkingArea.Width / owner.DesktopScaling - ScreenHorizontalMargin));
    }

    internal void FitToOwner(Window owner)
    {
        var maximumWidthInPixels = Math.Floor(owner.ClientSize.Width * owner.RenderScaling * OwnerWidthRatio);
        LimitWidth(maximumWidthInPixels / owner.RenderScaling);
        MaxHeight = Math.Min(MaxHeight, owner.ClientSize.Height);
    }

    private void LimitWidth(double availableWidth)
    {
        var maximumWidth = Math.Min(MaxWidth, Math.Max(1, availableWidth));
        MinWidth = Math.Min(MinWidth, maximumWidth);
        MaxWidth = maximumWidth;
        Width = Math.Min(Width, maximumWidth);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
