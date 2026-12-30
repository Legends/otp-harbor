using Avalonia;
using Avalonia.Controls;

namespace TOTP.Avalonia.Desktop;

/// <summary>Fits each illustration into the same viewport, preserving its natural proportions.</summary>
public sealed class OnboardingIllustration : Image
{
    protected override Type StyleKeyOverride => typeof(Image);

    protected override Size ArrangeOverride(Size finalSize) => finalSize;
}
