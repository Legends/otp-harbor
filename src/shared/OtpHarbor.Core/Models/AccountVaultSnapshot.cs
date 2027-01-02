namespace TOTP.Core.Models;

/// <summary>Accounts read together with the local vault revision used to guard a replacement.</summary>
/// <param name="Accounts">The authenticated accounts, or an empty list for a new vault.</param>
/// <param name="Revision">An opaque value for this vault file. Null means the file did not exist.</param>
public sealed record AccountVaultSnapshot(IReadOnlyList<Account> Accounts, string? Revision, VaultSyncHistory? History = null, bool RequiresReview = false);
