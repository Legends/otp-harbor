using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using TOTP.Avalonia.Shared.Sync;

namespace TOTP.Avalonia.Shared.Controls;

public partial class SyncPanel : UserControl
{
    public SyncPanel()
    {
        InitializeComponent();
        SyncOfferCard.PropertyChanged += ResetScrollOnVisibilityChange;
        SyncVerifyCard.PropertyChanged += ResetScrollOnVisibilityChange;
        SyncReviewHeader.PropertyChanged += ResetScrollOnVisibilityChange;
    }

    private void ResetScrollOnVisibilityChange(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty) SyncBodyScroll.ScrollToHome();
    }

    private void FilterReview(object? sender, RoutedEventArgs args)
    {
        if (DataContext is SyncPanelViewModel sync && sender is Button { DataContext: SyncReviewMetric metric })
            sync.FilterChanges(metric.Filter);
    }
}
