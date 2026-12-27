using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using TOTP.Avalonia.Mobile.Views;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Enums;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(PreferredUnlockMethod.Password, false, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.Password, true, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.PlatformQuickUnlock, false, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.PlatformQuickUnlock, true, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential, false, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential, true, 390, 740, "en")]
    [InlineData(PreferredUnlockMethod.Password, false, 360, 340, "fr")]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential, true, 360, 340, "de")]
    [InlineData(PreferredUnlockMethod.PlatformQuickUnlock, false, 360, 340, "es")]
    [InlineData(PreferredUnlockMethod.PlatformDeviceCredential, false, 360, 340, "zh-Hans")]
    public async Task AndroidUnlockScreen_ShowsSelectedMethodAndKeepsPasswordRecoveryReachable(
        PreferredUnlockMethod method, bool dark, int width, int height, string culture)
    {
        var context = CreateContext(appLock: true, method: method, culture: culture);
        context.Authorization.Setup(service => service.IsUnlockMethodAvailableAsync(PreferredUnlockMethod.PlatformDeviceCredential))
            .ReturnsAsync(true);
        var model = context.Model;
        var view = CreateView(model);
        var window = new Window { Width = width, Height = height, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            await model.InitializeAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var screen = view.FindControl<UnlockScreenView>("UnlockScreen")!;
            var scroller = screen.FindControl<ScrollViewer>("UnlockScroller")!;
            var password = screen.FindControl<Button>("PasswordUnlockButton")!;
            var device = screen.FindControl<Button>("ScreenLockUnlockButton")!;
            var biometric = screen.FindControl<Button>("FingerprintUnlockButton")!;
            var alternative = screen.FindControl<Button>("UnlockAlternativeButton")!;
            Assert.True(screen.IsEffectivelyVisible);
            LocalizedButtonAssertions.Check(screen, culture);
            Assert.Equal(method == PreferredUnlockMethod.Password, password.IsEffectivelyVisible);
            Assert.Equal(method == PreferredUnlockMethod.PlatformDeviceCredential, device.IsEffectivelyVisible);
            Assert.Equal(method == PreferredUnlockMethod.PlatformQuickUnlock, biometric.IsEffectivelyVisible);
            Assert.Equal(method != PreferredUnlockMethod.Password, alternative.IsEffectivelyVisible);
            Assert.Equal(height > 460, screen.FindControl<Viewbox>("UnlockArtwork")!.IsEffectivelyVisible);
            Assert.Same(model.UnlockCommand, password.Command);
            Assert.Same(model.BiometricUnlockCommand, device.Command);
            Assert.Same(model.BiometricUnlockCommand, biometric.Command);

            foreach (var button in new[] { password, device, biometric, alternative }.Where(button => button.IsEffectivelyVisible))
            {
                Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);
                Assert.True(button.Bounds.Height >= 44);
                Assert.InRange(button.TranslatePoint(default, scroller)!.Value.X, 0, scroller.Bounds.Width - button.Bounds.Width + 1);
            }
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);
            Assert.Contains(screen.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == model.UnlockDescription);

            if (Environment.GetEnvironmentVariable("OTP_HARBOR_TEST_PREVIEW_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(System.IO.Path.Combine(directory, $"mobile-unlock-{method}-{dark}-{width}-{height}.png"),
                    new PngBitmapEncoderOptions());
            }

            if (method != PreferredUnlockMethod.Password)
            {
                alternative.Command!.Execute(null);
                window.UpdateLayout();
                Assert.True(password.IsEffectivelyVisible);
                Assert.False(device.IsEffectivelyVisible);
                Assert.False(biometric.IsEffectivelyVisible);
                Assert.Single(screen.GetVisualDescendants().OfType<RevealableSecretInput>());
                model.UnlockPassword = "synthetic input";
                alternative.Command!.Execute(null);
                Assert.Empty(model.UnlockPassword);
            }
        }
        finally { window.Close(); }
    }
}
