using System.Reflection;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Mobile.Views;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Infrastructure.Security;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaFact]
    public async Task InitialRestore_ResultFadesOverSetupBeforeAuthenticationChoicesAppear()
    {
        const string backupPassword = "synthetic restore passphrase";
        var documents = new Mock<IMobileDocumentService>();
        documents.Setup(service => service.OpenEncryptedBackupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "synthetic.otphbp"));
        var exports = new Mock<IExportService>();
        var account = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP");
        exports.Setup(service => service.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(),
                It.IsAny<CancellationToken>()))
            .Returns((Stream _, string _, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> _,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                unlock(new(false, (_, _) => Task.FromResult(Result.Ok(new List<Account> { account }))), token));
        var imports = new Mock<IAccountImportService>();
        imports.Setup(service => service.PreviewNewVaultRestoreAsync(It.IsAny<IReadOnlyList<Account>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new AccountImportPreview(1, 0, ImportConflictStrategy.SkipExisting) { NewCount = 1 }));
        imports.Setup(service => service.RestoreBackupWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new AccountImportOutcome(AccountImportStatus.Completed, Added: 1)));
        var context = CreateContext(configured: false, documents: documents, exports: exports, imports: imports,
            passwordValidation: new PasswordValidationService());
        var model = context.Model;
        context.Authorization.Setup(service => service.ConfigurePasswordAsync(backupPassword, backupPassword))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Settings.Setup(service => service.SaveAsync()).ReturnsAsync(Result.Ok());
        var view = CreateView(model);
        var window = new Window { Width = 390, Height = 680, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });

        try
        {
            window.Show();
            await model.InitializeAsync();
            await model.FinishOnboardingAsync();
            var password = view.FindControl<FadingDeferredContent>("DeferredEncryptedAccountImportPasswordDialog")!;
            var confirmation = view.FindControl<FadingDeferredContent>("DeferredImportConfirmation")!;
            var result = view.FindControl<FadingDeferredContent>("DeferredImportResult")!;
            var authentication = view.FindControl<FadingDeferredContent>("DeferredQuickUnlockOffer")!;
            var clockType = typeof(Animatable).Assembly.GetType("Avalonia.Animation.ClockBase", true)!;
            var clock = Activator.CreateInstance(clockType, nonPublic: true)!;
            var pulse = clockType.GetMethod("Pulse", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var clockProperty = (AvaloniaProperty)typeof(Animatable)
                .GetField("ClockProperty", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var elapsed = TimeSpan.Zero;
            var fadedIn = new HashSet<FadingDeferredContent>();
            var fadedOut = new HashSet<FadingDeferredContent>();
            foreach (var dialog in new[] { password, confirmation, result, authentication })
            {
                dialog.SetValue(clockProperty, clock);
                dialog.PropertyChanged += (_, change) =>
                {
                    if (change.Property == Visual.OpacityProperty && dialog.Opacity is > 0 and < 1)
                        (dialog.IsRequested ? fadedIn : fadedOut).Add(dialog);
                };
            }

            var restoring = model.RestoreInitialBackupAsync();
            await WaitForAsync(() => password.IsRequested);
            CompleteFades();
            Assert.Equal(1, password.Opacity);
            model.ImportPassword = backupPassword;
            await model.UnlockImportBackupAsync();
            await WaitForAsync(() => result.IsRequested && !password.IsRequested);
            Assert.Empty(model.ImportPassword);
            Assert.Empty(Assert.Single(password.GetVisualDescendants().OfType<RevealableSecretInput>()).Text);
            Assert.False(password.IsHitTestVisible);
            Assert.True(context.State.IsConfigured && context.State.IsUnlocked);
            Assert.True(model.IsSetupVisible);
            Assert.False(authentication.IsRequested);
            Assert.False(confirmation.IsRequested);
            CompleteFades();
            Assert.False(password.IsVisible);
            Assert.False(confirmation.IsVisible);
            Assert.False(confirmation.IsEnabled);

            await model.DismissImportResultAsync();
            await restoring.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            Assert.True(authentication.IsRequested);
            Assert.False(model.IsSetupVisible);
            Assert.False(result.IsHitTestVisible);
            CompleteFades();
            Assert.False(result.IsVisible);
            Assert.Equal(3, fadedIn.Count);
            Assert.Equal(2, fadedOut.Count);

            void CompleteFades()
            {
                // Sample between the endpoints without relying on the render timer.
                pulse.Invoke(clock, [elapsed]);
                elapsed += TimeSpan.FromMilliseconds(80);
                pulse.Invoke(clock, [elapsed]);
                elapsed += TimeSpan.FromMilliseconds(120);
                pulse.Invoke(clock, [elapsed]);
                window.UpdateLayout();
            }
        }
        finally { window.Close(); }

        static async Task WaitForAsync(Func<bool> condition)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            while (!condition())
                await Task.Delay(10, timeout.Token);
        }
    }

    [AvaloniaTheory]
    [InlineData(360, 800, 334, "en")]
    [InlineData(360, 640, 300, "en")]
    [InlineData(390, 800, 360, "de")]
    [InlineData(430, 720, 350, "fr")]
    [InlineData(360, 580, 300, "es")]
    [InlineData(360, 640, 300, "zh-Hans")]
    [InlineData(320, 600, 300, "en", true)]
    [InlineData(320, 600, 300, "de", true)]
    [InlineData(360, 800, 360, "de", true)]
    [InlineData(375, 800, 400, "de", true)]
    [InlineData(390, 800, 360, "de", true)]
    [InlineData(360, 640, 300, "fr", true)]
    [InlineData(360, 640, 300, "es", true)]
    [InlineData(360, 640, 300, "zh-Hans", true)]
    public async Task BackupPasswordDialog_KeepsActionsAboveKeyboardAndRestoresAfterClosing(
        int width, int height, int keyboardHeight, string culture, bool initialRestore = false)
    {
        var documents = new Mock<IMobileDocumentService>();
        documents.Setup(service => service.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "synthetic.otphbp"));
        documents.Setup(service => service.OpenEncryptedBackupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "synthetic.otphbp"));
        var exports = new Mock<IExportService>();
        exports.Setup(service => service.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream _, string _, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> _,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                unlock(new(false, (_, _) => Task.FromResult(Result.Fail<List<Account>>("Synthetic wrong password"))), token));
        var context = CreateContext(configured: !initialRestore, culture: culture, documents: documents, exports: exports);
        await context.Model.InitializeAsync();
        if (initialRestore) await context.Model.FinishOnboardingAsync();
        else await context.Model.ShowSettingsAsync();
        var importing = initialRestore ? context.Model.RestoreInitialBackupAsync() : context.Model.ImportAccountFileAsync();
        Assert.True(context.Model.IsImportBackupPasswordVisible);
        var view = CreateView(context.Model);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Styles.Add(new StyleInclude(new Uri("avares://TOTP.Tests.Avalonia.Headless/"))
        {
            Source = new Uri("avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml")
        });
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var inputPane = typeof(MainView).GetMethod("UpdatePasswordConfirmationInputPane", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var keyboardTop = height - keyboardHeight;
            inputPane.Invoke(view, [InputPaneState.Open, new Rect(0, keyboardTop, width, keyboardHeight)]);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var actions = view.GetVisualDescendants().OfType<Button>().Where(button =>
                button.Command == context.Model.CancelImportBackupUnlockCommand || button.Command == context.Model.UnlockImportBackupCommand).ToArray();
            Assert.Equal(2, actions.Length);
            var unlock = Assert.Single(actions, button => button.Command == context.Model.UnlockImportBackupCommand);
            var expectedAction = initialRestore ? context.Model.ImportBackupText : context.Model.UnlockText;
            var actionLabel = Assert.Single(unlock.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == expectedAction);
            var overlay = view.GetVisualDescendants().OfType<Grid>().Single(control => control.Name == "EncryptedAccountImportPasswordDialog");
            LocalizedButtonAssertions.Check(overlay, culture);
            Assert.Single(actionLabel.TextLayout.TextLines);
            foreach (var action in actions)
            {
                var origin = action.TranslatePoint(default, window)!.Value;
                Assert.True(origin.Y >= 0 && origin.Y + action.Bounds.Height <= keyboardTop + 1,
                    $"Password action extends below the keyboard at {width}x{height} ({culture}).");
                Assert.True(action.Bounds.Height >= 44);
                window.MouseMove(action.TranslatePoint(new Point(4, 4), window)!.Value);
                action.Focus();
                window.UpdateLayout();
                Assert.Equal(global::Avalonia.Layout.VerticalAlignment.Center, action.VerticalContentAlignment);
                action.IsEnabled = false;
                window.UpdateLayout();
                Assert.Equal(global::Avalonia.Layout.VerticalAlignment.Center, action.VerticalContentAlignment);
                action.IsEnabled = true;
                Assert.All(action.GetVisualDescendants().OfType<TextBlock>(), label =>
                    Assert.True(label.TextLayout.Width <= label.Bounds.Width + 1, $"Password action is clipped in {culture}."));
            }
            var input = overlay.GetVisualDescendants().OfType<TOTP.Avalonia.Shared.Controls.RevealableSecretInput>().Single();
            var scroll = overlay.GetVisualDescendants().OfType<ScrollViewer>().First();
            void AssertVisible()
            {
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal(view.Bounds.Height, overlay.Bounds.Height);
                var y = input.TranslatePoint(default, scroll)!.Value.Y;
                Assert.True(y >= -1 && y + input.Bounds.Height <= scroll.Bounds.Height + 1,
                    $"Password field at {y} with height {input.Bounds.Height} in viewport {scroll.Bounds.Height} ({culture}).");
                Assert.True(unlock.TranslatePoint(default, window)!.Value.Y + unlock.Bounds.Height <= keyboardTop + 1);
            }
            AssertVisible();
            view.VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top;
            view.Height = keyboardTop + keyboardHeight / 2;
            AssertVisible();
            view.Height = keyboardTop;
            AssertVisible();
            // Some resized windows report the keyboard relative to the already reduced viewport.
            inputPane.Invoke(view, [InputPaneState.Open, new Rect(0, keyboardTop - keyboardHeight, width, keyboardHeight)]);
            AssertVisible();
            view.Height = height;
            inputPane.Invoke(view, [InputPaneState.Closed, default(Rect)]);
            window.UpdateLayout();
            Assert.Equal(new Thickness(16), overlay.GetVisualDescendants().OfType<Border>().Single(control => control.Name == "ImportPasswordDialogSurface").Margin);
            view.Height = keyboardTop;
            window.UpdateLayout();
            inputPane.Invoke(view, [InputPaneState.Open, new Rect(0, keyboardTop - keyboardHeight, width, keyboardHeight)]);
            AssertVisible();
            inputPane.Invoke(view, [InputPaneState.Closed, default(Rect)]);
            context.Model.ImportPassword = "Synthetic pending password";
            context.Model.CancelImportBackupUnlockCommand.Execute(null);
            await importing;
            Assert.False(context.Model.IsImportBackupPasswordVisible);
            Assert.Empty(context.Model.ImportPassword);
        }
        finally { window.Close(); }
    }
}
