using Moq;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed partial class MobileShellViewModelTests
{
    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, null, false)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public async Task AccountLayout_UsesSavedChoiceOrDefaultsForVaultState(bool configured, bool? stored, bool expanded)
    {
        var preference = new Mock<IMobileAccountLayoutPreference>();
        preference.Setup(value => value.ReadExpandedAsync()).ReturnsAsync(stored);
        preference.Setup(value => value.SaveExpandedAsync(true)).ReturnsAsync(true);
        var context = CreateContext(isConfigured: configured, accountLayoutPreference: preference.Object);
        using var sut = context.Sut;

        await sut.InitializeAsync();

        Assert.True(sut.CanChooseAccountLayout);
        Assert.Equal(expanded, sut.UseExpandedAccountLayout);
        Assert.Equal(!expanded, sut.UseCompactAccountLayout);
        preference.Verify(value => value.SaveExpandedAsync(true),
            stored is null && !configured ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AccountLayout_ChangesOnlyAfterSavingAndRestoresTheSavedChoice(bool expanded, bool saveSucceeded)
    {
        bool? stored = !expanded;
        var preference = new Mock<IMobileAccountLayoutPreference>();
        preference.Setup(value => value.ReadExpandedAsync()).ReturnsAsync(() => stored);
        preference.Setup(value => value.SaveExpandedAsync(expanded)).ReturnsAsync(() =>
        {
            if (saveSucceeded) stored = expanded;
            return saveSucceeded;
        });
        var context = CreateContext(isConfigured: true, appLockEnabled: false, accountLayoutPreference: preference.Object);
        using var sut = context.Sut;
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        sut.ShowAppearanceSettingsCommand.Execute(null);
        Assert.True(sut.IsAppearanceSettingsVisible);

        await sut.SelectAccountLayoutAsync(expanded);

        var expectedLayout = saveSucceeded ? expanded : !expanded;
        Assert.Equal(expectedLayout, sut.UseExpandedAccountLayout);
        Assert.Equal(saveSucceeded ? string.Empty : context.Strings.Get(MobileStringKeys.SettingsSaveFailed), sut.NotificationText);
        var restarted = CreateContext(isConfigured: true, accountLayoutPreference: preference.Object);
        using var restored = restarted.Sut;
        await restored.InitializeAsync();
        Assert.Equal(expectedLayout, restored.UseExpandedAccountLayout);
    }
}
