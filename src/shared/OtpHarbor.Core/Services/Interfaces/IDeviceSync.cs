using TOTP.Core.Models;

namespace TOTP.Core.Services.Interfaces;

public enum SyncStatus
{
    Unpaired, Paired, Waiting, Searching, Connecting, Reviewing, Complete, Cancelled, Expired,
    InvalidAddress, DiscoveryFailed, Unauthorized, Stale, InvalidData, StorageFailed, ConnectionFailed,
    RecoveryFailed, PeerMismatch, ChoicesDisagree, Interrupted, Unsupported, ReviewRequired, HistoryFull,
    NoChanges, AwaitingApproval, CleanupPending, Incompatible, PasswordRejected
}

public interface ISyncInteraction
{
    void ShowStatus(SyncStatus status, string? detail = null);
    Task<string?> RequestPasswordAsync(bool enrollment, CancellationToken token);
    Task<bool> ConfirmCodeAsync(string code, CancellationToken token);
    Task<IReadOnlyDictionary<SyncKey, SyncSide>?> ReviewAsync(SyncPreview preview, CancellationToken token);
}

public interface IDeviceSync
{
    bool IsDesktop { get; }
    string? RecoveryFile { get; }
    Task<SyncStatus> GetStatusAsync();
    Task<IReadOnlyList<string>> GetDesktopAddressesAsync();
    Task<SyncStatus> RunAsync(string? address, string? offer, ISyncInteraction interaction, CancellationToken token);
    Task<SyncStatus> ReceiveAsync(ISyncInteraction interaction, CancellationToken token);
    Task<SyncStatus> ForgetAsync(ISyncInteraction interaction, CancellationToken token);
}
