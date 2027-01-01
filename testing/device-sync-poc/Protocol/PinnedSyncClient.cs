using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OtpHarbor.SyncPoc;

public sealed class PinnedSyncClient : IDisposable
{
    private readonly HttpClient _client;
    private readonly PairingOffer? _offer;

    public PinnedSyncClient(PairingOffer offer) : this(
        (offer ?? throw new ArgumentNullException(nameof(offer))).Endpoint, offer.CertificatePin)
    {
        if (offer.ProtocolVersion != PairingOffer.Version || !PairingOffer.IsCredential(offer.PairingToken))
        {
            _client.Dispose();
            throw new ArgumentException("The pairing offer is invalid.", nameof(offer));
        }

        _offer = offer;
    }

    public PinnedSyncClient(string endpoint, string certificatePin)
    {
        if (!PairingOffer.TryGetEndpoint(endpoint, out var address) || !PairingOffer.IsCredential(certificatePin))
            throw new ArgumentException("The sync endpoint or certificate pin is invalid.");

        var pin = Convert.FromHexString(certificatePin);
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
        _client = new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 };
    }

    public async Task<PairingReceipt?> PairAsync(CancellationToken cancellationToken = default, string? reconnectCredential = null)
    {
        if (_offer is null) throw new InvalidOperationException("Pairing requires a QR offer.");
        if (reconnectCredential is not null && (!_offer.CanRemember || !PairingOffer.IsCredential(reconnectCredential)))
            throw new ArgumentException("The reconnect credential is invalid for this offer.", nameof(reconnectCredential));

        using var request = new HttpRequestMessage(HttpMethod.Post, "pair");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _offer.PairingToken);
        if (reconnectCredential is not null)
            request.Content = new StringContent(reconnectCredential, Encoding.UTF8, "text/plain");
        using var response = await _client.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK) return null;

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return PairingReceipt.Parse(bytes);
    }

    public Task<bool> ExchangeAsync(PairingReceipt receipt, CancellationToken cancellationToken = default) =>
        ExchangeAsync(receipt.SessionToken, cancellationToken);

    public async Task<bool> ExchangeAsync(string credential, CancellationToken cancellationToken = default)
    {
        if (!PairingOffer.IsCredential(credential)) throw new ArgumentException("Invalid exchange credential.", nameof(credential));
        using var request = new HttpRequestMessage(HttpMethod.Post, "exchange");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        request.Content = new StringContent(SyntheticAccounts.Android, Encoding.UTF8, "text/plain");
        using var response = await _client.SendAsync(request, cancellationToken);
        return response.StatusCode == HttpStatusCode.OK &&
            string.Equals(await response.Content.ReadAsStringAsync(cancellationToken), SyntheticAccounts.Desktop,
                StringComparison.Ordinal);
    }

    public void Dispose() => _client.Dispose();
}
