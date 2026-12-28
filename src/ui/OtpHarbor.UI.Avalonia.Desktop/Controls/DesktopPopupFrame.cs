using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace TOTP.Avalonia.Desktop.Controls;

internal sealed class DesktopPopupFrame : AvaloniaObject
{
    private const string OpaqueFrameClass = "opaque-popup-frame";

    public static readonly AttachedProperty<bool> UseOpaqueFallbackProperty =
        AvaloniaProperty.RegisterAttached<DesktopPopupFrame, PopupRoot, bool>("UseOpaqueFallback");

    static DesktopPopupFrame()
    {
        UseOpaqueFallbackProperty.Changed.AddClassHandler<PopupRoot>((popup, _) => UpdateFrame(popup));
        TopLevel.ActualTransparencyLevelProperty.Changed.AddClassHandler<PopupRoot>((popup, _) => UpdateFrame(popup));
        ContentControl.ContentProperty.Changed.AddClassHandler<PopupRoot>((popup, change) =>
        {
            if (change.OldValue is Control oldFrame)
                oldFrame.Classes.Remove(OpaqueFrameClass);
            UpdateFrame(popup);
        });
    }

    public static bool GetUseOpaqueFallback(PopupRoot popup) => popup.GetValue(UseOpaqueFallbackProperty);

    public static void SetUseOpaqueFallback(PopupRoot popup, bool value) => popup.SetValue(UseOpaqueFallbackProperty, value);

    private static void UpdateFrame(PopupRoot popup)
    {
        // The popup has its own transparency level, which may differ from that of the owner window.
        if (popup.Content is Control frame)
            frame.Classes.Set(OpaqueFrameClass,
                GetUseOpaqueFallback(popup) && popup.ActualTransparencyLevel == WindowTransparencyLevel.None);
    }
}
