using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;
using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class TransportFailureTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MatchingPinCannotOverrideAnAddressMismatch()
    {
        await using var host = await DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Parse("10.0.2.2"),
            cancellationToken: Cancellation);
        var offer = new PairingOffer
        {
            ProtocolVersion = host.Offer.ProtocolVersion,
            Endpoint = new UriBuilder(host.Offer.Endpoint) { Host = "127.0.0.1" }.Uri.AbsoluteUri,
            CertificatePin = host.Offer.CertificatePin,
            PairingToken = host.Offer.PairingToken
        };
        using var client = new PinnedSyncClient(offer);
        await Assert.ThrowsAsync<HttpRequestException>(() => client.PairAsync(Cancellation));
        Assert.Null(host.Status.ConfirmationCode);
    }

    [Fact]
    public async Task CancellationBeforeSendingDoesNotSpendTheOfferOrApplyAnExchange()
    {
        await using var host = await StartAsync();
        using var client = new PinnedSyncClient(host.Offer);
        var cancelled = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.PairAsync(cancelled));
        Assert.Null(host.Status.ConfirmationCode);
        var receipt = await client.PairAsync(Cancellation);
        Assert.NotNull(receipt);
        Assert.True(host.Approve());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ExchangeAsync(receipt, cancelled));
        Assert.False(host.Status.ReceivedAndroidRecord);
        Assert.True(await client.ExchangeAsync(receipt, Cancellation));
    }

    [Fact]
    public async Task StoppingTheListenerRejectsRetriesAndRestartDoesNotTrustAnOldSession()
    {
        await using var first = await StartAsync();
        using var previous = new PinnedSyncClient(first.Offer);
        var oldReceipt = await previous.PairAsync(Cancellation);
        Assert.NotNull(oldReceipt);
        Assert.True(first.Approve());
        await first.DisposeAsync();
        await Assert.ThrowsAsync<HttpRequestException>(() => previous.ExchangeAsync(oldReceipt, Cancellation));

        await using var second = await StartAsync();
        using var current = new PinnedSyncClient(second.Offer);
        var receipt = await current.PairAsync(Cancellation);
        Assert.NotNull(receipt);
        Assert.True(second.Approve());
        Assert.False(await current.ExchangeAsync(oldReceipt, Cancellation));
        Assert.False(second.Status.ReceivedAndroidRecord);
        Assert.True(await current.ExchangeAsync(receipt, Cancellation));
    }

    [Fact]
    public async Task ConcurrentRetriesRemainIdempotentAfterApproval()
    {
        await using var host = await StartAsync();
        using var client = new PinnedSyncClient(host.Offer);
        var receipt = await client.PairAsync(Cancellation);
        Assert.NotNull(receipt);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.ExchangeAsync(receipt, Cancellation)));
        Assert.All(attempts, accepted => Assert.False(accepted));
        Assert.False(host.Status.ReceivedAndroidRecord);
        Assert.True(host.Approve());
        attempts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.ExchangeAsync(receipt, Cancellation)));
        Assert.All(attempts, accepted => Assert.True(accepted));
        Assert.True(host.Status.ReceivedAndroidRecord);
    }

    [Fact]
    public async Task InvalidAuthorizationHeadersLeaveTheOfferAvailable()
    {
        await using var host = await StartAsync();
        using var client = RawClient(host.Offer);
        foreach (var header in new[] { null, "Basic abc", "Bearer invalid", "Bearer " + new string('g', 64) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "pair");
            if (header is not null) request.Headers.TryAddWithoutValidation("Authorization", header);
            using var response = await client.SendAsync(request, Cancellation);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(host.Status.ConfirmationCode);
        }

        using var valid = new PinnedSyncClient(host.Offer);
        Assert.NotNull(await valid.PairAsync(Cancellation));
    }

    [Fact]
    public async Task InvalidRecordBodiesDoNotCommitOrConsumeAnApprovedSession()
    {
        await using var host = await StartAsync();
        using var android = new PinnedSyncClient(host.Offer);
        var receipt = await android.PairAsync(Cancellation);
        Assert.NotNull(receipt);
        Assert.True(host.Approve());
        using var client = RawClient(host.Offer);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receipt.SessionToken);

        foreach (var (body, mediaType) in new[]
        {
            ("", "text/plain"),
            (SyntheticAccounts.Android, "application/json"),
            (SyntheticAccounts.Android + "\n", "text/plain"),
            (new string('x', SyntheticAccounts.Android.Length), "text/plain"),
            (new string('x', 1025), "text/plain")
        })
        {
            using var content = new StringContent(body, Encoding.UTF8, mediaType);
            using var response = await client.PostAsync("exchange", content, Cancellation);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(host.Status.ReceivedAndroidRecord);
        }
        Assert.True(await android.ExchangeAsync(receipt, Cancellation));
    }

    private static Task<DesktopSyncHost> StartAsync() =>
        DesktopSyncHost.StartAsync(IPAddress.Loopback, IPAddress.Loopback, cancellationToken: Cancellation);

    // Send malformed input through the real loopback endpoint while retaining the QR identity check.
    private static HttpClient RawClient(PairingOffer offer) => new(new HttpClientHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
            certificate is not null && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
            PairingOffer.PinCertificate(certificate) == offer.CertificatePin
    }) { BaseAddress = new Uri(offer.Endpoint), Timeout = TimeSpan.FromSeconds(10) };
}
