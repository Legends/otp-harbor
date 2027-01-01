using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using Android.Runtime;
using Android.Security.Keystore;
using Java.Security;
using Java.Security.Cert;
using Javax.Net.Ssl;
using Microsoft.Extensions.Logging;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Sync;
using Certificate = Java.Security.Cert.X509Certificate;

namespace TOTP.Avalonia.Android;

/// <summary>Android JSSE performs client authentication with the non-exportable Keystore key.</summary>
internal sealed class AndroidSyncIdentity(ILogger<AndroidSyncIdentity> logger) : IAndroidSyncIdentity
{
    private const string Provider = "AndroidKeyStore";
    private static string Alias(Guid id) => $"OtpHarbor.Sync.{id:N}";

    public Task<Stream> ConnectAsync(Guid pairId, bool create, IPEndPoint endpoint, string pin, CancellationToken token) =>
        Task.Run(() => Connect(pairId, create, endpoint, pin, token), token);

    private Stream Connect(Guid id, bool create, IPEndPoint endpoint, string pin, CancellationToken token)
    {
        var stage = AndroidTransportStage.KeySetup;
        LogStage(stage);
        using var keys = OpenKeys();
        var alias = Alias(id);
        if (create && keys.ContainsAlias(alias)) throw new CryptographicException("Sync key already exists.");
        if (!create && !keys.ContainsAlias(alias)) throw new CryptographicException("Sync key unavailable.");
        SSLSocket? socket = null;
        using var trust = new PinnedServer(pin);
        try
        {
            if (create)
            {
                using var generator = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmEc, Provider)!;
                using var builder = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Sign | KeyStorePurpose.Verify)
                    .SetAlgorithmParameterSpec(new Java.Security.Spec.ECGenParameterSpec("secp256r1"))!
                    // Conscrypt gives the KeyStore provider the digest to sign using NONEwithECDSA.
                    .SetDigests(KeyProperties.DigestNone, KeyProperties.DigestSha256)!;
                using var specification = builder.Build();
                generator.Initialize(specification);
                using var generated = generator.GenerateKeyPair();
            }

