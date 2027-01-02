using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Input.Raw;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Avalonia.Shared.Import;
using TOTP.Core.Models;
using TOTP.Core.Services.Models;

namespace TOTP.Tests.Avalonia.Headless;

public sealed class ImportReviewPanelTests
{
    [AvaloniaTheory]
    [InlineData(false, 1050)]
    [InlineData(false, 640)]
    [InlineData(true, 390)]
    [InlineData(true, 320, "de")]
    [InlineData(true, 360, "de")]
    [InlineData(true, 360, "fr")]
    [InlineData(true, 360, "es")]
    [InlineData(true, 360, "zh-Hans")]
    [InlineData(false, 420, "de")]
    [InlineData(false, 420, "fr")]
    [InlineData(false, 420, "es")]
    [InlineData(false, 420, "zh-Hans")]
    public void FirstRunBackupReview_AllowsChangingTheDuplicateAction(bool mobile, int width, string language = "en")
    {
        var catalog = new AvaloniaStringCatalog();
        var entry = new AccountImportEntryPreview("Example", "demo", "SHA1", 6, 30) { ImportIndex = 0 };
        var model = new ImportReviewViewModel(new(2, 1, ImportConflictStrategy.SkipExisting)
        {
            Entries = [entry, entry with { ImportIndex = 1, Existing = entry, ExistingIsFromExport = true, PeriodSeconds = 60 }],
            ChangedConflicts = [new(1, "Example", "demo", "Example", "demo", false, false, false, true)]
        }, null, "OTP Harbor", "synthetic.otphbp", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)),
            allowKeepBoth: false, isNewVaultBackup: true);
        UserControl panel = mobile ? new ImportReviewMobilePage() : new ImportReviewPanel();
        panel.DataContext = model;
        var window = new Window { Width = width, Height = 820, Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();
            var duplicate = Assert.Single(model.VisibleRows);
            LocalizedButtonAssertions.Check(panel, language);
            Assert.True(duplicate.IsSkip);
            if (!mobile && width >= 900)
            {
                var combo = Assert.Single(panel.GetVisualDescendants().OfType<ComboBox>(), box => box.IsEffectivelyVisible);
                combo.SelectedItem = duplicate.Actions.Single(option => option.Action == AccountImportConflictAction.Replace);
            }
            else
            {
                var replace = Assert.Single(panel.GetVisualDescendants().OfType<RadioButton>(), button =>
                    button.IsEffectivelyVisible && button.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == duplicate.ReplaceText));
                replace.IsChecked = true;
            }
            Assert.True(duplicate.IsReplace);
            Assert.Equal(1, model.ImportCount);
            Assert.Equal(new AccountImportConflictResolution(1, AccountImportConflictAction.Replace),
                Assert.Single(model.CreateResolution()!.Conflicts));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(580, 600, "de")]
    [InlineData(760, 690, "en")]
    [InlineData(420, 480, "fr")]
    public void DesktopConflictReview_LeavesRoomForRowsWhenBulkChoicesAreVisible(int width, int height, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var culture = CultureInfo.GetCultureInfo(language);
        var entries = Enumerable.Range(0, 1200).Select(index =>
        {
            var existing = new AccountImportEntryPreview("Demo", $"sample-{index}@example.invalid", "SHA1", 6, 30);
            return existing with { ImportIndex = index, Existing = existing, PeriodSeconds = index < 5 ? 60 : 30 };
        }).ToArray();
        var conflicts = entries.Take(5).Select(entry => new AccountImportConflict(entry.ImportIndex,
            entry.Issuer, entry.AccountName!, entry.Issuer, entry.AccountName!, false, false, false, true)).ToArray();
        var model = new ImportReviewViewModel(new(1200, 1200, ImportConflictStrategy.SkipExisting)
        {
            Entries = entries, ChangedConflicts = conflicts, UnchangedCount = 1195
        }, null, "OTP Harbor", "synthetic.otphbp", key => catalog.Get(key, culture));
        var panel = new ImportReviewPanel { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = panel };

        try
        {
            window.Show();
            model.ApplyToAll = true;
            window.UpdateLayout();
            Assert.Equal(5, model.VisibleRows.Count);
            var search = panel.FindControl<TextBox>("ReviewSearch")!;
            var header = panel.FindControl<ScrollViewer>("ReviewHeaderScroll")!;
            var choice = Assert.Single(panel.GetVisualDescendants().OfType<ComboBox>(), box => box.Classes.Contains("review-bulk-action"));
            var list = Assert.Single(panel.GetVisualDescendants().OfType<ListBox>(), item => item.IsEffectivelyVisible);
            var listScroll = Assert.Single(list.GetVisualDescendants().OfType<ScrollViewer>());
            var warning = Assert.Single(panel.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("import-review-status"));

            Assert.InRange(search.Bounds.Height, 32, 38);
            Assert.InRange(header.Bounds.Height, 1, 140);
            Assert.True(list.Bounds.Height >= 120, $"Account list height was {list.Bounds.Height} at {width}×{height}.");
            Assert.True(listScroll.Extent.Height > listScroll.Viewport.Height);
            Assert.True(choice.TranslatePoint(new Point(0, choice.Bounds.Height), panel)!.Value.Y <= list.TranslatePoint(default, panel)!.Value.Y);
            Assert.True(list.TranslatePoint(new Point(0, list.Bounds.Height), panel)!.Value.Y <= warning.TranslatePoint(default, panel)!.Value.Y);
            list.ScrollIntoView(4);
            window.UpdateLayout();
            Assert.True(listScroll.Offset.Y > 0);
            Assert.False(model.ImportCommand.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 1000)]
    [InlineData(true, 320)]
    [InlineData(true, 360)]
    [InlineData(true, 430)]
    public void LongLocalizedConflictHeading_RemainsReadableWithinItsColumnOrCard(bool mobile, int width)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 1, ImportConflictStrategy.SkipExisting)
        {
            Entries = [new("Incoming", "other", "SHA1", 6, 30) { Existing = new("Existing", "user", "SHA1", 6, 30) }],
            ChangedConflicts = [new(0, "Existing", "user", "Incoming", "other", true, true, false, false)]
        }, null, "CSV", "synthetic.csv", key => catalog.Get(key, CultureInfo.GetCultureInfo("de")));
        UserControl panel = mobile ? new ImportReviewMobilePage() : new ImportReviewPanel();
        panel.DataContext = model;
        var window = new Window { Width = width, Height = 800, Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();
            var heading = Assert.Single(panel.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == "Unterschiedliche Aussteller- und Kontonamen");
            Assert.True(heading.Bounds.Width > 0);
            Assert.Equal(TextWrapping.Wrap, heading.TextWrapping);
            var unwrapped = new TextBlock
            {
                Text = heading.Text, FontFamily = heading.FontFamily, FontSize = heading.FontSize,
                FontWeight = heading.FontWeight, FontStyle = heading.FontStyle, FontStretch = heading.FontStretch,
                TextWrapping = TextWrapping.NoWrap
            };
            unwrapped.Measure(Size.Infinity);
            // Native font metrics differ: require multiple lines only when the text cannot fit.
            if (unwrapped.DesiredSize.Width > heading.Bounds.Width + 1)
                Assert.True(heading.TextLayout.TextLines.Count > 1);
            Assert.All(heading.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
            Assert.True(heading.TextLayout.Height <= heading.Bounds.Height + 1);
            // Wrapped trailing spaces can exceed the column without painting visible glyphs.
            Assert.True(heading.TextLayout.Width <= heading.Bounds.Width + 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 1240, 800, false)]
    [InlineData(false, 430, 540, true)]
    [InlineData(true, 360, 640, false)]
    [InlineData(true, 430, 800, true)]
    public void BulkResolution_IsContextualAndRequiresAnExplicitChoice(bool mobile, int width, int height, bool dark)
    {
        var entry = new AccountImportEntryPreview("Demo", "alice", "SHA1", 6, 30);
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(3, 2, ImportConflictStrategy.SkipExisting)
        {
            NewCount = 1,
            UnchangedCount = 1,
            Entries = [entry with { Existing = entry }, entry with { Existing = entry }, new("Ready", "bob", "SHA1", 6, 30)],
            ChangedConflicts = [new(1, "Demo", "alice", "Demo", "alice", false, false, true, false)]
        }, null, "QR", "QR", key => catalog.Get(key, CultureInfo.GetCultureInfo("en")));
        UserControl panel = mobile ? new ImportReviewMobilePage() : new ImportReviewPanel();
        panel.DataContext = model;
        var window = new Window { Width = width, Height = height, Content = panel,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            ToggleButton Toggle() => panel.GetVisualDescendants().OfType<ToggleButton>()
                .Single(box => box is CheckBox or ToggleSwitch && ReferenceEquals(box.DataContext, model));
            ComboBox BulkBox() => panel.GetVisualDescendants().OfType<ComboBox>()
                .Single(box => box.Classes.Contains("review-bulk-action"));
            Panel WithClass(string name) => panel.GetVisualDescendants().OfType<Panel>()
                .Single(control => control.Classes.Contains(name));
            var import = panel.GetVisualDescendants().OfType<Button>().Single(button => ReferenceEquals(button.Command, model.ImportCommand));
            var needsReview = model.SelectedCategory;
            model.FilterCommand.Execute(model.Categories.Single(category => category.IsReady));
            window.UpdateLayout();
            Assert.False(import.IsEffectivelyEnabled);
            var status = Assert.Single(panel.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("import-review-status"));
            var hintLabel = Assert.Single(status.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == model.ReviewStatus);
            var warningIcon = Assert.Single(status.GetVisualDescendants().OfType<SymbolIcon>());
            Assert.Contains("unresolved", status.Classes);
            Assert.True(warningIcon.IsEffectivelyVisible);
            Assert.Equal(FontWeight.SemiBold, hintLabel.FontWeight);
            Assert.True(window.TryFindResource("BrushImportWarningBackground", window.ActualThemeVariant, out var warningBackground));
            Assert.Same(warningBackground, status.Background);
            Assert.Contains(model.ConflictsText, model.ReviewStatus);
            model.FilterCommand.Execute(needsReview);
            window.UpdateLayout();
            Assert.True(Toggle().IsEffectivelyVisible);
            Assert.False(BulkBox().IsEffectivelyVisible);
            Assert.False(WithClass("review-bulk-hint").IsEffectivelyVisible);

            Toggle().IsChecked = true;
            window.UpdateLayout();
            Assert.True(model.ApplyToAll);
            Assert.True(BulkBox().IsEffectivelyVisible);
            var hint = WithClass("review-bulk-hint");
            Assert.True(hint.IsEffectivelyVisible);
            var hintText = Assert.Single(hint.Children.OfType<TextBlock>());
            Assert.Equal(model.BulkHintText, hintText.Text);
            Assert.True(window.TryFindResource("BrushAccentForeground", window.ActualThemeVariant, out var accent));
            Assert.Same(accent, hintText.Foreground);
            Assert.Same(hintText.Foreground, Assert.Single(hint.Children.OfType<SymbolIcon>()).Foreground);
            Assert.True(hintText.TextLayout.Height <= hintText.Bounds.Height + 1);
            Assert.All(hintText.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
            Assert.False(import.IsEffectivelyEnabled);

            BulkBox().SelectedItem = model.Actions.Single(action => action.Action == AccountImportConflictAction.Skip);
            window.UpdateLayout();
            Assert.True(import.IsEffectivelyEnabled);
            Assert.DoesNotContain("unresolved", status.Classes);
            Assert.False(warningIcon.IsEffectivelyVisible);
            Assert.Equal("Import 1 account", model.ImportText);
            var conflict = Assert.Single(model.Rows, row => row.IsConflict);
            conflict.IsReplace = true;
            foreach (var category in model.Categories.Where(category => !category.IsConflict))
            {
                model.FilterCommand.Execute(category);
                window.UpdateLayout();
                var bulk = WithClass("review-bulk");
                Assert.False(bulk.IsVisible);
                Assert.Equal(0, bulk.DesiredSize.Height);
                Assert.False(BulkBox().IsEffectivelyVisible);
                Assert.False(WithClass("review-bulk-hint").IsEffectivelyVisible);
            }
            model.FilterCommand.Execute(needsReview);
            window.UpdateLayout();
            Assert.True(Toggle().IsChecked);
            Assert.True(BulkBox().IsEffectivelyVisible);
            Assert.Same(model.BulkAction, BulkBox().SelectedItem);
            Assert.True(conflict.IsReplace);
            Assert.Equal("Import 2 accounts", model.ImportText);
            Assert.True(import.IsEffectivelyEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NativeBody_ReplacesFallbackScrollerAndKeepsSharedFooterAndReviewState()
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 0, ImportConflictStrategy.SkipExisting)
            { NewCount = 1, Entries = [new("Demo", "alice", "SHA1", 6, 30)] }, null, "2FAS", "export.2fas",
            key => catalog.Get(key, CultureInfo.GetCultureInfo("en")));
        var page = new ImportReviewMobilePage { DataContext = model };
        var nativeBody = new Border();
        page.UseNativeList(nativeBody);
        var window = new Window { Width = 360, Height = 640, Content = page };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.False(page.FindControl<ScrollViewer>("ReviewPageScroll")!.IsVisible);
            Assert.Null(page.FindControl<ItemsControl>("ReviewItems")!.ItemsSource);
            Assert.Same(nativeBody, page.FindControl<ContentControl>("NativeReviewPresenter")!.Content);
            Assert.True(nativeBody.Bounds.Height >= 480);
            Assert.Same(model, nativeBody.DataContext);
            var footerButtons = page.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();
            Assert.Equal(2, footerButtons.Length);
            Assert.Contains(footerButtons, button => ReferenceEquals(button.Command, model.BackCommand));
            Assert.Contains(footerButtons, button => ReferenceEquals(button.Command, model.ImportCommand));
            Assert.DoesNotContain(page.GetVisualDescendants(), control => control is ImportReviewAccountCard);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, "en")]
    [InlineData(true, "de")]
    [InlineData(false, "fr")]
    [InlineData(true, "es")]
    public void DesktopButtons_AreCompactAndCenterTheirLabels(bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 0, ImportConflictStrategy.SkipExisting)
        { NewCount = 1, Entries = [new("Demo", "alice", "SHA1", 6, 30)] }, null, "2FAS", "export.2fas",
            key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var panel = new ImportReviewPanel { DataContext = model };
        var window = new Window { Width = 1240, Height = 800, Content = panel,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var buttons = panel.GetVisualDescendants().OfType<Button>().Where(button =>
                button.Classes.Contains("review-category") ||
                ReferenceEquals(button.Command, model.BackCommand) || ReferenceEquals(button.Command, model.CancelCommand) ||
                ReferenceEquals(button.Command, model.ImportCommand)).ToArray();
            Assert.Equal(9, buttons.Length);
            foreach (var button in buttons)
            {
                Assert.InRange(button.Bounds.Height, 44, 80);
                Assert.InRange(button.Bounds.Width, 40, 220);
                Assert.Equal(global::Avalonia.Layout.HorizontalAlignment.Center, button.HorizontalContentAlignment);
                Assert.Equal(global::Avalonia.Layout.VerticalAlignment.Center, button.VerticalContentAlignment);
                var presenter = button.GetVisualDescendants().OfType<ContentPresenter>()
                    .Single(item => ReferenceEquals(item.TemplatedParent, button) && item.Name == "PART_ContentPresenter");
                Assert.Equal(global::Avalonia.Layout.HorizontalAlignment.Center, presenter.HorizontalContentAlignment);
                Assert.Equal(global::Avalonia.Layout.VerticalAlignment.Center, presenter.VerticalContentAlignment);
            }
            var actions = panel.GetVisualDescendants().OfType<StackPanel>().Single(stack => stack.Classes.Contains("review-footer-actions"));
            Assert.True(actions.Bounds.Width < 500);
            var position = actions.TranslatePoint(default, panel)!.Value;
            Assert.InRange(Math.Abs(position.X + actions.Bounds.Width - (panel.Bounds.Width - 16)), 0, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 540, 3)]
    [InlineData(1240, 800, 6)]
    public void SummaryTiles_FilterResultsWithPointerAndKeyboard(int width, int height, int columns)
    {
        var catalog = new AvaloniaStringCatalog();
        var entry = new AccountImportEntryPreview("Demo", "alice", "SHA1", 6, 30);
        var model = new ImportReviewViewModel(new(2, 2, ImportConflictStrategy.SkipExisting)
        {
            UnchangedCount = 1,
            Entries = [entry with { Existing = entry }, entry with { Existing = entry }],
            ChangedConflicts = [new(1, "Demo", "alice", "Demo", "alice", false, false, true, false)]
        }, null, "QR", "QR", key => catalog.Get(key, CultureInfo.GetCultureInfo("en")));
        var panel = new ImportReviewPanel { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();
            var tiles = panel.GetVisualDescendants().OfType<Button>()
                .Where(button => button.Classes.Contains("review-category")).ToArray();
            Assert.Equal(6, tiles.Length);
            Assert.Equal(columns, tiles.Count(tile => tile.TranslatePoint(default, panel)!.Value.Y ==
                tiles[0].TranslatePoint(default, panel)!.Value.Y));
            Assert.DoesNotContain(panel.GetVisualDescendants().OfType<ComboBox>(), box => ReferenceEquals(box.ItemsSource, model.Categories));
            Assert.Contains(panel.GetVisualDescendants().OfType<ListBox>(), list => list.IsEffectivelyVisible && list.Bounds.Height > 0);

            Button Tile(ImportReviewCategory category) => tiles.Single(tile =>
                tile.DataContext is ImportReviewViewModel.CategoryOption option && option.Category == category);
            void AssertFilter(ImportReviewCategory category, int count)
            {
                window.UpdateLayout();
                Assert.Equal(category, model.SelectedCategory!.Category);
                Assert.Equal(count, model.VisibleRows.Count);
                Assert.Same(Tile(category), Assert.Single(tiles, tile => tile.Classes.Contains("selected")));
            }

            var duplicateTile = Tile(ImportReviewCategory.Duplicates);
            var point = duplicateTile.TranslatePoint(new Point(duplicateTile.Bounds.Width / 2, duplicateTile.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            AssertFilter(ImportReviewCategory.Duplicates, 1);

            var conflictTile = Tile(ImportReviewCategory.Conflicts);
            Assert.True(conflictTile.Focus());
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            AssertFilter(ImportReviewCategory.Conflicts, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(280, 1, false, "en")]
    [InlineData(360, 2, true, "fr")]
    [InlineData(430, 2, false, "de")]
    public void ComparisonCard_ReflowsAndHighlightsOnlyChangedValues(int width, int columns, bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 1, ImportConflictStrategy.SkipExisting)
        {
            Entries = [new("Incoming", "user", "SHA1", 6, 10) { ImportIndex = 0, Existing = new("Earlier", "user", "SHA1", 6, 30), ExistingIsFromExport = true }],
            ChangedConflicts = [new(0, "Earlier", "user", "Incoming", "user", true, false, false, true)]
        }, null, "Aegis", "synthetic.json", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var row = Assert.Single(model.Rows);
        var card = new ImportReviewAccountCard { DataContext = row };
        var window = new Window { Width = width, Height = 600, Content = new ScrollViewer { Content = card, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show(); window.UpdateLayout();
            var texts = card.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).ToArray();
            Assert.Single(texts, text => text.Text == row.ExistingText);
            Assert.Single(texts, text => text.Text == row.IncomingText);
            Assert.Contains(texts, text => text.Text == row.ExistingComparison!.Identity);
            Assert.Contains(texts, text => text.Text == row.ReplaceHelp);
            Assert.Contains(texts, text => text.Text == row.SkipHelp);
            var comparison = Assert.Single(card.GetVisualDescendants().OfType<Grid>(),
                grid => grid.Classes.Contains("review-comparison"));
            var sides = comparison.Children.OfType<ContentControl>().ToArray();
            Assert.Equal(2, sides.Length);
            if (columns == 1)
            {
                Assert.Equal(sides[0].Bounds.X, sides[1].Bounds.X);
                Assert.True(sides[1].Bounds.Y >= sides[0].Bounds.Bottom);
            }
            else
            {
                Assert.Equal(sides[0].Bounds.Y, sides[1].Bounds.Y);
                Assert.True(sides[1].Bounds.X >= sides[0].Bounds.Right);
            }
            var values = comparison.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("review-value")).ToArray();
            Assert.Equal(6, values.Length);
            var changed = values.Where(border => border.Classes.Contains("changed")).ToArray();
            Assert.Equal(2, changed.Length);
            Assert.All(changed, border => Assert.Equal(FontWeight.Bold, Assert.IsType<TextBlock>(border.Child).FontWeight));
            Assert.NotEqual(Assert.IsAssignableFrom<ISolidColorBrush>(Assert.IsType<TextBlock>(changed[0].Child).Foreground).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(Assert.IsType<TextBlock>(changed[1].Child).Foreground).Color);
            Assert.All(values.Select(border => Assert.IsType<TextBlock>(border.Child)), text =>
                Assert.All(text.TextLayout.TextLines, line => Assert.False(line.HasCollapsed)));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MobileCards_UseEqualHeaderWidthsAndNoSelectableOrPressedRowBackground(bool dark)
    {
        var catalog = new AvaloniaStringCatalog();
        var entries = new[] { "GitHub", "A much longer issuer name", "OTP Harbor" }
            .Select((issuer, index) => new AccountImportEntryPreview(issuer, index == 0 ? string.Empty : "account@example.test", "SHA1", 6, 30)
            { ImportIndex = index, Existing = new(issuer, index == 0 ? string.Empty : "account@example.test", "SHA1", 6, 30) }).ToArray();
        var model = new ImportReviewViewModel(new(3, 3, ImportConflictStrategy.SkipExisting)
        { Entries = entries, UnchangedCount = 3 }, null, "2FAS", "export.2fas", key => catalog.Get(key, CultureInfo.GetCultureInfo("en")));
        var page = new ImportReviewMobilePage { DataContext = model };
        var window = new Window { Width = 430, Height = 1400, Content = page,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var cards = page.GetVisualDescendants().OfType<ImportReviewAccountCard>().ToArray();
            Assert.Equal(3, cards.Length);
            var headers = cards.Select(card => card.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "ExpanderHeader")).ToArray();
            Assert.All(headers, header => Assert.True(header.Bounds.Width > 300));
            Assert.All(headers, header => Assert.InRange(Math.Abs(header.Bounds.Width - headers[0].Bounds.Width), 0, 1));
            Assert.DoesNotContain(page.GetVisualDescendants(), control => control is ListBoxItem);
            var card = cards[0];
            var container = card.FindAncestorOfType<ContentPresenter>()!;
            var background = container.Background;
            var location = card.TranslatePoint(new Point(4, 4), window)!.Value;
            using var finger = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, true);
            card.RaiseEvent(new PointerPressedEventArgs(card, finger, window, location, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
            window.UpdateLayout();
            Assert.Same(background, container.Background);
            Assert.True(container.Background is null || container.Background is ISolidColorBrush { Color.A: 0 });
            card.RaiseEvent(new PointerReleasedEventArgs(card, finger, window, location, 2,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            finger.Capture(null);
            var header = headers[0];
            var headerBorder = header.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "ToggleButtonBackground");
            var headerColor = Assert.IsAssignableFrom<ISolidColorBrush>(headerBorder.Background).Color;
            location = header.TranslatePoint(new Point(10, 10), window)!.Value;
            header.RaiseEvent(new PointerPressedEventArgs(header, finger, window, location, 3,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
            window.UpdateLayout();
            Assert.True(header.IsPressed);
            Assert.Equal(headerColor, Assert.IsAssignableFrom<ISolidColorBrush>(headerBorder.Background).Color);
            header.RaiseEvent(new PointerReleasedEventArgs(header, finger, window, location, 4,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            finger.Capture(null);
            Assert.False(header.IsPressed);
            window.MouseMove(location);
            window.MouseDown(location, MouseButton.Left);
            window.MouseUp(location, MouseButton.Left);
            window.UpdateLayout();
            Assert.True(model.Rows[0].IsExpanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, false)]
    [InlineData(430, true)]
    public void MobilePage_LongMixedHeightList_ScrollsIncrementallyWithBoundedRealizationAndKeepsDecisions(int width, bool dark)
    {
        var catalog = new AvaloniaStringCatalog();
        var entries = Enumerable.Range(0, 300).Select(index =>
            new AccountImportEntryPreview($"Issuer {index}", index % 2 == 0 ? "account@example.test" : "an-account-with-a-long-name@example.test", "SHA1", 6, 30)
            { ImportIndex = index, Existing = index % 3 == 0 ? new($"Issuer {index}", "account@example.test", "SHA1", 6, 30) : null }).ToArray();
        var model = new ImportReviewViewModel(new(300, 100, ImportConflictStrategy.SkipExisting)
        {
            Entries = entries,
            ChangedConflicts = [new(0, "Issuer 0", "account@example.test", "Issuer 0", "account@example.test", false, false, true, true)]
        }, null, "Aegis", "export.json", key => catalog.Get(key, CultureInfo.GetCultureInfo("en")));
        model.SelectedCategory = model.Categories.Single(category => category.Category == ImportReviewCategory.All);
        model.Rows[0].IsKeepBoth = true;
        foreach (var row in model.Rows.Where(row => row.ImportIndex % 11 == 0)) row.IsExpanded = true;
        var collectionChanges = 0;
        model.MobileItems.CollectionChanged += (_, _) => collectionChanges++;
        var page = new ImportReviewMobilePage { DataContext = model };
        var window = new Window { Width = width, Height = 760, Content = page,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var scroll = page.FindControl<ScrollViewer>("ReviewPageScroll")!;
            var items = page.FindControl<ItemsControl>("ReviewItems")!;
            Assert.True(Assert.IsType<VirtualizingStackPanel>(items.ItemsPanelRoot).CacheLength > 0);
            foreach (var target in Enumerable.Range(0, 126).Select(step => step * 24)
                         .Concat(Enumerable.Range(0, 126).Reverse().Select(step => step * 24)))
            {
                var anchor = page.GetVisualDescendants().OfType<ImportReviewAccountCard>().FirstOrDefault(card =>
                    card.IsEffectivelyVisible && card.TranslatePoint(new Point(0, card.Bounds.Height / 2), scroll) is { Y: >= 24 } point
                    && point.Y < scroll.Viewport.Height - 24);
                var anchorRow = anchor?.DataContext;
                var before = anchor?.TranslatePoint(default, scroll);
                var delta = target - scroll.Offset.Y;
                scroll.Offset = new Vector(0, target);
                window.UpdateLayout();
                Assert.InRange(Math.Abs(scroll.Offset.Y - target), 0, 1);
                if (anchor is not null && before is { } position)
                {
                    Assert.True(anchor.IsEffectivelyVisible);
                    Assert.Same(anchorRow, anchor.DataContext);
                    var after = anchor.TranslatePoint(default, scroll)!.Value;
                    Assert.InRange(Math.Abs(after.Y - (position.Y - delta)), 0, 1);
                }
                var realizedCards = page.GetVisualDescendants().OfType<ImportReviewAccountCard>().Count(card => card.IsEffectivelyVisible);
                Assert.InRange(realizedCards, 1, 35);
            }
            Assert.Equal(0, collectionChanges);
            Assert.True(model.Rows[0].IsKeepBoth);
            Assert.True(model.Rows[0].IsExpanded);
            Assert.False(model.Rows[1].IsExpanded);
            Assert.DoesNotContain(page.GetVisualDescendants(), control => control is ListBoxItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, false, "en")]
    [InlineData(430, true, "de")]
    [InlineData(360, false, "de")]
    [InlineData(360, false, "zh-Hans")]
    [InlineData(360, true, "fr")]
    [InlineData(430, false, "es")]
    public void MobilePage_SummaryTilesFilterWithSingleSelectionAndNoCategoryDropdown(int width, bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(3, 2, ImportConflictStrategy.SkipExisting)
        {
            NewCount = 1, UnchangedCount = 1,
            Entries = [new("New", "alice", "SHA1", 6, 30) { ImportIndex = 0 },
                new("Conflict", "bob", "SHA512", 8, 60) { ImportIndex = 1, Existing = new("Conflict", "bob", "SHA1", 6, 30) },
                new("Duplicate", "carol", "SHA1", 6, 30) { ImportIndex = 2, Existing = new("Duplicate", "carol", "SHA1", 6, 30) }],
            ChangedConflicts = [new(1, "Conflict", "bob", "Conflict", "bob", false, false, true, true)]
        }, null, "2FAS", "export.2fas", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var page = new ImportReviewMobilePage { DataContext = model };
        var window = new Window { Width = width, Height = 1000, Content = page,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            Button[] Tiles() => page.GetVisualDescendants().OfType<Button>()
                .Where(button => button.Classes.Contains("review-filter-tile")).ToArray();
            Assert.Equal(6, Tiles().Length);
            LocalizedButtonAssertions.Check(page, language);
            Assert.Equal(width == 360 ? 2 : 3, Tiles().Count(tile => tile.TranslatePoint(default, page)!.Value.Y ==
                Tiles()[0].TranslatePoint(default, page)!.Value.Y));
            Assert.Equal(ImportReviewCategory.Conflicts, model.SelectedCategory.Category);
            Assert.Same(model.SelectedCategory, Assert.Single(Tiles(), tile => tile.Classes.Contains("selected")).DataContext);
            Assert.DoesNotContain(page.GetVisualDescendants().OfType<ComboBox>(), box => ReferenceEquals(box.ItemsSource, model.Categories));
            foreach (var category in model.Categories)
            {
                var tile = Assert.Single(Tiles(), button => ReferenceEquals(button.DataContext, category));
                Assert.True(tile.Bounds.Height >= 44);
                Assert.True(Math.Abs(tile.Bounds.Width - Tiles()[0].Bounds.Width) <= 1);
                tile.BringIntoView();
                window.UpdateLayout();
                var point = tile.TranslatePoint(new Point(tile.Bounds.Width / 2, tile.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.UpdateLayout();
                Assert.Same(category, model.SelectedCategory);
                Assert.Same(category, Assert.Single(Tiles(), button => button.Classes.Contains("selected")).DataContext);
            }
            Assert.Empty(model.VisibleRows);
            Assert.True(model.HasNoResults);
            Assert.Equal(3, model.TotalCount);
            Assert.Equal(1, model.UnresolvedCount);
            Assert.False(model.CanImport);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 640, false, "en")]
    [InlineData(430, 760, true, "de")]
    [InlineData(360, 480, false, "fr")]
    public void MobilePage_ScrollsSummaryWithAccountsAndKeepsActionsAndSearchStable(int width, int height, bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(2, 1, ImportConflictStrategy.SkipExisting)
        {
            NewCount = 1,
            Entries = [new("New", "alice", "SHA1", 6, 30) { ImportIndex = 0 },
                new("Conflict", "bob", "SHA512", 8, 60) { ImportIndex = 1, Existing = new("Conflict", "bob", "SHA1", 6, 30) }],
            ChangedConflicts = [new(1, "Conflict", "bob", "Conflict", "bob", false, false, true, true)]
        }, null, "Bitwarden", "external.json", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var page = new ImportReviewMobilePage { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = page, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var scroll = page.FindControl<ScrollViewer>("ReviewPageScroll")!;
            Assert.True(scroll.Bounds.Height >= height - 150);
            var search = page.GetVisualDescendants().OfType<TextBox>().Single(box => box.PlaceholderText == model.SearchText);
            search.Text = "bob";
            window.UpdateLayout();
            Assert.Single(model.VisibleRows);
            Assert.Same(search, page.GetVisualDescendants().OfType<TextBox>().Single(box => box.PlaceholderText == model.SearchText));
            scroll.Offset = new Vector(0, 200);
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y >= 100);
            foreach (var command in new[] { model.BackCommand, model.ImportCommand })
            {
                var button = page.GetVisualDescendants().OfType<Button>().Single(button => ReferenceEquals(button.Command, command));
                var position = button.TranslatePoint(default, page)!.Value;
                Assert.True(button.Bounds.Height >= 44);
                Assert.True(position.Y >= 0 && position.Y + button.Bounds.Height <= height + 1);
                Assert.True(position.X >= 0 && position.X + button.Bounds.Width <= width + 1);
            }
            Assert.False(model.CanImport);
            model.Rows[1].IsReplace = true;
            Assert.True(model.CanImport);
            Assert.Equal(2, model.ImportCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(360, 740, false, "de")]
    [InlineData(430, 700, true, "fr")]
    [InlineData(760, 580, true, "es")]
    [InlineData(1240, 760, false, "en")]
    [InlineData(360, 540, true, "de")]
    [InlineData(1240, 480, true, "en")]
    public void Review_ReflowsToCardsAndKeepsImportAndBackVisible(int width, int height, bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 1, ImportConflictStrategy.SkipExisting)
        {
            Entries = [new("An issuer with a long name", "alice@example.test", "SHA512", 8, 60)
                { ImportIndex = 0, Existing = new("An issuer with a long name", "alice@example.test", "SHA1", 6, 30) }],
            ChangedConflicts = [new(0, "Issuer", "alice", "Issuer", "alice", false, false, true, true)]
        }, null, "Bitwarden Authenticator", "external-export.json", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var panel = new ImportReviewPanel { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = panel,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show();
            window.UpdateLayout();
            var table = panel.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("review-table"));
            var cards = panel.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("review-cards"));
            Assert.Equal(width >= 900, table.IsVisible);
            Assert.Equal(width < 900, cards.IsVisible);
            Assert.True((width < 900 ? cards : table).Bounds.Height >= 80);
            foreach (var command in new[] { model.ImportCommand, model.BackCommand })
            {
                var button = panel.GetVisualDescendants().OfType<Button>().First(button => ReferenceEquals(button.Command, command) && button.IsVisible);
                var bounds = button.Bounds;
                Assert.True(bounds.Height >= 44);
                var point = button.TranslatePoint(new Point(0, 0), panel)!.Value;
                Assert.True(point.X >= 0 && point.X + bounds.Width <= width + 1);
                Assert.True(point.Y >= 0 && point.Y + bounds.Height <= height + 1);
            }
            Assert.DoesNotContain(panel.GetVisualDescendants().OfType<ScrollViewer>(), scroll =>
                scroll.FindAncestorOfType<ListBox>() is not null && scroll.Extent.Width > scroll.Viewport.Width + 1 && scroll.IsEffectivelyVisible);
            Assert.False(model.CanImport);
            model.Rows[0].IsKeepBoth = true;
            window.UpdateLayout();
            Assert.True(model.CanImport);
        }
        finally { window.Close(); }
    }
}
