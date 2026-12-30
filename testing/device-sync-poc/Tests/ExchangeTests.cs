using System.Net;
using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class ExchangeTests
{
    [Fact]
    public async Task ExchangeRequiresApprovalAndReceivesBothSyntheticRecords()
    {
        await using var host = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(PairingOffer.TryParse(host.Offer.Encode(), out var decoded));
        using var android = new PinnedSyncClient(decoded!);

        Assert.False(host.Approve());
        var receipt = await android.PairAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(receipt);
        Assert.Equal(host.Status.ConfirmationCode, receipt.ConfirmationCode);
        Assert.False(await android.ExchangeAsync(receipt, TestContext.Current.CancellationToken));
        Assert.False(host.Status.ReceivedAndroidRecord);
        Assert.True(host.Approve());
        Assert.True(await android.ExchangeAsync(receipt, TestContext.Current.CancellationToken));
        Assert.True(await android.ExchangeAsync(receipt, TestContext.Current.CancellationToken));
        Assert.True(host.Status.ReceivedAndroidRecord);
        Assert.Null(await android.PairAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WrongPinAndUnpairedCredentialsCannotReachTheExchange()
    {
        await using var host = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback,
            cancellationToken: TestContext.Current.CancellationToken);
        using var wrongPin = new PinnedSyncClient(ChangeOffer(host.Offer, certificatePin: new string('0', 64)));
        await Assert.ThrowsAsync<HttpRequestException>(() => wrongPin.PairAsync(TestContext.Current.CancellationToken));
        Assert.Null(host.Status.ConfirmationCode);

        using var unknown = new PinnedSyncClient(ChangeOffer(host.Offer, pairingToken: new string('1', 64)));
        Assert.Null(await unknown.PairAsync(TestContext.Current.CancellationToken));
        Assert.False(await unknown.ExchangeAsync(
            new PairingReceipt { SessionToken = new string('1', 64), ConfirmationCode = "000000" },
            TestContext.Current.CancellationToken));
        Assert.False(host.Status.ReceivedAndroidRecord);
    }

    [Fact]
    public async Task OnlyOneConcurrentPairRequestCanSpendTheOffer()
    {
        await using var host = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback,
            cancellationToken: TestContext.Current.CancellationToken);
        using var first = new PinnedSyncClient(host.Offer);
        using var second = new PinnedSyncClient(host.Offer);

        var results = await Task.WhenAll(first.PairAsync(TestContext.Current.CancellationToken),
            second.PairAsync(TestContext.Current.CancellationToken));

        Assert.Single(results, result => result is not null);
    }

    [Fact]
    public async Task PairingOfferAndApprovedSessionBothExpire()
    {
        var clock = new TestClock();
        await using var expired = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback, clock,
            TestContext.Current.CancellationToken);
        using var expiredClient = new PinnedSyncClient(expired.Offer);
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(await expiredClient.PairAsync(TestContext.Current.CancellationToken));

        await using var host = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback, clock,
            TestContext.Current.CancellationToken);
        using var android = new PinnedSyncClient(host.Offer);
        var receipt = await android.PairAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(receipt);
        Assert.True(host.Approve());
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.False(await android.ExchangeAsync(receipt, TestContext.Current.CancellationToken));
        Assert.False(host.Status.ReceivedAndroidRecord);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8000/")]
    [InlineData("https://8.8.8.8:8000/")]
    [InlineData("https://127.0.0.1:8000/exchange")]
    [InlineData("https://demo@127.0.0.1:8000/")]
    [InlineData("https://127.0.0.1:8000/?query")]
    [InlineData("https://127.0.0.1:8000/#fragment")]
    public void PairingQrRejectsUnapprovedEndpointForms(string url)
    {
        var offer = new PairingOffer
        {
            ProtocolVersion = PairingOffer.Version,
            Endpoint = url,
            CertificatePin = new string('0', 64),
            PairingToken = new string('1', 64)
        };

        Assert.False(PairingOffer.TryParse(offer.Encode(), out _));
    }

    [Fact]
    public void PairingQrRejectsDuplicateFieldsAndOversizedInput()
    {
        var token = new string('1', 64);
        var pin = new string('0', 64);
        var offer = $$"""{"protocolVersion":1,"endpoint":"https://127.0.0.1:8000/","certificatePin":"{{pin}}","pairingToken":"{{token}}"}""";

        Assert.True(PairingOffer.TryParse(offer, out _));
        Assert.False(PairingOffer.TryParse(offer.Insert(1, "\"protocolVersion\":2,"), out _));
        Assert.False(PairingOffer.TryParse(offer.PadRight(PairingOffer.MaximumLength + 1), out _));
    }

    private static PairingOffer ChangeOffer(PairingOffer offer, string? certificatePin = null, string? pairingToken = null) =>
        new()
        {
            ProtocolVersion = offer.ProtocolVersion,
            Endpoint = offer.Endpoint,
            CertificatePin = certificatePin ?? offer.CertificatePin,
            PairingToken = pairingToken ?? offer.PairingToken
        };

    private sealed class TestClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }
}
