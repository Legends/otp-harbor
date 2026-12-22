using System.Security.Cryptography;
using System.Text;
using TOTP.Core.Platform;
using TOTP.Infrastructure.Services;
#if TOTP_PLATFORM_LINUX
using TOTP.Platform.Linux;
#endif

namespace TOTP.Avalonia.Desktop.Startup;

internal static class DesktopInstanceIdentity
{
    private static readonly string UserScope = CreateUserScope();

#if TOTP_PLATFORM_LINUX
    private static readonly string? FlatpakRuntimeDirectory = GetFlatpakRuntimeDirectory();
#endif

    public static string PipeName =>
#if TOTP_PLATFORM_LINUX
        FlatpakRuntimeDirectory is { } directory ? Path.Combine(directory, "otp-harbor.activation") :
#endif
        $"totp-manager-avalonia-v2-{UserScope}-activation";

    public static IInstanceLock CreateLock() =>
#if TOTP_PLATFORM_LINUX
        FlatpakRuntimeDirectory is { } directory ? new LinuxDirectoryInstanceLock(directory) :
#endif
        new NamedMutexInstanceLock($"totp-manager-avalonia-v2-{UserScope}-instance");

#if TOTP_PLATFORM_LINUX
    private static string? GetFlatpakRuntimeDirectory()
    {
        if (!File.Exists("/.flatpak-info")) return null;

        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var appId = Environment.GetEnvironmentVariable("FLATPAK_ID");
        if (string.IsNullOrEmpty(runtime) || !Path.IsPathFullyQualified(runtime) ||
            string.IsNullOrEmpty(appId) || appId is "." or ".." || Path.GetFileName(appId) != appId)
        {
            throw new InvalidOperationException("The Flatpak app runtime directory could not be resolved.");
        }

        // Flatpak shares this per-user directory between launches of the same app ID.
        return Path.Combine(runtime, "app", appId);
    }
#endif

    private static string CreateUserScope()
    {
        var bytes = Encoding.UTF8.GetBytes(Environment.UserName);
        try
        {
            return Convert.ToHexString(SHA256.HashData(bytes))[..16];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
