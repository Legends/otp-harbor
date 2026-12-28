using System.Collections.Specialized;
using System.ComponentModel;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Style;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Avalonia.Threading;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Avalonia.Shared.Import;
using ColorStateList = Android.Content.Res.ColorStateList;

namespace TOTP.Avalonia.Android;

internal sealed class NativeImportReviewRecyclerView : RecyclerView
{
    private readonly MobileShellViewModel _shell;
    private readonly ReviewAdapter _adapter;
    private ImportReviewViewModel? _review;
    private bool _submitPending;
    private bool _disposed;

    public NativeImportReviewRecyclerView(Context context, MobileShellViewModel shell) : base(context)
    {
        _shell = shell;
        _adapter = new ReviewAdapter(context) { HasStableIds = true };
        SetLayoutManager(new LinearLayoutManager(context, Vertical, false));
        SetItemAnimator(null);
        SetItemViewCacheSize(6);
        GetRecycledViewPool().SetMaxRecycledViews(1, 8);
        HasFixedSize = true;
        VerticalScrollBarEnabled = false;
        OverScrollMode = OverScrollMode.IfContentScrolls;
        DescendantFocusability = DescendantFocusability.AfterDescendants;
        SetAdapter(_adapter);
        _shell.PropertyChanged += ShellChanged;
        if (global::Avalonia.Application.Current is { } application)
            application.ActualThemeVariantChanged += ThemeChanged;
        SetReview(shell.ExternalImportReview);
    }

    private void ShellChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MobileShellViewModel.ExternalImportReview))
            Post(() => { if (!_disposed) SetReview(_shell.ExternalImportReview); });
    }

    private void SetReview(ImportReviewViewModel? review)
    {
        if (ReferenceEquals(_review, review)) return;
        DetachReview();
        StopScroll();
        _review = review;
        if (review is not null)
        {
            review.MobileItems.CollectionChanged += ItemsChanged;
            review.PropertyChanged += ReviewChanged;
        }
        SetBackgroundColor(NativeAccountPalette.Current.Window);
        _adapter.Submit(review);
        ScrollToPosition(0);
    }

    private void DetachReview()
    {
        if (_review is not { } review) return;
        _review = null;
        review.MobileItems.CollectionChanged -= ItemsChanged;
        review.PropertyChanged -= ReviewChanged;
    }

    private void ItemsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (_disposed || _submitPending) return;
        _submitPending = true;
        Post(() =>
        {
            _submitPending = false;
            if (!_disposed) _adapter.Submit(_review);
        });
    }

    private void ReviewChanged(object? sender, PropertyChangedEventArgs args) =>
        Post(() => { if (!_disposed) _adapter.RefreshHeader(); });

    private void ThemeChanged(object? sender, EventArgs args) => Post(() =>
    {
        if (_disposed) return;
        SetBackgroundColor(NativeAccountPalette.Current.Window);
        _adapter.RefreshTheme();
    });

    public void DisposeHost()
    {
        if (_disposed) return;
        _disposed = true;
        _shell.PropertyChanged -= ShellChanged;
        if (global::Avalonia.Application.Current is { } application)
            application.ActualThemeVariantChanged -= ThemeChanged;
        // Avalonia can destroy the Java view before it calls this managed cleanup.
        DetachReview();
        _adapter.Clear();
        Dispose();
    }

    private sealed class ReviewAdapter(Context context) : Adapter
    {
        private ImportReviewViewModel? _model;
        private ImportReviewViewModel.ReviewRow[] _rows = [];
        private readonly HashSet<CardHolder> _holders = [];
        private HeaderHolder? _header;

        public override int ItemCount => _model is null ? 0 : _rows.Length + 1;
        public override int GetItemViewType(int position) => position == 0 ? 0 : 1;
        public override long GetItemId(int position) => position == 0 ? long.MinValue : _rows[position - 1].ImportIndex;

        public override ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            if (viewType == 0) return _header = new HeaderHolder(new NativeReviewHeader(context));
            var holder = new CardHolder(new NativeReviewCard(context));
            _holders.Add(holder);
            return holder;
        }

        public override void OnBindViewHolder(ViewHolder holder, int position)
        {
            if (_model is null) return;
            if (holder is HeaderHolder header) header.Header.Bind(_model);
            else ((CardHolder)holder).Card.Bind(_rows[position - 1]);
        }

        public override void OnViewRecycled(Java.Lang.Object holder)
        {
            if (holder is CardHolder card) card.Card.Bind(null);
            base.OnViewRecycled(holder);
        }

        public void Submit(ImportReviewViewModel? model)
        {
            _model = model;
            _rows = model?.VisibleRows.ToArray() ?? [];
            if (model is null) Clear();
            NotifyDataSetChanged();
        }

        public void RefreshHeader() => _header?.Header.Refresh();
        public void RefreshTheme()
        {
            RefreshHeader();
            foreach (var holder in _holders) holder.Card.Refresh();
        }

        public void Clear()
        {
            _header?.Header.Bind(null);
            foreach (var holder in _holders) holder.Card.Bind(null);
            _model = null;
            _rows = [];
        }

        private sealed class HeaderHolder(NativeReviewHeader header) : ViewHolder(header)
        {
            public NativeReviewHeader Header { get; } = header;
        }
        private sealed class CardHolder(NativeReviewCard card) : ViewHolder(card)
        {
            public NativeReviewCard Card { get; } = card;
        }
    }
}

