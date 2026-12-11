using System.ComponentModel;
using System.Runtime.CompilerServices;
using TOTP.Core.Validation;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Core.Models;

namespace TOTP.Avalonia.Mobile.Presentation;

public sealed class MobileAccountItem(
    Guid id,
    string issuer,
    string accountName,
    int configuredPeriodSeconds = TotpPeriodPolicy.DefaultSeconds,
    string customPeriodLabel = "",
    BrandInfo? brand = null,
    bool isFavorite = false,
    string addToFavoritesText = "",
    string removeFromFavoritesText = "",
    AccountGroup? group = null,
    IReadOnlyList<AccountGroup>? groups = null) : INotifyPropertyChanged
{
    private string _issuer = issuer;
    private string _accountName = accountName;
    private int _configuredPeriodSeconds = configuredPeriodSeconds;
    private string _code = string.Empty;
    private string _nextCode = string.Empty;
    private int _remainingSeconds;
    private int _periodSeconds = configuredPeriodSeconds;
    private string _customPeriodLabel = customPeriodLabel;
    private BrandInfo _brand = brand ?? BrandInfo.Generic(issuer);
    private bool _showIssuerLogo = true;
    private bool _isFavorite = isFavorite;
    private string _addToFavoritesText = addToFavoritesText;
    private string _removeFromFavoritesText = removeFromFavoritesText;
    private string _copyConfirmation = string.Empty;
    private bool _codeBindingsDirty;
    private bool _isCodeLoading = true;
    private IReadOnlyList<AccountGroup> _groups = ResolveGroups(group, groups);
    private bool _showNextToken;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = id;
    public string Issuer => _issuer;
    public string AccountName => _accountName;
    public int ConfiguredPeriodSeconds => _configuredPeriodSeconds;
    public bool HasCustomPeriod => ConfiguredPeriodSeconds != TotpPeriodPolicy.DefaultSeconds;
    public string CustomPeriodLabel => _customPeriodLabel;
    public BrandInfo Brand => _brand;
    public bool ShowIssuerLogo => _showIssuerLogo;
    public AccountGroup? Group => _groups.FirstOrDefault();
    public IReadOnlyList<AccountGroup> Groups => _groups;
    public bool IsFavorite => _isFavorite;
    public string FavoriteActionText => IsFavorite
        ? _removeFromFavoritesText
        : _addToFavoritesText;
    public string CopyConfirmation => _copyConfirmation;
    public bool HasCopyConfirmation => CopyConfirmation.Length > 0;
    public bool HasAccountName => AccountName.Length > 0;
    public string Code => _code;
    public string DisplayCode => FormatCode(_code);
    public string DisplayNextCode => FormatCode(_nextCode);
    public int RemainingSeconds => _remainingSeconds;
    public int PeriodSeconds => _periodSeconds;
    public bool IsExpiring => Code.Length > 0 && RemainingSeconds is > 0 and <= 10;
    public bool HasCode => Code.Length > 0;
    public bool IsCodeLoading => _isCodeLoading;
    public bool HasVisibleNextCode => _showNextToken
        && !HasCopyConfirmation
        && _nextCode.Length > 0
        && RemainingSeconds is > 0 and <= 10;
    public bool ShowNextTokenSlot => HasCode && (_showNextToken || HasCopyConfirmation);
    public bool ShowNextTokenPlaceholder =>
        _showNextToken && !HasCopyConfirmation && HasCode && !HasVisibleNextCode;

    public string DisplayName => HasAccountName
        ? $"{Issuer} · {AccountName}"
        : Issuer;

    internal void UpdateCode(
        string code,
        int remainingSeconds,
        int periodSeconds,
        string nextCode = "",
        bool notifyBindings = true)
    {
        var wasLoading = _isCodeLoading;
        _isCodeLoading = false;
        _code = code;
        _nextCode = nextCode;
        _remainingSeconds = Math.Max(1, remainingSeconds);
        _periodSeconds = Math.Max(_remainingSeconds, periodSeconds);
        if (notifyBindings)
        {
            _codeBindingsDirty = false;
            NotifyCodeChanged();
            if (wasLoading) OnPropertyChanged(nameof(IsCodeLoading));
        }
        else
        {
            _codeBindingsDirty = true;
        }
    }

    internal void UpdateAccountDetails(
        string issuer,
        string accountName,
        int configuredPeriodSeconds,
        string customPeriodLabel,
        BrandInfo brand)
    {
        var issuerChanged = !string.Equals(_issuer, issuer, StringComparison.Ordinal);
        var hadAccountName = HasAccountName;
        var accountNameChanged = !string.Equals(
            _accountName,
            accountName,
            StringComparison.Ordinal);
        var periodChanged = _configuredPeriodSeconds != configuredPeriodSeconds;

        _issuer = issuer;
        _accountName = accountName;
        _configuredPeriodSeconds = configuredPeriodSeconds;

        if (issuerChanged) OnPropertyChanged(nameof(Issuer));
        if (accountNameChanged) OnPropertyChanged(nameof(AccountName));
        if (hadAccountName != HasAccountName) OnPropertyChanged(nameof(HasAccountName));
        if (issuerChanged || accountNameChanged) OnPropertyChanged(nameof(DisplayName));
        if (periodChanged)
        {
            OnPropertyChanged(nameof(ConfiguredPeriodSeconds));
            OnPropertyChanged(nameof(HasCustomPeriod));
        }

        UpdateCustomPeriodLabel(customPeriodLabel);
        UpdateBrand(brand);
    }

    internal void Tick(bool notifyBindings = true)
    {
        if (_remainingSeconds <= 0) return;
        var wasExpiring = IsExpiring;
        var wasShowingNextCode = HasVisibleNextCode;
        _remainingSeconds--;
        if (!notifyBindings)
        {
            _codeBindingsDirty = true;
            return;
        }
        if (_codeBindingsDirty)
        {
            _codeBindingsDirty = false;
            NotifyCodeChanged();
            return;
        }
        OnPropertyChanged(nameof(RemainingSeconds));
        if (wasExpiring != IsExpiring)
            OnPropertyChanged(nameof(IsExpiring));
        if (wasShowingNextCode != HasVisibleNextCode)
            OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    internal void UpdateNextTokenPreference(bool show)
    {
        if (_showNextToken == show) return;
        _showNextToken = show;
        OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    internal void BeginCodeRefresh(bool notifyBindings = true)
    {
        if (_code.Length > 0 || _isCodeLoading) return;
        _isCodeLoading = true;
        if (notifyBindings)
            OnPropertyChanged(nameof(IsCodeLoading));
        else
            _codeBindingsDirty = true;
    }

    internal void RefreshCodeBindings()
    {
        if (!_codeBindingsDirty) return;
        _codeBindingsDirty = false;
        NotifyCodeChanged();
        OnPropertyChanged(nameof(IsCodeLoading));
    }

    internal void UpdateCustomPeriodLabel(string label)
    {
        if (_customPeriodLabel == label) return;
        _customPeriodLabel = label;
        OnPropertyChanged(nameof(CustomPeriodLabel));
    }

    internal void UpdateBrand(BrandInfo brand)
    {
        ArgumentNullException.ThrowIfNull(brand);
        if (ReferenceEquals(_brand, brand)
            || (_brand.Id == brand.Id
                && _brand.DisplayName == brand.DisplayName
                && _brand.Initials == brand.Initials
                && _brand.BackgroundColor == brand.BackgroundColor
                && _brand.IconData == brand.IconData
                && Equals(_brand.IconTransform, brand.IconTransform)
                && ReferenceEquals(_brand.IconImage, brand.IconImage)
                && ReferenceEquals(_brand.IconLayers, brand.IconLayers)
                && Equals(_brand.SourceTransform, brand.SourceTransform)
                && Equals(_brand.RuntimeIcon, brand.RuntimeIcon)
                && Equals(_brand.RuntimeAppearances, brand.RuntimeAppearances)))
        {
            return;
        }
        _brand = brand;
        OnPropertyChanged(nameof(Brand));
    }

    internal void UpdateLogoVisibility(bool visible)
    {
        if (_showIssuerLogo == visible) return;
        _showIssuerLogo = visible;
        OnPropertyChanged(nameof(ShowIssuerLogo));
    }

    internal void UpdateFavorite(bool isFavorite)
    {
        if (_isFavorite == isFavorite) return;
        _isFavorite = isFavorite;
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(FavoriteActionText));
    }

    internal void UpdateGroup(AccountGroup? group)
    {
        UpdateGroups(group is null ? [] : [group]);
    }

    internal void UpdateGroups(IReadOnlyList<AccountGroup> groups)
    {
        if (_groups.SequenceEqual(groups)) return;
        _groups = groups.ToArray();
        OnPropertyChanged(nameof(Group));
        OnPropertyChanged(nameof(Groups));
    }

    internal void UpdateGroupMembership(AccountGroup group, bool isMember)
    {
        var updated = _groups.Where(existing => existing.Id != group.Id).ToList();
        if (isMember) updated.Add(group);
        UpdateGroups(updated);
    }

    internal void UpdateFavoriteLocalization(string addText, string removeText)
    {
        if (_addToFavoritesText == addText && _removeFromFavoritesText == removeText) return;
        _addToFavoritesText = addText;
        _removeFromFavoritesText = removeText;
        OnPropertyChanged(nameof(FavoriteActionText));
    }

    internal void ShowCopyConfirmation(string message)
    {
        if (_copyConfirmation == message) return;
        _copyConfirmation = message;
        OnPropertyChanged(nameof(CopyConfirmation));
        OnPropertyChanged(nameof(HasCopyConfirmation));
        OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    internal void ClearCopyConfirmation() => ShowCopyConfirmation(string.Empty);

    internal void ClearCode(bool notifyBindings = true)
    {
        if (_code.Length == 0
            && _nextCode.Length == 0
            && _remainingSeconds == 0
            && _periodSeconds == ConfiguredPeriodSeconds
            && !_isCodeLoading)
        {
            _codeBindingsDirty = false;
            return;
        }

        var wasLoading = _isCodeLoading;
        _isCodeLoading = false;
        _code = string.Empty;
        _nextCode = string.Empty;
        _remainingSeconds = 0;
        _periodSeconds = ConfiguredPeriodSeconds;
        if (notifyBindings)
        {
            _codeBindingsDirty = false;
            NotifyCodeChanged();
            if (wasLoading) OnPropertyChanged(nameof(IsCodeLoading));
        }
        else
        {
            _codeBindingsDirty = true;
        }
    }

    private static IReadOnlyList<AccountGroup> ResolveGroups(
        AccountGroup? group,
        IReadOnlyList<AccountGroup>? groups)
    {
        var resolved = new List<AccountGroup>();
        if (group is not null) resolved.Add(group);
        foreach (var candidate in groups ?? [])
        {
            if (resolved.All(existing => existing.Id != candidate.Id))
                resolved.Add(candidate);
        }
        return resolved;
    }

    private static string FormatCode(string code)
    {
        if (code.Length < 2) return code;
        var midpoint = code.Length / 2;
        return $"{code[..midpoint]} {code[midpoint..]}";
    }

    private void NotifyCodeChanged()
    {
        OnPropertyChanged(nameof(Code));
        OnPropertyChanged(nameof(DisplayCode));
        OnPropertyChanged(nameof(DisplayNextCode));
        OnPropertyChanged(nameof(HasCode));
        OnPropertyChanged(nameof(RemainingSeconds));
        OnPropertyChanged(nameof(PeriodSeconds));
        OnPropertyChanged(nameof(IsExpiring));
        OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
