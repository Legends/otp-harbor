using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;

namespace TOTP.Avalonia.Shared.Controls;

public sealed class FadingDeferredContent : DeferredContent
{
    public FadingDeferredContent()
    {
        IsVisible = false;
        IsHitTestVisible = false;
        IsEnabled = false;
        Opacity = 0;
        Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(160),
                Easing = new SineEaseInOut()
            }
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsRequestedProperty)
        {
            if (IsRequested) IsVisible = true;
            IsHitTestVisible = IsRequested;
            IsEnabled = IsRequested;
            Opacity = IsRequested ? 1 : 0;
        }

        if (change.Property == IsRequestedProperty || change.Property == OpacityProperty)
            IsVisible = IsRequested || Opacity > 0;
    }
}
