using System.Collections.Concurrent;
using System.ComponentModel;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Core.Models;
using TOTP.Core.Security.Models;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed partial class MobileShellViewModelTests
{
    [Theory]
    [InlineData("search")]
    [InlineData("search with no matches")]
    [InlineData("favorites")]
    [InlineData("group")]
    public async Task AccountList_FilteringAndReturningToLargeListKeepDisplayedCodesLive(string filter)
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var target = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice", group: group, isFavorite: true);
        var accounts = new List<Account> { target };
        accounts.AddRange(Enumerable.Range(1, 50)
            .Select(index => new Account(Guid.NewGuid(), $"Other issuer {index:D2}", ValidSecret)));
        var context = CreateContext(isConfigured: true, accounts);
        using var sut = context.Sut;
        await OpenAccountListWithRotatingCodesAsync(context);

        switch (filter)
        {
            case "search":
                sut.SearchText = "GitHub";
                break;
            case "search with no matches":
                sut.SearchText = "unmatched";
                break;
            case "favorites":
                await sut.ToggleFavoritesFilterAsync();
                break;
            case "group":
                Assert.Single(sut.Groups).SelectCommand.Execute(null);
                break;
        }

        if (filter == "search with no matches")
        {
            Assert.Empty(sut.Accounts);
            var before = context.AccountTotp.Invocations.Count;
            await WaitUntilAsync(() => context.AccountTotp.Invocations.Count > before, TimeSpan.FromSeconds(5));
        }
        else
        {
            Assert.Equal(target.ID, Assert.Single(sut.Accounts).Id);
            await AssertDisplayedCodesKeepRefreshingAsync(sut);
        }

        switch (filter)
        {
            case "search":
            case "search with no matches":
                await sut.ClearSearchAsync();
                break;
            case "favorites":
                await sut.ToggleFavoritesFilterAsync();
                break;
            case "group":
                await sut.ClearGroupFilterAsync();
                break;
        }

        Assert.Equal(accounts.Count, sut.Accounts.Count);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("new group")]
    [InlineData("existing group")]
    [InlineData("account editor")]
    public async Task AccountList_ReturningFromSettingsOrCancellingAnEditorRestoresDisplayedUpdates(string view)
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var account = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice", group: group);
        var context = CreateContext(isConfigured: true, [account]);
        using var sut = context.Sut;
        await OpenAccountListWithRotatingCodesAsync(context);

        switch (view)
        {
            case "settings":
                await sut.ShowSettingsAsync();
                Assert.True(sut.IsSettingsVisible);
                break;
            case "new group":
                await sut.BeginAddGroupAsync();
                Assert.True(sut.IsCreatingGroup);
                break;
            case "existing group":
                await sut.BeginEditGroupAsync(group.Id);
                Assert.True(sut.IsEditingGroup);
                break;
            case "account editor":
                await sut.BeginEditForAccountAsync(Assert.Single(sut.Accounts));
                Assert.True(sut.IsEditorVisible);
                await Task.Delay(TimeSpan.FromMilliseconds(1300), global::Xunit.TestContext.Current.CancellationToken);
                break;
        }

        Assert.False(sut.IsAccountListVisible);
        if (sut.IsGroupEditorVisible)
            await sut.CancelGroupEditAsync();
        else
            Assert.True(await sut.TryHandleBackNavigationAsync());
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountList_AccountDeletionKeepsOtherRowsLive(bool confirm)
    {
        var target = new Account(Guid.NewGuid(), "Alpha", ValidSecret);
        var other = new Account(Guid.NewGuid(), "Beta", ValidSecret);
        var context = CreateContext(isConfigured: true, [target, other]);
        using var sut = context.Sut;
        context.AccountManager.Setup(value => value.DeleteAsync(target)).ReturnsAsync(Result.Ok());
        await OpenAccountListWithRotatingCodesAsync(context);
        await sut.BeginDeleteForAccountAsync(sut.Accounts.Single(row => row.Id == target.ID));

        if (confirm)
            await sut.ConfirmDeleteAsync();
        else
            await sut.CancelDeleteAsync();

        Assert.False(sut.IsDeleteConfirmationVisible);
        var remainingIds = confirm ? new[] { other.ID } : [target.ID, other.ID];
        Assert.Equal(remainingIds, sut.Accounts.Select(row => row.Id));
        context.AccountManager.Verify(value => value.DeleteAsync(target), confirm ? Times.Once() : Times.Never());
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    private static async Task OpenAccountListWithRotatingCodesAsync(TestContext context)
    {
        ConfigureRotatingTestCodes(context);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
    }

    private static void ConfigureRotatingTestCodes(TestContext context)
    {
        var generation = 0;
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((IReadOnlyCollection<Guid> ids) =>
            {
                var code = Interlocked.Increment(ref generation) % 2 == 0 ? "654321" : "123456";
                return Task.FromResult(Result.Ok(new AccountTotpGenerationBatch(
                    ids.ToDictionary(id => id, _ => new TotpGenerationResult(code, 2, 30)), new HashSet<Guid>())));
            });
    }

    private static async Task AssertDisplayedCodesKeepRefreshingAsync(MobileShellViewModel sut)
    {
        Assert.True(sut.IsNativeAccountListVisible);
        var rows = sut.Accounts.Take(3).ToArray();
        Assert.NotEmpty(rows);
        sut.SetRealizedAccounts(rows);
        var currentCodes = rows.ToDictionary(row => row.Id, row => row.Code);
        Assert.All(currentCodes.Values, code => Assert.NotEmpty(code));
        var countdownChanges = new ConcurrentDictionary<Guid, byte>();
        var codeChanges = new ConcurrentDictionary<Guid, byte>();

        void ObserveChange(object? sender, PropertyChangedEventArgs args)
        {
            if (sender is not MobileAccountItem row) return;
            if (args.PropertyName == nameof(MobileAccountItem.RemainingSeconds) && row.RemainingSeconds == 1)
                countdownChanges.TryAdd(row.Id, 0);
            if (args.PropertyName == nameof(MobileAccountItem.DisplayCode) && row.HasCode && row.Code != currentCodes[row.Id])
                codeChanges.TryAdd(row.Id, 0);
        }

        foreach (var row in rows) row.PropertyChanged += ObserveChange;
        try
        {
            await WaitUntilAsync(() => countdownChanges.Count == rows.Length && codeChanges.Count == rows.Length,
                TimeSpan.FromSeconds(6));
        }
        finally
        {
            foreach (var row in rows) row.PropertyChanged -= ObserveChange;
        }
    }
}
