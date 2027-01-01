using FluentResults;

namespace TOTP.Core.Models;

public enum SyncSide { Desktop, Android }
public enum SyncChangeKind { Added, Updated, Deleted }

public readonly record struct SyncKey(Guid Id, bool IsGroup = false);
public sealed record SyncChoice(SyncKey Key, SyncSide Side);
public sealed record SyncChange(SyncSide Target, SyncChangeKind Kind, string Label, bool IsGroup);
public sealed record SyncConflict(SyncKey Key, Account? Desktop, Account? Android,
    AccountGroup? DesktopGroup = null, AccountGroup? AndroidGroup = null);
public sealed record SyncPreview(IReadOnlyList<SyncChange> Changes, IReadOnlyList<SyncConflict> Conflicts);
public sealed record SyncBatch(IReadOnlyList<Account> Accounts, IReadOnlyList<SyncRecord> Records)
{
    public IReadOnlyList<SyncRecord> GroupRecords { get; init; } = [];

    public static SyncBatch From(AccountVaultSnapshot source) =>
        new(source.Accounts, source.History!.Records) { GroupRecords = source.History.GroupRecords };
}

/// <summary>Both peers use the same ordering and resolution rules, including after a lost reply.</summary>
public sealed class DeviceSyncMerge
{
    private readonly Dictionary<Guid, SyncRecord> _records = [];
    private readonly Dictionary<Guid, SyncRecord> _groupRecords = [];
    private readonly Dictionary<Guid, Account> _accounts = [];
    private readonly Dictionary<Guid, AccountGroup> _groups = [];
    private readonly List<SyncConflict> _conflicts = [];
    private readonly List<SyncChange> _changes = [];
    public IReadOnlyList<SyncConflict> Conflicts => _conflicts;
    public SyncPreview Review => new(_changes, _conflicts);
    public bool HasChanges => _changes.Count != 0 || _conflicts.Count != 0;
    public bool ExceedsLimit => _records.Count + _groupRecords.Count > VaultSyncHistory.MaximumRecords;

    private DeviceSyncMerge() { }

    public static Result<DeviceSyncMerge> Preview(VaultSyncHistory pair, SyncBatch desktop, SyncBatch android)
    {
        if (pair.Revoked || !Valid(pair, desktop) || !Valid(pair, android))
            return Result.Fail<DeviceSyncMerge>("Invalid device sync batch.");

        var plan = new DeviceSyncMerge();
        var accounts = plan.Merge(desktop.Records, android.Records,
            desktop.Accounts.ToDictionary(value => value.ID), android.Accounts.ToDictionary(value => value.ID),
            plan._records, plan._accounts, VaultSyncHistory.SameContent, false,
            (id, left, right) => new(new(id), left, right),
            value => string.Join(" ", value.Issuer, value.AccountName).TrimEnd());
        var groups = plan.Merge(desktop.GroupRecords, android.GroupRecords,
            VaultSyncHistory.Groups(desktop.Accounts), VaultSyncHistory.Groups(android.Accounts),
            plan._groupRecords, plan._groups, (a, b) => a == b, true,
            (id, left, right) => new(new(id, true), null, null, left, right), value => value.Name);
        return accounts && groups ? Result.Ok(plan) : Result.Fail<DeviceSyncMerge>("A sync revision has conflicting content.");
    }

    private bool Merge<T>(IReadOnlyList<SyncRecord> desktop, IReadOnlyList<SyncRecord> android,
        Dictionary<Guid, T> left, Dictionary<Guid, T> right, Dictionary<Guid, SyncRecord> records,
        Dictionary<Guid, T> values, Func<T, T, bool> equal, bool isGroup,
        Func<Guid, T?, T?, SyncConflict> conflict, Func<T, string> label) where T : class
    {
        var a = desktop.ToDictionary(record => record.Id);
        var b = android.ToDictionary(record => record.Id);
        foreach (var id in a.Keys.Union(b.Keys).Order())
        {
            var first = a.GetValueOrDefault(id);
            var second = b.GetValueOrDefault(id);
            var local = left.GetValueOrDefault(id);
            var remote = right.GetValueOrDefault(id);
            var same = local is null ? remote is null : remote is not null && equal(local, remote);
            if (first is not null && second is not null && first.Revision == second.Revision && !same)
                return false;

            SyncRecord selected;
            T? value;
            if (second is null || first is not null && first.Revision.Covers(second.Revision))
            {
                selected = first!;
                value = local;
            }
            else if (first is null || second.Revision.Covers(first.Revision))
            {
                selected = second;
                value = remote;
            }
            else
            {
                selected = first with { Revision = first.Revision.Join(second.Revision) };
                if (!same)
                {
                    _conflicts.Add(conflict(id, local, remote));
                    records[id] = selected;
                    continue;
                }
                value = local;
            }
            records[id] = selected;
            if (value is not null) values[id] = value;
            if (same) continue;
            var target = value == local ? SyncSide.Android : SyncSide.Desktop;
            var previous = target == SyncSide.Android ? remote : local;
            var kind = value is null ? SyncChangeKind.Deleted : previous is null ? SyncChangeKind.Added : SyncChangeKind.Updated;
            _changes.Add(new(target, kind, label(value ?? previous!), isGroup));
        }
        return true;
    }

