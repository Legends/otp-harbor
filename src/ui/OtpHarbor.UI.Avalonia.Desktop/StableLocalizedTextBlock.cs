using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Localization;

namespace TOTP.Avalonia.Desktop;

/// <summary>Reserves enough height for the translations at the current width and font.</summary>
public sealed class StableLocalizedTextBlock : TextBlock
{
    public static readonly StyledProperty<string?> ResourceKeyProperty =
        AvaloniaProperty.Register<StableLocalizedTextBlock, string?>(nameof(ResourceKey));

    private IDisposable? _resourceBinding;
    private string[] _translations = [];

    public string? ResourceKey
    {
        get => GetValue(ResourceKeyProperty);
        set => SetValue(ResourceKeyProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ResourceKeyProperty) return;

        _resourceBinding?.Dispose();
        _resourceBinding = null;
        if (ResourceKey is { Length: > 0 } key)
        {
            var catalog = new AvaloniaStringCatalog();
            _translations = LocalizationCulture.Supported.Select(culture => catalog.Get(key, culture))
                .Distinct().ToArray();
            _resourceBinding = this.Bind(TextProperty, this.GetResourceObservable(key));
        }
        else
        {
            _translations = [];
        }

        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        var height = size.Height;
        foreach (var translation in _translations)
            height = Math.Max(height, MeasureTextHeight(this, translation, availableSize.Width));
        return size.WithHeight(height);
    }

    internal static double MeasureTextHeight(TextBlock block, string text, double width)
    {
        var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch, block.FontVariations);
        using var layout = new TextLayout(text, typeface, block.FontSize, block.Foreground,
            textWrapping: block.TextWrapping, flowDirection: block.FlowDirection, maxWidth: width,
            lineHeight: block.LineHeight, letterSpacing: block.LetterSpacing, fontFeatures: block.FontFeatures);
        return Math.Ceiling(layout.Height);
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        // Center the visible translation within the space reserved for longer ones.
        if (VerticalAlignment == VerticalAlignment.Center)
        {
            var extraHeight = Bounds.Height - Padding.Top - Padding.Bottom - TextLayout.Height;
            origin = origin.WithY(origin.Y + Math.Max(0, extraHeight) / 2);
        }
        base.RenderTextLayout(context, origin);
    }
}
