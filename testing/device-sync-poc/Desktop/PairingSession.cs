using System.Security.Cryptography;

namespace OtpHarbor.SyncPoc;

internal sealed class PairingSession(TimeProvider clock, string? savedVerifier = null, Action<string>? saveVerifier = null)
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
    private string? _approvedVerifier = savedVerifier;
    private string? _pendingVerifier;

    public string PairingToken => _pairingToken!;
    public bool Reconnecting { get; } = savedVerifier is not null;
    public bool CanRemember => saveVerifier is not null && !Reconnecting;

    public PairingReceipt? Pair(string? token, string? reconnectCredential)
    {
        lock (_gate)
        {
            if (Reconnecting || clock.GetElapsedTime(_offeredAt) >= OfferLifetime || !Matches(_pairingToken, token)
                || (CanRemember ? !PairingOffer.IsCredential(reconnectCredential) : reconnectCredential is not null))
                return null;

            if (reconnectCredential is not null)
                _pendingVerifier = Convert.ToHexString(HashCredential(reconnectCredential));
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
            return new PairingStatus(expired ? null : _receipt?.ConfirmationCode, !expired && (_approved || Reconnecting), _received, expired);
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
            if (_approved) return true;
            if (_pendingVerifier is not null)
            {
                saveVerifier!(_pendingVerifier);
                _approvedVerifier = _pendingVerifier;
                _pendingVerifier = null;
            }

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

    private TimeSpan RemainingLifetime => Reconnecting
        ? SessionLifetime - clock.GetElapsedTime(_offeredAt)
        : _receipt is null ? OfferLifetime - clock.GetElapsedTime(_offeredAt)
            : SessionLifetime - clock.GetElapsedTime(_pairedAt);

    private bool HasActiveSession => _receipt is not null && RemainingLifetime > TimeSpan.Zero;

    private bool IsAuthorized(string? token)
    {
        if (RemainingLifetime <= TimeSpan.Zero) return false;
        if (_approved && Matches(_receipt?.SessionToken, token)) return true;
        return _approvedVerifier is not null && PairingOffer.IsCredential(token) &&
            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(_approvedVerifier),
                HashCredential(token!));
    }

    private static byte[] HashCredential(string credential)
    {
        var bytes = Convert.FromHexString(credential);
        try { return SHA256.HashData(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static bool Matches(string? expected, string? provided) =>
        expected is not null && PairingOffer.IsCredential(provided) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(provided!));
}

public sealed record PairingStatus(string? ConfirmationCode, bool IsApproved, bool ReceivedAndroidRecord, bool IsExpired);