    private static bool Valid(VaultSyncHistory pair, SyncBatch batch)
    {
        if (batch.Accounts is null || batch.Records is null || batch.GroupRecords is null) return false;
        var history = pair with { Records = batch.Records, GroupRecords = batch.GroupRecords };
        return history.IsValidFor(batch.Accounts) && !history.ExceedsLimit;
    }

    public Result<SyncBatch> Resolve(VaultSyncHistory pair, IReadOnlyDictionary<SyncKey, SyncSide> choices)
    {
        if (ExceedsLimit || choices.Count != _conflicts.Count || _conflicts.Any(conflict =>
            !choices.TryGetValue(conflict.Key, out var side) || !Enum.IsDefined(side)))
            return Result.Fail<SyncBatch>("Every sync conflict requires an explicit choice.");

        var records = new Dictionary<Guid, SyncRecord>(_records);
        var groupRecords = new Dictionary<Guid, SyncRecord>(_groupRecords);
        var accounts = new Dictionary<Guid, Account>(_accounts);
        var groups = new Dictionary<Guid, AccountGroup>(_groups);
        try
        {
            foreach (var conflict in _conflicts)
            {
                var desktop = choices[conflict.Key] == SyncSide.Desktop;
                var id = conflict.Key.Id;
                if (conflict.Key.IsGroup)
                {
                    var selected = desktop ? conflict.DesktopGroup : conflict.AndroidGroup;
                    groupRecords[id] = new(id, groupRecords[id].Revision.Advance(desktop), selected is null);
                    if (selected is not null) groups[id] = selected;
                }
                else
                {
                    var selected = desktop ? conflict.Desktop : conflict.Android;
                    records[id] = new(id, records[id].Revision.Advance(desktop), selected is null);
                    if (selected is not null) accounts[id] = selected;
                }
            }

            // A group decision applies to all memberships, including accounts created on the other device.
            var assigned = new HashSet<Guid>();
            foreach (var (id, account) in accounts)
            {
                var updated = account.WithGroups(account.Groups.Where(group => groups.ContainsKey(group.Id))
                    .Select(group => groups[group.Id]));
                foreach (var group in updated.Groups) assigned.Add(group.Id);
                if (VaultSyncHistory.SameContent(account, updated)) continue;
                accounts[id] = updated;
                records[id] = records[id] with { Revision = records[id].Revision.Advance(true) };
            }
            foreach (var id in groups.Keys)
            {
                if (!assigned.Contains(id))
                    groupRecords[id] = new(id, groupRecords[id].Revision.Advance(true), true);
            }
        }
        catch (OverflowException)
        {
            return Result.Fail<SyncBatch>("A sync revision is exhausted.");
        }

        var batch = new SyncBatch(accounts.Values.ToArray(), records.Values.ToArray())
        {
            GroupRecords = groupRecords.Values.ToArray()
        };
        return Valid(pair, batch) ? Result.Ok(batch) : Result.Fail<SyncBatch>("Inconsistent merged accounts.");
    }

    public static bool IsCurrent(SyncBatch local, SyncBatch merged) =>
        local.Records.OrderBy(record => record.Id).SequenceEqual(merged.Records.OrderBy(record => record.Id))
        && local.GroupRecords.OrderBy(record => record.Id).SequenceEqual(merged.GroupRecords.OrderBy(record => record.Id));
}
