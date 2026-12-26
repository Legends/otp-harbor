using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using TOTP.Avalonia.Shared.Styles;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class SharedButtonStylesTests
{
    [AvaloniaTheory]
    [InlineData("Light", 360, "#006CCF", "#0051BA", "#0873D3", "#0064CE", "#0759A9", "#062F70", "#EDF6FF", "#D6E8FE")]
    [InlineData("Dark", 800, "#655FD0", "#544BCC", "#6C62D5", "#6456D7", "#5143B4", "#392BA0", "#273055", "#181C3C")]
    [InlineData("HighContrast", 360, "#FFFF00", "#FFFF00", "#FFFFFF", "#FFFFFF", "#FFFF00", "#FFFF00", "#1C1C1C", "#333333")]
    public void Buttons_RenderThemeColorsAndKeepContentCentered(
        string themeName, int width, string normalStart, string normalEnd, string hoverStart, string hoverEnd,
        string pressedStart, string pressedEnd, string secondaryHover, string secondaryPressed)
    {
        var theme = themeName switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => AvaloniaThemeVariants.HighContrast
        };
        var primary = new Button { Classes = { "primary" }, Content = "Continue" };
        var secondary = new Button { Classes = { "secondary" }, Content = "Back" };
        var warning = new Button { Classes = { "warning" }, Content = "Warning" };
        var danger = new Button { Classes = { "danger" }, Content = "Delete" };
        var window = new Window
        {
            Width = width,
            Height = 220,
            RequestedThemeVariant = theme,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 8, Children = { primary, secondary, warning, danger } }
        };

        try
        {
            window.Show();
            window.UpdateLayout();
            var primaryPresenter = Presenter(primary);
            AssertPrimary(normalStart, normalEnd, "BrushButtonPrimaryBorder");
            var point = Center(primary);

            window.MouseMove(point);
            Assert.True(primary.IsPointerOver);
            AssertPrimary(hoverStart, hoverEnd, "BrushButtonPrimaryHoverBorder");

            window.MouseDown(point, MouseButton.Left);
            Assert.True(primary.IsPressed);
            AssertPrimary(pressedStart, pressedEnd, "BrushButtonPrimaryPressedBorder");
            window.MouseUp(point, MouseButton.Left);
            AssertPrimary(hoverStart, hoverEnd, "BrushButtonPrimaryHoverBorder");

            window.MouseMove(default);
            Assert.True(secondary.Focus());
            Assert.True(primary.Focus(NavigationMethod.Tab));
            AssertPrimary(normalStart, normalEnd, "BrushFocus");
            primary.IsEnabled = false;
            Assert.True(primary.Opacity < 1);
            AssertCentered(primaryPresenter);

            var secondaryPresenter = Presenter(secondary);
            Assert.Equal(BrushColor("BrushSurface"), SolidColor(secondaryPresenter.Background));
            point = Center(secondary);
            window.MouseMove(point);
            Assert.Equal(Color.Parse(secondaryHover), SolidColor(secondaryPresenter.Background));
            window.MouseDown(point, MouseButton.Left);
            Assert.Equal(Color.Parse(secondaryPressed), SolidColor(secondaryPresenter.Background));
            AssertCentered(secondaryPresenter);
            window.MouseUp(point, MouseButton.Left);

            AssertRole(warning, "Warning");
            AssertRole(danger, "Danger");

            void AssertRole(Button button, string role)
            {
                var presenter = Presenter(button);
                var center = Center(button);
                Assert.Equal(BrushColor($"Brush{role}"), SolidColor(presenter.Background));
                window.MouseMove(center);
                Assert.Equal(BrushColor($"Brush{role}Hover"), SolidColor(presenter.Background));
                window.MouseDown(center, MouseButton.Left);
                Assert.Equal(BrushColor($"Brush{role}Pressed"), SolidColor(presenter.Background));
                Assert.Equal(BrushColor($"BrushOn{role}"), SolidColor(presenter.Foreground));
                AssertCentered(presenter);
                window.MouseUp(center, MouseButton.Left);
            }

            void AssertPrimary(string start, string end, string border)
            {
                if (theme == AvaloniaThemeVariants.HighContrast)
                {
                    Assert.Equal(Color.Parse(start), SolidColor(primaryPresenter.Background));
                }
                else
                {
                    var gradient = Assert.IsAssignableFrom<ILinearGradientBrush>(primaryPresenter.Background);
                    Assert.Equal(new[] { Color.Parse(start), Color.Parse(end) }, gradient.GradientStops.Select(stop => stop.Color));
                }

                Assert.Equal(BrushColor(border), SolidColor(primaryPresenter.BorderBrush));
                Assert.Equal(BrushColor("BrushOnAccent"), SolidColor(primaryPresenter.Foreground));
                AssertCentered(primaryPresenter);
            }

            Color BrushColor(string key)
            {
                Assert.True(window.TryFindResource(key, theme, out var resource));
                return SolidColor(Assert.IsAssignableFrom<IBrush>(resource));
            }

            Point Center(Button button) =>
                button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        }
        finally
        {
            window.Close();
        }
    }

    private static ContentPresenter Presenter(Button button) =>
        Assert.Single(button.GetVisualDescendants().OfType<ContentPresenter>(),
            child => child.Name == "PART_ContentPresenter" && ReferenceEquals(child.TemplatedParent, button));

    private static Color SolidColor(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static void AssertCentered(ContentPresenter presenter)
    {
        Assert.Equal(HorizontalAlignment.Center, presenter.HorizontalContentAlignment);
        Assert.Equal(VerticalAlignment.Center, presenter.VerticalContentAlignment);
    }
}
