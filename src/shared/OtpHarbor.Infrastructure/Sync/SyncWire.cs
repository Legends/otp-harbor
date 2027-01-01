using System.Buffers.Binary;
using TOTP.Core.Services.Interfaces;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using TOTP.Core.Backup;
using TOTP.Core.Models;

namespace TOTP.Infrastructure.Sync;

internal sealed record SyncOffer(int Version, Guid PairId, string Endpoint, string Pin, string Token,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? AlternateEndpoints = null)
{
    public const int CurrentVersion = 1;
    public const int MultipleEndpointsVersion = 2;

    public IEnumerable<string> Endpoints() => AlternateEndpoints is null ? [Endpoint] : [Endpoint, .. AlternateEndpoints];

    public static SyncOffer? Parse(string? payload)
    {
        if (payload is not { Length: > 0 and <= 512 }) return null;
        try
        {
            var offer = JsonSerializer.Deserialize(payload, SyncJson.Default.SyncOffer);
            if (offer is not { Pin.Length: 64, Token.Length: 64 } || offer.PairId == Guid.Empty ||
                !offer.Pin.All(char.IsAsciiHexDigit) || !offer.Token.All(char.IsAsciiHexDigit)) return null;
            if (offer is not ({ Version: CurrentVersion, AlternateEndpoints: null } or
                { Version: MultipleEndpointsVersion, AlternateEndpoints.Length: > 0 and < SyncDiscovery.MaximumEndpoints }))
                return null;
            var endpoints = offer.Endpoints().ToArray();
            return endpoints.Distinct(StringComparer.Ordinal).Count() == endpoints.Length &&
                endpoints.All(endpoint => SyncDiscovery.TryEndpoint(endpoint, out _)) ? offer : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed record SyncHello(int Version, Guid PairId, string? Token,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Passive = false)
{
    // Session consent changes independently of the QR invitation format.
    public const int CurrentVersion = 2;
}
internal sealed record SyncApproval(bool Accepted);
internal sealed record SyncCode(string Code);

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true, MaxDepth = 12)]
[JsonSerializable(typeof(SyncOffer))]
[JsonSerializable(typeof(SyncHello))]
[JsonSerializable(typeof(SyncApproval))]
[JsonSerializable(typeof(SyncCode))]
[JsonSerializable(typeof(SyncBatch))]
[JsonSerializable(typeof(SyncChoice[]))]
internal sealed partial class SyncJson : JsonSerializerContext;

internal sealed class SyncWire(Stream stream, CancellationToken token)
{
    private const int ControlLimit = 1024;
    private const int BatchLimit = AutomaticBackupPackageV1Codec.MaximumVaultSize;

    public async Task SendAsync<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, type);
        try
        {
            if (bytes.Length > Limit<T>()) throw new InvalidDataException("Sync message too large.");
            var length = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            await stream.WriteAsync(length, token);
            await stream.WriteAsync(bytes, token);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public async Task<T> ReadAsync<T>(System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, token);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > Limit<T>()) throw new InvalidDataException("Invalid sync message size.");
        var bytes = new byte[length];
        try
        {
            await stream.ReadExactlyAsync(bytes, token);
            return JsonSerializer.Deserialize(bytes, type) ?? throw new InvalidDataException("Empty sync message.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static int Limit<T>() => typeof(T) == typeof(SyncBatch) || typeof(T) == typeof(SyncChoice[])
        ? BatchLimit : ControlLimit;
}
