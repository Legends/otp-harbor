using TOTP.Core.Models;

namespace TOTP.Core.Security.Interfaces;

public interface IVaultService
{
    byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null);
    (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob);
}
