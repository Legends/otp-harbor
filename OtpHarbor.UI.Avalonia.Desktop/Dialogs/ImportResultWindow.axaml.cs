using Avalonia.Controls;
using Avalonia.Input;
using TOTP.Avalonia.Desktop.Presentation;

namespace TOTP.Avalonia.Desktop.Dialogs;

public partial class ImportResultWindow : Window
{
    private const double OwnerSizeRatio = 0.8;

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
        var preferredWidth = Width;
        var preferredMinWidth = MinWidth;
        var preferredMaxHeight = MaxHeight;
        ApplyOwnerSize();
        Opened += (_, _) => owner.SizeChanged += OnOwnerSizeChanged;
        Closed += (_, _) => owner.SizeChanged -= OnOwnerSizeChanged;

        void OnOwnerSizeChanged(object? sender, SizeChangedEventArgs args) => ApplyOwnerSize();

        void ApplyOwnerSize()
        {
            var size = owner.ClientSize;
            if (size.Width <= 0 || size.Height <= 0) return;

            var width = Math.Min(preferredWidth, size.Width * OwnerSizeRatio);
            MinWidth = Math.Min(preferredMinWidth, width);
            Width = width;
            MaxHeight = Math.Min(preferredMaxHeight, size.Height * OwnerSizeRatio);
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
