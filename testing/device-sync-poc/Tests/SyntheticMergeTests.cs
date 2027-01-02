using Xunit;

namespace OtpHarbor.SyncPoc;

public sealed class SyntheticMergeTests
{
    private static readonly Guid AccountId = new("00000000-0000-0000-0000-000000000001");
    private static readonly SyntheticContent Original = new("Personal", "key-a");
    private static readonly SyntheticRecord Baseline = new(AccountId, new(1, 1), Original);
    private static readonly SyntheticRecord DesktopEdit = Baseline with { Version = new(2, 1), Content = Original with { Label = "Work" } };
    private static readonly SyntheticRecord AndroidEdit = Baseline with { Version = new(1, 2), Content = Original with { Label = "Private" } };
    private static readonly SyntheticRecord DesktopDelete = DesktopEdit with { Content = null };
    private static readonly SyntheticRecord AndroidDelete = AndroidEdit with { Content = null };

    [Fact]
    public void EmptySnapshotsStayEmpty() => Assert.Empty(SyntheticMerge.Compare([], []));

    [Theory]
    [InlineData(Device.Desktop, false)]
    [InlineData(Device.Android, false)]
    [InlineData(Device.Desktop, true)]
    [InlineData(Device.Android, true)]
    public void MissingRecordCopiesTheKnownRecordIncludingDeletionMarkers(Device source, bool deleted)
    {
        var known = new SyntheticRecord(AccountId, source == Device.Desktop ? new(1, 0) : new(0, 1),
            deleted ? null : Original);
        var result = Assert.Single(source == Device.Desktop
            ? SyntheticMerge.Compare([known], [])
            : SyntheticMerge.Compare([], [known]));
        AssertConverged(result, known);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void IndependentAddsWithTheSameIdCompareTheEntireValue(bool differentName, bool differentKey)
    {
        var desktop = new SyntheticRecord(AccountId, new(1, 0), Original);
        var android = new SyntheticRecord(AccountId, new(0, 1), Original with
        {
            Label = differentName ? "Other" : Original.Label,
            KeyId = differentKey ? "key-b" : Original.KeyId
        });
        var result = Compare(desktop, android);
        if (differentName || differentKey)
            AssertConflict(result, desktop, android);
        else
            AssertConverged(result, Baseline);
    }

    public enum Change { Unchanged, Edit, Delete }

    [Theory]
    [InlineData(Change.Unchanged, Change.Unchanged)]
    [InlineData(Change.Unchanged, Change.Edit)]
    [InlineData(Change.Unchanged, Change.Delete)]
    [InlineData(Change.Edit, Change.Unchanged)]
    [InlineData(Change.Edit, Change.Edit)]
    [InlineData(Change.Edit, Change.Delete)]
    [InlineData(Change.Delete, Change.Unchanged)]
    [InlineData(Change.Delete, Change.Edit)]
    [InlineData(Change.Delete, Change.Delete)]
    public void EveryPairOfChangesToAnExistingRecord(Change desktopChange, Change androidChange)
    {
        var desktop = desktopChange switch
        {
            Change.Edit => DesktopEdit,
            Change.Delete => DesktopDelete,
            _ => Baseline
        };
        var android = androidChange switch
        {
            Change.Edit => AndroidEdit,
            Change.Delete => AndroidDelete,
            _ => Baseline
        };
        var result = Compare(desktop, android);
        if (desktopChange == Change.Unchanged)
            AssertConverged(result, android);
        else if (androidChange == Change.Unchanged)
            AssertConverged(result, desktop);
        else if (desktopChange == Change.Delete && androidChange == Change.Delete)
            AssertConverged(result, new SyntheticRecord(AccountId, new(2, 2), null));
        else
            AssertConflict(result, desktop, android);
    }

    [Fact]
    public void IdenticalConcurrentEditsJoinBothCountersWithoutAnExtraWrite()
    {
        var android = AndroidEdit with { Content = DesktopEdit.Content };
        AssertConverged(Compare(DesktopEdit, android), DesktopEdit with { Version = new(2, 2) });
    }

    [Theory]
    [InlineData(Device.Desktop)]
    [InlineData(Device.Android)]
    public void AddThenDeleteBeforeFirstSyncPreservesTheDeletion(Device source)
    {
        var added = new SyntheticRecord(AccountId, source == Device.Desktop ? new(1, 0) : new(0, 1), Original);
        var deleted = added with { Version = source == Device.Desktop ? new(2, 0) : new(0, 2), Content = null };
        AssertConverged(Compare(added, deleted), deleted);
        AssertConverged(Compare(deleted, added), deleted);
        var independentAdd = added with { Version = source == Device.Desktop ? new(0, 1) : new(1, 0) };
        AssertConflict(Compare(deleted, independentAdd), deleted, independentAdd);
        AssertConflict(Compare(independentAdd, deleted), independentAdd, deleted);
    }

    [Fact]
    public void DifferentFieldsStillConflictAtAccountLevel()
    {
        var desktop = DesktopEdit with { Content = Original with { Favorite = true } };
        var android = AndroidEdit with { Content = Original with { GroupId = AccountId } };
        AssertConflict(Compare(desktop, android), desktop, android);
        AssertConflict(Compare(android, desktop), android, desktop);
    }

    [Theory]
    [InlineData(false, Device.Desktop)]
    [InlineData(false, Device.Android)]
    [InlineData(true, Device.Desktop)]
    [InlineData(true, Device.Android)]
    public void ExplicitResolutionSurvivesReplaysOfEitherInput(bool desktopDeleted, Device keep)
    {
        var desktop = desktopDeleted ? DesktopDelete : DesktopEdit;
        var android = desktopDeleted ? AndroidEdit : AndroidDelete;
        var conflict = Compare(desktop, android);
        var chosen = keep == Device.Desktop ? desktop : android;
        var resolved = conflict.Resolve(keep);
        Assert.Equal(chosen.Content, resolved.Content);
        Assert.Equal(keep == Device.Desktop ? new Revision(3, 2) : new Revision(2, 3), resolved.Version);
        AssertConverged(Compare(resolved, android), resolved);
        AssertConverged(Compare(desktop, resolved), resolved);
        AssertConverged(Compare(resolved, resolved), resolved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentResolutionsMustAgreeBeforeConvergence(bool deleted)
    {
        var conflict = Compare(DesktopEdit, deleted ? AndroidDelete : AndroidEdit);
        var desktop = conflict.Resolve(Device.Desktop);
        var android = conflict.Resolve(Device.Android);
        AssertConflict(Compare(desktop, android), desktop, android);
        AssertConflict(Compare(android, desktop), android, desktop);

        var sameContent = android with { Content = desktop.Content };
        AssertConverged(Compare(desktop, sameContent), desktop with { Version = new(3, 3) });
    }

    [Theory]
    [InlineData(Device.Desktop)]
    [InlineData(Device.Android)]
    public void ANewEditAfterResolvingAConflictSupersedesBothOriginalRecords(Device source)
    {
        var resolved = Compare(DesktopEdit, AndroidEdit).Resolve(source);
        var subsequent = resolved with
        {
            Version = source == Device.Desktop ? new(4, 2) : new(2, 4),
            Content = Original with { KeyId = "key-b" }
        };
        AssertConverged(Compare(subsequent, DesktopEdit), subsequent);
        AssertConverged(Compare(AndroidEdit, subsequent), subsequent);
        AssertConverged(Compare(resolved, subsequent), subsequent);
    }

    [Fact]
    public void OlderSnapshotsCannotResurrectADeletedRecord()
    {
        var deleted = DesktopDelete with { Version = new(8, 4) };
        foreach (var stale in new[] { Baseline, DesktopEdit, AndroidEdit, DesktopDelete })
        {
            AssertConverged(Compare(stale, deleted), deleted);
            AssertConverged(Compare(deleted, stale), deleted);
        }
    }

    [Fact]
    public void MoreEditsOnOneDeviceDoNotOverrideAnIndependentDeletion()
    {
        var changed = DesktopEdit with { Version = new(900, 1) };
        AssertConflict(Compare(changed, AndroidDelete), changed, AndroidDelete);
        AssertConflict(Compare(AndroidDelete, changed), AndroidDelete, changed);
    }

    [Fact]
    public void EverySmallRevisionPairIsSymmetricAndIdempotent()
    {
        var versions = (from desktop in Enumerable.Range(0, 4)
                        from android in Enumerable.Range(0, 4)
                        where desktop != 0 || android != 0
                        select new Revision((ulong)desktop, (ulong)android)).ToArray();
        foreach (var first in versions)
        foreach (var second in versions)
        {
            var left = Baseline with { Version = first };
            var right = Baseline with { Version = second };
            var expected = new Revision(Math.Max(first.Desktop, second.Desktop), Math.Max(first.Android, second.Android));
            AssertConverged(Compare(left, right), left with { Version = expected });

            if (first == second) continue;
            right = right with { Content = null };
            var result = Compare(left, right);
            var reverse = Compare(right, left);
            Assert.Equal(result.Desktop, reverse.Android);
            Assert.Equal(result.Android, reverse.Desktop);
            Assert.Equal(result, Compare(result.Desktop, result.Android));
            if (expected == first)
                AssertConverged(result, left);
            else if (expected == second)
                AssertConverged(result, right);
            else
                AssertConflict(result, left, right);
        }
    }

    [Fact]
    public void RecreatingAnAccountWithANewIdDoesNotRemoveTheOldDeletionMarker()
    {
        var replacement = DesktopEdit with { Id = new Guid("00000000-0000-0000-0000-000000000002"), Version = new(1, 0) };
        var result = SyntheticMerge.Compare([replacement, DesktopDelete], [Baseline]);
        Assert.Collection(result,
            item => AssertConverged(item, DesktopDelete),
            item => AssertConverged(item, replacement));
    }

    [Fact]
    public void DifferentIdsStayIndependentAndRetryDoesNotDuplicateRecords()
    {
        var second = AndroidEdit with { Id = new Guid("00000000-0000-0000-0000-000000000002"), Content = Original };
        var third = DesktopDelete with { Id = new Guid("00000000-0000-0000-0000-000000000003") };
        var result = SyntheticMerge.Compare([third, DesktopEdit], [second, AndroidDelete]);
        Assert.Collection(result,
            item => AssertConflict(item, DesktopEdit, AndroidDelete),
            item => AssertConverged(item, second),
            item => AssertConverged(item, third));
        var retry = SyntheticMerge.Compare(result.Select(item => item.Desktop), result.Select(item => item.Android));
        Assert.Equal(result, retry);
    }

    [Fact]
    public void InvalidOrAmbiguousSnapshotsFailBeforeReturningAnyResults()
    {
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([Baseline, Baseline], []));
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([], [Baseline, AndroidDelete]));
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([Baseline with { Id = Guid.Empty }], []));
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([], [Baseline with { Version = default }]));
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([Baseline], [Baseline with { Content = null }]));
        Assert.Throws<InvalidDataException>(() => SyntheticMerge.Compare([Baseline], [Baseline with { Content = AndroidEdit.Content }]));
    }

    [Fact]
    public void ResolutionRejectsUnknownChoicesAndCounterOverflow()
    {
        Assert.Throws<InvalidOperationException>(() => Compare(Baseline, Baseline).Resolve(Device.Desktop));
        Assert.Throws<ArgumentOutOfRangeException>(() => Compare(DesktopEdit, AndroidEdit).Resolve((Device)99));
        var maximum = DesktopEdit with { Version = new(ulong.MaxValue, 1) };
        Assert.Throws<OverflowException>(() => Compare(maximum, AndroidDelete).Resolve(Device.Desktop));
    }

    private static MergeResult Compare(SyntheticRecord desktop, SyntheticRecord android) =>
        Assert.Single(SyntheticMerge.Compare([desktop], [android]));

    private static void AssertConverged(MergeResult result, SyntheticRecord expected)
    {
        Assert.False(result.RequiresReview);
        Assert.Equal(expected, result.Desktop);
        Assert.Equal(expected, result.Android);
    }

    private static void AssertConflict(MergeResult result, SyntheticRecord desktop, SyntheticRecord android)
    {
        Assert.True(result.RequiresReview);
        Assert.Equal(desktop, result.Desktop);
        Assert.Equal(android, result.Android);
    }
}
