using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class PairingInputTests
{
    private static readonly PairingOffer Valid = new()
    {
        ProtocolVersion = PairingOffer.Version,
        Endpoint = "https://192.168.1.5:12345/",
        CertificatePin = new string('a', 64),
        PairingToken = new string('b', 64)
    };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("otpauth://totp/demo")]
    public void InvalidQrDoesNotProduceAnOffer(string? text)
    {
        Assert.False(PairingOffer.TryParse(text, out var offer));
        Assert.Null(offer);
    }

    [Theory]
    [InlineData("protocolVersion", "0")]
    [InlineData("protocolVersion", "2")]
    [InlineData("protocolVersion", "null")]
    [InlineData("protocolVersion", "1.5")]
    [InlineData("certificatePin", "null")]
    [InlineData("pairingToken", "null")]
    [InlineData("endpoint", "null")]
    [InlineData("endpoint", "42")]
    public void UnsupportedVersionsAndWrongFieldTypesAreRejected(string field, string replacement)
    {
        var json = JsonNode.Parse(Valid.Encode())!.AsObject();
        json[field] = JsonNode.Parse(replacement);
        Assert.False(PairingOffer.TryParse(json.ToJsonString(), out _));
        json.Remove(field);
        Assert.False(PairingOffer.TryParse(json.ToJsonString(), out _));
    }

    [Theory]
    [InlineData(0, 'a')]
    [InlineData(63, 'a')]
    [InlineData(65, 'a')]
    [InlineData(64, 'g')]
    [InlineData(64, ' ')]
    [InlineData(64, '１')]
    public void InvalidCredentialsAreRejectedInEitherField(int length, char value)
    {
        var invalid = new string(value, length);
        var json = JsonNode.Parse(Valid.Encode())!.AsObject();
        json["certificatePin"] = invalid;
        Assert.False(PairingOffer.TryParse(json.ToJsonString(), out _));
        json["certificatePin"] = Valid.CertificatePin;
        json["pairingToken"] = invalid;
        Assert.False(PairingOffer.TryParse(json.ToJsonString(), out _));
    }

    [Fact]
    public void ExactLimitIsAcceptedButExtraFieldsAndTrailingDataAreRejected()
    {
        var json = Valid.Encode();
        Assert.True(PairingOffer.TryParse(json.PadRight(PairingOffer.MaximumLength), out _));
        Assert.False(PairingOffer.TryParse(json + "{}", out _));
        Assert.False(PairingOffer.TryParse(json.Insert(1, "\"extra\":1,"), out _));
        Assert.False(PairingOffer.TryParse(json.Insert(1, "\"endpoint\":\"https://127.0.0.1/\","), out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{")]
    [InlineData("{\"sessionToken\":null,\"confirmationCode\":\"123ABC\"}")]
    [InlineData("{\"sessionToken\":\"bad\",\"confirmationCode\":\"123ABC\"}")]
    [InlineData("{\"sessionToken\":42,\"confirmationCode\":\"123ABC\"}")]
    public void InvalidReceiptsFailClosed(string response) =>
        Assert.Null(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response)));

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345G")]
    [InlineData("12345 ")]
    public void InvalidConfirmationCodesCannotAuthorizeAnExchange(string code)
    {
        var response = $$"""{"sessionToken":"{{Valid.PairingToken}}","confirmationCode":"{{code}}"}""";
        Assert.Null(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response)));
    }

    [Fact]
    public void ReceiptRequiresOneValidTokenAndOneCode()
    {
        var response = $$"""{"sessionToken":"{{Valid.PairingToken}}","confirmationCode":"123ABC"}""";
        Assert.NotNull(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response)));
        Assert.Null(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response.Insert(1, "\"confirmationCode\":\"123ABC\","))));
        Assert.Null(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response.Insert(1, "\"extra\":1,"))));
        Assert.Null(PairingReceipt.Parse(Encoding.UTF8.GetBytes(response + "null")));
        Assert.Null(PairingReceipt.Parse([0xff, 0xfe]));
    }

    [Theory]
    [InlineData("https://10.0.0.1:1/", true)]
    [InlineData("https://10.255.255.255:65535/", true)]
    [InlineData("https://172.15.255.255/", false)]
    [InlineData("https://172.16.0.1/", true)]
    [InlineData("https://172.31.255.255/", true)]
    [InlineData("https://172.32.0.1/", false)]
    [InlineData("https://192.167.255.255/", false)]
    [InlineData("https://192.168.0.1/", true)]
    [InlineData("https://192.169.0.1/", false)]
    [InlineData("https://127.0.0.1:0/", false)]
    [InlineData("https://127.0.0.1:65536/", false)]
    [InlineData("https://localhost/", false)]
    [InlineData("https://[::1]/", false)]
    [InlineData("https://[::ffff:192.168.0.1]/", false)]
    [InlineData("https://169.254.1.1/", false)]
    [InlineData("https://0.0.0.0/", false)]
    [InlineData("https://224.0.0.1/", false)]
    [InlineData("https://255.255.255.255/", false)]
    [InlineData("https://100.64.0.1/", false)]
    [InlineData("file:///tmp/test", false)]
    [InlineData("127.0.0.1:8080", false)]
    public void EndpointPolicyChecksAddressAndPortBoundaries(string endpoint, bool permitted)
    {
        Assert.Equal(permitted, PairingOffer.TryGetEndpoint(endpoint, out var parsed));
        Assert.Equal(permitted, parsed is not null);
    }
}