internal abstract class NativeReviewLayout : LinearLayout
{
    protected NativeReviewLayout(Context context) : base(context)
    {
        Orientation = Orientation.Vertical;
    }

    protected int Dp(float value) => (int)MathF.Round(value * (Resources?.DisplayMetrics?.Density ?? 1));
    protected TextView Label(float size = 14, bool bold = false)
    {
        var text = new TextView(Context);
        text.SetTextSize(ComplexUnitType.Sp, size);
        if (bold) text.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        text.SetLineSpacing(0, 1.08f);
        return text;
    }
    protected static void Text(TextView view, string value)
    {
        if (!string.Equals(view.Text, value, StringComparison.Ordinal)) view.Text = value;
    }
    protected GradientDrawable Surface(Color fill, Color border, int strokeWidth = 1, int cornerRadius = 5)
    {
        var background = new GradientDrawable();
        background.SetColor(fill);
        background.SetCornerRadius(Dp(cornerRadius));
        background.SetStroke(Dp(strokeWidth), border);
        return background;
    }
    protected static Color SemanticColor(string key, Color fallback)
    {
        var application = global::Avalonia.Application.Current;
        if (application?.TryGetResource(key, application.ActualThemeVariant, out var resource) == true
            && resource is global::Avalonia.Media.ISolidColorBrush brush)
            return new Color(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A);
        return fallback;
    }
    protected LayoutParams Row(int bottom = 8) => new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
    { BottomMargin = Dp(bottom) };
    protected void Colors(View view, NativeAccountPalette palette)
    {
        if (view is TextView text) text.SetTextColor(palette.Primary);
        if (view is ViewGroup group)
            for (var index = 0; index < group.ChildCount; index++)
                if (group.GetChildAt(index) is { } child) Colors(child, palette);
    }
}

internal sealed class NativeReviewCard : NativeReviewLayout
{
    private readonly LinearLayout _header;
    private readonly ImageView _conflictIcon;
    private readonly TextView _issue, _identity, _parameters, _action, _chevron;
    private readonly LinearLayout _details;
    private readonly TextView _description, _changes, _existingTitle, _existing, _incomingTitle, _incoming, _help;
    private readonly LinearLayout _comparison;
    private readonly NativeReviewComparison _parameterComparison;
    private readonly View _comparisonDivider;
    private readonly RadioGroup _choices;
    private readonly RadioButton[] _options;
    private ImportReviewViewModel.ReviewRow? _model;
    private bool _binding;

