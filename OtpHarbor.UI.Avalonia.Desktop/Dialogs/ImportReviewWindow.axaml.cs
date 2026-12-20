using Avalonia.Controls;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportReviewWindow : Window
{
    public ImportReviewWindow() => InitializeComponent();

    internal void FitToScreen(Window owner)
    {
        if (owner.Screens.ScreenFromWindow(owner) is not { } screen) return;
        var availableWidth = Math.Max(1, screen.WorkingArea.Width / screen.Scaling - 32);
        var availableHeight = Math.Max(1, screen.WorkingArea.Height / screen.Scaling - 64);
        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        Width = Math.Min(Width, availableWidth);
        Height = Math.Min(Height, availableHeight);
    }
}
