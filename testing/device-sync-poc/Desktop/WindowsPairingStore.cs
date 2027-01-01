using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace OtpHarbor.SyncPoc;

internal sealed class WindowsPairingStore(string stateDirectory, string identityKeyName)
{
    private readonly string _path = Path.Combine(stateDirectory, "peer.verifier");

    public bool HasPeer => File.Exists(_path);

    [SupportedOSPlatform("windows")]
    public ECDsa OpenIdentity()
    {
        using var key = CngKey.Exists(identityKeyName)
            ? CngKey.Open(identityKeyName)
            : CngKey.Create(CngAlgorithm.ECDsaP256, identityKeyName, new CngKeyCreationParameters
            {
                ExportPolicy = CngExportPolicies.None,
                KeyUsage = CngKeyUsages.Signing
            });
        return new ECDsaCng(key);
    }

    public string? ReadVerifier(string pin)
    {
        if (!File.Exists(_path)) return null;

        using var stream = File.OpenRead(_path);
        // The file contains a public key pin and the digest of a random credential.
        const int length = 64 + 1 + 64;
        if (stream.Length != length) throw new InvalidDataException("Invalid saved peer record.");
        Span<byte> raw = stackalloc byte[length];
        stream.ReadExactly(raw);
        var text = Encoding.ASCII.GetString(raw);
        if (text[64] != ':' || !string.Equals(text[..64], pin, StringComparison.Ordinal) || !PairingOffer.IsCredential(text[65..]))
            throw new InvalidDataException("The saved peer record does not match the desktop identity.");
        return text[65..];
    }

    public void SaveVerifier(string pin, string verifier)
    {
        Directory.CreateDirectory(stateDirectory);
        var stage = Path.Combine(stateDirectory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.ASCII.GetBytes($"{pin}:{verifier}"));
                stream.Flush(flushToDisk: true);
            }
            File.Move(stage, _path);
        }
        finally
        {
            try { File.Delete(stage); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup of an unpublished verifier. No bearer credential is stored here.
            }
        }
    }

    public void Forget() => File.Delete(_path);
}