    public NativeReviewCard(Context context) : base(context)
    {
        var layout = new RecyclerView.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        layout.SetMargins(Dp(16), 0, Dp(16), Dp(8));
        LayoutParameters = layout;
        SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        _header = new LinearLayout(context) { Orientation = Orientation.Horizontal, Focusable = true, Clickable = true };
        _header.SetGravity(GravityFlags.CenterVertical);
        _header.SetMinimumHeight(Dp(48));
        _conflictIcon = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
        _conflictIcon.SetImageResource(global::Android.Resource.Drawable.IcDialogAlert);
        _conflictIcon.SetPadding(Dp(6), Dp(6), Dp(6), Dp(6));
        _header.AddView(_conflictIcon, new LayoutParams(Dp(32), Dp(32)) { MarginEnd = Dp(8), Gravity = GravityFlags.Top });
        var labels = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _issue = Label(16, true); _identity = Label(); _parameters = Label(12); _action = Label(12);
        foreach (var label in new[] { _issue, _identity, _parameters, _action }) labels.AddView(label, Row(4));
        _chevron = Label(22);
        _chevron.ImportantForAccessibility = ImportantForAccessibility.No;
        _header.AddView(labels, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        _header.AddView(_chevron, new LayoutParams(Dp(32), Dp(44)));
        _header.Click += (_, _) => { if (_model is { } row) row.IsExpanded = !row.IsExpanded; };
        AddView(_header, Row(0));
        _details = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _details.SetPadding(0, Dp(12), 0, 0);
        _description = Label(); _changes = Label(12, true);
        _changes.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
        _details.AddView(_description, Row(10));
        _details.AddView(_changes, new LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(8) });
        _parameterComparison = new NativeReviewComparison(context);
        _details.AddView(_parameterComparison, Row(10));
        _comparison = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _comparison.SetPadding(Dp(10), Dp(10), Dp(10), Dp(10));
        _existingTitle = Label(14, true); _existing = Label(13); _incomingTitle = Label(14, true); _incoming = Label(13);
        _comparison.AddView(_existingTitle, Row(6));
        _comparison.AddView(_existing, Row(6));
        _comparisonDivider = new View(context);
        _comparison.AddView(_comparisonDivider, new LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(1)) { TopMargin = Dp(6), BottomMargin = Dp(12) });
        _comparison.AddView(_incomingTitle, Row(6));
        _comparison.AddView(_incoming, Row(6));
        _details.AddView(_comparison, Row(10));
        _choices = new RadioGroup(context) { Orientation = Orientation.Vertical };
        _options = Enumerable.Range(0, 3).Select(_ => new RadioButton(context) { Id = GenerateViewId(), Gravity = GravityFlags.CenterVertical }).ToArray();
        foreach (var option in _options)
        {
            option.SetTextSize(ComplexUnitType.Sp, 16);
            option.SetMinimumHeight(Dp(48));
            option.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
            _choices.AddView(option, Row(6));
        }
        _choices.CheckedChange += (_, args) =>
        {
            if (_binding || _model is not { } row) return;
            if (args.CheckedId == _options[0].Id) row.IsReplace = true;
            else if (args.CheckedId == _options[1].Id) row.IsKeepBoth = true;
            else if (args.CheckedId == _options[2].Id) row.IsSkip = true;
        };
        _details.AddView(_choices, Row(6));
        _help = Label(12);
        _details.AddView(_help, Row(0));
        AddView(_details, Row(0));
    }

    public void Bind(ImportReviewViewModel.ReviewRow? model)
    {
        if (!ReferenceEquals(_model, model))
        {
            if (_model is not null) _model.PropertyChanged -= Changed;
            _model = model;
            if (model is not null) model.PropertyChanged += Changed;
        }
        if (model is not null) Refresh();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Post(() =>
    {
        if (ReferenceEquals(sender, _model)) Refresh();
    });

    public void Refresh()
    {
        if (_model is not { } row) return;
        _binding = true;
        try
        {
            var palette = NativeAccountPalette.Current;
            var surface = SemanticColor("BrushSurface", palette.Window);
            var alternate = SemanticColor("BrushSurfaceAlternate", palette.Card);
            var accent = SemanticColor("BrushAccentForeground", palette.Accent);
            Colors(this, palette);
            Background = Surface(surface, palette.Border);
            _comparison.Background = Surface(alternate, alternate);
            Text(_issue, row.IssueText); Text(_identity, row.Identity); Text(_parameters, row.Parameters); Text(_action, row.ActionSummary);
            _identity.SetTextColor(palette.Secondary); _parameters.SetTextColor(palette.Secondary); _action.SetTextColor(accent);
            _parameters.Visibility = _action.Visibility = row.IsConflict && row.IsExpanded ? ViewStates.Gone : ViewStates.Visible;
            _conflictIcon.Visibility = row.IsConflict ? ViewStates.Visible : ViewStates.Gone;
            _conflictIcon.Background = Surface(alternate, alternate);
            _conflictIcon.ImageTintList = global::Android.Content.Res.ColorStateList.ValueOf(SemanticColor("BrushWarning", palette.ImportHighlight));
            Text(_chevron, row.IsExpanded ? "⌃" : "⌄");
            _header.ContentDescription = string.Join(Environment.NewLine, row.IssueText, row.Identity, row.Parameters, row.ActionSummary);
            _details.Visibility = row.IsExpanded ? ViewStates.Visible : ViewStates.Gone;
            Text(_description, row.IssueDescription); Text(_changes, row.ChangedFieldsText);
            _description.SetTextColor(palette.Secondary);
            _changes.SetTextColor(accent);
            _changes.Background = Surface(alternate, alternate);
            _changes.Visibility = row.IsConflict ? ViewStates.Visible : ViewStates.Gone;
            _parameterComparison.Visibility = row.HasComparison ? ViewStates.Visible : ViewStates.Gone;
            _comparison.Visibility = row.HasComparison ? ViewStates.Gone : ViewStates.Visible;
            if (row.ExistingComparison is { } existing && row.IncomingComparison is { } incoming)
                _parameterComparison.Bind(existing, incoming, palette, surface, alternate, accent);
            Text(_existingTitle, row.ExistingText); Text(_existing, row.ExistingDetails);
            Text(_incomingTitle, row.IncomingText); Text(_incoming, row.IncomingParameters);
            _existingTitle.SetTextColor(palette.Secondary); _existing.SetTextColor(palette.Secondary);
            _incomingTitle.SetTextColor(palette.Accent);
            _comparisonDivider.SetBackgroundColor(palette.Border);
            _choices.Visibility = row.IsConflict ? ViewStates.Visible : ViewStates.Gone;
            var captions = new[] { row.ReplaceText, row.KeepBothText, row.SkipText };
            var descriptions = new[] { row.ReplaceHelp, row.KeepBothHelp, row.SkipHelp };
            var selected = new[] { row.IsReplace, row.IsKeepBoth, row.IsSkip };
            for (var index = 0; index < _options.Length; index++)
            {
                var option = _options[index];
                option.Visibility = index == 1 && !row.CanKeepBoth ? ViewStates.Gone : ViewStates.Visible;
                SetChoiceText(option, captions[index], descriptions[index], palette.Secondary);
                option.Checked = selected[index];
                option.Background = Surface(selected[index] ? alternate : surface, selected[index] ? palette.Accent : palette.Border);
                option.ButtonTintList = global::Android.Content.Res.ColorStateList.ValueOf(palette.Accent);
            }
            Text(_help, row.ActionSummary);
            _help.Visibility = row.IsConflict ? ViewStates.Gone : ViewStates.Visible;
            _help.SetTextColor(palette.Secondary);
        }
        finally { _binding = false; }
    }

    private static void SetChoiceText(RadioButton option, string title, string description, Color secondary)
    {
        var text = title + "\n" + description;
        using var caption = new SpannableString(text);
        using var bold = new StyleSpan(TypefaceStyle.Bold);
        using var smaller = new RelativeSizeSpan(0.8f);
        using var tone = new ForegroundColorSpan(secondary);
        caption.SetSpan(bold, 0, title.Length, SpanTypes.ExclusiveExclusive);
        caption.SetSpan(smaller, title.Length + 1, text.Length, SpanTypes.ExclusiveExclusive);
        caption.SetSpan(tone, title.Length + 1, text.Length, SpanTypes.ExclusiveExclusive);
        option.SetText(caption, TextView.BufferType.Normal);
    }
}

