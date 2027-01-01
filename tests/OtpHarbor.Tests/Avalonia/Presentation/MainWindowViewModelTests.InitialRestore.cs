using System.Globalization;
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
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Services;
using TOTP.Localization;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed partial class MainWindowViewModelTests
{
    [Theory]
    [InlineData("standard", true, true)]
    [InlineData("review-duplicate", true, true)]
    [InlineData("cancel-duplicate-review", false, false)]
    [InlineData("replace-duplicate", true, true)]
    [InlineData("legacy-short-password", true, true)]
    [InlineData("cancel-picker", false, false)]
    [InlineData("wrong-password", false, false)]
    [InlineData("cancel-backup-password", false, false)]
    [InlineData("cancel-new-password", false, false)]
    [InlineData("plaintext", false, false)]
    [InlineData("empty", false, false)]
    [InlineData("vault-conflict", true, false)]
    [InlineData("restore-failed", true, true)]
    public async Task InitialRestore_PasswordSubmissionAuthorizesRestoreBeforeConfigurationAndWrites(
        string scenario, bool shouldConfigure, bool shouldCommit)
    {
        const string replacementPassword = "synthetic-replacement-password";
        var shortPassword = scenario is "legacy-short-password" or "cancel-new-password";
        var backupPassword = shortPassword ? "demo" : "synthetic-export-password";
        var restorePassword = shortPassword ? replacementPassword : backupPassword;
        var cancellationToken = TestContext.Current.CancellationToken;
        var catalog = new AvaloniaStringCatalog();
        var culture = CultureInfo.GetCultureInfo("fr");
        var localization = new AvaloniaLocalizationService(new ResourceDictionary(), catalog);
        localization.ApplyCulture(culture.Name);
        var reader = new ExportService(NullLogger<ExportService>.Instance);
        using var buffer = new MemoryStream();
        var incoming = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP", "sample@example.invalid");
        var replaceDuplicate = scenario == "replace-duplicate";
        var hasDuplicate = scenario is "review-duplicate" or "cancel-duplicate-review" || replaceDuplicate;
        Account[] entries = scenario == "empty" ? [] : hasDuplicate
            ? [incoming, new Account(Guid.NewGuid(), incoming.Issuer, incoming.Secret, incoming.AccountName, 60)]
            : [incoming];
        var exported = scenario == "plaintext"
            ? await reader.ExportToStreamAsync(entries, buffer, ExportFileFormat.Json, cancellationToken)
            : await reader.ExportToEncryptedStreamAsync(entries, backupPassword, buffer, ExportFileFormat.Json, cancellationToken);
        Assert.True(exported.IsSuccess);

        var steps = new List<string>();
        var state = new AuthorizationState();
        var authorization = new Mock<IAuthorizationService>();
        authorization.SetupGet(service => service.State).Returns(state);
        authorization.Setup(service => service.ConfigurePasswordAsync(restorePassword, restorePassword)).ReturnsAsync(() =>
        {
            Assert.Contains("authenticated", steps);
            if (hasDuplicate) Assert.Contains("reviewed duplicate", steps);
            if (shortPassword) Assert.Contains("new password confirmed", steps);
            steps.Add("configure");
            if (scenario == "vault-conflict") return AuthorizationResult.ExistingVaultConflict;
            state.SetConfiguration(true, PreferredUnlockMethod.Password);
            state.Unlock();
            return AuthorizationResult.Success;
        });
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(service => service.GetAllOtpEntriesSortedAsync()).ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        accounts.Setup(service => service.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        accounts.Setup(service => service.ReadImportSnapshotAsync()).ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.Setup(service => service.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync((AccountVaultSnapshot _, IReadOnlyCollection<Account> restored) =>
            {
                Assert.True(state.IsConfigured && state.IsUnlocked);
                var account = Assert.Single(restored);
                Assert.Equal(incoming.ID, account.ID);
                Assert.Equal(replaceDuplicate ? 60 : incoming.PeriodSeconds, account.PeriodSeconds);
                steps.Add("commit");
                return scenario == "restore-failed" ? Result.Fail("Write failed") : Result.Ok();
            });
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(service => service.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(scenario == "cancel-picker" ? null : new TestStorageFile(shortPassword ? "fixture.totp" : "fixture.otphbp", buffer.ToArray()));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(service => service.PromptForPasswordAsync(It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (PasswordDialogRequest request, CancellationToken token) =>
            {
                Assert.False(state.IsConfigured);
                Assert.NotNull(request.ValidateAsync);
                Assert.Equal(catalog.Get(AvaloniaStringKeys.RestoreBackup, culture), request.ConfirmText);
                if (request.RequireConfirmation)
                {
                    Assert.False(request.IsBackupUnlock);
                    Assert.Equal(catalog.Get(AvaloniaStringKeys.InitialRestoreNewPasswordHelp, culture), request.Message);
                    Assert.NotNull(await request.ValidateAsync(backupPassword, token));
                    if (scenario == "cancel-new-password") return null;
                    Assert.Null(await request.ValidateAsync(replacementPassword, token));
                    steps.Add("new password confirmed");
                    return replacementPassword;
                }

                Assert.True(request.IsBackupUnlock);
                Assert.Equal(catalog.Get(FileImportStringKeys.BackupPasswordTitle, culture), request.Title);
                Assert.Equal(catalog.Get(AvaloniaStringKeys.InitialRestoreExportPasswordHelp, culture), request.Message);
                if (scenario == "cancel-backup-password") return null;
                if (scenario == "wrong-password")
                {
                    Assert.NotNull(await request.ValidateAsync("synthetically incorrect", token));
                    return null;
                }
                Assert.Null(await request.ValidateAsync(backupPassword, token));
                steps.Add("authenticated");
                return backupPassword;
            });
        dialogs.Setup(service => service.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ImportReviewViewModel review, CancellationToken _) =>
            {
                Assert.False(state.IsConfigured);
                Assert.Equal(catalog.Get(CommonStringKeys.ImportReviewNewVaultBackupTitle, culture), review.Title);
                Assert.Equal(1, review.ImportCount);
                Assert.Equal(ImportReviewCategory.Duplicates, review.SelectedCategory.Category);
                var row = Assert.Single(review.VisibleRows);
                Assert.True(row.MatchesEarlierBackupEntry);
                Assert.Equal(incoming.AccountName, row.AccountName);
                Assert.Equal(catalog.Get(ReviewStringKeys.Skip, culture), row.ActionSummary);
                Assert.False(row.CanKeepBoth);
                if (replaceDuplicate) row.IsReplace = true;
                Assert.Equal(1, review.ImportCount);
                steps.Add("reviewed duplicate");
                return scenario == "cancel-duplicate-review" ? null : review.CreateResolution();
            });
        string? skippedDetails = null;
        dialogs.Setup(service => service.ShowInitialRestoreResultAsync(It.IsAny<ImportResultPresentation>(), It.IsAny<CancellationToken>()))
            .Callback<ImportResultPresentation, CancellationToken>((result, _) => skippedDetails = result.SkippedDetails)
            .Returns(Task.CompletedTask);
        var preferences = new AppSettings();
        var settings = Mock.Of<ISettingsService>(service => service.Current == preferences);
        var filePicker = new NativeFilePickerViewModel(picker.Object, reader, accounts.Object,
            new AccountImportService(accounts.Object, authorization: state), dialogs.Object, new PasswordValidationService(),
            Mock.Of<IPlatformFileSecurity>(), settings, Mock.Of<IPlatformFolderLauncher>(), localization);
        var coordinator = new Mock<IAvaloniaStartupCoordinator>();
        coordinator.Setup(service => service.InitializeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(AvaloniaStartupOutcome.ReadyForPasswordSetup);
        using var model = CreateSut(coordinator.Object, authorization.Object, accountManager: accounts.Object,
            nativeFilePicker: filePicker, localization: localization);

        await model.InitializeAsync();
        Assert.False(model.RestoreInitialBackupCommand.CanExecute(null));
        await model.FinishOnboardingAsync();
        Assert.True(model.RestoreInitialBackupCommand.CanExecute(null));
        await model.RestoreInitialBackupAsync();

        authorization.Verify(service => service.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()), shouldConfigure ? Times.Once() : Times.Never());
        authorization.Verify(service => service.CompleteInitialQuickUnlockSetupAsync(null, It.IsAny<CancellationToken>()),
            shouldCommit ? Times.Once() : Times.Never());
        accounts.Verify(service => service.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), shouldCommit ? Times.Once() : Times.Never());
        Assert.Equal(shouldCommit, state.IsConfigured);
        Assert.Equal(!shouldCommit, model.IsPasswordSetupVisible);
        Assert.Equal(shouldCommit, model.IsShellVisible);
        Assert.False(model.PasswordSetup.IsBusy);
        if (scenario == "restore-failed")
            Assert.Equal(catalog.Get(AvaloniaStringKeys.InitialRestoreIncomplete, culture), model.StatusText);
        dialogs.Verify(service => service.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        dialogs.Verify(service => service.ShowInitialRestoreResultAsync(It.IsAny<ImportResultPresentation>(), It.IsAny<CancellationToken>()),
            shouldCommit && scenario != "restore-failed" ? Times.Once() : Times.Never());
        dialogs.Verify(service => service.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()),
            hasDuplicate ? Times.Once() : Times.Never());
        if (hasDuplicate && shouldCommit)
            Assert.Equal(string.Format(culture, catalog.Get(CommonStringKeys.ImportResultSkippedDuplicateEntries, culture), 1), skippedDetails);
        if (shouldCommit)
        {
            await model.RestoreInitialBackupAsync();
            picker.Verify(service => service.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
