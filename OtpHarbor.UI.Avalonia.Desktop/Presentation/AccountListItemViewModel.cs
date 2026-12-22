using System.ComponentModel;
using System.Windows.Input;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Core.Validation;
using TOTP.Core.Models;

namespace TOTP.Avalonia.Desktop.Presentation;

public sealed class AccountListItemViewModel(
    Guid id,
    string issuer,
    string accountName,
    bool isRecentlyAdded = false,
    ICommand? copyCodeCommand = null,
    int configuredPeriodSeconds = TotpPeriodPolicy.DefaultSeconds,
    string customPeriodLabel = "",
    BrandInfo? brand = null,
    AccountGroup? group = null,
    bool isFavorite = false,
    ICommand? toggleFavoriteCommand = null,
    IReadOnlyList<AccountGroup>? groups = null) : INotifyPropertyChanged
{
    private bool _isRecentlyAdded = isRecentlyAdded;
    private string _code = string.Empty;
    private string _nextCode = string.Empty;
    private int _remainingSeconds;
    private int _periodSeconds;
    private string _customPeriodLabel = customPeriodLabel;
    private BrandInfo _brand = brand ?? BrandInfo.Generic(issuer);
    private bool _showIssuerLogo = true;
    private bool _isFavorite = isFavorite;
    private string _copyConfirmation = string.Empty;
    private bool _codeBindingsDirty;
    private bool _showNextToken;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = id;
    public string Issuer { get; } = issuer;
    public string AccountName { get; } = accountName;
    public ICommand? CopyCodeCommand { get; } = copyCodeCommand;
    public int ConfiguredPeriodSeconds { get; } = configuredPeriodSeconds;
    public bool HasCustomPeriod => ConfiguredPeriodSeconds != TotpPeriodPolicy.DefaultSeconds;
    public string CustomPeriodLabel => _customPeriodLabel;
    public BrandInfo Brand => _brand;
    public bool ShowIssuerLogo => _showIssuerLogo;
    public IReadOnlyList<AccountGroup> Groups { get; } = ResolveGroups(group, groups);
    public AccountGroup? Group => Groups.FirstOrDefault();
    public bool IsFavorite => _isFavorite;
    public ICommand? ToggleFavoriteCommand { get; } = toggleFavoriteCommand;

    public string CopyConfirmation
    {
        get => _copyConfirmation;
        private set
        {
            if (_copyConfirmation == value) return;
            _copyConfirmation = value;
            OnPropertyChanged(nameof(CopyConfirmation));
            OnPropertyChanged(nameof(HasCopyConfirmation));
            OnPropertyChanged(nameof(HasVisibleNextCode));
            OnPropertyChanged(nameof(ShowNextTokenSlot));
            OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
        }
    }

    public bool HasCopyConfirmation => CopyConfirmation.Length > 0;

    public string Code => _code;

    public string DisplayCode => Code.Length < 2
        ? Code
        : Code.Insert(Code.Length / 2, " ");

    public string DisplayNextCode => _nextCode.Length < 2
        ? _nextCode
        : _nextCode.Insert(_nextCode.Length / 2, " ");

    public string NextCodePlaceholder => Code.Length == 8 ? "•••• ••••" : "••• •••";

    public bool HasVisibleNextCode => _showNextToken
        && !HasCopyConfirmation
        && _nextCode.Length > 0
        && RemainingSeconds is > 0 and <= 10;

    public bool ShowNextTokenSlot => HasCode && (_showNextToken || HasCopyConfirmation);

    public bool ShowNextTokenPlaceholder =>
        _showNextToken && !HasCopyConfirmation && HasCode && !HasVisibleNextCode;

    public bool HasCode => Code.Length > 0;
    public bool IsExpiring => HasCode && RemainingSeconds is > 0 and <= 10;

    public int RemainingSeconds => _remainingSeconds;

    public int PeriodSeconds => _periodSeconds;

    public bool IsRecentlyAdded
    {
        get => _isRecentlyAdded;
        private set
        {
            if (_isRecentlyAdded == value) return;
            _isRecentlyAdded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRecentlyAdded)));
        }
    }

    public void ClearRecentlyAdded() => IsRecentlyAdded = false;

    public void ShowCopyConfirmation(string message) =>
        CopyConfirmation = message ?? string.Empty;

    public void ClearCopyConfirmation() => CopyConfirmation = string.Empty;

    public void UpdateFavorite(bool isFavorite)
    {
        if (_isFavorite == isFavorite) return;
        _isFavorite = isFavorite;
        OnPropertyChanged(nameof(IsFavorite));
    }

    public void UpdateBrand(BrandInfo brand)
    {
        ArgumentNullException.ThrowIfNull(brand);
        if (ReferenceEquals(_brand, brand)) return;
        _brand = brand;
        OnPropertyChanged(nameof(Brand));
    }

    public void UpdateLogoVisibility(bool visible)
    {
        if (_showIssuerLogo == visible) return;
        _showIssuerLogo = visible;
        OnPropertyChanged(nameof(ShowIssuerLogo));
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

    public void UpdateCustomPeriodLabel(string label)
    {
        if (_customPeriodLabel == label) return;
        _customPeriodLabel = label;
        OnPropertyChanged(nameof(CustomPeriodLabel));
    }

    public void UpdateCode(
        string code,
        int remainingSeconds,
        int periodSeconds,
        string nextCode = "",
        bool notifyBindings = true)
    {
        _code = code;
        _nextCode = nextCode;
        _remainingSeconds = Math.Max(1, remainingSeconds);
        _periodSeconds = Math.Max(_remainingSeconds, periodSeconds);
        if (notifyBindings)
        {
            _codeBindingsDirty = false;
            NotifyCodeChanged();
        }
        else
        {
            _codeBindingsDirty = true;
        }
    }

    public void Tick(bool notifyBindings = true)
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

    public void UpdateNextTokenPreference(bool show)
    {
        if (_showNextToken == show) return;
        _showNextToken = show;
        OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    public void ClearCode(bool notifyBindings = true)
    {
        if (_code.Length == 0
            && _nextCode.Length == 0
            && _remainingSeconds == 0
            && _periodSeconds == 0)
        {
            if (notifyBindings && _codeBindingsDirty)
            {
                _codeBindingsDirty = false;
                NotifyCodeChanged();
            }
            return;
        }

        _code = string.Empty;
        _nextCode = string.Empty;
        _remainingSeconds = 0;
        _periodSeconds = 0;
        if (notifyBindings)
        {
            _codeBindingsDirty = false;
            NotifyCodeChanged();
        }
        else
        {
            _codeBindingsDirty = true;
        }
    }

    public void RefreshCodeBindings()
    {
        if (!_codeBindingsDirty) return;
        _codeBindingsDirty = false;
        NotifyCodeChanged();
    }

    private void NotifyCodeChanged()
    {
        OnPropertyChanged(nameof(Code));
        OnPropertyChanged(nameof(DisplayCode));
        OnPropertyChanged(nameof(DisplayNextCode));
        OnPropertyChanged(nameof(NextCodePlaceholder));
        OnPropertyChanged(nameof(HasCode));
        OnPropertyChanged(nameof(RemainingSeconds));
        OnPropertyChanged(nameof(PeriodSeconds));
        OnPropertyChanged(nameof(IsExpiring));
        OnPropertyChanged(nameof(HasVisibleNextCode));
        OnPropertyChanged(nameof(ShowNextTokenSlot));
        OnPropertyChanged(nameof(ShowNextTokenPlaceholder));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
