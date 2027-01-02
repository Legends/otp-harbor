using System.IO.Compression;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Core.Backup;
using TOTP.Core.Enums;
using TOTP.Core.Models;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Models;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed partial class MobileShellViewModelTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task FirstInstall_ShowsNextTokenUnlessTheUserTurnsItOff(bool skipIntroduction, bool turnOff)
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret);
        var context = CreateContext(isConfigured: false, accounts: [account]);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.ConfigurePasswordAsync("synthetic setup", "synthetic setup"))
            .Callback(() =>
            {
                context.State.SetConfiguration(true, PreferredUnlockMethod.Password);
                context.State.Unlock();
            })
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult> { [account.ID] = new("123456", 5, 30, "654321") },
                new HashSet<Guid>())));

        await sut.InitializeAsync();
        Assert.True(sut.ShowNextToken);
        if (!skipIntroduction)
        {
            await sut.NextOnboardingAsync();
            await sut.NextOnboardingAsync();
            await sut.NextOnboardingAsync();
            Assert.True(sut.IsOnboardingPreferencesVisible);
            if (turnOff) sut.ShowNextToken = false;
        }

        await sut.FinishOnboardingAsync();
        sut.SetupPassword = sut.SetupConfirmation = "synthetic setup";
        await sut.ConfigureAsync();
        sut.ChooseInitialMasterPasswordCommand.Execute(null);
        await WaitUntilAsync(() => sut.IsAccountListVisible && !sut.IsBusy);

        var row = Assert.Single(sut.Accounts);
        await WaitUntilAsync(() => row.DisplayNextCode == "654 321");
        Assert.Equal(!turnOff, sut.ShowNextToken);
        Assert.Equal(!turnOff, row.HasVisibleNextCode);
        context.Settings.Verify(value => value.SaveAsync(), Times.Exactly(turnOff ? 1 : 0));
    }

    [Fact]
    public async Task Onboarding_OnlyPreferencePageCanSaveThemeAndLayout()
    {
        bool? storedLayout = true;
        var layout = new Mock<IMobileAccountLayoutPreference>();
        layout.Setup(value => value.ReadExpandedAsync()).ReturnsAsync(() => storedLayout);
        layout.Setup(value => value.SaveExpandedAsync(false))
            .Callback(() => storedLayout = false).ReturnsAsync(true);
        var context = CreateContext(isConfigured: false, cultureName: "de", accountLayoutPreference: layout.Object);
        using var sut = context.Sut;
        await sut.InitializeAsync();
        Assert.True(sut.ShowNextToken);

        await sut.SelectThemeAsync(AppThemePreference.Light);
        await sut.SelectAccountLayoutAsync(expanded: false);
        Assert.True(sut.IsDarkThemeSelected);
        Assert.True(sut.UseExpandedAccountLayout);

        await sut.NextOnboardingAsync();
        await sut.NextOnboardingAsync();
        Assert.True(sut.IsOnboardingProtectionVisible);
        Assert.False(sut.SelectLightThemeCommand.CanExecute(null));
        Assert.False(sut.SelectCompactAccountLayoutCommand.CanExecute(null));
        await sut.NextOnboardingAsync();
        Assert.True(sut.IsOnboardingPreferencesVisible);
        Assert.False(sut.NextOnboardingCommand.CanExecute(null));
        await sut.SelectThemeAsync(AppThemePreference.Light);
        await sut.SelectAccountLayoutAsync(expanded: false);
        sut.ShowNextToken = false;
        Assert.True(sut.IsLightThemeSelected);
        Assert.True(sut.UseCompactAccountLayout);
        Assert.Equal("Wählen Sie, wie Konten angezeigt werden.", sut.OnboardingPersonalizeDetailText);
        Assert.Equal("Weiter zur Tresoreinrichtung", sut.OnboardingFinishText);
        context.Settings.Verify(value => value.SaveAsync(), Times.Once);

        await sut.PreviousOnboardingAsync();
        Assert.False(sut.SelectDarkThemeCommand.CanExecute(null));
        Assert.False(sut.SelectExpandedAccountLayoutCommand.CanExecute(null));
        await sut.NextOnboardingAsync();
        Assert.True(sut.IsLightThemeSelected);
        Assert.True(sut.UseCompactAccountLayout);
        Assert.False(sut.ShowNextToken);
        layout.Verify(value => value.SaveExpandedAsync(false), Times.Once);
    }

    [Fact]
    public async Task Onboarding_FailedLayoutSaveRetainsPreviewAndAllowsRetry()
    {
        var layout = new Mock<IMobileAccountLayoutPreference>();
        layout.Setup(value => value.ReadExpandedAsync()).ReturnsAsync(true);
        layout.SetupSequence(value => value.SaveExpandedAsync(false)).ReturnsAsync(false).ReturnsAsync(true);
        var context = CreateContext(isConfigured: false, cultureName: "zh-Hans", accountLayoutPreference: layout.Object);
        using var sut = context.Sut;
        await sut.InitializeAsync();
        sut.SelectOnboardingStepCommand.Execute(3);

        await sut.SelectAccountLayoutAsync(expanded: false);
        Assert.True(sut.UseExpandedAccountLayout);
        Assert.Equal(context.Strings.Get(MobileStringKeys.SettingsSaveFailed), sut.NotificationText);
        Assert.True(sut.SelectCompactAccountLayoutCommand.CanExecute(null));

        await sut.SelectAccountLayoutAsync(expanded: false);
        Assert.True(sut.UseCompactAccountLayout);
        Assert.Empty(sut.NotificationText);
    }

    [Fact]
    public async Task Onboarding_AccountManagementAndBackupOpeningRequireAnUnlockedVault()
    {
        var context = CreateContext(isConfigured: false);
        using var sut = context.Sut;
        await sut.InitializeAsync();
        await VerifyLockedEntryPointsAsync();
        await sut.FinishOnboardingAsync();
        await VerifyLockedEntryPointsAsync();

        async Task VerifyLockedEntryPointsAsync()
        {
            await sut.BeginAddAsync();
            await sut.ScanQrAsync();
            await sut.ImportQrImageAsync();
            await sut.ImportAccountFileAsync();
            await sut.ImportBackupAsync();
            Assert.False(sut.IsEditorVisible);
            Assert.False(sut.IsAccountListVisible);
            Assert.False(sut.ImportBackupCommand.CanExecute(null));
            context.QrScanner.Verify(value => value.ScanAsync(It.IsAny<CancellationToken>()), Times.Never);
            context.QrScanner.Verify(value => value.PickImageAsync(It.IsAny<CancellationToken>()), Times.Never);
            context.Documents.Verify(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()), Times.Never);
            context.Documents.Verify(value => value.OpenEncryptedBackupAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [Theory]
    [InlineData("backup.otphbp", "synthetic backup password", false, false, null)]
    [InlineData("backup.totp", "short", false, false, null)]
    [InlineData("backup.otphbackup", "synthetic master password", true, false, null)]
    [InlineData("backup.otphbp", "synthetic backup password", false, true, AccountImportConflictAction.Skip)]
    [InlineData("backup.otphbp", "synthetic backup password", false, false, AccountImportConflictAction.Replace)]
    [InlineData("backup.otphbp", "synthetic backup password", false, false, AccountImportConflictAction.Skip)]
    public async Task InitialRestore_SelectsAndAuthenticatesBackupBeforeConfiguringOrWritingVault(
        string fileName, string backupPassword, bool automatic, bool cancelReview, AccountImportConflictAction? duplicateAction)
    {
        const string replacementPassword = "synthetic replacement";
        var needsReplacement = backupPassword.Length < 8;
        var vaultPassword = needsReplacement ? replacementPassword : backupPassword;
        var backup = new Mock<IAutomaticBackupCoordinator>();
        backup.SetupGet(value => value.Status).Returns(AutomaticBackupStatus.NotConfigured);
        backup.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok());
        var context = CreateContext(isConfigured: false, cultureName: "de", automaticBackup: backup.Object);
        using var sut = context.Sut;
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "sample@example.invalid");
        Account[] backupAccounts = duplicateAction is null ? [account] :
            [account, new Account(Guid.NewGuid(), account.Issuer, account.Secret, account.AccountName, 60)];
        context.Authorization.Setup(value => value.ConfigurePasswordAsync(vaultPassword, vaultPassword))
            .Callback(() =>
            {
                context.State.SetConfiguration(true, PreferredUnlockMethod.Password);
                context.State.Unlock();
            })
            .ReturnsAsync(AuthorizationResult.Success);
        using var encrypted = new MemoryStream();
        var reader = new ExportService(NullLogger<ExportService>.Instance, context.AutomaticBackupSnapshots.Object);
        if (automatic)
        {
            using var zip = new ZipArchive(encrypted, ZipArchiveMode.Create, leaveOpen: true);
            using var manifest = new StreamWriter(zip.CreateEntry("manifest.json").Open());
            manifest.Write($"{{\"format\":\"{AutomaticBackupPackageV2Codec.FormatIdentifier}\"}}");
            context.AutomaticBackupSnapshots.Setup(value => value.ReadAccountsAsync(
                    It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Stream _, string password, CancellationToken _) => password == backupPassword
                    ? Result.Ok<IReadOnlyList<Account>>([account])
                    : Result.Fail<IReadOnlyList<Account>>("Synthetic wrong password"));
        }
        else
        {
            Assert.True((await reader.ExportToEncryptedStreamAsync(
                backupAccounts, backupPassword, encrypted, ExportFileFormat.Json,
                global::Xunit.TestContext.Current.CancellationToken)).IsSuccess);
        }
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                Assert.False(context.State.IsConfigured);
                Assert.False(sut.IsImportBackupPasswordVisible);
                Assert.Empty(sut.SetupPassword);
                return new MobileReadableDocument(new MemoryStream(encrypted.ToArray()), fileName);
            });
        context.ExportService.Setup(value => value.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), fileName,
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream stream, string name, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> choose,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                reader.ImportFromStreamWithFormatSelectionAsync(stream, name, choose, unlock, token));
        var import = new AccountImportService(context.AccountManager.Object, authorization: context.State);
        context.AccountImport.Setup(value => value.PreviewNewVaultRestoreAsync(It.IsAny<IReadOnlyList<Account>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> accounts, CancellationToken token) => import.PreviewNewVaultRestoreAsync(accounts, token));
        context.AccountImport.Setup(value => value.PrepareNewVaultRestoreAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<AccountImportResolution>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> accounts, AccountImportResolution resolution, CancellationToken token) =>
                import.PrepareNewVaultRestoreAsync(accounts, resolution, token));
        context.AccountImport.Setup(value => value.RestoreBackupWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> accounts, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> review, CancellationToken ct) =>
                import.RestoreBackupWithConflictResolutionAsync(accounts, review, ct));
        context.AccountManager.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        context.AccountManager.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback((AccountVaultSnapshot _, IReadOnlyCollection<Account> accounts) =>
            {
                Assert.True(context.State.IsUnlocked);
                var restored = Assert.Single(accounts);
                Assert.Equal(account.Issuer, restored.Issuer);
                Assert.Equal(duplicateAction == AccountImportConflictAction.Replace ? 60 : account.PeriodSeconds, restored.PeriodSeconds);
            })
            .ReturnsAsync(Result.Ok());

        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();
        Assert.True(sut.RestoreInitialBackupCommand.CanExecute(null));
        var restoring = sut.RestoreInitialBackupAsync();
        await WaitUntilAsync(() => sut.IsImportBackupPasswordVisible || restoring.IsCompleted);
        Assert.True(sut.IsImportBackupPasswordVisible, sut.NotificationText);
        Assert.Equal(automatic ? sut.MasterPasswordText : sut.BackupPasswordText, sut.ImportBackupPasswordLabel);
        Assert.StartsWith(automatic ? "Geben Sie das Masterpasswort" : "Geben Sie das Passwort", sut.ImportBackupPasswordHelp);
        Assert.Equal(sut.ImportBackupText, sut.ImportBackupUnlockText);
        Assert.False(sut.ConfigureCommand.CanExecute(null));

        sut.ImportPassword = "wrong password";
        await sut.UnlockImportBackupAsync();
        Assert.True(sut.IsImportBackupPasswordVisible);
        Assert.NotEmpty(sut.ImportBackupPasswordError);
        Assert.Empty(sut.ImportPassword);
        Assert.False(context.State.IsConfigured);

        sut.ImportPassword = backupPassword;
        await sut.UnlockImportBackupAsync();
        if (duplicateAction is not null)
        {
            await WaitUntilAsync(() => sut.ExternalImportReview is not null || restoring.IsCompleted);
            Assert.False(context.State.IsConfigured);
            var review = Assert.IsType<TOTP.Avalonia.Shared.Import.ImportReviewViewModel>(sut.ExternalImportReview);
            var row = Assert.Single(review.VisibleRows);
            Assert.True(row.IsSkip);
            Assert.True(row.IsExpanded);
            Assert.False(row.CanKeepBoth);
            row.IsReplace = duplicateAction == AccountImportConflictAction.Replace;
            Assert.Equal(duplicateAction, row.SelectedAction?.Action);
            Assert.Equal(1, review.ImportCount);
            if (cancelReview) review.CancelCommand.Execute(null);
            else review.ImportCommand.Execute(null);
        }
        if (needsReplacement)
        {
            await WaitUntilAsync(() => sut.IsInitialRestorePasswordSetupVisible);
            Assert.False(context.State.IsConfigured);
            Assert.True(sut.ConfigureCommand.CanExecute(null));
            sut.SetupPassword = sut.SetupConfirmation = replacementPassword;
            await sut.ConfigureAsync();
        }
        if (!cancelReview)
        {
            await WaitUntilAsync(() => sut.IsImportResultVisible || restoring.IsCompleted);
            Assert.True(sut.IsSetupVisible);
            Assert.False(sut.IsImportConfirmationVisible);
            Assert.False(sut.IsInitialQuickUnlockOfferVisible);
            Assert.Equal("1", sut.ImportResult!.Metrics[0].Count);
            Assert.True(await sut.TryHandleBackNavigationAsync());
        }
        await restoring.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        Assert.False(sut.IsImportResultVisible);
        Assert.Equal(!cancelReview, sut.IsInitialQuickUnlockOfferVisible);
        Assert.Equal(cancelReview, sut.IsSetupVisible);
        context.Authorization.Verify(value => value.ConfigurePasswordAsync(vaultPassword, vaultPassword),
            Times.Exactly(cancelReview ? 0 : 1));
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()),
            Times.Exactly(cancelReview ? 0 : 1));
        Assert.False(sut.ConfigureAutomaticBackupCommand.CanExecute(null));
        backup.Verify(value => value.ConfigureAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(sut.SetupPassword);
        Assert.Empty(sut.SetupConfirmation);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InitialRestore_CancellationReturnsToUnconfiguredSetup(bool selectFile, bool startReading)
    {
        var context = CreateContext(isConfigured: false);
        using var sut = context.Sut;
        using var stream = new MemoryStream([1]);
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readResult = new TaskCompletionSource<Result<List<Account>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectFile ? new MobileReadableDocument(stream, "backup.otphbp") : null);
        context.ExportService.Setup(value => value.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), "backup.otphbp",
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream _, string _, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> _,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                unlock(new AccountImportPasswordRequest(false, (_, _) =>
                {
                    readStarted.SetResult();
                    return readResult.Task;
                }), token));

        await sut.InitializeAsync();
        await sut.FinishOnboardingAsync();
        var restoring = sut.RestoreInitialBackupAsync();
        if (selectFile)
        {
            await WaitUntilAsync(() => sut.IsImportBackupPasswordVisible);
            sut.ImportPassword = "synthetic input";
            if (startReading)
            {
                var reading = sut.UnlockImportBackupAsync();
                await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
                sut.OnEnteredBackground(lockImmediately: true);
                Assert.True(stream.CanRead);
                readResult.SetResult(Result.Ok(new List<Account> { new(Guid.NewGuid(), "Example", ValidSecret) }));
                await reading;
            }
            else
            {
                Assert.True(await sut.TryHandleBackNavigationAsync());
                Assert.False(readStarted.Task.IsCompleted);
            }
        }
        await restoring.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        Assert.True(sut.IsSetupVisible);
        Assert.True(sut.RestoreInitialBackupCommand.CanExecute(null));
        Assert.Empty(sut.ImportPassword);
        Assert.False(context.State.IsConfigured);
        context.Authorization.Verify(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        context.AccountManager.Verify(value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }
}
