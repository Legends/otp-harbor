using Avalonia.Controls;
using Avalonia.Input;
using TOTP.Avalonia.Desktop.Presentation;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportResultWindow : Window
{
    public ImportResultWindow()
    {
        InitializeComponent();
        ResultPanel.CloseCommand = new AsyncCommand(() =>
        {
            Close();
            return Task.CompletedTask;
        }, () => true);
    }

    internal void FitToOwner(Window owner)
    {
        DialogWindowSizing.FitToOwner(this, owner);
        MaxHeight = Math.Clamp(owner.ClientSize.Height - 32, 180, 640);
        ResultPanel.FindControl<ScrollViewer>("ImportResultScroll")!.MaxHeight = MaxHeight - 80;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
