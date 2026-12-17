using Tmds.DBus.Protocol;

namespace TOTP.Platform.Linux.Security;

public interface ILinuxSecretServiceRuntime
{
    bool IsPlatformSupported { get; }
    bool HasSessionBus { get; }
    Task<bool> IsSecretStoreReachableAsync(CancellationToken cancellationToken);
    Task<bool> StoreAsync(string reference, ReadOnlyMemory<byte> encodedSecret, CancellationToken cancellationToken);
    Task<byte[]?> RetrieveAsync(string reference, int maximumLength, CancellationToken cancellationToken);
    Task DeleteAsync(string reference, CancellationToken cancellationToken);
}

public sealed class LinuxSecretServiceRuntime : ILinuxSecretServiceRuntime
{
    public bool IsPlatformSupported => LinuxLibSecret.IsAvailable;

    public bool HasSessionBus => !string.IsNullOrWhiteSpace(
        Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"));

    public Task<bool> StoreAsync(string reference, ReadOnlyMemory<byte> encodedSecret, CancellationToken cancellationToken) =>
        LinuxLibSecret.StoreAsync(reference, encodedSecret, cancellationToken);

    public Task<byte[]?> RetrieveAsync(string reference, int maximumLength, CancellationToken cancellationToken) =>
        LinuxLibSecret.RetrieveAsync(reference, maximumLength, cancellationToken);

    public Task DeleteAsync(string reference, CancellationToken cancellationToken) =>
        LinuxLibSecret.DeleteAsync(reference, cancellationToken);

    public async Task<bool> IsSecretStoreReachableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var address = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        if (string.IsNullOrWhiteSpace(address)) return false;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().AsTask().WaitAsync(timeout.Token);
            if (File.Exists("/.flatpak-info"))
            {
                var version = await ReadPropertyAsync(connection, "org.freedesktop.portal.Desktop",
                    "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Secret", "version").WaitAsync(timeout.Token);
                return version.Type == VariantValueType.UInt32 && version.GetUInt32() >= 1;
            }

            var collections = await ReadPropertyAsync(connection, "org.freedesktop.secrets",
                "/org/freedesktop/secrets", "org.freedesktop.Secret.Service", "Collections").WaitAsync(timeout.Token);
            return collections.Type == VariantValueType.Array && collections.ItemType == VariantValueType.ObjectPath;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (DBusExceptionBase)
        {
            return false;
        }
    }

    private static Task<VariantValue> ReadPropertyAsync(DBusConnection connection, string destination,
        string path, string interfaceName, string propertyName)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: destination, path: path,
            @interface: "org.freedesktop.DBus.Properties", member: "Get", signature: "ss");
        writer.WriteString(interfaceName);
        writer.WriteString(propertyName);
        return connection.CallMethodAsync(writer.CreateMessage(), static (message, _) =>
            message.GetBodyReader().ReadVariantValue());
    }
}
