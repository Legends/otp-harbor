using Avalonia.Controls;
using Avalonia.Threading;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class PasswordDialogWindow : Window
{
    public PasswordDialogWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, PasswordDialogFrame, PasswordDialogSurface);
    }

    internal void ApplyPromptLabels(PasswordDialogRequest request)
    {
        if (request.InputLabel is { } label)
        {
            PasswordInput.AccessibleName = label;
            PasswordInput.PlaceholderText = label;
            PasswordInput.HelpText = request.Message;
            ConfirmationInput.HelpText = request.Message;
        }

        if (request.ConfirmationLabel is { } confirmation)
            ConfirmationInput.AccessibleName = confirmation;
        if ((request.ConfirmationPlaceholder ?? request.ConfirmationLabel) is { } placeholder)
            ConfirmationInput.PlaceholderText = placeholder;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Dispatcher.UIThread.Post(PasswordInput.FocusInput, DispatcherPriority.Input);
    }
}
