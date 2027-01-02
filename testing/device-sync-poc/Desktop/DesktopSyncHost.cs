using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace OtpHarbor.SyncPoc;

public sealed class DesktopSyncHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly X509Certificate2 _certificate;
    private readonly PairingSession _session;
    private CancellationTokenSource? _stop = new();

    private DesktopSyncHost(WebApplication app, X509Certificate2 certificate, PairingSession session, PairingOffer offer,
        TimeProvider clock)
    {
        _app = app;
        _certificate = certificate;
        _session = session;
        Offer = offer;
        Completion = RunUntilStoppedAsync(clock, _stop.Token);
    }

    public PairingOffer Offer { get; }
    public Task Completion { get; }
    public bool Reconnecting => _session.Reconnecting;
    public PairingStatus Status => _session.GetStatus();
    public bool Approve() => _session.Approve();

    public static Task<DesktopSyncHost> StartAsync(IPAddress listenAddress, IPAddress advertisedAddress,
        TimeProvider? clock = null, CancellationToken cancellationToken = default) =>
        StartCoreAsync(listenAddress, advertisedAddress, clock ?? TimeProvider.System, null, null, cancellationToken);

    [SupportedOSPlatform("windows")]
    internal static async Task<DesktopSyncHost> StartWindowsAsync(IPAddress listenAddress, IPAddress advertisedAddress,
        WindowsPairingStore store, CancellationToken cancellationToken = default)
    {
        using var key = store.OpenIdentity();
        return await StartCoreAsync(listenAddress, advertisedAddress, TimeProvider.System, store, key, cancellationToken);
    }

    private static async Task<DesktopSyncHost> StartCoreAsync(IPAddress listenAddress, IPAddress advertisedAddress,
        TimeProvider timeProvider, WindowsPairingStore? store, ECDsa? identity, CancellationToken cancellationToken)
    {
        if (!PairingOffer.IsLocalAddress(listenAddress) ||
            (!listenAddress.Equals(advertisedAddress) &&
             !(listenAddress.Equals(IPAddress.Loopback) && advertisedAddress.Equals(IPAddress.Parse("10.0.2.2")))))
            throw new ArgumentException("Select a loopback or private IPv4 address on this machine.");

        var certificate = CreateCertificate(advertisedAddress, identity);
        WebApplication? app = null;
        try
        {
            var pin = PairingOffer.PinCertificate(certificate);
            var session = new PairingSession(timeProvider, store?.ReadVerifier(pin),
                store is null ? null : verifier => store.SaveVerifier(pin, verifier));
            var builder = WebApplication.CreateSlimBuilder(Array.Empty<string>());
            builder.Configuration.Sources.Clear();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Limits.MaxRequestBodySize = 1024;
                options.Limits.MaxRequestHeadersTotalSize = 4096;
                options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
                options.Listen(listenAddress, 0, listen =>
                    listen.UseHttps(https =>
                    {
                        https.ServerCertificate = certificate;
                        https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
                    }));
            });
            app = builder.Build();
            app.Use(async (context, next) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                if (context.Connection.RemoteIpAddress is not { } remote || !PairingOffer.IsLocalAddress(remote))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                await next(context);
            });
            app.MapPost("/pair", async (HttpContext context) =>
            {
                string? credential = null;
                if (session.CanRemember)
                {
                    if (context.Request.ContentLength != 64) return Results.BadRequest();
                    using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
                    credential = await reader.ReadToEndAsync(context.RequestAborted);
                }

                return session.Pair(GetBearer(context), credential) is { } receipt
                    ? Results.Json(receipt, SyncJson.Default.PairingReceipt)
                    : Results.Unauthorized();
            });
            app.MapPost("/exchange", async (HttpContext context) =>
            {
                var token = GetBearer(context);
                if (!session.CanExchange(token)) return Results.Unauthorized();
                if (context.Request.ContentLength != SyntheticAccounts.Android.Length
                    || !string.Equals(context.Request.ContentType, "text/plain; charset=utf-8", StringComparison.OrdinalIgnoreCase))
                    return Results.BadRequest();

                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
                var record = await reader.ReadToEndAsync(context.RequestAborted);
                return session.RecordExchange(token, record)
                    ? Results.Text(SyntheticAccounts.Desktop)
                    : Results.BadRequest();
            });
            await app.StartAsync(cancellationToken);
            var boundAddress = new Uri(app.Urls.Single());
            var offer = new PairingOffer
            {
                ProtocolVersion = PairingOffer.Version,
                Endpoint = new UriBuilder(Uri.UriSchemeHttps, advertisedAddress.ToString(), boundAddress.Port).Uri.AbsoluteUri,
                CertificatePin = pin,
                PairingToken = session.PairingToken,
                CanRemember = session.CanRemember
            };
            return new DesktopSyncHost(app, certificate, session, offer, timeProvider);
        }
        catch
        {
            if (app is not null) await app.DisposeAsync();
            certificate.Dispose();
            throw;
        }
    }

    private static string? GetBearer(HttpContext context)
    {
        var header = context.Request.Headers.Authorization;
        const string prefix = "Bearer ";
        return header.Count == 1 && header[0] is { } value && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? value[prefix.Length..] : null;
    }

    private static X509Certificate2 CreateCertificate(IPAddress advertisedAddress, ECDsa? identity)
    {
        using var temporaryKey = identity is null ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var request = new CertificateRequest("CN=OTP Harbor Sync POC", identity ?? temporaryKey!, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(advertisedAddress);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        var now = DateTimeOffset.UtcNow;
        var certificate = request.CreateSelfSigned(now.AddMinutes(-1), now.AddHours(1));
        if (identity is not null || !OperatingSystem.IsWindows()) return certificate;

        // Schannel needs a user key container for an ad hoc TLS server certificate.
        // The imported certificate owns the temporary key and deletes it when disposed.
        using (certificate)
        {
            var pfx = certificate.Export(X509ContentType.Pkcs12);
            try
            {
                return X509CertificateLoader.LoadPkcs12(pfx, (string?)null, X509KeyStorageFlags.UserKeySet);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pfx);
            }
        }
    }

    private async Task RunUntilStoppedAsync(TimeProvider clock, CancellationToken stop)
    {
        try
        {
            // Pairing can extend the deadline while the original offer timer is pending.
            while (_session.GetRemainingLifetime() is { } remaining && remaining > TimeSpan.Zero)
                await Task.Delay(remaining, clock, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The user stopped the listener or closed the window.
        }
        finally
        {
            try
            {
                await _app.StopAsync().ConfigureAwait(false);
            }
            finally
            {
                using (_certificate)
                    await _app.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var stop = Interlocked.Exchange(ref _stop, null);
        stop?.Cancel();
        await Completion.ConfigureAwait(false);
    }
}
