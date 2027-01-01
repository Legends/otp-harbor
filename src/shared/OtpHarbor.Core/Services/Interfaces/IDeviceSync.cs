using TOTP.Core.Models;

namespace TOTP.Core.Services.Interfaces;

public enum SyncStatus
{
    Unpaired, Paired, Waiting, Searching, Connecting, Reviewing, Complete, Cancelled, Expired,
    InvalidAddress, DiscoveryFailed, Unauthorized, Stale, InvalidData, StorageFailed, ConnectionFailed,
    RecoveryFailed, PeerMismatch, Interrupted, Unsupported, ReviewRequired, HistoryFull,
    NoChanges, AwaitingApproval, CleanupPending, Incompatible, PasswordRejected,
    WaitingForInitiator, AuthorizationCancelled, AuthorizationFailed
}

// Values are completed milestones in a sync, independent of payload size and elapsed time.
public enum SyncProgress
{
    WaitingForPeer = 0,
    ExchangingAccounts = 25,
    ReviewingChanges = 50,
    Finishing = 75,
    AwaitingConfirmation = 90,
    Complete = 100
}

public interface ISyncInteraction
{
    Task<bool> BeginIncomingAsync(CancellationToken token);
    void ShowStatus(SyncStatus status, string? detail = null);
    void ReportProgress(SyncProgress progress);
    Task<string?> RequestPasswordAsync(bool enrollment, CancellationToken token);
    Task<bool> ConfirmCodeAsync(string code, CancellationToken token);
    Task<IReadOnlyDictionary<SyncKey, SyncSide>?> ReviewAsync(SyncPreview preview, CancellationToken token);
}

public interface IDeviceSync
{
    bool IsDesktop { get; }
    string? RecoveryFile { get; }
    Task<SyncStatus> GetStatusAsync();
    Task<SyncStatus> RunAsync(string? address, string? offer, ISyncInteraction interaction, CancellationToken token);
    Task<SyncStatus> ReceiveAsync(ISyncInteraction interaction, CancellationToken token);
    Task<SyncStatus> ForgetAsync(ISyncInteraction interaction, CancellationToken token);
}
