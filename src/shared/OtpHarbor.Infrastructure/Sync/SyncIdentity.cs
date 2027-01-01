using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Infrastructure.Sync;

public sealed class SecretStoreSyncIdentity(IPlatformSecretStore store) : IDesktopSyncIdentity
{
    private static string Reference(Guid pairId) => $"OtpHarbor.Sync.{pairId:N}";

    public async Task<ECDsa> OpenAsync(Guid pairId, bool create, CancellationToken token)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            if (create)
            {
                var bytes = key.ExportPkcs8PrivateKey();
                try
                {
                    if ((await store.StoreAsync(Reference(pairId), bytes, token)).IsFailed)
                        throw new CryptographicException("Sync key storage failed.");
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
            else
            {
                var result = await store.RetrieveAsync(Reference(pairId), token);
                if (result.IsFailed || result.Value is null)
                    throw new CryptographicException("Sync identity unavailable.");
                using var buffer = result.Value;
                key.ImportPkcs8PrivateKey(buffer.Memory.Span, out var length);
                if (length != buffer.Length) throw new CryptographicException("Invalid sync identity.");
            }
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    public async Task<SyncWitness?> ReadWitnessAsync(Guid pairId)
    {
        var result = await store.RetrieveAsync(Reference(pairId) + ".state", CancellationToken.None);
        if (result.IsFailed || result.Value is null) return null;
        using var buffer = result.Value;
        return SyncWitness.Decode(buffer.Memory.Span);
    }

    public async Task WriteWitnessAsync(Guid pairId, SyncWitness witness)
    {
        if ((await store.StoreAsync(Reference(pairId) + ".state", witness.Encode(), CancellationToken.None)).IsFailed)
            throw new CryptographicException("Sync generation storage failed.");
    }

    public async Task DeleteAsync(Guid pairId, CancellationToken token)
    {
        if ((await store.DeleteAsync(Reference(pairId), token)).IsFailed)
            throw new CryptographicException("Sync identity removal failed.");
        if ((await store.DeleteAsync(Reference(pairId) + ".state", token)).IsFailed)
            throw new CryptographicException("Sync generation removal failed.");
    }
}

internal static class SyncCertificate
{
    public static X509Certificate2 Create(ECDsa identity)
    {
        var request = new CertificateRequest("CN=OTP Harbor", identity, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        var now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
    }

    public static string Pin(X509Certificate certificate)
    {
        using var publicKey = new X509Certificate2(certificate);
        return Convert.ToHexString(SHA256.HashData(publicKey.PublicKey.ExportSubjectPublicKeyInfo()));
    }
}
