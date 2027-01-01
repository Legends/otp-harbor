using System.Text.Json;
using Avalonia.Controls;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Desktop.Startup;
using TOTP.Avalonia.Shared.Import;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Infrastructure.Services;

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

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public async Task FirstPasswordSetup_2FasImportShowsCommittedAccounts(bool fromSettings, bool accept, bool commitSucceeds)
    {
        var services = Enumerable.Range(1, 15).Select(index => new
        {
            name = $"Synthetic issuer {index:00}",
            secret = "JBSWY3DPEHPK3PXP",
            otp = new { account = "example", tokenType = "TOTP" }
        }).ToArray();
        var file = new TestStorageFile("synthetic.2fas", JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 4,
            services = services.Concat([services[0], services[1]])
        }));
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>())).ReturnsAsync(file);
        IReadOnlyList<Account> persisted = [];
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(persisted));
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(() => Result.Ok(new AccountVaultSnapshot(persisted, "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync((AccountVaultSnapshot _, IReadOnlyCollection<Account> batch) =>
            {
                if (!commitSucceeds) return Result.Fail("Synthetic write failure");
                persisted = batch.ToArray();
                return Result.Ok();
            });

        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
                accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
                return accept;
            });
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings());
        var localization = new AvaloniaLocalizationService(new ResourceDictionary(), new AvaloniaStringCatalog());
        localization.ApplyCulture("en");
        var fileImport = new NativeFilePickerViewModel(picker.Object, new ExportService(NullLogger<ExportService>.Instance),
            accounts.Object, new AccountImportService(accounts.Object), dialogs.Object, Mock.Of<IPasswordValidationService>(),
            Mock.Of<IPlatformFileSecurity>(), settings.Object, Mock.Of<IPlatformFolderLauncher>(), localization);
        using var sut = CreateInitialPasswordSetup(accounts.Object, fileImport).Sut;
        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();
        await CreateFirstPasswordAsync(sut);
        Assert.True(sut.AccountList.HasNoAccounts);
        if (fromSettings) await sut.ShowSettingsAsync();

        await fileImport.ImportAsync();

        Assert.Equal(fromSettings, sut.IsSettingsVisible);
        if (fromSettings)
        {
            Assert.Empty(sut.AccountList.Accounts);
            await sut.CloseSettingsAsync();
        }

        if (commitSucceeds) await WaitUntilAsync(() => sut.AccountList.Accounts.Count == 15);
        Assert.Equal(commitSucceeds ? 15 : 0, sut.AccountList.Accounts.Count);
        Assert.Equal(!commitSucceeds, sut.AccountList.HasNoAccounts);
        Assert.Equal(persisted.Select(account => account.ID).Order(), sut.AccountList.Accounts.Select(account => account.Id).Order());
        dialogs.Verify(value => value.ConfirmAsync(It.Is<ConfirmationDialogRequest>(request =>
            request.Message == "Import the ready entries (15) and skip the exact duplicates within this file (2)?"),
            It.IsAny<CancellationToken>()), Times.Once);
        dialogs.Verify(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()), Times.Never);
        dialogs.Verify(value => value.ShowImportResultAsync(It.Is<ImportResultPresentation>(result =>
            result.Success && result.Metrics[0].Count == "15" && result.Metrics[3].Count == "2"),
            It.IsAny<CancellationToken>()), commitSucceeds ? Times.Once() : Times.Never());
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), accept ? Times.Once() : Times.Never());
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), accept ? Times.Once() : Times.Never());
    }

    private static async Task CreateFirstPasswordAsync(MainWindowViewModel sut)
    {
        sut.PasswordSetup.Password = "synthetic recovery";
        sut.PasswordSetup.ConfirmPassword = "synthetic recovery";
        await sut.PasswordSetup.ConfigureAsync();
    }

    private static (MainWindowViewModel Sut, Mock<IAuthorizationService> Authorization,
        Mock<IAvaloniaDialogService> Dialogs, AuthorizationState State, Mock<IAvaloniaStartupCoordinator> Coordinator)
        CreateInitialPasswordSetup(IAccountManager? accountManager = null, NativeFilePickerViewModel? filePicker = null)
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
        return (CreateSut(coordinator.Object, authorization.Object, accountManager: accountManager ?? accounts.Object,
            nativeFilePicker: filePicker, dialogs: dialogs.Object), authorization, dialogs, state, coordinator);
    }
}
