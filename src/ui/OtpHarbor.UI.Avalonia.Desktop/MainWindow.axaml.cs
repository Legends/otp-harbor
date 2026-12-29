using Avalonia.Controls;
using Avalonia;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TOTP.Avalonia.Desktop.Controls;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Platform;

namespace TOTP.Avalonia.Desktop;

public partial class MainWindow : Window
{
    private const double DefaultPageHeight = 540;
    private const double DefaultMinimumWidth = 360;
    private const double StandardMinimumHeight = 200;
    private static readonly TimeSpan HeightAnimationDuration = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan StartupCrossfadeDuration = TimeSpan.FromMilliseconds(320);
    private bool _initialized;
    private bool _fitScheduled;
    private bool _editorFitScheduled;
    private bool _groupEditorOpenScheduled;
    private bool _realizedAccountReportPending;
    private bool _shellPresentationPending;
    private bool _hasPresentedAccountPage;
    private bool _hasUserSelectedHeight;
    private int _startupTransitionRevision;
    private MainWindowViewModel? _observedViewModel;
    private AccountListViewModel? _observedAccountList;
    private ContextPreservingAccountListBox? _realizedAccountList;
    private CancellationTokenSource? _heightAnimationLifetime;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private IDisposable? _settingsWindowRegistration;
    private IDisposable? _onboardingWindowRegistration;
    private IDisposable? _mainWindowActivityRegistration;
    private IDisposable? _settingsActivityRegistration;
    private IDisposable? _onboardingActivityRegistration;
    private bool _allowSettingsWindowClose;
    private bool _allowOnboardingWindowClose;
    private Screen? _sizeLimitScreen;
    private PixelRect _sizeLimitWorkingArea;
    private bool _sizeLimitAuthorizing;
    private bool _startupPositionApplied;
    private double _sizeLimitScaling;

    public AvaloniaClipboardAccessor? ClipboardAccessor { get; init; }
    public AvaloniaWindowCoordinator? WindowCoordinator { get; init; }
    public AvaloniaActivityMonitor? ActivityMonitor { get; init; }

    public MainWindow()
    {
        InitializeComponent();
        DesktopWindowFrame.Attach(this, MainWindowFrame, MainWindowSurface);
        Activated += MainWindowActivated;
        Deactivated += MainWindowDeactivated;
        PositionChanged += MainWindowPositionChanged;
        ScalingChanged += MainWindowScalingChanged;
        Resized += MainWindowResized;
    }

    private void SelectIssuerSort(object? sender, RoutedEventArgs e) =>
        SelectAccountSort(static viewModel => viewModel.SelectIssuerSortAsync());

    private void SelectIssuerDescendingSort(object? sender, RoutedEventArgs e) =>
        SelectAccountSort(static viewModel => viewModel.SelectIssuerDescendingSortAsync());

    private void SelectAccountNameSort(object? sender, RoutedEventArgs e) =>
        SelectAccountSort(static viewModel => viewModel.SelectAccountNameSortAsync());

    private void SelectAccountNameDescendingSort(object? sender, RoutedEventArgs e) =>
        SelectAccountSort(static viewModel => viewModel.SelectAccountNameDescendingSortAsync());

    private void SelectAccountSort(Func<AccountListViewModel, Task> select)
    {
        if (DataContext is MainWindowViewModel viewModel)
            _ = select(viewModel.AccountList);
        SetAccountSortMenuVisible(false);
    }

    private void ToggleAccountSortMenu(object? sender, RoutedEventArgs e) =>
        SetAccountSortMenuVisible(!AccountSortMenu.IsVisible);

    private void CloseAccountSortMenu(object? sender, RoutedEventArgs e) =>
        SetAccountSortMenuVisible(false);

