using Microsoft.Extensions.Logging;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Infrastructure.Sync;

public static class DeviceSyncLogEvents
{
    public static readonly EventId Progress = new(4201, nameof(Progress));
    public static readonly EventId Outcome = new(4202, nameof(Outcome));
    public static readonly EventId AndroidTransport = new(4203, nameof(AndroidTransport));
    public static readonly EventId AndroidQrScan = new(4204, nameof(AndroidQrScan));
}

internal enum DeviceSyncStage
{
    Preflight,
    Invitation,
    DesktopListener,
    WaitingForPeer,
    Discovery,
    Connecting,
    Handshake,
    ProtocolHello,
    CodeApproval,
    RecoveryCheckpoint,
    AccountExchange,
    ReviewApproval,
    CommitReadiness,
    VaultCommit,
    Acknowledgement
}

internal sealed class DeviceSyncTrace(ILogger logger, bool isDesktop)
{
    private readonly string _role = isDesktop ? "Desktop" : "Android";
    private string _operation = "Unclassified";
    private DeviceSyncStage _stage = DeviceSyncStage.Preflight;
    private string? _failureType;

    public void SetOperation(bool pairing, bool passive) =>
        _operation = pairing ? "Pairing" : passive ? "Receive" : "Sync";

    public void MoveTo(DeviceSyncStage stage)
    {
        _stage = stage;
        logger.LogInformation(DeviceSyncLogEvents.Progress,
            "Device sync stage. role={Role} operation={Operation} stage={Stage}", _role, _operation, _stage);
    }

    public void RecordFailure(Exception exception) => _failureType = exception.GetType().Name;

    public SyncStatus Finish(SyncStatus status, Exception? exception = null)
    {
        var level = status is SyncStatus.Paired or SyncStatus.Complete or SyncStatus.NoChanges or SyncStatus.Cancelled
            ? LogLevel.Information
            : LogLevel.Warning;
        logger.Log(level, DeviceSyncLogEvents.Outcome,
            "Device sync ended. role={Role} operation={Operation} stage={Stage} outcome={Outcome} failure_type={FailureType}",
            _role, _operation, _stage, status, exception?.GetType().Name ?? _failureType ?? "none");
        return status;
    }
}