internal sealed class NativeReviewComparison : NativeReviewLayout
{
    private readonly Side _existing;
    private readonly Side _incoming;

    public NativeReviewComparison(Context context) : base(context)
    {
        _existing = new Side(context, global::Android.Resource.Drawable.IcLockLock);
        _incoming = new Side(context, global::Android.Resource.Drawable.StatSysDownload);
        AddView(_existing, Row(6));
        AddView(_incoming, Row(0));
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var fontScale = Math.Max(1f, Resources?.Configuration?.FontScale ?? 1);
        var sideBySide = MeasureSpec.GetSize(widthMeasureSpec) >= Dp(280 * fontScale);
        var orientation = sideBySide ? Orientation.Horizontal : Orientation.Vertical;
        if (Orientation != orientation)
        {
            Orientation = orientation;
            _existing.LayoutParameters = sideBySide
                ? new LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1) { MarginEnd = Dp(6) }
                : Row(6);
            _incoming.LayoutParameters = sideBySide ? new LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1) : Row(0);
        }
        base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
    }

    public void Bind(ImportReviewViewModel.ComparisonSide existing, ImportReviewViewModel.ComparisonSide incoming,
        NativeAccountPalette palette, Color surface, Color alternate, Color accent)
    {
        _existing.Bind(existing, palette, surface, palette.Secondary);
        _incoming.Bind(incoming, palette, alternate, accent);
    }

    private sealed class Side : NativeReviewLayout
    {
        private readonly ImageView _icon;
        private readonly TextView _title, _identity;
        private readonly (TextView Label, TextView Value)[] _fields = new (TextView, TextView)[3];

        public Side(Context context, int icon) : base(context)
        {
            SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
            var heading = new LinearLayout(context) { Orientation = Orientation.Horizontal };
            _icon = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
            _icon.SetImageResource(icon);
            heading.AddView(_icon, new LayoutParams(Dp(14), Dp(14)) { MarginEnd = Dp(5), TopMargin = Dp(2) });
            _title = Label(13, true);
            heading.AddView(_title, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
            AddView(heading, Row(5));
            _identity = Label(12);
            AddView(_identity, Row(4));
            for (var index = 0; index < _fields.Length; index++)
            {
                var line = new LinearLayout(context) { Orientation = Orientation.Horizontal };
                line.SetGravity(GravityFlags.CenterVertical);
                var label = Label(12);
                var value = Label(12);
                value.SetPadding(Dp(4), Dp(2), Dp(4), Dp(2));
                line.AddView(label, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.25f) { MarginEnd = Dp(3) });
                line.AddView(value, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
                AddView(line, Row(2));
                _fields[index] = (label, value);
            }
        }

        public void Bind(ImportReviewViewModel.ComparisonSide side, NativeAccountPalette palette, Color surface, Color heading)
        {
            Background = Surface(surface, palette.Border);
            _icon.ImageTintList = global::Android.Content.Res.ColorStateList.ValueOf(heading);
            Text(_title, side.Title);
            _title.SetTextColor(heading);
            Text(_identity, side.Identity);
            _identity.SetTextColor(palette.Secondary);
            _identity.Visibility = side.HasIdentity ? ViewStates.Visible : ViewStates.Gone;
            var changedColor = side.IsIncoming ? SemanticColor("BrushSuccess", palette.Primary) : SemanticColor("BrushDanger", palette.Danger);
            var changeFill = SemanticColor(side.IsIncoming ? "BrushImportIncomingChange" : "BrushImportExistingChange", surface);
            for (var index = 0; index < _fields.Length; index++)
            {
                var (label, value) = _fields[index];
                var field = side.Fields[index];
                Text(label, field.Label);
                Text(value, field.Value);
                label.SetTextColor(palette.Secondary);
                value.SetTextColor(field.Changed ? changedColor : palette.Primary);
                value.SetTypeface(Typeface.Default, field.Changed ? TypefaceStyle.Bold : TypefaceStyle.Normal);
                value.Background = field.Changed ? Surface(changeFill, changeFill) : null;
            }
        }
    }
}

