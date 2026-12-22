using System.Windows.Input;
using TOTP.Avalonia.Mobile.Localization;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed partial class MobileShellViewModel
{
    private readonly MobileAsyncCommand _searchAllAccountsCommand;
    private int _favoriteSearchMatchCount;

    public IReadOnlyList<MobileAccountGroupItem> VisibleGroups { get; private set; } = [];
    public int FavoriteTileCount => HasEffectiveAccountSearch ? _favoriteSearchMatchCount : FavoriteCount;
    public bool ShowFavoritesTile => FavoriteTileCount > 0 || IsFavoritesFilterSelected;
    public bool ShowSearchAllAccounts => HasNoSearchResults && HasEffectiveAccountSearch
        && (IsFavoritesFilterSelected || HasSelectedGroup);
    public ICommand SearchAllAccountsCommand => _searchAllAccountsCommand;
    public string SearchAllAccountsText => Get(MobileStringKeys.SearchAllAccounts);

    private bool HasEffectiveAccountSearch => !string.IsNullOrWhiteSpace(SearchText);

    private string? SearchScopeName => IsFavoritesFilterSelected ? FavoritesText
        : Groups.FirstOrDefault(group => group.Id == _selectedGroupId)?.Name;

    private async Task SearchAllAccountsAsync()
    {
        if (IsFavoritesFilterSelected)
            await ToggleFavoritesFilterAsync();
        else
            await ClearGroupFilterAsync();

        if (Accounts.FirstOrDefault() is { } first)
            RequestAccountReveal(first.Id, highlight: false, alignToTop: true);
    }

    private IReadOnlyList<MobileAccountItem> ApplySearchScope(IReadOnlyList<MobileAccountItem> matches)
    {
        if (IsFavoritesFilterSelected)
            return matches.Where(account => account.IsFavorite).ToArray();
        if (_selectedGroupId is { } groupId)
            return matches.Where(account => account.Groups.Any(group => group.Id == groupId)).ToArray();
        return matches;
    }

    private void UpdateSearchTiles(IReadOnlyList<MobileAccountItem> queryMatches)
    {
        if (!HasEffectiveAccountSearch)
        {
            VisibleGroups = Groups;
            _favoriteSearchMatchCount = 0;
        }
        else
        {
            var groupCounts = new Dictionary<Guid, int>();
            var favoriteCount = 0;
            foreach (var account in queryMatches)
            {
                if (account.IsFavorite) favoriteCount++;
                foreach (var group in account.Groups)
                    groupCounts[group.Id] = groupCounts.GetValueOrDefault(group.Id) + 1;
            }

            _favoriteSearchMatchCount = favoriteCount;
            VisibleGroups = Groups
                .Where(group => group.IsSelected || groupCounts.ContainsKey(group.Id))
                .Select(group => group.WithAccountCount(groupCounts.GetValueOrDefault(group.Id)))
                .ToArray();
        }

        OnPropertyChanged(nameof(VisibleGroups));
        OnPropertyChanged(nameof(FavoriteTileCount));
        OnPropertyChanged(nameof(ShowFavoritesTile));
        OnPropertyChanged(nameof(HasAccountNavigationCards));
    }
}
