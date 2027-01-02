using System.ComponentModel;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Avalonia.Controls;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Core.Backup;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Infrastructure.Services;
using TOTP.Avalonia.Shared.Import;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed partial class NativeFilePickerViewModelTests
{
    [Fact]
    public async Task EnteOnlyDeletedEntries_ShowsInformationWithoutPreviewBackupOrCommit()
    {
        var uri = "otpauth://totp/Example:alice?issuer=Example&secret=JBSWY3DPEHPK3PXP&codeDisplay="
            + Uri.EscapeDataString("{\"trashed\":true}");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("renamed.bin", content: System.Text.Encoding.UTF8.GetBytes(uri)));
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        var dialogs = new Mock<IAvaloniaDialogService>(MockBehavior.Strict);
        dialogs.Setup(value => value.ShowMessageAsync(It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var reader = new ExportService(NullLogger<ExportService>.Instance);
        using var sut = Create(picker.Object, reader, accounts.Object, dialogs.Object);
        await sut.ImportAsync();
        dialogs.Verify(value => value.ShowMessageAsync(It.Is<MessageDialogRequest>(request =>
            request.Message == "The export contains no active TOTP accounts. Deleted and non-TOTP entries are excluded."),
            It.IsAny<CancellationToken>()), Times.Once);
        accounts.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnifiedImport_EncryptedBackupUsesPasswordAndNativeIdAwareReviewBeforeAnyWrite(bool conflict, bool accept)
    {
        const string password = "synthetic-backup-password";
        var incoming = new Account(Guid.NewGuid(), "Backup issuer", "JBSWY3DPEHPK3PXP", "backup-name", 60, algorithm: "SHA512", digits: 8);
        var current = new Account(incoming.ID, "Current issuer", "KRSXG5DSNFXGOIDB", "current-name");
        var retained = new Account(Guid.NewGuid(), "Retained", "GEZDGNBVGY3TQOJQ", "user");
        var reader = new TOTP.Infrastructure.Services.ExportService(Microsoft.Extensions.Logging.Abstractions.NullLogger<TOTP.Infrastructure.Services.ExportService>.Instance);
        using var encrypted = new MemoryStream();
        Assert.True((await reader.ExportToEncryptedStreamAsync([incoming], password, encrypted, ExportFileFormat.Json, TestContext.Current.CancellationToken)).IsSuccess);
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new TestStorageFile("renamed.bin", content: encrypted.ToArray()));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync()).ReturnsAsync(Result.Ok(new AccountVaultSnapshot(conflict ? [current, retained] : [retained], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        IReadOnlyCollection<Account>? written = null;
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<AccountVaultSnapshot, IReadOnlyCollection<Account>>((_, batch) => written = batch).ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (PasswordDialogRequest request, CancellationToken token) =>
            {
                Assert.NotNull(request.ValidateAsync);
                Assert.NotNull(await request.ValidateAsync("incorrect", token));
                Assert.Null(await request.ValidateAsync(password, token));
                Assert.Null(written);
                return password;
            });
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(accept);
        dialogs.Setup(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ImportReviewViewModel review, CancellationToken _) =>
            {
                Assert.Null(written);
                var row = Assert.Single(review.Rows);
                Assert.True(row.IsConflict);
                Assert.False(row.CanKeepBoth);
                Assert.Contains("Current issuer", row.ExistingDetails);
                Assert.Contains("Backup issuer", row.IncomingParameters);
                if (!accept) return null;
                row.IsReplace = true;
                return review.CreateResolution();
            });
        using var sut = Create(picker.Object, reader, accounts.Object, dialogs.Object);
        await sut.ImportAsync();
        dialogs.Verify(value => value.PromptForPasswordAsync(It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        dialogs.Verify(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()), conflict ? Times.Once() : Times.Never());
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), accept ? Times.Once() : Times.Never());
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), accept ? Times.Once() : Times.Never());
        if (accept)
        {
            Assert.NotNull(written);
            Assert.Equal(2, written.Count);
            Assert.Contains(retained, written);
            Assert.Contains(written, account => account.ID == incoming.ID && account.Issuer == incoming.Issuer && account.Secret == incoming.Secret);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public async Task ImportAsync_OnlyBackReopensSummary_WhileCancelAndWindowCloseEndImport(bool blocked, int closeAction)
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("export.json"));
        var summary = new AccountImportReadSummary(blocked ? 0 : 1, invalidCount: blocked ? 1 : 0, nonOtpCount: blocked ? 0 : 1);
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "export.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(blocked ? Result.Fail<List<Account>>(new AccountImportReadError(summary))
                : Result.Ok(new List<Account> { new(Guid.NewGuid(), "Demo", "JBSWY3DPEHPK3PXP", "alice") }).WithSuccess(summary));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync()).ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .Callback<ImportReviewViewModel, CancellationToken>((review, _) =>
            {
                if (closeAction == 0) review.BackCommand.Execute(null);
                else if (closeAction == 1) review.CancelCommand.Execute(null);
                // Closing the native window returns no decision and requests no Back navigation.
            }).ReturnsAsync((AccountImportResolution?)null);
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ImportAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        dialogs.Verify(value => value.ConfirmImportFileAsync(sut.MigrationImport, It.IsAny<AccountImportReadSummary>(),
            "export.json", It.IsAny<CancellationToken>()), Times.Exactly(closeAction == 0 ? 2 : 1));
        dialogs.Verify(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.False(sut.MigrationImport.HasSelectedFile);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        if (blocked) accounts.Verify(value => value.ReadImportSnapshotAsync(), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_WaitsAtCleanConfirmationAfterReadOnlyPreview_AndClearsOnCancellation(bool cancelDuringParsing)
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new TestStorageFile("renamed.csv"));
        var decoded = Result.Ok(new List<Account> { new(Guid.NewGuid(), "Demo", "JBSWY3DPEHPK3PXP") })
            .WithSuccess(new AccountImportReadSummary(1) { Format = AccountImportFormat.AegisJson });
        var parsing = new TaskCompletionSource<Result<List<Account>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "renamed.csv", null, It.IsAny<CancellationToken>()))
            .Callback(() => reading.TrySetResult()).Returns(cancelDuringParsing ? parsing.Task : Task.FromResult(decoded));
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        accounts.Setup(value => value.ReadImportSnapshotAsync()).ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>(MockBehavior.Strict);
        var confirmationShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns<ConfirmationDialogRequest, CancellationToken>(async (_, token) =>
            {
                confirmationShown.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return false;
            });
        using var model = Create(picker.Object, export.Object, accounts.Object, dialogs.Object, autoReviewFile: false);
        var importing = model.ImportAsync();
        await reading.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        if (!cancelDuringParsing)
        {
            await confirmationShown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(model.MigrationImport.HasSelectedFile);
            Assert.Null(model.MigrationImport.SelectedSource);
        }
        model.CancelPendingImports();
        parsing.TrySetResult(decoded);
        await importing;
        Assert.False(model.MigrationImport.HasSelectedFile);
        accounts.Verify(value => value.ReadImportSnapshotAsync(), cancelDuringParsing ? Times.Never() : Times.Once());
        dialogs.Verify(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()), cancelDuringParsing ? Times.Never() : Times.Once());
        accounts.VerifyNoOtherCalls();
        dialogs.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_ExcludedOrInvalidExport_OpensBlockedReviewWithoutReadingVault(bool invalid)
    {
        var summary = new AccountImportReadSummary(0, invalidCount: invalid ? 1 : 0, nonOtpCount: invalid ? 0 : 1);
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new TestStorageFile("external.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "external.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invalid ? Result.Fail<List<Account>>(new AccountImportReadError(summary))
                : Result.Ok(new List<Account>()).WithSuccess(summary));
        ImportReviewViewModel? reviewed = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .Callback<ImportReviewViewModel, CancellationToken>((review, _) => reviewed = review)
            .ReturnsAsync((AccountImportResolution?)null);
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object, localization: Localization("de"));
        await sut.ImportAsync();
        Assert.NotNull(reviewed);
        Assert.Equal("Konflikte prüfen", reviewed.Title);
        Assert.False(reviewed.CanImport);
        Assert.Equal(1, reviewed.TotalCount);
        accounts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_UsesLocalizedPasswordPromptAndConfirmedRecoveryImport()
    {
        var localization = Localization("de");
        var olderAccount = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP");
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                "older-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([olderAccount]));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        PasswordDialogRequest? passwordPrompt = null;
        ConfirmationDialogRequest? confirmation = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PasswordDialogRequest, CancellationToken>((request, _) => passwordPrompt = request)
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ConfirmationDialogRequest, CancellationToken>((request, _) => confirmation = request)
            .ReturnsAsync(true);
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object, localization: localization);
        var changeEvents = 0;
        sut.AccountsChanged += (_, _) => changeEvents++;

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.ReviewedWithChanges, changed);
        Assert.Equal(1, changeEvents);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultPasswordPrompt), passwordPrompt?.Message);
        Assert.NotNull(confirmation);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultReviewTitle), confirmation.Title);
        Assert.Contains("• Synthetic", confirmation.Message, StringComparison.Ordinal);
        Assert.Contains("Neue Konten aus dem älteren Tresor: 1", confirmation.Message, StringComparison.Ordinal);
        dialogs.Verify(value => value.ChooseAsync(
            It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Once);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.Is<IReadOnlyCollection<Account>>(list => list.Count == 1
                && list.Single().ID == olderAccount.ID)), Times.Once);
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_WhenAccountIsUnchanged_SkipsItWithoutAConflictChoice()
    {
        var account = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP", "person@example.invalid");
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([account]));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([account], "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object);

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.ReviewedWithoutChanges, changed);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Metrics[3].Count == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        dialogs.Verify(value => value.ChooseAsync(
            It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        dialogs.Verify(value => value.ConfirmAsync(
            It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_CancelImportAll_LeavesCurrentVaultUntouched()
    {
        var older = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP");
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([older]));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object);

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.Cancelled, changed);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_ReviewsMatchingAccountBeforeReplacingIt()
    {
        var current = new Account(
            Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP", "person@example.invalid");
        var older = new Account(
            Guid.NewGuid(), "Synthetic", "KRUGS4ZANFZSAYJA", "person@example.invalid");
        Assert.NotEqual(current.ID, older.ID);
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([older]));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([current], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        ChoiceDialogRequest? review = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ChooseAsync(
                It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChoiceDialogRequest, CancellationToken>((request, _) => review = request)
            .ReturnsAsync(ChoiceDialogResult.Secondary);
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object);

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.ReviewedWithChanges, changed);
        Assert.NotNull(review);
        Assert.Contains("• Synthetic", review.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(older.Secret, review.Message, StringComparison.Ordinal);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Once);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.Is<IReadOnlyCollection<Account>>(list => list.Count == 1
                && list.Single().ID == current.ID
                && list.Single().Secret == older.Secret)), Times.Once);
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_WhenOlderPasswordFails_DoesNotBackUpOrChangeCurrentVault()
    {
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail<IReadOnlyList<Account>>("synthetic password failure"));
        var accounts = new Mock<IAccountManager>();
        MessageDialogRequest? failure = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("wrong-password");
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<MessageDialogRequest, CancellationToken>((request, _) => failure = request)
            .Returns(Task.CompletedTask);
        var localization = Localization("fr");
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object, localization: localization);

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.Failed, changed);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.OlderVaultRecoveryFailed), failure?.Message);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Fact]
    public async Task RecoverOlderVaultAsync_WhenRecoveryCheckpointFails_DoesNotCommitAccounts()
    {
        var account = new Account(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP");
        var recovery = new Mock<ILegacyVaultRecoveryService>();
        recovery.Setup(value => value.ReadOlderAccountsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([account]));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Fail("synthetic backup failure"));
        MessageDialogRequest? outcome = null;
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("older-password");
        dialogs.Setup(value => value.ChooseAsync(
                It.IsAny<ChoiceDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChoiceDialogResult.Primary);
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Callback<MessageDialogRequest, CancellationToken>((request, _) => outcome = request)
            .Returns(Task.CompletedTask);
        var localization = Localization("es");
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            accounts.Object, dialogs.Object, localization: localization);

        var changed = await sut.RecoverOlderVaultAsync(
            recovery.Object, TestContext.Current.CancellationToken);

        Assert.Equal(OlderVaultReviewOutcome.Failed, changed);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.ImportRecoveryBackupFailed), outcome?.Message);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
            It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Theory]
    [InlineData("en", "42 local icons installed (Simple Icons v13.4.0).")]
    [InlineData("de", "42 lokale Symbole installiert (Simple Icons v13.4.0).")]
    [InlineData("fr", "42 icônes locales installées (Simple Icons v13.4.0).")]
    [InlineData("es", "42 iconos locales instalados (Simple Icons v13.4.0).")]
    public void BrandIconPackStatusText_DescribesInstalledPackInActiveLocale(
        string cultureName,
        string expected)
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status)
            .Returns(new BrandIconPackStatus(true, "13.4.0", 42));
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object,
            localization: Localization(cultureName));

        Assert.Equal(expected, sut.BrandIconPackStatusText);
    }

    [Fact]
    public void BrandCatalogChanges_RefreshInstalledCardVisibilityAndLocalizedStatus()
    {
        var status = new BrandIconPackStatus(false, null, 0);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status).Returns(() => status);
        var localization = Localization("en");
        using var sut = Create(Mock.Of<IAvaloniaFilePicker>(), Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(), Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object, localization: localization);
        var notifications = new List<string?>();
        sut.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        Assert.False(sut.HasImportedBrandIcons);

        status = new BrandIconPackStatus(true, "format-3", 5745, BrandIconPackFormat.OtpHarbor, "OTP Harbor Icons");
        brandIcons.Raise(value => value.CatalogChanged += null, EventArgs.Empty);
        Assert.True(sut.HasImportedBrandIcons);
        Assert.Equal("5745 local icons installed (OTP Harbor Icons vformat-3).", sut.BrandIconPackStatusText);
        Assert.Contains(nameof(sut.HasImportedBrandIcons), notifications);
        Assert.Contains(nameof(sut.BrandIconPackStatusText), notifications);

        localization.ApplyCulture("de");
        Assert.Equal("5745 lokale Symbole installiert (OTP Harbor Icons vformat-3).", sut.BrandIconPackStatusText);
        notifications.Clear();
        status = new BrandIconPackStatus(false, null, 0);
        brandIcons.Raise(value => value.CatalogChanged += null, EventArgs.Empty);
        Assert.False(sut.HasImportedBrandIcons);
        Assert.Contains(nameof(sut.HasImportedBrandIcons), notifications);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.BrandIconPackNotInstalled), sut.BrandIconPackStatusText);
    }

    [Fact]
    public void BrandIconPackStatusText_DescribesCombinedProvidersWithoutImplyingOneActivePack()
    {
        var installations = new[]
        {
            new BrandIconPackInstallation(
                "aegis", "Aegis Icons", "2026.10", 400,
                BrandIconPackFormat.Aegis, 100),
            new BrandIconPackInstallation(
                "simple-icons", "Simple Icons", "17.0.0", 3_000,
                BrandIconPackFormat.SimpleIcons, 90)
        };
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status)
            .Returns(new BrandIconPackStatus(
                true, null, 3_250, InstalledPacks: installations));
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object,
            localization: Localization("en"));

        Assert.Equal(
            "3250 local icons available from 2 installed packs (Aegis Icons, Simple Icons).",
            sut.BrandIconPackStatusText);
    }

    [Fact]
    public async Task ImportBrandIconsAsync_ReportsFilenameIndexedPackInActiveLocale()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickBrandIconPackAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("local-icons.zip", content: [1, 2, 3]));
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ImportAsync(
                It.IsAny<Stream>(), "local-icons.zip", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new BrandIconPackImportResult(
                "filename-indexed",
                3,
                BrandIconPackFormat.FilenameIndexed)));
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object,
            localization: Localization("de"));

        await sut.ImportBrandIconsAsync();

        Assert.Equal(
            "3 lokale Markensymbole aus dem nach Dateinamen indizierten ZIP wurden importiert.",
            sut.Message);
        brandIcons.Verify(value => value.ImportAsync(
            It.IsAny<Stream>(), "local-icons.zip", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportBrandIconsAsync_ReportsDetectedAegisProvider()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickBrandIconPackAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("aegis-icons.zip", content: [1, 2, 3]));
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ImportAsync(
                It.IsAny<Stream>(), "aegis-icons.zip", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new BrandIconPackImportResult(
                "20261002",
                450,
                BrandIconPackFormat.Aegis,
                "aegis",
                "Aegis")));
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object,
            localization: Localization("en"));

        await sut.ImportBrandIconsAsync();

        Assert.Equal(
            "Imported 450 local brand icons from Aegis 20261002.",
            sut.Message);
    }

    [Fact]
    public async Task ImportBrandIconsAsync_WhenImportRunsLong_ShowsProgressImmediatelyUntilCompletion()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickBrandIconPackAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("large-icons.zip", content: [1, 2, 3]));
        var completion = new TaskCompletionSource<Result<BrandIconPackImportResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ImportAsync(
                It.IsAny<Stream>(), "large-icons.zip", It.IsAny<CancellationToken>()))
            .Returns(completion.Task);
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            brandIconPackService: brandIcons.Object,
            localization: Localization("en"));

        var importTask = sut.ImportBrandIconsAsync();

        Assert.True(sut.IsImportProgressVisible);
        Assert.Equal("Importing local icons…", sut.ImportProgressText);

        completion.SetResult(Result.Ok(new BrandIconPackImportResult(
            "20261002",
            500,
            BrandIconPackFormat.SimpleIcons,
            "simple-icons",
            "Simple Icons")));
        await importTask;

        Assert.False(sut.IsImportProgressVisible);
        Assert.Empty(sut.ImportProgressText);
    }

    [Fact]
    public async Task ResetBrandIconsAsync_WhenCancelled_KeepsImportedPack()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(
                It.Is<ConfirmationDialogRequest>(request =>
                    request.Title == "Remove imported icons"
                    && request.Message.Contains("Account data will not change", StringComparison.Ordinal)
                    && request.IsDestructive),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            dialogs.Object,
            brandIconPackService: brandIcons.Object);

        await sut.ResetBrandIconsAsync();

        brandIcons.Verify(value => value.ResetAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task ResetBrandIconsAsync_WhenRemovalRunsLong_ShowsProgressImmediatelyUntilCompletion()
    {
        var completion = new TaskCompletionSource<Result>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ResetAsync(It.IsAny<CancellationToken>()))
            .Returns(completion.Task);
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            dialogs.Object,
            brandIconPackService: brandIcons.Object,
            localization: Localization("en"));

        var resetTask = sut.ResetBrandIconsAsync();

        Assert.True(sut.IsImportProgressVisible);
        Assert.Equal("Removing local icons…", sut.ImportProgressText);

        completion.SetResult(Result.Ok());
        await resetTask;

        Assert.False(sut.IsImportProgressVisible);
        Assert.Empty(sut.ImportProgressText);
    }

    [Theory]
    [InlineData("en", "Imported brand icons were removed.")]
    [InlineData("de", "Importierte Markensymbole wurden entfernt.")]
    [InlineData("fr", "Les icônes de marque importées ont été supprimées.")]
    [InlineData("es", "Se quitaron los iconos de marca importados.")]
    public async Task ResetBrandIconsAsync_WhenConfirmed_RemovesPackInActiveLocale(
        string cultureName,
        string expected)
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ResetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            dialogs.Object,
            brandIconPackService: brandIcons.Object,
            localization: Localization(cultureName));

        await sut.ResetBrandIconsAsync();

        brandIcons.Verify(value => value.ResetAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(expected, sut.Message);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
    }

    [Fact]
    public async Task ImportGoogleQrAsync_OpensImagePickerDirectlyWithoutStartingCamera()
    {
        const string payload = "otpauth-migration://offline?data=synthetic";
        var selected = new TestStorageFile("google-transfer.png", content: [1, 2, 3]);
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickQrImageAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selected);
        var decoder = new Mock<IQrImageDecoder>();
        decoder.Setup(value => value.DecodeAsync(
                It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QrImageDecodeResult.Decoded(payload));
        var validator = new Mock<IQrPayloadValidator>();
        validator.Setup(value => value.Validate(payload))
            .Returns(new QrPayloadValidationResult(
                true,
                "Example",
                "alice",
                QrPayloadKind.GoogleAuthenticatorMigration,
                2));
        var qrImport = new Mock<IQrAccountImportService>();
        qrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.BulkImported,
                Guid.NewGuid(),
                "Example",
                "alice",
                TotalCount: 2,
                AddedCount: 2)));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var runner = new Mock<IQrScannerRunner>();
        using var cameraScanner = new CameraScannerViewModel(
            runner.Object,
            decoder.Object,
            picker.Object,
            validator.Object,
            Mock.Of<IAvaloniaQrImageFactory>(),
            Mock.Of<IUiScheduler>(),
            NullLogger<CameraScannerViewModel>.Instance,
            qrImport.Object,
            dialogs.Object,
            Localization());
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            dialogs.Object,
            transientMessageDuration: TimeSpan.FromMilliseconds(20),
            cameraScanner: cameraScanner);

        await sut.ImportGoogleQrAsync();

        picker.Verify(value => value.PickQrImageAsync(It.IsAny<CancellationToken>()), Times.Once);
        runner.Verify(value => value.RunAsync(
            It.IsAny<CancellationToken>(),
            It.IsAny<Action<byte[]>>(),
            It.IsAny<Action>(),
            It.IsAny<Action>()), Times.Never);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Success && result.Metrics[0].Count == "2"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task ImportAsync_WhenNoFileIsSelected_ShowsOneShortInformationNotice()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((INativeStorageFile?)null);
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            transientMessageDuration: TimeSpan.FromMilliseconds(20));

        var notice = await WaitForTransientNoticeAsync(sut.Notification, sut.ImportAsync);

        Assert.Equal("No import file selected.", notice.Text);
        Assert.Equal(NotificationSeverity.Information, notice.Severity);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task RestoreEncryptedBackupAsync_WhenNoFileIsSelected_ShowsRestoreSpecificNotice()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((INativeStorageFile?)null);
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            transientMessageDuration: TimeSpan.FromMilliseconds(20));

        var notice = await WaitForTransientNoticeAsync(sut.Notification, sut.RestoreEncryptedBackupAsync);

        Assert.Equal("No backup file selected.", notice.Text);
        Assert.Equal(NotificationSeverity.Information, notice.Severity);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task RestoreEncryptedBackupAsync_WhenSelectionIsNotTotp_RejectsBeforeReading()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json", content: [1, 2, 3]));
        var export = new Mock<IExportService>();
        using var sut = Create(
            picker.Object,
            export.Object,
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>());

        await sut.RestoreEncryptedBackupAsync();

        Assert.Equal("The backup is invalid or unavailable.", sut.Message);
        export.Verify(value => value.ImportFromStreamAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RestoreEncryptedBackupAsync_WhenPasswordAndConfirmationSucceed_ImportsAccounts()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.otphbp", content: [1, 2, 3]));
        var imported = new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user");
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.otphbp", "strong-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { imported }));
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        var sequence = new MockSequence();
        accounts.InSequence(sequence).Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.InSequence(sequence).Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.InSequence(sequence).Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (PasswordDialogRequest request, CancellationToken token) =>
            {
                var validateAsync = request.ValidateAsync;
                Assert.NotNull(validateAsync);
                Assert.Null(await validateAsync("strong-password", token));
                return "strong-password";
            });
        dialogs.Setup(value => value.ConfirmAsync(
                It.Is<ConfirmationDialogRequest>(request =>
                    request.Title == "Restore backup"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);
        var changed = 0;
        sut.AccountsChanged += (_, _) => changed++;

        await sut.RestoreEncryptedBackupAsync();

        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
            batch.Count == 1 && batch.Single().Secret == imported.Secret)), Times.Once);
        Assert.Equal(1, changed);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Success && result.Metrics[0].Count == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task RestoreEncryptedBackupAsync_AutomaticBackup_UsesMasterPasswordSnapshotReader()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.otphbackup", content: [4, 5, 6]));
        var restored = new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user");
        var snapshots = new Mock<IAutomaticBackupSnapshotService>();
        snapshots.Setup(value => value.ReadAccountsAsync(
                It.IsAny<Stream>(), "master-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([restored]));
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        var sequence = new MockSequence();
        accounts.InSequence(sequence).Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.InSequence(sequence).Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.InSequence(sequence).Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (PasswordDialogRequest request, CancellationToken token) =>
            {
                Assert.NotNull(request.ValidateAsync);
                Assert.Null(await request.ValidateAsync("master-password", token));
                return "master-password";
            });
        dialogs.Setup(value => value.ConfirmAsync(
                It.IsAny<ConfirmationDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        using var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            accounts.Object,
            dialogs.Object,
            automaticBackupSnapshots: snapshots.Object);

        await sut.RestoreEncryptedBackupAsync();

        snapshots.Verify(value => value.ReadAccountsAsync(
            It.IsAny<Stream>(), "master-password", It.IsAny<CancellationToken>()), Times.Once);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
            batch.Count == 1 && batch.Single().ID == restored.ID)), Times.Once);
    }

    [Fact]
    public async Task DisableAutomaticBackupAsync_ReenablesConfigureCommandAfterOperationCompletes()
    {
        var status = new AutomaticBackupStatus(
            true,
            false,
            "Backups",
            DateTimeOffset.UtcNow,
            AutomaticBackupStatusKind.Ready);
        var automaticBackup = new Mock<IAutomaticBackupCoordinator>();
        automaticBackup.SetupGet(value => value.Status).Returns(() => status);
        automaticBackup.Setup(value => value.DisableAsync(It.IsAny<CancellationToken>()))
            .Callback(() => status = AutomaticBackupStatus.NotConfigured)
            .ReturnsAsync(Result.Ok());
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>(),
            automaticBackup: automaticBackup.Object);
        var observedCanExecute = new List<bool>();
        sut.ConfigureAutomaticBackupCommand.CanExecuteChanged += (_, _) =>
            observedCanExecute.Add(sut.ConfigureAutomaticBackupCommand.CanExecute(null));

        await sut.DisableAutomaticBackupAsync();

        Assert.Equal([false, true], observedCanExecute);
        Assert.True(sut.ConfigureAutomaticBackupCommand.CanExecute(null));
        Assert.False(sut.IsAutomaticBackupConfigured);
    }

    [Fact]
    public async Task RestoreEncryptedBackupAsync_WithDefaultConflictHandling_DoesNotReplaceExistingAccount()
    {
        var existing = new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user");
        var incoming = new Account(Guid.NewGuid(), "GitHub", "KRSXG5DSNFXGOIDB", "user");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedBackupFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.totp", content: [1, 2, 3]));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.totp", "strong-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { incoming }));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([existing], "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (PasswordDialogRequest request, CancellationToken token) =>
            {
                Assert.NotNull(request.ValidateAsync);
                Assert.Null(await request.ValidateAsync("strong-password", token));
                return "strong-password";
            });
        dialogs.Setup(value => value.ShowMessageAsync(
                It.IsAny<MessageDialogRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.RestoreEncryptedBackupAsync();

        Assert.Equal(ImportConflictStrategy.SkipExisting, sut.ConflictStrategy);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => !result.Success && result.Metrics[3].Count == "0"
                && result.Metrics[4].Count == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        dialogs.Verify(value => value.ConfirmAsync(
            It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        accounts.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        accounts.Verify(value => value.UpdateAsync(It.IsAny<Account>(), It.IsAny<Account>()), Times.Never);
    }

    [Fact]
    public async Task ExportEncryptedAsync_WhenPasswordPromptIsCancelled_ShowsOneShortInformationNotice()
    {
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        using var sut = Create(
            Mock.Of<IAvaloniaFilePicker>(),
            Mock.Of<IExportService>(),
            accounts.Object,
            dialogs.Object,
            transientMessageDuration: TimeSpan.FromMilliseconds(20));

        var notice = await WaitForTransientNoticeAsync(sut.Notification, sut.ExportEncryptedAsync);

        Assert.Equal("Export cancelled.", notice.Text);
        Assert.Equal(NotificationSeverity.Information, notice.Severity);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task ImportAsync_WhenValidatedAndConfirmed_CreatesBackupBeforeAddingAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        var imported = new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user");
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { imported }));
        var accounts = new Mock<IAccountManager>(MockBehavior.Strict);
        var sequence = new MockSequence();
        accounts.InSequence(sequence).Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.InSequence(sequence).Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        accounts.InSequence(sequence).Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);
        var changed = 0;
        sut.AccountsChanged += (_, _) => changed++;

        await sut.ImportAsync();

        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Success && result.Metrics[0].Count == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(sut.Message);
        Assert.Equal(1, changed);
        dialogs.Verify(value => value.ConfirmImportFileAsync(It.IsAny<AuthenticatorImportViewModel>(), It.IsAny<AccountImportReadSummary>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        dialogs.Verify(value => value.ReviewImportAsync(It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
            batch.Count == 1 && batch.Single().Secret == "JBSWY3DPEHPK3PXP")), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task ImportAsync_WhenEveryAccountExists_OnlyAcknowledgesDuplicatesUnlessOtherEntriesNeedReview(int nonOtpCount)
    {
        var existing = Enumerable.Range(1, 22)
            .Select(index => new Account(
                Guid.NewGuid(),
                "Issuer",
                "JBSWY3DPEHPK3PXP",
                $"user-{index}"))
            .ToList();
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(existing).WithSuccess(new AccountImportReadSummary(existing.Count, nonOtpCount: nonOtpCount)));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot(existing, "reviewed")));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ReviewImportAsync(
                It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AccountImportResolution?)null);
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ImportAsync();

        dialogs.Verify(value => value.ReviewImportAsync(
            It.Is<ImportReviewViewModel>(review => review.DuplicateCount == 22
                && review.UnsupportedCount == nonOtpCount && !review.CanImport),
            It.IsAny<CancellationToken>()), nonOtpCount == 0 ? Times.Never() : Times.Once());
        dialogs.Verify(value => value.ConfirmAsync(
            It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        dialogs.Verify(value => value.ShowMessageAsync(
            It.Is<MessageDialogRequest>(request => request.Message == "Import contains only duplicates. Nothing to import!"),
            It.IsAny<CancellationToken>()), nonOtpCount == 0 ? Times.Once() : Times.Never());
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        if (nonOtpCount == 0)
        {
            dialogs.Verify(value => value.ConfirmImportFileAsync(It.IsAny<AuthenticatorImportViewModel>(), It.IsAny<AccountImportReadSummary>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.DoesNotContain("cancelled", sut.Message, StringComparison.OrdinalIgnoreCase);
        }
        else Assert.Contains("cancelled", sut.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportAsync_WhenSkipExistingContainsExistingAndNewAccounts_ExplainsBothCounts()
    {
        var existing = Enumerable.Range(1, 5)
            .Select(index => new Account(
                Guid.NewGuid(),
                "Issuer",
                "JBSWY3DPEHPK3PXP",
                $"existing-{index}"))
            .ToList();
        var newAccounts = Enumerable.Range(1, 12)
            .Select(index => new Account(
                Guid.NewGuid(),
                "Issuer",
                "JBSWY3DPEHPK3PX" + "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[index],
                $"new-{index}"))
            .ToList();
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(existing.Concat(newAccounts).ToList()));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot(existing, "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ReviewImportAsync(
                It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ImportReviewViewModel review, CancellationToken _) => review.CreateResolution());
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ImportAsync();

        dialogs.Verify(value => value.ReviewImportAsync(
            It.Is<ImportReviewViewModel>(review => review.ReadyCount == 12 && review.DuplicateCount == 5),
            It.IsAny<CancellationToken>()), Times.Once);
        accounts.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Once);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
            batch.Count == 17
            && batch.Count(account => account.AccountName != null
                && account.AccountName.StartsWith("new-", StringComparison.Ordinal)) == 12)),
            Times.Once);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Metrics[0].Count == "12"
                && result.Metrics[3].Count == "5" && result.Metrics[4].Count == "0"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportAsync_WhenBackupFails_DoesNotMutateAccounts()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account>
            {
                new(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user")
            }));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Fail("backup unavailable"));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ConfirmAsync(It.IsAny<ConfirmationDialogRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ImportAsync();

        Assert.Contains("stopped", sut.Message, StringComparison.OrdinalIgnoreCase);
        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        accounts.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        accounts.Verify(value => value.UpdateAsync(It.IsAny<Account>(), It.IsAny<Account>()), Times.Never);
    }

    [Fact]
    public async Task ImportAsync_WithPerAccountReplace_PreservesExistingIdentifier()
    {
        var id = Guid.NewGuid();
        var existing = new Account(id, "GitHub", "JBSWY3DPEHPK3PXP", "user");
        var incoming = new Account(Guid.NewGuid(), "GitHub", "KRSXG5DSNFXGOIDB", "user");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.json"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "backup.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { incoming }));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(Result.Ok(new AccountVaultSnapshot([existing], "reviewed")));
        accounts.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        accounts.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .ReturnsAsync(Result.Ok());
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.ReviewImportAsync(
                It.IsAny<ImportReviewViewModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ImportReviewViewModel review, CancellationToken _) =>
            {
                Assert.False(review.CanImport);
                Assert.Single(review.Rows, row => row.IsConflict).IsReplace = true;
                return review.CreateResolution();
            });
        var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ImportAsync();

        accounts.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
            batch.Count == 1
            && batch.Single().ID == id
            && batch.Single().Secret == incoming.Secret)), Times.Once);
        dialogs.Verify(value => value.ShowImportResultAsync(
            It.Is<ImportResultPresentation>(result => result.Metrics[1].Count == "1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExportEncryptedAsync_RequiresConfirmedPasswordAndHardensLocalFile()
    {
        var file = new TestStorageFile("backup.otphbp", "C:\\safe\\backup.otphbp");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedExportFileAsync(
                It.Is<string>(name => name.EndsWith(".otphbp", StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        var export = new Mock<IExportService>();
        export.Setup(value => value.ExportToEncryptedFileAsync(
                It.IsAny<IEnumerable<Account>>(), "strong-password", file.LocalPath!, ExportFileFormat.Json))
            .ReturnsAsync(Result.Ok());
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>(
                [new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user")]));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.Is<PasswordDialogRequest>(request => request.RequireConfirmation),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("strong-password");
        var security = new Mock<IPlatformFileSecurity>();
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(new AppSettings
        {
            OpenExportFileAfterExport = false
        });
        var folderLauncher = new Mock<IPlatformFolderLauncher>();
        folderLauncher.Setup(value => value.OpenFolderAsync(
                "C:\\safe", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var sut = Create(
            picker.Object,
            export.Object,
            accounts.Object,
            dialogs.Object,
            security.Object,
            settings.Object,
            folderLauncher.Object,
            transientMessageDuration: TimeSpan.FromMilliseconds(20));

        var notice = await WaitForTransientNoticeAsync(sut.Notification, sut.ExportEncryptedAsync);

        Assert.Contains("successfully", notice.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Last backup: C:\\safe\\backup.otphbp", sut.BackupLocationText);
        Assert.True(sut.HasLastBackupFolder);
        export.Verify(value => value.ExportToEncryptedFileAsync(
            It.IsAny<IEnumerable<Account>>(), "strong-password", file.LocalPath!, ExportFileFormat.Json), Times.Once);
        security.Verify(value => value.RestrictFileToCurrentUser("C:\\safe\\backup.otphbp"), Times.Once);
        await sut.OpenLastBackupFolderAsync();
        folderLauncher.Verify(value => value.OpenFolderAsync(
            "C:\\safe", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task OpenLastBackupFolderAsync_WhenLauncherFails_ShowsRecoverableError()
    {
        var file = new TestStorageFile("backup.otphbp", "C:\\safe\\backup.otphbp");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedExportFileAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        var export = new Mock<IExportService>();
        export.Setup(value => value.ExportToEncryptedFileAsync(
                It.IsAny<IEnumerable<Account>>(), "strong-password", file.LocalPath!, ExportFileFormat.Json))
            .ReturnsAsync(Result.Ok());
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>(
                [new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user")]));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("strong-password");
        var folderLauncher = new Mock<IPlatformFolderLauncher>();
        folderLauncher.SetupSequence(value => value.OpenFolderAsync(
                "C:\\safe", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail("folder unavailable"))
            .ThrowsAsync(new IOException("folder unavailable"))
            .ReturnsAsync(Result.Ok());
        using var sut = Create(
            picker.Object,
            export.Object,
            accounts.Object,
            dialogs.Object,
            folderLauncher: folderLauncher.Object);

        await sut.ExportEncryptedAsync();
        await sut.OpenLastBackupFolderAsync();

        Assert.Equal("The backup folder could not be opened.", sut.Message);
        Assert.Equal(NotificationSeverity.Error, sut.MessageSeverity);
        await sut.OpenLastBackupFolderAsync();
        Assert.Equal("The backup folder could not be opened.", sut.Message);
        await sut.OpenLastBackupFolderAsync();
        Assert.Empty(sut.Message);
        folderLauncher.Verify(value => value.OpenFolderAsync(
            "C:\\safe", It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task ExportEncryptedAsync_WhenProviderOwnsDestination_ExplainsLocationWithoutFolderAction()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedExportFileAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TestStorageFile("backup.otphbp"));
        var export = new Mock<IExportService>();
        export.Setup(value => value.ExportToEncryptedStreamAsync(
                It.IsAny<IEnumerable<Account>>(), "strong-password", It.IsAny<Stream>(),
                ExportFileFormat.Json, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>(
                [new Account(Guid.NewGuid(), "GitHub", "JBSWY3DPEHPK3PXP", "user")]));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(
                It.IsAny<PasswordDialogRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("strong-password");
        var folderLauncher = new Mock<IPlatformFolderLauncher>();
        using var sut = Create(
            picker.Object,
            export.Object,
            accounts.Object,
            dialogs.Object,
            folderLauncher: folderLauncher.Object);

        await sut.ExportEncryptedAsync();

        Assert.Equal(
            "Last backup: saved to the location selected in the system document provider.",
            sut.BackupLocationText);
        Assert.False(sut.HasLastBackupFolder);
        Assert.False(sut.OpenLastBackupFolderCommand.CanExecute(null));
        folderLauncher.Verify(value => value.OpenFolderAsync(
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportEncryptedAsync_WhenPickerCancelsOrPreparationFails_LeavesProviderDestinationUntouched(bool pickerCancelled)
    {
        var file = new Mock<INativeStorageFile>();
        file.SetupGet(value => value.Name).Returns("backup.otphbp");
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickEncryptedExportFileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pickerCancelled ? null : file.Object);
        var export = new Mock<IExportService>();
        export.Setup(value => value.ExportToEncryptedStreamAsync(It.IsAny<IEnumerable<Account>>(),
            "backup-password", It.IsAny<Stream>(), ExportFileFormat.Json, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail("Synthetic preparation failure"));
        var accounts = new Mock<IAccountManager>();
        accounts.Setup(value => value.GetAllOtpEntriesSortedAsync()).ReturnsAsync(Result.Ok<IReadOnlyList<Account>>(
            [new(Guid.NewGuid(), "Synthetic", "JBSWY3DPEHPK3PXP", "example")]));
        var dialogs = new Mock<IAvaloniaDialogService>();
        dialogs.Setup(value => value.PromptForPasswordAsync(It.IsAny<PasswordDialogRequest>(),
            It.IsAny<CancellationToken>())).ReturnsAsync("backup-password");
        using var sut = Create(picker.Object, export.Object, accounts.Object, dialogs.Object);

        await sut.ExportEncryptedAsync();

        file.Verify(value => value.OpenWriteAsync(It.IsAny<CancellationToken>()), Times.Never);
        file.Verify(value => value.DeleteAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(sut.HasLastBackupFolder);
        Assert.Equal(pickerCancelled ? NotificationSeverity.Information : NotificationSeverity.Error, sut.MessageSeverity);
    }

    [Fact]
    public async Task ImportAsync_WhenBoundaryThrows_DoesNotExposeExceptionText()
    {
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sensitive local path"));
        var sut = Create(
            picker.Object,
            Mock.Of<IExportService>(),
            Mock.Of<IAccountManager>(),
            Mock.Of<IAvaloniaDialogService>());

        await sut.ImportAsync();

        Assert.DoesNotContain("sensitive", sut.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<NotificationShownEventArgs> WaitForTransientNoticeAsync(
        NotificationState notification,
        Func<Task> operation)
    {
        var notices = new List<NotificationShownEventArgs>();
        var cleared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnShown(object? sender, NotificationShownEventArgs args) => notices.Add(args);
        void OnPropertyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(NotificationState.HasMessage)
                && !notification.HasMessage && notices.Count > 0)
                cleared.TrySetResult();
        }

        notification.Shown += OnShown;
        notification.PropertyChanged += OnPropertyChanged;
        try
        {
            await operation();
            await cleared.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            return Assert.Single(notices);
        }
        finally
        {
            notification.Shown -= OnShown;
            notification.PropertyChanged -= OnPropertyChanged;
        }
    }

    private static NativeFilePickerViewModel Create(
        IAvaloniaFilePicker picker,
        IExportService export,
        IAccountManager accounts,
        IAvaloniaDialogService dialogs,
        IPlatformFileSecurity? security = null,
        ISettingsService? settings = null,
        IPlatformFolderLauncher? folderLauncher = null,
        TimeSpan? transientMessageDuration = null,
        CameraScannerViewModel? cameraScanner = null,
        IBrandIconPackService? brandIconPackService = null,
        IAvaloniaLocalizationService? localization = null,
        IAutomaticBackupSnapshotService? automaticBackupSnapshots = null,
        IAutomaticBackupCoordinator? automaticBackup = null,
        bool autoReviewFile = true)
    {
        var passwordValidation = new Mock<IPasswordValidationService>();
        passwordValidation.SetupGet(value => value.MinimumLength).Returns(8);
        passwordValidation.Setup(value => value.IsValidNew(It.IsAny<string>())).Returns(true);
        if (settings is null)
        {
            var settingsMock = new Mock<ISettingsService>();
            settingsMock.SetupGet(value => value.Current).Returns(new AppSettings
            {
                OpenExportFileAfterExport = false
            });
            settings = settingsMock.Object;
        }
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(export);
        TestUtilities.ImportReviewTestActions.BridgeFileSummaryDialog(dialogs);
        var viewModel = new NativeFilePickerViewModel(
            picker,
            export,
            accounts,
            new AccountImportService(accounts),
            dialogs,
            passwordValidation.Object,
            security ?? Mock.Of<IPlatformFileSecurity>(),
            settings,
            folderLauncher ?? Mock.Of<IPlatformFolderLauncher>(),
            localization ?? Localization(),
            transientMessageDuration,
            cameraScanner,
            brandIconPackService,
            automaticBackup: automaticBackup,
            automaticBackupSnapshots: automaticBackupSnapshots);
        if (autoReviewFile) TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(viewModel.MigrationImport);
        return viewModel;
    }

    private static IAvaloniaLocalizationService Localization(string culture = "en")
    {
        var localization = new AvaloniaLocalizationService(
            new ResourceDictionary(),
            new AvaloniaStringCatalog());
        localization.ApplyCulture(culture);
        return localization;
    }

    private sealed class TestStorageFile(
        string name,
        string? localPath = null,
        byte[]? content = null) : INativeStorageFile
    {
        private readonly byte[] _content = content ?? [];
        public string Name { get; } = name;
        public string? LocalPath { get; } = localPath;

        public Task<Stream> OpenReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream(_content, writable: false));

        public Task<Stream> OpenWriteAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream());

        public Task DeleteAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
