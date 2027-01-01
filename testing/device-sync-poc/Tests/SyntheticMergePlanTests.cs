using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class SyntheticMergePlanTests
{
    private static readonly Guid AccountId = new("00000000-0000-0000-0000-000000000001");
    private static readonly SyntheticContent Original = new("Personal", "key-a");
    private static readonly SyntheticRecord Baseline = new(AccountId, new(1, 1), Original);
    private static readonly SyntheticRecord DesktopEdit = Baseline with { Version = new(2, 1), Content = Original with { Label = "Work" } };
    private static readonly SyntheticRecord AndroidEdit = Baseline with { Version = new(1, 2), Content = Original with { Label = "Private" } };
    private static readonly SyntheticRecord DesktopDelete = DesktopEdit with { Content = null };
    private static readonly SyntheticRecord AndroidDelete = AndroidEdit with { Content = null };

    [Fact]
    public void PrepareCommitResolvesConflictsAndRetainsDeletionsInOneBatch()
    {
        var deleted = DesktopDelete with { Id = new Guid("00000000-0000-0000-0000-000000000002") };
        var desktop = new[] { deleted, DesktopEdit };
        var android = new[] { AndroidEdit };
        var plan = SyntheticMerge.Plan(desktop, android);
        var decisions = new Dictionary<Guid, Device> { [AccountId] = Device.Android };

        Assert.Equal(new MergeResult(DesktopEdit, AndroidEdit), Assert.Single(plan.Conflicts));
        Assert.Equal(SyntheticCommitStatus.Prepared, plan.PrepareCommit(
            desktop.Reverse(), android, decisions, out var prepared));
        Assert.Equal([AndroidEdit with { Version = new(2, 3) }, deleted], prepared);

        Assert.Equal(SyntheticCommitStatus.Prepared, plan.PrepareCommit(desktop, android, decisions, out var retry));
        Assert.Equal(prepared, retry);

        // A dropped reply leaves one device committed. A fresh preview converges without another decision.
        var resume = SyntheticMerge.Plan(prepared, android);
        Assert.Empty(resume.Conflicts);
        Assert.Equal(SyntheticCommitStatus.Prepared, resume.PrepareCommit(
            prepared, android, new Dictionary<Guid, Device>(), out var recovered));
        Assert.Equal(prepared, recovered);
    }

    [Theory]
    [InlineData(Device.Desktop)]
    [InlineData(Device.Android)]
    public void PrepareCommitRejectsAnEditMadeAfterPreview(Device changedDevice)
    {
        var plan = SyntheticMerge.Plan([DesktopEdit], [AndroidEdit]);
        var desktop = changedDevice == Device.Desktop ? DesktopDelete with { Version = new(3, 1) } : DesktopEdit;
        var android = changedDevice == Device.Android ? AndroidDelete with { Version = new(1, 3) } : AndroidEdit;

        Assert.Equal(SyntheticCommitStatus.StaleSnapshot, plan.PrepareCommit(
            [desktop], [android], new Dictionary<Guid, Device> { [AccountId] = Device.Desktop }, out var prepared));
        Assert.Empty(prepared);
    }

    [Fact]
    public void PrepareCommitRejectsNewRecordsAndMalformedCurrentSnapshots()
    {
        var plan = SyntheticMerge.Plan([Baseline], [Baseline]);
        var newAccount = Baseline with { Id = new Guid("00000000-0000-0000-0000-000000000002") };
        var noDecisions = new Dictionary<Guid, Device>();

        Assert.Equal(SyntheticCommitStatus.StaleSnapshot,
            plan.PrepareCommit([Baseline, newAccount], [Baseline], noDecisions, out var afterAdd));
        Assert.Empty(afterAdd);
        Assert.Equal(SyntheticCommitStatus.StaleSnapshot,
            plan.PrepareCommit([Baseline], [Baseline, Baseline], noDecisions, out var afterDuplicate));
        Assert.Empty(afterDuplicate);
        Assert.Equal(SyntheticCommitStatus.StaleSnapshot,
            plan.PrepareCommit([Baseline], [Baseline with { Content = null }], noDecisions, out var afterRewrite));
        Assert.Empty(afterRewrite);
    }

    [Fact]
    public void PrepareCommitRejectsMissingUnexpectedAndUnknownDecisions()
    {
        var plan = SyntheticMerge.Plan([DesktopEdit], [AndroidEdit]);
        IReadOnlyDictionary<Guid, Device>[] invalidDecisions =
        [
            new Dictionary<Guid, Device>(),
            new Dictionary<Guid, Device> { [Guid.Empty] = Device.Desktop },
            new Dictionary<Guid, Device> { [AccountId] = (Device)99 },
            new Dictionary<Guid, Device> { [AccountId] = Device.Desktop, [Guid.Empty] = Device.Android }
        ];

        foreach (var decisions in invalidDecisions)
        {
            Assert.Equal(SyntheticCommitStatus.InvalidResolution,
                plan.PrepareCommit([DesktopEdit], [AndroidEdit], decisions, out var prepared));
            Assert.Empty(prepared);
        }
    }

    [Fact]
    public void PrepareCommitDoesNotReturnPartialResultsWhenRevisionIsExhausted()
    {
        var conflictId = new Guid("00000000-0000-0000-0000-000000000002");
        var desktop = DesktopEdit with { Id = conflictId, Version = new(ulong.MaxValue, 1) };
        var android = AndroidEdit with { Id = conflictId };
        var plan = SyntheticMerge.Plan([Baseline, desktop], [android]);

        Assert.Equal(SyntheticCommitStatus.RevisionExhausted, plan.PrepareCommit(
            [desktop, Baseline], [android],
            new Dictionary<Guid, Device> { [conflictId] = Device.Desktop }, out var prepared));
        Assert.Empty(prepared);
    }
}
