using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace OtpHarbor.SyncPoc;

public sealed class PinnedSyncClient : IDisposable
{
    private readonly HttpClient _client;
    private readonly PairingOffer _offer;

    public PinnedSyncClient(PairingOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (!PairingOffer.TryParse(offer.Encode(), out _) ||
            !PairingOffer.TryGetEndpoint(offer.Endpoint, out var endpoint))
            throw new ArgumentException("The pairing offer is invalid.", nameof(offer));

        _offer = offer;
        var pin = Convert.FromHexString(offer.CertificatePin);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
                {
                    if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0)
                        return false;

                    using var leaf = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
                    var now = DateTime.UtcNow;
                    return now >= leaf.NotBefore.ToUniversalTime() && now <= leaf.NotAfter.ToUniversalTime()
                        && CryptographicOperations.FixedTimeEquals(pin,
                            SHA256.HashData(leaf.PublicKey.ExportSubjectPublicKeyInfo()));
                }
            }
        };
        _client = new HttpClient(handler) { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 };
    }

    public async Task<PairingReceipt?> PairAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "pair");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _offer.PairingToken);
        using var response = await _client.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK) return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var receipt = JsonSerializer.Deserialize(bytes, SyncJson.Default.PairingReceipt);
        return receipt is not null && PairingOffer.IsCredential(receipt.SessionToken)
            && receipt.ConfirmationCode is { Length: 6 } && receipt.ConfirmationCode.All(Uri.IsHexDigit)
            ? receipt : null;
    }

    public async Task<bool> ExchangeAsync(PairingReceipt receipt, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "exchange");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", receipt.SessionToken);
        request.Content = new StringContent(SyntheticAccounts.Android, Encoding.UTF8, "text/plain");
        using var response = await _client.SendAsync(request, cancellationToken);
        return response.StatusCode == HttpStatusCode.OK &&
            string.Equals(await response.Content.ReadAsStringAsync(cancellationToken), SyntheticAccounts.Desktop,
                StringComparison.Ordinal);
    }

    public void Dispose() => _client.Dispose();
}
