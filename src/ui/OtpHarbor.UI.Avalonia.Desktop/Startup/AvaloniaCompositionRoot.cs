using TOTP.Infrastructure.Sync;
using TOTP.Core.Security;
using TOTP.Avalonia.Shared.Sync;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using System.Globalization;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Platform;
using TOTP.Core.Services.Interfaces;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Infrastructure.Extensions;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Services;
using TOTP.Camera.OpenCv;
using TOTP.Avalonia.Desktop.Localization;
using Serilog;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Shared.Diagnostics;
using TOTP.Core.Backup;
using TOTP.Core.Common;
using TOTP.Infrastructure.Storage;
using TOTP.Infrastructure.Logging;
using AppLifetime = TOTP.Core.Services.Interfaces.IApplicationLifetime;
#if TOTP_PLATFORM_WINDOWS
using TOTP.Platform.Windows;
using TOTP.Platform.Windows.Security;
#elif TOTP_PLATFORM_MACOS
using TOTP.Platform.MacOS;
using TOTP.Platform.MacOS.Security;
#elif TOTP_PLATFORM_LINUX
using TOTP.Platform.Linux;
using TOTP.Platform.Linux.Security;
#endif

namespace TOTP.Avalonia.Desktop.Startup;

public static class AvaloniaCompositionRoot
{
    public static IConfigurationRoot BuildDistributionConfiguration(IConfigurationBuilder builder, bool isFlatpak)
    {
        if (isFlatpak)
        {
            builder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AutoUpdate:DistributionMode"] = "package-manager",
                ["AutoUpdate:Enabled"] = "false"
            });
        }

        return builder.Build();
    }

    public static ServiceProvider Build(
        IClassicDesktopStyleApplicationLifetime desktopLifetime,
        ILanguageFlagProvider? languageFlags = null)
    {
        ArgumentNullException.ThrowIfNull(desktopLifetime);
        desktopLifetime.ShutdownMode = ShutdownMode.OnMainWindowClose;

        var services = new ServiceCollection();
        var platformServices = DesktopPlatformServiceFactory.Create();
        var configurationBuilder = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddEnvironmentVariables("TOTP_");
        var configuration = BuildDistributionConfiguration(
            configurationBuilder, OperatingSystem.IsLinux() && File.Exists("/.flatpak-info"));

        services.AddSingleton(desktopLifetime);
        services.AddSingleton(Application.Current?.Resources ?? new ResourceDictionary());
        services.AddSingleton<AvaloniaStringCatalog>();
        services.AddSingleton<IAvaloniaLocalizationService, AvaloniaLocalizationService>();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IDiagnosticEnvironmentProvider>(provider => new DiagnosticEnvironmentProvider(
            typeof(AvaloniaCompositionRoot).Assembly,
#if DEBUG
            "debug",
#else
            configuration["AutoUpdate:DistributionMode"] ?? "direct",
#endif
            () => desktopLifetime.MainWindow,
            getApplicationVersion: () => AboutApplicationVersion.Read(provider.GetRequiredService<IApplicationVersionProvider>())));
        services.AddSingleton<IGitHubIssueReporter>(provider => new GitHubIssueReporter(
            provider.GetRequiredService<IDiagnosticEnvironmentProvider>(),
            uri => desktopLifetime.MainWindow?.Launcher.LaunchUriAsync(uri) ?? Task.FromResult(false),
            provider.GetRequiredService<ILogger<GitHubIssueReporter>>()));
#if DEBUG
        services.AddSingleton(new OnboardingPreviewOptions(
            bool.TryParse(configuration["Debug:ShowOnboardingOnStartup"], out var showOnboarding)
                && showOnboarding,
            configuration["Debug:OnboardingTheme"]?.Trim().ToLowerInvariant() switch
            {
                "light" => global::Avalonia.Styling.ThemeVariant.Light,
                "dark" => global::Avalonia.Styling.ThemeVariant.Dark,
                _ => null
            }));
#else
        services.AddSingleton(new OnboardingPreviewOptions(false));
#endif
        services.AddSingleton<IPlatformApplicationPaths>(platformServices.ApplicationPaths);
        services.AddSingleton(LoggingConfigurator.SessionLogReader);
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace)
            .AddSerilog(Log.Logger, dispose: false));
        services.AddSingleton<ILogSwitchService>(_ => new LogSwitchService(
            LogSwitchService.SharedSwitch.MinimumLevel.ToAppLevel(),
            LoggingConfigurator.ManualOverrideLevel.HasValue));
