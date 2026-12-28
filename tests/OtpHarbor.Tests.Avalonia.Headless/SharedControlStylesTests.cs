using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using TOTP.Avalonia.Shared.Styles;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class SharedControlStylesTests
{
    [AvaloniaTheory]
    [InlineData(false, 360)]
    [InlineData(true, 800)]
    public void TextInputAndSwitch_RenderSharedStateBrushes(bool highContrast, int width)
    {
        var textBox = new TextBox();
        var toggle = new ToggleSwitch { Classes = { "warning" }, IsChecked = true };
        var theme = highContrast ? AvaloniaThemeVariants.HighContrast : ThemeVariant.Light;
        var window = new Window
        {
            Width = width,
            Height = 180,
            RequestedThemeVariant = theme,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { textBox, toggle } }
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var inputBorder = FindPart(textBox, "PART_BorderElement");
            var inputPoint = InputPoint(inputBorder);
            Assert.Same(Resource("BrushControlBorder"), inputBorder.BorderBrush);
            window.MouseMove(inputPoint);
            Assert.Same(Resource("BrushControlBorderHover"), inputBorder.BorderBrush);
            Assert.True(textBox.Focus(NavigationMethod.Tab));
            Assert.Same(Resource("BrushFocus"), inputBorder.BorderBrush);

            var knob = FindPart(toggle, "SwitchKnobBounds");
            Assert.Same(Resource("BrushAccent"), knob.Background);
            var togglePoint = InputPoint(knob);
            window.MouseMove(togglePoint);
            Assert.Same(Resource("BrushAccentHover"), knob.Background);
            window.MouseDown(togglePoint, MouseButton.Left);
            Assert.Same(Resource("BrushAccentPressed"), knob.Background);
            window.MouseUp(togglePoint, MouseButton.Left);
            Assert.False(toggle.IsChecked);
            Assert.Same(Resource("BrushWarning"), FindPart(toggle, "OuterBorder").BorderBrush);
        }
        finally
        {
            window.Close();
        }

        Point InputPoint(Control element) =>
            element.TranslatePoint(new Point(element.Bounds.Width / 2, element.Bounds.Height / 2), window)!.Value;

        object Resource(string key)
        {
            Assert.True(window.TryFindResource(key, theme, out var resource));
            return Assert.IsAssignableFrom<object>(resource);
        }
    }

    private static Border FindPart(Control control, string name) =>
        Assert.Single(control.GetVisualDescendants().OfType<Border>(),
            child => child.Name == name && ReferenceEquals(child.TemplatedParent, control));
}
