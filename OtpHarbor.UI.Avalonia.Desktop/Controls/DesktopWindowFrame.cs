using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TOTP.Avalonia.Desktop.Controls;

internal static class DesktopWindowFrame
{
    public static void Attach(Window window, Border frame, Control? surface = null)
    {
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == TopLevel.ActualTransparencyLevelProperty || change.Property == Window.CornerRadiusProperty)
                UpdateFrame();
        };

        if (surface is not null)
        {
            surface.SizeChanged += (_, _) => UpdateClip();
            frame.PropertyChanged += (_, change) =>
            {
                if (change.Property == Border.BorderThicknessProperty) UpdateClip();
            };
        }

        UpdateFrame();

        void UpdateFrame()
        {
            // An opaque window surface is rectangular even when its content requests rounded corners.
            frame.CornerRadius = window.ActualTransparencyLevel == WindowTransparencyLevel.None
                ? default
                : window.CornerRadius;
            UpdateClip();
        }

        void UpdateClip()
        {
            if (surface is null) return;
            var radius = frame.CornerRadius.TopLeft;
            surface.Clip = new RectangleGeometry
            {
                Rect = new Rect(surface.Bounds.Size),
                RadiusX = Math.Max(0, radius - frame.BorderThickness.Left),
                RadiusY = Math.Max(0, radius - frame.BorderThickness.Top)
            };
        }
    }
}
