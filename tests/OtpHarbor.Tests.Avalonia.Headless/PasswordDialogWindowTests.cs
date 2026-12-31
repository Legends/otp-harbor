using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Dialogs;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Import;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class PasswordDialogWindowTests
{
    [AvaloniaTheory]
    [InlineData("en", true)]
    [InlineData("fr", false)]
    public async Task PasswordPrompt_KeepsCallerProvidedFieldLabels(string culture, bool pin)
    {
        var catalog = new AvaloniaStringCatalog();
        var locale = CultureInfo.GetCultureInfo(culture);
        string Text(string key) => catalog.Get(key, locale);
        var title = Text(pin ? AvaloniaStringKeys.AppPinTitle : AvaloniaStringKeys.CreatePasswordHeading);
        var label = Text(pin ? AvaloniaStringKeys.AppPinTitle : AvaloniaStringKeys.NewPassword);
        var confirmation = Text(pin ? AvaloniaStringKeys.ConfirmAppPin : AvaloniaStringKeys.ConfirmPassword);
        var placeholder = pin ? null : Text(AvaloniaStringKeys.RepeatPasswordPlaceholder);
        var help = Text(pin ? AvaloniaStringKeys.AppPinHelp : AvaloniaStringKeys.InitialRestoreNewPasswordHelp);
        var owner = new Window { Width = 360, Height = 400 };
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(owner);
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        var request = new PasswordDialogRequest(title, help, Text(AvaloniaStringKeys.Enable), Text(AvaloniaStringKeys.Cancel),
            help, help, RequireConfirmation: true, ConfirmationRequiredMessage: help,
            MismatchMessage: Text(pin ? AvaloniaStringKeys.AppPinMismatch : AvaloniaStringKeys.PasswordMismatch),
            InputLabel: label, ConfirmationLabel: confirmation, ConfirmationPlaceholder: placeholder);
        PasswordDialogWindow? dialog = null;
        try
        {
            owner.Show();
            var showing = dialogs.PromptForPasswordAsync(request, TestContext.Current.CancellationToken);
            dialog = Assert.IsType<PasswordDialogWindow>(windows.CurrentActivationTarget);
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            var fields = dialog.GetVisualDescendants().OfType<RevealableSecretInput>().ToArray();
            Assert.Equal(new[] { label, confirmation }, fields.Select(input => input.AccessibleName));
            Assert.Equal(new[] { label, placeholder ?? confirmation }, fields.Select(input => input.PlaceholderText));
            Assert.All(fields, input => Assert.Equal(help, input.HelpText));
            SecretInputLayoutAssertions.PlaceholderFits(fields[1]);
            Assert.IsType<PasswordDialogViewModel>(dialog.DataContext).Cancel();
            Assert.Null(await showing);
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            owner.Close();
        }
    }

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
            Assert.False(dialog.FindControl<ProductTitleBar>("BackupDialogTitleBar")!.IsEffectivelyVisible);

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

    [AvaloniaTheory]
    [InlineData(328, 380, "fr", false)]
    [InlineData(328, 380, "de", false)]
    [InlineData(328, 380, "en", false)]
    [InlineData(328, 380, "es", true)]
    [InlineData(328, 380, "zh-Hans", true)]
    [InlineData(360, 230, "de", true)]
    [InlineData(416, 460, "es", true)]
    [InlineData(360, 380, "zh-Hans", false)]
    [InlineData(520, 460, "en", false)]
    [InlineData(520, 460, "de", false)]
    [InlineData(520, 460, "de", true)]
    public async Task BackupUnlock_ShowsLocalizedRestorePromptAndKeepsActionsReachable(
        int width, int height, string culture, bool dark)
    {
        var catalog = new AvaloniaStringCatalog();
        string Text(string key) => catalog.Get(key, CultureInfo.GetCultureInfo(culture));
        var title = Text(FileImportStringKeys.BackupPasswordTitle);
        var description = Text(AvaloniaStringKeys.InitialRestoreExportPasswordHelp);
        var required = Text(AvaloniaStringKeys.ImportPasswordRequired);
        var request = new PasswordDialogRequest(
            title, description, Text(AvaloniaStringKeys.RestoreBackup), Text(AvaloniaStringKeys.Cancel),
            required, Text(AvaloniaStringKeys.BackupValidationFailed), IsBackupUnlock: true);
        var previousEffect = new BlurEffect { Radius = 1 };
        var ownerContent = new Border { Effect = previousEffect };
        var owner = new Window
        {
            Width = width + 32,
            Height = height + 32,
            Content = ownerContent,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(owner);
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        PasswordDialogWindow? dialog = null;

        try
        {
            owner.Show();
            var showing = dialogs.PromptForPasswordAsync(request, TestContext.Current.CancellationToken);
            dialog = Assert.IsType<PasswordDialogWindow>(windows.CurrentActivationTarget);
            Assert.IsType<BlurEffect>(ownerContent.Effect);
            Assert.NotSame(previousEffect, ownerContent.Effect);
            dialog.RequestedThemeVariant = owner.RequestedThemeVariant;
            new AvaloniaLocalizationService(dialog.Resources, catalog).ApplyCulture(culture);
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            Assert.Equal(width, dialog.ClientSize.Width, 1);
            Assert.InRange(dialog.ClientSize.Height, 1, height);
            var model = Assert.IsType<PasswordDialogViewModel>(dialog.DataContext);

            var titleBar = dialog.FindControl<ProductTitleBar>("BackupDialogTitleBar")!;
            var icon = dialog.FindControl<TemplatedControl>("BackupDialogIcon")!;
            Assert.True(titleBar.IsEffectivelyVisible && icon.IsEffectivelyVisible);
            Assert.Equal(width <= 380 ? 48 : width <= 470 ? 72 : 104, icon.Bounds.Width);
            var titleSurface = titleBar.FindControl<Border>("TitleBarSurface")!;
            var titleBackground = Assert.IsAssignableFrom<ISolidColorBrush>(titleSurface.Background);
            Assert.Equal(0, titleBackground.Color.A);
            var themeSurface = Assert.IsAssignableFrom<ILinearGradientBrush>(Assert.IsType<Border>(dialog.Content).Background);
            Assert.Equal(Color.Parse(dark ? "#142136" : "#FBFDFF"), themeSurface.GradientStops[1].Color);
            Assert.Equal(Text(AvaloniaStringKeys.AppTitle), titleBar.Title);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == title);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == description);

            var input = dialog.FindControl<RevealableSecretInput>("PasswordInput")!;
            var textBox = Assert.Single(input.GetVisualDescendants().OfType<TextBox>());
            Assert.True(textBox.IsFocused);
            Assert.NotEqual('\0', textBox.PasswordChar);
            Assert.Equal(new Thickness(2), textBox.BorderThickness);
            Assert.Equal(Text(AvaloniaStringKeys.Password), input.AccessibleName);
            var scroll = Assert.Single(dialog.GetVisualDescendants().OfType<ScrollViewer>(),
                viewer => viewer.Content is StackPanel);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1);
            Assert.Equal(ScrollBarVisibility.Hidden, scroll.VerticalScrollBarVisibility);
            Assert.Equal(height <= 230, scroll.Extent.Height > scroll.Viewport.Height + 1);
            if (width == 520) Assert.InRange(dialog.ClientSize.Height, 1, 360);

            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = dialog.CaptureRenderedFrame();
                Assert.NotNull(frame);
                var theme = dark ? "dark" : "light";
                frame.Save(System.IO.Path.Combine(directory, $"backup-unlock-{width}-{height}-{culture}-{theme}.png"),
                    new PngBitmapEncoderOptions());
            }

            var actions = dialog.GetVisualDescendants().OfType<Button>().Where(button => button.IsCancel || button.IsDefault);
            LocalizedButtonAssertions.Check(dialog, culture);
            foreach (var button in actions)
            {
                var content = Assert.IsAssignableFrom<Control>(button.Content);
                var label = button.IsDefault
                    ? Assert.Single(content.GetVisualDescendants().OfType<TextBlock>())
                    : Assert.IsType<TextBlock>(content);
                if (button.IsDefault)
                {
                    var restoreIcon = Assert.Single(content.GetVisualDescendants().OfType<SymbolIcon>());
                    Assert.True(restoreIcon.IsEffectivelyVisible);
                    Assert.Equal(SymbolIconKind.BackupRestore, restoreIcon.Kind);
                }
                Assert.Equal(Text(button.IsDefault ? AvaloniaStringKeys.RestoreBackup : AvaloniaStringKeys.Cancel), label.Text);
                button.BringIntoView();
                dialog.UpdateLayout();
                var topLeft = button.TranslatePoint(default, scroll)!.Value;
                Assert.InRange(topLeft.X, -1, scroll.Viewport.Width - button.Bounds.Width + 1);
                Assert.InRange(topLeft.Y, -1, scroll.Viewport.Height - button.Bounds.Height + 1);
                AssertCentered();
                dialog.MouseMove(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), dialog)!.Value);
                Assert.True(button.IsPointerOver);
                AssertCentered();
                Assert.True(button.Focus(NavigationMethod.Tab));
                AssertCentered();
                button.IsEnabled = false;
                AssertCentered();
                button.IsEnabled = true;

                void AssertCentered()
                {
                    dialog.UpdateLayout();
                    Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);
                    var top = content.TranslatePoint(default, button)!.Value.Y;
                    Assert.Equal((button.Bounds.Height - content.Bounds.Height) / 2, top, tolerance: 1.0);
                }
            }

            await model.ConfirmAsync();
            dialog.UpdateLayout();
            Assert.Equal(required, model.ErrorMessage);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == required);
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(dialog.IsVisible);
            Assert.Null(await showing);
            Assert.Same(previousEffect, ownerContent.Effect);
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            owner.Close();
        }
    }
}
