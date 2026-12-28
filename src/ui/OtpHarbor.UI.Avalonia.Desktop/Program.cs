using Avalonia;
using TOTP.Core.Platform;
using TOTP.Infrastructure.Services;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Camera.OpenCv;
using TOTP.Infrastructure.Logging;
using TOTP.DAL.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Serilog;
using System.Text.Json;
using TOTP.Infrastructure.Storage;
#if TOTP_PLATFORM_LINUX
using Avalonia.Media;
using Avalonia.Wayland;
#endif

namespace TOTP.Avalonia.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
#if TOTP_PLATFORM_LINUX
        if (args is ["--linux-keyring-probe"] or ["--linux-keyring-probe", "unavailable"])
        {
            Environment.ExitCode = LinuxKeyringProbe.RunAsync(expectUnavailable: args.Length == 2)
                .GetAwaiter().GetResult() ? 0 : 1;
            return;
        }
#endif
        if (args is ["--m3-native-probe"])
        {
            var probe = OpenCvNativeRuntimeProbe.Probe();
            if (!probe.IsAvailable)
                Console.Error.WriteLine($"OpenCV native probe failure: {probe.Failure}");
            Environment.ExitCode = probe.IsAvailable ? 0 : 2;
            return;
        }

        if (args is ["--m3-measurement-probe"])
        {
            var measurements = M3MeasurementProbe.Measure();
            Console.WriteLine(JsonSerializer.Serialize(measurements));
            Environment.ExitCode = measurements.NativeRuntimeAvailable ? 0 : 2;
            return;
        }

        try
        {
            using var instance = new SingleInstanceCoordinator(
                DesktopInstanceIdentity.CreateLock(),
                new NamedPipeActivationDispatcher(DesktopInstanceIdentity.PipeName));
            var activationRequest = ResolveActivationRequest(args);
            var outcome = instance.Start(activationRequest);
            if (outcome == SingleInstanceOutcome.ActivationRedirected) return;
            if (outcome == SingleInstanceOutcome.ActivationFailed)
            {
                Environment.ExitCode = 1;
                return;
            }

            var platformServices = DesktopPlatformServiceFactory.Create(
                migrateLegacyApplicationData: true);
            LoggingConfigurator.SetupEarlyLogger(args, platformServices.ApplicationPaths);
            ApplyLoggingLevelPreference(platformServices);
            ApplyInterfaceScalePreference(platformServices);

            var configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
                .AddEnvironmentVariables("TOTP_")
                .Build();
            VaultFileNameMigration.MigrateIfUsingDefaultPath(
                configuration,
                platformServices.ApplicationPaths,
                platformServices.FileSecurity);

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            Log.Fatal(
                "Avalonia process boundary failed with exception type {ExceptionType}.",
                exception.GetType().FullName);
            Environment.ExitCode = 1;
        }
        finally
        {
            LoggingConfigurator.Shutdown();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect();
#if TOTP_PLATFORM_LINUX
        builder = builder
            .With(new FontManagerOptions
            {
                FontFallbacks =
                [
                    new FontFallback
                    {
                        FontFamily = new FontFamily("avares://TOTP.UI.Avalonia.Desktop/Assets/Fonts#Harbor Chinese"),
                        UnicodeRange = UnicodeRange.Parse("U+3000-303F, U+3400-9FFF, U+FF00-FFEF")
                    }
                ]
            })
            .With(new WaylandPlatformOptions
            {
                AppId = Environment.GetEnvironmentVariable("FLATPAK_ID") ?? "io.github.legends.otp-harbor"
            })
            .UseWaylandWithFallback();
#endif
#if DEBUG
        builder = builder.WithDeveloperTools();
#endif
        return builder;
    }

    internal static ApplicationActivationRequest ResolveActivationRequest(string[] args)
    {
#if DEBUG
        if (args is ["--debug-bulk-add-synthetic-accounts"])
            return ApplicationActivationRequest.DebugBulkAddSyntheticAccounts();
        if (args is ["--debug-bulk-delete-synthetic-accounts"])
            return ApplicationActivationRequest.DebugBulkDeleteSyntheticAccounts();
        if (args is ["--debug-import-accounts", var filePath]
            && !string.IsNullOrWhiteSpace(filePath))
            return ApplicationActivationRequest.DebugImportAccounts(Path.GetFullPath(filePath));
        if (args is ["--debug-delete-all-accounts"])
            return ApplicationActivationRequest.DebugDeleteAllAccounts();
        if (args is ["--debug-import-icon-pack", var iconPackPath]
            && !string.IsNullOrWhiteSpace(iconPackPath))
            return ApplicationActivationRequest.DebugImportIconPack(Path.GetFullPath(iconPackPath));
#endif
        return ApplicationActivationRequest.ActivateMainWindow();
    }

    private static void ApplyInterfaceScalePreference(DesktopPlatformServices platformServices)
    {
        try
        {
            using var preferencesStore = new AppPreferencesStore(
                platformServices.ApplicationPaths.PreferencesFilePath,
                NullLogger<AppPreferencesStore>.Instance,
                platformServices.FileSecurity);
            if (AvaloniaInterfaceScaleBootstrapper.ApplyFromPreferences(preferencesStore))
                Log.Information("Applied the saved Avalonia interface-scale preference.");
        }
        catch (Exception exception)
        {
            Log.Warning(
                "The saved Avalonia interface scale could not be applied. Using system scaling. Exception type: {ExceptionType}.",
                exception.GetType().FullName);
        }
    }

    private static void ApplyLoggingLevelPreference(DesktopPlatformServices platformServices)
    {
        try
        {
            using var preferencesStore = new AppPreferencesStore(
                platformServices.ApplicationPaths.PreferencesFilePath,
                NullLogger<AppPreferencesStore>.Instance,
                platformServices.FileSecurity);
            if (AvaloniaLoggingPreferenceBootstrapper.ApplyFromPreferences(
                    preferencesStore,
                    LoggingConfigurator.ManualOverrideLevel))
            {
                Log.Information("Applied the saved minimum logging-level preference.");
            }
        }
        catch (Exception exception)
        {
            Log.Warning(
                "The saved minimum logging level could not be applied. Using the active default. Exception type: {ExceptionType}.",
                exception.GetType().FullName);
        }
    }
}
