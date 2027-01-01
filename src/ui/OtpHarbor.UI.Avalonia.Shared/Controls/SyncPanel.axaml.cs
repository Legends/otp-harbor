using Avalonia.Controls;

namespace TOTP.Avalonia.Shared.Controls;

public partial class SyncPanel : UserControl
{
    public SyncPanel()
    {
        InitializeComponent();
        SyncReviewHeader.PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty && !SyncReviewHeader.IsVisible)
                SyncBodyScroll.ScrollToHome();
        };
    }
}
