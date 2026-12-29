using TOTP.Core.Platform;
#if TOTP_PLATFORM_LINUX
using TOTP.Platform.Linux;
using TOTP.Platform.Unix;
#else
using System.Security.Cryptography;
using System.Text;
using TOTP.Infrastructure.Services;
#endif

namespace TOTP.Avalonia.Desktop.Startup;

internal static class DesktopInstanceIdentity
{
#if TOTP_PLATFORM_LINUX
    private const UnixFileMode PrivateDirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly string? FlatpakRuntimeDirectory = GetFlatpakRuntimeDirectory();
    private static readonly string InstanceDirectory =
        FlatpakRuntimeDirectory ?? LinuxDirectoryInstanceLock.NativeInstanceDirectory;

    public static string PipeName => Path.Combine(InstanceDirectory, "otp-harbor.activation");

    public static IInstanceLock CreateLock()
    {
        if (OperatingSystem.IsLinux() && FlatpakRuntimeDirectory is null)
        {
            Directory.CreateDirectory(InstanceDirectory, PrivateDirectoryMode);
            new UnixFileSecurity().RestrictDirectoryToCurrentUser(InstanceDirectory);
        }

        return new LinuxDirectoryInstanceLock(InstanceDirectory);
    }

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
#else
    private static readonly string UserScope = CreateUserScope();

    public static string PipeName => $"otp-harbor-avalonia-v2-{UserScope}-activation";

    public static IInstanceLock CreateLock() =>
        // The compatibility lock prevents an older binary opening the same profile.
        new NamedMutexInstanceLock(
            $"otp-harbor-avalonia-v2-{UserScope}-instance",
            $"totp-manager-avalonia-v2-{UserScope}-instance");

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
#endif
}
