namespace OtpHarbor.SyncPoc;

public enum SyntheticCommitStatus
{
    Prepared,
    StaleSnapshot,
    InvalidResolution,
    RevisionExhausted
}

public sealed class SyntheticMergePlan
{
    private readonly IReadOnlyDictionary<Guid, SyntheticRecord> _desktop;
    private readonly IReadOnlyDictionary<Guid, SyntheticRecord> _android;
    private readonly IReadOnlyList<MergeResult> _preview;

    internal SyntheticMergePlan(
        IReadOnlyDictionary<Guid, SyntheticRecord> desktop,
        IReadOnlyDictionary<Guid, SyntheticRecord> android)
    {
        _desktop = desktop;
        _android = android;
        _preview = SyntheticMerge.CompareIndexed(desktop, android);
        Conflicts = Array.AsReadOnly(_preview.Where(result => result.RequiresReview).ToArray());
    }

    public IReadOnlyList<MergeResult> Conflicts { get; }

    public SyntheticCommitStatus PrepareCommit(
        IEnumerable<SyntheticRecord> currentDesktop,
        IEnumerable<SyntheticRecord> currentAndroid,
        IReadOnlyDictionary<Guid, Device> resolutions,
        out IReadOnlyList<SyntheticRecord> records)
    {
        records = [];
        if (!MatchesSnapshot(_desktop, currentDesktop) || !MatchesSnapshot(_android, currentAndroid))
            return SyntheticCommitStatus.StaleSnapshot;

        if (resolutions.Count != Conflicts.Count || Conflicts.Any(conflict =>
                !resolutions.TryGetValue(conflict.Desktop.Id, out var keep) || !Enum.IsDefined(keep)))
            return SyntheticCommitStatus.InvalidResolution;

        var merged = new SyntheticRecord[_preview.Count];
        try
        {
            for (var index = 0; index < _preview.Count; index++)
            {
                var result = _preview[index];
                merged[index] = result.RequiresReview
                    ? result.Resolve(resolutions[result.Desktop.Id])
                    : result.Desktop;
            }
        }
        catch (OverflowException)
        {
            return SyntheticCommitStatus.RevisionExhausted;
        }

        records = Array.AsReadOnly(merged);
        return SyntheticCommitStatus.Prepared;
    }

    private static bool MatchesSnapshot(
        IReadOnlyDictionary<Guid, SyntheticRecord> expected, IEnumerable<SyntheticRecord> current)
    {
        Dictionary<Guid, SyntheticRecord> indexed;
        try
        {
            indexed = SyntheticMerge.Index(current);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        return expected.Count == indexed.Count && expected.All(item =>
            indexed.TryGetValue(item.Key, out var record) && record == item.Value);
    }
}
