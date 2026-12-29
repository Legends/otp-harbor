using Avalonia;

namespace TOTP.Avalonia.Desktop.Platform;

internal static class DesktopWindowSizing
{
    private const double AutomaticHeightRatio = 0.9;

    public static double AutomaticHeightLimit(double availableHeight) =>
        Math.Max(1, Math.Floor(availableHeight * AutomaticHeightRatio));

    public static Size AvailableSize(PixelRect workingArea, double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0) scale = 1;
        return new Size(
            Math.Max(1, Math.Floor(workingArea.Width / scale)),
            Math.Max(1, Math.Floor(workingArea.Height / scale)));
    }
}