#if TOTP_PLATFORM_WINDOWS
        services.AddSingleton<IPlatformUnattendedUnlock, WindowsCngUnattendedUnlock>();
        services.AddSingleton<IPlatformQuickUnlock>(provider => provider.GetRequiredService<IPlatformUnattendedUnlock>());
        services.AddSingleton<IPlatformSessionEventSource, TOTP.Platform.Windows.WindowsSessionEventSource>();
        services.AddSingleton<IHelloPromptWindowHandleProvider, AvaloniaHelloPromptWindowHandleProvider>();
        services.AddSingleton<IHelloVerificationRequester, WindowsHelloVerificationRequester>();
        services.AddSingleton<IHelloGate, HelloGate>();
        services.AddSingleton<IPlatformQuickUnlock, WindowsPlatformQuickUnlock>();
        services.AddSingleton<IWindowsEmailComposer, WindowsEmailComposer>();
        services.AddSingleton<IDiagnosticLogEmailService, WindowsDiagnosticLogEmailService>();
#elif TOTP_PLATFORM_MACOS
        services.AddSingleton<IPlatformUnattendedUnlock>(provider => new SecretStoreUnattendedUnlock(
            new MacOSKeychainSecretStore(new MacOSKeychainNative(requireUserPresence: false),
                provider.GetRequiredService<ILogger<MacOSKeychainSecretStore>>()),
            TOTP.Core.Security.Models.PlatformQuickUnlockContract.MacOSUnattendedProvider,
            provider.GetRequiredService<ILogger<SecretStoreUnattendedUnlock>>()));
        services.AddSingleton<IPlatformQuickUnlock>(provider => provider.GetRequiredService<IPlatformUnattendedUnlock>());
        services.AddSingleton<IMacOSSessionStateReader, MacOSSessionStateReader>();
        services.AddSingleton<IPlatformSessionEventSource, MacOSSessionEventSource>();
        services.AddSingleton<ICameraAccessProbe, MacOSCameraAccessProbe>();
        services.AddSingleton<IMacOSKeychainNative, MacOSKeychainNative>();
        services.AddSingleton<MacOSKeychainSecretStore>();
        services.AddSingleton<IPlatformSecretStore>(provider =>
            provider.GetRequiredService<MacOSKeychainSecretStore>());
        services.AddSingleton<IPlatformQuickUnlock, MacOSPlatformQuickUnlock>();
        services.AddSingleton<IDiagnosticLogEmailService, ShellDiagnosticLogEmailService>();
#elif TOTP_PLATFORM_LINUX
        services.AddSingleton<IPlatformUnattendedUnlock>(provider => new SecretStoreUnattendedUnlock(
            provider.GetRequiredService<LinuxSecretServiceStore>(),
            TOTP.Core.Security.Models.PlatformQuickUnlockContract.LinuxUnattendedProvider,
            provider.GetRequiredService<ILogger<SecretStoreUnattendedUnlock>>()));
        services.AddSingleton<IPlatformQuickUnlock>(provider => provider.GetRequiredService<IPlatformUnattendedUnlock>());
        services.AddSingleton<ILinuxSessionMonitorRuntime, LinuxSessionMonitorRuntime>();
        services.AddSingleton<IPlatformSessionEventSource, LinuxSessionEventSource>();
        if (!File.Exists("/.flatpak-info"))
        {
            services.AddSingleton<ILinuxCameraDeviceAccess, LinuxCameraDeviceAccess>();
            services.AddSingleton<ICameraAccessProbe, LinuxCameraAccessProbe>();
        }
        services.AddSingleton<ILinuxSecretServiceRuntime, LinuxSecretServiceRuntime>();
        services.AddSingleton<LinuxSecretServiceStore>();
        services.AddSingleton<IPlatformSecretStore>(provider =>
            provider.GetRequiredService<LinuxSecretServiceStore>());
        services.AddSingleton<ILinuxPamAuthenticationRuntime, LinuxPamAuthenticationRuntime>();
        services.AddSingleton<LinuxPamQuickUnlock>();
        services.AddSingleton<IPlatformQuickUnlock>(p => new LinuxSessionPinUnlock(
            (enroll, token) => PromptForPinAsync(p, enroll, token)));
        services.AddSingleton<LinuxSystemAuthentication>();
        // Keep both provider IDs routable for existing envelopes. A dedicated
        // PAM profile is an explicit site choice for new enrollments.
        if (File.Exists(LinuxPamAuthenticationRuntime.ServiceProfilePath))
        {
            services.AddSingleton<IPlatformQuickUnlock>(CreateLinuxSystemUnlock);
            services.AddSingleton<IPlatformQuickUnlock>(p => p.GetRequiredService<LinuxPamQuickUnlock>());
        }
        else
        {
            services.AddSingleton<IPlatformQuickUnlock>(p => p.GetRequiredService<LinuxPamQuickUnlock>());
            services.AddSingleton<IPlatformQuickUnlock>(CreateLinuxSystemUnlock);
        }
        services.AddSingleton<IDiagnosticLogEmailService, ShellDiagnosticLogEmailService>();