    private void SetAccountSortMenuVisible(bool visible)
    {
        AccountSortMenu.IsVisible = visible;
        AccountSortMenuDismissLayer.IsVisible = visible;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        WindowCoordinator?.RegisterMainWindow(this);
        _mainWindowActivityRegistration = ActivityMonitor?.Attach(this);
        if (Clipboard is not null)
            ClipboardAccessor?.Set(Clipboard);
        Screens.Changed += ScreensChanged;
        ApplyScreenSizeLimits(force: true);
        ApplyStartupPosition();
        if (DataContext is MainWindowViewModel viewModel)
        {
            ObserveViewModel(viewModel);
            Dispatcher.UIThread.Post(
                AttachAccountListRealizationTracking,
                DispatcherPriority.Loaded);
            if (!_initialized)
            {
                _initialized = true;
                // Finish the native Show/activation sequence before opening OS prompts.
                Dispatcher.UIThread.Post(() =>
                {
                    if (IsVisible) viewModel.InitializeCommand.Execute(null);
                }, DispatcherPriority.Background);
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        DetachAccountListRealizationTracking();
        CloseOnboardingWindow();
        ObserveViewModel(null);
        _mainWindowActivityRegistration?.Dispose();
        _mainWindowActivityRegistration = null;
        _heightAnimationLifetime?.Cancel();
        Screens.Changed -= ScreensChanged;
        CloseSettingsWindow();
        WindowCoordinator?.UnregisterMainWindow(this);
        base.OnClosed(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.PrepareForShutdown();
        base.OnClosing(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty
            && change.NewValue is WindowState.Minimized
            && DataContext is MainWindowViewModel viewModel)
        {
            _ = viewModel.HandleWindowMinimizedAsync();
        }
    }

    private void MainWindowActivated(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.HandleWindowActivated();
    }

    private void MainWindowDeactivated(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.HandleWindowDeactivated();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && AccountSortMenu.IsVisible)
        {
            SetAccountSortMenuVisible(false);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel settingsViewModel
            && settingsViewModel.IsSettingsVisible
            && e.Key == Key.Escape)
        {
            settingsViewModel.CloseSettingsCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (e.Key == Key.Escape
            && DataContext is MainWindowViewModel accountViewModel
            && accountViewModel.IsAccountListVisible
            && accountViewModel.AccountList.IsGroupEditorVisible)
        {
            accountViewModel.AccountList.CancelGroupEditCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (e.Key == Key.Escape
            && DataContext is MainWindowViewModel accountViewModel2
            && accountViewModel2.IsAccountListVisible
            && accountViewModel2.AccountList.IsEditorVisible)
        {
            accountViewModel2.AccountList.CancelEditCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (e.Key == Key.Escape
            && DataContext is MainWindowViewModel groupFilterViewModel
            && ShouldClearGroupFilterOnEscape(
                e.Key,
                groupFilterViewModel.IsAccountListVisible,
                groupFilterViewModel.AccountList.HasSelectedAccountNavigationCard))
        {
            groupFilterViewModel.AccountList.ClearGroupFilterCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel lockViewModel
            && ShouldHandleLockShortcut(
                e.Key,
                e.KeyModifiers,
                lockViewModel.LockCommand.CanExecute(null)))
        {
            lockViewModel.LockCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel addViewModel
            && ShouldHandleAccountCommandShortcut(
                e.Key,
                Key.A,
                e.KeyModifiers,
                addViewModel.BeginAddAccountCommand.CanExecute(null),
                IsTextEditingSource(e.Source)))
        {
            addViewModel.BeginAddAccountCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel editViewModel
            && ShouldHandleAccountCommandShortcut(
                e.Key,
                Key.E,
                e.KeyModifiers,
                editViewModel.BeginEditAccountCommand.CanExecute(null),
                IsTextEditingSource(e.Source)))
        {
            editViewModel.BeginEditAccountCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel deleteViewModel
            && ShouldHandleAccountDeleteKey(
                e.Key,
                e.KeyModifiers,
                deleteViewModel.DeleteAccountCommand.CanExecute(null),
                IsTextEditingSource(e.Source)))
        {
            deleteViewModel.DeleteAccountCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel copyViewModel
            && ShouldHandleAccountCopyKey(
                e.Key,
                e.KeyModifiers,
                copyViewModel.IsShellVisible
                    && copyViewModel.IsAccountListVisible
                    && !copyViewModel.IsSettingsVisible
                    && !copyViewModel.AccountList.IsEditorVisible
                    && copyViewModel.AccountList.CopyCommand.CanExecute(null),
                HasSelectedText(e.Source)))
        {
            copyViewModel.AccountList.CopyCommand.Execute(null);
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel navigationViewModel
            && ShouldMoveFocusFromSearch(
                e.Key,
                e.KeyModifiers,
                navigationViewModel.IsShellVisible
                    && navigationViewModel.IsAccountListVisible
                    && navigationViewModel.IsSearchVisible
                    && !navigationViewModel.IsSettingsVisible
                    && navigationViewModel.AccountList.Accounts.Count > 0,
                FindTextBox(e.Source)?.Name == "AccountSearchBox"))
        {
            FocusAccountsList();
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        var sourceAccountList = FindAccountList(e.Source);
        if (DataContext is MainWindowViewModel reverseNavigationViewModel
            && ShouldMoveFocusToSearch(
                e.Key,
                e.KeyModifiers,
                reverseNavigationViewModel.IsShellVisible
                    && reverseNavigationViewModel.IsAccountListVisible
                    && reverseNavigationViewModel.IsSearchVisible
                    && !reverseNavigationViewModel.IsSettingsVisible,
                sourceAccountList is not null,
                sourceAccountList?.SelectedIndex <= 0))
        {
            FocusAccountSearch();
            e.Handled = true;
            base.OnKeyDown(e);
            return;
        }

        if (DataContext is MainWindowViewModel viewModel
            && ShouldFocusAccountSearch(
                e.Key,
                e.KeyModifiers,
                viewModel.IsShellVisible
                    && !viewModel.IsSettingsVisible
                    && viewModel.ToggleSearchCommand.CanExecute(null)))
        {
            if (!viewModel.IsSearchVisible)
                viewModel.ToggleSearchCommand.Execute(null);
            FocusAccountSearch();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape
            && DataContext is MainWindowViewModel searchViewModel
            && searchViewModel.IsSearchVisible)
        {
            searchViewModel.ClearSearchCommand.Execute(null);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private static bool ShouldHandleAccountDeleteKey(
        Key key,
        KeyModifiers modifiers,
        bool canDeleteSelectedAccount,
        bool isTextEditingSource) =>
        (key == Key.Delete && modifiers == KeyModifiers.None
            || key == Key.D && modifiers == KeyModifiers.Control)
        && canDeleteSelectedAccount
        && !isTextEditingSource;

    private static bool ShouldClearGroupFilterOnEscape(
        Key key,
        bool isAccountListVisible,
        bool hasSelectedAccountNavigationCard) =>
        key == Key.Escape
        && isAccountListVisible
        && hasSelectedAccountNavigationCard;

    private static bool ShouldHandleAccountCommandShortcut(
        Key key,
        Key expectedKey,
        KeyModifiers modifiers,
        bool canExecute,
        bool isTextEditingSource) =>
        key == expectedKey
        && modifiers == KeyModifiers.Control
        && canExecute
        && !isTextEditingSource;

    private static bool ShouldHandleLockShortcut(
        Key key,
        KeyModifiers modifiers,
        bool canLock) =>
        key == Key.L
        && modifiers == KeyModifiers.Control
        && canLock;

    private static bool ShouldHandleAccountCopyKey(
        Key key,
        KeyModifiers modifiers,
        bool canCopySelectedAccount,
        bool preserveTextCopy) =>
        key == Key.C
        && modifiers == KeyModifiers.Control
        && canCopySelectedAccount
        && !preserveTextCopy;

    private static bool ShouldMoveFocusFromSearch(
        Key key,
        KeyModifiers modifiers,
        bool canNavigateAccounts,
        bool isAccountSearchSource) =>
        key == Key.Down
        && modifiers == KeyModifiers.None
        && canNavigateAccounts
        && isAccountSearchSource;

    private static bool ShouldMoveFocusToSearch(
        Key key,
        KeyModifiers modifiers,
        bool canNavigateSearch,
        bool isAccountListSource,
        bool isAtFirstResult) =>
        key == Key.Up
        && modifiers == KeyModifiers.None
        && canNavigateSearch
        && isAccountListSource
        && isAtFirstResult;

    private static bool ShouldFocusAccountSearch(
        Key key,
        KeyModifiers modifiers,
        bool canFocusSearch) =>
        key == Key.F
        && modifiers == KeyModifiers.Control
        && canFocusSearch;

    private static bool IsTextEditingSource(object? source) => FindTextBox(source) is not null;

    private static bool HasSelectedText(object? source)
    {
        var textBox = FindTextBox(source);
        return textBox is not null && textBox.SelectionStart != textBox.SelectionEnd;
    }

    private static TextBox? FindTextBox(object? source) =>
        source as TextBox
        ?? (source as Visual)?.GetVisualAncestors().OfType<TextBox>().FirstOrDefault();

    private static ContextPreservingAccountListBox? FindAccountList(object? source) =>
        source as ContextPreservingAccountListBox
        ?? (source as Visual)?.GetVisualAncestors()
            .OfType<ContextPreservingAccountListBox>()
            .FirstOrDefault();

    private void FocusAccountSearch(object? sender, RoutedEventArgs e) =>
        FocusAccountSearch();

    private void RefocusAccountSearchAfterClear(object? sender, RoutedEventArgs e) =>
        PostInputFocus(AccountSearchBox);

    private void RefocusAccountPeriodAfterClear(object? sender, RoutedEventArgs e)
    {
        if ((sender as Visual)?.GetVisualAncestors().OfType<NumericUpDown>().FirstOrDefault()
            is { } periodInput)
        {
            PostInputFocus(periodInput);
        }
    }

    private static void PostInputFocus(Control input)
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                var textBox = input as TextBox
                    ?? input.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
                (textBox as InputElement ?? input).Focus();
            },
            DispatcherPriority.Input);
    }

    private void FocusAccountSearch()
    {
        if (DataContext is not MainWindowViewModel viewModel
            || !viewModel.IsShellVisible
            || viewModel.IsSettingsVisible)
            return;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (!viewModel.IsSearchVisible) return;
                this.GetVisualDescendants()
                    .OfType<TextBox>()
                    .FirstOrDefault(control => control.Name == "AccountSearchBox")
                    ?.Focus();
            },
            DispatcherPriority.Input);
    }

    private void FocusAccountsList()
    {
        var list = this.GetVisualDescendants()
            .OfType<ContextPreservingAccountListBox>()
            .FirstOrDefault(control => control.Name == "AccountsListBox");
        if (list is null) return;

        var account = list.SelectedItem as AccountListItemViewModel;
        if (account is null
            && DataContext is MainWindowViewModel viewModel
            && viewModel.AccountList.Accounts.FirstOrDefault() is { } firstAccount)
        {
            viewModel.AccountList.SelectForKeyboardNavigation(firstAccount);
            list.SelectedItem = firstAccount;
            account = firstAccount;
        }

        if (account is not null)
            list.FocusAccount(account);
    }

    private void ObserveViewModel(MainWindowViewModel? viewModel)
    {
        if (ReferenceEquals(_observedViewModel, viewModel)) return;
        DetachAccountListRealizationTracking();
        if (_observedViewModel is not null)
            _observedViewModel.PropertyChanged -= MainViewModelPropertyChanged;
        if (_observedAccountList is not null)
        {
            _observedAccountList.PropertyChanged -= AccountListPropertyChanged;
            _observedAccountList.AccountRevealRequested -= AccountRevealRequested;
        }

        _observedViewModel = viewModel;
        _observedAccountList = viewModel?.AccountList;

        if (_observedViewModel is not null)
            _observedViewModel.PropertyChanged += MainViewModelPropertyChanged;
        if (_observedAccountList is not null)
        {
            _observedAccountList.PropertyChanged += AccountListPropertyChanged;
            _observedAccountList.AccountRevealRequested += AccountRevealRequested;
        }

        if (_observedViewModel is not null)
        {
            Dispatcher.UIThread.Post(
                AttachAccountListRealizationTracking,
                DispatcherPriority.Loaded);
        }
    }

    private void AttachAccountListRealizationTracking()
    {
        var accountList = this.GetVisualDescendants()
            .OfType<ContextPreservingAccountListBox>()
            .FirstOrDefault(control => control.Name == "AccountsListBox");
        if (ReferenceEquals(_realizedAccountList, accountList))
        {
            ScheduleRealizedAccountReport();
            return;
        }

        DetachAccountListRealizationTracking();
        _realizedAccountList = accountList;
        if (_realizedAccountList is null) return;

        _realizedAccountList.ContainerPrepared += AccountContainerPrepared;
        _realizedAccountList.ContainerClearing += AccountContainerClearing;
        ScheduleRealizedAccountReport();
    }

    private void DetachAccountListRealizationTracking()
    {
        if (_realizedAccountList is not null)
        {
            _realizedAccountList.ContainerPrepared -= AccountContainerPrepared;
            _realizedAccountList.ContainerClearing -= AccountContainerClearing;
            _realizedAccountList = null;
        }

        _observedAccountList?.SetRealizedAccounts([]);
    }

    private void AccountContainerPrepared(object? sender, ContainerPreparedEventArgs e) =>
        ScheduleRealizedAccountReport();

    private void AccountContainerClearing(object? sender, ContainerClearingEventArgs e) =>
        ScheduleRealizedAccountReport();

    private void ScheduleRealizedAccountReport()
    {
        if (_realizedAccountReportPending) return;
        _realizedAccountReportPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _realizedAccountReportPending = false;
            ReportRealizedAccounts();
        }, DispatcherPriority.Background);
    }

    private void ReportRealizedAccounts()
    {
        if (_observedAccountList is null
            || _observedViewModel?.IsAccountListVisible != true
            || _realizedAccountList is null)
        {
            _observedAccountList?.SetRealizedAccounts([]);
            return;
        }

        var accounts = _realizedAccountList.GetRealizedContainers()
            .Select(container => container.DataContext)
            .OfType<AccountListItemViewModel>()
            .DistinctBy(account => account.Id)
            .ToArray();
        _observedAccountList.SetRealizedAccounts(accounts);
    }

    private void AccountRevealRequested(AccountListItemViewModel account)
    {
        Dispatcher.UIThread.Post(
            () => this.GetVisualDescendants()
                .OfType<ContextPreservingAccountListBox>()
                .FirstOrDefault(control => control.Name == "AccountsListBox")
                ?.RevealAccount(account),
            DispatcherPriority.Loaded);
    }

    private void MainViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsBusy))
        {
            SyncStartupLoadingState();
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsShellVisible))
        {
            SyncShellPresentation();
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsOnboardingVisible))
        {
            SyncOnboardingWindow();
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsSettingsVisible))
        {
            if (_observedViewModel?.IsSettingsVisible == true)
                _heightAnimationLifetime?.Cancel();
            SyncSettingsWindow();
            if (_observedViewModel is { IsSettingsVisible: false, IsAccountListVisible: true })
            {
                Dispatcher.UIThread.Post(
                    ScheduleAccountPageFit,
                    DispatcherPriority.Background);
            }
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsPasswordUnlockVisible)
            && _observedViewModel?.IsPasswordUnlockVisible == true)
        {
            ScheduleSecretInputFocus("PasswordUnlockInput");
            return;
        }

        if (e.PropertyName == nameof(MainWindowViewModel.IsPasswordSetupVisible)
            && _observedViewModel?.IsPasswordSetupVisible == true)
        {
            ScheduleSecretInputFocus("PasswordSetupInput");
            return;
        }

        if (e.PropertyName != nameof(MainWindowViewModel.IsAccountListVisible)) return;
        if (_observedViewModel?.IsShellVisible != true) return;
        if (_observedViewModel.IsAccountListVisible)
        {
            ScheduleAccountPageFit();
            Dispatcher.UIThread.Post(
                AttachAccountListRealizationTracking,
                DispatcherPriority.Loaded);
        }
        else
        {
            _observedAccountList?.SetRealizedAccounts([]);
            MinHeight = Math.Min(StandardMinimumHeight, AutomaticHeightLimit);
            StartHeightAnimation(Math.Min(MaxHeight, DefaultPageHeight));
        }
    }

    private void SyncStartupLoadingState()
    {
        var revision = ++_startupTransitionRevision;
        if (_observedViewModel?.IsBusy == true)
        {
            StartupLoadingOverlay.IsVisible = true;
            StartupLoadingOverlay.IsHitTestVisible = true;
            StartupLoadingOverlay.Opacity = 1;
            DesktopStartupContent.Opacity = 0;
            return;
        }

        DesktopStartupContent.Opacity = 1;
        StartupLoadingOverlay.IsHitTestVisible = false;
        StartupLoadingOverlay.Opacity = 0;
        DispatcherTimer.RunOnce(
            () =>
            {
                if (revision == _startupTransitionRevision
                    && _observedViewModel?.IsBusy != true)
                {
                    StartupLoadingOverlay.IsVisible = false;
                }
            },
            StartupCrossfadeDuration);
    }

    private void SyncShellPresentation()
    {
        ApplyScreenSizeLimits(force: true);
        if (_observedViewModel?.IsShellVisible == true)
        {
            _shellPresentationPending = true;
            if (_observedViewModel.IsAccountListVisible)
                ScheduleAccountPageFit();
            else
                StartHeightAnimation(Math.Min(MaxHeight, DefaultPageHeight));
            return;
        }

        _shellPresentationPending = false;
        SetHeightImmediately(Math.Min(MaxHeight, DefaultPageHeight));
    }

    private void ScheduleSecretInputFocus(string controlName)
    {
        Dispatcher.UIThread.Post(
            () => this.GetVisualDescendants()
                .OfType<TOTP.Avalonia.Shared.Controls.RevealableSecretInput>()
                .FirstOrDefault(control => control.Name == controlName)
                ?.FocusInput(),
            DispatcherPriority.Loaded);
    }

    private void SyncOnboardingWindow()
    {
        if (_observedViewModel?.IsOnboardingVisible == true)
        {
            if (_onboardingWindow is { IsVisible: true })
            {
                _onboardingWindow.Activate();
                return;
            }

            _onboardingWindow = new OnboardingWindow { DataContext = _observedViewModel };
            _onboardingWindow.FitToOwnerScreen(this);
            _onboardingWindow.Closing += OnboardingWindowClosing;
            _onboardingWindowRegistration = WindowCoordinator?.RegisterOwnedDialog(_onboardingWindow);
            _onboardingActivityRegistration = ActivityMonitor?.Attach(_onboardingWindow);
            _ = _onboardingWindow.ShowDialog(this);
            return;
        }

        CloseOnboardingWindow();
        if (IsVisible)
            Activate();
    }

    private void OnboardingWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowOnboardingWindowClose) return;
        e.Cancel = true;
        Dispatcher.UIThread.Post(
            () => _observedViewModel?.FinishOnboardingCommand.Execute(null),
            DispatcherPriority.Input);
    }

    private void CloseOnboardingWindow()
    {
        _onboardingWindowRegistration?.Dispose();
        _onboardingWindowRegistration = null;
        _onboardingActivityRegistration?.Dispose();
        _onboardingActivityRegistration = null;
        if (_onboardingWindow is null) return;

        _allowOnboardingWindowClose = true;
        _onboardingWindow.Closing -= OnboardingWindowClosing;
        _onboardingWindow.Close();
        _onboardingWindow = null;
        _allowOnboardingWindowClose = false;
    }

    private void SyncSettingsWindow()
    {
        if (_observedViewModel?.IsSettingsVisible == true)
        {
            if (_settingsWindow is { IsVisible: true })
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = CreateSettingsWindow(_observedViewModel);
            _settingsWindowRegistration = WindowCoordinator?.RegisterOwnedDialog(_settingsWindow);
            _settingsActivityRegistration = ActivityMonitor?.Attach(_settingsWindow);
            _ = _settingsWindow.ShowDialog(this);
            return;
        }

        CloseSettingsWindow();
        Activate();
    }

    private SettingsWindow CreateSettingsWindow(MainWindowViewModel viewModel)
    {
        var window = new SettingsWindow { DataContext = viewModel };
        window.FitToOwnerScreen(this);
        window.Closing += SettingsWindowClosing;
        return window;
    }

    private void SettingsWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowSettingsWindowClose) return;
        e.Cancel = true;
        Dispatcher.UIThread.Post(
            () => _observedViewModel?.CloseSettingsCommand.Execute(null),
            DispatcherPriority.Input);
    }

    private void CloseSettingsWindow()
    {
        _settingsWindowRegistration?.Dispose();
        _settingsWindowRegistration = null;
        _settingsActivityRegistration?.Dispose();
        _settingsActivityRegistration = null;
        if (_settingsWindow is null) return;

        _allowSettingsWindowClose = true;
        _settingsWindow.Closing -= SettingsWindowClosing;
        _settingsWindow.Close();
        _settingsWindow = null;
        _allowSettingsWindowClose = false;
    }

    private void AccountListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountListViewModel.IsAdvancedOptionsExpanded)
            && _observedAccountList?.IsEditorVisible == true)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_observedAccountList?.IsEditorVisible != true) return;
                UpdateLayout();
                FitAccountEditorHeight();
            }, DispatcherPriority.Loaded);
            return;
        }
        if (e.PropertyName == nameof(AccountListViewModel.IsGroupEditorVisible))
        {
            if (_observedAccountList?.IsGroupEditorVisible == true)
            {
                ApplyScreenSizeLimits();
                MinHeight = Math.Min(StandardMinimumHeight, AutomaticHeightLimit);
                StartHeightAnimation(Math.Clamp(DefaultPageHeight, MinHeight, MaxHeight));
                ScheduleGroupEditorOpen();
            }
            else
            {
                ScheduleAccountPageFit();
            }

            return;
        }

        if (e.PropertyName == nameof(AccountListViewModel.IsEditorVisible))
        {
            if (_observedAccountList?.IsEditorVisible == true)
            {
                ScheduleAccountEditorOpen();
            }
            else
            {
                SetAccountEditorPresented(false);
                ScheduleAccountPageFit();
            }

            return;
        }

        if (e.PropertyName is nameof(AccountListViewModel.Accounts)
            or nameof(AccountListViewModel.Groups)
            or nameof(AccountListViewModel.HasGroups)
            or nameof(AccountListViewModel.HasNoAccounts)
            or nameof(AccountListViewModel.HasNoSearchResults)
            or nameof(AccountListViewModel.HasCodeMessage))
        {
            ScheduleAccountPageFit();
            if (e.PropertyName == nameof(AccountListViewModel.Accounts))
                ScheduleRealizedAccountReport();
        }
    }

    private void ScheduleGroupEditorOpen()
    {
        if (_groupEditorOpenScheduled) return;
        _groupEditorOpenScheduled = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _groupEditorOpenScheduled = false;
                OpenGroupEditor();
            },
            DispatcherPriority.Loaded);
    }

    private void OpenGroupEditor()
    {
        if (_observedViewModel is not { IsAccountListVisible: true }
            || _observedAccountList?.IsGroupEditorVisible != true)
        {
            return;
        }

        UpdateLayout();
        var descendants = this.GetVisualDescendants().ToArray();
        descendants
            .OfType<TextBox>()
            .FirstOrDefault(control => control.Name == "GroupNameBox")
            ?.Focus();

        var scrollViewer = descendants
            .OfType<ScrollViewer>()
            .FirstOrDefault(control => control.Name == "GroupEditorScrollViewer");
        if (scrollViewer is not null) ResetScrollPosition(scrollViewer);
    }

    private void ScheduleAccountEditorOpen()
    {
        if (_editorFitScheduled) return;
        _editorFitScheduled = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _editorFitScheduled = false;
                OpenAccountEditor();
            },
            DispatcherPriority.Loaded);
    }

    private void OpenAccountEditor()
    {
        if (_observedViewModel is not { IsAccountListVisible: true }
            || _observedAccountList?.IsEditorVisible != true)
        {
            return;
        }

        PrepareAccountEditorForLayout();
        ResetAccountEditorScrollPosition();
        FitAccountEditorHeight();
        SetAccountEditorPresented(true);
    }

    private void ResetAccountEditorScrollPosition()
    {
        var scrollViewer = this.GetVisualDescendants()
            .OfType<ScrollViewer>()
            .FirstOrDefault(control => control.Name == "AccountEditorScrollViewer");
        if (scrollViewer is not null) ResetScrollPosition(scrollViewer);
    }

    private static void ResetScrollPosition(ScrollViewer scrollViewer) =>
        scrollViewer.Offset = default;

    private void FitAccountEditorHeight()
    {
        var flyout = FindAccountEditorFlyout();
        var editorContent = this.GetVisualDescendants()
            .OfType<StackPanel>()
            .FirstOrDefault(control => control.Name == "AccountEditorContent");
        var editorHeader = this.GetVisualDescendants()
            .OfType<Grid>()
            .FirstOrDefault(control => control.Name == "AccountEditorHeader");
        if (flyout is null || editorContent is null) return;

        ApplyScreenSizeLimits();
        MinHeight = Math.Min(StandardMinimumHeight, AutomaticHeightLimit);
        var availableWidth = Math.Max(
            0,
            flyout.Bounds.Width - flyout.Padding.Left - flyout.Padding.Right);
        editorContent.Measure(new Size(availableWidth, double.PositiveInfinity));
        editorHeader?.Measure(new Size(availableWidth, double.PositiveInfinity));
        var windowChromeHeight = Math.Max(0, Bounds.Height - flyout.Bounds.Height);
        var targetHeight = CalculateAccountEditorWindowHeight(
            windowChromeHeight,
            editorContent.DesiredSize.Height + (editorHeader?.DesiredSize.Height ?? 0),
            flyout.Padding.Top + flyout.Padding.Bottom,
            MinHeight,
            MaxHeight);
        StartHeightAnimation(targetHeight);
    }

    private static double CalculateAccountEditorWindowHeight(
        double windowChromeHeight,
        double editorContentHeight,
        double editorVerticalPadding,
        double minimumHeight,
        double maximumHeight) =>
        Math.Clamp(
            windowChromeHeight + editorContentHeight + editorVerticalPadding + 2,
            minimumHeight,
            maximumHeight);

    private void SetAccountEditorPresented(bool isPresented)
    {
        var flyout = FindAccountEditorFlyout();
        if (flyout is null) return;

        var transform = flyout.RenderTransform as TranslateTransform;
        if (!isPresented)
        {
            flyout.IsVisible = false;
            flyout.IsEnabled = false;
            flyout.IsHitTestVisible = false;
            flyout.Classes.Remove("open");
            if (transform is not null) transform.X = GetFlyoutWidth(flyout);
            return;
        }

        flyout.IsEnabled = true;
        flyout.IsHitTestVisible = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_observedAccountList?.IsEditorVisible != true
                    || !flyout.IsVisible)
                {
                    return;
                }

                flyout.Classes.Add("open");
                Dispatcher.UIThread.Post(
                    () => flyout.GetVisualDescendants()
                        .OfType<TextBox>()
                        .FirstOrDefault(control => control.Name == "AccountIssuerBox")
                        ?.Focus(),
                    DispatcherPriority.Input);
            },
            DispatcherPriority.Render);
    }

    private void PrepareAccountEditorForLayout()
    {
        var flyout = FindAccountEditorFlyout();
        if (flyout is null) return;

        flyout.Classes.Remove("open");
        if (flyout.RenderTransform is TranslateTransform transform)
            transform.X = GetFlyoutWidth(flyout);
        flyout.IsEnabled = false;
        flyout.IsHitTestVisible = false;
        flyout.IsVisible = true;
        UpdateLayout();
    }

    private Border? FindAccountEditorFlyout() =>
        this.GetVisualDescendants()
            .OfType<Border>()
            .FirstOrDefault(control => control.Name == "AccountEditorFlyout");

    private double GetFlyoutWidth(Border flyout) =>
        flyout.Bounds.Width > 0 ? flyout.Bounds.Width : Math.Max(0, Bounds.Width);

    private void ScheduleAccountPageFit()
    {
        if (_fitScheduled
            || _observedViewModel is not
            {
                IsShellVisible: true,
                IsAccountListVisible: true,
                IsSettingsVisible: false
            })
        {
            return;
        }
        _fitScheduled = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _fitScheduled = false;
                AttachAccountListRealizationTracking();
                FitAccountPageHeight();
                ScheduleRealizedAccountReport();
            },
            DispatcherPriority.Loaded);
    }

    private void FitAccountPageHeight()
    {
        if (_observedViewModel?.IsSettingsVisible == true
            || _observedViewModel?.IsShellVisible != true
            || !ShouldFitAccountPage(
                _observedViewModel is { IsAccountListVisible: true },
                _observedAccountList?.IsEditorVisible == true
                || _observedAccountList?.IsGroupEditorVisible == true))
        {
            return;
        }

        ApplyScreenSizeLimits();
        MinHeight = Math.Min(StandardMinimumHeight, AutomaticHeightLimit);
        UpdateLayout();

        var descendants = this.GetVisualDescendants().ToArray();
        var accountScroller = descendants
            .OfType<ScrollViewer>()
            .FirstOrDefault(control => control.Name == "AccountPageScrollViewer");
        var accountList = descendants
            .OfType<ContextPreservingAccountListBox>()
            .FirstOrDefault(control => control.Name == "AccountsListBox");
        var accountListRegion = descendants
            .OfType<Grid>()
            .FirstOrDefault(control => control.Name == "AccountListRegion");
        var accountContent = descendants
            .OfType<StackPanel>()
            .FirstOrDefault(control => control.Name == "AccountPageContent");
        if (accountScroller is null
            || accountList is null
            || accountListRegion is null
            || accountContent is null)
        {
            return;
        }

        var listScroller = accountList.GetVisualDescendants()
            .OfType<ScrollViewer>()
            .FirstOrDefault();
        var listOffset = listScroller?.Offset ?? default;
        var accountCount = _observedAccountList?.Accounts.Count ?? 0;
        var realizedRowHeight = accountList.GetVisualDescendants()
            .OfType<ListBoxItem>()
            .Select(item => item.Bounds.Height)
            .FirstOrDefault(height => height > 0);
        var rowHeight = realizedRowHeight > 0 ? realizedRowHeight : 42;
        var naturalListHeight = CalculateAccountListHeight(
            accountCount,
            rowHeight,
            double.PositiveInfinity);
        accountList.MaxHeight = naturalListHeight;
        accountList.InvalidateMeasure();
        accountListRegion.InvalidateMeasure();
        accountContent.InvalidateMeasure();
        UpdateLayout();
        var availableWidth = Math.Max(0, accountScroller.Bounds.Width);
        accountContent.Measure(new Size(availableWidth, double.PositiveInfinity));

        var windowChromeHeight = Math.Max(0, Bounds.Height - accountScroller.Bounds.Height);
        var fixedPageHeight = CalculateFixedAccountPageHeight(
            accountContent.DesiredSize.Height,
            accountListRegion.DesiredSize.Height);
        var heightLimit = CanFitContentHeight ? AutomaticHeightLimit : ClientSize.Height;
        var availableListHeight = Math.Max(
            0,
            heightLimit - windowChromeHeight - fixedPageHeight - 2);
        accountList.MaxHeight = CalculateAccountListHeight(
            accountCount,
            rowHeight,
            availableListHeight);
        accountContent.Measure(new Size(availableWidth, double.PositiveInfinity));

        var targetHeight = Math.Clamp(
            windowChromeHeight + accountContent.DesiredSize.Height + 2,
            MinHeight,
            AutomaticHeightLimit);
        if (!_hasPresentedAccountPage)
        {
            _hasPresentedAccountPage = true;
            _shellPresentationPending = false;
            if (CanFitContentHeight)
            {
                CenterInWorkingArea(targetHeight);
                SetHeightImmediately(targetHeight);
            }
        }
        else if (_shellPresentationPending)
        {
            _shellPresentationPending = false;
            StartHeightAnimation(targetHeight);
        }
        else
        {
            SetHeightImmediately(targetHeight);
        }
        UpdateLayout();
        if (listScroller is not null)
            RestoreAccountListScrollOffset(listScroller, listOffset);
    }

    private static void RestoreAccountListScrollOffset(
        ScrollViewer scrollViewer,
        Vector requestedOffset)
    {
        var maximumOffset = new Vector(
            Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width),
            Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height));
        scrollViewer.Offset = new Vector(
            Math.Clamp(requestedOffset.X, 0, maximumOffset.X),
            Math.Clamp(requestedOffset.Y, 0, maximumOffset.Y));
    }

    private void ScrollGroupsHorizontally(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer scrollViewer) return;

        var wheelDelta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)
            ? e.Delta.X
            : e.Delta.Y;
        var maximumOffset = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
        if (maximumOffset <= 0) return;

        var requestedOffset = scrollViewer.Offset.X - (wheelDelta * 48);
        scrollViewer.Offset = new Vector(
            Math.Clamp(requestedOffset, 0, maximumOffset),
            scrollViewer.Offset.Y);
        e.Handled = true;
    }

    private static bool ShouldFitAccountPage(
        bool isAccountListVisible,
        bool isEditorVisible) =>
        isAccountListVisible && !isEditorVisible;

    private static double CalculateAccountListHeight(
        int accountCount,
        double rowHeight,
        double availableHeight)
    {
        if (accountCount <= 0) return 0;

        const double borderSafety = 4;
        var naturalHeight = (accountCount * rowHeight) + borderSafety;
        var minimumVisibleHeight = Math.Min(naturalHeight, rowHeight + borderSafety);
        return Math.Min(naturalHeight, Math.Max(minimumVisibleHeight, availableHeight));
    }

    private static double CalculateFixedAccountPageHeight(
        double contentHeight,
        double listRegionHeight) =>
        Math.Max(0, contentHeight - listRegionHeight);

    private bool CanFitContentHeight => !_hasUserSelectedHeight && WindowState == WindowState.Normal;
    private double AutomaticHeightLimit => DesktopWindowSizing.AutomaticHeightLimit(MaxHeight);

    private void MainWindowResized(object? sender, WindowResizedEventArgs e)
    {
        if (e.Reason != WindowResizeReason.User) return;
        if (WindowState == WindowState.Normal)
        {
            _hasUserSelectedHeight = true;
            _heightAnimationLifetime?.Cancel();
        }
        ScheduleAccountPageFit();
    }

    private void MainWindowPositionChanged(object? sender, PixelPointEventArgs e) =>
        ApplyScreenSizeLimits();

    private void MainWindowScalingChanged(object? sender, EventArgs e) =>
        ApplyScreenSizeLimits(force: true);

    private void ScreensChanged(object? sender, EventArgs e) =>
        ApplyScreenSizeLimits(force: true);

    private void ApplyScreenSizeLimits(bool force = false)
    {
        var screen = Screens.ScreenFromWindow(this);
        if (screen is null) return;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        var authorizing = (_observedViewModel ?? DataContext as MainWindowViewModel)?.IsShellVisible == false;
        if (!force
            && ReferenceEquals(screen, _sizeLimitScreen)
            && screen.WorkingArea == _sizeLimitWorkingArea
            && authorizing == _sizeLimitAuthorizing
            && Math.Abs(scale - _sizeLimitScaling) < 0.0001)
        {
            return;
        }

        _sizeLimitScreen = screen;
        _sizeLimitWorkingArea = screen.WorkingArea;
        _sizeLimitAuthorizing = authorizing;
        _sizeLimitScaling = scale;
        var available = DesktopWindowSizing.AvailableSize(screen.WorkingArea, scale);
        var limitsChanged = MaxHeight != available.Height || MaxWidth != available.Width;
        MaxWidth = available.Width;
        MaxHeight = available.Height;
        MinWidth = Math.Min(DefaultMinimumWidth, MaxWidth);
        MinHeight = Math.Min(GetDesiredMinimumHeight(!authorizing), AutomaticHeightLimit);
        Width = Math.Clamp(Width, MinWidth, MaxWidth);
        Height = Math.Clamp(Height, MinHeight, CanFitContentHeight ? AutomaticHeightLimit : MaxHeight);
        if (limitsChanged) ScheduleAccountPageFit();
    }

    private void ApplyStartupPosition()
    {
        if (_startupPositionApplied) return;
        _startupPositionApplied = CenterInWorkingArea(Height);
    }

    private bool CenterInWorkingArea(double targetHeight)
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return false;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        Position = CalculateStartupPosition(screen.WorkingArea,
            new PixelSize((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(targetHeight * scale)));
        return true;
    }

    private static PixelPoint CalculateStartupPosition(PixelRect workingArea, PixelSize windowSize) =>
        new(workingArea.X + Math.Max(0, workingArea.Width - windowSize.Width) / 2,
            workingArea.Y + Math.Max(0, workingArea.Height - windowSize.Height) / 2);

    private void KeepWindowOnScreen(double targetHeight)
    {
        var screen = Screens.ScreenFromWindow(this);
        if (screen is null) return;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        var area = screen.WorkingArea;
        var position = new PixelPoint(Math.Clamp(Position.X, area.X, Math.Max(area.X, area.Right - (int)Math.Ceiling(Width * scale))),
            Math.Clamp(Position.Y, area.Y, Math.Max(area.Y, area.Bottom - (int)Math.Ceiling(targetHeight * scale))));
        if (Position != position) Position = position;
    }

    private static double GetDesiredMinimumHeight(bool? isShellVisible) =>
        isShellVisible == false ? DefaultPageHeight : StandardMinimumHeight;

    private void StartHeightAnimation(double targetHeight)
    {
        if (!CanFitContentHeight) return;
        targetHeight = Math.Clamp(targetHeight, MinHeight, AutomaticHeightLimit);
        if (targetHeight > Height) KeepWindowOnScreen(targetHeight);
        _heightAnimationLifetime?.Cancel();
        var lifetime = new CancellationTokenSource();
        _heightAnimationLifetime = lifetime;
        _ = AnimateHeightAsync(targetHeight, lifetime);
    }

    private void SetHeightImmediately(double targetHeight)
    {
        if (!CanFitContentHeight) return;
        targetHeight = Math.Clamp(targetHeight, MinHeight, AutomaticHeightLimit);
        if (targetHeight > Height) KeepWindowOnScreen(targetHeight);
        _heightAnimationLifetime?.Cancel();
        Height = targetHeight;
    }

    private async Task AnimateHeightAsync(
        double targetHeight,
        CancellationTokenSource lifetime)
    {
        var startHeight = Math.Max(MinHeight, Bounds.Height > 0 ? Bounds.Height : Height);
        if (Math.Abs(startHeight - targetHeight) < 0.5)
        {
            Height = targetHeight;
            CompleteHeightAnimation(lifetime);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            while (stopwatch.Elapsed < HeightAnimationDuration)
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var progress = Math.Clamp(
                    stopwatch.Elapsed.TotalMilliseconds / HeightAnimationDuration.TotalMilliseconds,
                    0,
                    1);
                var eased = 1 - Math.Pow(1 - progress, 3);
                Height = startHeight + ((targetHeight - startHeight) * eased);
                await Task.Delay(16, lifetime.Token);
            }

            Height = targetHeight;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            CompleteHeightAnimation(lifetime);
        }
    }

    private void CompleteHeightAnimation(CancellationTokenSource lifetime)
    {
        if (ReferenceEquals(_heightAnimationLifetime, lifetime))
            _heightAnimationLifetime = null;
        lifetime.Dispose();
    }

}
