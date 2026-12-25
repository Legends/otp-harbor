using Avalonia.Controls;
using Avalonia.Input;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Presentation;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportResultWindow : Window
{
    private const double OwnerWidthRatio = 0.8;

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

    internal void FitToOwner(Window owner)
    {
        var preferredWidth = Width;
        var preferredMinWidth = MinWidth;
        ApplyOwnerSize();
        Opened += (_, _) => owner.SizeChanged += OnOwnerSizeChanged;
        Closed += (_, _) => owner.SizeChanged -= OnOwnerSizeChanged;

        void OnOwnerSizeChanged(object? sender, SizeChangedEventArgs args) => ApplyOwnerSize();

        void ApplyOwnerSize()
        {
            var ownerWidth = owner.ClientSize.Width;
            if (ownerWidth <= 0) return;

            var width = Math.Min(preferredWidth, ownerWidth * OwnerWidthRatio);
            MinWidth = Math.Min(preferredMinWidth, width);
            Width = width;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
