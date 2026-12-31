using System.Security.Cryptography;

namespace OtpHarbor.SyncPoc;

internal sealed class PairingSession(TimeProvider clock)
{
    private static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(5);

    private readonly object _gate = new();
    private readonly long _offeredAt = clock.GetTimestamp();
    private string? _pairingToken = RandomNumberGenerator.GetHexString(64);
    private PairingReceipt? _receipt;
    private long _pairedAt;
    private bool _approved;
    private bool _received;

    public string PairingToken => _pairingToken!;

    public PairingReceipt? Pair(string? token)
    {
        lock (_gate)
        {
            if (clock.GetElapsedTime(_offeredAt) >= OfferLifetime || !Matches(_pairingToken, token))
                return null;

            _pairingToken = null;
            _pairedAt = clock.GetTimestamp();
            _receipt = new PairingReceipt
            {
                SessionToken = RandomNumberGenerator.GetHexString(64),
                ConfirmationCode = RandomNumberGenerator.GetHexString(6)
            };
            return _receipt;
        }
    }

    public PairingStatus GetStatus()
    {
        lock (_gate)
        {
            var expired = RemainingLifetime <= TimeSpan.Zero;
            return new PairingStatus(expired ? null : _receipt?.ConfirmationCode, !expired && _approved, _received, expired);
        }
    }

    public TimeSpan GetRemainingLifetime()
    {
        lock (_gate)
            return RemainingLifetime;
    }

    public bool Approve()
    {
        lock (_gate)
        {
            if (!HasActiveSession) return false;
            _approved = true;
            return true;
        }
    }

    public bool CanExchange(string? token)
    {
        lock (_gate)
            return IsAuthorized(token);
    }

    public bool RecordExchange(string? token, string record)
    {
        lock (_gate)
        {
            if (!IsAuthorized(token) || !string.Equals(record, SyntheticAccounts.Android, StringComparison.Ordinal))
                return false;

            _received = true;
            return true;
        }
    }

    private TimeSpan RemainingLifetime => _receipt is null
        ? OfferLifetime - clock.GetElapsedTime(_offeredAt)
        : SessionLifetime - clock.GetElapsedTime(_pairedAt);

    private bool HasActiveSession => _receipt is not null && RemainingLifetime > TimeSpan.Zero;

    private bool IsAuthorized(string? token) =>
        HasActiveSession && _approved && Matches(_receipt?.SessionToken, token);

    private static bool Matches(string? expected, string? provided) =>
        expected is not null && PairingOffer.IsCredential(provided) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(provided!));
}

public sealed record PairingStatus(string? ConfirmationCode, bool IsApproved, bool ReceivedAndroidRecord, bool IsExpired);
