using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace TOTP.Core.Services.Interfaces;

public sealed record SyncWitness(Guid Current, Guid? Pending)
{
    public byte[] Encode()
    {
        var bytes = new byte[32];
        Current.TryWriteBytes(bytes.AsSpan(0, 16));
        (Pending ?? Guid.Empty).TryWriteBytes(bytes.AsSpan(16));
        return bytes;
    }

    public static SyncWitness? Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 32) return null;
        var pending = new Guid(bytes[16..]);
        return new(new Guid(bytes[..16]), pending == Guid.Empty ? null : pending);
    }
}

public interface ISyncIdentity
{
    Task<SyncWitness?> ReadWitnessAsync(Guid pairId);
    Task WriteWitnessAsync(Guid pairId, SyncWitness witness);
    Task DeleteAsync(Guid pairId, CancellationToken token);
}

public interface IDesktopSyncIdentity : ISyncIdentity
{
    Task<ECDsa> OpenAsync(Guid pairId, bool create, CancellationToken token);
}

public interface IAndroidSyncIdentity : ISyncIdentity
{
    /// <summary>Returns a mutually authenticated TLS stream, with the full peer pin verified.</summary>
    Task<Stream> ConnectAsync(Guid pairId, bool create, IPEndPoint endpoint, string pin, CancellationToken token);
}

public interface ISyncDiscovery
{
    Task<IAsyncDisposable?> AdvertiseAsync(IReadOnlyList<IPAddress> addresses, int port, string pin, bool requested,
        CancellationToken token);
    Task<IReadOnlyList<string>> FindAsync(string pin, bool requestsOnly, CancellationToken token);
}

public static class SyncDiscovery
{
    public const string ServiceType = "_otpharbor-sync._tcp";
    public const int MaximumEndpoints = 4;
    public static string InstanceName(string pin, bool requested) =>
        requested ? $"OTP Harbor {pin[..16]} Sync" : $"OTP Harbor {pin[..16]}";

    public static bool IsLocalAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    public static bool TryEndpoint(string? address, out IPEndPoint? endpoint)
    {
        endpoint = null;
        return address is { Length: <= 21 } && IPEndPoint.TryParse(address, out endpoint)
            && endpoint.Port > 0 && IsLocalAddress(endpoint.Address) && endpoint.ToString() == address;
    }
}
