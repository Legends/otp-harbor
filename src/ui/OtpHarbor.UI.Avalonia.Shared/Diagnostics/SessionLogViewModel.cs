using System.ComponentModel;
using System.Windows.Input;
using TOTP.Core.Services.Interfaces;
using TOTP.Localization;

namespace TOTP.Avalonia.Shared.Diagnostics;

public sealed class SessionLogViewModel(ISessionLogReader reader, Func<string, string> localize)
    : INotifyPropertyChanged
{
    private SessionLogSnapshot _snapshot = new();
    private ReloadAction? _reloadCommand;
    private bool _isExpanded;
    private bool _isLoading;
    private int _viewRevision;

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand ReloadCommand => _reloadCommand ??= new ReloadAction(this);
    public string Title => localize(CommonStringKeys.SessionLogTitle);
    public string Description => localize(CommonStringKeys.SessionLogDescription);
    public string ReloadLabel => localize(CommonStringKeys.SessionLogReload);
    public string? FileName => _snapshot.FileName;
    public bool HasFileName => FileName is not null;
    public string LogText => _snapshot.Text;
    public bool HasLogText => LogText.Length > 0;
    public bool HasStatus => _isLoading || !HasLogText || _snapshot.IsTruncated;

    public string Status => localize(_isLoading ? CommonStringKeys.SessionLogLoading
        : _snapshot.ReadFailed ? CommonStringKeys.SessionLogReadFailed
        : _snapshot.IsTruncated ? CommonStringKeys.SessionLogTruncated
        : CommonStringKeys.SessionLogEmpty);

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            Changed(nameof(IsExpanded));
            if (value)
            {
                _ = ReloadAsync();
            }
            else
            {
                _viewRevision++;
                _snapshot = new();
                _isLoading = false;
                NotifySnapshotChanged();
            }
        }
    }

    public void RefreshLanguage()
    {
        Changed(nameof(Title));
        Changed(nameof(Description));
        Changed(nameof(ReloadLabel));
        Changed(nameof(Status));
    }

    public async Task ReloadAsync()
    {
        if (!_isExpanded || _isLoading) return;

        var revision = _viewRevision;
        _isLoading = true;
        NotifySnapshotChanged();
        var snapshot = await reader.ReadLatestAsync();
        if (revision != _viewRevision) return;

        _snapshot = snapshot;
        _isLoading = false;
        NotifySnapshotChanged();
    }

    private void NotifySnapshotChanged()
    {
        Changed(nameof(FileName));
        Changed(nameof(HasFileName));
        Changed(nameof(LogText));
        Changed(nameof(HasLogText));
        Changed(nameof(Status));
        Changed(nameof(HasStatus));
        _reloadCommand?.NotifyCanExecuteChanged();
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));

    private sealed class ReloadAction(SessionLogViewModel owner) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => owner._isExpanded && !owner._isLoading;
        public void Execute(object? parameter) => _ = owner.ReloadAsync();
        public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
