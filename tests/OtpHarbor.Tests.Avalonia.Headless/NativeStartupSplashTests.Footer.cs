using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Mobile.Views;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Models;
using IconPath = global::Avalonia.Controls.Shapes.Path;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(360, 580, 12)]
    [InlineData(430, 680, 20)]
    public async Task AccountList_TouchesFooterDividerAndSettingsKeepTheirInsets(int width, int height, int inset)
    {
        var context = CreateContext();
        await context.Model.InitializeAsync();
        var view = CreateView(context.Model);
        view.UseNativeAccountList(new Border { MinHeight = height });
        view.NotifyNativeAccountListRendered();
        var window = new Window { Width = width, Height = height, Content = view };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var scroll = view.FindControl<ScrollViewer>("MainScrollViewer")!;
            var list = view.FindControl<ContentControl>("NativeAccountListPresenter")!;
            var footer = view.FindControl<Border>("AccountCountFooter")!;
            var content = view.FindControl<Grid>("MobileMainContent")!;
            Assert.True(list.IsVisible);
            Assert.True(footer.IsVisible);
            Assert.Equal(new Thickness(inset, inset, inset, 0), content.Margin);
            Assert.Equal(new Thickness(0, 1, 0, 0), footer.BorderThickness);
            var badge = Assert.Single(footer.GetVisualDescendants().OfType<Border>(),
                border => border.Classes.Contains("account-status-badge"));
            var check = Assert.IsType<IconPath>(badge.Child);
            Assert.Equal(new Rect(0, 0, 16, 12), check.Data!.Bounds);
            var iconCenter = check.TranslatePoint(new Point(check.Bounds.Width / 2, check.Bounds.Height / 2), badge)!.Value;
            Assert.Equal(badge.Bounds.Width / 2, iconCenter.X, 2);
            Assert.Equal(badge.Bounds.Height / 2, iconCenter.Y, 2);
            scroll.ScrollToEnd();
            window.UpdateLayout();
            var listBottom = list.TranslatePoint(new Point(0, list.Bounds.Height), window)!.Value.Y;
            var footerTop = footer.TranslatePoint(default, window)!.Value.Y;
            Assert.InRange(listBottom - footerTop, -1, 1);

            await context.Model.ShowSettingsAsync();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Thickness(inset), content.Margin);
            Assert.False(footer.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(320, "1234 5678", 18, 60)]
    [InlineData(390, "123 456", 7, 30)]
    public async Task MobileAccountRow_CountdownTracksTheCodePeriod(int width, string code, int seconds, int period)
    {
        var context = CreateContext();
        context.Snapshots.Setup(service => service.LoadAsync()).ReturnsAsync(Result.Ok(new AccountListSnapshot(
            [new AccountListSnapshotItem(Guid.NewGuid(), "Example", "Account", period, false, [],
                new TotpGenerationResult(code.Replace(" ", string.Empty), seconds, period))], new HashSet<Guid>())));
        await context.Model.InitializeAsync();
        var view = CreateView(context.Model);
        var account = Assert.Single(context.Model.Accounts);
        var list = view.FindControl<ListBox>("AccountList")!;
        var row = list.ItemTemplate!.Build(account)!;
        row.DataContext = account;
        var window = new Window { Width = width, Height = 120, Content = row };
        try
        {
            window.Show();
            window.UpdateLayout();
            var ring = Assert.Single(row.GetVisualDescendants().OfType<CountdownRing>());
            Assert.True(ring.IsEffectivelyVisible);
            Assert.Equal(period, ring.Maximum);
            Assert.Equal(seconds, ring.Value);
            Assert.Equal(seconds <= 10, ring.IsExpiring);
            Assert.Equal(seconds.ToString(), Assert.Single(ring.GetVisualParent()!.GetVisualChildren().OfType<TextBlock>()).Text);
            var token = Assert.Single(row.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == code);
            Assert.True(token.TextLayout.Width <= token.Bounds.Width + 1);
            var favorite = Assert.Single(row.GetVisualDescendants().OfType<Button>(), button => button.Name == "AccountFavoriteButton");
            var starTopLeft = favorite.TranslatePoint(default, row)!.Value;
            var ringTopLeft = ring.TranslatePoint(default, row)!.Value;
            var codeTopLeft = token.TranslatePoint(default, row)!.Value;
            Assert.True(starTopLeft.X + favorite.Bounds.Width <= ringTopLeft.X);
            Assert.True(ringTopLeft.X + ring.Bounds.Width <= codeTopLeft.X);
            Assert.InRange((starTopLeft.Y + favorite.Bounds.Height / 2) - (ringTopLeft.Y + ring.Bounds.Height / 2), -1, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(320, true, 18, "de-DE", "Nächster Code", "•••• ••••")]
    [InlineData(390, true, 8, "en-US", "Next", "8765 4321")]
    [InlineData(390, false, 18, "en-US", "Next", null)]
    [InlineData(320, false, 8, "en-US", "Next", null)]
    public async Task MobileAccountRow_ExpandedLayoutPlacesCodesBelowTheHeader(
        int width, bool showNextToken, int seconds, string culture, string nextLabel, string? visibleNextToken)
    {
        var preference = new Mock<IMobileAccountLayoutPreference>();
        preference.Setup(value => value.ReadExpandedAsync()).ReturnsAsync(true);
        var context = CreateContext(culture: culture, accountLayoutPreference: preference.Object);
        context.Preferences.ShowNextToken = showNextToken;
        context.Snapshots.Setup(service => service.LoadAsync()).ReturnsAsync(Result.Ok(new AccountListSnapshot(
            [new AccountListSnapshotItem(Guid.NewGuid(), "Example", "Account", 30, true, [],
                new TotpGenerationResult("12345678", seconds, 30, seconds <= 10 ? "87654321" : string.Empty))], new HashSet<Guid>())));
        await context.Model.InitializeAsync();
        var view = new MainView { DataContext = context.Model };
        var window = new Window { Width = width, Height = 680, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var list = view.FindControl<ListBox>("AccountList")!;
            var band = Assert.Single(list.GetVisualDescendants().OfType<Border>(),
                border => border.Name == "ExpandedAccountCodeBand");
            var ring = Assert.Single(list.GetVisualDescendants().OfType<CountdownRing>());
            var favorite = Assert.Single(list.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "AccountFavoriteButton");
            var token = Assert.Single(band.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "1234 5678");
            Assert.True(band.IsEffectivelyVisible);
            Assert.Equal(Assert.Single(context.Model.Accounts).RemainingSeconds, ring.Value);
            Assert.Equal(seconds <= 10, ring.IsExpiring);
            Assert.True(ring.TranslatePoint(new Point(ring.Bounds.Width, 0), list)!.Value.X
                <= favorite.TranslatePoint(default, list)!.Value.X);
            Assert.True(ring.TranslatePoint(new Point(0, ring.Bounds.Height), list)!.Value.Y
                <= band.TranslatePoint(default, list)!.Value.Y);
            Assert.True(token.TextLayout.Width <= token.Bounds.Width + 1);
            var otherText = band.GetVisualDescendants().OfType<TextBlock>()
                .Where(text => text.IsEffectivelyVisible && text != token).ToArray();
            if (visibleNextToken is null)
            {
                Assert.Empty(otherText);
            }
            else
            {
                Assert.Collection(otherText,
                    text => Assert.Equal(nextLabel, text.Text),
                    text => Assert.Equal(visibleNextToken, text.Text));
                var tokenRight = token.TranslatePoint(new Point(token.TextLayout.Width, 0), band)!.Value.X;
                Assert.All(otherText, text =>
                {
                    Assert.True(tokenRight <= text.TranslatePoint(default, band)!.Value.X);
                    Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1);
                });
            }
        }
        finally { window.Close(); }
    }
}
