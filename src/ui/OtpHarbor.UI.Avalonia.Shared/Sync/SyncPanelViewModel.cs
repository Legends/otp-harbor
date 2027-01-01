using System.ComponentModel;
using System.Globalization;
using System.Security.Cryptography;
using Avalonia.Media.Imaging;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Import;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using K = TOTP.Localization.CommonStringKeys;

namespace TOTP.Avalonia.Shared.Sync;

public sealed class SyncPanelViewModel(
    IDeviceSync service, Func<string, string> localize, IQrCodeService qr,
    Func<CancellationToken, Task<string?>>? scan = null) : INotifyPropertyChanged, ISyncInteraction
{
    private CancellationTokenSource? _operation;
    private CancellationTokenSource? _receiving;
    private Task? _receiveTask;
    private bool _canReceive;
    private bool _incoming;
    private TaskCompletionSource<bool>? _approval;
    private TaskCompletionSource<string?>? _password;
    private bool _enrolling;
    private TaskCompletionSource<IReadOnlyDictionary<SyncKey, SyncSide>?>? _review;
    private bool _ready;
    private bool _suspended;
    private bool _paired;
    private string? _feedback;
    private SyncProgress? _progress;
    private bool _forgetting;
    private DateTimeOffset? _lastSuccessfulSync;
    private string[] _changeLabels = [];
    private string _changeQuery = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? AccountsChanged;
    public event EventHandler<string>? RecoveryRequested;
    public Func<Task<bool>>? OpenIncomingSyncAsync { get; set; }
    public bool CanReviewBackup => !IsBusy && !_forgetting && (_ready || _suspended) && service.RecoveryFile is not null;
    public string ReviewBackupText => localize(K.SyncReviewBackup);
    public string BackupHelp => localize(K.SyncBackupHelp);

    public void ReviewBackup()
    {
        if (CanReviewBackup && service.RecoveryFile is { } path)
            RecoveryRequested?.Invoke(this, path);
    }

    private bool IsDesktop => service.IsDesktop;
    public bool IsPairingEntry => IsIdle && !_paired;
    public bool IsPairedDashboard => !_forgetting && !IsBusy && _paired;
    public SymbolIconKind PeerIcon => IsDesktop ? SymbolIconKind.Phone : SymbolIconKind.Monitor;
    public string PairingTitle => localize(IsDesktop ? K.SyncConnectAndroid : K.SyncConnectDesktop);
    public string PairedDeviceTitle => localize(IsDesktop ? K.SyncPairedAndroid : K.SyncPairedDesktop);
    public string PairingNetwork => localize(K.SyncPairingNetwork);
    public string PairingUnlock => localize(K.SyncPairingUnlock);
    public string LocalOnly => localize(K.SyncLocalOnly);
    public string LastSyncText => _lastSuccessfulSync is { } time
        ? string.Format(CultureInfo.CurrentCulture, localize(K.SyncLastSession), time.ToLocalTime())
        : localize(K.SyncNoSessionSync);
    public string Instructions => localize(_paired ? K.SyncReady : service.IsDesktop ? K.SyncPairDesktop : K.SyncPairAndroid);
    public string StartText => localize(service.IsDesktop
        ? _paired ? K.SyncPocStartSync : K.SyncPocStartPairing
        : _paired ? K.SyncPocSyncNow : K.SyncPocScan);
    public string AddressText => localize(K.SyncPocManualAddress);
    public string AdvancedText => localize(K.AdvancedOptions);
    public string StopText => localize(K.SyncPocStop);
    public string ForgetText => localize(K.SyncPocForget);
    public string ForgetConfirmText => localize(K.SyncForgetConfirm);
    public string CancelText => localize(K.Cancel);
    public string QrText => localize(K.SyncPocPairingQr);
    public string ApproveText => localize(K.SyncPocApprove);
    public string ApplyText => localize(Conflicts.Count == 0 ? K.SyncConfirmChanges : K.SyncApply);
    public string LostDeviceText => localize(K.SyncLostDevice);
    public string GroupHelp => localize(K.SyncGroupHelp);
    public string DeletionHelp => localize(K.SyncDeletionHelp);
    public bool HasDeletion => Conflicts.Any(row => row.HasAccountDeletion)
        || Changes.Any(change => !change.IsGroup && change.Kind == SyncChangeKind.Deleted);
    public bool HasGroups => Conflicts.Any(row => row.Key.IsGroup) || Changes.Any(change => change.IsGroup);
    public IReadOnlyList<SyncChange> Changes { get; private set; } = [];
    private string FormatChange(SyncChange change) => string.Format(CultureInfo.CurrentCulture,
        localize(K.SyncChangeLabel), localize(change.Target == SyncSide.Desktop ? K.SyncDesktop : K.SyncAndroid),
        localize(change.Kind switch
        {
            SyncChangeKind.Added => K.SyncAdd,
            SyncChangeKind.Updated => K.SyncUpdate,
            _ => K.SyncDelete
        }), (change.IsGroup ? localize(K.SyncGroup) + " · " : "") + ImportReviewViewModel.Safe(change.Label));
    public string SearchChangesText => localize(K.SyncSearchChanges);
    public string NoMatchingChangesText => localize(K.SyncNoMatchingChanges);
    public bool HasChanges => Changes.Count > 0;
    public string ChangeQuery
    {
        get => _changeQuery;
        set
        {
            if (_changeQuery == value) return;
            _changeQuery = value ?? string.Empty;
            PropertyChanged?.Invoke(this, new(nameof(ChangeLabels)));
            PropertyChanged?.Invoke(this, new(nameof(HasNoMatchingChanges)));
        }
    }
    public IReadOnlyList<string> ChangeLabels => string.IsNullOrWhiteSpace(_changeQuery) ? _changeLabels
        : _changeLabels.Where(label => label.Contains(_changeQuery.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
    public bool HasNoMatchingChanges => HasChanges && ChangeLabels.Count == 0;
    public string Summary => string.Format(CultureInfo.CurrentCulture, localize(K.SyncChangeCount), Changes.Count, Conflicts.Count);
    public string? Feedback => _feedback switch
    {
        K.SyncExchanging when _progress == SyncProgress.ExchangingAccounts => null,
        K.SyncFinishing when _progress is SyncProgress.Finishing or SyncProgress.AwaitingConfirmation => null,
        null => null,
        _ => localize(_feedback)
    };
    public bool HasProgress => _progress.HasValue;
    private bool HasActiveProgress => _progress is not null and not SyncProgress.Complete;
    public string? StageTitle => _progress switch
    {
        SyncProgress.WaitingForPeer => localize(K.SyncStageConnect),
        SyncProgress.ExchangingAccounts => localize(K.SyncStageExchange),
        SyncProgress.ReviewingChanges => localize(_feedback == K.SyncWaitingForInitiator
            ? K.SyncStageAwaitReview : K.SyncStageReview),
        SyncProgress.Finishing => localize(K.SyncStageSave),
        SyncProgress.AwaitingConfirmation => localize(K.SyncStageVerify),
        SyncProgress.Complete => localize(K.SyncStageComplete),
        _ => null
    };
    public bool IsBusy => _operation is not null || _incoming;
    public bool IsIdle => _ready && !IsBusy && !HasActiveProgress && !_forgetting;
    public bool ShowManual => IsIdle && !service.IsDesktop && _paired;
    public bool IsManualExpanded { get; set; }
    public bool CanForget => !IsBusy && !_forgetting && (IsIdle && _paired || _suspended);
    public bool IsForgetting => _forgetting;
    public bool CanStart => IsIdle;
    public bool HasCode => _approval is not null;
    public bool NeedsPassword => _password is not null;
    public string PasswordText => localize(K.SyncPassword);
    public string VerifyCodeTitle => localize(K.SyncVerifyCodeTitle);
    public string PasswordTitle => localize(_enrolling ? K.SyncVerifyRecoveryTitle : K.SyncPocForget);
    public string PasswordHelp => localize(_enrolling ? K.SyncRecoveryHelp : K.SyncAuthorize);
    public string ContinueText => localize(K.SyncContinue);
    public string RevealPasswordText => localize(K.SyncShowPassword);
    public string RevealPasswordHelp => localize(K.SyncShowPasswordHelp);
    public string Password { get; set; } = string.Empty;
    public bool HasReview => _review is not null;
    public string ReviewTitle => localize(K.SyncStageReview);
    public bool ShowStatusCard => !HasReview && !HasCode && (HasProgress || Feedback is not null);
    public bool ShowStandaloneStop => IsBusy && !HasReview;
    public bool CanApply => HasReview && Conflicts.All(row => row.Choice is not null);
    public bool HasQr => QrImage is not null;
    public Bitmap? QrImage { get; private set; }
    public string? Code { get; private set; }
    public string? Endpoint { get; private set; }
    public string? Address { get; set; }
    public IReadOnlyList<SyncConflictRow> Conflicts { get; private set; } = [];

    public async Task ActivateAsync()
    {
        if (IsBusy) return;
        _ready = false;
        if (!HasActiveProgress)
        {
            _feedback = null;
            _progress = null;
        }
        Refresh();
        var status = await service.GetStatusAsync();
        _ready = status is SyncStatus.Paired or SyncStatus.Unpaired;
        _suspended = status is SyncStatus.ReviewRequired or SyncStatus.HistoryFull or SyncStatus.CleanupPending;
        _paired = status == SyncStatus.Paired || _suspended;
        if (!_paired) _lastSuccessfulSync = null;
        if (!_ready) _feedback = StatusKey(status);
        Refresh();
    }

    public async void Start()
    {
        if (!CanStart) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        _feedback = null;
        _progress = null;
        Refresh();
        try
        {
            await PauseReceptionAsync();
            operation.Token.ThrowIfCancellationRequested();
            string? offer = null;
            if (!service.IsDesktop && !_paired)
            {
                offer = await scan!(operation.Token);
                if (offer is null)
                {
                    if (!operation.IsCancellationRequested) _feedback = K.SyncScanFailed;
                    return;
                }
            }
            var result = await service.RunAsync(service.IsDesktop ? null : Address?.Trim(), offer, this, operation.Token);
            if (result == SyncStatus.Paired) _paired = true;
            if (!service.IsDesktop && result is SyncStatus.Complete or SyncStatus.NoChanges)
            {
                Address = null;
                IsManualExpanded = false;
            }
            if (result == SyncStatus.DiscoveryFailed) IsManualExpanded = true;
            if (result is SyncStatus.ConnectionFailed or SyncStatus.StorageFailed or SyncStatus.Stale
                or SyncStatus.Interrupted or SyncStatus.ReviewRequired or SyncStatus.HistoryFull)
            {
                var current = await service.GetStatusAsync();
                _suspended = current is SyncStatus.ReviewRequired or SyncStatus.HistoryFull or SyncStatus.CleanupPending;
                _ready = current is SyncStatus.Unpaired or SyncStatus.Paired;
                _paired = current == SyncStatus.Paired || _suspended;
            }
            ShowResult(result);
            if (_paired && result is SyncStatus.Complete or SyncStatus.ConnectionFailed or SyncStatus.Stale or SyncStatus.Interrupted)
                AccountsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            _feedback = K.SyncFailed;
        }
        finally
        {
            _operation = null;
            if (_progress != SyncProgress.Complete) _progress = null;
            ClearReview();
            Refresh();
            StartReceiving();
        }
    }

    public void ShowStatus(SyncStatus status, string? detail = null)
    {
        if (_operation is null && !_incoming) return;
        if (_operation?.IsCancellationRequested == true) return;
        ClearReview();
        _feedback = StatusKey(status);
        if (status == SyncStatus.Waiting && detail is not null)
        {
            if (_paired) Endpoint = detail;
            else
            {
                var png = qr.GenerateQr(detail);
                try
                {
                    using var data = new MemoryStream(png, false);
                    QrImage = new Bitmap(data);
                    _feedback = K.SyncPairDesktop;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(png);
                }
            }
        }
        Refresh();
    }

    public void ReportProgress(SyncProgress progress)
    {
        var operation = _operation ?? _receiving;
        if (operation is null || operation.IsCancellationRequested) return;
        _progress = progress;
        if (progress == SyncProgress.ExchangingAccounts) Endpoint = null;
        _feedback = progress switch
        {
            SyncProgress.ExchangingAccounts => K.SyncExchanging,
            SyncProgress.Finishing or SyncProgress.AwaitingConfirmation => K.SyncFinishing,
            _ => _feedback
        };
        Refresh();
    }

    public async Task<string?> RequestPasswordAsync(bool enrollment, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ClearReview();
        _feedback = null;
        _enrolling = enrollment;
        _password = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Refresh();
        return await _password.Task.WaitAsync(token);
    }

    public void ConfirmPassword()
    {
        if (_password is null || string.IsNullOrWhiteSpace(Password)) return;
        _password.TrySetResult(Password);
        ShowStatus(SyncStatus.Connecting);
    }

    public async Task<bool> ConfirmCodeAsync(string code, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ClearReview();
        _feedback = K.SyncCode;
        Code = code;
        _approval = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Refresh();
        return await _approval.Task.WaitAsync(token);
    }

    public void Approve()
    {
        if (_approval is null) return;
        _approval.TrySetResult(true);
        ShowStatus(SyncStatus.AwaitingApproval);
    }

    public async Task<bool> BeginIncomingAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_operation is not null || OpenIncomingSyncAsync is not { } open || !await open()) return false;
        token.ThrowIfCancellationRequested();
        _incoming = true;
        Refresh();
        return true;
    }

    public async Task<IReadOnlyDictionary<SyncKey, SyncSide>?> ReviewAsync(SyncPreview preview, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_operation is null) return null;
        _review = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Changes = preview.Changes;
        _changeLabels = Changes.Select(FormatChange).ToArray();
        _feedback = preview.Conflicts.Count == 0 ? K.SyncReviewChanges : K.SyncReview;
        Conflicts = preview.Conflicts.Select(conflict => new SyncConflictRow(conflict, localize, Refresh)).ToArray();
        Refresh();
        return await _review.Task.WaitAsync(token);
    }

    public void Apply()
    {
        if (!CanApply) return;
        _review!.TrySetResult(Conflicts.ToDictionary(row => row.Key, row => row.Choice!.Value));
        ClearReview();
        _feedback = K.SyncFinishing;
        Refresh();
    }

    public void AskForget()
    {
        if (!CanForget) return;
        _forgetting = true;
        Refresh();
    }

    public async void Forget()
    {
        if (!_forgetting || IsBusy) return;
        _forgetting = false;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        _progress = null;
        Refresh();
        try
        {
            await PauseReceptionAsync();
            operation.Token.ThrowIfCancellationRequested();
            var result = await service.ForgetAsync(this, operation.Token);
            if (result == SyncStatus.Unpaired)
            {
                _paired = false;
                _lastSuccessfulSync = null;
                _suspended = false;
                _ready = true;
                Address = null;
                IsManualExpanded = false;
                _feedback = K.SyncPocForgotten;
            }
            else
            {
                _feedback = StatusKey(result);
                if (await service.GetStatusAsync() == SyncStatus.CleanupPending)
                {
                    _ready = false;
                    _suspended = true;
                    _feedback = K.SyncCleanupPending;
                }
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        finally
        {
            _operation = null;
            ClearReview();
            Refresh();
            StartReceiving();
        }
    }

    public void Stop()
    {
        if (!IsBusy && !_forgetting && !HasReview && !HasCode && _progress != SyncProgress.Complete) return;
        var operation = _operation;
        var receiver = _incoming ? _receiving : null;
        _feedback = null;
        _progress = null;
        _forgetting = false;
        ClearReview();
        // Cancellation can complete the session immediately. Its final status must win.
        operation?.Cancel();
        receiver?.Cancel();
        Refresh();
    }

    public void SetReceptionEnabled(bool enabled)
    {
        _canReceive = enabled;
        if (enabled) StartReceiving();
        else
        {
            _receiving?.Cancel();
            if (_operation is null && HasProgress)
            {
                _progress = null;
                Refresh();
            }
        }
    }

    private void StartReceiving()
    {
        if (!_canReceive || _operation is not null || _receiving is not null) return;
        _receiving = new CancellationTokenSource();
        _receiveTask = ReceiveAsync(_receiving);
    }

    private async Task PauseReceptionAsync()
    {
        _receiving?.Cancel();
        if (_receiveTask is { } pending) await pending;
    }

    private async Task ReceiveAsync(CancellationTokenSource reception)
    {
        // Publish the receive task before a receiver that has nothing to do can return.
        await Task.Yield();
        var token = reception.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var result = await service.ReceiveAsync(this, token);
                if (_incoming || HasActiveProgress)
                {
                    _incoming = false;
                    ClearReview();
                    ShowResult(result);
                    Refresh();
                }
                if (result is SyncStatus.Complete or SyncStatus.Stale or SyncStatus.Interrupted)
                    AccountsChanged?.Invoke(this, EventArgs.Empty);
                if (result is SyncStatus.Unpaired or SyncStatus.Unauthorized or SyncStatus.ReviewRequired
                    or SyncStatus.HistoryFull or SyncStatus.CleanupPending or SyncStatus.Unsupported)
                    return;
                // Retry transient discovery and socket failures without keeping either host busy.
                await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            if (_incoming || HasActiveProgress)
            {
                _incoming = false;
                _progress = null;
                ClearReview();
                Refresh();
            }
            _receiving = null;
            _receiveTask = null;
            reception.Dispose();
            if (token.IsCancellationRequested) StartReceiving();
        }
    }

    private void ClearReview()
    {
        _approval = null;
        _password = null;
        Password = string.Empty;
        _review = null;
        Code = null;
        Endpoint = null;
        QrImage?.Dispose();
        QrImage = null;
        Conflicts = [];
        Changes = [];
        _changeLabels = [];
        _changeQuery = string.Empty;
    }

    private void ShowResult(SyncStatus result)
    {
        _feedback = result == SyncStatus.Paired ? null : StatusKey(result);
        _progress = result is SyncStatus.Complete or SyncStatus.NoChanges ? SyncProgress.Complete : null;
        if (_progress == SyncProgress.Complete) _lastSuccessfulSync = DateTimeOffset.UtcNow;
    }

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    private string StatusKey(SyncStatus status) => status switch
    {
        SyncStatus.Waiting => K.SyncWaiting,
        SyncStatus.Searching => K.SyncPocSearching,
        SyncStatus.Connecting => K.SyncConnecting,
        SyncStatus.Reviewing => K.SyncReview,
        SyncStatus.Complete => K.SyncComplete,
        SyncStatus.Cancelled => K.SyncCancelled,
        SyncStatus.Expired => K.SyncExpired,
        SyncStatus.InvalidAddress => service.IsDesktop ? K.SyncNoNetwork : K.SyncPocInvalidManualAddress,
        SyncStatus.DiscoveryFailed => K.SyncPocUseManual,
        SyncStatus.Unauthorized => K.SyncDenied,
        SyncStatus.Stale => K.SyncStale,
        SyncStatus.InvalidData => K.SyncInvalidData,
        SyncStatus.StorageFailed => K.SyncPocStorageFailed,
        SyncStatus.RecoveryFailed => K.SyncRecoveryFailed,
        SyncStatus.PeerMismatch => K.SyncPeerMismatch,
        SyncStatus.Interrupted => K.SyncInterrupted,
        SyncStatus.WaitingForInitiator => K.SyncWaitingForInitiator,
        SyncStatus.AuthorizationCancelled => K.SyncAuthorizationCancelled,
        SyncStatus.AuthorizationFailed => K.SyncAuthorizationFailed,
        SyncStatus.HistoryFull => K.SyncRetire,
        SyncStatus.ReviewRequired => K.SyncRecoveryNotice,
        SyncStatus.AwaitingApproval => K.SyncAwaitingApproval,
        SyncStatus.CleanupPending => K.SyncCleanupPending,
        SyncStatus.Incompatible => K.SyncIncompatible,
        SyncStatus.PasswordRejected => K.SyncPasswordRejected,
        SyncStatus.Unsupported => K.SyncUnavailable,
        SyncStatus.NoChanges => K.SyncComplete,
        _ => K.SyncFailed
    };
}

