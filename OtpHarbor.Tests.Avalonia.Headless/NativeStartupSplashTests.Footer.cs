using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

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
}
