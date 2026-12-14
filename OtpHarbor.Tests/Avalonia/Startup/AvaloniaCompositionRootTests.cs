using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Icons;
using TOTP.Core.Platform;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Infrastructure.Icons;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Services;
using TOTP.Platform.Windows;
using TOTP.Platform.Windows.Security;
using AppLifetime = TOTP.Core.Services.Interfaces.IApplicationLifetime;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Camera.OpenCv;

namespace TOTP.Tests.Avalonia.Startup;

public sealed class AvaloniaCompositionRootTests
{
    [Theory]
    [InlineData(true, "package-manager", false)]
    [InlineData(false, "direct", true)]
    public void BuildDistributionConfiguration_AppliesFlatpakPolicyAfterOverrides(bool isFlatpak, string mode, bool enabled)
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AutoUpdate:DistributionMode"] = "direct",
            ["AutoUpdate:Enabled"] = "true"
        });

        var configuration = AvaloniaCompositionRoot.BuildDistributionConfiguration(builder, isFlatpak);

        Assert.Equal(mode, configuration["AutoUpdate:DistributionMode"]);
        Assert.Equal(enabled, configuration.GetValue<bool>("AutoUpdate:Enabled"));
    }

    [Fact]
    public void Build_RegistersAvaloniaPlatformContracts()
    {
        var desktopLifetimeMock = new Mock<IClassicDesktopStyleApplicationLifetime>();
        var desktopLifetime = desktopLifetimeMock.Object;
        var languageFlags = new Mock<ILanguageFlagProvider>().Object;

        using var services = AvaloniaCompositionRoot.Build(desktopLifetime, languageFlags);
        Assert.IsType<TOTP.Infrastructure.Logging.LogSwitchService>(services.GetRequiredService<ILogSwitchService>());
        Assert.IsType<TOTP.Avalonia.Shared.Diagnostics.GitHubIssueReporter>(
            services.GetRequiredService<TOTP.Avalonia.Shared.Diagnostics.IGitHubIssueReporter>());
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Trace,
            services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.Extensions.Logging.LoggerFilterOptions>>().Value.MinLevel);

        Assert.Same(
            desktopLifetime,
            services.GetRequiredService<IClassicDesktopStyleApplicationLifetime>());
        Assert.NotNull(services.GetRequiredService<IUiScheduler>());
        Assert.NotNull(services.GetRequiredService<AppLifetime>());
        Assert.IsType<WindowsApplicationPaths>(
            services.GetRequiredService<IPlatformApplicationPaths>());
        Assert.IsType<WindowsFileSecurity>(
            services.GetRequiredService<IPlatformFileSecurity>());
        Assert.NotNull(services.GetRequiredService<IConfiguration>());
        Assert.IsType<PortableSettingsService>(
            services.GetRequiredService<ISettingsService>());
        Assert.IsType<PortableAuthorizationService>(
            services.GetRequiredService<IAuthorizationService>());
        Assert.IsType<PlatformQuickUnlockEnrollment>(
            services.GetRequiredService<IPlatformQuickUnlockEnrollment>());
        Assert.IsType<WindowsPlatformQuickUnlock>(
            services.GetRequiredService<IPlatformQuickUnlock>());
        Assert.IsType<WindowsCngUnattendedUnlock>(services.GetRequiredService<IPlatformUnattendedUnlock>());
        Assert.Contains(services.GetRequiredService<IPlatformUnattendedUnlock>(), services.GetServices<IPlatformQuickUnlock>());
        Assert.IsType<AvaloniaHelloPromptWindowHandleProvider>(
            services.GetRequiredService<IHelloPromptWindowHandleProvider>());
        Assert.IsType<HelloGate>(services.GetRequiredService<IHelloGate>());
        Assert.IsType<AccountManager>(
            services.GetRequiredService<IAccountManager>());
        Assert.IsType<AvaloniaStartupCoordinator>(
            services.GetRequiredService<IAvaloniaStartupCoordinator>());
        Assert.IsType<AvaloniaExceptionBoundary>(
            services.GetRequiredService<AvaloniaExceptionBoundary>());
        Assert.IsType<MainWindowViewModel>(
            services.GetRequiredService<MainWindowViewModel>());
        Assert.IsType<PasswordUnlockViewModel>(
            services.GetRequiredService<PasswordUnlockViewModel>());
        Assert.IsType<PasswordSetupViewModel>(
            services.GetRequiredService<PasswordSetupViewModel>());
        var accountList = Assert.IsType<AccountListViewModel>(
            services.GetRequiredService<AccountListViewModel>());
        var brandIcons = services.GetRequiredService<IBrandIconPackService>();
        var iconPackImporters = services.GetServices<IIconPackImporter>().ToArray();
        Assert.Equal(4, iconPackImporters.Length);
        Assert.IsType<OtpHarborIconPackImporter>(iconPackImporters[0]);
        Assert.NotNull(services.GetRequiredService<IIconPackImporterResolver>());
        Assert.IsType<CustomIconImporter>(
            services.GetRequiredService<ICustomIconImporter>());
        Assert.IsType<SimpleIconsBrandIconPackService>(brandIcons);
        Assert.Contains(
            accountList.EditorBrandIconOptions,
            option => option.IsCustomPickerAction);
        Assert.IsType<AccountQrCodeService>(
            services.GetRequiredService<IAccountQrCodeService>());
        Assert.IsType<QrAccountImportService>(
            services.GetRequiredService<IQrAccountImportService>());
        Assert.IsType<AvaloniaQrImageFactory>(
            services.GetRequiredService<IAvaloniaQrImageFactory>());
        Assert.IsType<AvaloniaFilePicker>(
            services.GetRequiredService<IAvaloniaFilePicker>());
        Assert.IsType<OpenCvQrImageDecoder>(
            services.GetRequiredService<IQrImageDecoder>());
        Assert.IsType<AvaloniaPlatformFolderLauncher>(
            services.GetRequiredService<IPlatformFolderLauncher>());
        Assert.IsType<WindowsDiagnosticLogEmailService>(
            services.GetRequiredService<IDiagnosticLogEmailService>());
        Assert.IsType<AvaloniaDialogService>(
            services.GetRequiredService<IAvaloniaDialogService>());
        Assert.IsType<AvaloniaCameraScannerDialogService>(
            services.GetRequiredService<IAvaloniaCameraScannerDialogService>());
        Assert.IsType<AvaloniaQrPreviewDialogService>(
            services.GetRequiredService<IAvaloniaQrPreviewDialogService>());
        Assert.IsType<AvaloniaLocalizationService>(
            services.GetRequiredService<IAvaloniaLocalizationService>());
        Assert.Same(languageFlags, services.GetRequiredService<ILanguageFlagProvider>());
        Assert.IsType<NativeFilePickerViewModel>(
            services.GetRequiredService<NativeFilePickerViewModel>());
        Assert.IsType<NamedPipeActivationListener>(
            services.GetRequiredService<IActivationListener>());
        Assert.IsType<SettingsPageViewModel>(
            services.GetRequiredService<SettingsPageViewModel>());
        Assert.IsType<AuthorizationSettingsViewModel>(
            services.GetRequiredService<AuthorizationSettingsViewModel>());
        Assert.IsType<AsyncClipboardService>(
            services.GetRequiredService<IAsyncClipboardService>());
        Assert.Same(
            services.GetRequiredService<IdleMonitoringBackgroundService>(),
            services.GetRequiredService<IActivityHeartbeat>());
        Assert.NotNull(services.GetRequiredService<AvaloniaBackgroundServiceCoordinator>());
        desktopLifetimeMock.VerifySet(
            value => value.ShutdownMode = ShutdownMode.OnMainWindowClose,
            Times.Once);
    }
}
