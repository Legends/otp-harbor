using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using TOTP.Core.Services.Models;

namespace TOTP.Avalonia.Shared.Import;

public enum ImportReviewCategory { All, Ready, Conflicts, Duplicates, Unsupported, Invalid }

public sealed class ImportReviewViewModel : INotifyPropertyChanged
{
    private readonly Func<string, string> _localize;
    private readonly AccountImportReadSummary? _summary;
    private string _search = string.Empty;
    private CategoryOption _category;
    private ActionOption? _bulkAction;
    private bool _applyToAll;
    private bool _completed;
    private IReadOnlyList<ReviewRow> _visibleRows = [];

    public ImportReviewViewModel(AccountImportPreview preview, AccountImportReadSummary? summary,
        string sourceName, string fileName, Func<string, string> localize, bool allowKeepBoth = true, bool isNewVaultBackup = false)
    {
        _localize = localize;
        _summary = summary;
        IsNewVaultBackup = isNewVaultBackup;
        SourceName = Safe(sourceName);
        FileName = Safe(fileName);
        Actions = Enum.GetValues<AccountImportConflictAction>().Where(action => allowKeepBoth || action != AccountImportConflictAction.KeepBoth)
            .Select(action => new ActionOption(this, action)).ToArray();
        var conflicts = preview.ChangedConflicts.ToDictionary(conflict => conflict.ImportIndex);
        Rows = preview.Entries.Select((entry, index) => new ReviewRow(this, entry,
            entry.ImportIndex < 0 ? index : entry.ImportIndex,
            conflicts.GetValueOrDefault(entry.ImportIndex < 0 ? index : entry.ImportIndex))).ToArray();
        Categories = Enum.GetValues<ImportReviewCategory>().Select(category => new CategoryOption(this, category)).ToArray();
        // Review screens with actual conflicts should start with those requiring a decision.
        // Mixed imports without conflicts still need to show their entries and exclusions.
        var initialCategory = UnresolvedCount > 0 ? ImportReviewCategory.Conflicts
            : IsNewVaultBackup && DuplicateCount > 0 ? ImportReviewCategory.Duplicates : ImportReviewCategory.All;
        _category = Categories.Single(option => option.Category == initialCategory);
        _visibleRows = Rows.Where(row => _category.Category == ImportReviewCategory.All || row.Category == _category.Category)
            .OrderByDescending(row => row.IsConflict).ThenByDescending(row => row.Category == ImportReviewCategory.Duplicates).ToArray();
        MobileItems.Add(this);
        foreach (var row in _visibleRows) MobileItems.Add(row);
        ImportCommand = new ReviewCommand(_ => Complete(true), () => CanImport);
        BackCommand = new ReviewCommand(_ => Complete(false, goBack: true));
        CancelCommand = new ReviewCommand(_ => Cancel());
        FilterCommand = new ReviewCommand(value => { if (value is CategoryOption category) SelectedCategory = category; });
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<AccountImportResolution?>? CloseRequested;
    public IReadOnlyList<ReviewRow> Rows { get; }
    public ObservableCollection<object> MobileItems { get; } = [];
    public IReadOnlyList<CategoryOption> Categories { get; }
    public IReadOnlyList<ActionOption> Actions { get; }
    public ICommand ImportCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand CancelCommand { get; }
    public bool BackRequested { get; private set; }
    public ICommand FilterCommand { get; }
    public string SourceName { get; }
    public string FileName { get; }
    public bool IsNewVaultBackup { get; }
    public string SourceAndFile => Format(ReviewStringKeys.Identity, SourceName, FileName);
    public string StepsText => Text(ReviewStringKeys.Steps);
    public string StepSourceText => Text(ReviewStringKeys.StepSource);
    public string StepExportText => Text(ReviewStringKeys.StepExport);
    public string StepReviewText => Text(ReviewStringKeys.StepReview);
    public string StepImportText => Text(ReviewStringKeys.StepImport);
    public int TotalCount => Math.Max(Rows.Count, _summary?.SupportedCount ?? 0) + UnsupportedCount + InvalidCount;
    public int ReadyCount => Rows.Count(row => row.Category == ImportReviewCategory.Ready);
    public int ConflictCount => Rows.Count(row => row.Category == ImportReviewCategory.Conflicts);
    public int DuplicateCount => Rows.Count(row => row.Category == ImportReviewCategory.Duplicates);
    public int UnsupportedCount => (_summary?.UnsupportedCount ?? 0) + (_summary?.NonOtpCount ?? 0) + (_summary?.TrashedCount ?? 0);
    public int InvalidCount => _summary?.InvalidCount ?? 0;
    public int UnresolvedCount => Rows.Count(row => row.IsConflict && row.SelectedAction is null);
    public bool HasUnresolvedConflicts => UnresolvedCount > 0;
    public int ImportCount => ReadyCount + Rows.Count(row => row.Category == ImportReviewCategory.Conflicts
        && row.SelectedAction?.Action is AccountImportConflictAction.Replace or AccountImportConflictAction.KeepBoth);
    public bool CanImport => !_completed && InvalidCount == 0 && (_summary?.UnsupportedCount ?? 0) == 0 && !HasUnresolvedConflicts && ImportCount > 0;
    public string ImportText
    {
        get
        {
            var count = ImportCount;
            return Format(count == 1 ? ReviewStringKeys.ImportOne : ReviewStringKeys.ImportCount, count);
        }
    }
    public string ReviewStatus
    {
        get
        {
            var remaining = UnresolvedCount;
            if (remaining > 0)
                return remaining == 1
                    ? Format(ReviewStringKeys.UnresolvedOne, ConflictsText)
                    : Format(ReviewStringKeys.Unresolved, remaining, ConflictsText);
            if (IsNewVaultBackup) return Text(ReviewStringKeys.NewVaultBackupDescription);
            return CanImport ? ReadyText : HasExcluded ? ExcludedText : Rows.Count == 0 ? NoResultsText : Text(ReviewStringKeys.DuplicateDescription);
        }
    }
    public bool HasExcluded => UnsupportedCount + InvalidCount > 0;
    public string ExcludedText => ImportReviewFormatter.WithTrashedEntries(_localize,
        InvalidCount + (_summary?.UnsupportedCount ?? 0) + (_summary?.NonOtpCount ?? 0) == 0 ? string.Empty
        : InvalidCount + (_summary?.UnsupportedCount ?? 0) == 0 ? Format(ReviewStringKeys.ExcludedNonOtp, _summary?.NonOtpCount ?? 0)
        : Format(ReviewStringKeys.Excluded, _summary?.NonOtpCount ?? 0, _summary?.UnsupportedCount ?? 0, InvalidCount), _summary);
    public string ApplyToAllText => Format(ReviewStringKeys.ApplyToAll, ConflictCount);
    public string BulkHintText => Text(ReviewStringKeys.BulkHint);
    public bool ShowBulkResolution => !_completed && SelectedCategory.Category == ImportReviewCategory.Conflicts && ConflictCount > 0;
    public bool ShowBulkOptions => ShowBulkResolution && ApplyToAll;
    public string Breadcrumb => Text(ReviewStringKeys.Breadcrumb);
    public string Title => Text(IsNewVaultBackup ? ReviewStringKeys.NewVaultBackupTitle : ReviewStringKeys.Title);
    public string Description => Text(IsNewVaultBackup ? ReviewStringKeys.NewVaultBackupDescription : ReviewStringKeys.Description);
    public string SummaryTitle => Text(ReviewStringKeys.Summary);
    public string TotalText => Text(ReviewStringKeys.Total);
    public string ReadyText => Text(ReviewStringKeys.Ready);
    public string ConflictsText => Text(ReviewStringKeys.Conflicts);
    public string DuplicatesText => Text(ReviewStringKeys.Duplicates);
    public string UnsupportedText => Text(ReviewStringKeys.Unsupported);
    public string InvalidText => Text(ReviewStringKeys.Invalid);
    public string LocalText => Text(MigrationStringKeys.LocalProcessing);
    public string SearchText => Text(ReviewStringKeys.Search);
    public string FilterText => Text(ReviewStringKeys.Filter);
    public string ApplyText => Text(ReviewStringKeys.Apply);
    public string BackText => Text(ReviewStringKeys.Back);
    public string CancelText => Text(ReviewStringKeys.Cancel);
    public string AccountText => Text(ReviewStringKeys.Account);
    public string IssueText => Text(ReviewStringKeys.Issue);
    public string ExistingText => Text(IsNewVaultBackup ? ReviewStringKeys.EarlierExport : ReviewStringKeys.Existing);
    public string IncomingText => Text(ReviewStringKeys.Incoming);
    public string ActionText => Text(ReviewStringKeys.Action);
    public string NoResultsText => Text(ReviewStringKeys.NoResults);
    public bool ShowExcludedDetails => HasExcluded && VisibleRows.Count == 0
        && SelectedCategory.Category is ImportReviewCategory.Unsupported or ImportReviewCategory.Invalid or ImportReviewCategory.All;
    public bool HasNoResults => VisibleRows.Count == 0 && !ShowExcludedDetails;
    public IReadOnlyList<ReviewRow> VisibleRows => _visibleRows;
    private void Filter()
    {
        _visibleRows = Rows.Where(row =>
        (SelectedCategory.Category == ImportReviewCategory.All || row.Category == SelectedCategory.Category)
        && (string.IsNullOrWhiteSpace(Search) || (row.Identity + " " + row.IssueText + " " + SourceName)
            .Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(row => row.IsConflict).ThenByDescending(row => row.Category == ImportReviewCategory.Duplicates).ToArray();
        foreach (var category in Categories) category.Refresh();
        while (MobileItems.Count > 1) MobileItems.RemoveAt(MobileItems.Count - 1);
        foreach (var row in _visibleRows) MobileItems.Add(row);
        Notify();
    }
    public string Search { get => _search; set { _search = value; Filter(); } }
    public CategoryOption SelectedCategory
    {
        get => _category;
        set
        {
            if (value is null || ReferenceEquals(_category, value) || !Categories.Contains(value)) return;
            _category = value;
            Filter();
        }
    }
    public bool ApplyToAll
    {
        get => _applyToAll;
        set
        {
            if (!ShowBulkResolution || _applyToAll == value) return;
            _applyToAll = value;
            if (!value) _bulkAction = null;
            Notify();
        }
    }

    public ActionOption? BulkAction
    {
        get => _bulkAction;
        set
        {
            if (!ShowBulkOptions || value is null || _bulkAction == value || !Actions.Contains(value)) return;
            _bulkAction = value;
            foreach (var row in Rows.Where(row => row.Category == ImportReviewCategory.Conflicts))
                row.SetAction(value);
            Notify();
        }
    }

    public void Cancel() => Complete(false);
    public void RefreshLanguage()
    {
        foreach (var row in Rows) row.Refresh();
        foreach (var category in Categories) category.Refresh();
        foreach (var action in Actions) action.Refresh();
        Notify();
    }
    public AccountImportResolution? CreateResolution() => CanImport ? new(Rows.Where(row => row.IsConflict)
        .Select(row => new AccountImportConflictResolution(row.ImportIndex, row.SelectedAction!.Action)).ToArray()) : null;
    private void Complete(bool import, bool goBack = false)
    {
        if (_completed || import && !CanImport) return;
        var resolution = import ? CreateResolution() : null;
        BackRequested = goBack;
        _completed = true;
        Notify();
        CloseRequested?.Invoke(resolution);
    }
    internal string Text(string key) => _localize(key);
    internal string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Text(key), values);
    internal void Notify()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        ((ReviewCommand)ImportCommand).Refresh();
    }
    internal static string Safe(string? value) => string.Concat((value ?? string.Empty).Select(character => char.IsControl(character) ? ' ' : character));

    public sealed class CategoryOption(ImportReviewViewModel owner, ImportReviewCategory category) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        public bool IsSelected => ReferenceEquals(owner.SelectedCategory, this);
        public ImportReviewCategory Category { get; } = category;
        public string Name => owner.Text(ReviewStringKeys.Category(Category));
        public string MetricName => Category switch
        {
            ImportReviewCategory.All => owner.TotalText,
            ImportReviewCategory.Ready => owner.ReadyText,
            ImportReviewCategory.Conflicts => owner.ConflictsText,
            ImportReviewCategory.Duplicates => owner.DuplicatesText,
            ImportReviewCategory.Unsupported => owner.UnsupportedText,
            _ => owner.InvalidText
        };
        public bool IsReady => Category == ImportReviewCategory.Ready;
        public bool IsConflict => Category == ImportReviewCategory.Conflicts;
        public bool IsDuplicate => Category == ImportReviewCategory.Duplicates;
        public bool IsInvalid => Category == ImportReviewCategory.Invalid;
        public int Count => Category switch
        {
            ImportReviewCategory.All => owner.TotalCount,
            ImportReviewCategory.Ready => owner.ReadyCount,
            ImportReviewCategory.Conflicts => owner.ConflictCount,
            ImportReviewCategory.Duplicates => owner.DuplicateCount,
            ImportReviewCategory.Unsupported => owner.UnsupportedCount,
            _ => owner.InvalidCount
        };
        public string Label => owner.Format(ReviewStringKeys.CategoryCount, Name, Count);
        public ICommand Command => owner.FilterCommand;
        public override string ToString() => Label;
    }
    public sealed class ActionOption(ImportReviewViewModel owner, AccountImportConflictAction action) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        public AccountImportConflictAction Action { get; } = action;
        public string Name => owner.Text(ReviewStringKeys.ActionKey(Action));
        public string BulkName => Action == AccountImportConflictAction.Skip ? owner.Text(ReviewStringKeys.KeepExisting) : Name;
        public override string ToString() => Name;
    }

    public sealed record ComparisonField(string Label, string Value, bool Changed, bool IsIncoming);
    public sealed record ComparisonSide(string Title, string Identity, bool IsIncoming, IReadOnlyList<ComparisonField> Fields)
    {
        public bool HasIdentity => Identity.Length > 0;
    }

    public sealed class ReviewRow : INotifyPropertyChanged
    {
        private readonly ImportReviewViewModel _owner;
        private readonly AccountImportEntryPreview _entry;
        private readonly AccountImportConflict? _conflict;
        private ActionOption? _action;
        private bool _expanded;
        public ReviewRow(ImportReviewViewModel owner, AccountImportEntryPreview entry, int importIndex, AccountImportConflict? conflict)
        {
            _owner = owner;
            _entry = entry;
            ImportIndex = importIndex;
            _conflict = conflict;
            _expanded = conflict is not null;
            if (MatchesEarlierBackupEntry && IsConflict)
                _action = Actions.Single(option => option.Action == AccountImportConflictAction.Skip);
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        public int ImportIndex { get; }
        public string GroupName => "import-review-" + ImportIndex.ToString(CultureInfo.InvariantCulture);
        public bool IsConflict => _conflict is not null;
        public bool MatchesEarlierBackupEntry => _owner.IsNewVaultBackup && _entry.ExistingIsFromExport;
        public bool IsExpanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value) return;
                _expanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }
        public ImportReviewCategory Category => IsConflict && !MatchesEarlierBackupEntry
            ? ImportReviewCategory.Conflicts
            : _entry.Existing is not null ? ImportReviewCategory.Duplicates : ImportReviewCategory.Ready;
        public string Issuer => Safe(_entry.Issuer);
        public string AccountName => Safe(_entry.AccountName);
        public string Identity => _owner.Format(ReviewStringKeys.Identity, Issuer, AccountName);
        public string Parameters => _owner.Format(ReviewStringKeys.Parameters, _entry.Algorithm, _entry.Digits, _entry.PeriodSeconds);
        public string ExistingDetails => _entry.Existing is { } existing
            ? _owner.Format(ReviewStringKeys.ExistingParameters, Safe(existing.Issuer), Safe(existing.AccountName), existing.Algorithm, existing.Digits, existing.PeriodSeconds)
            : _owner.Text(ReviewStringKeys.NoExisting);
        public string ExistingParameters => _entry.ExistingIsFromExport && _entry.Existing is not null
            ? ExistingText + Environment.NewLine + ExistingDetails : ExistingDetails;
        public string IncomingParameters => _owner.Format(ReviewStringKeys.ExistingParameters, Issuer, AccountName, _entry.Algorithm, _entry.Digits, _entry.PeriodSeconds);
        public bool HasComparison => IsConflict && _entry.Existing is not null;
        public ComparisonSide? ExistingComparison => HasComparison ? Compare(_entry.Existing!, ExistingText, false) : null;
        public ComparisonSide? IncomingComparison => HasComparison ? Compare(_entry, IncomingText, true) : null;
        private ComparisonSide Compare(AccountImportEntryPreview entry, string title, bool incoming)
        {
            var existing = _entry.Existing!;
            var identity = existing.Issuer != _entry.Issuer || existing.AccountName != _entry.AccountName
                ? _owner.Format(ReviewStringKeys.Identity, Safe(entry.Issuer), Safe(entry.AccountName))
                : string.Empty;
            return new(title, identity, incoming,
            [
                new(_owner.Text(ReviewStringKeys.CompareAlgorithm), entry.Algorithm, existing.Algorithm != _entry.Algorithm, incoming),
                new(_owner.Text(ReviewStringKeys.CompareDigits), entry.Digits.ToString(CultureInfo.CurrentCulture), existing.Digits != _entry.Digits, incoming),
                new(_owner.Text(ReviewStringKeys.ComparePeriod), _owner.Format(ReviewStringKeys.PeriodValue, entry.PeriodSeconds),
                    existing.PeriodSeconds != _entry.PeriodSeconds, incoming)
            ]);
        }
        public string IssueText => _owner.Text(MatchesEarlierBackupEntry ? ReviewStringKeys.EarlierBackupMatch
            : !IsConflict ? Category == ImportReviewCategory.Duplicates ? ReviewStringKeys.ExactDuplicate : ReviewStringKeys.NewAccount
            : _conflict!.SecretChanged ? ReviewStringKeys.SecretDiffers
            : _conflict.IssuerChanged && _conflict.AccountNameChanged ? ReviewStringKeys.LabelDiffers
            : _conflict.IssuerChanged ? ReviewStringKeys.IssuerDiffers
            : _conflict.AccountNameChanged ? ReviewStringKeys.AccountNameDiffers : ReviewStringKeys.ParametersDiffer);
        public string IssueDescription => _owner.Text(MatchesEarlierBackupEntry ? ReviewStringKeys.EarlierBackupMatchDescription
            : _entry.ExistingIsFromExport ? ReviewStringKeys.EarlierDescription : IsConflict ? _conflict!.SecretChanged ? ReviewStringKeys.SecretDescription : ReviewStringKeys.ChangeDescription
            : Category == ImportReviewCategory.Duplicates ? ReviewStringKeys.DuplicateDescription : ReviewStringKeys.ReadyDescription);
        public string ChangedFieldsText
        {
            get
            {
                if (_conflict is null) return string.Empty;
                var fields = new (bool Changed, string Key)[]
                {
                    (_conflict.IssuerChanged, ReviewStringKeys.FieldIssuer), (_conflict.AccountNameChanged, ReviewStringKeys.FieldAccount),
                    (_conflict.SecretChanged, ReviewStringKeys.FieldSecret), (_conflict.AlgorithmChanged, ReviewStringKeys.FieldAlgorithm),
                    (_conflict.DigitsChanged, ReviewStringKeys.FieldDigits), (_conflict.PeriodChanged, ReviewStringKeys.FieldPeriod),
                    (_conflict.FavoriteChanged, ReviewStringKeys.FieldFavorite), (_conflict.GroupMembershipChanged, ReviewStringKeys.FieldGroups)
                };
                return _owner.Format(ReviewStringKeys.Changes,
                    string.Join(CultureInfo.CurrentCulture.TextInfo.ListSeparator + " ", fields.Where(change => change.Changed).Select(change => _owner.Text(change.Key))));
            }
        }
        public string ChoicesHelp => _owner.Text(CanKeepBoth ? ReviewStringKeys.ChoicesHelp : ReviewStringKeys.BackupChoicesHelp);
        public string ActionSummary => IsConflict ? SelectedAction?.Name ?? _owner.Text(ReviewStringKeys.ChooseAction) : _owner.Text(Category == ImportReviewCategory.Duplicates ? ReviewStringKeys.Skip : ReviewStringKeys.Add);
        public string ExistingText => _entry.ExistingIsFromExport ? _owner.Text(ReviewStringKeys.EarlierExport) : _owner.ExistingText;
        public string IncomingText => _owner.IncomingText;
        public string ActionText => _owner.ActionText;
        public string ReplaceText => _owner.Text(ReviewStringKeys.Replace);
        public string KeepBothText => _owner.Text(ReviewStringKeys.KeepBoth);
        public string SkipText => _owner.Text(ReviewStringKeys.Skip);
        public string ReplaceHelp => _owner.Format(ReviewStringKeys.ReplaceHelp, Parameters);
        public string KeepBothHelp => _owner.Text(ReviewStringKeys.KeepBothHelp);
        public string SkipHelp => _entry is { ExistingIsFromExport: false, Existing: { } existing }
            ? _owner.Format(ReviewStringKeys.SkipHelp, _owner.Format(ReviewStringKeys.Parameters, existing.Algorithm, existing.Digits, existing.PeriodSeconds))
            : _owner.Text(ReviewStringKeys.SkipEntryHelp);
        public IReadOnlyList<ActionOption> Actions => _owner.Actions;
        public bool CanKeepBoth => Actions.Any(option => option.Action == AccountImportConflictAction.KeepBoth);
        public ActionOption? SelectedAction
        {
            get => _action;
            set
            {
                if (SetAction(value)) _owner.Notify();
            }
        }
        internal bool SetAction(ActionOption? action)
        {
            if (_action == action) return false;
            _action = action;
            Refresh();
            return true;
        }
        public bool IsReplace { get => SelectedAction?.Action == AccountImportConflictAction.Replace; set { if (value) SelectedAction = Actions.Single(option => option.Action == AccountImportConflictAction.Replace); } }
        public bool IsKeepBoth { get => SelectedAction?.Action == AccountImportConflictAction.KeepBoth; set { if (value && CanKeepBoth) SelectedAction = Actions.Single(option => option.Action == AccountImportConflictAction.KeepBoth); } }
        public bool IsSkip { get => SelectedAction?.Action == AccountImportConflictAction.Skip; set { if (value) SelectedAction = Actions.Single(option => option.Action == AccountImportConflictAction.Skip); } }
        internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    private sealed class ReviewCommand(Action<object?> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) { if (CanExecute(parameter)) execute(parameter); }
        public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
