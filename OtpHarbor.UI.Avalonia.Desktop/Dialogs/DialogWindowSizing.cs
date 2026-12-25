using Avalonia.Controls;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;

namespace TOTP.Avalonia.Desktop.Dialogs;

internal static class DialogWindowSizing
{
    private const double PreferredWidth = 520;
    private const double AccountDeleteWidthRatio = 0.8;
    private const double OwnerSizeRatio = 0.9;

    public static void FitToOwner(Window dialog, Window owner)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(owner);

        var preferredWidth = double.IsNaN(dialog.Width) ? PreferredWidth : dialog.Width;
        var preferredHeight = dialog.Height;
        var (minWidth, minHeight, maxWidth, maxHeight) = (dialog.MinWidth, dialog.MinHeight, dialog.MaxWidth, dialog.MaxHeight);
        var accountDelete = dialog.DataContext is ConfirmationDialogViewModel { HasAccount: true };
        dialog.FontFamily = owner.FontFamily;
        dialog.FontSize = owner.FontSize;

        Fit();
        dialog.Opened += (_, _) => owner.SizeChanged += OnOwnerSizeChanged;
        dialog.Closed += (_, _) => owner.SizeChanged -= OnOwnerSizeChanged;

        void OnOwnerSizeChanged(object? sender, SizeChangedEventArgs args) => Fit();

        void Fit()
        {
            var size = owner.ClientSize;
            if (size.Width <= 0 || size.Height <= 0) return;

            var availableWidth = Math.Min(maxWidth, size.Width * OwnerSizeRatio);
            var availableHeight = Math.Min(maxHeight, size.Height * OwnerSizeRatio);
            var targetWidth = accountDelete ? size.Width * AccountDeleteWidthRatio : preferredWidth;
            dialog.MinWidth = Math.Min(minWidth, Math.Min(targetWidth, availableWidth));
            dialog.MinHeight = Math.Min(minHeight, availableHeight);
            dialog.MaxWidth = availableWidth;
            dialog.MaxHeight = availableHeight;
            dialog.Width = Math.Clamp(targetWidth, dialog.MinWidth, availableWidth);
            if (!double.IsNaN(preferredHeight))
                dialog.Height = Math.Clamp(preferredHeight, dialog.MinHeight, availableHeight);
        }
    }
}
