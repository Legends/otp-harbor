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
    [InlineData(false)]
    [InlineData(true)]
    public void BulkSelection_IsDisabledForDuplicatesAndEnabledForVisibleConflicts(bool mobile)
    {
        var entry = new AccountImportEntryPreview("Demo", "alice", "SHA1", 6, 30);
        var model = new ImportReviewViewModel(new(2, 2, ImportConflictStrategy.SkipExisting)
        {
            UnchangedCount = 1,
            Entries = [entry with { Existing = entry }, entry with { Existing = entry }],
            ChangedConflicts = [new(1, "Demo", "alice", "Demo", "alice", false, false, true, false)]
        }, null, "QR", "QR", key => new AvaloniaStringCatalog().Get(key, CultureInfo.GetCultureInfo("en")));
        model.SelectedCategory = model.Categories.Single(category => category.Category == ImportReviewCategory.Duplicates);
        UserControl panel = mobile ? new ImportReviewMobilePage() : new ImportReviewPanel();
        panel.DataContext = model;
        var window = new Window { Width = mobile ? 390 : 1240, Height = 800, Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();
            global::Avalonia.Controls.Primitives.ToggleButton SelectBox() => panel.GetVisualDescendants()
                .OfType<global::Avalonia.Controls.Primitives.ToggleButton>()
                .Single(box => box is CheckBox or ToggleSwitch && ReferenceEquals(box.DataContext, model));
            ComboBox BulkBox() => panel.GetVisualDescendants().OfType<ComboBox>().Single(box => ReferenceEquals(box.DataContext, model) && ReferenceEquals(box.ItemsSource, model.Actions));
            Assert.False(SelectBox().IsEnabled);
            if (mobile)
            {
                Assert.IsType<ToggleSwitch>(SelectBox());
                Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == model.SelectionText);
            }
            Assert.False(SelectBox().IsChecked);
            Assert.False(BulkBox().IsEnabled);
            model.SelectedCategory = model.Categories.Single(category => category.Category == ImportReviewCategory.Conflicts);
            window.UpdateLayout();
            Assert.True(SelectBox().IsEnabled);
            model.AllVisibleSelected = true;
            window.UpdateLayout();
            Assert.True(SelectBox().IsChecked);
            Assert.True(BulkBox().IsEnabled);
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
            var bulk = panel.GetVisualDescendants().OfType<ComboBox>().Single(combo => combo.Classes.Contains("review-bulk-action"));
            Assert.InRange(bulk.Bounds.Width, 60, 240);
            Assert.Equal(global::Avalonia.Layout.HorizontalAlignment.Right, bulk.HorizontalAlignment);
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
    [InlineData(false, "en")]
    [InlineData(true, "fr")]
    public void ComparisonCard_SeparatesAccountsAndShowsEarlierHeadingOnlyOnce(bool dark, string language)
    {
        var catalog = new AvaloniaStringCatalog();
        var model = new ImportReviewViewModel(new(1, 1, ImportConflictStrategy.SkipExisting)
        {
            Entries = [new("Incoming", "user", "SHA1", 6, 10) { ImportIndex = 0, Existing = new("Earlier", "user", "SHA1", 6, 30), ExistingIsFromExport = true }],
            ChangedConflicts = [new(0, "Earlier", "user", "Incoming", "user", true, false, false, true)]
        }, null, "Aegis", "synthetic.json", key => catalog.Get(key, CultureInfo.GetCultureInfo(language)));
        var row = Assert.Single(model.Rows);
        var card = new ImportReviewAccountCard { DataContext = row };
        var window = new Window { Width = 360, Height = 800, Content = new ScrollViewer { Content = card }, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        try
        {
            window.Show(); window.UpdateLayout();
            var texts = card.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Single(texts, text => text.Text == row.ExistingText);
            var existing = Assert.Single(texts, text => text.Text == row.ExistingDetails);
            var incomingTitle = Assert.Single(texts, text => text.Text == row.IncomingText);
            Assert.NotEqual(Assert.IsAssignableFrom<ISolidColorBrush>(existing.Foreground).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(incomingTitle.Foreground).Color);
            Assert.Contains(card.GetVisualDescendants().OfType<Border>(), border => border.Height == 1 && border.Bounds.Width > 200);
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