#else
        services.AddSingleton<IPlatformSessionEventSource, UnavailablePlatformSessionEventSource>();
        services.AddSingleton<IPlatformQuickUnlock, UnavailablePlatformQuickUnlock>();
        services.AddSingleton<IDiagnosticLogEmailService, ShellDiagnosticLogEmailService>();
#endif
        services.AddInfrastructure(
            configuration,
            platformServices.ApplicationPaths,
            platformServices.FileSecurity);
#if TOTP_PLATFORM_WINDOWS
        services.AddSingleton<IWindowsUpdateInstallerRuntime, WindowsUpdateInstallerRuntime>();
        services.AddSingleton<IUpdateInstallerLauncher, WindowsUpdateInstallerLauncher>();
        var windowsPaths = (WindowsApplicationPaths)platformServices.ApplicationPaths;
        var configuredVaultPath = configuration[StringsConstants.TokensStorageFilePathConfigKey];
        var activeVaultPath = string.IsNullOrWhiteSpace(configuredVaultPath)
            ? windowsPaths.VaultFilePath
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(configuredVaultPath));
        services.AddSingleton<ILegacyVaultRecoveryService>(provider =>
            new LegacyVaultRecoveryService(
                activeVaultPath,
                Path.Combine(windowsPaths.LegacyApplicationDataDirectory,
                    StringsConstants.LegacyTokensStorageFileName),
                Path.Combine(windowsPaths.LegacyApplicationDataDirectory,
                    StringsConstants.AuthorizationEnvelopeFileName),
                Path.Combine(windowsPaths.ApplicationDataDirectory,
                    "older-vault-reviewed.state"),
                provider.GetRequiredService<IPlatformFileSecurity>(),
                provider.GetRequiredService<IMasterPasswordService>(),
                provider.GetRequiredService<IVaultSnapshotReader>()));
