using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OtpHarbor.SyncPoc;

public sealed class PairingOffer
{
    public const int Version = 1;
    public const int MaximumLength = 512;

    public required int ProtocolVersion { get; init; }
    public required string Endpoint { get; init; }
    public required string CertificatePin { get; init; }
    public required string PairingToken { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanRemember { get; init; }

    public string Encode() => JsonSerializer.Serialize(this, SyncJson.Default.PairingOffer);

    public static bool TryParse(string? text, out PairingOffer? offer)
    {
        offer = null;
        if (string.IsNullOrEmpty(text) || text.Length > MaximumLength) return false;

        try
        {
            var parsed = JsonSerializer.Deserialize(text, SyncJson.Default.PairingOffer);
            if (parsed is null || parsed.ProtocolVersion != Version
                || !IsCredential(parsed.CertificatePin) || !IsCredential(parsed.PairingToken)
                || !TryGetEndpoint(parsed.Endpoint, out _))
                return false;

            offer = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool TryGetEndpoint(string? value, out Uri? endpoint)
    {
        endpoint = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttps
            || address.UserInfo.Length != 0 || address.Fragment.Length != 0
            || address.PathAndQuery != "/" || address.Port == 0
            || !IPAddress.TryParse(address.Host, out var ip) || !IsLocalAddress(ip))
            return false;

        endpoint = address;
        return true;
    }

    public static bool IsLocalAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] is 10 or 127
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    public static bool IsCredential(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    public static string PinCertificate(X509Certificate2 certificate) =>
        Convert.ToHexString(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
}

public static class SyncDiscovery
{
    public const string ServiceType = "_otpharbor-sync._tcp";

    public static string InstanceName(string certificatePin)
    {
        if (!PairingOffer.IsCredential(certificatePin)) throw new ArgumentException("Invalid certificate pin.", nameof(certificatePin));
        // This is a discovery hint. The connection must still verify the complete pin.
        return $"OTP Harbor {certificatePin[..16].ToUpperInvariant()}";
    }
}

public sealed class RememberedDesktop
{
    public required string CertificatePin { get; init; }
    public required string Credential { get; init; }

    [JsonIgnore]
    public bool IsValid => PairingOffer.IsCredential(CertificatePin) && PairingOffer.IsCredential(Credential);
}

public static class SyntheticAccounts
{
    public const string Desktop = "desktop-demo@example.test";
    public const string Android = "android-demo@example.test";
}

public sealed class PairingReceipt
{
    public required string SessionToken { get; init; }
    public required string ConfirmationCode { get; init; }

    public static PairingReceipt? Parse(ReadOnlySpan<byte> response)
    {
        try
        {
            var receipt = JsonSerializer.Deserialize(response, SyncJson.Default.PairingReceipt);
            return receipt is not null && PairingOffer.IsCredential(receipt.SessionToken)
                && receipt.ConfirmationCode is { Length: 6 } && receipt.ConfirmationCode.All(Uri.IsHexDigit)
                ? receipt : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(PairingOffer))]
[JsonSerializable(typeof(PairingReceipt))]
[JsonSerializable(typeof(RememberedDesktop))]
public sealed partial class SyncJson : JsonSerializerContext;
