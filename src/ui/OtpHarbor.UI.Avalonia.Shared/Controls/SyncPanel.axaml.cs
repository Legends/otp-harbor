using Avalonia.Controls;
using Avalonia.Interactivity;
using TOTP.Avalonia.Shared.Sync;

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

    private void FilterReview(object? sender, RoutedEventArgs args)
    {
        if (DataContext is SyncPanelViewModel sync && sender is Button { DataContext: SyncReviewMetric metric })
            sync.FilterChanges(metric.Filter);
    }
}