#endif
        services.AddSingleton(new AvaloniaUiScheduler(Dispatcher.UIThread));
        services.AddSingleton<IUiScheduler>(provider =>
            provider.GetRequiredService<AvaloniaUiScheduler>());
        services.AddSingleton<AppLifetime, AvaloniaApplicationLifetime>();
        services.AddSingleton<IActivationListener>(_ =>
            new NamedPipeActivationListener(DesktopInstanceIdentity.PipeName));
        services.AddSingleton<AvaloniaClipboardAccessor>();
        services.AddSingleton<AvaloniaWindowCoordinator>();
        if (languageFlags is null)
            services.AddSingleton<ILanguageFlagProvider, AvaloniaLanguageFlagProvider>();
        else
            services.AddSingleton(languageFlags);
        services.AddSingleton<IAvaloniaDialogService, AvaloniaDialogService>();
        services.AddSingleton<IAvaloniaCameraScannerDialogService,
            AvaloniaCameraScannerDialogService>();
        services.AddSingleton<IAvaloniaQrPreviewDialogService,
            AvaloniaQrPreviewDialogService>();
        services.AddSingleton<IAvaloniaFilePicker, AvaloniaFilePicker>();
        services.AddSingleton<IAutomaticBackupDestinationAdapter,
            AvaloniaAutomaticBackupDestinationAdapter>();
        services.AddSingleton<IAvaloniaQrImageFactory, AvaloniaQrImageFactory>();
        services.AddSingleton<IBrandIconResolver, BrandIconResolver>();
        services.AddSingleton<IPlatformFolderLauncher, AvaloniaPlatformFolderLauncher>();
        services.AddSingleton<IAsyncPlatformClipboard>(provider =>
            new AvaloniaPlatformClipboard(
                provider.GetRequiredService<AvaloniaClipboardAccessor>(),
                AvaloniaClipboardOwnershipPolicy.ForCurrentProcess(),
                provider.GetRequiredService<ILogger<AvaloniaPlatformClipboard>>()));
        services.AddSingleton<AsyncClipboardService>();
        services.AddSingleton<IAsyncClipboardService>(provider =>
            provider.GetRequiredService<AsyncClipboardService>());
        services.AddSingleton<IPlatformCapabilityReport, AvaloniaPlatformCapabilityReport>();
        services.AddSingleton<IAvaloniaStartupCoordinator, AvaloniaStartupCoordinator>();
        services.AddSingleton<AvaloniaExceptionBoundary>();
        services.AddSingleton<SessionLockPolicyBackgroundService>();
        services.AddSingleton<IdleMonitoringBackgroundService>();
        services.AddSingleton(provider => new AvaloniaBackgroundServiceCoordinator(
            [
                provider.GetRequiredService<SessionLockPolicyBackgroundService>(),
                provider.GetRequiredService<IdleMonitoringBackgroundService>()
            ],
            provider.GetRequiredService<ILogger<AvaloniaBackgroundServiceCoordinator>>()));
        services.AddSingleton<IActivityHeartbeat>(provider =>
            provider.GetRequiredService<IdleMonitoringBackgroundService>());
        services.AddSingleton<AvaloniaActivityMonitor>();
        if (OperatingSystem.IsLinux() && File.Exists("/.flatpak-info"))
            services.AddSingleton<ICameraSessionFactory, FlatpakCameraSessionFactory>();
        else
            services.AddSingleton<ICameraSessionFactory, OpenCvCameraSessionFactory>();
        services.AddSingleton<IQrScannerRunner, OpenCvQrScannerRunner>();
        services.AddSingleton<IQrImageDecoder, OpenCvQrImageDecoder>();
        services.AddSingleton<PasswordUnlockViewModel>();
        services.AddSingleton<PasswordSetupViewModel>();
        services.AddSingleton(provider => new AccountListViewModel(
            provider.GetRequiredService<IAccountManager>(),
            provider.GetRequiredService<IAccountTotpService>(),
            provider.GetRequiredService<IAsyncClipboardService>(),
            provider.GetRequiredService<IAccountQrCodeService>(),
            provider.GetRequiredService<IAvaloniaQrImageFactory>(),
            provider.GetRequiredService<IAvaloniaDialogService>(),
            provider.GetRequiredService<IAvaloniaLocalizationService>(),
            settingsService: provider.GetRequiredService<ISettingsService>(),
            qrPreviewDialogs: provider.GetRequiredService<IAvaloniaQrPreviewDialogService>(),
            brandIconResolver: provider.GetRequiredService<IBrandIconResolver>(),
            brandIconPackService: provider.GetRequiredService<IBrandIconPackService>(),
            filePicker: provider.GetRequiredService<IAvaloniaFilePicker>(),
            exportService: provider.GetRequiredService<IExportService>(),
            accountImportService: provider.GetRequiredService<IAccountImportService>(),
            authorizationService: provider.GetRequiredService<IAuthorizationService>(),
            automaticBackup: provider.GetRequiredService<IAutomaticBackupCoordinator>()));
        services.AddSingleton<TOTP.Avalonia.Shared.Storage.StorageLocationsViewModel>(provider => new(
            provider.GetRequiredService<IApplicationStorageLocations>(),
            provider.GetRequiredService<IAsyncClipboardService>(),
            provider.GetRequiredService<IAvaloniaLocalizationService>().GetString,
            provider.GetRequiredService<IPlatformFolderLauncher>()));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<SettingsPageViewModel>(
            provider,
            (Func<bool>)(() => AvaloniaInterfaceScaleBootstrapper.IsAvailable(
                desktopLifetime.MainWindow?.TryGetPlatformHandle()?.HandleDescriptor))));
        services.AddSingleton<TOTP.Avalonia.Shared.About.AboutViewModel>(provider => new(
            provider.GetRequiredService<IAvaloniaLocalizationService>().GetString,
            () => AboutApplicationVersion.Read(provider.GetRequiredService<IApplicationVersionProvider>()),
            uri => desktopLifetime.MainWindow?.Launcher.LaunchUriAsync(uri) ?? Task.FromResult(false)));
        services.AddSingleton<AuthorizationSettingsViewModel>();
        services.AddSingleton<NativeFilePickerViewModel>();
        services.AddSingleton<CameraScannerViewModel>();
        services.AddSingleton(provider => new UpdateCheckViewModel(
            provider.GetRequiredService<IPortableUpdateService>(),
            provider.GetRequiredService<IUpdateInstallerLauncher>(),
            provider.GetRequiredService<IAvaloniaLocalizationService>(),
            installedVersionProvider: () => AboutApplicationVersion.Read(provider.GetRequiredService<IApplicationVersionProvider>())));
        services.AddSingleton<DiagnosticsViewModel>();
