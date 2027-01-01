namespace OtpHarbor.SyncPoc;

// Only the two test devices participate. KeyId is a synthetic label, never a TOTP seed.
public sealed record SyntheticContent(string Label, string KeyId, bool Favorite = false, Guid? GroupId = null);

public readonly record struct Revision(ulong Desktop, ulong Android)
{
    internal bool Dominates(Revision other) => Desktop >= other.Desktop && Android >= other.Android;

    internal Revision Join(Revision other) => new(Math.Max(Desktop, other.Desktop), Math.Max(Android, other.Android));
}

// A null Content is a retained deletion marker. An absent record has no revision at all.
public sealed record SyntheticRecord(Guid Id, Revision Version, SyntheticContent? Content);

public enum Device
{
    Desktop,
    Android
}

public sealed record MergeResult(SyntheticRecord Desktop, SyntheticRecord Android)
{
    public bool RequiresReview => Desktop != Android;

    public SyntheticRecord Resolve(Device keep)
    {
        if (!RequiresReview || Desktop.Id != Android.Id ||
            Desktop.Version.Dominates(Android.Version) || Android.Version.Dominates(Desktop.Version))
            throw new InvalidOperationException("Only a concurrent conflict can be resolved.");

        var joined = Desktop.Version.Join(Android.Version);
        // A resolution must supersede both inputs, including the version that was discarded.
        return keep switch
        {
            Device.Desktop => Desktop with { Version = joined with { Desktop = checked(joined.Desktop + 1) } },
            Device.Android => Android with { Version = joined with { Android = checked(joined.Android + 1) } },
            _ => throw new ArgumentOutOfRangeException(nameof(keep))
        };
    }
}

public static class SyntheticMerge
{
    public static SyntheticMergePlan Plan(
        IEnumerable<SyntheticRecord> desktop, IEnumerable<SyntheticRecord> android) =>
        new(Index(desktop), Index(android));

    public static IReadOnlyList<MergeResult> Compare(
        IEnumerable<SyntheticRecord> desktop, IEnumerable<SyntheticRecord> android) =>
        CompareIndexed(Index(desktop), Index(android));

    internal static IReadOnlyList<MergeResult> CompareIndexed(
        IReadOnlyDictionary<Guid, SyntheticRecord> left, IReadOnlyDictionary<Guid, SyntheticRecord> right)
    {
        var results = new List<MergeResult>();
        foreach (var id in left.Keys.Union(right.Keys).Order())
        {
            if (!left.TryGetValue(id, out var local))
                local = right[id];
            if (!right.TryGetValue(id, out var remote))
                remote = local;

            if (local.Version == remote.Version && local.Content != remote.Content)
                throw new InvalidDataException("A revision cannot represent two different record values.");

            if (local.Version.Dominates(remote.Version))
                remote = local;
            else if (remote.Version.Dominates(local.Version))
                local = remote;
            else if (local.Content == remote.Content)
                local = remote = local with { Version = local.Version.Join(remote.Version) };

            results.Add(new MergeResult(local, remote));
        }

        return results;
    }

    internal static Dictionary<Guid, SyntheticRecord> Index(IEnumerable<SyntheticRecord> snapshot)
    {
        var records = new Dictionary<Guid, SyntheticRecord>();
        foreach (var record in snapshot)
        {
            if (record is null || record.Id == Guid.Empty || record.Version == default ||
                !records.TryAdd(record.Id, record))
                throw new InvalidDataException("Snapshot contains an invalid or duplicate record.");
        }

        return records;
    }
}
