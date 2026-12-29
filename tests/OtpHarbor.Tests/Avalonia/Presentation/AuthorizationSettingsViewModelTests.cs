using Moq;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Core.Enums;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed partial class AuthorizationSettingsViewModelTests
{
    private static string QuickUnlockUnavailableKey => OperatingSystem.IsLinux()
        ? AvaloniaStringKeys.LinuxQuickUnlockUnavailable
        : AvaloniaStringKeys.QuickUnlockUnavailable;

    [Theory]
    [InlineData(PlatformQuickUnlockAvailability.SandboxPermissionMissing,
        AvaloniaStringKeys.FlatpakPolicyKitPermissionMissing, "#allow-policykit-access")]
    [InlineData(PlatformQuickUnlockAvailability.HostAuthenticationPolicyMissing,
        AvaloniaStringKeys.FlatpakPolicyKitActionMissing, "#install-the-policykit-action")]
    public async Task SettingsExplainsFlatpakSetupAndClearsTheHintAfterRecovery(
        PlatformQuickUnlockAvailability unavailable, string key, string helpSection)
    {
        var authorization = Authorization(ConfiguredState(PreferredUnlockMethod.Password));
        var quickUnlock = new Mock<IPlatformQuickUnlock>();
        quickUnlock.SetupSequence(value => value.GetAvailabilityAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(unavailable)
            .ReturnsAsync(PlatformQuickUnlockAvailability.Available);
        using var sut = new AuthorizationSettingsViewModel(authorization.Object, Mock.Of<IAvaloniaDialogService>(),
            Localization(), Mock.Of<IPasswordValidationService>(), quickUnlock: quickUnlock.Object);

        await sut.RefreshAsync();

        Assert.False(sut.EnableQuickUnlockCommand.CanExecute(null));
        Assert.True(sut.ShowFlatpakAuthenticationSetup);
        Assert.Equal(key, sut.QuickUnlockUnavailableText);
        var help = Assert.IsType<Uri>(sut.FlatpakAuthenticationSetupUri);
        Assert.EndsWith("/SYSTEM_AUTHENTICATION.md", help.AbsolutePath);
        Assert.Equal(helpSection, help.Fragment);

        await sut.RefreshAsync();

        Assert.True(sut.EnableQuickUnlockCommand.CanExecute(null));
        Assert.False(sut.ShowFlatpakAuthenticationSetup);
        Assert.Null(sut.FlatpakAuthenticationSetupUri);
    }

    [Fact]
    public async Task SettingsShowsSelectedPinEvenWithoutSystemAuthentication()
    {
        var authorization = Authorization(ConfiguredState(PreferredUnlockMethod.AppPin));
        authorization.Setup(x => x.IsUnlockMethodAvailableAsync(PreferredUnlockMethod.AppPin)).ReturnsAsync(true);
        using var sut = CreateSut(authorization.Object, Mock.Of<IAvaloniaDialogService>());
        await sut.RefreshAsync();
        Assert.True(sut.IsPinAvailable);
        Assert.True(sut.IsPinPreferred);
        Assert.False(sut.IsPasswordPreferred);
        Assert.False(sut.IsQuickUnlockAvailable);
    }

    [Fact]
    public async Task RefreshAsync_WhenQuickUnlockIsAvailable_ProjectsStateSilently()
    {
        var state = ConfiguredState(PreferredUnlockMethod.PlatformQuickUnlock);
        var authorization = Authorization(state);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        var sut = CreateSut(
            authorization.Object,
            Mock.Of<IAvaloniaDialogService>(),
            TimeSpan.FromMilliseconds(20));

        await sut.RefreshAsync();

        Assert.True(sut.IsQuickUnlockAvailable);
        Assert.True(sut.IsQuickUnlockEnabled);
        Assert.Empty(sut.Message);
        Assert.False(sut.ShowQuickUnlockRetry);
    }

    [Fact]
    public async Task RefreshAsync_WhenQuickUnlockIsUnavailable_ProjectsStateSilently()
    {
        var state = ConfiguredState(PreferredUnlockMethod.Password);
        var authorization = Authorization(state);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(false);
        var sut = CreateSut(
            authorization.Object,
            Mock.Of<IAvaloniaDialogService>(),
            TimeSpan.FromMilliseconds(20));

        await sut.RefreshAsync();

        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.False(sut.IsQuickUnlockEnabled);
        Assert.Empty(sut.Message);
        Assert.False(sut.ShowQuickUnlockRetry);
    }

    [Fact]
    public async Task RefreshAsync_WhenAvailabilityCheckThrows_OffersTargetedRetry()
    {
        var authorization = Authorization(ConfiguredState(PreferredUnlockMethod.Password));
        authorization.Setup(value => value.IsHelloAvailableAsync())
            .ThrowsAsync(new InvalidOperationException("synthetic platform failure"));
        var sut = CreateSut(
            authorization.Object,
            Mock.Of<IAvaloniaDialogService>(),
            TimeSpan.FromMilliseconds(20));

        await sut.RefreshAsync();

        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.True(sut.ShowQuickUnlockRetry);
        Assert.Equal(QuickUnlockUnavailableKey, sut.Message);
        await WaitUntilAsync(() => string.IsNullOrEmpty(sut.Message));
    }

    [Fact]
    public async Task EnableQuickUnlockAsync_WhenEnrollmentIsRequired_RequiresRecoveryPassword()
    {
        var state = ConfiguredState(PreferredUnlockMethod.Password);
        var authorization = Authorization(state);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.SetGateAsync(AuthorizationGateKind.Hello))
            .ReturnsAsync(AuthorizationResult.PasswordRequired);
        authorization.Setup(value => value.ConfigureHelloAsync("recovery-password"))
            .Callback(() => state.SetConfiguration(true, PreferredUnlockMethod.PlatformQuickUnlock))
            .ReturnsAsync(AuthorizationResult.Success);
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("recovery-password");
        var sut = CreateSut(
            authorization.Object,
            dialogs.Object,
            TimeSpan.FromMilliseconds(20));
        await sut.RefreshAsync();

        await sut.EnableQuickUnlockAsync();

        authorization.Verify(value => value.ConfigureHelloAsync("recovery-password"), Times.Once);
        Assert.True(sut.IsQuickUnlockEnabled);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
        await WaitUntilAsync(() => string.IsNullOrEmpty(sut.Message));
    }

    [Fact]
    public async Task EnableQuickUnlockAsync_WhenRecoveryPromptIsCancelled_PreservesPasswordPreference()
    {
        var state = ConfiguredState(PreferredUnlockMethod.Password);
        var authorization = Authorization(state);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.SetGateAsync(AuthorizationGateKind.Hello))
            .ReturnsAsync(AuthorizationResult.PasswordRequired);
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        var sut = CreateSut(authorization.Object, dialogs.Object);
        await sut.RefreshAsync();

        await sut.EnableQuickUnlockAsync();

        authorization.Verify(value => value.ConfigureHelloAsync(It.IsAny<string>()), Times.Never);
        Assert.False(sut.IsQuickUnlockEnabled);
        Assert.Equal(AvaloniaStringKeys.QuickUnlockEnrollmentCancelled, sut.Message);
    }

    [Fact]
    public async Task UsePasswordAsync_VerifiesCurrentPlatformMethodBeforeChangingPreference()
    {
        var state = ConfiguredState(PreferredUnlockMethod.PlatformQuickUnlock);
        var authorization = Authorization(state);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.ConfigureUnlockMethodWithPlatformAsync(
                PreferredUnlockMethod.Password, PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .Callback(() => state.SetConfiguration(true, PreferredUnlockMethod.Password))
            .ReturnsAsync(AuthorizationResult.Success);
        var dialogs = new Mock<IAvaloniaDialogService>();
        var sut = CreateSut(authorization.Object, dialogs.Object);
        await sut.RefreshAsync();

        await sut.UsePasswordAsync();

        authorization.Verify(value => value.ConfigureUnlockMethodWithPlatformAsync(
            PreferredUnlockMethod.Password, PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()), Times.Once);
        authorization.Verify(value => value.SetGateAsync(It.IsAny<AuthorizationGateKind>()), Times.Never);
        authorization.Verify(value => value.TryUnlockWithPasswordAsync(It.IsAny<string>()), Times.Never);
        dialogs.Verify(value => value.PromptForPasswordAsync(It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(sut.IsQuickUnlockEnabled);
    }

    [Fact]
    public async Task ChangePasswordAsync_ClearsNewInputsBeforeAuthorizingRotation()
    {
        var state = ConfiguredState(PreferredUnlockMethod.PlatformQuickUnlock);
        var authorization = Authorization(state);
        var dialogs = new Mock<IAvaloniaDialogService>();
        var sut = CreateSut(authorization.Object, dialogs.Object);
        await sut.BeginPasswordChangeAsync();
        authorization.Setup(value => value.ChangePasswordAsync("current-password", "new-password"))
            .ReturnsAsync(() =>
            {
                Assert.Equal(string.Empty, sut.CurrentPassword);
                Assert.Equal(string.Empty, sut.NewPassword);
                Assert.Equal(string.Empty, sut.ConfirmPassword);
                return AuthorizationResult.Success;
            });
        sut.CurrentPassword = "current-password";
        sut.NewPassword = "new-password";
        sut.ConfirmPassword = "new-password";

        await sut.ChangePasswordAsync();

        authorization.Verify(
            value => value.ChangePasswordAsync("current-password", "new-password"),
            Times.Once);
        Assert.Equal(AvaloniaStringKeys.PasswordChanged, sut.Message);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenConfirmationDiffers_DoesNotOpenAuthorizationDialog()
    {
        var authorization = Authorization(ConfiguredState(PreferredUnlockMethod.Password));
        var dialogs = new Mock<IAvaloniaDialogService>();
        var sut = CreateSut(authorization.Object, dialogs.Object);
        await sut.BeginPasswordChangeAsync();
        sut.CurrentPassword = "current-password";
        sut.NewPassword = "new-password";
        sut.ConfirmPassword = "different-password";

        await sut.ChangePasswordAsync();

        dialogs.Verify(value => value.PromptForPasswordAsync(
            It.IsAny<PasswordDialogRequest>(),
            It.IsAny<CancellationToken>()), Times.Never);
        authorization.Verify(value => value.ChangePasswordAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.Equal(string.Empty, sut.NewPassword);
        Assert.Equal(string.Empty, sut.ConfirmPassword);
    }

    [Fact]
    public async Task CultureChanged_RelocalizesCurrentWarningMessage()
    {
        var authorization = Authorization(ConfiguredState(PreferredUnlockMethod.Password));
        authorization.Setup(value => value.IsHelloAvailableAsync())
            .ThrowsAsync(new InvalidOperationException("synthetic platform failure"));
        var localization = new Mock<IAvaloniaLocalizationService>();
        var german = false;
        var catalog = new AvaloniaStringCatalog();
        localization.Setup(value => value.GetString(QuickUnlockUnavailableKey))
            .Returns(() => catalog.Get(QuickUnlockUnavailableKey, System.Globalization.CultureInfo.GetCultureInfo(german ? "de" : "en")));
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        var sut = new AuthorizationSettingsViewModel(
            authorization.Object,
            Mock.Of<IAvaloniaDialogService>(),
            localization.Object,
            validation.Object);
        await sut.RefreshAsync();

        german = true;
        localization.Raise(value => value.CultureChanged += null, EventArgs.Empty);

        Assert.Equal(catalog.Get(QuickUnlockUnavailableKey, System.Globalization.CultureInfo.GetCultureInfo("de")), sut.Message);
        Assert.Equal(sut.Message, sut.QuickUnlockUnavailableText);
    }

    private static AuthorizationSettingsViewModel CreateSut(
        IAuthorizationService authorization,
        IAvaloniaDialogService dialogs,
        TimeSpan? transientMessageDuration = null)
    {
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        return new AuthorizationSettingsViewModel(
            authorization,
            dialogs,
            Localization(),
            validation.Object,
            transientMessageDuration);
    }

    private static Mock<IAuthorizationService> Authorization(AuthorizationState state)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.ConfigureUnlockMethodWithPlatformAsync(
                It.IsAny<PreferredUnlockMethod>(), It.IsAny<PreferredUnlockMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.NotAvailable);
        return authorization;
    }

    private static AuthorizationState ConfiguredState(PreferredUnlockMethod preference)
    {
        var state = new AuthorizationState();
        state.SetConfiguration(true, preference);
        state.Unlock();
        return state;
    }

    private static IAvaloniaLocalizationService Localization()
    {
        var localization = new Mock<IAvaloniaLocalizationService>();
        localization.Setup(value => value.GetString(It.IsAny<string>()))
            .Returns((string key) => key);
        return localization.Object;
    }

    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!predicate())
            await Task.Delay(10, timeout.Token);
    }
}