internal sealed class NativeReviewHeader : NativeReviewLayout
{
    private readonly TextView _breadcrumb, _title, _steps, _summary, _file, _local, _excluded, _empty;
    private readonly TextView[] _counts, _captions;
    private readonly LinearLayout[] _filterTiles;
    private readonly LinearLayout _summaryCard;
    private readonly EditText _search;
    private readonly LinearLayout _bulkSection, _bulkHint;
    private readonly Switch _applyToAll;
    private readonly FrameLayout _bulkField;
    private readonly Spinner _bulkAction;
    private readonly ImageView _bulkChevron, _bulkHintIcon;
    private readonly TextView _bulkHintText;
    private ImportReviewViewModel? _model;
    private NativeAccountPalette? _bulkPalette;
    private bool _binding;
    private string[] _bulkLabels = [];
    private static readonly ImportReviewCategory[] TileCategories =
    [
        ImportReviewCategory.All, ImportReviewCategory.Ready, ImportReviewCategory.Conflicts,
        ImportReviewCategory.Duplicates, ImportReviewCategory.Unsupported, ImportReviewCategory.Invalid
    ];

    public NativeReviewHeader(Context context) : base(context)
    {
        LayoutParameters = new RecyclerView.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        SetPadding(Dp(16), Dp(16), Dp(16), Dp(8));
        _breadcrumb = Label(12); _title = Label(24, true); _steps = Label(12);
        AddView(_breadcrumb, Row(6)); AddView(_title, Row(12)); AddView(_steps, Row(12));
        _summaryCard = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _summaryCard.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));
        _summary = Label(18, true); _file = Label(12);
        _file.SetMaxLines(2); _file.Ellipsize = TextUtils.TruncateAt.Middle;
        _summaryCard.AddView(_summary, Row(4)); _summaryCard.AddView(_file, Row(12));
        _counts = new TextView[TileCategories.Length]; _captions = new TextView[TileCategories.Length];
        _filterTiles = new LinearLayout[TileCategories.Length];
        for (var line = 0; line < 2; line++)
        {
            var metrics = new LinearLayout(context) { Orientation = Orientation.Horizontal };
            for (var column = 0; column < 3; column++)
            {
                var index = line * 3 + column;
                var metric = new LinearLayout(context)
                {
                    Orientation = Orientation.Vertical, Clickable = true, Focusable = true,
                    ImportantForAccessibility = ImportantForAccessibility.Yes
                };
                _filterTiles[index] = metric;
                metric.SetGravity(GravityFlags.Center);
                metric.SetMinimumHeight(Dp(76));
                metric.SetPadding(Dp(4), Dp(8), Dp(4), Dp(8));
                _counts[index] = Label(24, true); _counts[index].Gravity = GravityFlags.Center;
                _captions[index] = Label(12); _captions[index].Gravity = GravityFlags.Center;
                _counts[index].ImportantForAccessibility = ImportantForAccessibility.No;
                _captions[index].ImportantForAccessibility = ImportantForAccessibility.No;
                metric.AddView(_counts[index], Row(4)); metric.AddView(_captions[index], Row(0));
                metric.Click += (_, _) =>
                {
                    if (_binding || _model is not { } model) return;
                    var category = model.Categories.Single(option => option.Category == TileCategories[index]);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (ReferenceEquals(model, _model)) model.FilterCommand.Execute(category);
                    });
                };
                metrics.AddView(metric, new LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1)
                {
                    LeftMargin = Dp(3), RightMargin = Dp(3)
                });
            }
            _summaryCard.AddView(metrics, Row(line == 0 ? 6 : 0));
        }
        AddView(_summaryCard, Row(12));
        _local = Label(12); _excluded = Label(12);
        AddView(_local, Row(8)); AddView(_excluded, Row(8));
        _search = new EditText(context) { InputType = InputTypes.ClassText | InputTypes.TextVariationFilter };
        _search.SetSingleLine(true);
        _search.SetTextSize(ComplexUnitType.Sp, 14);
        _search.SetMinimumHeight(Dp(48));
        _search.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        _search.TextChanged += (_, _) =>
        {
            if (!_binding && _model is { } model)
            {
                var value = _search.Text ?? string.Empty;
                Dispatcher.UIThread.Post(() => { if (ReferenceEquals(model, _model)) model.Search = value; });
            }
        };
        AddView(_search, Row(8));
        _bulkSection = new LinearLayout(context) { Orientation = Orientation.Vertical, Visibility = ViewStates.Gone };
        _bulkSection.SetPadding(Dp(12), Dp(4), Dp(12), Dp(10));
        _applyToAll = new Switch(context)
        {
            ShowText = false, SplitTrack = false, SwitchMinWidth = Dp(42), SwitchPadding = Dp(12),
            Gravity = GravityFlags.CenterVertical | GravityFlags.Start
        };
        _applyToAll.SetTrackResource(Resource.Drawable.import_review_switch_track);
        var thumb = new GradientDrawable();
        thumb.SetColor(Color.White);
        thumb.SetShape(ShapeType.Oval);
        thumb.SetSize(Dp(18), Dp(18));
        _applyToAll.ThumbDrawable = new InsetDrawable(thumb, 0, Dp(3), 0, Dp(3));
        _applyToAll.SetMinimumHeight(Dp(48));
        _applyToAll.SetTextSize(ComplexUnitType.Sp, 15);
        _applyToAll.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        _applyToAll.CheckedChange += (_, args) =>
        {
            if (!_binding && _model is { } model)
            {
                var apply = args.IsChecked;
                Dispatcher.UIThread.Post(() => { if (ReferenceEquals(model, _model)) model.ApplyToAll = apply; });
            }
        };
        _bulkSection.AddView(_applyToAll, Row(0));
        _bulkField = new FrameLayout(context);
        _bulkAction = new Spinner(context, SpinnerMode.Dropdown);
        _bulkAction.SetMinimumHeight(Dp(48));
        _bulkAction.SetGravity(GravityFlags.Start | GravityFlags.CenterVertical);
        _bulkAction.ItemSelected += (_, args) =>
        {
            if (!_binding && _model is { ShowBulkOptions: true } model && args.Position > 0 && args.Position <= model.Actions.Count)
            {
                var action = model.Actions[args.Position - 1];
                Dispatcher.UIThread.Post(() => { if (ReferenceEquals(model, _model)) model.BulkAction = action; });
            }
        };
        _bulkField.AddView(_bulkAction, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        _bulkChevron = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
        _bulkChevron.SetImageResource(Resource.Drawable.import_review_chevron);
        _bulkField.AddView(_bulkChevron, new FrameLayout.LayoutParams(Dp(18), Dp(18), GravityFlags.End | GravityFlags.CenterVertical)
        {
            MarginEnd = Dp(14)
        });
        _bulkSection.AddView(_bulkField, Row(10));
        _bulkHint = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        _bulkHintIcon = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
        _bulkHintIcon.SetImageResource(Resource.Drawable.import_review_info);
        _bulkHint.AddView(_bulkHintIcon, new LayoutParams(Dp(16), Dp(16)) { MarginEnd = Dp(8), TopMargin = Dp(2) });
        _bulkHintText = Label(13);
        _bulkHint.AddView(_bulkHintText, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        _bulkSection.AddView(_bulkHint, Row(0));
        AddView(_bulkSection, Row(8));
        _empty = Label(12); AddView(_empty, Row(0));
    }

    public void Bind(ImportReviewViewModel? model)
    {
        _model = model;
        if (model is not null) Refresh();
        else { _binding = true; _search.Text = string.Empty; _binding = false; }
    }

    public void Refresh()
    {
        if (_model is not { } model) return;
        _binding = true;
        try
        {
            var palette = NativeAccountPalette.Current;
            Colors(this, palette);
            Text(_breadcrumb, model.Breadcrumb); Text(_title, model.Title);
            Text(_steps, string.Join("  ›  ", model.StepSourceText, model.StepExportText, model.StepReviewText, model.StepImportText));
            _breadcrumb.SetTextColor(palette.Secondary); _steps.SetTextColor(palette.Accent);
            _summaryCard.Background = Surface(SemanticColor("BrushSurface", palette.Window), palette.Border);
            Text(_summary, model.SummaryTitle); Text(_file, model.SourceAndFile); _file.SetTextColor(palette.Secondary);
            for (var index = 0; index < TileCategories.Length; index++)
            {
                var category = model.Categories.Single(option => option.Category == TileCategories[index]);
                Text(_counts[index], category.Count.ToString(System.Globalization.CultureInfo.CurrentCulture));
                Text(_captions[index], category.MetricName);
                _counts[index].SetTextColor(category.IsInvalid ? palette.Danger : category.IsConflict ? SemanticColor("BrushWarning", palette.ImportHighlight)
                    : category.IsReady ? SemanticColor("BrushSuccess", palette.Accent) : category.IsDuplicate ? palette.Accent : palette.Primary);
                var tile = _filterTiles[index];
                tile.Selected = category.IsSelected;
                tile.ContentDescription = category.Label;
                tile.Background = Surface(
                    SemanticColor(category.IsSelected ? "BrushSurfaceAlternate" : "BrushSurface", palette.Window),
                    category.IsSelected ? palette.Accent : palette.Border, 2);
            }
            Text(_local, model.LocalText); _local.SetTextColor(palette.Secondary);
            Text(_excluded, model.ExcludedText); _excluded.SetTextColor(palette.Danger);
            _excluded.Visibility = model.HasExcluded ? ViewStates.Visible : ViewStates.Gone;
            _search.Hint = model.SearchText; _search.ContentDescription = model.SearchText;
            _search.SetHintTextColor(palette.Secondary);
            _search.Background = Surface(palette.Window, palette.Border);
            if (!_search.HasFocus) Text(_search, model.Search);
            _bulkSection.Visibility = model.ShowBulkResolution ? ViewStates.Visible : ViewStates.Gone;
            Text(_applyToAll, model.ApplyToAllText);
            _applyToAll.Checked = model.ApplyToAll;
            RefreshBulkAppearance(palette);
            _bulkField.Visibility = _bulkHint.Visibility = model.ShowBulkOptions ? ViewStates.Visible : ViewStates.Gone;
            UpdateOptions(_bulkAction, ref _bulkLabels, new[] { model.ApplyText }.Concat(model.Actions.Select(action => action.BulkName)).ToArray());
            _bulkAction.ContentDescription = model.BulkAction?.BulkName ?? model.ApplyText;
            var selectedPosition = System.Array.IndexOf(model.Actions.ToArray(), model.BulkAction) + 1;
            if (_bulkAction.SelectedItemPosition != selectedPosition)
                _bulkAction.SetSelection(selectedPosition);
            _bulkHintText.SetTextColor(SemanticColor("BrushAccentForeground", palette.Accent));
            Text(_bulkHintText, model.BulkHintText);
            Text(_empty, model.NoResultsText); _empty.SetTextColor(palette.Secondary);
            _empty.Visibility = model.HasNoResults ? ViewStates.Visible : ViewStates.Gone;
        }
        finally { _binding = false; }
    }

    private void RefreshBulkAppearance(NativeAccountPalette palette)
    {
        if (ReferenceEquals(_bulkPalette, palette)) return;
        _bulkPalette = palette;
        var surface = SemanticColor("BrushSurface", palette.Window);
        var border = SemanticColor("BrushBorder", palette.Border);
        var controlBorder = SemanticColor("BrushControlBorder", border);
        var focus = SemanticColor("BrushFocus", palette.Accent);
        _bulkSection.Background = Surface(surface, border, cornerRadius: 8);
        int[][] switchStates = [[global::Android.Resource.Attribute.StateChecked], []];
        _applyToAll.TrackTintList = new ColorStateList(switchStates, [palette.Accent.ToArgb(), controlBorder.ToArgb()]);
        _applyToAll.ThumbTintList = new ColorStateList(switchStates, [SemanticColor("BrushOnAccent", Color.White).ToArgb(), surface.ToArgb()]);

        var field = new StateListDrawable();
        field.AddState([global::Android.Resource.Attribute.StateFocused], Surface(surface, focus, Dp(1), cornerRadius: 24));
        field.AddState([], Surface(surface, border, cornerRadius: 24));
        var ripple = new Color(palette.Accent.R, palette.Accent.G, palette.Accent.B, (byte)32);
        _bulkAction.Background = new RippleDrawable(ColorStateList.ValueOf(ripple), field, null);
        _bulkAction.SetPaddingRelative(Dp(16), Dp(2), Dp(40), Dp(2));
        _bulkAction.SetPopupBackgroundDrawable(Surface(surface, border, cornerRadius: 8));
        _bulkChevron.ImageTintList = ColorStateList.ValueOf(palette.Secondary);
        _bulkHintIcon.ImageTintList = ColorStateList.ValueOf(SemanticColor("BrushAccentForeground", palette.Accent));
    }

    private void UpdateOptions(Spinner spinner, ref string[] previous, string[] values)
    {
        if (previous.SequenceEqual(values)) return;
        previous = values;
        spinner.Adapter = new ReviewOptions(Context!, values);
    }

    private sealed class ReviewOptions(Context context, string[] values) : BaseAdapter<string>
    {
        public override int Count => values.Length;
        public override bool AreAllItemsEnabled() => false;
        public override bool IsEnabled(int position) => position > 0;
        public override string this[int position] => values[position];
        public override long GetItemId(int position) => position;
        public override View GetView(int position, View? convertView, ViewGroup? parent) => Make(position, convertView, dropdown: false);
        public override View GetDropDownView(int position, View? convertView, ViewGroup? parent) => Make(position, convertView, dropdown: true);
        private TextView Make(int position, View? convertView, bool dropdown)
        {
            var text = convertView as TextView ?? new TextView(context);
            text.Text = values[position];
            text.SetTextSize(ComplexUnitType.Sp, 14);
            var palette = NativeAccountPalette.Current;
            text.SetTextColor(position == 0 ? palette.Secondary : palette.Primary);
            var density = context.Resources?.DisplayMetrics?.Density ?? 1;
            var inset = dropdown ? (int)(12 * density) : 0;
            text.SetPadding(inset, inset, inset, inset);
            text.Gravity = GravityFlags.Start | GravityFlags.CenterVertical;
            return text;
        }
    }
}
