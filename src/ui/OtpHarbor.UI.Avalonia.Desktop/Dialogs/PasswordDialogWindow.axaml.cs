using Avalonia.Controls;
using Avalonia.Threading;
using TOTP.Avalonia.Desktop.Controls;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class PasswordDialogWindow : Window
{
    public PasswordDialogWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, PasswordDialogFrame, PasswordDialogSurface);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Dispatcher.UIThread.Post(PasswordInput.FocusInput, DispatcherPriority.Input);
    }
}