public sealed class SyncConflictRow : INotifyPropertyChanged
{
    private readonly Action _changed;
    public event PropertyChangedEventHandler? PropertyChanged;
    public SyncKey Key { get; }
    public string GroupName => Key.ToString();
    public ImportReviewViewModel.ComparisonSide Desktop { get; }
    public ImportReviewViewModel.ComparisonSide Android { get; }
    public string DesktopChoice { get; }
    public string AndroidChoice { get; }
    public string? SecretWarning { get; }
    public bool HasAccountDeletion { get; }
    public SyncSide? Choice { get; private set; }
    public bool UseDesktop { get => Choice == SyncSide.Desktop; set { if (value) Select(SyncSide.Desktop); } }
    public bool UseAndroid { get => Choice == SyncSide.Android; set { if (value) Select(SyncSide.Android); } }

    public SyncConflictRow(SyncConflict conflict, Func<string, string> text, Action changed)
    {
        _changed = changed;
        Key = conflict.Key;
        if (Key.IsGroup)
        {
            Desktop = CompareGroup(conflict.DesktopGroup, conflict.AndroidGroup, false, text);
            Android = CompareGroup(conflict.AndroidGroup, conflict.DesktopGroup, true, text);
            DesktopChoice = text(conflict.DesktopGroup is null ? K.SyncDeleteDesktop : K.SyncUseDesktop);
            AndroidChoice = text(conflict.AndroidGroup is null ? K.SyncDeleteAndroid : K.SyncUseAndroid);
            return;
        }
        Desktop = Compare(conflict.Desktop, conflict.Android, false, text);
        Android = Compare(conflict.Android, conflict.Desktop, true, text);
        HasAccountDeletion = conflict.Desktop is null || conflict.Android is null;
        DesktopChoice = text(conflict.Desktop is null ? K.SyncDeleteDesktop : K.SyncUseDesktop);
        AndroidChoice = text(conflict.Android is null ? K.SyncDeleteAndroid : K.SyncUseAndroid);
        if (conflict.Desktop is not null && conflict.Android is not null && conflict.Desktop.Secret != conflict.Android.Secret)
            SecretWarning = text(K.SyncSecretDiffers);
    }

