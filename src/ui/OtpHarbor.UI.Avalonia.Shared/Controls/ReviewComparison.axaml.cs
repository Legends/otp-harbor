using Avalonia;
using Avalonia.Controls;
using TOTP.Avalonia.Shared.Import;

namespace TOTP.Avalonia.Shared.Controls;

public partial class ReviewComparison : UserControl
{
    public static readonly StyledProperty<ImportReviewViewModel.ComparisonSide?> LeftProperty =
        AvaloniaProperty.Register<ReviewComparison, ImportReviewViewModel.ComparisonSide?>(nameof(Left));
    public static readonly StyledProperty<ImportReviewViewModel.ComparisonSide?> RightProperty =
        AvaloniaProperty.Register<ReviewComparison, ImportReviewViewModel.ComparisonSide?>(nameof(Right));
    public static readonly StyledProperty<bool> NeutralProperty =
        AvaloniaProperty.Register<ReviewComparison, bool>(nameof(Neutral));

    public ImportReviewViewModel.ComparisonSide? Left
    {
        get => GetValue(LeftProperty);
        set => SetValue(LeftProperty, value);
    }

    public ImportReviewViewModel.ComparisonSide? Right
    {
        get => GetValue(RightProperty);
        set => SetValue(RightProperty, value);
    }

    public bool Neutral
    {
        get => GetValue(NeutralProperty);
        set => SetValue(NeutralProperty, value);
    }

    public ReviewComparison() => InitializeComponent();
}
