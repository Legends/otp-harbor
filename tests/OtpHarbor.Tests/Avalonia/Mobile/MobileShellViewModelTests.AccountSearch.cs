using FluentResults;
using Moq;
using TOTP.Core.Models;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed partial class MobileShellViewModelTests
{
    [Fact]
    public async Task AccountSearch_CountsMatchesInEveryMembershipAndHidesEmptyTiles()
    {
        var work = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var personal = new AccountGroup(Guid.NewGuid(), "Personal", "#4C956C");
        var games = new AccountGroup(Guid.NewGuid(), "Games", "#9C6ADE");
        var shared = new Account(Guid.NewGuid(), "Needle", ValidSecret, "alice", isFavorite: true, groups: [work, personal]);
        var personalMatch = new Account(Guid.NewGuid(), "Needle Labs", ValidSecret, "alice", group: personal);
        var workNonMatch = new Account(Guid.NewGuid(), "Needle", ValidSecret, "bob", group: work, isFavorite: true);
        var gamesAccount = new Account(Guid.NewGuid(), "Example", ValidSecret, "games", group: games);
        var ungrouped = new Account(Guid.NewGuid(), "Backblaze", ValidSecret);
        var context = CreateContext(isConfigured: true, [shared, personalMatch, workNonMatch, gamesAccount, ungrouped], appLockEnabled: false);
        context.AccountManager.Setup(manager => manager.UpdateAsync(ungrouped, It.IsAny<Account>()))
            .ReturnsAsync(Result.Ok());
        using var sut = context.Sut;
        await sut.InitializeAsync();

        sut.SearchText = "needle alice";

        Assert.Equal(new[] { shared.ID, personalMatch.ID }, sut.Accounts.Select(account => account.Id));
        Assert.True(sut.ShowFavoritesTile);
        Assert.Equal(1, sut.FavoriteTileCount);
        Assert.Collection(sut.VisibleGroups,
            tile =>
            {
                Assert.Equal(personal.Id, tile.Id);
                Assert.Equal(2, tile.AccountCount);
            },
            tile =>
            {
                Assert.Equal(work.Id, tile.Id);
                Assert.Equal(1, tile.AccountCount);
            });
        Assert.Equal(3, sut.Groups.Count);

        sut.SearchText = "bla";

        Assert.Equal(ungrouped.ID, Assert.Single(sut.Accounts).Id);
        Assert.False(sut.ShowFavoritesTile);
        Assert.Equal(0, sut.FavoriteTileCount);
        Assert.Empty(sut.VisibleGroups);
        Assert.False(sut.HasAccountNavigationCards);
        Assert.False(sut.IsNativeAccountGroupsVisible);

        await sut.ToggleAccountFavoriteAsync(Assert.Single(sut.Accounts));
        Assert.True(sut.ShowFavoritesTile);
        Assert.Equal(1, sut.FavoriteTileCount);

        await sut.ClearSearchAsync();
        Assert.Equal(5, sut.Accounts.Count);
        Assert.Equal(3, sut.VisibleGroups.Count);
        Assert.Equal(3, sut.FavoriteTileCount);
        Assert.Equal(2, Assert.Single(sut.VisibleGroups, tile => tile.Id == work.Id).AccountCount);
    }

    [Fact]
    public async Task AccountSearch_EmptyFavoritesStayVisibleWhileOtherGroupsShowTheirMatches()
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var favorite = new Account(Guid.NewGuid(), "Example", ValidSecret, isFavorite: true);
        var match = new Account(Guid.NewGuid(), "Backblaze", ValidSecret, group: group);
        var context = CreateContext(isConfigured: true, [favorite, match], cultureName: "de", appLockEnabled: false);
        using var sut = context.Sut;
        await sut.InitializeAsync();
        await sut.ToggleFavoritesFilterAsync();

        sut.SearchText = "bla";

        Assert.Empty(sut.Accounts);
        Assert.True(sut.IsFavoritesFilterSelected);
        Assert.True(sut.ShowFavoritesTile);
        Assert.Equal(0, sut.FavoriteTileCount);
        Assert.Equal(1, Assert.Single(sut.VisibleGroups).AccountCount);
        Assert.Equal("Keine Treffer in „Favoriten“.", sut.NoSearchResultsText);
        Assert.Equal("Alle Konten durchsuchen", sut.SearchAllAccountsText);
        Assert.True(sut.SearchAllAccountsCommand.CanExecute(null));

        sut.SearchAllAccountsCommand.Execute(null);

        Assert.Equal("bla", sut.SearchText);
        Assert.False(sut.IsFavoritesFilterSelected);
        Assert.False(sut.ShowFavoritesTile);
        Assert.False(sut.ShowSearchAllAccounts);
        Assert.Equal(match.ID, Assert.Single(sut.Accounts).Id);
    }
}