    private void Select(SyncSide choice)
    {
        if (Choice == choice) return;
        Choice = choice;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        _changed();
    }

    private static ImportReviewViewModel.ComparisonSide CompareGroup(
        AccountGroup? group, AccountGroup? other, bool incoming, Func<string, string> text)
    {
        var title = text(incoming ? K.SyncAndroid : K.SyncDesktop);
        if (group is null) return new(title, text(K.SyncGroupDeleted), incoming, []);
        return new(title, text(K.SyncGroup), incoming,
        [
            new(text(K.SyncGroup), ImportReviewViewModel.Safe(group.Name), group.Name != other?.Name, incoming),
            new(text(K.SyncGroupColor), group.Color, group.Color != other?.Color, incoming)
        ]);
    }

    private static ImportReviewViewModel.ComparisonSide Compare(
        Account? account, Account? other, bool incoming, Func<string, string> text)
    {
        var title = text(incoming ? K.SyncAndroid : K.SyncDesktop);
        if (account is null) return new(title, text(K.SyncDeleted), incoming, []);
        var identity = ImportReviewViewModel.Safe(account.Issuer + " " + account.AccountName);
        var groups = string.Join(", ", account.Groups.Select(group => ImportReviewViewModel.Safe(group.Name)));
        return new(title, identity, incoming,
        [
            new(text(ReviewStringKeys.CompareAlgorithm), account.Algorithm, account.Algorithm != other?.Algorithm, incoming),
            new(text(ReviewStringKeys.CompareDigits), account.Digits.ToString(CultureInfo.CurrentCulture), account.Digits != other?.Digits, incoming),
            new(text(ReviewStringKeys.ComparePeriod), string.Format(CultureInfo.CurrentCulture, text(ReviewStringKeys.PeriodValue), account.PeriodSeconds),
                account.PeriodSeconds != other?.PeriodSeconds, incoming),
            new(text(K.SyncFavorite), text(account.IsFavorite ? K.SyncYes : K.SyncNo), account.IsFavorite != other?.IsFavorite, incoming),
            new(text(K.SyncGroup), groups.Length == 0 ? text(K.SyncNone) : groups,
                other is null || !account.Groups.SequenceEqual(other.Groups), incoming)
        ]);
    }
}
