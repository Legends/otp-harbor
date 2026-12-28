using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TOTP.Avalonia.Shared.Controls;

/// <summary>
/// A compact countdown indicator that renders the remaining period as a circular arc.
/// The numeric value is intentionally composed by the host so it remains accessible
/// and uses the same typography as the surrounding account row.
/// </summary>
public sealed class CountdownRing : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<CountdownRing, double>(nameof(Value));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<CountdownRing, double>(nameof(Maximum), 1d);

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<CountdownRing, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> IndicatorBrushProperty =
        AvaloniaProperty.Register<CountdownRing, IBrush?>(nameof(IndicatorBrush));

    public static readonly StyledProperty<IBrush?> ExpiringBrushProperty =
        AvaloniaProperty.Register<CountdownRing, IBrush?>(nameof(ExpiringBrush));

    public static readonly StyledProperty<bool> IsExpiringProperty =
        AvaloniaProperty.Register<CountdownRing, bool>(nameof(IsExpiring));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<CountdownRing, double>(nameof(StrokeThickness), 3d);

    static CountdownRing()
    {
        AffectsRender<CountdownRing>(
            ValueProperty,
            MaximumProperty,
            TrackBrushProperty,
            IndicatorBrushProperty,
            ExpiringBrushProperty,
            IsExpiringProperty,
            StrokeThicknessProperty);
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? IndicatorBrush
    {
        get => GetValue(IndicatorBrushProperty);
        set => SetValue(IndicatorBrushProperty, value);
    }

    public IBrush? ExpiringBrush
    {
        get => GetValue(ExpiringBrushProperty);
        set => SetValue(ExpiringBrushProperty, value);
    }

    public bool IsExpiring
    {
        get => GetValue(IsExpiringProperty);
        set => SetValue(IsExpiringProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var diameter = Math.Min(Bounds.Width, Bounds.Height);
        var thickness = Math.Clamp(StrokeThickness, 1d, Math.Max(1d, diameter / 2d));
        if (diameter <= thickness) return;

        var center = new Point(Bounds.Width / 2d, Bounds.Height / 2d);
        var radius = diameter / 2d - thickness / 2d;
        var trackPen = new Pen(TrackBrush ?? Brushes.Transparent, thickness);
        context.DrawEllipse(null, trackPen, center, radius, radius);

        var maximum = Math.Max(1d, Maximum);
        var progress = Math.Clamp(Value / maximum, 0d, 1d);
        if (progress <= 0d) return;

        var indicatorBrush = IsExpiring && ExpiringBrush is not null
            ? ExpiringBrush
            : IndicatorBrush;
        var indicatorPen = new Pen(
            indicatorBrush ?? Brushes.Transparent,
            thickness,
            lineCap: PenLineCap.Round);

        if (progress >= 0.999d)
        {
            context.DrawEllipse(null, indicatorPen, center, radius, radius);
            return;
        }

        var startAngle = -Math.PI / 2d;
        var endAngle = startAngle + progress * Math.PI * 2d;
        var start = PointOnCircle(center, radius, startAngle);
        var end = PointOnCircle(center, radius, endAngle);

        var geometry = new StreamGeometry();
        using (var geometryContext = geometry.Open())
        {
            geometryContext.BeginFigure(start, isFilled: false);
            geometryContext.ArcTo(
                end,
                new Size(radius, radius),
                rotationAngle: 0d,
                isLargeArc: progress > 0.5d,
                sweepDirection: SweepDirection.Clockwise);
        }

        context.DrawGeometry(null, indicatorPen, geometry);
    }

    private static Point PointOnCircle(Point center, double radius, double angle) =>
        new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
}
