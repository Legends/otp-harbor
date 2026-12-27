using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using SkiaSharp;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Shared.Controls;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class LinuxPopupChromeTests
{
    [AvaloniaTheory]
    [InlineData(false, 420)]
    [InlineData(true, 760)]
    public void NativePopups_FillTheirCornersWhenTransparencyIsUnavailable(bool dark, int width)
    {
        var applicationStyles = Application.Current!.Styles;
        var linuxStyles = (IStyle)AvaloniaXamlLoader.Load(
            new Uri("avares://TOTP.UI.Avalonia.Desktop/Styles/LinuxDialogStyles.axaml"));
        applicationStyles.Add(linuxStyles);

        var menu = new ContextMenu { ItemsSource = new[] { new MenuItem { Header = "Edit account" } } };
        menu.Classes.Add("account-context-menu");
        var menuHost = new Button { Content = "Account", ContextMenu = menu };
        var picker = new ComboBox { ItemsSource = new[] { "Light", "Dark" } };
        var search = new SearchableComboBox { ItemsSource = new[] { "Account" } };
        Popup? pickerPopup = null;
        Popup? searchPopup = null;
        picker.TemplateApplied += (_, args) => pickerPopup = args.NameScope.Find<Popup>("PART_Popup");
        search.TemplateApplied += (_, args) => searchPopup = args.NameScope.Find<Popup>("PART_Popup");
        var panel = new StackPanel { Children = { menuHost, picker, search } };
        var window = new Window
        {
            Content = panel,
            Width = width,
            Height = 410,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };

        var options = HeadlessTestApplication.PlatformOptions;
        var originalOverlayPopups = options.OverlayPopups;
        try
        {
            options.OverlayPopups = false;
            window.Show();
            menu.Open(menuHost);
            CheckMenuFrame(menu);
            menu.Close();

            picker.IsDropDownOpen = true;
            var dropDown = Assert.IsType<Border>(pickerPopup!.Child);
            CheckFrame(dropDown, () => dropDown.CornerRadius);
            picker.IsDropDownOpen = false;

            searchPopup!.IsOpen = true;
            var searchFrame = Assert.IsType<Border>(searchPopup.Child);
            CheckFrame(searchFrame, () => searchFrame.CornerRadius, () => searchFrame.BoxShadow);
        }
        finally
        {
            window.Close();
            options.OverlayPopups = originalOverlayPopups;
            applicationStyles.Remove(linuxStyles);
        }
    }

    [AvaloniaTheory]
    [InlineData("en", false, 520)]
    [InlineData("de", true, 900)]
    public void CloseSettingsTooltip_UsesTheLocaleAndFollowsItsPopupTransparency(string language, bool dark, int width)
    {
        var applicationStyles = Application.Current!.Styles;
        var linuxStyles = (IStyle)AvaloniaXamlLoader.Load(
            new Uri("avares://TOTP.UI.Avalonia.Desktop/Styles/LinuxDialogStyles.axaml"));
        applicationStyles.Add(linuxStyles);
        var options = HeadlessTestApplication.PlatformOptions;
        var originalOverlayPopups = options.OverlayPopups;
        var window = new SettingsWindow
        {
            Width = width,
            Height = 480,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        var catalog = new AvaloniaStringCatalog();
        var localization = new AvaloniaLocalizationService(window.Resources, catalog);
        try
        {
            options.OverlayPopups = false;
            localization.ApplyCulture(language);
            window.FindControl<Border>("SettingsImportProgressOverlay")!.IsVisible = false;
            window.Show();
            var close = window.FindControl<Button>("CloseSettingsButton")!;
            ToolTip.SetIsOpen(close, true);
            var toolTipProperty = Assert.Single(AvaloniaPropertyRegistry.Instance.GetRegisteredAttached(typeof(Button)),
                property => property.OwnerType == typeof(ToolTip) && property.Name == nameof(ToolTip));
            var toolTip = Assert.IsType<ToolTip>(close.GetValue(toolTipProperty));
            Assert.Equal(catalog.Get(AvaloniaStringKeys.CloseSettings, CultureInfo.GetCultureInfo(language)), toolTip.Content);
            CheckFrame(toolTip, () => toolTip.CornerRadius);
            ToolTip.SetIsOpen(close, false);
        }
        finally
        {
            window.Close();
            options.OverlayPopups = originalOverlayPopups;
            applicationStyles.Remove(linuxStyles);
        }
    }

    private static void CheckMenuFrame(ContextMenu menu)
    {
        var border = Assert.IsAssignableFrom<ISolidColorBrush>(menu.BorderBrush).Color;
        CheckFrame(menu, () => menu.CornerRadius, opaqueBorder: new SKColor(border.R, border.G, border.B));
    }

    private static void CheckCornerPixels(PopupRoot popup, bool opaque, SKColor? opaqueBorder = null)
    {
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(popup.Bounds.Size, 1), new Vector(96, 96));
        bitmap.Render(popup);
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        using var pixels = SKBitmap.Decode(stream.ToArray());
        foreach (var corner in new[] { pixels.GetPixel(0, 0), pixels.GetPixel(pixels.Width - 1, 0),
                     pixels.GetPixel(0, pixels.Height - 1), pixels.GetPixel(pixels.Width - 1, pixels.Height - 1) })
        {
            if (opaque)
            {
                Assert.Equal(255, corner.Alpha);
                if (opaqueBorder is { } border)
                    Assert.Equal(border, corner);
            }
            else
            {
                Assert.True(corner.Alpha < 255, $"The rounded corner retained an opaque pixel ({corner}).");
            }
        }
    }

    private static void CheckFrame(Control surface, Func<CornerRadius> radius, Func<BoxShadows>? shadow = null,
        SKColor? opaqueBorder = null)
    {
        var popup = Assert.IsType<PopupRoot>(TopLevel.GetTopLevel(surface));
        Assert.Equal(WindowTransparencyLevel.Transparent, popup.ActualTransparencyLevel);
        var originalRadius = radius();
        Assert.True(originalRadius.TopLeft > 0);
        var originalShadow = shadow?.Invoke();
        CheckCornerPixels(popup, false);

        SetTransparency(popup, WindowTransparencyLevel.None);
        Assert.Equal(default, radius());
        if (shadow is not null)
            Assert.Equal(0, shadow().Count);
        CheckCornerPixels(popup, true, opaqueBorder);

        SetTransparency(popup, WindowTransparencyLevel.Transparent);
        Assert.Equal(originalRadius, radius());
        Assert.Equal(originalShadow, shadow?.Invoke());
        CheckCornerPixels(popup, false);
    }

    private static void SetTransparency(PopupRoot popup, WindowTransparencyLevel level)
    {
        // Headless reports the requested level when the popup applies its template.
        popup.TransparencyLevelHint = [level];
        var template = popup.Template;
        popup.Template = null;
        popup.ApplyTemplate();
        popup.Template = template;
        popup.ApplyTemplate();
        popup.UpdateLayout();
        Assert.Equal(level, popup.ActualTransparencyLevel);
    }
}
