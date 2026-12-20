using Avalonia;
using Avalonia.Controls;

namespace TOTP.Avalonia.Shared.Controls;

public partial class ImportReviewPanel : UserControl
{
    public ImportReviewPanel() => InitializeComponent();

    protected override Size MeasureOverride(Size availableSize)
    {
        // The summary can scroll on a short display, leaving the account list
        // and the bulk controls available in their own part of the window.
        ReviewHeaderScroll.MaxHeight = availableSize.Height <= 740
            ? Math.Min(140, availableSize.Height * 0.25)
            : double.PositiveInfinity;
        return base.MeasureOverride(availableSize);
    }
}
