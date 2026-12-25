using Avalonia.Controls;
using Avalonia.Input;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Presentation;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportResultWindow : Window
{
    private const double ScreenHorizontalMargin = 24;

    public ImportResultWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, ResultFrame, ResultSurface);
        ImportResultCloseButton.Command = new AsyncCommand(() =>
        {
            Close();
            return Task.CompletedTask;
        }, () => true);
    }

    internal void FitToScreen(Window owner)
    {
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen is null) return;

        var availableWidth = Math.Max(1, Math.Floor(screen.WorkingArea.Width / owner.RenderScaling - ScreenHorizontalMargin));
        var maximumWidth = Math.Min(MaxWidth, availableWidth);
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
