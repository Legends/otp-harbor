using System.Security.Cryptography;
using System.Text.Json;
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace OtpHarbor.SyncPoc;

internal sealed class AndroidRememberedDesktop(Context context)
{
    private const string Provider = "AndroidKeyStore";
    private const string Alias = "OtpHarbor.SyncPoc.Peer.v1";
    private const string Record = "protected-peer-v1";
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private ISharedPreferences Preferences => context.GetSharedPreferences("sync-peer", FileCreationMode.Private)
        ?? throw new IOException("Pairing preferences are unavailable.");

    public RememberedDesktop? Read()
    {
        var stored = Preferences.GetString(Record, null);
        if (stored is null) return null;
        if (stored.Length > 1024) throw new InvalidDataException("Invalid saved pairing size.");
        var envelope = Convert.FromBase64String(stored);
        if (envelope.Length <= NonceLength + TagLength) throw new InvalidDataException("Invalid saved pairing envelope.");

        using var keys = OpenKeys();
        using var key = keys.GetKey(Alias, null) ?? throw new CryptographicException("The pairing key is unavailable.");
        using var cipher = OpenCipher();
        using var parameters = new GCMParameterSpec(TagLength * 8, envelope[..NonceLength]);
        cipher.Init(Javax.Crypto.CipherMode.DecryptMode, key, parameters);
        cipher.UpdateAAD("OTP Harbor Sync POC peer v1"u8.ToArray());
        var clear = cipher.DoFinal(envelope[NonceLength..]) ?? throw new CryptographicException("Pairing decryption failed.");
        try
        {
            var peer = JsonSerializer.Deserialize(clear, SyncJson.Default.RememberedDesktop);
            return peer?.IsValid == true ? peer : throw new InvalidDataException("Invalid saved pairing.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    public void Save(RememberedDesktop peer)
    {
        using var keys = OpenKeys();
        if (!keys.ContainsAlias(Alias))
        {
            using var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Provider)
                ?? throw new CryptographicException("Android AES key generation is unavailable.");
            using var builder = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .SetRandomizedEncryptionRequired(true);
            using var specification = builder.Build();
            generator.Init(specification);
            using var generated = generator.GenerateKey();
        }

        using var key = keys.GetKey(Alias, null) ?? throw new CryptographicException("The pairing key is unavailable.");
        using var cipher = OpenCipher();
        cipher.Init(Javax.Crypto.CipherMode.EncryptMode, key);
        cipher.UpdateAAD("OTP Harbor Sync POC peer v1"u8.ToArray());
        var clear = JsonSerializer.SerializeToUtf8Bytes(peer, SyncJson.Default.RememberedDesktop);
        try
        {
            var nonce = cipher.GetIV();
            if (nonce is not { Length: NonceLength }) throw new CryptographicException("Invalid pairing nonce.");
            var ciphertext = cipher.DoFinal(clear) ?? throw new CryptographicException("Pairing encryption failed.");
            using var editor = Preferences.Edit() ?? throw new IOException("The pairing preferences are unavailable.");
            editor.PutString(Record, Convert.ToBase64String([.. nonce, .. ciphertext]));
            if (!editor.Commit()) throw new IOException("Pairing could not be saved.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    public void Forget()
    {
        using var keys = OpenKeys();
        if (keys.ContainsAlias(Alias)) keys.DeleteEntry(Alias);
        using var editor = Preferences.Edit() ?? throw new IOException("The pairing preferences are unavailable.");
        editor.Remove(Record);
        if (!editor.Commit()) throw new IOException("Pairing could not be removed.");
    }

    private static KeyStore OpenKeys()
    {
        var keys = KeyStore.GetInstance(Provider) ?? throw new CryptographicException("Android Keystore is unavailable.");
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

    private static Cipher OpenCipher() => Cipher.GetInstance("AES/GCM/NoPadding")
        ?? throw new CryptographicException("Android AES-GCM is unavailable.");
}
