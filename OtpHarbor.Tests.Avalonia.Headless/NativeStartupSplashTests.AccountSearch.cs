using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Moq;
using TOTP.Avalonia.Mobile.Views;
using TOTP.Core.Models;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class NativeStartupSplashTests
{
    [AvaloniaTheory]
    [InlineData(320, "de", true, "Keine Treffer in „Work“.", "Alle Konten durchsuchen")]
    [InlineData(390, "en", false, "No matches in Work.", "Search all accounts")]
    public async Task MobileAccountSearch_EmptyScopeKeepsTheTileAndOffersAllAccounts(
        int width, string culture, bool nativeGroups, string emptyMessage, string actionLabel)
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var context = CreateContext(culture: culture);
        context.Snapshots.Setup(service => service.LoadAsync()).ReturnsAsync(Result.Ok(new AccountListSnapshot(
            [new AccountListSnapshotItem(Guid.NewGuid(), "Example", "", 30, true, [group], null),
             new AccountListSnapshotItem(Guid.NewGuid(), "Backblaze", "", 30, false, [], null)], new HashSet<Guid>())));
        await context.Model.InitializeAsync();
        var view = new MainView { DataContext = context.Model };
        if (nativeGroups)
            view.UseNativeAccountGroupStrip(new Border());

        var window = new Window { Width = width, Height = 470, Content = view };
        try
        {
            window.Show();
            Assert.Single(context.Model.Groups).SelectCommand.Execute(null);
            context.Model.SearchText = "bla";
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var groupStrip = view.FindControl<Control>(nativeGroups ? "NativeAccountGroupsPresenter" : "AccountGroupsFallbackPresenter")!;
            Assert.True(groupStrip.IsEffectivelyVisible);
            var action = view.FindControl<Button>("SearchAllAccountsButton")!;
            Assert.True(action.IsEffectivelyVisible);
            Assert.True(action.IsEnabled);
            Assert.Equal(actionLabel, Assert.IsType<TextBlock>(action.Content).Text);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == emptyMessage);
            Assert.True(action.Bounds.Width <= width);
            Assert.True(action.Bounds.Height >= 44);

            action.Command!.Execute(action.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.False(groupStrip.IsEffectivelyVisible);
            Assert.False(action.IsEffectivelyVisible);
            Assert.Equal("bla", context.Model.SearchText);
            Assert.Equal("Backblaze", Assert.Single(context.Model.Accounts).Issuer);
        }
        finally { window.Close(); }
    }
}
