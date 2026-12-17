using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using TOTP.Avalonia.Desktop.Dialogs;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Shared.Import;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class PasswordDialogWindowTests
{
    [AvaloniaTheory]
    [InlineData(360, 400, false, true)]
    [InlineData(360, 400, true, true)]
    [InlineData(520, 540, false, true)]
    [InlineData(520, 540, true, true)]
    [InlineData(360, 400, false, false)]
    [InlineData(520, 540, true, false)]
    public void PasswordPrompt_HasAVisibleFrameAndKeepsActionsInsideIt(int width, int height, bool dark, bool pin)
    {
        var catalog = new AvaloniaStringCatalog();
        string Text(string key) => catalog.Get(key, CultureInfo.GetCultureInfo("en"));
        var help = Text(pin ? AvaloniaStringKeys.AppPinHelp : FileImportStringKeys.BackupPasswordHelp);
        using var model = new PasswordDialogViewModel(new PasswordDialogRequest(
            Text(pin ? AvaloniaStringKeys.AppPinTitle : FileImportStringKeys.BackupPasswordTitle), help,
            Text(pin ? AvaloniaStringKeys.Enable : AvaloniaStringKeys.UnlockBackup), Text(AvaloniaStringKeys.Cancel),
            help, help, RequireConfirmation: pin, ConfirmationRequiredMessage: help,
            MismatchMessage: Text(AvaloniaStringKeys.AppPinMismatch)));
        var dialog = new PasswordDialogWindow
        {
            DataContext = model,
            Width = width,
            MaxHeight = height,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };

        try
        {
            dialog.Show();
            dialog.UpdateLayout();

            var frame = Assert.IsType<Border>(dialog.Content);
            var outline = Assert.IsAssignableFrom<ISolidColorBrush>(frame.BorderBrush);
            var surface = Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background);
            Assert.NotEqual(surface.Color, outline.Color);
            Assert.Equal(byte.MaxValue, outline.Color.A);
            Assert.True(frame.BorderThickness.Left > 0);
            Assert.Equal(frame.BorderThickness.Left, frame.BorderThickness.Top);
            Assert.Equal(frame.BorderThickness.Left, frame.BorderThickness.Right);
            Assert.Equal(frame.BorderThickness.Left, frame.BorderThickness.Bottom);
            Assert.Equal(dialog.ClientSize, frame.Bounds.Size);

            var actions = frame.GetVisualDescendants().OfType<Button>()
                .Where(button => button.IsDefault || button.IsCancel).ToArray();
            Assert.Equal(2, actions.Length);
            foreach (var action in actions)
            {
                var topLeft = action.TranslatePoint(default, frame)!.Value;
                var bottomRight = topLeft + new Vector(action.Bounds.Width, action.Bounds.Height);
                Assert.True(topLeft.X >= frame.BorderThickness.Left && topLeft.Y >= frame.BorderThickness.Top);
                Assert.True(bottomRight.X <= frame.Bounds.Width - frame.BorderThickness.Right);
                Assert.True(bottomRight.Y <= frame.Bounds.Height - frame.BorderThickness.Bottom);
            }
        }
        finally { dialog.Close(); }
    }
}
