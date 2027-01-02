using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class SyntheticAcceptanceMatrixTests
{
    [Flags]
    public enum CommittedDevices { Neither = 0, Desktop = 1, Android = 2, Both = Desktop | Android }

    public static IEnumerable<object[]> RecoveryCombinations =>
        from choices in Enumerable.Range(0, 16)
        from committed in Enum.GetValues<CommittedDevices>()
        select new object[] { choices, committed };

    [Theory]
    [MemberData(nameof(RecoveryCombinations))]
    public void MixedAccountsConvergeForEveryChoiceAndPartialCommitState(int choices, CommittedDevices committed)
    {
        var (desktop, android, cases) = LoadBatch();
        var plan = SyntheticMerge.Plan(desktop, android);
        var conflictIds = new[] { Id(5), Id(6), Id(7), Id(10) };
        Assert.Equal(conflictIds, plan.Conflicts.Select(conflict => conflict.Desktop.Id));

        var decisions = conflictIds.Select((id, index) => (id, keep: (choices & (1 << index)) == 0 ? Device.Desktop : Device.Android))
            .ToDictionary(choice => choice.id, choice => choice.keep);
        var expected = cases.Select(item => item.Expected ?? ExpectedResolution(item, decisions)).ToArray();

        Assert.Equal(SyntheticCommitStatus.Prepared, plan.PrepareCommit(
            desktop.Reverse(), android, decisions, out var prepared));
        Assert.Equal(expected, prepared);

        var currentDesktop = committed.HasFlag(CommittedDevices.Desktop) ? prepared : desktop;
        var currentAndroid = committed.HasFlag(CommittedDevices.Android) ? prepared : android;
        var retry = SyntheticMerge.Plan(currentDesktop, currentAndroid);
        var retryDecisions = committed == CommittedDevices.Neither ? decisions : new Dictionary<Guid, Device>();
        Assert.Equal(retryDecisions.Count, retry.Conflicts.Count);
        Assert.Equal(SyntheticCommitStatus.Prepared, retry.PrepareCommit(
            currentDesktop, currentAndroid.Reverse(), retryDecisions, out var recovered));
        Assert.Equal(expected, recovered);
    }

    [Theory]
    [InlineData(Device.Desktop)]
    [InlineData(Device.Android)]
    public void ANewAccountDuringReviewRequiresANewPreviewWithoutDiscardingTheRestOfTheBatch(Device changedSide)
    {
        var (desktop, android, _) = LoadBatch();
        var original = SyntheticMerge.Plan(desktop, android);
        var decisions = original.Conflicts.ToDictionary(conflict => conflict.Desktop.Id, _ => Device.Android);
        var added = Account(26, "While reviewing", changedSide == Device.Desktop ? new(1, 0) : new(0, 1));
        if (changedSide == Device.Desktop) desktop = [.. desktop, added];
        else android = [.. android, added];

        Assert.Equal(SyntheticCommitStatus.StaleSnapshot, original.PrepareCommit(desktop, android, decisions, out var stale));
        Assert.Empty(stale);

        var refreshed = SyntheticMerge.Plan(desktop, android);
        Assert.Equal(original.Conflicts, refreshed.Conflicts);
        Assert.Equal(SyntheticCommitStatus.Prepared, refreshed.PrepareCommit(desktop, android, decisions, out var prepared));
        Assert.Equal(18, prepared.Count);
        Assert.Equal(added, prepared.Single(record => record.Id == added.Id));
    }

    [Fact]
    public void ADecisionForEveryConflictIsRequiredBeforeAnyMixedBatchIsPrepared()
    {
        var (desktop, android, _) = LoadBatch();
        var plan = SyntheticMerge.Plan(desktop, android);
        var decisions = plan.Conflicts.SkipLast(1).ToDictionary(conflict => conflict.Desktop.Id, _ => Device.Desktop);
        Assert.Equal(SyntheticCommitStatus.InvalidResolution, plan.PrepareCommit(desktop, android, decisions, out var partial));
        Assert.Empty(partial);

        decisions.Add(Id(21), Device.Android);
        Assert.Equal(SyntheticCommitStatus.InvalidResolution, plan.PrepareCommit(desktop, android, decisions, out var wrong));
        Assert.Empty(wrong);
    }

    private static SyntheticRecord ExpectedResolution(AccountCase item, IReadOnlyDictionary<Guid, Device> decisions)
    {
        var desktop = item.Desktop!;
        return decisions[desktop.Id] == Device.Desktop
            ? desktop with { Version = new(3, 2) }
            : item.Android! with { Version = new(2, 3) };
    }

    private static (SyntheticRecord[] Desktop, SyntheticRecord[] Android, AccountCase[] Cases) LoadBatch()
    {
        var stable = Shared(1, "Stable");
        var desktopEdit = Shared(2, "Desktop edit");
        var desktopEdited = Account(2, "Desktop edit completed", new(2, 1));
        var androidEdit = Shared(3, "Android edit");
        var androidEdited = Account(3, "Android edit completed", new(1, 2));
        var identicalEdit = Account(4, "Matching edit completed", new Revision(2, 2));
        var bothDelete = Shared(8, "Both delete") with { Content = null, Version = new(2, 2) };
        var staleDelete = Shared(9, "Stale deletion");
        var staleTombstone = staleDelete with { Content = null, Version = new(2, 1) };
        var profile = new SyntheticContent("Profile changes", "demo-10", Favorite: true, GroupId: Id(31));
        var recreated = Account(25, "Recreate", new Revision(0, 1));
        var oldRecreated = Shared(11, "Recreate") with { Content = null, Version = new(2, 1) };
        var unicode = Shared(12, "Café 東京");
        var cases = new AccountCase[]
        {
            new(stable, stable, stable),
            new(desktopEdited, desktopEdit, desktopEdited),
            new(androidEdit, androidEdited, androidEdited),
            new(identicalEdit with { Version = new(2, 1) }, identicalEdit with { Version = new(1, 2) }, identicalEdit),
            new(Account(5, "Desktop title", new(2, 1)), Account(5, "Android title", new(1, 2)), null),
            new(new SyntheticRecord(Id(6), new(2, 1), null), Account(6, "Android keeps account", new(1, 2)), null),
            new(Account(7, "Desktop keeps account", new(2, 1)), new SyntheticRecord(Id(7), new(1, 2), null), null),
            new(bothDelete with { Version = new(2, 1) }, bothDelete with { Version = new(1, 2) }, bothDelete),
            new(staleTombstone, staleDelete, staleTombstone),
            new(new SyntheticRecord(Id(10), new(2, 1), profile with { Favorite = false }),
                new SyntheticRecord(Id(10), new(1, 2), profile with { GroupId = Id(32) }), null),
            new(oldRecreated, null, oldRecreated),
            new(unicode, unicode, unicode),
            Add(Account(21, "Desktop only", new(1, 0)), Device.Desktop),
            Add(Account(22, "Android only", new(0, 1)), Device.Android),
            Add(Account(23, "Sync Shared Label", new(1, 0)), Device.Desktop),
            Add(Account(24, "Sync Shared Label", new(0, 1)), Device.Android),
            Add(recreated, Device.Android)
        };

        return (cases.Select(item => item.Desktop).OfType<SyntheticRecord>().ToArray(),
            cases.Select(item => item.Android).OfType<SyntheticRecord>().ToArray(), cases);
    }

    private static AccountCase Add(SyntheticRecord value, Device source) =>
        source == Device.Desktop ? new(value, null, value) : new(null, value, value);

    private static SyntheticRecord Shared(int number, string label) => Account(number, label, new(1, 1));

    private static SyntheticRecord Account(int number, string label, Revision revision) =>
        new(Id(number), revision, new SyntheticContent(label, $"demo-{number}"));

    private static Guid Id(int number) => new(FormattableString.Invariant($"3e92a982-1476-4f20-8850-{number:D12}"));

    private sealed record AccountCase(SyntheticRecord? Desktop, SyntheticRecord? Android, SyntheticRecord? Expected);
}