            using var manager = new ClientKeyManager(keys, alias);
            using var tls = SSLContext.GetInstance("TLS")!;
            tls.Init([manager], [trust], null);
            using var factory = tls.SocketFactory!;
            socket = (SSLSocket)factory.CreateSocket()!;
            socket.SetEnabledProtocols(socket.GetSupportedProtocols()!.Where(p => p is "TLSv1.2" or "TLSv1.3").ToArray());
            using var cancellation = RegisterClose(socket, token);
            stage = AndroidTransportStage.Connecting;
            LogStage(stage);
            socket.Connect(new Java.Net.InetSocketAddress(endpoint.Address.ToString(), endpoint.Port), 10000);
            stage = AndroidTransportStage.Handshake;
            LogStage(stage);
            socket.StartHandshake();
            token.ThrowIfCancellationRequested();
            stage = AndroidTransportStage.ServerIdentity;
            LogStage(stage);
            if (!trust.Verified) throw new AuthenticationException("The saved device identity does not match.");
            stage = AndroidTransportStage.ClientIdentity;
            LogStage(stage);
            using var session = socket.Session!;
            if (session.GetLocalCertificates() is not { Length: > 0 })
                throw new IOException("TLS did not send the local certificate.");
            return new TlsStream(socket);
        }
        catch (Exception ex)
        {
            if (socket is not null)
            {
                CloseSocket(socket);
                socket.Dispose();
            }
            if (create && keys.ContainsAlias(alias)) keys.DeleteEntry(alias);
            token.ThrowIfCancellationRequested();
            logger.LogWarning(DeviceSyncLogEvents.AndroidTransport,
                "Device sync Android transport failed. stage={Stage} failure_type={FailureType}",
                stage, ex.GetType().Name);
            if (trust.Rejected) throw new AuthenticationException("The saved device identity does not match.", ex);
            if (ex is Java.IO.IOException) throw new IOException("Unable to connect to the sync peer.", ex);
            throw;
        }
    }

    private void LogStage(AndroidTransportStage stage) =>
        logger.LogInformation(DeviceSyncLogEvents.AndroidTransport, "Device sync Android transport. stage={Stage}", stage);

    private enum AndroidTransportStage { KeySetup, Connecting, Handshake, ServerIdentity, ClientIdentity }

    // Only opaque generations are stored here. The private key remains in AndroidKeyStore.
    private static global::Android.Content.ISharedPreferences Preferences() =>
        global::Android.App.Application.Context.GetSharedPreferences("sync_generation",
            global::Android.Content.FileCreationMode.Private) ?? throw new IOException("Sync state unavailable.");

    public Task<SyncWitness?> ReadWitnessAsync(Guid pairId) => Task.Run(() =>
    {
        using var keys = OpenKeys();
        if (!keys.ContainsAlias(Alias(pairId))) return null;
        using var preferences = Preferences();
        var value = preferences.GetString(Alias(pairId), null);
        return value is null ? null : SyncWitness.Decode(Convert.FromBase64String(value));
    });

    public Task WriteWitnessAsync(Guid pairId, SyncWitness witness) => Task.Run(() =>
    {
        using var preferences = Preferences();
        using var editor = preferences.Edit()!;
        editor.PutString(Alias(pairId), Convert.ToBase64String(witness.Encode()));
        if (!editor.Commit()) throw new IOException("Sync generation storage failed.");
    });

    public Task DeleteAsync(Guid pairId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var keys = OpenKeys();
        if (keys.ContainsAlias(Alias(pairId))) keys.DeleteEntry(Alias(pairId));
        using var preferences = Preferences();
        using var editor = preferences.Edit()!;
        editor.Remove(Alias(pairId));
        if (!editor.Commit()) throw new IOException("Sync generation removal failed.");
        return Task.CompletedTask;
    }

    private static KeyStore OpenKeys()
    {
        var keys = KeyStore.GetInstance(Provider)!;
        try
        {
            keys.Load(null);
            return keys;
        }
        catch
        {
            keys.Dispose();
            throw;
        }
    }

    private sealed class ClientKeyManager(KeyStore keys, string alias) : Java.Lang.Object, IX509KeyManager
    {
        public string? ChooseClientAlias(string[]? keyType, IPrincipal[]? issuers, Java.Net.Socket? socket) =>
            keyType?.Contains("EC") == true ? alias : null;
        public string? ChooseServerAlias(string? keyType, IPrincipal[]? issuers, Java.Net.Socket? socket) => null;
        public string[]? GetClientAliases(string? keyType, IPrincipal[]? issuers) => keyType == "EC" ? [alias] : null;
        public string[]? GetServerAliases(string? keyType, IPrincipal[]? issuers) => null;
        public Certificate[]? GetCertificateChain(string? name) =>
            name == alias ? keys.GetCertificateChain(alias)?.Select(value => value.JavaCast<Certificate>()).ToArray() : null;

        // AndroidKeyStore returns IKey. Its peer implements PrivateKey in Java and needs a JNI cast.
        public IPrivateKey? GetPrivateKey(string? name) =>
            name == alias ? keys.GetKey(alias, null)?.JavaCast<IPrivateKey>() : null;
    }

    private sealed class PinnedServer(string pin) : Java.Lang.Object, IX509TrustManager
    {
        public bool Verified { get; private set; }
        public bool Rejected { get; private set; }

        public void CheckServerTrusted(Certificate[]? chain, string? authType)
        {
            if (chain is not { Length: 1 } || chain[0].PublicKey?.GetEncoded() is not { } spki
                || Convert.ToHexString(SHA256.HashData(spki)) != pin)
            {
                Rejected = true;
                throw new CertificateException("The saved device identity does not match.");
            }
            Verified = true;
        }

        public void CheckClientTrusted(Certificate[]? chain, string? authType) =>
            throw new CertificateException("Unexpected client certificate.");
        public Certificate[] GetAcceptedIssuers() => [];
    }

    private static CancellationTokenRegistration RegisterClose(SSLSocket socket, CancellationToken token) =>
        token.Register(static state =>
        {
            // Cancellation can originate on the UI thread, while SSLSocket.Close performs TLS I/O.
            ThreadPool.UnsafeQueueUserWorkItem(CloseSocket, (SSLSocket)state!, preferLocal: false);
        }, socket);

    private static void CloseSocket(SSLSocket socket)
    {
        try { socket.Close(); }
        catch (Exception ex) when (ex is Java.IO.IOException or ObjectDisposedException)
        {
            // Closing a cancelled or already disconnected socket is best-effort.
        }
    }

    private sealed class TlsStream(SSLSocket socket) : Stream
    {
        private readonly Stream _input = socket.InputStream!;
        private readonly Stream _output = socket.OutputStream!;
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Flush() => _output.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _input.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => _output.Write(buffer, offset, count);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            using var cancellation = RegisterClose(socket, token);
            return await Task.Run(async () => await _input.ReadAsync(buffer, token), token);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            using var cancellation = RegisterClose(socket, token);
            await Task.Run(async () => await _output.WriteAsync(buffer, token), token);
        }

        public override ValueTask DisposeAsync() => new(Task.Run(Dispose));

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CloseSocket(socket);
                _input.Dispose();
                _output.Dispose();
                socket.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
