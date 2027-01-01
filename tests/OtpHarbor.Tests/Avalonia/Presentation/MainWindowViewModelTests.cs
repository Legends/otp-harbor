using Moq;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Models;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Startup;
using Microsoft.Extensions.Logging.Abstractions;
using FluentResults;
using TOTP.Core.Security.Models;
using TOTP.Core.Security;
using TOTP.Core.Enums;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Core.Services.Models;
using TOTP.Infrastructure.Services;
using Avalonia.Controls;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task InitializeAsync_WithBothVaults_PromptsInActiveLocaleAndKeepsCurrentUnlockFlow()
    {
        var localization = CreateLocalization();
        localization.ApplyCulture("de");
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForUnlock);
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.HasUnreviewedConflict()).Returns(true);
        recovery.Setup(value => value.MarkConflictReviewedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        ChoiceDialogRequest? prompt = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ChooseAsync(
                It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChoiceDialogRequest, CancellationToken>((request, _) => prompt = request)
            .ReturnsAsync(ChoiceDialogResult.Primary);
        using var sut = CreateSut(coordinator.Object, Mock.Of<IAuthorizationService>(),
            localization: localization, dialogs: dialogs.Object,
            legacyVaultRecovery: recovery.Object);

        await sut.InitializeAsync();

        Assert.NotNull(prompt);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultConflictMessage), prompt.Message);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultContinueCurrent), prompt.PrimaryText);
        Assert.True(sut.IsPasswordUnlockVisible);
        recovery.Verify(value => value.ReadOlderAccountsAsync(
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        recovery.Verify(value => value.MarkConflictReviewedAsync(
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task InitializeAsync_WithBothVaultsAndMissingAuthorization_BlocksNewVaultSetup()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.HasUnreviewedConflict()).Returns(true);
        var localization = CreateLocalization();
        using var sut = CreateSut(coordinator.Object, Mock.Of<IAuthorizationService>(),
            localization: localization, legacyVaultRecovery: recovery.Object);

        await sut.InitializeAsync();

        Assert.False(sut.IsOnboardingVisible);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultCurrentUnavailable), sut.StatusText);
    }

    [Fact]
    public async Task InitializeAsync_WhenOlderAccountsAreChosen_RequiresPasswordAndRecoveryCheckpoint()
    {
        var olderAccount = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP");
        var committed = false;
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok<IReadOnlyList<Account>>(committed ? [olderAccount] : []));
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(() => Result.Ok(new AccountVaultSnapshot(
                committed ? [olderAccount] : [], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback(() => committed = true)
            .ReturnsAsync(Result.Ok());
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.HasUnreviewedConflict()).Returns(true);
        recovery.Setup(value => value.MarkConflictReviewedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                "older-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([olderAccount]));
        var choices = new Queue<ChoiceDialogResult>(
            [ChoiceDialogResult.Secondary]);
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ChooseAsync(
                It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => choices.Dequeue());
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings());
        var filePicker = new NativeFilePickerViewModel(
            Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(), accounts.Object,
            new AccountImportService(accounts.Object), dialogs.Object,
            Mock.Of<IPasswordValidationService>(), Mock.Of<IPlatformFileSecurity>(),
            settings.Object, Mock.Of<IPlatformFolderLauncher>(), CreateLocalization());
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        using var sut = CreateSut(coordinator.Object, Mock.Of<IAuthorizationService>(),
            accountManager: accounts.Object, nativeFilePicker: filePicker,
            dialogs: dialogs.Object, legacyVaultRecovery: recovery.Object);

        await sut.InitializeAsync();

        Assert.Empty(choices);
        Assert.True(committed);
        Assert.Equal(olderAccount.ID, Assert.Single(sut.AccountList.Accounts).Id);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Once);
        recovery.Verify(value => value.ReadOlderAccountsAsync(
            "older-password", It.IsAny<CancellationToken>()), Times.Once);
        recovery.Verify(value => value.MarkConflictReviewedAsync(
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClosingSettingsAfterImport_AwaitsAccountListRefresh()
    {
        var imported = new Account(Guid.NewGuid(), "Imported issuer", "JBSWY3DPEHPK3PXP", "Imported account");
        var accountReads = 0;
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok<IReadOnlyList<Account>>(++accountReads < 2 ? [] : [imported]));
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(() => Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());

        var nativePicker = new Mock<IAvaloniaFilePicker>();
        nativePicker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { imported }));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings());
        var filePicker = new NativeFilePickerViewModel(
            nativePicker.Object,
            export.Object,
            accounts.Object,
            new AccountImportService(accounts.Object),
            dialogs.Object,
            validation.Object,
            Mock.Of<IPlatformFileSecurity>(),
            settings.Object,
            Mock.Of<IPlatformFolderLauncher>(),
            CreateLocalization());
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(export.Object);
        TestUtilities.ImportReviewTestActions.BridgeFileSummaryDialog(dialogs.Object);
        TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(filePicker.MigrationImport);
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            accountManager: accounts.Object,
            nativeFilePicker: filePicker);

        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        await filePicker.ImportAsync();

        Assert.Empty(sut.AccountList.Accounts);

        await sut.CloseSettingsAsync();

        Assert.Equal(imported.ID, Assert.Single(sut.AccountList.Accounts).Id);
        Assert.False(sut.IsSettingsVisible);
    }

    [Theory]
    [InlineData(AvaloniaStartupOutcome.ReadyForPasswordSetup, false, "StartupCreateMasterPassword")]
    [InlineData(AvaloniaStartupOutcome.ReadyForUnlock, false, "StartupEnterMasterPassword")]
    [InlineData(AvaloniaStartupOutcome.ReadyForQuickUnlock, false, "VaultLockedQuickUnlock")]
    [InlineData(AvaloniaStartupOutcome.ReadyForPasswordFallback, false, "QuickUnlockFallback")]
    [InlineData(AvaloniaStartupOutcome.ReadyUnlocked, false, "VaultUnlocked")]
    [InlineData(AvaloniaStartupOutcome.PreferencesUnavailable, true, "StartupPreferencesUnavailable")]
    [InlineData(AvaloniaStartupOutcome.UnexpectedFailure, true, "StartupFailedSafely")]
    public async Task InitializeAsync_ProjectsSafeRecoverableState(
        AvaloniaStartupOutcome outcome,
        bool canRetry,
        string expectedText)
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);
        using var sut = CreateSut(coordinator.Object);

        await sut.InitializeAsync();

        Assert.False(sut.IsBusy);
        Assert.Equal(canRetry, sut.CanRetry);
        Assert.Contains(expectedText, sut.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            outcome is AvaloniaStartupOutcome.ReadyForUnlock or AvaloniaStartupOutcome.ReadyForPasswordFallback,
            sut.IsPasswordUnlockVisible);
        Assert.Equal(
            outcome is AvaloniaStartupOutcome.ReadyForUnlock
                or AvaloniaStartupOutcome.ReadyForQuickUnlock
                or AvaloniaStartupOutcome.ReadyForPasswordFallback,
            sut.IsQuickUnlockVisible);
        Assert.Equal(
            outcome == AvaloniaStartupOutcome.ReadyForQuickUnlock,
            sut.IsQuickUnlockAvailable);
        Assert.Equal(outcome == AvaloniaStartupOutcome.ReadyForQuickUnlock, sut.IsBiometricUnlockVisible);
        Assert.Equal(outcome == AvaloniaStartupOutcome.ReadyForQuickUnlock, sut.IsPasswordUnlockLinkVisible);
        Assert.Equal(outcome == AvaloniaStartupOutcome.ReadyForPasswordSetup, sut.IsOnboardingVisible);
        Assert.False(sut.IsPasswordSetupVisible);
        Assert.Equal(outcome == AvaloniaStartupOutcome.ReadyUnlocked, sut.IsShellVisible);
        Assert.Equal(
            outcome switch
            {
                AvaloniaStartupOutcome.PreferencesUnavailable => NotificationSeverity.Warning,
                AvaloniaStartupOutcome.UnexpectedFailure => NotificationSeverity.Error,
                AvaloniaStartupOutcome.ReadyForPasswordFallback => NotificationSeverity.Warning,
                AvaloniaStartupOutcome.ReadyUnlocked => NotificationSeverity.Success,
                _ => NotificationSeverity.Information
            },
            sut.StatusSeverity);
    }

    [Fact]
    public async Task InitializeAsync_WhenAlreadyAuthorized_RevealsShellAfterAccountsLoad()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var accountsLoaded = new TaskCompletionSource<Result<IReadOnlyList<Account>>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .Returns(accountsLoaded.Task);
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            accountManager: accounts.Object);

        var initialization = sut.InitializeAsync();
        await WaitUntilAsync(() => accounts.Invocations.Count > 0);

        Assert.False(sut.IsShellVisible);
        Assert.True(sut.IsBusy);

        accountsLoaded.SetResult(Result.Ok<IReadOnlyList<Account>>([]));
        await initialization;

        Assert.True(sut.IsShellVisible);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task FirstRunIntroduction_AdvancesThroughEverySlideBeforePasswordSetup()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        using var sut = CreateSut(coordinator.Object);

        await sut.InitializeAsync();

        Assert.True(sut.IsOnboardingAddAccountsVisible);
        Assert.True(sut.IsFirstOnboardingSlide);
        Assert.False(sut.IsLastOnboardingSlide);

        Assert.False(sut.SelectOnboardingStepCommand.CanExecute(-1));
        Assert.False(sut.SelectOnboardingStepCommand.CanExecute(4));
        Assert.True(sut.SelectOnboardingStepCommand.CanExecute(2));
        sut.SelectOnboardingStepCommand.Execute(2);
        Assert.True(sut.IsOnboardingSecurityVisible);
        await sut.PreviousOnboardingAsync();
        Assert.True(sut.IsOnboardingOrganizeAccountsVisible);

        sut.SelectOnboardingStepCommand.Execute(3);
        Assert.True(sut.IsOnboardingAppearanceVisible);
        Assert.False(sut.IsFirstOnboardingSlide);
        Assert.True(sut.IsLastOnboardingSlide);

        await sut.CompleteOnboardingAsync();

        Assert.False(sut.IsOnboardingVisible);
        Assert.True(sut.IsPasswordSetupVisible);
        Assert.False(sut.SelectOnboardingStepCommand.CanExecute(0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstRunAppearance_SavesChosenPreferencesOrKeepsSetupPending(bool canSave)
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        var settings = new AppSettings { ShowNextToken = true };
        var settingsService = new Mock<ISettingsService>();
        settingsService.SetupGet(service => service.Current).Returns(settings);
        settingsService.Setup(service => service.SaveAsync()).ReturnsAsync(canSave ? Result.Ok() : Result.Fail("Write failed"));
        var appearance = new Mock<IAppearanceSettingsService>();
        appearance.Setup(service => service.SetAppearancePreferencesAsync(AppThemePreference.Dark, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        using var sut = CreateSut(coordinator.Object, Mock.Of<IAuthorizationService>(), settingsService: settingsService.Object,
            appearanceSettings: appearance.Object);

        await sut.InitializeAsync();
        await sut.CompleteOnboardingAsync();
        settingsService.Verify(service => service.SaveAsync(), Times.Never);
        for (var index = 0; index < 3; index++) await sut.NextOnboardingAsync();
        sut.OnboardingDarkTheme = true;
        sut.OnboardingCompact = true;
        sut.OnboardingShowNextToken = false;
        await sut.CompleteOnboardingAsync();

        Assert.Equal(!canSave, settings.ShowNextToken);
        Assert.Equal(canSave, sut.IsPasswordSetupVisible);
        Assert.Equal(!canSave, sut.IsOnboardingVisible);
        Assert.Equal(!canSave, sut.ShowOnboardingSaveError);
        appearance.Verify(service => service.SetAppearancePreferencesAsync(AppThemePreference.Dark, true, It.IsAny<CancellationToken>()),
            canSave ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task FirstRunIntroduction_CanBeSkippedFromFirstSlide()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        using var sut = CreateSut(coordinator.Object);

        await sut.InitializeAsync();
        Assert.True(sut.IsOnboardingAddAccountsVisible);

        await sut.FinishOnboardingAsync();

        Assert.False(sut.IsOnboardingVisible);
        Assert.True(sut.IsPasswordSetupVisible);
    }

    [Theory]
    [InlineData(AvaloniaStartupOutcome.ReadyForUnlock, true, false)]
    [InlineData(AvaloniaStartupOutcome.ReadyUnlocked, false, true)]
    public async Task DebugOnboardingPreview_FinishRestoresConfiguredVaultStateWithoutShowingSetup(
        AvaloniaStartupOutcome outcome,
        bool expectedPasswordUnlock,
        bool expectedShell)
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            onboardingPreviewOptions: new OnboardingPreviewOptions(true));

        await sut.InitializeAsync();

        Assert.True(sut.IsOnboardingVisible);
        Assert.True(sut.IsOnboardingAddAccountsVisible);
        Assert.False(sut.IsPasswordUnlockVisible);
        Assert.False(sut.IsPasswordSetupVisible);
        Assert.False(sut.IsShellVisible);
        Assert.True(sut.IsOnboardingPreview);
        Assert.Equal(AvaloniaStringKeys.OnboardingPreviewNotice, sut.StatusText);

        await sut.FinishOnboardingAsync();

        Assert.False(sut.IsOnboardingVisible);
        Assert.False(sut.IsOnboardingPreview);
        Assert.False(sut.IsPasswordSetupVisible);
        Assert.Equal(expectedPasswordUnlock, sut.IsPasswordUnlockVisible);
        Assert.Equal(expectedShell, sut.IsShellVisible);
    }

    [Fact]
    public async Task InitializeAsync_WhenSignedUpdateIsAvailable_NotifiesAuthorizedUserWithoutDownloading()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var offer = new PortableUpdateOffer(
            new Version(2, 1, 0),
            new Uri("https://example.invalid/otp-harbor.zip"),
            Convert.ToBase64String(new byte[64]),
            "Synthetic release notes");
        var updates = new Mock<IPortableUpdateService>();
        updates.Setup(value => value.CheckAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new PortableUpdateCheckResult(
                PortableUpdateCheckStatus.UpdateAvailable,
                offer)));
        var localization = new AvaloniaLocalizationService(
            new ResourceDictionary(),
            new AvaloniaStringCatalog());
        localization.ApplyCulture("de");
        using var updateCheck = new UpdateCheckViewModel(
            updates.Object,
            Mock.Of<IUpdateInstallerLauncher>(),
            localization);
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            localization: localization,
            updateCheck: updateCheck);

        await sut.InitializeAsync();

        updates.Verify(value => value.CheckAsync(It.IsAny<CancellationToken>()), Times.Once);
        updates.Verify(value => value.DownloadAsync(
            It.IsAny<PortableUpdateOffer>(),
            It.IsAny<IProgress<PortableUpdateDownloadProgress>>(),
            It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(
            "Das signierte Update 2.1.0 ist verfügbar. Öffnen Sie Einstellungen → Über, um es zu prüfen.",
            sut.StatusText);
        Assert.Equal(NotificationSeverity.Success, sut.StatusSeverity);
    }

    [Fact]
    public async Task InitializeAsync_PackageManagedDistributionDoesNotRunHiddenUpdateChecks()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var updates = new Mock<IPortableUpdateService>(MockBehavior.Strict);
        updates.SetupGet(value => value.IsPackageManaged).Returns(true);
        var localization = new AvaloniaLocalizationService(new ResourceDictionary(), new AvaloniaStringCatalog());
        using var updateCheck = new UpdateCheckViewModel(updates.Object,
            Mock.Of<IUpdateInstallerLauncher>(), localization);
        using var sut = CreateSut(coordinator.Object, Mock.Of<IAuthorizationService>(),
            localization: localization, updateCheck: updateCheck);

        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();

        Assert.False(sut.UpdateCheck.IsSoftwareUpdatesVisible);
        Assert.Empty(sut.UpdateCheck.Message);
        updates.VerifyGet(value => value.IsPackageManaged, Times.Once());
        updates.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InitializeAsync_WhenCoordinatorContractThrows_RemainsRecoverable()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sensitive synthetic detail"));
        using var sut = CreateSut(coordinator.Object);

        await sut.InitializeAsync();

        Assert.True(sut.CanRetry);
        Assert.Equal(NotificationSeverity.Error, sut.StatusSeverity);
        Assert.DoesNotContain("sensitive", sut.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InitializeAsync_WhenGermanIsActive_UsesCompleteLocalizedFailureMessage()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.UnexpectedFailure);
        var localization = new AvaloniaLocalizationService(
            new ResourceDictionary(),
            new AvaloniaStringCatalog());
        localization.ApplyCulture("de");
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            localization: localization);

        await sut.InitializeAsync();

        Assert.Equal(
            "OTP Harbor konnte nicht sicher gestartet werden. Ihre verschlüsselten Daten wurden nicht geändert.",
            sut.StatusText);
    }

    [Fact]
    public async Task LockAsync_WhenPasswordPreferred_ReturnsToPasswordGate()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.Password);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();

        await sut.LockAsync();

        authorization.Verify(value => value.Lock(), Times.Once);
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.False(sut.IsBiometricUnlockVisible);
        Assert.False(sut.QuickUnlockCommand.CanExecute(null));
        Assert.True(sut.IsUnlockVisible);
        Assert.False(sut.IsAccountListVisible);
        Assert.Contains("locked", sut.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(NotificationSeverity.Information, sut.StatusSeverity);
    }

    [Fact]
    public async Task LockAsync_WhenQuickUnlockPreferred_ReturnsToQuickUnlockGate()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();

        await sut.LockAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.True(sut.IsQuickUnlockAvailable);
        Assert.True(sut.IsBiometricUnlockVisible);
        Assert.True(sut.QuickUnlockCommand.CanExecute(null));
        Assert.False(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsPasswordUnlockLinkVisible);
        Assert.True(sut.IsUnlockVisible);

        Assert.True(sut.ShowPasswordUnlockCommand.CanExecute(null));
        sut.ShowPasswordUnlockCommand.Execute(null);

        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.False(sut.IsPasswordUnlockLinkVisible);
        Assert.False(sut.IsBiometricUnlockVisible);
        Assert.False(sut.QuickUnlockCommand.CanExecute(null));
        Assert.True(sut.IsReturnToBiometricUnlockVisible);
        Assert.True(sut.ReturnToQuickUnlockCommand.CanExecute(null));
        sut.PasswordUnlock.Password = "synthetic-entry";
        sut.ReturnToQuickUnlockCommand.Execute(null);

        Assert.False(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsBiometricUnlockVisible);
        Assert.False(sut.IsReturnToBiometricUnlockVisible);
        Assert.Empty(sut.PasswordUnlock.Password);
        Assert.False(state.IsUnlocked);
        authorization.Verify(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(PreferredUnlockMethod.PlatformQuickUnlock, state.PreferredUnlockMethod);
    }

    [Fact]
    public async Task LockAsync_WhenConfiguredQuickUnlockIsUnavailable_ShowsPasswordOnly()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(false);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();

        await sut.LockAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.False(sut.IsBiometricUnlockVisible);
        Assert.False(sut.IsPasswordUnlockLinkVisible);
        Assert.False(sut.IsReturnToBiometricUnlockVisible);
        Assert.False(sut.QuickUnlockCommand.CanExecute(null));
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsUnlockVisible);
        authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Once);
    }

    [Fact]
    public async Task IdlePolicy_WhenTimeoutReached_ReturnsAuthorizedShellToLockGate()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.Password);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings
        {
            IdleTimeout = TimeSpan.FromMinutes(10)
        });
        var time = new ManualTimeProvider();
        var idlePolicy = new IdleMonitoringBackgroundService(
            authorization.Object,
            settings.Object,
            NullLogger<IdleMonitoringBackgroundService>.Instance,
            time);
        using var sut = CreateSut(
            coordinator.Object,
            authorization.Object,
            idleLockPolicy: idlePolicy);
        await sut.InitializeAsync();

        idlePolicy.EvaluateIdlePolicy();
        time.Advance(TimeSpan.FromMinutes(10));
        idlePolicy.EvaluateIdlePolicy();

        Assert.False(sut.IsShellVisible);
        Assert.False(sut.IsAccountListVisible);
        Assert.True(sut.IsPasswordUnlockVisible);
        authorization.Verify(value => value.Lock(), Times.Once);
    }

    [Fact]
    public async Task TryQuickUnlockAsync_WhenAuthorized_ReentersShell()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(_ =>
            {
                state.Unlock();
                return Task.FromResult(AuthorizationResult.Success);
            });
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();
        await sut.LockAsync();

        await sut.TryQuickUnlockAsync();

        Assert.True(sut.IsShellVisible);
        Assert.True(sut.IsAccountListVisible);
        Assert.False(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsPasswordUnlockVisible);
    }

    [Fact]
    public async Task TryQuickUnlockAsync_AfterRejectedPassword_ClearsPasswordStateBeforeNextLock()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.TryUnlockWithPasswordAsync("wrong-password"))
            .ReturnsAsync(AuthorizationResult.InvalidCredentials);
        authorization.Setup(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(_ =>
            {
                state.Unlock();
                return Task.FromResult(AuthorizationResult.Success);
            });
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();
        await sut.LockAsync();
        sut.PasswordUnlock.Password = "wrong-password";
        await sut.PasswordUnlock.UnlockAsync();
        Assert.True(sut.PasswordUnlock.HasMessage);

        await sut.TryQuickUnlockAsync();

        Assert.Empty(sut.PasswordUnlock.Password);
        Assert.Empty(sut.PasswordUnlock.Message);
        Assert.False(sut.PasswordUnlock.HasMessage);

        await sut.LockAsync();

        Assert.Empty(sut.PasswordUnlock.Password);
        Assert.Empty(sut.PasswordUnlock.Message);
        Assert.False(sut.PasswordUnlock.HasMessage);
    }

    [Fact]
    public async Task TryQuickUnlockAsync_WhenCancelled_RemainsAtQuickUnlockGate()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.Cancelled);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();
        await sut.LockAsync();

        await sut.TryQuickUnlockAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsPasswordUnlockVisible);
        Assert.Empty(sut.QuickUnlockMessage);
    }

    [Theory]
    [InlineData(AuthorizationResult.NotConfigured)]
    [InlineData(AuthorizationResult.NotAvailable)]
    [InlineData(AuthorizationResult.DisabledByPolicy)]
    public async Task TryQuickUnlockAsync_WhenProviderBecomesUnavailable_ShowsPasswordOnly(
        AuthorizationResult result)
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForQuickUnlock);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        state.Lock();
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();

        await sut.TryQuickUnlockAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.False(sut.IsBiometricUnlockVisible);
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.False(sut.QuickUnlockCommand.CanExecute(null));
        Assert.False(sut.IsShellVisible);
        Assert.NotEmpty(sut.QuickUnlockMessage);
    }

    [Fact]
    public async Task TryQuickUnlockAsync_WhenPasswordIsRequired_ShowsRecoveryGate()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        authorization.Setup(value => value.TryUnlockWithHelloAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.PasswordRequired);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();
        await sut.LockAsync();

        await sut.TryQuickUnlockAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsUnlockVisible);
        Assert.False(sut.IsShellVisible);
    }

    [Fact]
    public async Task UsePasswordFallbackAsync_DoesNotChangeQuickUnlockPreference()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.PlatformQuickUnlock);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.IsHelloAvailableAsync()).ReturnsAsync(true);
        using var sut = CreateSut(coordinator.Object, authorization.Object);
        await sut.InitializeAsync();
        await sut.LockAsync();

        await sut.UsePasswordFallbackAsync();

        Assert.True(sut.IsQuickUnlockVisible);
        Assert.False(sut.IsQuickUnlockAvailable);
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.True(sut.IsUnlockVisible);
        Assert.Equal(PreferredUnlockMethod.PlatformQuickUnlock, state.PreferredUnlockMethod);
    }

    [Fact]
    public async Task LockAsync_AfterSettings_ReopensSettingsAfterPasswordUnlock()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.Password);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.TryUnlockWithPasswordAsync("test-password"))
            .Callback(state.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var manager = new Mock<IAccountManager>();
        manager.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        using var sut = CreateSut(
            coordinator.Object,
            authorization.Object,
            accountManager: manager.Object);
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();

        await sut.LockAsync();

        Assert.False(sut.IsSettingsVisible);
        Assert.True(sut.IsPasswordUnlockVisible);

        sut.PasswordUnlock.Password = "test-password";
        await sut.PasswordUnlock.UnlockAsync();
        await WaitUntilAsync(() => sut.IsSettingsVisible);

        Assert.True(sut.IsShellVisible);
        Assert.True(sut.IsSettingsVisible);
    }

    [Fact]
    public async Task LockAsync_WhileEditingExistingAccount_ReloadsPersistedEditorById()
    {
        var account = new Account(Guid.NewGuid(), "Persisted issuer", "JBSWY3DPEHPK3PXP", "user");
        IReadOnlyList<Account> stored = [account];
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var state = CreateAuthorizationState(PreferredUnlockMethod.Password);
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.Lock()).Callback(state.Lock);
        authorization.Setup(value => value.TryUnlockWithPasswordAsync("test-password"))
            .Callback(state.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var manager = new Mock<IAccountManager>();
        manager.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(stored));
        using var sut = CreateSut(
            coordinator.Object,
            authorization.Object,
            accountManager: manager.Object);
        await sut.InitializeAsync();
        sut.AccountList.SelectedAccount = Assert.Single(sut.AccountList.Accounts);
        await sut.AccountList.BeginEditAsync();
        sut.AccountList.EditorIssuer = "Unsaved draft";

        await sut.LockAsync();

        Assert.False(sut.AccountList.IsEditorVisible);
        Assert.Empty(sut.AccountList.EditorSecret);

        sut.PasswordUnlock.Password = "test-password";
        await sut.PasswordUnlock.UnlockAsync();
        await WaitUntilAsync(() => sut.AccountList.IsEditorVisible);

        Assert.Equal("Persisted issuer", sut.AccountList.EditorIssuer);
        Assert.Equal(account.Secret, sut.AccountList.EditorSecret);
        Assert.Equal(account.ID, sut.AccountList.SelectedAccount?.Id);
    }

    [Fact]
    public void PrepareForShutdown_LocksOnceAndHidesAuthorizedSurfaces()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        var authorization = new Mock<IAuthorizationService>();
        using var accounts = new AccountListViewModel(
            Mock.Of<IAccountManager>(),
            Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(),
            Mock.Of<IAccountQrCodeService>(),
            Mock.Of<IAvaloniaQrImageFactory>(),
            Mock.Of<IAvaloniaDialogService>(),
            CreateLocalization());
        using var sut = new MainWindowViewModel(
            coordinator.Object,
            authorization.Object,
            new PasswordUnlockViewModel(authorization.Object, CreateLocalization()),
            CreatePasswordSetup(authorization.Object),
            accounts,
            CreateSettingsPage(),
            CreateAuthorizationSettings(authorization.Object),
            CreateFilePicker(),
            CreateCameraScanner(),
            CreateUpdateCheck(),
            CreateDiagnostics(),
            CreateLocalization(),
            Mock.Of<IAvaloniaCameraScannerDialogService>());

        sut.PrepareForShutdown();
        sut.PrepareForShutdown();

        authorization.Verify(value => value.Lock(), Times.Once);
        Assert.False(sut.IsPasswordUnlockVisible);
        Assert.False(sut.IsAccountListVisible);
        Assert.False(sut.IsSettingsVisible);
        Assert.Contains("closing", sut.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuthorizedNavigation_PreservesActivePageBehindModalSettingsWindow()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyForUnlock);
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.TryUnlockWithPasswordAsync("test-password"))
            .ReturnsAsync(AuthorizationResult.Success);
        var manager = new Mock<IAccountManager>();
        manager.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        var password = new PasswordUnlockViewModel(authorization.Object, CreateLocalization());
        using var accounts = new AccountListViewModel(
            manager.Object,
            Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(),
            Mock.Of<IAccountQrCodeService>(),
            Mock.Of<IAvaloniaQrImageFactory>(),
            Mock.Of<IAvaloniaDialogService>(),
            CreateLocalization());
        using var sut = new MainWindowViewModel(
            coordinator.Object,
            authorization.Object,
            password,
            CreatePasswordSetup(authorization.Object),
            accounts,
            CreateSettingsPage(),
            CreateAuthorizationSettings(authorization.Object),
            CreateFilePicker(),
            CreateCameraScanner(),
            CreateUpdateCheck(),
            CreateDiagnostics(),
            CreateLocalization(),
            Mock.Of<IAvaloniaCameraScannerDialogService>());
        await sut.InitializeAsync();
        password.Password = "test-password";

        await password.UnlockAsync();

        Assert.True(sut.IsShellVisible);
        Assert.True(sut.IsAccountListVisible);
        Assert.False(sut.IsToolsVisible);
        Assert.False(sut.IsSettingsVisible);

        await sut.ShowToolsAsync();
        Assert.False(sut.IsAccountListVisible);
        Assert.True(sut.IsToolsVisible);
        Assert.False(sut.IsSettingsVisible);

        await sut.ShowSettingsAsync();
        Assert.False(sut.IsAccountListVisible);
        Assert.True(sut.IsToolsVisible);
        Assert.True(sut.IsSettingsVisible);
        Assert.True(sut.CloseSettingsCommand.CanExecute(null));
        Assert.False(sut.LockCommand.CanExecute(null));
        Assert.False(sut.ToggleSearchCommand.CanExecute(null));
        Assert.False(sut.BeginAddAccountCommand.CanExecute(null));

        await sut.CloseSettingsAsync();
        Assert.False(sut.IsAccountListVisible);
        Assert.True(sut.IsToolsVisible);
        Assert.False(sut.IsSettingsVisible);
        Assert.True(sut.LockCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("security-authorization")]
    [InlineData("security-and-miscellaneous-settings")]
    [InlineData("import-export")]
    [InlineData("about-log-folder")]
    [InlineData("about-updates")]
    [InlineData("about-diagnostics")]
    public void SettingsNotifications_FromEveryTabUseTheWindowOverlay(string sourceName)
    {
        using var sut = CreateSut(Mock.Of<IAvaloniaStartupCoordinator>());
        var source = sourceName switch
        {
            "security-authorization" => sut.AuthorizationSettings.Notification,
            "security-and-miscellaneous-settings" => sut.SettingsPage.SettingsNotification,
            "import-export" => sut.NativeFilePicker.Notification,
            "about-log-folder" => sut.SettingsPage.LogFolderNotification,
            "about-updates" => sut.UpdateCheck.Notification,
            "about-diagnostics" => sut.Diagnostics.Notification,
            _ => throw new ArgumentOutOfRangeException(nameof(sourceName))
        };

        source.ShowPersistent("Synthetic settings notice", NotificationSeverity.Error);

        Assert.Equal("Synthetic settings notice", sut.SettingsNotification.Text);
        Assert.Equal(NotificationSeverity.Error, sut.SettingsNotification.Severity);
    }

    [Fact]
    public void ChangingSettingsTab_ClearsContextualNotifications()
    {
        using var sut = CreateSut(Mock.Of<IAvaloniaStartupCoordinator>());
        sut.NativeFilePicker.Notification.ShowPersistent(
            "Synthetic import notice",
            NotificationSeverity.Information);
        Assert.True(sut.SettingsNotification.HasMessage);

        sut.SelectedSettingsTabIndex = 2;

        Assert.False(sut.SettingsNotification.HasMessage);
        Assert.False(sut.NativeFilePicker.Notification.HasMessage);
    }

    [Fact]
    public async Task SettingsWindowOverlay_AlwaysDismissesRecoverableErrors()
    {
        using var sut = CreateSut(
            Mock.Of<IAvaloniaStartupCoordinator>(),
            Mock.Of<IAuthorizationService>(),
            settingsNotificationDuration: TimeSpan.FromMilliseconds(20));

        sut.Diagnostics.Notification.ShowPersistent(
            "Synthetic recoverable error",
            NotificationSeverity.Error);
        await WaitUntilAsync(() => !sut.SettingsNotification.HasMessage);

        Assert.Empty(sut.SettingsNotification.Text);
        Assert.False(sut.SettingsNotification.HasMessage);
    }

    [Fact]
    public async Task ToolbarSearch_TogglesClearsAndReturnsToAccounts()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        using var sut = CreateSut(coordinator.Object);
        await sut.InitializeAsync();

        await sut.ToggleSearchAsync();
        Assert.True(sut.IsSearchVisible);
        sut.AccountList.SearchText = "github";

        await sut.ToggleSearchAsync();
        Assert.False(sut.IsSearchVisible);
        Assert.Empty(sut.AccountList.SearchText);

        await sut.ShowToolsAsync();
        await sut.ToggleSearchAsync();
        Assert.True(sut.IsAccountListVisible);
        Assert.False(sut.IsToolsVisible);
        Assert.True(sut.IsSearchVisible);
    }

    [Fact]
    public async Task ScanQrAsync_WhenUnlocked_OpensScannerDialogDirectly()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var scannerDialogs = new Mock<IAvaloniaCameraScannerDialogService>();
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            scannerDialogs.Object);
        await sut.InitializeAsync();

        await sut.ScanQrAsync();

        scannerDialogs.Verify(value => value.ShowAsync(
            sut.CameraScanner,
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.True(sut.IsAccountListVisible);
        Assert.False(sut.IsToolsVisible);
    }

    [Fact]
    public async Task ScanQrAsync_WhenAccountIsUnchangedDuplicate_ShowsResultWithoutReloadingList()
    {
        const string payload = "otpauth://totp/Example:alice?secret=JBSWY3DPEHPK3PXP";
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var runner = new Mock<IQrScannerRunner>();
        runner.Setup(value => value.RunAsync(
                It.IsAny<CancellationToken>(),
                It.IsAny<Action<byte[]>>(),
                It.IsAny<Action>(),
                It.IsAny<Action>()))
            .ReturnsAsync(QrScannerRunResult.Decoded(payload));
        var validator = new Mock<IQrPayloadValidator>();
        validator.Setup(value => value.Validate(payload))
            .Returns(new QrPayloadValidationResult(true, "Example", "alice"));
        var import = new Mock<IQrAccountImportService>();
        import.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.DuplicateUnchanged,
                Guid.NewGuid(),
                "Example",
                "alice")));
        var resultDialogs = new Mock<IAvaloniaDialogService>();
        using var scanner = CreateCameraScanner(runner.Object, validator.Object, import.Object, resultDialogs.Object);
        var scannerDialogs = new Mock<IAvaloniaCameraScannerDialogService>();
        scannerDialogs.Setup(value => value.ShowAsync(
                scanner,
                It.IsAny<CancellationToken>()))
            .Returns(() => scanner.StartAsync());
        var accounts = new Mock<IAccountManager>();
        using var sut = CreateSut(
            coordinator.Object,
            Mock.Of<IAuthorizationService>(),
            scannerDialogs.Object,
            accounts.Object,
            cameraScanner: scanner);
        await sut.InitializeAsync();
        accounts.Invocations.Clear();
        var previousNotice = sut.AccountList.Notification.Text;

        await sut.ScanQrAsync();

        resultDialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<TOTP.Avalonia.Shared.Import.ImportResultPresentation>(result => result.Metrics[3].Count == "1"
                && result.Metrics[4].Count == "0"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(previousNotice, sut.AccountList.Notification.Text);
        accounts.Verify(
            value => value.GetAllOtpEntriesSortedAsync(),
            Times.Never);
    }

    [Fact]
    public async Task HandleWindowMinimizedAsync_WhenPolicyEnabled_LocksAuthorizedShell()
    {
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(AvaloniaStartupOutcome.ReadyUnlocked);
        var authorization = new Mock<IAuthorizationService>();
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings
        {
            LockOnMinimize = true
        });
        using var sut = new MainWindowViewModel(
            coordinator.Object,
            authorization.Object,
            new PasswordUnlockViewModel(authorization.Object, CreateLocalization()),
            CreatePasswordSetup(authorization.Object),
            new AccountListViewModel(
                Mock.Of<IAccountManager>(),
                Mock.Of<IAccountTotpService>(),
                Mock.Of<IAsyncClipboardService>(),
                Mock.Of<IAccountQrCodeService>(),
                Mock.Of<IAvaloniaQrImageFactory>(),
                Mock.Of<IAvaloniaDialogService>(),
                CreateLocalization()),
            CreateSettingsPage(),
            CreateAuthorizationSettings(authorization.Object),
            CreateFilePicker(),
            CreateCameraScanner(),
            CreateUpdateCheck(),
            CreateDiagnostics(),
            CreateLocalization(),
            Mock.Of<IAvaloniaCameraScannerDialogService>(),
            settings.Object);
        await sut.InitializeAsync();

        await sut.HandleWindowMinimizedAsync();

        authorization.Verify(value => value.Lock(), Times.Once);
        Assert.True(sut.IsPasswordUnlockVisible);
        Assert.False(sut.IsShellVisible);
    }

    private static MainWindowViewModel CreateSut(IAvaloniaStartupCoordinator coordinator) =>
        CreateSut(coordinator, Mock.Of<IAuthorizationService>());

    private static MainWindowViewModel CreateSut(
        IAvaloniaStartupCoordinator coordinator,
        IAuthorizationService authorization,
        IAvaloniaCameraScannerDialogService? scannerDialogs = null,
        IAccountManager? accountManager = null,
        NativeFilePickerViewModel? nativeFilePicker = null,
        IAvaloniaLocalizationService? localization = null,
        IdleMonitoringBackgroundService? idleLockPolicy = null,
        UpdateCheckViewModel? updateCheck = null,
        TimeSpan? settingsNotificationDuration = null,
        CameraScannerViewModel? cameraScanner = null,
        OnboardingPreviewOptions? onboardingPreviewOptions = null,
        IAvaloniaDialogService? dialogs = null,
        ILegacyVaultRecoveryService? legacyVaultRecovery = null,
        AuthorizationSettingsViewModel? authorizationSettings = null,
        ISettingsService? settingsService = null,
        DiagnosticsViewModel? diagnostics = null,
        SettingsPageViewModel? settingsPage = null,
        IAppearanceSettingsService? appearanceSettings = null) =>
        new(
            coordinator,
            authorization,
            new PasswordUnlockViewModel(authorization, CreateLocalization()),
            CreatePasswordSetup(authorization),
            new AccountListViewModel(
                accountManager ?? Mock.Of<IAccountManager>(),
                Mock.Of<IAccountTotpService>(),
                Mock.Of<IAsyncClipboardService>(),
                Mock.Of<IAccountQrCodeService>(),
                Mock.Of<IAvaloniaQrImageFactory>(),
                Mock.Of<IAvaloniaDialogService>(),
                CreateLocalization()),
            settingsPage ?? CreateSettingsPage(),
            authorizationSettings ?? CreateAuthorizationSettings(authorization),
            nativeFilePicker ?? CreateFilePicker(),
            cameraScanner ?? CreateCameraScanner(),
            updateCheck ?? CreateUpdateCheck(),
            diagnostics ?? CreateDiagnostics(),
            localization ?? CreateLocalization(),
            scannerDialogs ?? Mock.Of<IAvaloniaCameraScannerDialogService>(),
            settingsService: settingsService,
            idleLockPolicy: idleLockPolicy,
            settingsNotificationDuration: settingsNotificationDuration,
            onboardingPreviewOptions: onboardingPreviewOptions,
            dialogs: dialogs,
            legacyVaultRecovery: legacyVaultRecovery,
            appearanceSettings: appearanceSettings);

    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        for (var attempt = 0; attempt < 100 && !predicate(); attempt++)
            await Task.Delay(10, global::Xunit.TestContext.Current.CancellationToken);

        Assert.True(predicate());
    }

    private sealed class TestStorageFile(string name, byte[]? content = null) : INativeStorageFile
    {
        public string Name { get; } = name;
        public string? LocalPath => null;
        public Task<Stream> OpenReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream(content ?? [], writable: false));
        public Task<Stream> OpenWriteAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream());
        public Task DeleteAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long GetTimestamp() => _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }

    private static AuthorizationState CreateAuthorizationState(PreferredUnlockMethod preference)
    {
        var state = new AuthorizationState();
        state.SetConfiguration(true, preference);
        state.Unlock();
        return state;
    }

    private static SettingsPageViewModel CreateSettingsPage()
    {
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings());
        return new SettingsPageViewModel(settings.Object);
    }

    private static AuthorizationSettingsViewModel CreateAuthorizationSettings(
        IAuthorizationService authorization)
    {
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        return new AuthorizationSettingsViewModel(
            authorization,
            Mock.Of<IAvaloniaDialogService>(),
            CreateLocalization(),
            validation.Object);
    }

    private static NativeFilePickerViewModel CreateFilePicker()
    {
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings());
        return new NativeFilePickerViewModel(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAccountImportService>(),
            Mock.Of<IAvaloniaDialogService>(),
            validation.Object,
            Mock.Of<IPlatformFileSecurity>(),
            settings.Object,
            Mock.Of<IPlatformFolderLauncher>(),
            CreateLocalization());
    }

    private static CameraScannerViewModel CreateCameraScanner(
        IQrScannerRunner? runner = null,
        IQrPayloadValidator? validator = null,
        IQrAccountImportService? import = null,
        IAvaloniaDialogService? dialogs = null) =>
        new(
            runner ?? Mock.Of<IQrScannerRunner>(),
            Mock.Of<IQrImageDecoder>(),
            Mock.Of<IAvaloniaFilePicker>(),
            validator ?? Mock.Of<IQrPayloadValidator>(),
            Mock.Of<IAvaloniaQrImageFactory>(),
            Mock.Of<IUiScheduler>(),
            NullLogger<CameraScannerViewModel>.Instance,
            import ?? Mock.Of<IQrAccountImportService>(),
            dialogs ?? Mock.Of<IAvaloniaDialogService>(),
            CreateLocalization());

    private static UpdateCheckViewModel CreateUpdateCheck()
    {
        var updates = new Mock<IPortableUpdateService>();
        updates.Setup(value => value.CheckAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new PortableUpdateCheckResult(
                PortableUpdateCheckStatus.Disabled)));
        return new UpdateCheckViewModel(
            updates.Object,
            Mock.Of<IUpdateInstallerLauncher>(),
            CreateLocalization());
    }

    private static DiagnosticsViewModel CreateDiagnostics() =>
        new(Mock.Of<ISupportDiagnosticsService>(), CreateLocalization());

    private static PasswordSetupViewModel CreatePasswordSetup(IAuthorizationService authorization)
    {
        var validation = new Mock<IPasswordValidationService>();
        validation.SetupGet(value => value.MinimumLength).Returns(8);
        return new PasswordSetupViewModel(authorization, validation.Object, CreateLocalization());
    }

    private static IAvaloniaLocalizationService CreateLocalization()
    {
        var localization = new Mock<IAvaloniaLocalizationService>();
        localization.Setup(value => value.GetString(It.IsAny<string>()))
            .Returns((string key) => key);
        return localization.Object;
    }
}