#if TOTP_PLATFORM_WINDOWS
        services.AddSingleton<WindowsSyncIdentity>();
        services.AddSingleton<ISyncIdentity>(provider => provider.GetRequiredService<WindowsSyncIdentity>());
        services.AddSingleton<ISyncDiscovery>(provider => provider.GetRequiredService<WindowsSyncIdentity>());
#elif TOTP_PLATFORM_LINUX
        if (!File.Exists("/.flatpak-info"))
        {
            services.AddSingleton<ISyncIdentity, SecretStoreSyncIdentity>();
            services.AddSingleton<ISyncDiscovery, DesktopSyncDiscovery>();
        }
#endif
#if TOTP_PLATFORM_WINDOWS || TOTP_PLATFORM_LINUX
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ISyncIdentity)))
        {
            services.AddSingleton<IDeviceSync>(provider => new DeviceSyncService(
                true, provider.GetRequiredService<IAccountDAL>(),
                provider.GetRequiredService<IAuthorizationService>(), provider.GetRequiredService<ISyncIdentity>(),
                provider.GetRequiredService<ISyncDiscovery>(), provider.GetRequiredService<IAutomaticBackupCoordinator>(),
                provider.GetRequiredService<SyncRecovery>(), provider.GetRequiredService<ILogger<DeviceSyncService>>()));
            services.AddSingleton(provider => new SyncPanelViewModel(
                provider.GetRequiredService<IDeviceSync>(),
                provider.GetRequiredService<IAvaloniaLocalizationService>().GetString,
                provider.GetRequiredService<IQrCodeService>(),
                promptForPassword: (prompt, token) => provider.GetRequiredService<IAvaloniaDialogService>()
                    .PromptForPasswordAsync(new Presentation.Dialogs.PasswordDialogRequest(
                        prompt.Title, prompt.Message, prompt.Confirm, prompt.Cancel, prompt.Required, prompt.Required,
                        InputLabel: prompt.Label), token)));
        }
#endif
        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient(provider => new MainWindow
        {
            DataContext = provider.GetRequiredService<MainWindowViewModel>(),
            ClipboardAccessor = provider.GetRequiredService<AvaloniaClipboardAccessor>(),
            WindowCoordinator = provider.GetRequiredService<AvaloniaWindowCoordinator>(),
            ActivityMonitor = provider.GetRequiredService<AvaloniaActivityMonitor>()
        });

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        provider.GetRequiredService<IAvaloniaLocalizationService>()
            .ApplyCulture(CultureInfo.CurrentUICulture.Name);
        return provider;
    }

#if TOTP_PLATFORM_LINUX
    private static IPlatformQuickUnlock CreateLinuxSystemUnlock(IServiceProvider provider) =>
        new LinuxPamQuickUnlock(provider.GetRequiredService<LinuxSystemAuthentication>(),
            provider.GetRequiredService<IPlatformSecretStore>(), provider.GetRequiredService<ILogger<LinuxPamQuickUnlock>>());

    private static async Task<string?> PromptForPinAsync(IServiceProvider provider, bool enroll, CancellationToken token)
    {
        var catalog = provider.GetRequiredService<IAvaloniaLocalizationService>();
        string Text(string key) => catalog.GetString(key);
        var help = Text(AvaloniaStringKeys.AppPinHelp);
        var request = new Presentation.Dialogs.PasswordDialogRequest(Text(AvaloniaStringKeys.AppPinTitle),
            enroll ? help : Text(AvaloniaStringKeys.AppPinUnlock), Text(enroll ? AvaloniaStringKeys.Enable : AvaloniaStringKeys.Unlock),
            Text(AvaloniaStringKeys.Cancel), help, help,
            (value, _) => Task.FromResult<string?>(LinuxSessionPinUnlock.IsValidPin(value) ? null : help),
            RequireConfirmation: enroll, ConfirmationRequiredMessage: help, MismatchMessage: Text(AvaloniaStringKeys.AppPinMismatch),
            InputLabel: Text(AvaloniaStringKeys.AppPinTitle), ConfirmationLabel: Text(AvaloniaStringKeys.ConfirmAppPin));
        return await Dispatcher.UIThread.InvokeAsync(() => provider.GetRequiredService<IAvaloniaDialogService>()
            .PromptForPasswordAsync(request, token));
    }
#endif
}
