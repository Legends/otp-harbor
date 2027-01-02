using TOTP.Core.Validation;

namespace TOTP.Core.Models;

public readonly record struct SyncRevision(ulong Desktop, ulong Android)
{
    public bool Covers(SyncRevision other) => Desktop >= other.Desktop && Android >= other.Android;

    public SyncRevision Join(SyncRevision other) =>
        new(Math.Max(Desktop, other.Desktop), Math.Max(Android, other.Android));

    public SyncRevision Advance(bool desktop) => desktop
        ? this with { Desktop = checked(Desktop + 1) }
        : this with { Android = checked(Android + 1) };
}

public sealed record SyncRecord(Guid Id, SyncRevision Revision, bool Deleted);

/// <summary>One pair's authenticated history. A deletion keeps its ID and revision only.</summary>
public sealed record VaultSyncHistory(
    int Version, Guid PairId, string PeerPin, bool IsDesktop, bool Revoked, IReadOnlyList<SyncRecord> Records)
{
    public Guid Generation { get; init; }
    public bool CleanupPending { get; init; }
    public IReadOnlyList<SyncRecord> GroupRecords { get; init; } = [];
    public bool ExceedsLimit => Records.Count + GroupRecords.Count > MaximumRecords
        || Records.Any(Exhausted) || GroupRecords.Any(Exhausted);

    private static bool Exhausted(SyncRecord record) =>
        record.Revision.Desktop > MaximumExchangeCounter || record.Revision.Android > MaximumExchangeCounter;

    public const int CurrentVersion = 1;
    public const int MaximumRecords = 10_000;

    // Leave room for local edits even if an authenticated peer supplies unusually large counters.
    private const ulong MaximumExchangeCounter = long.MaxValue;

    public static VaultSyncHistory Enroll(
        Guid pairId, string peerPin, bool isDesktop, IReadOnlyCollection<Account> accounts, VaultSyncHistory? retired = null)
    {
        var initial = default(SyncRevision).Advance(isDesktop);
        IReadOnlyList<SyncRecord> Baseline(IEnumerable<Guid> live, IReadOnlyList<SyncRecord>? existing) =>
            live.Select(id => new SyncRecord(id, initial, false))
                .Concat((existing ?? []).Where(record => record.Deleted).Select(record => record with { Revision = initial }))
                .ToArray();
        return new(CurrentVersion, pairId, peerPin, isDesktop, false,
            Baseline(accounts.Select(account => account.ID), retired?.Records))
        {
            Generation = Guid.NewGuid(),
            GroupRecords = Baseline(Groups(accounts).Keys, retired?.GroupRecords)
        };
    }

    internal static Dictionary<Guid, AccountGroup> Groups(IEnumerable<Account> accounts) =>
        accounts.SelectMany(account => account.Groups).DistinctBy(group => group.Id).ToDictionary(group => group.Id);

    public bool IsValidFor(IReadOnlyCollection<Account> accounts)
    {
        if (Version != CurrentVersion || PairId == Guid.Empty || Generation == Guid.Empty || PeerPin is not { Length: 64 }
            || !PeerPin.All(char.IsAsciiHexDigit) || Records is null || GroupRecords is null
            || (CleanupPending && !Revoked))
            return false;

        var ids = new HashSet<Guid>();
        var live = new HashSet<Guid>();
        foreach (var record in Records)
        {
            if (record is null || record.Id == Guid.Empty || record.Revision == default || !ids.Add(record.Id))
                return false;
            if (!record.Deleted) live.Add(record.Id);
        }

        var groups = new Dictionary<Guid, AccountGroup>();
        foreach (var account in accounts)
        {
            if (account is null || !live.Remove(account.ID)
                || string.IsNullOrWhiteSpace(account.Issuer)
                || account.Issuer.Length > 256 || account.AccountName?.Length > 256
                || account.Issuer.Any(char.IsControl) || account.AccountName?.Any(char.IsControl) == true
                || !SecretValidation.IsValidStoredBase32Secret(account.Secret)
                || !TotpConfigurationPolicy.IsSupported(account.Algorithm, account.Digits)
                || !TotpPeriodPolicy.IsSupported(account.PeriodSeconds))
                return false;

            foreach (var group in account.Groups)
            {
                if (!AccountGroupPolicy.TryNormalizeStored(group, out var normalized) || normalized != group
                    || (groups.TryGetValue(group.Id, out var existing) && existing != group))
                    return false;
                groups[group.Id] = group;
            }
        }
        if (live.Count != 0) return false;
        ids.Clear();
        foreach (var record in GroupRecords)
        {
            if (record is null || record.Id == Guid.Empty || record.Revision == default || !ids.Add(record.Id))
                return false;
            if (record.Deleted == groups.Remove(record.Id)) return false;
        }
        return groups.Count == 0;
    }

    public VaultSyncHistory ApplyLocalChanges(IReadOnlyCollection<Account> before, IReadOnlyCollection<Account> after)
    {
        var previous = before.ToDictionary(account => account.ID);
        var remaining = after.ToDictionary(account => account.ID);
        var records = new List<SyncRecord>(Records.Count);
        foreach (var record in Records)
        {
            if (record.Deleted)
            {
                if (remaining.ContainsKey(record.Id))
                    throw new InvalidDataException("A deleted account ID cannot be reused.");
                records.Add(record);
            }
            else if (!remaining.Remove(record.Id, out var current))
            {
                records.Add(record with { Deleted = true, Revision = record.Revision.Advance(IsDesktop) });
            }
            else
            {
                records.Add(SameContent(previous[record.Id], current)
                    ? record
                    : record with { Revision = record.Revision.Advance(IsDesktop) });
            }
        }
        foreach (var id in remaining.Keys)
            records.Add(new SyncRecord(id, default(SyncRevision).Advance(IsDesktop), false));
        var oldGroups = Groups(before);
        var newGroups = Groups(after);
        var groupRecords = new List<SyncRecord>(GroupRecords.Count);
        foreach (var record in GroupRecords)
        {
            if (record.Deleted)
            {
                if (newGroups.ContainsKey(record.Id))
                    throw new InvalidDataException("A deleted group ID cannot be reused.");
                groupRecords.Add(record);
            }
            else if (!newGroups.Remove(record.Id, out var current))
            {
                groupRecords.Add(record with { Deleted = true, Revision = record.Revision.Advance(IsDesktop) });
            }
            else
            {
                groupRecords.Add(oldGroups[record.Id] == current
                    ? record : record with { Revision = record.Revision.Advance(IsDesktop) });
            }
        }
        foreach (var id in newGroups.Keys)
            groupRecords.Add(new SyncRecord(id, default(SyncRevision).Advance(IsDesktop), false));
        return this with { Records = records, GroupRecords = groupRecords };
    }

    public bool CanReplace(VaultSyncHistory? previous, IReadOnlyCollection<Account> before, IReadOnlyCollection<Account> after)
    {
        if (!IsValidFor(after)) return false;
        if (previous is null || previous.PairId != PairId)
        {
            if (previous is { Revoked: false } or { CleanupPending: true } || Revoked || ExceedsLimit
                || !SameAccounts(before, after)) return false;
            var enrolled = Enroll(PairId, PeerPin, IsDesktop, before, previous);
            return Records.SequenceEqual(enrolled.Records) && GroupRecords.SequenceEqual(enrolled.GroupRecords);
        }

        if (previous.PeerPin != PeerPin || previous.IsDesktop != IsDesktop) return false;
        if (previous.Revoked)
            return previous.CleanupPending && Revoked && !CleanupPending && SameAccounts(before, after)
                && Records.SequenceEqual(previous.Records) && GroupRecords.SequenceEqual(previous.GroupRecords);
        if (!Revoked && ExceedsLimit) return false;
        var next = Records.ToDictionary(record => record.Id);
        var oldAccounts = before.ToDictionary(account => account.ID);
        var newAccounts = after.ToDictionary(account => account.ID);
        foreach (var old in previous.Records)
        {
            if (!next.TryGetValue(old.Id, out var current) || !current.Revision.Covers(old.Revision))
                return false;
            if (Revoked && current != old) return false;
            if (current.Revision == old.Revision && (current.Deleted != old.Deleted
                || (!old.Deleted && !SameContent(oldAccounts[old.Id], newAccounts[old.Id]))))
                return false;
        }
        var nextGroups = GroupRecords.ToDictionary(record => record.Id);
        var oldGroups = Groups(before);
        var newGroups = Groups(after);
        foreach (var old in previous.GroupRecords)
        {
            if (!nextGroups.TryGetValue(old.Id, out var current) || !current.Revision.Covers(old.Revision))
                return false;
            if (current.Revision == old.Revision && (old.Deleted != current.Deleted
                || (!old.Deleted && oldGroups[old.Id] != newGroups[old.Id]))) return false;
        }
        return !Revoked || (Records.Count == previous.Records.Count && GroupRecords.SequenceEqual(previous.GroupRecords)
            && SameAccounts(before, after));
    }

    private static bool SameAccounts(IReadOnlyCollection<Account> before, IReadOnlyCollection<Account> after)
    {
        var previous = before.ToDictionary(account => account.ID);
        return before.Count == after.Count && after.All(account =>
            previous.TryGetValue(account.ID, out var old) && SameContent(old, account));
    }

    public static bool SameContent(Account left, Account right) =>
        left.ID == right.ID && left.Issuer == right.Issuer && left.Secret == right.Secret
        && left.AccountName == right.AccountName && left.PeriodSeconds == right.PeriodSeconds
        && left.Algorithm == right.Algorithm && left.Digits == right.Digits
        && left.IsFavorite == right.IsFavorite
        && left.Groups.OrderBy(group => group.Id).SequenceEqual(right.Groups.OrderBy(group => group.Id));
}
