using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SkiaSharp;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Shared.Import;
using TOTP.Avalonia.Shared.Sync;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Security;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class MainWindowSmokeTests
{
    [AvaloniaTheory]
    [InlineData("en-US", "Work")]
    [InlineData("de-DE", "Arbeit")]
    [InlineData("fr-FR", "Travail")]
    [InlineData("es-ES", "Trabajo")]
    public async Task CaptureWindowsStoreCampaign(string culture, string workName)
    {
        var root = Environment.GetEnvironmentVariable("OTP_HARBOR_STORE_CAPTURE_OUTPUT");
        if (string.IsNullOrWhiteSpace(root)) return;
        var output = Directory.CreateDirectory(Path.Combine(root, culture)).FullName;

        var main = new MainWindow();
        try
        {
            using var flags = new AvaloniaLanguageFlagProvider();
            var localization = new AvaloniaLocalizationService(main.Resources, new AvaloniaStringCatalog(), flags);
            localization.ApplyCulture(culture);
            main.Resources["DesktopWindowCornerRadius"] = new CornerRadius(8);
            var work = new AccountGroup(Guid.NewGuid(), workName, "#4F6BED");
            var issuers = new[] { "Studio", "Archive", "Workshop", "Research", "Library", "Projects" };
            IReadOnlyList<Account> demo = issuers.Select((name, index) =>
                new Account(Guid.NewGuid(), name, "JBSWY3DPEHPK3PXP", $"Demo {index + 1}")
                    .WithGroupMembership(work, index % 2 == 0)
                    .WithFavorite(index is 0 or 2)).ToArray();
            var manager = new Mock<IAccountManager>();
            manager.Setup(service => service.GetAllOtpEntriesSortedAsync()).ReturnsAsync(Result.Ok(demo));
            var dialogs = new LayoutDialogs();
            var preferences = new TestSettingsService();
            using var accounts = new AccountListViewModel(manager.Object, Mock.Of<IAccountTotpService>(),
                Mock.Of<IAsyncClipboardService>(), Mock.Of<IAccountQrCodeService>(),
                Mock.Of<IAvaloniaQrImageFactory>(), dialogs, localization, settingsService: preferences);
            using var shell = CreateStoreShell(accounts, localization, dialogs, preferences);
            main.DataContext = shell;
            main.Title = "OTP Harbor";
            main.Show();
            Dispatcher.UIThread.RunJobs();
            await WaitForStoreShellAsync(main, shell);
            var codes = new[] { "246810", "581307", "719405", "832016", "164592", "907438" };
            var colors = new[] { "#4F46AA", "#14697D", "#8B4863", "#275C9F", "#2B7461", "#784D98" };
            var artwork = new[]
            {
                "M12,2 L22,12 L12,22 L2,12 Z", "M4,5 H20 V9 H4 Z M4,12 H20 V16 H4 Z",
                "M12,2 L22,20 H2 Z", "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z",
                "M12,3 A9,9 0 1,1 12,21 A9,9 0 1,1 12,3 Z", "M5,3 H19 V21 L12,17 L5,21 Z"
            };
            for (var index = 0; index < accounts.Accounts.Count; index++)
            {
                var row = accounts.Accounts[index];
                row.UpdateCode(codes[index], 8 + index * 3, 30, codes[(index + 1) % codes.Length]);
                row.UpdateNextTokenPreference(true);
                row.UpdateBrand(BrandInfo.Generic(row.Issuer) with
                {
                    BackgroundBrush = SolidColorBrush.Parse(colors[index]),
                    IconData = artwork[index]
                });
            }

            Assert.Equal(380, main.ClientSize.Width);
            double allAccountsHeight = main.ClientSize.Height;
            CaptureStoreWindow(main, output, "accounts-light", ThemeVariant.Light, scale: 2);
            CaptureStoreWindow(main, output, "accounts-dark", ThemeVariant.Dark, scale: 2);
            var workCard = accounts.Groups.Single(group => group.Id == work.Id);
            workCard.SelectCommand.Execute(null);
            await WaitForStoreShellAsync(main, shell, () => accounts.Accounts.Count == 3 && main.ClientSize.Height < allAccountsHeight);
        }
        finally { main.Close(); }

    }

    private static MainWindowViewModel CreateStoreShell(AccountListViewModel accounts,
        IAvaloniaLocalizationService localization, LayoutDialogs dialogs, TestSettingsService preferences,
        AvaloniaStartupOutcome startupOutcome = AvaloniaStartupOutcome.ReadyUnlocked,
        NativeFilePickerViewModel? fileImport = null, SyncPanelViewModel? sync = null)
    {
        var authorization = new LayoutAuthorization();
        var validation = new PasswordValidationService();
        var startup = new Mock<IAvaloniaStartupCoordinator>();
        startup.Setup(service => service.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(startupOutcome);
        var picker = Mock.Of<IAvaloniaFilePicker>();
        return new MainWindowViewModel(startup.Object, authorization,
            new PasswordUnlockViewModel(authorization, localization),
            new PasswordSetupViewModel(authorization, validation, localization),
            accounts, new SettingsPageViewModel(preferences, localization),
            new AuthorizationSettingsViewModel(authorization, dialogs, localization, validation, settingsService: preferences),
            fileImport ?? new NativeFilePickerViewModel(picker, Mock.Of<IExportService>(), Mock.Of<IAccountManager>(),
                Mock.Of<IAccountImportService>(), dialogs, validation, Mock.Of<IPlatformFileSecurity>(),
                preferences, Mock.Of<IPlatformFolderLauncher>(), localization),
            new CameraScannerViewModel(Mock.Of<IQrScannerRunner>(), Mock.Of<IQrImageDecoder>(), picker,
                Mock.Of<IQrPayloadValidator>(), Mock.Of<IAvaloniaQrImageFactory>(), Mock.Of<IUiScheduler>(),
                NullLogger<CameraScannerViewModel>.Instance, Mock.Of<IQrAccountImportService>(), dialogs, localization),
            new UpdateCheckViewModel(Mock.Of<IPortableUpdateService>(service => service.IsPackageManaged),
                Mock.Of<IUpdateInstallerLauncher>(), localization),
            new DiagnosticsViewModel(Mock.Of<ISupportDiagnosticsService>(), localization),
            localization, Mock.Of<IAvaloniaCameraScannerDialogService>(), preferences, sync: sync);
    }

    private static async Task WaitForStoreShellAsync(MainWindow window, MainWindowViewModel shell, Func<bool>? condition = null)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var startup = Named<Grid>(window, "DesktopStartupContent");
        for (var attempt = 0; attempt < 160; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            if (shell.IsShellVisible && startup.Opacity == 1 && (condition?.Invoke() ?? true))
                return;
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellation);
        }
        Assert.Fail("The account shell did not settle into its expected layout.");
    }

    private static void CaptureStoreWindow(Window window, string output, string name, ThemeVariant theme, double scale = 1)
    {
        window.RequestedThemeVariant = theme;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var size = PixelSize.FromSize(window.ClientSize, scale);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        using var encoded = new MemoryStream();
        bitmap.Save(encoded, PngBitmapEncoderOptions.Default);
        using var pixels = SKBitmap.Decode(encoded.ToArray());
        Assert.Equal(0, pixels.GetPixel(0, 0).Alpha);
        Assert.Equal(0, pixels.GetPixel(size.Width - 1, size.Height - 1).Alpha);
        File.WriteAllBytes(Path.Combine(output, $"{name}.png"), encoded.ToArray());
    }
}
