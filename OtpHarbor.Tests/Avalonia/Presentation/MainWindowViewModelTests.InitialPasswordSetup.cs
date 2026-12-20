using FluentResults;
using Moq;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed partial class MainWindowViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstPasswordSetup_KeepsPasswordProtectionAndOpensAccountsWithoutPrompt(bool quickUnlockAvailable)
    {
        var context = CreateInitialPasswordSetup();
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(quickUnlockAvailable);
        context.Authorization.Setup(value => value.IsUnlockMethodAvailableAsync(PreferredUnlockMethod.AppPin))
            .ReturnsAsync(quickUnlockAvailable);

        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();
        await CreateFirstPasswordAsync(sut);

        Assert.True(sut.IsShellVisible);
        Assert.False(sut.IsSettingsVisible);
        Assert.True(context.State.IsConfigured && context.State.IsUnlocked);
        Assert.Equal(PreferredUnlockMethod.Password, context.State.PreferredUnlockMethod);
        Assert.Empty(sut.PasswordSetup.Password);
        Assert.Empty(sut.PasswordSetup.ConfirmPassword);
        context.Dialogs.VerifyNoOtherCalls();
        context.Authorization.Verify(value => value.CompleteInitialQuickUnlockSetupAsync(It.IsAny<PreferredUnlockMethod?>(),
            It.IsAny<CancellationToken>()), Times.Once);
        context.Authorization.Verify(value => value.CompleteInitialQuickUnlockSetupAsync(null,
            It.IsAny<CancellationToken>()), Times.Once);
        context.Authorization.Verify(value => value.ConfigureHelloAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task FirstPasswordSetup_FailedPasswordCreationNeverCompletesInitialAuthorization()
    {
        var context = CreateInitialPasswordSetup();
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Failed);
        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();

        await CreateFirstPasswordAsync(sut);

        context.Dialogs.VerifyNoOtherCalls();
        context.Authorization.Verify(value => value.CompleteInitialQuickUnlockSetupAsync(
            It.IsAny<PreferredUnlockMethod?>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(sut.IsShellVisible);
    }

    [Fact]
    public async Task FirstPasswordSetup_LaterPasswordUnlockDoesNotRepeatInitialAuthorization()
    {
        var context = CreateInitialPasswordSetup();
        using var sut = context.Sut;
        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();
        await CreateFirstPasswordAsync(sut);
        await sut.LockAsync();
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic recovery"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        sut.PasswordUnlock.Password = "synthetic recovery";

        await sut.PasswordUnlock.UnlockAsync();
        await WaitUntilAsync(() => sut.IsShellVisible);
        context.Coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        await sut.InitializeAsync();

        context.Dialogs.VerifyNoOtherCalls();
        context.Authorization.Verify(value => value.CompleteInitialQuickUnlockSetupAsync(
            It.IsAny<PreferredUnlockMethod?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static async Task CreateFirstPasswordAsync(MainWindowViewModel sut)
    {
        sut.PasswordSetup.Password = "synthetic recovery";
        sut.PasswordSetup.ConfirmPassword = "synthetic recovery";
        await sut.PasswordSetup.ConfigureAsync();
    }

    private static (MainWindowViewModel Sut, Mock<IAuthorizationService> Authorization,
        Mock<IAvaloniaDialogService> Dialogs, AuthorizationState State, Mock<IAvaloniaStartupCoordinator> Coordinator)
        CreateInitialPasswordSetup()
    {
        var state = new AuthorizationState();
        var authorization = new Mock<IAuthorizationService>();
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { state.SetConfiguration(true, PreferredUnlockMethod.Password); state.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        authorization.Setup(value => value.CompleteInitialQuickUnlockSetupAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.Success);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync()).ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        var dialogs = new Mock<IAvaloniaDialogService>();
        return (CreateSut(coordinator.Object, authorization.Object, accountManager: accounts.Object,
            dialogs: dialogs.Object), authorization, dialogs, state, coordinator);
    }
}
