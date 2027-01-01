using System.Globalization;
using System.Collections.Specialized;
using Avalonia.Media;
using FluentResults;
using TOTP.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Serilog;
using Moq;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Avalonia.Mobile.Platform;
using TOTP.Avalonia.Mobile.Presentation;
using TOTP.Avalonia.Shared.Branding;
using TOTP.Avalonia.Shared.Diagnostics;
using TOTP.Core.Backup;
using TOTP.Core.Common;
using TOTP.Core.Icons;
using TOTP.Core.Models;
using TOTP.Core.Enums;
using TOTP.Core.Security;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Core.Validation;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed partial class MobileShellViewModelTests
{
    [Fact]
    public async Task EnteOnlyDeletedEntries_ShowsAcknowledgementWithoutPreviewBackupOrCommit()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        using var sut = context.Sut;
        var uri = "otpauth://totp/Example:alice?issuer=Example&secret=JBSWY3DPEHPK3PXP&codeDisplay="
            + Uri.EscapeDataString("{\"trashed\":true}");
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync()).Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(uri)), "renamed.bin"));
        var reader = new ExportService(NullLogger<ExportService>.Instance);
        context.ExportService.Setup(value => value.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream stream, string name, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> choose,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                reader.ImportFromStreamWithFormatSelectionAsync(stream, name, choose, unlock, token));
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        var importing = sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => sut.IsImportConfirmationVisible);
        Assert.Equal("The export contains no active TOTP accounts. Deleted and non-TOTP entries are excluded.", sut.ImportConfirmationText);
        Assert.False(sut.MigrationImport.HasSelectedFile);
        Assert.Null(sut.ExternalImportReview);
        await sut.ResolveImportConfirmationAsync(true);
        await importing.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        context.AccountImport.Verify(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
            It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("back", false)]
    [InlineData("back", true)]
    [InlineData("lock", false)]
    [InlineData("lock", true)]
    [InlineData("cancel", false)]
    [InlineData("cancel", true)]
    public async Task UnifiedImport_PasswordPromptCancellationClearsInputAndNeverStartsMerge(string action, bool fromSettings)
    {
        var context = CreateContext(isConfigured: true,
            accounts: [new Account(Guid.NewGuid(), "Synthetic", ValidSecret, isFavorite: true)],
            appLockEnabled: action == "lock");
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync()).Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "backup.otphbp"));
        var reads = 0;
        context.ExportService.Setup(value => value.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream _, string _, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> _,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                unlock(new(false, (_, _) => { reads++; return Task.FromResult(Result.Fail<List<Account>>("Synthetic wrong password")); }), token));
        await sut.InitializeAsync();
        if (action == "lock") { sut.UnlockPassword = "synthetic password"; await sut.UnlockAsync(); }
        if (fromSettings) await sut.ShowSettingsAsync();
        var importing = sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => sut.IsImportBackupPasswordVisible);
        Assert.True(sut.CanHandleSystemBack);
        Assert.False(sut.IsNativeAccountListVisible);
        Assert.False(sut.IsNativeAccountGroupsVisible);
        sut.ImportPassword = "synthetic pending password";
        if (action == "lock") await sut.LockAsync();
        else if (action == "back") Assert.True(await sut.TryHandleBackNavigationAsync());
        else sut.CancelImportBackupUnlockCommand.Execute(null);
        await importing.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        Assert.False(sut.IsImportBackupPasswordVisible);
        Assert.Equal(action != "lock" && !fromSettings, sut.IsNativeAccountListVisible);
        Assert.Empty(sut.ImportPassword);
        Assert.Equal(0, reads);
        context.AccountImport.Verify(value => value.RestoreBackupWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
            It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()), Times.Never);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnifiedImport_BackupPasswordRetryAndNativeReviewPreserveCurrentOnlyAccounts(bool conflict, bool accept)
    {
        const string password = "synthetic-backup-password";
        var incoming = new Account(Guid.NewGuid(), "Backup issuer", ValidSecret, "backup-name", 60, algorithm: "SHA512", digits: 8);
        var current = new Account(incoming.ID, "Current issuer", "JBSWY3DPEHPK3PXP", "current-name");
        var retained = new Account(Guid.NewGuid(), "Retained", "KRSXG5DSNFXGOIDB", "user");
        var context = CreateContext(isConfigured: true, accounts: conflict ? [current, retained] : [retained], appLockEnabled: false);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync()).Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        var reader = new ExportService(Microsoft.Extensions.Logging.Abstractions.NullLogger<ExportService>.Instance);
        using var encrypted = new MemoryStream();
        Assert.True((await reader.ExportToEncryptedStreamAsync([incoming], password, encrypted, ExportFileFormat.Json, global::Xunit.TestContext.Current.CancellationToken)).IsSuccess);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream(encrypted.ToArray()), "renamed.bin"));
        context.ExportService.Setup(value => value.ImportFromStreamWithFormatSelectionAsync(It.IsAny<Stream>(), It.IsAny<string>(),
                It.IsAny<Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>>>(),
                It.IsAny<Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Stream stream, string name, Func<IReadOnlyList<AccountImportFormat>, CancellationToken, Task<AccountImportFormat?>> choose,
                Func<AccountImportPasswordRequest, CancellationToken, Task<Result<List<Account>>>> unlock, CancellationToken token) =>
                reader.ImportFromStreamWithFormatSelectionAsync(stream, name, choose, unlock, token));
        var service = new AccountImportService(context.AccountManager.Object);
        context.AccountImport.Setup(value => value.RestoreBackupWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> accounts, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> review, CancellationToken token) =>
                service.RestoreBackupWithConflictResolutionAsync(accounts, review, token));
        context.AccountManager.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        IReadOnlyCollection<Account>? written = null;
        context.AccountManager.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<AccountVaultSnapshot, IReadOnlyCollection<Account>>((_, batch) => written = batch).ReturnsAsync(Result.Ok());
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        var importing = sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => sut.IsImportBackupPasswordVisible);
        Assert.Contains("differ", sut.ImportBackupPasswordHelp);
        sut.ImportPassword = "incorrect";
        await sut.UnlockImportBackupAsync();
        Assert.True(sut.IsImportBackupPasswordVisible);
        Assert.Empty(sut.ImportPassword);
        Assert.NotEmpty(sut.ImportBackupPasswordError);
        Assert.Null(written);
        sut.ImportPassword = password;
        await sut.UnlockImportBackupAsync();
        if (conflict)
        {
            await WaitUntilAsync(() => sut.MigrationImport.HasSelectedFile);
            sut.MigrationImport.ReviewFileCommand.Execute(null);
            await WaitUntilAsync(() => sut.ExternalImportReview is not null);
            var review = sut.ExternalImportReview!;
            var row = Assert.Single(review.Rows);
            Assert.False(row.CanKeepBoth);
            Assert.Contains("Current issuer", row.ExistingDetails);
            if (accept) { row.IsReplace = true; review.ImportCommand.Execute(null); }
            else review.Cancel();
        }
        else
        {
            await WaitUntilAsync(() => sut.IsImportConfirmationVisible);
            await sut.ResolveImportConfirmationAsync(accept);
        }
        await importing.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        Assert.False(sut.IsImportBackupPasswordVisible);
        Assert.Empty(sut.ImportPassword);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), accept ? Times.Once() : Times.Never());
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), accept ? Times.Once() : Times.Never());
        if (accept)
        {
            Assert.NotNull(written);
            Assert.Equal(2, written.Count);
            Assert.Contains(retained, written);
            Assert.Contains(written, account => account.ID == incoming.ID && account.Issuer == incoming.Issuer && account.Secret == incoming.Secret);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountEditor_AdvancedOptionsStartExpandedOnEveryAddOrEdit(bool edit)
    {
        var context = CreateContext(isConfigured: true, accounts: [new Account(Guid.NewGuid(), "Demo", ValidSecret, "alice")], appLockEnabled: false);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await sut.InitializeAsync();
        for (var opening = 0; opening < 2; opening++)
        {
            sut.SelectedAccount = Assert.Single(sut.Accounts);
            if (edit) await sut.BeginEditAsync(); else await sut.BeginAddAsync();
            Assert.True(sut.IsEditorVisible);
            Assert.True(sut.IsAdvancedOptionsExpanded);
            sut.IsAdvancedOptionsExpanded = false;
            await sut.CancelEditAsync();
            Assert.False(sut.IsEditorVisible);
        }
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        context.AccountManager.Verify(value => value.UpdateAsync(It.IsAny<Account>(), It.IsAny<Account>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExactDuplicatesOnly_FileAndQr_ShowAcknowledgementWithoutReviewOrWrites(bool qr)
    {
        const string payload = "otpauth://totp/Demo:alice?secret=JBSWY3DPEHPK3PXP&issuer=Demo";
        var account = new Account(Guid.NewGuid(), "Demo", "JBSWY3DPEHPK3PXP", "alice");
        var context = CreateContext(isConfigured: true, accounts: [account]);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>())).ReturnsAsync(MobileQrScanResult.Successful(payload));
        var qrService = new QrAccountImportService(context.AccountManager.Object);
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((string text, Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>> resolve, CancellationToken token) =>
                qrService.ImportWithConflictResolutionAsync(text, resolve, token));
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "export.json"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "export.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { account }).WithSuccess(new AccountImportReadSummary(1)));
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        var fileService = new AccountImportService(context.AccountManager.Object);
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> accounts, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve, CancellationToken token) =>
                fileService.ImportWithConflictResolutionAsync(accounts, resolve, token));
        await sut.InitializeAsync();
        sut.UnlockPassword = "synthetic password";
        await sut.UnlockAsync();
        await sut.ShowSettingsAsync();
        var importing = qr ? sut.ImportGoogleQrAsync() : sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => sut.IsImportConfirmationVisible);
        Assert.True(sut.IsImportConfirmationAcknowledgementOnly);
        Assert.False(sut.IsImportConfirmationCancelVisible);
        Assert.Equal("Import contains only duplicates. Nothing to import!", sut.ImportConfirmationText);
        Assert.False(sut.MigrationImport.HasSelectedFile);
        Assert.False(sut.IsExternalImportReviewVisible);
        var notification = sut.NotificationText;
        await sut.ResolveImportConfirmationAsync(true);
        await importing.WaitAsync(TimeSpan.FromSeconds(3), global::Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(notification, sut.NotificationText);
        Assert.False(sut.IsImportResultVisible);
        Assert.False(sut.IsImportConfirmationVisible);
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task QrImport_OnlyNewAccounts_UsesOneCompactConfirmationBeforeAnyWrite(bool fromSettings, bool accept)
    {
        const string payload = "otpauth://totp/Demo:alice?secret=JBSWY3DPEHPK3PXP&issuer=Demo";
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>())).ReturnsAsync(MobileQrScanResult.Successful(payload));
        context.AccountManager.Setup(value => value.AddNewAsync(It.IsAny<Account>())).ReturnsAsync(Result.Ok());
        var shared = new QrAccountImportService(context.AccountManager.Object);
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((string text, Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>> resolve, CancellationToken token) =>
                shared.ImportWithConflictResolutionAsync(text, resolve, token));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        if (fromSettings) await context.Sut.ShowSettingsAsync();
        var importing = fromSettings ? context.Sut.ImportGoogleQrAsync() : context.Sut.ScanQrAsync();
        await WaitUntilAsync(() => context.Sut.IsImportConfirmationVisible);
        Assert.Equal(context.Strings.Get(TOTP.Avalonia.Shared.Import.ReviewStringKeys.ImportNewOne), context.Sut.ImportConfirmationText);
        Assert.False(context.Sut.MigrationImport.HasSelectedFile);
        Assert.False(context.Sut.IsExternalImportReviewVisible);
        Assert.False(context.Sut.IsQrImportResolutionVisible);
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        await context.Sut.ResolveImportConfirmationAsync(accept);
        await importing.WaitAsync(TimeSpan.FromSeconds(3), global::Xunit.TestContext.Current.CancellationToken);
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), accept ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task FileImport_NewAccountsAndOptionalFileRepeat_UsesOneConfirmationBeforeBackupAndCommit(
        bool accept, bool fromSettings, bool duplicate)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "export.json"));
        var entries = new List<Account> { new(Guid.NewGuid(), "Demo", ValidSecret, "alice") };
        if (duplicate) entries.Add(new Account(Guid.NewGuid(), "Demo", ValidSecret, "alice"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "export.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(entries).WithSuccess(new AccountImportReadSummary(entries.Count)));
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        context.AccountManager.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        context.AccountManager.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>())).ReturnsAsync(Result.Ok());
        var shared = new AccountImportService(context.AccountManager.Object);
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyList<Account> values, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve, CancellationToken token) =>
                shared.ImportWithConflictResolutionAsync(values, resolve, token));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        if (fromSettings) await context.Sut.ShowSettingsAsync();
        var importing = context.Sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => context.Sut.IsImportConfirmationVisible);
        Assert.Equal(duplicate
            ? "Import the ready entries (1) and skip the exact duplicates within this file (1)?"
            : context.Strings.Get(TOTP.Avalonia.Shared.Import.ReviewStringKeys.ImportNewOne), context.Sut.ImportConfirmationText);
        Assert.False(context.Sut.MigrationImport.HasSelectedFile);
        Assert.False(context.Sut.IsExternalImportReviewVisible);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        Assert.True(context.Sut.CanHandleSystemBack);
        if (accept) await context.Sut.ResolveImportConfirmationAsync(true);
        else Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        await importing.WaitAsync(TimeSpan.FromSeconds(3), global::Xunit.TestContext.Current.CancellationToken);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), accept ? Times.Once() : Times.Never());
        context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()), accept ? Times.Once() : Times.Never());
        if (accept)
            context.AccountManager.Verify(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.Is<IReadOnlyCollection<Account>>(batch =>
                batch.Count == 1 && batch.Single().ID == entries[0].ID)), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ImportReview_SuspendsOtpGenerationAndBindingUpdates_AndRefreshesOnReturnToAccounts(int inFlightResult)
    {
        var source = new Account(Guid.NewGuid(), "Demo", ValidSecret, "alice", periodSeconds: 60, algorithm: "SHA512", digits: 8);
        var context = CreateContext(isConfigured: true, accounts: [source], appLockEnabled: false);
        using var sut = context.Sut;
        context.SettingsValue.ShowNextToken = true;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        var inFlight = new TaskCompletionSource<Result<AccountTotpGenerationBatch>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumed = false;
        var calls = 0;
        Result<AccountTotpGenerationBatch> Codes(string code) => Result.Ok(new AccountTotpGenerationBatch(
            new Dictionary<Guid, TotpGenerationResult> { [source.ID] = new(code, 1, 60, "00876543") }, new HashSet<Guid>()));
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns(() =>
            {
                if (resumed) return Task.FromResult(Codes("00234567"));
                if (Interlocked.Increment(ref calls) == 2 && inFlightResult != 0)
                {
                    refreshStarted.TrySetResult();
                    return inFlight.Task;
                }
                return Task.FromResult(Codes("00123456"));
            });
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "export.json"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "export.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { source }).WithSuccess(new AccountImportReadSummary(1)));
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IReadOnlyList<Account> _, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> review, CancellationToken token) =>
            {
                await review(new AccountImportPreview(1, 1, ImportConflictStrategy.SkipExisting)
                    { ChangedConflicts = [new(0, "Demo", "alice", "Demo", "alice", false, false, true, false)], Entries = [new("Demo", "alice", "SHA512", 8, 60) { Existing = new("Demo", "alice", "SHA512", 8, 60) }] }, token);
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.Cancelled));
            });
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(sut.MigrationImport);
        await sut.InitializeAsync();
        var row = Assert.Single(sut.Accounts);
        await WaitUntilAsync(() => row.Code == "00123456");
        if (inFlightResult != 0) await refreshStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        await sut.ShowSettingsAsync();
        Assert.True(sut.IsSettingsVisible);
        var importing = sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => sut.IsExternalImportReviewVisible || importing.IsCompleted);
        Assert.True(sut.IsExternalImportReviewVisible, sut.NotificationText);
        Assert.False(sut.IsAccountListVisible);
        Assert.False(sut.IsNativeAccountListVisible);
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        context.AccountTotp.Invocations.Clear();
        var notification = sut.NotificationText;
        if (inFlightResult == 1) inFlight.SetException(new InvalidOperationException("Synthetic generation failure"));
        else if (inFlightResult == 2) inFlight.SetResult(Result.Fail<AccountTotpGenerationBatch>("Synthetic generation failure"));
        else if (inFlightResult == 3) inFlight.SetResult(Codes("00999999"));
        sut.OnEnteredBackground(lockImmediately: false);
        sut.OnReturnedToForeground();
        await Task.Delay(TimeSpan.FromMilliseconds(1250), global::Xunit.TestContext.Current.CancellationToken);

        context.AccountTotp.Verify(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()), Times.Never);
        Assert.Empty(changes);
        Assert.Empty(row.Code);
        Assert.Equal(notification, sut.NotificationText);
        Assert.True(await sut.TryHandleBackNavigationAsync());
        await importing.WaitAsync(TimeSpan.FromSeconds(5), global::Xunit.TestContext.Current.CancellationToken);
        Assert.True(sut.IsSettingsVisible);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()), Times.Never);
        resumed = true;
        await sut.ShowAccountsAsync();
        await WaitUntilAsync(() => row.Code == "00234567" && row.HasVisibleNextCode);
        Assert.Equal("0087 6543", row.DisplayNextCode);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()), Times.Once);
    }

    [Fact]
    public async Task FileFirstImport_RequiresNoProviderAndWaitsForConflictReviewBeforeAnyCommit()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "renamed.csv"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(It.IsAny<Stream>(), "renamed.csv", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { new(Guid.NewGuid(), "Demo", ValidSecret, "alice") })
                .WithSuccess(new AccountImportReadSummary(1) { Format = AccountImportFormat.AegisJson }));
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IReadOnlyList<Account> _, Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve, CancellationToken token) =>
            {
                var decision = await resolve(new AccountImportPreview(1, 1, ImportConflictStrategy.SkipExisting)
                { ChangedConflicts = [new(0, "Demo", "alice", "Demo", "alice", false, false, true, false)], Entries = [new("Demo", "alice", "SHA1", 6, 30) { Existing = new("Demo", "alice", "SHA1", 6, 30) }] }, token);
                Assert.Null(decision);
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.Cancelled));
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        var importing = context.Sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => context.Sut.MigrationImport.HasSelectedFile);
        Assert.Null(context.Sut.MigrationImport.SelectedSource);
        Assert.Contains("Aegis", context.Sut.MigrationImport.DetectedFormatText);
        Assert.False(context.Sut.IsExternalImportReviewVisible);
        context.AccountImport.Verify(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
            It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        await importing;
        Assert.False(context.Sut.MigrationImport.HasSelectedFile);
        context.AccountImport.Verify(value => value.ImportWithConflictResolutionAsync(It.IsAny<IReadOnlyList<Account>>(),
            It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private const string ValidSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"; // gitleaks:allow - synthetic Base32 fixture

    [Fact]
    public async Task InitializeAsync_WhenNoEnvelopeExists_SimulatesEveryIntroductionSlideBeforePasswordSetup()
    {
        var context = CreateContext(isConfigured: false);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsOnboardingVisible);
        Assert.False(context.Sut.IsSetupVisible);
        Assert.False(context.Sut.IsUnlockVisible);
        Assert.Empty(context.Sut.NotificationText);
        Assert.True(context.Sut.IsOnboardingAddAccountsVisible);
        Assert.True(context.Sut.IsFirstOnboardingSlide);
        Assert.False(context.Sut.IsLastOnboardingSlide);

        await context.Sut.NextOnboardingAsync();
        Assert.True(context.Sut.IsOnboardingOrganizeAccountsVisible);
        await context.Sut.NextOnboardingAsync();
        Assert.True(context.Sut.IsOnboardingProtectionVisible);
        await context.Sut.PreviousOnboardingAsync();
        Assert.True(context.Sut.IsOnboardingOrganizeAccountsVisible);
        await context.Sut.NextOnboardingAsync();
        await context.Sut.NextOnboardingAsync();
        Assert.True(context.Sut.IsOnboardingPreferencesVisible);
        Assert.False(context.Sut.IsFirstOnboardingSlide);
        Assert.True(context.Sut.IsLastOnboardingSlide);

        await context.Sut.FinishOnboardingAsync();
        Assert.True(context.Sut.IsSetupVisible);
        Assert.False(context.Sut.IsOnboardingVisible);
    }

    [Fact]
    public async Task InitializeAsync_WhenNoEnvelopeExists_CanSkipIntroductionFromFirstSlide()
    {
        var context = CreateContext(isConfigured: false);

        await context.Sut.InitializeAsync();
        Assert.True(context.Sut.IsOnboardingAddAccountsVisible);

        await context.Sut.FinishOnboardingAsync();

        Assert.False(context.Sut.IsOnboardingVisible);
        Assert.True(context.Sut.IsSetupVisible);
    }

    [Fact]
    public async Task InitializeAsync_ConfiguredPassword_DoesNotWaitForOptionalStartupWork()
    {
        var iconInitialization = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var backupInitialization = new TaskCompletionSource<Result>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(iconInitialization.Task);
        var backup = new Mock<IAutomaticBackupCoordinator>();
        backup.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(backupInitialization.Task);
        var context = CreateContext(
            isConfigured: true,
            preferredUnlockMethod: PreferredUnlockMethod.Password,
            brandIconPackService: brandIcons.Object,
            automaticBackup: backup.Object);

        await context.Sut.InitializeAsync().WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.True(context.Sut.IsUnlockVisible);
        context.Authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Never);
        context.Authorization.Verify(
            value => value.IsUnlockMethodAvailableAsync(It.IsAny<PreferredUnlockMethod>()),
            Times.Never);
        brandIcons.Verify(
            value => value.InitializeAsync(It.IsAny<CancellationToken>()),
            Times.Once);
        backup.Verify(
            value => value.InitializeAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        iconInitialization.SetResult();
        backupInitialization.SetResult(Result.Ok());
        context.Sut.Dispose();
    }

    [Fact]
    public async Task BrandIconInitialization_WhenCatalogBecomesAvailable_NotifiesAccountListConsumers()
    {
        var iconInitialization = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var catalogRevisionChanged = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(iconInitialization.Task);
        var context = CreateContext(
            isConfigured: true,
            preferredUnlockMethod: PreferredUnlockMethod.Password,
            brandIconPackService: brandIcons.Object);
        context.Sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MobileShellViewModel.AccountBrandCatalogRevision))
                catalogRevisionChanged.TrySetResult();
        };

        await context.Sut.InitializeAsync();
        Assert.Equal(0, context.Sut.AccountBrandCatalogRevision);

        iconInitialization.SetResult();
        await catalogRevisionChanged.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(1, context.Sut.AccountBrandCatalogRevision);
        context.Sut.Dispose();
    }

    [Fact]
    public void MobileAccountItem_WhenRuntimeIconBecomesAvailable_UpdatesBrandBinding()
    {
        var initialBrand = BrandInfo.Generic("GitHub") with
        {
            Id = "github",
            DisplayName = "GitHub"
        };
        var runtimeIcon = new BrandRuntimeIcon(
            "github:sha256",
            "runtime/foreground-128/github.png",
            new string('a', 64),
            128,
            128);
        var updatedBrand = initialBrand with { RuntimeIcon = runtimeIcon };
        var account = new MobileAccountItem(
            Guid.NewGuid(),
            "GitHub",
            "account@example.invalid",
            brand: initialBrand);
        var changedProperties = new List<string?>();
        account.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        var updateBrand = typeof(MobileAccountItem).GetMethod(
            "UpdateBrand",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(updateBrand);
        updateBrand.Invoke(account, [updatedBrand]);

        Assert.Same(runtimeIcon, account.Brand.RuntimeIcon);
        Assert.Contains(nameof(MobileAccountItem.Brand), changedProperties);
    }

    [Fact]
    public void MobileAccountItem_ReservesNextTokenSlotAndRevealsItDuringFinalTenSeconds()
    {
        var account = new MobileAccountItem(
            Guid.NewGuid(),
            "Example",
            "account@example.invalid");
        var updateCode = typeof(MobileAccountItem).GetMethod(
            "UpdateCode",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var updatePreference = typeof(MobileAccountItem).GetMethod(
            "UpdateNextTokenPreference",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var tick = typeof(MobileAccountItem).GetMethod(
            "Tick",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(updateCode);
        Assert.NotNull(updatePreference);
        Assert.NotNull(tick);

        updateCode.Invoke(account, ["12345678", 11, 30, "87654321", true]);
        updatePreference.Invoke(account, [true]);

        Assert.True(account.ShowNextTokenSlot);
        Assert.True(account.ShowNextTokenPlaceholder);
        Assert.False(account.HasVisibleNextCode);

        tick.Invoke(account, [true]);

        Assert.False(account.ShowNextTokenPlaceholder);
        Assert.True(account.HasVisibleNextCode);
        Assert.Equal("8765 4321", account.DisplayNextCode);
    }

    [Fact]
    public async Task InitializeAsync_QuickUnlock_QueriesOnlyRequiredPlatformMethod()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            deviceCredentialAvailable: true,
            preferredUnlockMethod: PreferredUnlockMethod.PlatformQuickUnlock);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsBiometricUnlockVisible);
        context.Authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Once);
        context.Authorization.Verify(
            value => value.IsUnlockMethodAvailableAsync(
                PreferredUnlockMethod.PlatformDeviceCredential),
            Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task ShowOnboardingPreview_WithExistingVault_RestoresUnlockScreenAfterFinishing()
    {
        var context = CreateContext(isConfigured: true);
        await context.Sut.InitializeAsync();
        Assert.True(context.Sut.IsUnlockVisible);

        var shown = context.Sut.ShowOnboardingPreview();

        Assert.True(shown);
        Assert.True(context.Sut.IsOnboardingVisible);
        Assert.True(context.Sut.IsFirstOnboardingSlide);

        await context.Sut.NextOnboardingAsync();
        await context.Sut.FinishOnboardingAsync();

        Assert.False(context.Sut.IsOnboardingVisible);
        Assert.True(context.Sut.IsUnlockVisible);
    }

    [Fact]
    public async Task InitializeAsync_WhenAppLockIsDisabled_UnlocksThroughDeviceWrapper()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            appLockEnabled: false,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.True(context.Sut.IsInitialAccountLoadComplete);
        Assert.False(context.Sut.IsManualLockVisible);
        Assert.Single(context.Sut.Accounts);
        context.Authorization.Verify(value => value.TryUnlockOnStartupAsync(), Times.Once);
        context.Authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Never);
        context.Authorization.Verify(
            value => value.IsUnlockMethodAvailableAsync(It.IsAny<PreferredUnlockMethod>()),
            Times.Never);
    }

    [Fact]
    public async Task InitializeAsync_WhenLoadedPreferenceDisablesAppLock_RefreshesToggleBindings()
    {
        var context = CreateContext(isConfigured: true);
        context.Settings.Setup(value => value.LoadAsync())
            .Callback(() =>
            {
                context.SettingsValue.AppLockEnabled = false;
                context.SettingsValue.PreferredUnlockMethod =
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock;
            })
            .ReturnsAsync(Result.Ok<IAppSettings>(context.SettingsValue));
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var changedProperties = new List<string?>();
        context.Sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.False(context.Sut.IsAppLockEnabled);
        Assert.Equal("Activate app lock", context.Sut.AppLockActionText);
        Assert.True(context.Sut.ToggleAppLockCommand.CanExecute(null));
        Assert.Contains(nameof(MobileShellViewModel.IsAppLockEnabled), changedProperties);
        Assert.Contains(nameof(MobileShellViewModel.IsAppLockDisabled), changedProperties);
        Assert.Contains(nameof(MobileShellViewModel.AppLockActionText), changedProperties);
    }

    [Fact]
    public async Task OnEnteredBackground_WhenAppLockIsDisabled_PreservesAuthorization()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();

        context.Sut.OnEnteredBackground(lockImmediately: true);
        context.Sut.OnReturnedToForeground();

        context.Authorization.Verify(value => value.Lock(), Times.Never);
        Assert.True(context.Sut.IsAccountsVisible);
    }

    [Fact]
    public async Task InitializeAsync_NotifiesShowNextTokenAfterPersistedSettingsLoad()
    {
        var context = CreateContext(isConfigured: false);
        context.SettingsValue.ShowNextToken = false;
        context.Settings.Setup(value => value.LoadAsync())
            .Callback(() => context.SettingsValue.ShowNextToken = true)
            .ReturnsAsync(Result.Ok<IAppSettings>(context.SettingsValue));
        var changedProperties = new List<string?>();
        context.Sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.ShowNextToken);
        Assert.Contains(nameof(MobileShellViewModel.ShowNextToken), changedProperties);
    }

    [Fact]
    public async Task ShowNextToken_ImmediatelyUpdatesRowsAndPersistsBothValues()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult>
                {
                    [account.ID] = new("123456", 5, 30, "654321")
                },
                new HashSet<Guid>())));
        await context.Sut.InitializeAsync();
        var row = Assert.Single(context.Sut.Accounts);
        await WaitUntilAsync(() => row.DisplayNextCode == "654 321");

        Assert.True(context.Sut.ShowNextToken);
        Assert.True(row.HasVisibleNextCode);

        context.Sut.ShowNextToken = false;
        await WaitUntilAsync(() => !context.SettingsValue.ShowNextToken);
        Assert.False(row.HasVisibleNextCode);

        context.Sut.ShowNextToken = true;
        await WaitUntilAsync(() => context.SettingsValue.ShowNextToken);
        Assert.True(row.HasVisibleNextCode);
        context.Settings.Verify(value => value.SaveAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task EnableAppLockAsync_FromDisabledSettings_KeepsVerifiedSessionAndAccounts()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            appLockEnabled: false,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization.Setup(value => value.SetAppLockEnabledAsync(
                true,
                "recovery-password"))
            .Callback(() =>
            {
                context.SettingsValue.AppLockEnabled = true;
                context.State.SetConfiguration(
                    true,
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
            })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.Equal("Activate app lock", context.Sut.AppLockActionText);
        Assert.False(context.Sut.IsAppLockReactivationPending);
        await context.Sut.ToggleAppLockAsync();
        Assert.True(context.Sut.IsBiometricEnrollmentVisible);
        Assert.True(context.Sut.IsAppLockReactivationPending);
        Assert.Equal(
            "Confirm your identity to enable app lock.",
            context.Sut.UnlockMethodPasswordPromptText);
        context.Sut.BiometricRecoveryPassword = "recovery-password";
        await context.Sut.EnableBiometricAsync();

        Assert.True(context.Sut.IsAppLockEnabled);
        Assert.False(context.Sut.IsAppLockReactivationPending);
        Assert.False(context.Sut.IsUnlockVisible);
        Assert.True(context.Sut.IsSettingsVisible);
        Assert.Single(context.Sut.Accounts);
        Assert.False(context.Sut.EnableAppLockCommand.CanExecute(null));
        context.Authorization.Verify(value => value.Lock(), Times.Never);
    }

    [Theory]
    [InlineData("en", "Confirm your identity to enable app lock.")]
    [InlineData("de", "Bestätigen Sie Ihre Identität, um die App-Sperre zu aktivieren.")]
    [InlineData("fr", "Confirmez votre identité pour activer le verrouillage de l’application.")]
    [InlineData("es", "Confirme su identidad para activar el bloqueo de la aplicación.")]
    public async Task EnableAppLockAsync_UsesCompleteLocalizedReactivationPrompt(
        string cultureName,
        string expectedPrompt)
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: false,
            preferredUnlockMethod:
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock,
            cultureName: cultureName,
            appLockEnabled: false);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.EnableAppLockAsync();

        Assert.True(context.Sut.IsAppLockReactivationPending);
        Assert.Equal(expectedPrompt, context.Sut.UnlockMethodPasswordPromptText);
    }

    [Fact]
    public async Task EnableAppLockAsync_WhenServiceReportsFailureAfterFailClosedState_StillLocks()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("recovery-password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization.Setup(value => value.SetAppLockEnabledAsync(true, "recovery-password"))
            .Callback(() => context.SettingsValue.AppLockEnabled = true)
            .ReturnsAsync(AuthorizationResult.Failed);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.EnableAppLockAsync();

        context.Sut.BiometricRecoveryPassword = "recovery-password";
        await context.Sut.EnableBiometricAsync();

        Assert.True(context.Sut.IsAppLockEnabled);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.Empty(context.Sut.NotificationText);
        context.Authorization.Verify(value => value.Lock(), Times.Once);
    }

    [Fact]
    public async Task Settings_SupportRefreshesStorageLocationsAndTheirLanguage()
    {
        var locations = new Mock<IApplicationStorageLocations>();
        var directory = Path.Combine(Path.GetTempPath(), "otp-demo");
        locations.Setup(value => value.GetLocations()).Returns(new[]
        {
            new ApplicationStorageLocation(ApplicationStorageLocationKind.DataDirectory, directory, directory)
        });
        var context = CreateContext(isConfigured: true, appLockEnabled: false, storageLocations: locations.Object);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        locations.Invocations.Clear();
        sut.ShowMiscSettingsCommand.Execute(null);

        locations.Verify(value => value.GetLocations(), Times.Once);
        Assert.True(sut.IsMiscSettingsVisible);
        Assert.False(sut.IsInfoSettingsVisible);
        Assert.False(sut.IsSettingsCategoryListVisible);
        var item = Assert.Single(sut.StorageLocations!.Locations);
        Assert.Equal(directory, item.Path);
        Assert.False(item.CanOpenFolder);
        await item.CopyPathAsync();
        context.Clipboard.Verify(value => value.CopyAsync(directory, It.IsAny<CancellationToken>()), Times.Once);

        var changed = new List<string?>();
        sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        await sut.SelectLanguageAsync("de");

        Assert.Contains(nameof(sut.InfoText), changed);
        Assert.Contains(nameof(sut.InfoDescriptionText), changed);
        Assert.Equal(context.Strings.Get(MobileStringKeys.Miscellaneous), sut.SettingsCategoryTitle);
        Assert.Equal("App-Datenverzeichnis", item.Label);
        Assert.Equal("Der Pfad wurde kopiert.", item.StatusText);
        await sut.NavigateBackAsync();
        Assert.True(sut.IsSettingsCategoryListVisible);
        Assert.False(sut.IsInfoSettingsVisible);
    }

    [Fact]
    public async Task Settings_CategoryNavigationOpensDetailsAndReturnsToOverview()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsSettingsCategoryListVisible);
        context.Sut.ShowBrandIconSettingsCommand.Execute(null);

        Assert.True(context.Sut.IsSettingsCategoryDetailVisible);
        Assert.True(context.Sut.IsBrandIconSettingsVisible);
        Assert.False(context.Sut.IsSettingsCategoryListVisible);

        await context.Sut.NavigateBackAsync();

        Assert.True(context.Sut.IsSettingsCategoryListVisible);
        Assert.False(context.Sut.IsSettingsCategoryDetailVisible);

        context.Sut.ShowFaqSettingsCommand.Execute(null);

        Assert.True(context.Sut.IsFaqSettingsVisible);
        Assert.False(string.IsNullOrWhiteSpace(context.Sut.FaqImportIconPacksStepDownloadText));
        Assert.False(string.IsNullOrWhiteSpace(context.Sut.FaqImportIconPacksStepBuildText));
        Assert.False(string.IsNullOrWhiteSpace(context.Sut.FaqImportIconPacksStepImportText));
        Assert.Contains("PNG", context.Sut.FaqImportIconPacksCustomIconTipText, StringComparison.Ordinal);

        context.Sut.ShowSettingsCategoriesCommand.Execute(null);
        context.Sut.ShowImportExportSettingsCommand.Execute(null);
        context.Sut.ShowImportFormatsFaqCommand.Execute(null);

        Assert.True(context.Sut.IsFaqSettingsVisible);
        Assert.Contains("otpauth://", context.Sut.FaqImportFormatsOtpAuthExampleText, StringComparison.Ordinal);

        context.Sut.ShowSettingsCategoriesCommand.Execute(null);
        context.Sut.ShowMiscSettingsCommand.Execute(null);

        Assert.True(context.Sut.IsMiscSettingsVisible);
        Assert.Equal(context.SettingsValue.MinimumLogLevel, context.Sut.MinimumLogLevel);
    }

    [Fact]
    public async Task BackNavigation_FromSettingsDetailReturnsToOverviewThenAccounts()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ShowAppearanceSettingsCommand.Execute(null);

        Assert.True(context.Sut.CanHandleSystemBack);
        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        Assert.True(context.Sut.IsSettingsCategoryListVisible);
        Assert.True(context.Sut.CanHandleSystemBack);

        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        Assert.False(context.Sut.IsSettingsVisible);
        Assert.True(context.Sut.IsAccountListVisible);
        Assert.False(context.Sut.CanHandleSystemBack);
    }

    [Fact]
    public async Task ExportDiagnosticLogAsync_FromMiscSettingsCopiesPrivateLogToChosenDocument()
    {
        var logDirectory = Path.Combine(Path.GetTempPath(), $"otp-harbor-logs-{Guid.NewGuid():N}");
        var logPath = Path.Combine(logDirectory, "app20261012.log");
        try
        {
            Directory.CreateDirectory(logDirectory);
            await File.WriteAllTextAsync(
                logPath,
                "redacted diagnostic entry",
                global::Xunit.TestContext.Current.CancellationToken);
            var context = CreateContext(
                isConfigured: true,
                appLockEnabled: false,
                logFilePath: Path.Combine(logDirectory, "app.log"));
            context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
                .Callback(context.State.Unlock)
                .ReturnsAsync(AuthorizationResult.Success);
            var exported = new MemoryStream();
            context.Documents.Setup(value => value.CreateDiagnosticLogAsync(
                    It.Is<string>(name => name.StartsWith("otp-harbor-diagnostic-", StringComparison.Ordinal)
                        && name.EndsWith(".log", StringComparison.Ordinal)),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new MobileWritableDocument(exported, _ => Task.CompletedTask));

            await context.Sut.InitializeAsync();
            await context.Sut.ShowSettingsAsync();
            context.Sut.ShowMiscSettingsCommand.Execute(null);

            await context.Sut.ExportDiagnosticLogAsync();

            Assert.Equal("redacted diagnostic entry", System.Text.Encoding.UTF8.GetString(exported.ToArray()));
            Assert.Equal(
                context.Strings.Get(MobileStringKeys.DiagnosticLogExported),
                context.Sut.NotificationText);
        }
        finally
        {
            if (Directory.Exists(logDirectory))
                Directory.Delete(logDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task EmailDiagnosticLogAsync_FromMiscSettingsOpensLocalizedSupportDraft()
    {
        var environment = new Mock<IDiagnosticEnvironmentProvider>();
        environment.Setup(value => value.Capture()).Returns(DiagnosticEnvironmentTests.Sample("Synthetic Phone"));
        var logDirectory = Path.Combine(Path.GetTempPath(), $"otp-harbor-email-logs-{Guid.NewGuid():N}");
        var logPath = Path.Combine(logDirectory, "app20261105.log");
        try
        {
            Directory.CreateDirectory(logDirectory);
            await File.WriteAllTextAsync(logPath, "redacted diagnostic entry",
                global::Xunit.TestContext.Current.CancellationToken);
            var context = CreateContext(
                isConfigured: true,
                appLockEnabled: false,
                logFilePath: Path.Combine(logDirectory, "app.log"),
                diagnosticEnvironment: environment.Object);
            context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
                .Callback(context.State.Unlock)
                .ReturnsAsync(AuthorizationResult.Success);
            DiagnosticLogEmailRequest? request = null;
            context.DiagnosticLogEmail.Setup(value => value.OpenDraftAsync(
                    It.IsAny<DiagnosticLogEmailRequest>(),
                    It.IsAny<CancellationToken>()))
                .Callback<DiagnosticLogEmailRequest, CancellationToken>((value, _) => request = value)
                .ReturnsAsync(Result.Ok(DiagnosticLogEmailOutcome.AttachmentIncluded));

            await context.Sut.InitializeAsync();
            await context.Sut.ShowSettingsAsync();
            context.Sut.ShowMiscSettingsCommand.Execute(null);
            await context.Sut.EmailDiagnosticLogAsync();

            Assert.NotNull(request);
            Assert.Equal(logPath, request.SourcePath);
            Assert.Equal(DiagnosticSupportContact.EmailAddress, request.Recipient);
            Assert.Equal(context.Strings.Get(MobileStringKeys.DiagnosticLogEmailSubject), request.Subject);
            Assert.StartsWith(context.Strings.Get(MobileStringKeys.DiagnosticLogEmailBody), request.Body);
            Assert.Contains("Synthetic Phone", request.Body);
            Assert.DoesNotContain(logPath, request.Body);
            environment.Verify(value => value.Capture(), Times.Once);
            Assert.Equal(
                context.Strings.Get(MobileStringKeys.DiagnosticLogEmailDraftOpened),
                context.Sut.NotificationText);
        }
        finally
        {
            if (Directory.Exists(logDirectory))
                Directory.Delete(logDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task EmailDiagnosticLogAsync_AfterStartup_FindsNewRollingLog()
    {
        var root = Path.Combine(Path.GetTempPath(), $"otp-mobile-startup-log-{Guid.NewGuid():N}");
        try
        {
            var configuredPath = Path.Combine(root, "app.log");
            using var sink = new Serilog.LoggerConfiguration().MinimumLevel.Verbose()
                .WriteTo.Async(write => write.File(
                    new TOTP.Infrastructure.Logging.RedactingTextFormatter("{Level:u3} {Message:lj}{NewLine}"),
                    configuredPath, rollingInterval: Serilog.RollingInterval.Day, shared: true)).CreateLogger();
            using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddSerilog(sink));
            var context = CreateContext(isConfigured: true, appLockEnabled: false,
                logFilePath: configuredPath, logger: factory.CreateLogger<MobileShellViewModel>());
            context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
                .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
            context.DiagnosticLogEmail.Setup(value => value.OpenDraftAsync(
                It.IsAny<DiagnosticLogEmailRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Ok(DiagnosticLogEmailOutcome.AttachmentIncluded));

            await context.Sut.InitializeAsync();
            string ReadLog(string path)
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                return reader.ReadToEnd();
            }
            await WaitUntilAsync(() => Directory.Exists(root) && Directory.EnumerateFiles(root, "app*.log")
                .Any(path => ReadLog(path).Contains("Mobile application startup completed", StringComparison.Ordinal)));
            await context.Sut.ShowSettingsAsync();
            context.Sut.ShowMiscSettingsCommand.Execute(null);
            await context.Sut.EmailDiagnosticLogAsync();

            context.DiagnosticLogEmail.Verify(value => value.OpenDraftAsync(
                It.Is<DiagnosticLogEmailRequest>(request => File.Exists(request.SourcePath)),
                It.IsAny<CancellationToken>()), Times.Once);
            Assert.Contains("Mobile application startup completed", ReadLog(
                Directory.EnumerateFiles(root, "app*.log").Single()));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task OpeningMiscSettings_RestoresMinimumLogLevelInUiWithoutStartupNotification()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.SettingsValue.MinimumLogLevel = AppLogLevel.Information;
        context.Settings.Setup(value => value.LoadAsync())
            .Callback(() => context.SettingsValue.MinimumLogLevel = AppLogLevel.Verbose)
            .ReturnsAsync(() => Result.Ok<IAppSettings>(context.SettingsValue));
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var changedProperties = new List<string?>();
        context.Sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await context.Sut.InitializeAsync();

        Assert.Equal(AppLogLevel.Verbose, context.Sut.MinimumLogLevel);
        context.LogSwitch.Verify(value => value.SetLevel(AppLogLevel.Verbose), Times.Once);
        Assert.DoesNotContain(nameof(MobileShellViewModel.MinimumLogLevel), changedProperties);

        await context.Sut.ShowSettingsAsync();
        context.Sut.ShowMiscSettingsCommand.Execute(null);

        Assert.Contains(nameof(MobileShellViewModel.MinimumLogLevel), changedProperties);
    }

    [Fact]
    public async Task Settings_MinimumLogLevelPersistsAndRollsBackOnFailure()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.SelectMinimumLogLevelAsync(AppLogLevel.Warning);

        Assert.Equal(AppLogLevel.Warning, context.SettingsValue.MinimumLogLevel);
        context.Settings.Verify(value => value.SaveAsync(), Times.Once);
        context.LogSwitch.Verify(value => value.SetLevel(AppLogLevel.Warning), Times.Once);

        context.Settings.Setup(value => value.SaveAsync())
            .ReturnsAsync(Result.Fail("simulated settings failure"));
        await context.Sut.SelectMinimumLogLevelAsync(AppLogLevel.Error);

        Assert.Equal(AppLogLevel.Warning, context.SettingsValue.MinimumLogLevel);
        Assert.Equal(AppLogLevel.Warning, context.Sut.MinimumLogLevel);
        context.LogSwitch.Verify(value => value.SetLevel(AppLogLevel.Error), Times.Never);
        Assert.NotEmpty(context.Sut.NotificationText);
    }

    [Fact]
    public async Task Settings_LanguagePickerProvidesSupportedLanguagesAndCurrentSelection()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false, cultureName: "de");
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.Equal(["en", "de", "fr", "es", "zh-Hans"],
            context.Sut.Languages.Select(option => option.CultureName));
        Assert.All(context.Sut.Languages, option => Assert.False(
            string.IsNullOrWhiteSpace(option.DisplayName)));
        Assert.Equal("de", context.Sut.SelectedLanguage.CultureName);
    }

    [Fact]
    public async Task Security_ChangeMasterPasswordRotatesPasswordAndClearsInputs()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization.Setup(value => value.ChangePasswordAsync(
                "current-password",
                "new-synthetic-password"))
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ShowSecuritySettingsCommand.Execute(null);
        await WaitUntilAsync(() => context.Sut.IsSecuritySettingsVisible);
        await context.Sut.BeginMasterPasswordChangeAsync();
        context.Sut.CurrentMasterPassword = "current-password";
        context.Sut.NewMasterPassword = "new-synthetic-password";
        context.Sut.NewMasterPasswordConfirmation = "new-synthetic-password";

        await context.Sut.ChangeMasterPasswordAsync();

        context.Authorization.Verify(value => value.ChangePasswordAsync(
            "current-password",
            "new-synthetic-password"), Times.Once);
        Assert.Empty(context.Sut.CurrentMasterPassword);
        Assert.Empty(context.Sut.NewMasterPassword);
        Assert.Empty(context.Sut.NewMasterPasswordConfirmation);
        Assert.Equal("Master password changed.", context.Sut.NotificationText);
    }

    [Fact]
    public async Task DisableAppLockCommands_FromEnabledSettings_ConfirmWithRecoveryPassword()
    {
        var logger = new Mock<ILogger<MobileShellViewModel>>();
        var context = CreateContext(isConfigured: true, logger: logger.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.SetAppLockEnabledAsync(false, "recovery-password"))
            .Callback(() => context.SettingsValue.AppLockEnabled = false)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsAppLockEnabled);
        Assert.Equal("Deactivate app lock", context.Sut.AppLockActionText);
        Assert.True(context.Sut.ToggleAppLockCommand.CanExecute(null));
        Assert.True(context.Sut.BeginDisableAppLockCommand.CanExecute(null));

        context.Sut.ToggleAppLockCommand.Execute(null);
        await WaitUntilAsync(() => context.Sut.IsDisableAppLockConfirmationVisible);

        Assert.False(context.Sut.ConfirmDisableAppLockCommand.CanExecute(null));
        context.Sut.AppLockRecoveryPassword = "recovery-password";
        Assert.True(context.Sut.ConfirmDisableAppLockCommand.CanExecute(null));

        context.Sut.ConfirmDisableAppLockCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsAppLockEnabled);

        Assert.False(context.Sut.IsDisableAppLockConfirmationVisible);
        Assert.True(context.Sut.IsAppLockDisabled);
        Assert.Equal("Activate app lock", context.Sut.AppLockActionText);
        Assert.True(context.Sut.EnableAppLockCommand.CanExecute(null));
        var events = logger.Invocations.Where(call => call.Method.Name == "Log"
            && call.Arguments[1] is EventId { Id: 4101 }).ToArray();
        Assert.Equal(2, events.Length);
        Assert.All(events, call => Assert.Equal("{OriginalFormat}",
            Assert.Single(Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.Arguments[2])).Key));
        Assert.Empty(context.Sut.AppLockRecoveryPassword);
        context.Authorization.Verify(value => value.SetAppLockEnabledAsync(
            false,
            "recovery-password"), Times.Once);
    }

    [Fact]
    public async Task ImportGoogleQrAsync_FromSettings_ImportsWithoutAdditionalConfirmation()
    {
        const string payload = "otpauth-migration://offline?data=synthetic";
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        context.QrPayloadValidator.Setup(value => value.Validate(payload))
            .Returns(new QrPayloadValidationResult(
                true,
                string.Empty,
                string.Empty,
                QrPayloadKind.GoogleAuthenticatorMigration,
                2));
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.BulkImported,
                Guid.Empty,
                string.Empty,
                string.Empty,
                TotalCount: 2,
                AddedCount: 2)));
        await ConfigureAndBeginAddAsync(context);
        await context.Sut.CancelEditAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.ImportGoogleQrAsync();

        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.True(context.Sut.IsImportResultVisible);
        context.QrImport.Verify(value => value.ImportWithConflictResolutionAsync(
            payload,
            It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfigureAsync_WhenSuccessful_OpensEmptyEncryptedVault()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";

        await context.Sut.ConfigureAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.True(context.Sut.IsInitialQuickUnlockOfferVisible);
        context.Sut.ChooseInitialMasterPasswordCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsBusy);
        Assert.True(context.Sut.HasNoAccounts);
        Assert.Empty(context.Sut.SetupPassword);
        Assert.Empty(context.Sut.SetupConfirmation);
        context.Authorization.Verify(
            value => value.ConfigureHelloAsync(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ConfigureAsync_WhenPasswordsDoNotMatch_PreservesInputsForReview()
    {
        var context = CreateContext(isConfigured: false);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "first synthetic password";
        context.Sut.SetupConfirmation = "second synthetic password";

        await context.Sut.ConfigureAsync();

        Assert.Equal("first synthetic password", context.Sut.SetupPassword);
        Assert.Equal("second synthetic password", context.Sut.SetupConfirmation);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.PasswordMismatch),
            context.Sut.NotificationText);
        context.Authorization.Verify(
            value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ConfigureAsync_ErrorNotification_ClearsAfterTwoSeconds()
    {
        var context = CreateContext(isConfigured: false);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();

        await context.Sut.ConfigureAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.PasswordRequired),
            context.Sut.NotificationText);
        await Task.Delay(
            TimeSpan.FromMilliseconds(1100),
            global::Xunit.TestContext.Current.CancellationToken);
        Assert.NotEmpty(context.Sut.NotificationText);
        await Task.Delay(
            TimeSpan.FromMilliseconds(1000),
            global::Xunit.TestContext.Current.CancellationToken);
        Assert.Empty(context.Sut.NotificationText);
    }

    [Fact]
    public async Task ConfigureAsync_WithAvailableBiometrics_OffersQuickUnlockBeforeEnrollment()
    {
        var context = CreateContext(isConfigured: false, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.CompleteInitialQuickUnlockSetupAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .Callback(() => context.State.SetConfiguration(true, PreferredUnlockMethod.PlatformQuickUnlock))
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";

        await context.Sut.ConfigureAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.True(context.Sut.IsInitialQuickUnlockOfferVisible);
        Assert.False(context.Sut.IsBiometricEnabled);
        Assert.Empty(context.Sut.SetupPassword);
        Assert.Empty(context.Sut.SetupConfirmation);
        context.Authorization.Verify(value => value.ConfigureHelloAsync(It.IsAny<string>()), Times.Never);
        context.Authorization.Verify(value => value.CompleteInitialQuickUnlockSetupAsync(
            It.IsAny<PreferredUnlockMethod?>(), It.IsAny<CancellationToken>()), Times.Never);
        context.Sut.ChooseInitialBiometricCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsBusy);
        Assert.False(context.Sut.IsInitialQuickUnlockOfferVisible);
        Assert.True(context.Sut.IsBiometricEnabled);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.QuickUnlockEnabled),
            context.Sut.NotificationText);
        context.Authorization.Verify(
            value => value.CompleteInitialQuickUnlockSetupAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ConfigureAsync_WhenBiometricsBecomeAvailableAfterSetup_OffersQuickUnlock()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .SetupSequence(value => value.IsHelloAvailableAsync())
            .ReturnsAsync(false)
            .ReturnsAsync(true);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        Assert.False(context.Sut.IsBiometricAvailable);
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";

        await context.Sut.ConfigureAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.True(context.Sut.IsBiometricAvailable);
        Assert.False(context.Sut.IsBiometricEnabled);
        Assert.True(context.Sut.IsInitialQuickUnlockOfferVisible);
        context.Authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Exactly(2));
        context.Authorization.Verify(
            value => value.ConfigureHelloAsync("synthetic password"),
            Times.Never);
    }

    [Fact]
    public async Task ShowSettingsAsync_RefreshesBiometricAvailabilityAfterSetup()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .SetupSequence(value => value.IsHelloAvailableAsync())
            .ReturnsAsync(false)
            .ReturnsAsync(false)
            .ReturnsAsync(true);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";
        await context.Sut.ConfigureAsync();
        context.Sut.ChooseInitialMasterPasswordCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsBusy);

        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsSettingsVisible);
        Assert.True(context.Sut.IsBiometricAvailable);
        Assert.True(context.Sut.BeginBiometricEnrollmentCommand.CanExecute(null));
        context.Authorization.Verify(value => value.IsHelloAvailableAsync(), Times.Exactly(3));
    }

    [Fact]
    public async Task ConfigureAsync_WhenInitialBiometricPromptIsCancelled_OpensVaultWithoutEnrolling()
    {
        var context = CreateContext(isConfigured: false, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.CompleteInitialQuickUnlockSetupAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.Cancelled);
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";

        await context.Sut.ConfigureAsync();
        Assert.True(context.Sut.IsInitialQuickUnlockOfferVisible);
        context.Sut.ChooseInitialBiometricCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsBusy);

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.False(context.Sut.IsBiometricEnabled);
        Assert.Empty(context.Sut.NotificationText);
        Assert.Empty(context.Sut.SetupPassword);
        Assert.Empty(context.Sut.SetupConfirmation);
    }

    [Fact]
    public async Task ConfigureAsync_WhenInitialBiometricEnrollmentFails_KeepsConfiguredVaultUsable()
    {
        var context = CreateContext(isConfigured: false, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync("synthetic password", "synthetic password"))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.CompleteInitialQuickUnlockSetupAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("synthetic platform failure"));
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";

        await context.Sut.ConfigureAsync();
        Assert.True(context.Sut.IsInitialQuickUnlockOfferVisible);
        context.Sut.ChooseInitialBiometricCommand.Execute(null);
        await WaitUntilAsync(() => !context.Sut.IsBusy);

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.False(context.Sut.IsBiometricEnabled);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.QuickUnlockNotEnabled),
            context.Sut.NotificationText);
        Assert.Empty(context.Sut.SetupPassword);
        Assert.Empty(context.Sut.SetupConfirmation);
    }

    [Fact]
    public async Task UnlockAsync_ProjectsCurrentCodeForEveryVisibleAccount()
    {
        var first = new Account(Guid.NewGuid(), "First", ValidSecret, "one");
        var second = new Account(Guid.NewGuid(), "Second", ValidSecret, "two");
        var context = CreateContext(isConfigured: true, [first, second]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateManyAsync(It.Is<IReadOnlyCollection<Guid>>(ids =>
                ids.Count == 2 && ids.Contains(first.ID) && ids.Contains(second.ID))))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult>
                {
                    [first.ID] = new("123456", 20, 30),
                    [second.ID] = new("654321", 20, 30)
                },
                new HashSet<Guid>())));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();

        Assert.Collection(
            context.Sut.Accounts,
            account => Assert.Equal("123 456", account.DisplayCode),
            account => Assert.Equal("654 321", account.DisplayCode));
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids =>
                ids.Count == 2 && ids.Contains(first.ID) && ids.Contains(second.ID))), Times.Once);
        context.AccountTotp.Verify(
            value => value.GenerateAsync(It.IsAny<Guid>()),
            Times.Never);
    }

    [Fact]
    public async Task UnlockAsync_WithSnapshotService_UsesPreparedCodesWithoutSecondVaultLoad()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var snapshots = new Mock<IAccountListSnapshotService>();
        snapshots.Setup(value => value.LoadAsync()).ReturnsAsync(Result.Ok(
            new AccountListSnapshot(
            [
                new(firstId, "First", "one", 30, false, [],
                    new TotpGenerationResult("123456", 20, 30, "234567")),
                new(secondId, "Second", "two", 30, true, [],
                    new TotpGenerationResult("654321", 20, 30, "765432"))
            ],
            new HashSet<Guid>())));
        var context = CreateContext(
            isConfigured: true,
            accountListSnapshots: snapshots.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();

        Assert.Collection(
            context.Sut.Accounts,
            account => Assert.Equal("123 456", account.DisplayCode),
            account => Assert.Equal("654 321", account.DisplayCode));
        snapshots.Verify(value => value.LoadAsync(), Times.Once);
        context.AccountManager.Verify(
            value => value.GetAllOtpEntriesSortedAsync(),
            Times.Never);
        context.AccountTotp.Verify(
            value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()),
            Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task OnEnteredBackground_WhenDeviceIsLocked_LocksAndClearsAccountProjection()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        context.Sut.OnEnteredBackground(lockImmediately: true);

        await context.Sut.InitializeAsync(); // Recreating a locked view must not reinitialize authorization.
        context.Authorization.Verify(value => value.InitializeAsync(), Times.Once);
        context.Authorization.Verify(value => value.Lock(), Times.Once);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.Empty(context.Sut.Accounts);
        Assert.Null(context.Sut.SelectedAccount);
    }

    [Fact]
    public async Task OnReturnedToForeground_WithinGracePeriod_RemainsUnlocked()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        var projectedAccount = Assert.Single(context.Sut.Accounts);
        Assert.Equal("123456", projectedAccount.Code);
        Assert.Equal("123 456", projectedAccount.DisplayCode);
        context.Sut.OnEnteredBackground(lockImmediately: false);
        Assert.Empty(projectedAccount.Code);
        context.Time.Advance(TimeSpan.FromSeconds(29));
        context.Sut.OnReturnedToForeground();

        context.Authorization.Verify(value => value.Lock(), Times.Never);
        Assert.True(context.Sut.IsAccountsVisible);
        Assert.Single(context.Sut.Accounts);
    }

    [Fact]
    public async Task OnReturnedToForeground_VisibleRowsInLargeListResumeWithoutAnotherLayout()
    {
        var accounts = Enumerable.Range(1, 51)
            .Select(index => new Account(Guid.NewGuid(), $"Issuer {index}", ValidSecret, "user"))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await sut.InitializeAsync();
        sut.UnlockPassword = "synthetic password";
        await sut.UnlockAsync();

        var row = sut.Accounts[0];
        sut.SetRealizedAccounts([row]);
        sut.OnEnteredBackground(lockImmediately: false);
        Assert.Empty(row.Code);

        var changes = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        row.PropertyChanged += (_, args) => changes.Enqueue(args.PropertyName);
        sut.OnReturnedToForeground();
        Assert.Equal("123456", row.Code);
        Assert.Contains(nameof(MobileAccountItem.DisplayCode), changes);
        changes.Clear();

        await WaitUntilAsync(() => changes.Contains(nameof(MobileAccountItem.RemainingSeconds)));
        Assert.True(row.RemainingSeconds < 20);
    }

    [Fact]
    public async Task AccountCodeRefresh_ContinuesAfterBiometricUnlockOfLargeList()
    {
        var accounts = Enumerable.Range(1, 51)
            .Select(index => new Account(Guid.NewGuid(), $"Issuer {index}", ValidSecret, "user"))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts, biometricAvailable: true,
            preferredUnlockMethod: PreferredUnlockMethod.PlatformQuickUnlock);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.Lock()).Callback(context.State.Lock);
        var generation = 0;
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((IReadOnlyCollection<Guid> ids) =>
            {
                var refresh = Interlocked.Increment(ref generation);
                var code = refresh switch { 1 => "123456", 2 => "654321", _ => "987654" };
                var remaining = refresh == 2 ? 2 : 20;
                return Task.FromResult(Result.Ok(new AccountTotpGenerationBatch(
                    ids.ToDictionary(id => id, _ => new TotpGenerationResult(code, remaining, 30)),
                    new HashSet<Guid>())));
            });
        await sut.InitializeAsync();
        await sut.BiometricUnlockAsync();
        var previousRow = sut.Accounts[0];
        sut.SetRealizedAccounts([previousRow]);

        sut.OnEnteredBackground(lockImmediately: true);
        Assert.False(context.State.IsUnlocked);
        Assert.Empty(previousRow.Code);
        Assert.Empty(sut.Accounts);

        sut.OnReturnedToForeground();
        await WaitUntilAsync(() => sut.Accounts.Count == accounts.Length && sut.Accounts[0].Code == "654321");
        var row = sut.Accounts[0];
        Assert.NotSame(previousRow, row);
        sut.SetRealizedAccounts([row]);
        var changes = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        row.PropertyChanged += (_, args) => changes.Enqueue(args.PropertyName);

        await WaitUntilAsync(() => row.Code == "987654" && changes.Contains(nameof(MobileAccountItem.DisplayCode)),
            TimeSpan.FromSeconds(5));
        Assert.Contains(nameof(MobileAccountItem.RemainingSeconds), changes);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task OnReturnedToForeground_WhenGracePeriodExpired_LocksAndClearsAccountProjection()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        context.Sut.OnEnteredBackground(lockImmediately: false);
        context.Time.Advance(TimeSpan.FromSeconds(30));
        context.Sut.OnReturnedToForeground();

        context.Authorization.Verify(value => value.Lock(), Times.Once);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.Empty(context.Sut.Accounts);
        Assert.Null(context.Sut.SelectedAccount);
    }

    [Fact]
    public async Task OnReturnedToForeground_WhenGracePeriodExpiresWithBiometrics_AutomaticallyUnlocks()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        context.Sut.OnEnteredBackground(lockImmediately: false);
        context.Time.Advance(TimeSpan.FromSeconds(30));
        context.Sut.OnReturnedToForeground();

        context.Authorization.Verify(value => value.Lock(), Times.Once);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
        Assert.True(context.Sut.IsAccountsVisible);
        Assert.Single(context.Sut.Accounts);
    }

    [Fact]
    public async Task UnlockAsync_ProjectsNoSecretIntoMobileAccountRows()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test", 60);
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync(It.IsAny<string>()))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 60)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();

        var projected = Assert.Single(context.Sut.Accounts);
        Assert.Equal(account.ID, projected.Id);
        Assert.Equal(60, projected.ConfiguredPeriodSeconds);
        Assert.True(projected.HasCustomPeriod);
        Assert.Equal("60 s", projected.CustomPeriodLabel);
        Assert.DoesNotContain(
            typeof(MobileAccountItem).GetProperties(),
            property => property.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task InitializeAsync_WithConfiguredBiometrics_OffersBiometricUnlockAndPasswordFallback()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsBiometricUnlockVisible);
        Assert.True(context.Sut.IsFingerprintUnlockVisible);
        Assert.False(context.Sut.IsDeviceCredentialUnlockVisible);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.UnlockCommand.CanExecute(null));
        Assert.True(context.Sut.BiometricUnlockCommand.CanExecute(null));
    }

    [Fact]
    public async Task InitializeAsync_WithDeviceCredential_KeepsTextUnlockAction()
    {
        var context = CreateContext(
            isConfigured: true,
            deviceCredentialAvailable: true,
            preferredUnlockMethod:
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsBiometricUnlockVisible);
        Assert.False(context.Sut.IsFingerprintUnlockVisible);
        Assert.True(context.Sut.IsDeviceCredentialUnlockVisible);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.UnlockWithDevicePin),
            context.Sut.UnlockWithDevicePinText);
        Assert.False(string.IsNullOrWhiteSpace(context.Sut.UnlockWithDevicePinText));
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.DeviceCredentialUnlockButton),
            context.Sut.DeviceCredentialUnlockButtonText);
        Assert.Contains('\n', context.Sut.DeviceCredentialUnlockButtonText);
    }

    [Fact]
    public async Task OnReturnedToForeground_WithConfiguredBiometrics_AutomaticallyPromptsAndUnlocks()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);

        context.Sut.OnReturnedToForeground();
        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
    }

    [Fact]
    public async Task OnReturnedToForeground_WhenAutomaticBiometricPromptIsCancelled_KeepsPasswordFallback()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .ReturnsAsync(AuthorizationResult.Cancelled);

        context.Sut.OnReturnedToForeground();
        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsUnlockVisible);
        Assert.True(context.Sut.IsBiometricUnlockVisible);
        Assert.Empty(context.Sut.NotificationText);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutomaticBiometrics_WaitsForBothInitializationAndStartupSurface(bool surfaceReadyFirst)
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization.Setup(value => value.TryUnlockWithHelloAsync())
            .ReturnsAsync(AuthorizationResult.Cancelled);
        context.Sut.DeferAutomaticBiometricUnlockUntilStartupSurfaceReady();
        context.Sut.OnReturnedToForeground();

        if (surfaceReadyFirst)
            context.Sut.NotifyStartupSurfaceReady();
        else
            await context.Sut.InitializeAsync();

        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Never);
        if (surfaceReadyFirst)
            await context.Sut.InitializeAsync();
        else
        {
            Assert.True(context.Sut.IsWaitingForStartupSurface);
            context.Sut.NotifyStartupSurfaceReady();
        }

        context.Sut.NotifyStartupSurfaceReady();
        Assert.False(context.Sut.IsWaitingForStartupSurface);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.True(context.Sut.IsBiometricUnlockVisible);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
    }

    [Fact]
    public async Task StartupSurfaceReady_WithoutForegroundRequest_DoesNotOpenBiometrics()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Sut.DeferAutomaticBiometricUnlockUntilStartupSurfaceReady();
        await context.Sut.InitializeAsync();

        context.Sut.NotifyStartupSurfaceReady();

        Assert.False(context.Sut.IsWaitingForStartupSurface);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Never);
    }

    [Fact]
    public async Task StartupSurfaceReady_AfterBackgrounding_WaitsForForegroundBeforePrompting()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization.Setup(value => value.TryUnlockWithHelloAsync())
            .ReturnsAsync(AuthorizationResult.Cancelled);
        context.Sut.DeferAutomaticBiometricUnlockUntilStartupSurfaceReady();
        context.Sut.OnReturnedToForeground();
        await context.Sut.InitializeAsync();
        context.Sut.OnEnteredBackground(lockImmediately: true);

        context.Sut.NotifyStartupSurfaceReady();
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Never);

        context.Sut.OnReturnedToForeground();
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
    }

    [Fact]
    public async Task BiometricUnlockAsync_WhenSuccessful_OpensEncryptedAccounts()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();

        await context.Sut.BiometricUnlockAsync();

        Assert.True(context.Sut.IsAccountsVisible);
        Assert.Single(context.Sut.Accounts);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
    }

    [Fact]
    public async Task BiometricUnlockAsync_WhileAccountsAreLoading_DoesNotShowFirstAccountOnboarding()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            biometricAvailable: true,
            preferredUnlockMethod: TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        var accountLoad = new TaskCompletionSource<Result<IReadOnlyList<Account>>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .Returns(accountLoad.Task);

        var unlock = context.Sut.BiometricUnlockAsync();
        await WaitUntilAsync(() => context.Sut.IsAccountsVisible);

        Assert.True(context.Sut.IsBusy);
        Assert.False(context.Sut.IsInitialAccountLoadComplete);
        Assert.False(context.Sut.HasNoAccounts);

        accountLoad.SetResult(Result.Ok<IReadOnlyList<Account>>([account]));
        await unlock;
        Assert.True(context.Sut.IsInitialAccountLoadComplete);
        Assert.Single(context.Sut.Accounts);
        Assert.False(context.Sut.HasNoAccounts);
    }

    [Fact]
    public async Task EnableBiometricAsync_RequiresRecoveryPasswordAndClearsIt()
    {
        var context = CreateContext(isConfigured: true, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.ConfigureHelloAsync("recovery-password"))
            .Callback(() =>
            {
                context.SettingsValue.PreferredUnlockMethod =
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock;
                context.State.SetConfiguration(
                    true,
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
            })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        await context.Sut.BeginBiometricEnrollmentAsync();
        context.Sut.BiometricRecoveryPassword = "recovery-password";

        await context.Sut.EnableBiometricAsync();

        Assert.True(context.Sut.IsBiometricEnabled);
        Assert.False(context.Sut.IsBiometricEnrollmentVisible);
        Assert.Empty(context.Sut.BiometricRecoveryPassword);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.UnlockMethodChanged),
            context.Sut.NotificationText);
    }

    [Fact]
    public async Task ShowSettingsAsync_MovesBiometricEnrollmentOutOfAccountList()
    {
        var context = CreateContext(isConfigured: true, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsAccountListVisible);
        Assert.False(context.Sut.IsBiometricSetupAvailable);

        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsSettingsVisible);
        Assert.False(context.Sut.IsAccountListVisible);
        Assert.True(context.Sut.IsBiometricSetupAvailable);
        Assert.True(context.Sut.ShowAccountsCommand.CanExecute(null));
        Assert.False(context.Sut.ShowSettingsCommand.CanExecute(null));
    }

    [Fact]
    public async Task DeviceCredentialSelection_RequiresMasterPasswordAndUpdatesPrimaryMethod()
    {
        var context = CreateContext(
            isConfigured: true,
            deviceCredentialAvailable: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.ConfigureUnlockMethodAsync(
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential,
                "recovery-password"))
            .Callback(() =>
            {
                context.SettingsValue.PreferredUnlockMethod =
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential;
                context.State.SetConfiguration(
                    true,
                    TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential);
            })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsPasswordUnlockSelected);
        await context.Sut.BeginDeviceCredentialEnrollmentAsync();
        context.Sut.BiometricRecoveryPassword = "recovery-password";
        await context.Sut.EnableBiometricAsync();

        Assert.True(context.Sut.IsDeviceCredentialUnlockSelected);
        Assert.True(context.Sut.IsDeviceCredentialEnabled);
        Assert.False(context.Sut.IsBiometricUnlockSelected);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.UnlockMethodChanged),
            context.Sut.NotificationText);
    }

    [Fact]
    public async Task UnlockMethodProjection_UsesAuthoritativeAuthorizationState()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: false,
            deviceCredentialAvailable: false,
            preferredUnlockMethod:
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.State.SetConfiguration(
            true,
            TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential);

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsDeviceCredentialUnlockSelected);
        Assert.False(context.Sut.IsBiometricUnlockSelected);
        Assert.True(context.Sut.IsDeviceCredentialUnlockOptionEnabled);
        Assert.False(context.Sut.IsBiometricUnlockOptionEnabled);
    }

    [Fact]
    public async Task PasswordSelection_RemainsAvailableAsPlatformUnlockFallback()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            preferredUnlockMethod:
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.ConfigureUnlockMethodWithPlatformAsync(
                PreferredUnlockMethod.Password, PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                context.SettingsValue.PreferredUnlockMethod =
                    TOTP.Core.Enums.PreferredUnlockMethod.Password;
                context.State.SetConfiguration(
                    true,
                    TOTP.Core.Enums.PreferredUnlockMethod.Password);
            })
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.SelectPasswordUnlockAsync();
        Assert.False(context.Sut.IsBiometricEnrollmentVisible);
        Assert.False(context.Sut.HasAuthenticationMethodChoice);
        Assert.True(context.Sut.IsPasswordUnlockSelected);
        Assert.False(context.Sut.IsBiometricEnabled);
        Assert.False(context.Sut.IsDeviceCredentialEnabled);
    }

    [Fact]
    public async Task LeavingSettings_DiscardsUnconfirmedUnlockMethodSelection()
    {
        var context = CreateContext(
            isConfigured: true,
            biometricAvailable: true,
            deviceCredentialAvailable: true,
            preferredUnlockMethod:
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        await context.Sut.BeginDeviceCredentialEnrollmentAsync();
        context.Sut.BiometricRecoveryPassword = "unconfirmed-password";
        var changedProperties = new List<string?>();
        context.Sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        await context.Sut.ShowAccountsAsync();
        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsBiometricUnlockSelected);
        Assert.False(context.Sut.IsDeviceCredentialUnlockSelected);
        Assert.False(context.Sut.IsBiometricEnrollmentVisible);
        Assert.Empty(context.Sut.BiometricRecoveryPassword);
        Assert.Contains(
            nameof(MobileShellViewModel.IsBiometricUnlockSelected),
            changedProperties);
        Assert.Contains(
            nameof(MobileShellViewModel.IsDeviceCredentialUnlockSelected),
            changedProperties);
        context.Authorization.Verify(
            value => value.ConfigureUnlockMethodAsync(
                It.IsAny<TOTP.Core.Enums.PreferredUnlockMethod>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ScreenCaptureProtection_IsRequiredAcrossTheEntireAppWhenScreenshotsAreNotAllowed()
    {
        var context = CreateContext(isConfigured: true);
        context.SettingsValue.AllowScreenshots = false;
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);
        var policyChanges = new List<bool>();
        context.Sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(
                    MobileShellViewModel.IsScreenCaptureProtectionRequired))
            {
                policyChanges.Add(context.Sut.IsScreenCaptureProtectionRequired);
            }
        };

        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsAccountListVisible);
        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        await context.Sut.ShowSettingsAsync();

        Assert.True(context.Sut.IsSettingsVisible);
        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        await context.Sut.ShowAccountsAsync();

        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        await context.Sut.BeginAddAsync();

        Assert.True(context.Sut.IsEditorVisible);
        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        await context.Sut.CancelEditAsync();

        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        await context.Sut.LockAsync();

        Assert.True(context.Sut.IsUnlockVisible);
        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);
        Assert.Empty(policyChanges);
    }

    [Fact]
    public async Task AllowScreenshots_DisablesAndroidScreenCaptureProtectionAndPersists()
    {
        var context = CreateContext(isConfigured: true);
        context.SettingsValue.AllowScreenshots = false;
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsScreenCaptureProtectionRequired);

        context.Sut.AllowScreenshots = true;
        await Task.Yield();

        Assert.True(context.SettingsValue.AllowScreenshots);
        Assert.False(context.Sut.IsScreenCaptureProtectionRequired);
        context.Settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Fact]
    public async Task InitializeAsync_ReappliesPersistedScreenshotPolicyAfterSettingsLoad()
    {
        var context = CreateContext(isConfigured: true);
        context.SettingsValue.AllowScreenshots = false;
        context.Settings
            .Setup(value => value.LoadAsync())
            .Callback(() => context.SettingsValue.AllowScreenshots = true)
            .ReturnsAsync(Result.Ok<IAppSettings>(context.SettingsValue));
        var policyChanges = new List<bool>();
        context.Sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(
                    MobileShellViewModel.IsScreenCaptureProtectionRequired))
            {
                policyChanges.Add(context.Sut.IsScreenCaptureProtectionRequired);
            }
        };

        await context.Sut.InitializeAsync();

        Assert.False(context.Sut.IsScreenCaptureProtectionRequired);
        Assert.Contains(false, policyChanges);
    }

    [Fact]
    public async Task SelectLanguageAsync_ChangesTheVisibleLanguageAndPersistsThePreference()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.SelectLanguageAsync("de");

        Assert.Equal("de", context.SettingsValue.CultureName);
        Assert.Equal("Einstellungen", context.Sut.SettingsText);
        Assert.True(context.Sut.IsGermanLanguageSelected);
        Assert.False(context.Sut.IsEnglishLanguageSelected);
        context.Settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Theory]
    [InlineData("fr", "Paramètres", true, false)]
    [InlineData("es", "Configuración", false, true)]
    [InlineData("zh-Hans", "设置", false, false)]
    public async Task SelectLanguageAsync_SupportsAdditionalLanguages(
        string cultureName,
        string expectedSettings,
        bool expectedFrenchSelection,
        bool expectedSpanishSelection)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var changedProperties = new List<string>();
        context.Sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
                changedProperties.Add(args.PropertyName);
        };

        await context.Sut.SelectLanguageAsync(cultureName);

        Assert.Equal(cultureName, context.SettingsValue.CultureName);
        Assert.Equal(expectedSettings, context.Sut.SettingsText);
        Assert.Equal(cultureName, context.Sut.SelectedLanguage.CultureName);
        Assert.Equal(expectedFrenchSelection, context.Sut.IsFrenchLanguageSelected);
        Assert.Equal(expectedSpanishSelection, context.Sut.IsSpanishLanguageSelected);
        Assert.False(context.Sut.IsEnglishLanguageSelected);
        Assert.False(context.Sut.IsGermanLanguageSelected);
        Assert.Contains(nameof(MobileShellViewModel.IsEnglishLanguageSelected), changedProperties);
        Assert.Contains(nameof(MobileShellViewModel.IsGermanLanguageSelected), changedProperties);
        Assert.Contains(nameof(MobileShellViewModel.IsFrenchLanguageSelected), changedProperties);
        Assert.Contains(nameof(MobileShellViewModel.IsSpanishLanguageSelected), changedProperties);
        context.Settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Fact]
    public async Task SelectLanguageAsync_WhenSavingFails_KeepsTheCurrentLanguage()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Settings.Setup(value => value.SaveAsync())
            .ReturnsAsync(Result.Fail("synthetic failure"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.SelectLanguageAsync("de");

        Assert.Equal("en", context.SettingsValue.CultureName);
        Assert.Equal("Settings", context.Sut.SettingsText);
        Assert.Equal(
            "The language preference could not be saved.",
            context.Sut.NotificationText);
    }

    [Fact]
    public async Task SelectLanguageAsync_WhileSaving_KeepsTheLatestSelection()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var firstSave = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        var writes = new List<string>();
        context.Settings.Setup(settings => settings.SaveAsync()).Returns(() =>
        {
            writes.Add(context.SettingsValue.CultureName);
            return writes.Count == 1 ? firstSave.Task : Task.FromResult(Result.Ok());
        });

        var firstSelection = context.Sut.SelectLanguageAsync("de");
        await context.Sut.SelectLanguageAsync("es");
        await context.Sut.SelectLanguageAsync("fr");
        Assert.Equal("de", Assert.Single(writes));
        Assert.Equal("fr", context.Sut.SelectedLanguage.CultureName);
        Assert.False(context.Sut.IsBusy);

        firstSave.SetResult(Result.Ok());
        await firstSelection;

        Assert.Equal(new[] { "de", "fr" }, writes);
        Assert.Equal("fr", context.SettingsValue.CultureName);
        Assert.Equal("Paramètres", context.Sut.SettingsText);
    }

    [Fact]
    public async Task ShowAccountsAsync_ClearsUnsubmittedSettingsPasswords()
    {
        var context = CreateContext(isConfigured: true, biometricAvailable: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        await context.Sut.BeginBiometricEnrollmentAsync();
        context.Sut.BiometricRecoveryPassword = "recovery-password";
        context.Sut.BackupPassword = "backup-password";
        context.Sut.BackupPasswordConfirmation = "backup-password";
        context.Sut.ImportPassword = "backup-password";

        await context.Sut.ShowAccountsAsync();

        Assert.True(context.Sut.IsAccountListVisible);
        Assert.Empty(context.Sut.BiometricRecoveryPassword);
        Assert.Empty(context.Sut.BackupPassword);
        Assert.Empty(context.Sut.BackupPasswordConfirmation);
        Assert.Empty(context.Sut.ImportPassword);
    }

    [Fact]
    public async Task SearchText_FiltersByIssuerAndAccountNameWithoutChangingEmptyVaultState()
    {
        var work = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "work@example.test");
        var privateAccount = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "private");
        var context = CreateContext(isConfigured: true, [work, privateAccount]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        context.Sut.SearchText = "PRIVATE";

        var match = Assert.Single(context.Sut.Accounts);
        Assert.Equal(privateAccount.ID, match.Id);
        Assert.False(context.Sut.HasNoAccounts);
        Assert.False(context.Sut.HasNoSearchResults);
        Assert.Equal("Showing 1 of 2 accounts", context.Sut.SearchResultSummary);

        context.Sut.SearchText = "does-not-exist";

        Assert.Empty(context.Sut.Accounts);
        Assert.False(context.Sut.HasNoAccounts);
        Assert.True(context.Sut.HasNoSearchResults);
        Assert.Equal("Showing 0 of 2 accounts", context.Sut.SearchResultSummary);

        Assert.True(context.Sut.HasSearchText);
        Assert.True(context.Sut.ClearSearchCommand.CanExecute(null));
        await context.Sut.ClearSearchAsync();

        Assert.False(context.Sut.HasSearchText);
        Assert.False(context.Sut.ClearSearchCommand.CanExecute(null));
        Assert.Equal(2, context.Sut.Accounts.Count);
    }

    [Fact]
    public async Task SearchText_RanksIssuerThenAccountNameThenGroupMatches()
    {
        var accounts = new[]
        {
            new Account(Guid.NewGuid(), "Grouped example", ValidSecret, "guest", group: new AccountGroup(Guid.NewGuid(), "Git", "#4F6BED")),
            new Account(Guid.NewGuid(), "Account prefix", ValidSecret, "git-work"),
            new Account(Guid.NewGuid(), "Account exact", ValidSecret, "git"),
            new Account(Guid.NewGuid(), "DigitalOcean", ValidSecret, "alice"),
            new Account(Guid.NewGuid(), "GitLab", ValidSecret, "bob"),
            new Account(Guid.NewGuid(), "Git", ValidSecret, "carol"),
            new Account(Guid.NewGuid(), "GitHub", ValidSecret, "dave")
        };
        var context = CreateContext(isConfigured: true, accounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        context.Sut.SearchText = "git";

        Assert.Equal(
            ["Git", "GitLab", "GitHub", "DigitalOcean", "Account exact", "Account prefix", "Grouped example"],
            context.Sut.Accounts.Select(account => account.Issuer));
        context.Sut.Dispose();
    }

    [Fact]
    public async Task Groups_SearchKeepsTheSelectedGroupAndCanWidenToAllAccounts()
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var first = new Account(
            Guid.NewGuid(),
            "GitHub",
            ValidSecret,
            "alice",
            group: group);
        var second = new Account(
            Guid.NewGuid(),
            "GitLab",
            ValidSecret,
            "bob",
            group: group);
        var ungrouped = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "private");
        var context = CreateContext(isConfigured: true, [first, second, ungrouped]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        var work = Assert.Single(context.Sut.Groups);
        Assert.Equal("Work", work.Name);
        Assert.Equal(2, work.AccountCount);
        Assert.True(context.Sut.HasGroups);
        Assert.True(context.Sut.HasAccountNavigationCards);
        Assert.Equal(3, context.Sut.Accounts.Count);

        work.SelectCommand.Execute(null);

        Assert.True(context.Sut.HasSelectedGroup);
        Assert.Equal(2, context.Sut.Accounts.Count);
        Assert.All(context.Sut.Accounts, account => Assert.Equal(group.Id, account.Group?.Id));

        context.Sut.SearchText = "private";

        Assert.True(context.Sut.HasSelectedGroup);
        Assert.Empty(context.Sut.Accounts);
        Assert.Equal("No matches in Work.", context.Sut.NoSearchResultsText);
        var emptyGroup = Assert.Single(context.Sut.VisibleGroups);
        Assert.True(emptyGroup.IsSelected);
        Assert.Equal(0, emptyGroup.AccountCount);
        Assert.True(context.Sut.IsNativeAccountGroupsVisible);

        await context.Sut.ClearSearchAsync();
        Assert.True(context.Sut.HasSelectedGroup);
        Assert.Equal(2, context.Sut.Accounts.Count);
        Assert.Equal(2, Assert.Single(context.Sut.VisibleGroups).AccountCount);

        context.Sut.SearchText = "private";
        Assert.True(context.Sut.SearchAllAccountsCommand.CanExecute(null));
        context.Sut.SearchAllAccountsCommand.Execute(null);
        Assert.False(context.Sut.HasSelectedGroup);
        Assert.Equal("private", context.Sut.SearchText);
        Assert.Equal(ungrouped.ID, Assert.Single(context.Sut.Accounts).Id);
        Assert.Equal(ungrouped.ID, context.Sut.AccountRevealRequest?.AccountId);
        Assert.Empty(context.Sut.VisibleGroups);
        Assert.False(context.Sut.HasAccountNavigationCards);

        await context.Sut.ClearSearchAsync();
        Assert.Equal(3, context.Sut.Accounts.Count);
    }

    [Fact]
    public async Task LargeVault_NavigatesGroupsFavoritesAndSearchWithoutLosingAccounts()
    {
        var groups = new[]
        {
            new AccountGroup(Guid.NewGuid(), "Group Alpha", "#4C956C"),
            new AccountGroup(Guid.NewGuid(), "Group Beta", "#4F6BED"),
            new AccountGroup(Guid.NewGuid(), "Group Gamma", "#9C6ADE"),
            new AccountGroup(Guid.NewGuid(), "Group Delta", "#D97706")
        };
        var accounts = Enumerable.Range(0, 600)
            .Select(index => new Account(
                Guid.NewGuid(),
                index >= 427 ? $"Needle Service {index:D3}" : $"Issuer {index:D3}",
                ValidSecret,
                $"user-{index:D3}@example.test",
                isFavorite: index % 7 == 0,
                group: index % 5 < groups.Length ? groups[index % 5] : null))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();

        Assert.Equal(accounts.Length, context.Sut.Accounts.Count);
        Assert.Equal(groups.Length, context.Sut.Groups.Count);
        Assert.All(
            context.Sut.Groups,
            item => Assert.Equal(
                accounts.Count(account => account.Group?.Id == item.Id),
                item.AccountCount));

        var beta = Assert.Single(context.Sut.Groups, item => item.Id == groups[1].Id);
        beta.SelectCommand.Execute(null);

        Assert.True(context.Sut.HasSelectedGroup);
        Assert.Equal(beta.AccountCount, context.Sut.Accounts.Count);
        Assert.All(context.Sut.Accounts, account => Assert.Equal(beta.Id, account.Group?.Id));

        context.Sut.SearchText = "needle";

        var betaMatches = accounts.Where(account => account.Group?.Id == beta.Id
            && account.Issuer.Contains("Needle", StringComparison.Ordinal)).ToArray();
        Assert.True(context.Sut.HasSelectedGroup);
        Assert.Equal(betaMatches.Length, context.Sut.Accounts.Count);
        Assert.All(
            context.Sut.Accounts,
            account => Assert.Contains("Needle", account.Issuer, StringComparison.Ordinal));
        Assert.Equal(betaMatches[0].ID, context.Sut.Accounts[0].Id);
        Assert.Equal(betaMatches[0].ID, context.Sut.AccountRevealRequest?.AccountId);
        Assert.False(context.Sut.AccountRevealRequest?.Highlight);
        Assert.True(context.Sut.AccountRevealRequest?.AlignToTop);
        var initialReveal = context.Sut.AccountRevealRequest;
        var unrelatedCommandNotifications = 0;
        context.Sut.ShowSettingsCommand.CanExecuteChanged += (_, _) =>
            unrelatedCommandNotifications++;

        context.Sut.SearchText = "needle service";

        Assert.Same(initialReveal, context.Sut.AccountRevealRequest);
        Assert.Equal(0, unrelatedCommandNotifications);

        await context.Sut.ClearGroupFilterAsync();
        Assert.Equal(173, context.Sut.Accounts.Count);
        Assert.Equal(accounts[427].ID, context.Sut.Accounts[0].Id);
        await context.Sut.ClearSearchAsync();
        await context.Sut.ToggleFavoritesFilterAsync();

        var favoriteCount = accounts.Count(account => account.IsFavorite);
        Assert.Equal(favoriteCount, context.Sut.Accounts.Count);
        Assert.All(context.Sut.Accounts, account => Assert.True(account.IsFavorite));

        context.Sut.SearchText = groups[3].Name;

        var favoriteDeltaCount = accounts.Count(account =>
            account.IsFavorite && account.Group?.Id == groups[3].Id);
        Assert.Equal(favoriteDeltaCount, context.Sut.Accounts.Count);
        Assert.All(context.Sut.Accounts, account => Assert.Equal(groups[3].Id, account.Group?.Id));

        await context.Sut.ClearSearchAsync();
        await context.Sut.ToggleFavoritesFilterAsync();

        Assert.False(context.Sut.HasActiveAccountFilter);
        Assert.Equal(accounts.Length, context.Sut.Accounts.Count);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task GroupEditor_CreatesAndEditsPersistedGroup()
    {
        var account = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice");
        var secondAccount = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "bob");
        IReadOnlyList<Account> storedAccounts = [account, secondAccount];
        var context = CreateContext(isConfigured: true, storedAccounts);
        using var sut = context.Sut;
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(storedAccounts));
        context.AccountManager
            .Setup(value => value.SaveGroupAsync(
                It.IsAny<AccountGroup>(),
                It.IsAny<IReadOnlyCollection<Guid>>()))
            .Callback<AccountGroup, IReadOnlyCollection<Guid>>((group, accountIds) =>
                storedAccounts = storedAccounts
                    .Select(value => value.WithGroupMembership(
                        group,
                        accountIds.Contains(value.ID)))
                    .ToArray())
            .ReturnsAsync(Result.Ok());
        await OpenAccountListWithRotatingCodesAsync(context);

        await context.Sut.BeginAddGroupAsync();

        Assert.True(context.Sut.IsGroupEditorVisible);
        Assert.True(context.Sut.IsCreatingGroup);
        Assert.Equal(6, context.Sut.GroupColorOptions.Count);
        Assert.Equal(2, context.Sut.GroupEditorAccounts.Count);
        context.Sut.GroupEditorSearchText = "micro";
        Assert.Equal(secondAccount.ID, Assert.Single(context.Sut.GroupEditorAccounts).AccountId);
        Assert.True(context.Sut.HasGroupEditorSearchText);
        Assert.True(context.Sut.ClearGroupEditorSearchCommand.CanExecute(null));
        await context.Sut.ClearGroupEditorSearchAsync();
        Assert.False(context.Sut.HasGroupEditorSearchText);
        Assert.False(context.Sut.ClearGroupEditorSearchCommand.CanExecute(null));
        var selection = Assert.Single(
            context.Sut.GroupEditorAccounts,
            value => value.AccountId == account.ID);

        await context.Sut.SaveGroupAsync();
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.GroupNameRequired),
            context.Sut.GroupEditorMessage);
        context.Sut.GroupEditorName = "Work";
        await context.Sut.SaveGroupAsync();
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.GroupAccountRequired),
            context.Sut.GroupEditorMessage);
        context.AccountManager.Verify(value => value.SaveGroupAsync(
            It.IsAny<AccountGroup>(),
            It.IsAny<IReadOnlyCollection<Guid>>()), Times.Never);

        selection.IsSelected = true;
        context.Sut.SelectedGroupColor = context.Sut.GroupColorOptions[2];

        await context.Sut.SaveGroupAsync();

        var created = Assert.Single(context.Sut.Groups);
        Assert.Equal("Work", created.Name);
        Assert.Equal("#4F6BED", created.Group.Color);
        Assert.False(context.Sut.IsGroupEditorVisible);
        Assert.True(context.Sut.IsNativeAccountGroupsVisible);
        Assert.Equal(created.Id, context.Sut.GroupRevealRequest?.GroupId);
        context.AccountManager.Verify(value => value.SaveGroupAsync(
            It.Is<AccountGroup>(group => group.Name == "Work" && group.Color == "#4F6BED"),
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { account.ID }))));
        await AssertDisplayedCodesKeepRefreshingAsync(sut);

        await context.Sut.BeginEditGroupAsync(created.Id);
        Assert.True(context.Sut.IsEditingGroup);
        Assert.False(context.Sut.IsNativeAccountGroupsVisible);
        Assert.Equal("Work", context.Sut.GroupEditorName);
        Assert.True(Assert.Single(
            context.Sut.GroupEditorAccounts,
            value => value.AccountId == account.ID).IsSelected);
        context.Sut.GroupEditorName = "Projects";
        context.Sut.SelectedGroupColor = context.Sut.GroupColorOptions[0];

        await context.Sut.SaveGroupAsync();

        var edited = Assert.Single(context.Sut.Groups);
        Assert.Equal(created.Id, edited.Id);
        Assert.Equal("Projects", edited.Name);
        Assert.Equal("#4C956C", edited.Group.Color);
        Assert.All(context.Sut.Accounts, item => Assert.Equal(edited.Group, item.Group));
        context.AccountManager.Verify(
            value => value.GetAllOtpEntriesSortedAsync(),
            Times.Once);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task GroupEditor_SequentialCreatesAllowSameAccountInDistinctGroups()
    {
        var firstAccount = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice");
        var secondAccount = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "bob");
        IReadOnlyList<Account> storedAccounts = [firstAccount, secondAccount];
        var context = CreateContext(isConfigured: true, storedAccounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(storedAccounts));
        context.AccountManager
            .Setup(value => value.SaveGroupAsync(
                It.IsAny<AccountGroup>(),
                It.IsAny<IReadOnlyCollection<Guid>>()))
            .Callback<AccountGroup, IReadOnlyCollection<Guid>>((group, accountIds) =>
            {
                var selectedIds = accountIds.ToHashSet();
                storedAccounts = storedAccounts
                    .Select(account => account.WithGroupMembership(
                        group,
                        selectedIds.Contains(account.ID)))
                    .ToArray();
            })
            .ReturnsAsync(Result.Ok());
        context.AccountTotp
            .Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.BeginAddGroupAsync();
        foreach (var groupName in new[] { "test1", "test2", "test3" })
        {
            await context.Sut.BeginAddGroupAsync();
            context.Sut.GroupEditorName = groupName;
            Assert.True(context.Sut.IsCreatingGroup);
            Assert.All(context.Sut.GroupEditorAccounts, candidate => Assert.False(candidate.IsSelected));
            Assert.Single(
                    context.Sut.GroupEditorAccounts,
                    candidate => candidate.AccountId == firstAccount.ID)
                .IsSelected = true;
            await context.Sut.SaveGroupAsync();
        }

        Assert.Equal(3, context.Sut.Groups.Count);
        Assert.Equal(3, context.Sut.Groups.Select(group => group.Id).Distinct().Count());
        Assert.Equal(
            new[] { "test1", "test2", "test3" },
            context.Sut.Groups.Select(group => group.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, storedAccounts.Single(account => account.ID == firstAccount.ID).Groups.Count);
        Assert.Empty(storedAccounts.Single(account => account.ID == secondAccount.ID).Groups);
        context.AccountManager.Verify(value => value.SaveGroupAsync(
            It.IsAny<AccountGroup>(),
            It.IsAny<IReadOnlyCollection<Guid>>()), Times.Exactly(3));
        context.Sut.Dispose();
    }

    [Fact]
    public async Task GroupEditor_LargeAccountListPublishesOneVirtualizedCollectionReset()
    {
        var accounts = Enumerable.Range(1, 600)
            .Select(index => new Account(
                Guid.NewGuid(),
                $"Issuer {index}",
                ValidSecret,
                $"account-{index}"))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>(accounts));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var collectionEvents = 0;
        context.Sut.GroupEditorAccounts.CollectionChanged += (_, _) => collectionEvents++;

        await context.Sut.BeginAddGroupAsync();

        Assert.Equal(600, context.Sut.GroupEditorAccounts.Count);
        Assert.Equal(1, collectionEvents);
        context.Sut.Dispose();
    }

#if DEBUG
    [Fact]
    public async Task DebugSyntheticAccounts_UseSingleBatchCommitAndDeleteOnlyMarkedAccounts()
    {
        var normal = new Account(Guid.NewGuid(), "Personal", ValidSecret, "user@example.test");
        IReadOnlyList<Account> storedAccounts = [normal];
        var context = CreateContext(isConfigured: true, storedAccounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(() => context.Authorization.Object.State.Unlock())
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(storedAccounts));
        context.AccountManager
            .Setup(value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<IReadOnlyCollection<Account>>(accounts => storedAccounts = accounts.ToArray())
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(await context.Sut.AddDebugSyntheticAccountsAsync(600));

        Assert.Equal(601, storedAccounts.Count);
        Assert.Equal(600, storedAccounts.Count(account =>
            account.AccountName?.StartsWith("otp-harbor-debug-load-test:", StringComparison.Ordinal) == true));
        Assert.True(await context.Sut.DeleteDebugSyntheticAccountsAsync());
        Assert.Equal(normal, Assert.Single(storedAccounts));
        context.AccountManager.Verify(
            value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()),
            Times.Exactly(2));
        context.Sut.Dispose();
    }

    [Fact]
    public async Task DebugAccountMethods_ImportThroughProductionPipelineAndDeleteAllInOneCommit()
    {
        IReadOnlyList<Account> storedAccounts = [];
        var importedAccount = new Account(Guid.NewGuid(), "Google", ValidSecret, "load-test");
        var context = CreateContext(isConfigured: true, storedAccounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(() => context.Authorization.Object.State.Unlock())
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(storedAccounts));
        context.AccountManager
            .Setup(value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<IReadOnlyCollection<Account>>(accounts => storedAccounts = accounts.ToArray())
            .ReturnsAsync(Result.Ok());
        context.ExportService.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(),
                "fixture.json",
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { importedAccount }));
        context.AccountImport.Setup(value => value.ImportAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                ImportConflictStrategy.SkipExisting,
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Callback(() => storedAccounts = [importedAccount])
            .ReturnsAsync(Result.Ok(new AccountImportOutcome(
                AccountImportStatus.Completed,
                Added: 1)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await using var json = new MemoryStream([1, 2, 3]);

        Assert.True(await context.Sut.ImportAccountsAsync(
            json,
            "fixture.json",
            global::Xunit.TestContext.Current.CancellationToken));
        Assert.Single(storedAccounts);
        Assert.True(await context.Sut.DeleteAllAccountsAsync());
        Assert.Empty(storedAccounts);

        context.AccountManager.Verify(
            value => value.CommitImportAsync(
                It.Is<IReadOnlyCollection<Account>>(accounts => accounts.Count == 0)),
            Times.Once);
        context.Sut.Dispose();
    }
#endif

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GroupEditor_DeletesGroupWithoutDeletingAccountsAndResumesCodes(bool canReload)
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var account = new Account(
            Guid.NewGuid(),
            "GitHub",
            ValidSecret,
            "alice",
            group: group);
        IReadOnlyList<Account> storedAccounts = [account];
        var context = CreateContext(isConfigured: true, storedAccounts);
        using var sut = context.Sut;
        var groupDeleted = false;
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => groupDeleted && !canReload
                ? Result.Fail<IReadOnlyList<Account>>("Temporary vault read failure")
                : Result.Ok(storedAccounts));
        context.AccountManager
            .Setup(value => value.DeleteGroupAsync(group.Id))
            .Callback(() =>
            {
                storedAccounts = [account.WithGroup(null)];
                groupDeleted = true;
            })
            .ReturnsAsync(Result.Ok());
        ConfigureRotatingTestCodes(context);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.BeginEditGroupAsync(group.Id);
        await context.Sut.BeginDeleteGroupAsync();

        Assert.True(context.Sut.IsDeleteGroupConfirmationVisible);
        Assert.Contains("Work", context.Sut.GroupDeletePrompt);
        context.AccountTotp.Invocations.Clear();

        await context.Sut.ConfirmDeleteGroupAsync();

        Assert.True(sut.IsAccountListVisible);
        Assert.True(context.State.IsUnlocked);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(account.ID))), Times.Once);
        var row = Assert.Single(sut.Accounts);
        Assert.NotEmpty(row.Code);
        if (canReload)
        {
            Assert.False(sut.HasGroups);
            Assert.Null(row.Group);
        }
        context.AccountManager.Verify(value => value.DeleteGroupAsync(group.Id), Times.Once);
        context.AccountManager.Verify(
            value => value.DeleteAsync(It.IsAny<Account>()),
            Times.Never);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task FavoritesFilter_ShowsFavoritesAndCanBeNarrowedBySearch()
    {
        var github = new Account(
            Guid.NewGuid(),
            "GitHub",
            ValidSecret,
            "alice",
            isFavorite: true);
        var microsoft = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "bob");
        var gitlab = new Account(
            Guid.NewGuid(),
            "GitLab",
            ValidSecret,
            "carol",
            isFavorite: true);
        var context = CreateContext(isConfigured: true, [github, microsoft, gitlab]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.HasFavoriteAccounts);
        Assert.Equal(2, context.Sut.FavoriteCount);
        Assert.True(context.Sut.ToggleFavoritesFilterCommand.CanExecute(null));
        await context.Sut.ToggleFavoritesFilterAsync();

        Assert.True(context.Sut.IsFavoritesFilterSelected);
        Assert.Equal(2, context.Sut.Accounts.Count);
        Assert.All(context.Sut.Accounts, account => Assert.True(account.IsFavorite));

        context.Sut.SearchText = "hub";

        Assert.Equal(github.ID, Assert.Single(context.Sut.Accounts).Id);
        Assert.Equal("Showing 1 of 3 accounts", context.Sut.SearchResultSummary);
        await context.Sut.ClearSearchAsync();
        Assert.Equal(2, context.Sut.Accounts.Count);

        await context.Sut.ToggleFavoritesFilterAsync();

        Assert.False(context.Sut.IsFavoritesFilterSelected);
        Assert.Equal(3, context.Sut.Accounts.Count);
    }

    [Fact]
    public async Task ToggleAccountFavoriteAsync_PersistsAndUpdatesVisibleRow()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        using var sut = context.Sut;
        context.AccountManager
            .Setup(value => value.UpdateAsync(
                account,
                It.Is<Account>(updated => updated.IsFavorite)))
            .ReturnsAsync(Result.Ok());
        await OpenAccountListWithRotatingCodesAsync(context);
        var row = Assert.Single(context.Sut.Accounts);
        var changedProperties = new List<string?>();
        context.Sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Equal("Add to favorites", row.FavoriteActionText);

        await context.Sut.ToggleAccountFavoriteAsync(row);

        Assert.True(row.IsFavorite);
        Assert.Equal("Remove from favorites", row.FavoriteActionText);
        Assert.Equal(1, context.Sut.FavoriteCount);
        Assert.True(context.Sut.HasFavoriteAccounts);
        Assert.DoesNotContain(nameof(context.Sut.IsBusy), changedProperties);
        Assert.False(context.Sut.IsBusy);
        context.AccountManager.Verify(value => value.UpdateAsync(account, It.Is<Account>(updated => updated.IsFavorite)), Times.Once);
        context.AccountManager.Verify(value => value.GetAllOtpEntriesSortedAsync(), Times.AtLeastOnce);
        context.AccountManager.Verify(value => value.ReadImportSnapshotAsync(), Times.Never);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task ToggleAccountFavoriteAsync_RemovingLastFilteredFavorite_RevealsAllAccounts()
    {
        var favorite = new Account(
            Guid.NewGuid(),
            "Favorite",
            ValidSecret,
            "user",
            isFavorite: true);
        var other = new Account(Guid.NewGuid(), "Other", ValidSecret, "other");
        var context = CreateContext(isConfigured: true, [favorite, other]);
        using var sut = context.Sut;
        context.AccountManager
            .Setup(value => value.UpdateAsync(
                favorite,
                It.Is<Account>(updated => !updated.IsFavorite)))
            .ReturnsAsync(Result.Ok());
        await OpenAccountListWithRotatingCodesAsync(context);
        await context.Sut.ToggleFavoritesFilterAsync();
        var row = Assert.Single(context.Sut.Accounts);

        await context.Sut.ToggleAccountFavoriteAsync(row);

        Assert.False(context.Sut.IsFavoritesFilterSelected);
        Assert.False(context.Sut.HasFavoriteAccounts);
        Assert.Equal(2, context.Sut.Accounts.Count);
        Assert.Contains(context.Sut.Accounts, account => account.Id == favorite.ID && !account.IsFavorite);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task ToggleAccountFavoriteAsync_WhenUpdateFails_PreservesRowAndReportsLocalizedError()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account], cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.UpdateAsync(account, It.IsAny<Account>()))
            .ReturnsAsync(Result.Fail("synthetic failure"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var row = Assert.Single(context.Sut.Accounts);

        await context.Sut.ToggleAccountFavoriteAsync(row);

        Assert.False(row.IsFavorite);
        Assert.Equal("Zu Favoriten hinzufügen", row.FavoriteActionText);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.FavoriteUpdateFailed),
            context.Sut.NotificationText);
        Assert.Equal(NotificationSeverity.Error, context.Sut.NotificationSeverity);
    }

    [Fact]
    public async Task CopyAccountCodeAsync_CopiesCodeDisplayedInAccountRow()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.AccountTotp.Invocations.Clear();
        var accountRow = Assert.Single(context.Sut.Accounts);

        await context.Sut.CopyAccountCodeAsync(accountRow);

        Assert.Equal(account.ID, context.Sut.SelectedAccount?.Id);
        context.AccountTotp.Verify(value => value.GenerateAsync(account.ID), Times.Never);
        context.Clipboard.Verify(value => value.CopyAndScheduleClearAsync(
            "123456",
            TimeSpan.FromSeconds(AppSettings.DefaultClearClipboardSeconds)), Times.Once);
        Assert.Empty(context.Sut.NotificationText);
        Assert.Equal(context.Strings.Get(MobileStringKeys.CodeCopied), accountRow.CopyConfirmation);

        await Task.Delay(
            TimeSpan.FromMilliseconds(1100),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.Empty(context.Sut.NotificationText);

        await Task.Delay(
            TimeSpan.FromMilliseconds(1000),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.Empty(context.Sut.NotificationText);
        Assert.Equal(NotificationSeverity.Information, context.Sut.NotificationSeverity);
        Assert.Empty(accountRow.CopyConfirmation);
    }

    [Fact]
    public async Task CopyAccountCodeAsync_LegacyDisabledSettingStillUsesNormalizedLifetime()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.SettingsValue.ClearClipboardEnabled = false;
        context.SettingsValue.ClearClipboardSeconds = 12;
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var accountRow = Assert.Single(context.Sut.Accounts);

        await context.Sut.CopyAccountCodeAsync(accountRow);

        context.Clipboard.Verify(value => value.CopyAndScheduleClearAsync(
            "123456",
            TimeSpan.FromSeconds(10)), Times.Once);
        context.Clipboard.Verify(value => value.CopyAsync(
            It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AccountCountdown_BatchesBindingUpdatesWhileListIsScrolling()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        using var sut = context.Sut;
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await sut.InitializeAsync();
        sut.UnlockPassword = "synthetic password";
        await sut.UnlockAsync();
        var row = Assert.Single(sut.Accounts);
        var changedProperties = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        row.PropertyChanged += (_, args) => changedProperties.Enqueue(args.PropertyName);

        sut.SetAccountListScrolling(true);
        var remainingWhileScrolling = row.RemainingSeconds;
        await WaitUntilAsync(
            () => row.RemainingSeconds < remainingWhileScrolling,
            TimeSpan.FromSeconds(10));

        Assert.DoesNotContain(nameof(MobileAccountItem.RemainingSeconds), changedProperties);
        Assert.DoesNotContain(nameof(MobileAccountItem.IsExpiring), changedProperties);

        sut.SetAccountListScrolling(false);

        Assert.DoesNotContain(nameof(MobileAccountItem.RemainingSeconds), changedProperties);
        Assert.DoesNotContain(nameof(MobileAccountItem.IsExpiring), changedProperties);

        await WaitUntilAsync(
            () => changedProperties.Contains(nameof(MobileAccountItem.IsExpiring)),
            TimeSpan.FromSeconds(10));

        Assert.Contains(nameof(MobileAccountItem.RemainingSeconds), changedProperties);
        Assert.Contains(nameof(MobileAccountItem.IsExpiring), changedProperties);
    }

    [Fact]
    public async Task AccountCodeRefresh_LargeListsPrecomputeAllRowsInOneStorageRead()
    {
        var accounts = Enumerable.Range(1, 500)
            .Select(index => new Account(
                Guid.NewGuid(),
                $"Issuer {index}",
                ValidSecret,
                $"account-{index}"))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();
        await WaitUntilAsync(() => context.Sut.Accounts.All(account => account.Code.Length > 0));

        Assert.Equal(500, context.Sut.Accounts.Count);
        context.AccountTotp.Verify(
            value => value.GenerateManyAsync(It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 500)),
            Times.Once);
        context.AccountTotp.Verify(
            value => value.GenerateAsync(It.IsAny<Guid>()),
            Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AccountCodeRefresh_LargeListsNotifyOnlyRealizedRows()
    {
        var accounts = Enumerable.Range(1, 100)
            .Select(index => new Account(
                Guid.NewGuid(),
                $"Issuer {index}",
                ValidSecret,
                $"account-{index}"))
            .ToArray();
        var context = CreateContext(isConfigured: true, accounts);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var generated = new TaskCompletionSource<Result<AccountTotpGenerationBatch>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.AccountTotp
            .Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns(generated.Task);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var realized = context.Sut.Accounts.Take(10).ToArray();
        var realizedChanges = new List<string?>();
        var offscreenChanges = new List<string?>();
        realized[0].PropertyChanged += (_, args) => realizedChanges.Add(args.PropertyName);
        context.Sut.Accounts[50].PropertyChanged += (_, args) =>
            offscreenChanges.Add(args.PropertyName);
        context.Sut.SetRealizedAccounts(realized);

        generated.SetResult(Result.Ok(new AccountTotpGenerationBatch(
            accounts.ToDictionary(
                account => account.ID,
                _ => new TotpGenerationResult("123456", 20, 30)),
            new HashSet<Guid>())));
        await WaitUntilAsync(() => context.Sut.Accounts.All(account => account.Code.Length > 0));

        Assert.Contains(nameof(MobileAccountItem.DisplayCode), realizedChanges);
        Assert.Contains(nameof(MobileAccountItem.RemainingSeconds), realizedChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.DisplayCode), offscreenChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.RemainingSeconds), offscreenChanges);
        Assert.Equal("123 456", context.Sut.Accounts[50].DisplayCode);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AccountCodeRefresh_RegeneratesOnlyRowsWhoseCodesExpire()
    {
        var first = new Account(Guid.NewGuid(), "First", ValidSecret, "one");
        var second = new Account(Guid.NewGuid(), "Second", ValidSecret, "two");
        var context = CreateContext(isConfigured: true, [first, second]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var refreshCount = 0;
        context.AccountTotp
            .Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((IReadOnlyCollection<Guid> accountIds) =>
            {
                var refresh = Interlocked.Increment(ref refreshCount);
                var codes = accountIds.ToDictionary(
                    accountId => accountId,
                    accountId => new TotpGenerationResult(
                        accountId == first.ID ? "111111" : "222222",
                        refresh == 1 && accountId == first.ID ? 1 : 20,
                        30));
                return Task.FromResult(Result.Ok(new AccountTotpGenerationBatch(
                    codes,
                    new HashSet<Guid>())));
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";

        await context.Sut.UnlockAsync();
        await WaitUntilAsync(() => Volatile.Read(ref refreshCount) >= 2);

        context.AccountTotp.Verify(
            value => value.GenerateManyAsync(It.Is<IReadOnlyCollection<Guid>>(ids =>
                ids.Count == 1 && ids.Contains(first.ID))),
            Times.Once);
        context.AccountTotp.Verify(
            value => value.GenerateManyAsync(It.Is<IReadOnlyCollection<Guid>>(ids =>
                ids.Count == 1 && ids.Contains(second.ID))),
            Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task SwipeAccountActions_SelectAccountAndOpenEditOrDeleteConfirmation()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var item = Assert.Single(context.Sut.Accounts);
        Assert.True(context.Sut.IsNativeAccountListVisible);

        await context.Sut.BeginEditForAccountAsync(item);

        Assert.True(context.Sut.IsEditorVisible);
        Assert.False(context.Sut.IsNativeAccountListVisible);
        Assert.Equal(account.Issuer, context.Sut.EditorIssuer);
        await context.Sut.CancelEditAsync();
        Assert.True(context.Sut.IsNativeAccountListVisible);

        await context.Sut.BeginDeleteForAccountAsync(item);

        Assert.True(context.Sut.IsDeleteConfirmationVisible);
        Assert.True(context.Sut.IsSharedDeleteConfirmationVisible);
        Assert.False(context.Sut.IsNativeAccountListVisible);
        Assert.Same(item, Assert.Single(context.Sut.Accounts));
        Assert.Equal(account.ID, context.Sut.SelectedAccount?.Id);
        await context.Sut.CancelDeleteAsync();
        Assert.True(context.Sut.IsNativeAccountListVisible);
        Assert.Same(item, Assert.Single(context.Sut.Accounts));

        context.Sut.UseNativeDeleteConfirmation();
        await context.Sut.BeginDeleteForAccountAsync(item);

        Assert.True(context.Sut.IsDeleteConfirmationVisible);
        Assert.False(context.Sut.IsSharedDeleteConfirmationVisible);
        Assert.True(context.Sut.IsNativeAccountListVisible);
        await context.Sut.CancelDeleteAsync();
    }

    [Fact]
    public async Task DeleteConfirmation_KeepsOriginalAccountWhenSelectionChangeIsAttempted()
    {
        var first = new Account(Guid.NewGuid(), "First", ValidSecret, "one");
        var second = new Account(Guid.NewGuid(), "Second", ValidSecret, "two");
        var context = CreateContext(isConfigured: true, [first, second]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        context.AccountManager
            .Setup(value => value.DeleteAsync(It.Is<Account>(account => account.ID == first.ID)))
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var firstItem = context.Sut.Accounts.Single(account => account.Id == first.ID);
        var secondItem = context.Sut.Accounts.Single(account => account.Id == second.ID);
        var collectionChanges = new List<NotifyCollectionChangedAction>();
        context.Sut.Accounts.CollectionChanged += (_, args) =>
            collectionChanges.Add(args.Action);

        await context.Sut.BeginDeleteForAccountAsync(firstItem);
        context.Sut.SelectedAccount = secondItem;

        Assert.Equal(first.ID, context.Sut.SelectedAccount?.Id);
        Assert.Contains(firstItem.DisplayName, context.Sut.DeletePrompt, StringComparison.Ordinal);
        Assert.DoesNotContain(secondItem.DisplayName, context.Sut.DeletePrompt, StringComparison.Ordinal);

        await context.Sut.ConfirmDeleteAsync();

        context.AccountManager.Verify(
            value => value.DeleteAsync(It.Is<Account>(account => account.ID == first.ID)),
            Times.Once);
        context.AccountManager.Verify(
            value => value.DeleteAsync(It.Is<Account>(account => account.ID == second.ID)),
            Times.Never);
        Assert.Equal([NotifyCollectionChangedAction.Remove], collectionChanges);
        Assert.Same(secondItem, Assert.Single(context.Sut.Accounts));
    }

    [Fact]
    public async Task DeleteConfirmation_WhenCheckpointFails_RequiresExplicitSecondConfirmation()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "alice");
        var backup = new Mock<IAutomaticBackupCoordinator>();
        backup.SetupGet(value => value.Status).Returns(new AutomaticBackupStatus(
            true, false, "Backups", null, AutomaticBackupStatusKind.Ready));
        backup.Setup(value => value.InitializeAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok());
        backup.Setup(value => value.EnsureCurrentCheckpointAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail<AutomaticBackupRunResult>("unavailable"));
        var context = CreateContext(isConfigured: true, [account], automaticBackup: backup.Object);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp.Setup(value => value.GenerateAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        context.AccountManager.Setup(value => value.DeleteAsync(account)).ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginDeleteForAccountAsync(Assert.Single(context.Sut.Accounts));

        await context.Sut.ConfirmDeleteAsync();

        Assert.True(context.Sut.IsDeleteConfirmationVisible);
        Assert.Equal("Backup checkpoint failed", context.Sut.DeleteConfirmTitle);
        Assert.Equal("Delete anyway", context.Sut.DeleteConfirmationActionText);
        context.AccountManager.Verify(value => value.DeleteAsync(account), Times.Never);

        await context.Sut.ConfirmDeleteAsync();

        context.AccountManager.Verify(value => value.DeleteAsync(account), Times.Once);
        backup.Verify(value => value.EnsureCurrentCheckpointAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScanQrAsync_WhenScannerIsUnavailable_OffersManualFallback()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Unavailable);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.ScanQrAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.QrScannerUnavailable),
            context.Sut.NotificationText);
        context.QrImport.Verify(value => value.ImportWithConflictResolutionAsync(
            It.IsAny<string>(),
            It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(MobileQrScanStatus.Cancelled)]
    [InlineData(MobileQrScanStatus.Failed)]
    public async Task ImportQrImageAsync_WhenPickerDoesNotDecode_ReturnsWithoutImporting(MobileQrScanStatus status)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.PickImageAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileQrScanResult(status, string.Empty));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.ImportQrImageAsync();

        Assert.False(context.Sut.IsBusy);
        Assert.True(context.Sut.IsSettingsVisible);
        Assert.False(context.Sut.IsImportResultVisible);
        Assert.Equal(status == MobileQrScanStatus.Failed ? context.Strings.Get(MobileStringKeys.QrScanFailed) : string.Empty,
            context.Sut.NotificationText);
        context.QrScanner.Verify(value => value.PickImageAsync(It.IsAny<CancellationToken>()), Times.Once);
        context.QrScanner.Verify(value => value.ScanAsync(It.IsAny<CancellationToken>()), Times.Never);
        context.QrImport.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScanQrAsync_WhenImportSucceeds_ShowsLocalizedResult()
    {
        const string payload =
            "otpauth://totp/Example:user?secret=JBSWY3DPEHPK3PXP&issuer=Example";
        var importedId = Guid.NewGuid();
        var storedAccounts = new List<Account>();
        var context = CreateContext(isConfigured: true, storedAccounts);
        using var sut = context.Sut;
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Callback(() => storedAccounts.Add(new Account(importedId, "Example", ValidSecret, "user")))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.Added,
                importedId,
                "Example",
                "user")));
        await OpenAccountListWithRotatingCodesAsync(context);
        context.Sut.SearchText = "temporarily hidden";

        await context.Sut.ScanQrAsync();

        Assert.Equal("1", context.Sut.ImportResult!.Metrics[0].Count);
        Assert.True(context.Sut.IsImportResultVisible);
        Assert.Equal(importedId, context.Sut.AccountRevealRequest?.AccountId);
        Assert.Empty(context.Sut.SearchText);

        await context.Sut.DismissImportResultAsync();

        Assert.False(context.Sut.IsImportResultVisible);
        Assert.Null(context.Sut.ImportResult);
        Assert.Equal(importedId, Assert.Single(sut.Accounts).Id);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task ScanQrAsync_WhenExactAccountIsSkipped_RevealsExistingAccount()
    {
        const string payload =
            "otpauth://totp/Example:user?secret=JBSWY3DPEHPK3PXP&issuer=Example";
        var existingId = Guid.NewGuid();
        var context = CreateContext(
            isConfigured: true,
            [new Account(existingId, "Example", ValidSecret, "user")]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.DuplicateUnchanged,
                existingId,
                "Example",
                "user")));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SearchText = "temporarily hidden";

        await context.Sut.ScanQrAsync();

        Assert.Equal(existingId, context.Sut.AccountRevealRequest?.AccountId);
        Assert.Empty(context.Sut.SearchText);
        Assert.Equal("1", context.Sut.ImportResult!.Metrics[3].Count);
        Assert.True(context.Sut.IsImportResultVisible);
    }

    [Fact]
    public async Task ScanQrAsync_WhenBulkMigrationIsScanned_ImportsWithoutAdditionalConfirmation()
    {
        const string payload = "otpauth-migration://offline?data=synthetic";
        var importedId = Guid.NewGuid();
        var context = CreateContext(isConfigured: true, cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        context.QrPayloadValidator.Setup(value => value.Validate(payload))
            .Returns(new QrPayloadValidationResult(
                true,
                "Example",
                "user",
                QrPayloadKind.GoogleAuthenticatorMigration,
                3));
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new QrAccountImportOutcome(
                QrAccountImportStatus.BulkImported,
                importedId,
                "Example",
                "user",
                TotalCount: 3,
                AddedCount: 2,
                DuplicateCount: 1,
                BatchIndex: 0,
                BatchSize: 2)));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.ScanQrAsync();

        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.True(context.Sut.IsImportResultVisible);
        Assert.True(context.Sut.ImportResult!.Success);
        Assert.Equal(context.Strings.Get(CommonStringKeys.ImportResultQrComplete), context.Sut.ImportResult!.Title);
        Assert.Equal(context.Strings.Get(CommonStringKeys.ImportResultSaved), context.Sut.ImportResult!.Subtitle);
        Assert.Equal(string.Format(CultureInfo.GetCultureInfo("de"), context.Strings.Get(CommonStringKeys.ImportResultNextBatch), 1, 2),
            context.Sut.ImportResult!.NextBatchText);
        Assert.Equal(["2", "0", "0", "1", "0", "0"], context.Sut.ImportResult!.Metrics.Select(metric => metric.Count));
        Assert.Equal(context.Strings.Get(CommonStringKeys.ImportResultUnchanged), context.Sut.ImportResult!.Metrics[3].Label);
        context.QrImport.Verify(value => value.ImportWithConflictResolutionAsync(
            payload,
            It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScanQrAsync_WhenAccountConflicts_UsesLocalizedExplicitDecision()
    {
        const string payload =
            "otpauth://totp/Example:user?secret=JBSWY3DPEHPK3PXP&issuer=Example";
        var importedId = Guid.NewGuid();
        var context = CreateContext(isConfigured: true, cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        var conflictRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                string _,
                Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>> resolve,
                CancellationToken cancellationToken) =>
            {
                conflictRequested.TrySetResult();
                var resolution = await resolve(
                    new QrAccountImportPreview(
                        1,
                        0,
                        0,
                        [new QrAccountConflict(0, "Example", "user", true, false)],
                        0,
                        1)
                    {
                        Entries = [new("Example", "user", "SHA1", 6, 30) { Existing = new("Example", "user", "SHA1", 6, 30) }]
                    },
                    cancellationToken);
                var decision = Assert.Single(resolution!.Conflicts);
                Assert.Equal(QrAccountConflictDecision.UpdateExisting, decision.Decision);
                return Result.Ok(new QrAccountImportOutcome(
                    QrAccountImportStatus.Updated,
                    importedId,
                    "Example",
                    "user"));
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        var scanTask = context.Sut.ScanQrAsync();
        await conflictRequested.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        await WaitUntilAsync(() => context.Sut.MigrationImport.HasSelectedFile);
        Assert.False(context.Sut.IsQrImportResolutionVisible);
        context.Sut.MigrationImport.ReviewFileCommand.Execute(null);
        await WaitUntilAsync(() => context.Sut.IsExternalImportReviewVisible);
        var review = context.Sut.ExternalImportReview!;
        Assert.Equal(1, review.ConflictCount);
        var conflict = Assert.Single(review.Rows);
        Assert.Contains("Example", conflict.Identity);
        Assert.DoesNotContain(ValidSecret, conflict.ChangedFieldsText, StringComparison.Ordinal);
        conflict.IsReplace = true;
        review.ImportCommand.Execute(null);
        await scanTask.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.False(context.Sut.IsQrImportResolutionVisible);
        Assert.True(context.Sut.IsImportResultVisible);
        Assert.Equal("1", context.Sut.ImportResult!.Metrics[1].Count);
    }

    [Fact]
    public async Task ScanQrAsync_WhenConflictReviewIsCancelled_ClosesWithoutResult()
    {
        const string payload =
            "otpauth://totp/Example:user?secret=JBSWY3DPEHPK3PXP&issuer=Example";
        var existing = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [existing]);
        using var sut = context.Sut;
        context.QrScanner.Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(MobileQrScanResult.Successful(payload));
        var conflictRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.QrImport.Setup(value => value.ImportWithConflictResolutionAsync(
                payload,
                It.IsAny<Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                string _,
                Func<QrAccountImportPreview, CancellationToken, Task<QrAccountImportResolution?>> resolve,
                CancellationToken cancellationToken) =>
            {
                conflictRequested.TrySetResult();
                var resolution = await resolve(
                    new QrAccountImportPreview(
                        1,
                        0,
                        0,
                        [new QrAccountConflict(0, "Example", "user", true, false)],
                        0,
                        1)
                    {
                        Entries = [new("Example", "user", "SHA1", 6, 30) { Existing = new("Example", "user", "SHA1", 6, 30) }]
                    },
                    cancellationToken);
                Assert.Null(resolution);
                return Result.Ok(new QrAccountImportOutcome(
                    QrAccountImportStatus.Cancelled,
                    Guid.Empty,
                    "Example",
                    "user"));
            });
        await OpenAccountListWithRotatingCodesAsync(context);

        var scanTask = context.Sut.ScanQrAsync();
        await conflictRequested.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        await WaitUntilAsync(() => context.Sut.MigrationImport.HasSelectedFile);
        context.Sut.MigrationImport.ReviewFileCommand.Execute(null);
        await WaitUntilAsync(() => context.Sut.IsExternalImportReviewVisible);
        context.AccountTotp.Invocations.Clear();
        context.Sut.ExternalImportReview!.CancelCommand.Execute(null);
        await scanTask.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.False(context.Sut.IsQrImportResolutionVisible);
        Assert.False(context.Sut.IsImportResultVisible);
        Assert.Null(context.Sut.ImportResult);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(existing.ID))), Times.Once);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task LockAsync_AfterSettings_ReopensSettingsOnlyAfterSuccessfulUnlock()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.LockAsync();

        Assert.True(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.IsSettingsVisible);

        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsSettingsVisible);
        Assert.False(context.Sut.IsAccountListVisible);
    }

    [Fact]
    public async Task LockAsync_WhileEditingExistingAccount_ReloadsPersistedEditorById()
    {
        var account = new Account(Guid.NewGuid(), "Persisted issuer", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();
        context.Sut.EditorIssuer = "Unsaved draft";

        await context.Sut.LockAsync();

        Assert.False(context.Sut.IsEditorVisible);
        Assert.Empty(context.Sut.EditorIssuer);

        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsEditorVisible);
        Assert.Equal(account.ID, context.Sut.SelectedAccount?.Id);
        Assert.Equal("Persisted issuer", context.Sut.EditorIssuer);
        Assert.Equal(ValidSecret, context.Sut.EditorSecret);
    }

    [Fact]
    public async Task LockAsync_WhileAddingAccount_DoesNotRetainUnsavedDraft()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Unsaved issuer";
        context.Sut.EditorSecret = ValidSecret;

        await context.Sut.LockAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.False(context.Sut.IsEditorVisible);
        Assert.Empty(context.Sut.EditorIssuer);
        Assert.Empty(context.Sut.EditorSecret);
    }

    [Fact]
    public async Task LockAsync_WhileEditingExistingGroup_ReloadsPersistedGroupById()
    {
        var group = new AccountGroup(Guid.NewGuid(), "Persisted group", "#4F6BED");
        var account = new Account(
            Guid.NewGuid(),
            "Example",
            ValidSecret,
            "user",
            group: group);
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginEditGroupAsync(group.Id);
        context.Sut.GroupEditorName = "Unsaved group name";

        await context.Sut.LockAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        Assert.True(context.Sut.IsGroupEditorVisible);
        Assert.True(context.Sut.IsEditingGroup);
        Assert.Equal("Persisted group", context.Sut.GroupEditorName);
    }

    [Fact]
    public async Task LockAsync_DuringQrScan_CancelsScanAndClearsUnlockedState()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        var scanStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.QrScanner
            .Setup(value => value.ScanAsync(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken cancellationToken) =>
            {
                scanStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return MobileQrScanResult.Cancelled;
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        var scanTask = context.Sut.ScanQrAsync();
        await scanStarted.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.True(context.Sut.IsBusy);
        Assert.True(context.Sut.LockCommand.CanExecute(null));

        await context.Sut.LockAsync();
        await scanTask.WaitAsync(
            TimeSpan.FromSeconds(2),
            global::Xunit.TestContext.Current.CancellationToken);

        context.Authorization.Verify(value => value.Lock(), Times.Once);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.IsBusy);
        Assert.Empty(context.Sut.Accounts);
        Assert.Null(context.Sut.SelectedAccount);
    }

    [Fact]
    public async Task ShowQrAsync_ClearsSensitivePngAndDisposesImageWhenBackgrounded()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp
            .Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(new TotpGenerationResult("123456", 20, 30)));
        var sensitivePng = SensitiveBuffer.CopyFrom([1, 2, 3]);
        context.AccountQrCode.Setup(value => value.GenerateAsync(account.ID))
            .ReturnsAsync(Result.Ok(sensitivePng));
        var imageLifetime = new Mock<IDisposable>();
        context.QrImageFactory.Setup(value => value.Create(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns(new MobileQrImageHandle(Mock.Of<IImage>(), imageLifetime.Object));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.ShowQrAsync();

        Assert.True(context.Sut.HasQrImage);
        Assert.Throws<ObjectDisposedException>(() => _ = sensitivePng.Memory);

        context.Sut.OnEnteredBackground(lockImmediately: false);

        Assert.False(context.Sut.HasQrImage);
        imageLifetime.Verify(value => value.Dispose(), Times.Once);
    }

    [Fact]
    public async Task ExportBackupAsync_UsesOnlyEncryptedExportAndClearsPasswordInputs()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.CreateEncryptedBackupAsync(
                It.Is<string>(name => name.EndsWith(
                    BackupFileExtensions.EncryptedBackup,
                    StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileWritableDocument(
                new MemoryStream(),
                _ => Task.CompletedTask,
                "otp-harbor-20260920.otphbp"));
        context.ExportService.Setup(value => value.ExportToEncryptedStreamAsync(
                It.IsAny<IEnumerable<Account>>(),
                "backup-password",
                It.IsAny<Stream>(),
                ExportFileFormat.Json,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.BackupPassword = "backup-password";
        context.Sut.BackupPasswordConfirmation = "backup-password";

        await context.Sut.ExportBackupAsync();

        Assert.Empty(context.Sut.BackupPassword);
        Assert.Empty(context.Sut.BackupPasswordConfirmation);
        Assert.Equal(
            string.Format(
                context.Strings.Get(MobileStringKeys.BackupExported),
                "otp-harbor-20260920.otphbp"),
            context.Sut.NotificationText);
        context.ExportService.Verify(value => value.ExportToStreamAsync(
            It.IsAny<IEnumerable<Account>>(),
            It.IsAny<Stream>(),
            It.IsAny<ExportFileFormat>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExportBackupAsync_WhenEncryptionOrCloseFails_DiscardsIncompleteDocument(bool failOnClose, bool failDiscard)
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        using var stream = failOnClose ? new FailingExportCloseStream() : new MemoryStream();
        var discarded = false;
        var streamWasClosedBeforeDiscard = false;
        context.Documents.Setup(value => value.CreateEncryptedBackupAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileWritableDocument(
                stream,
                _ =>
                {
                    discarded = true;
                    streamWasClosedBeforeDiscard = !stream.CanWrite;
                    return failDiscard ? Task.FromException(new IOException("Synthetic discard failure")) : Task.CompletedTask;
                }));
        context.ExportService.Setup(value => value.ExportToEncryptedStreamAsync(
                It.IsAny<IEnumerable<Account>>(),
                "backup-password",
                It.IsAny<Stream>(),
                ExportFileFormat.Json,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(failOnClose ? Result.Ok() : Result.Fail("synthetic encryption failure"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.BackupPassword = "backup-password";
        context.Sut.BackupPasswordConfirmation = "backup-password";

        await context.Sut.ExportBackupAsync();

        Assert.True(discarded);
        Assert.True(streamWasClosedBeforeDiscard);
        Assert.Equal(
            context.Strings.Get(failDiscard ? MobileStringKeys.BackupExportCleanupFailed : MobileStringKeys.BackupExportFailed),
            context.Sut.NotificationText);
        Assert.False(context.Sut.IsBusy);
        Assert.Empty(context.Sut.BackupPassword);
        Assert.Empty(context.Sut.BackupPasswordConfirmation);
    }

    private sealed class FailingExportCloseStream : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            var wasOpen = CanWrite;
            base.Dispose(disposing);
            if (disposing && wasOpen) throw new IOException("Synthetic close failure");
        }
    }

    [Fact]
    public async Task ImportBackupAsync_WhenEveryAccountIsIdentical_ShowsNoImportAcknowledgement()
    {
        var importedAccount = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "backup.otphbp"));
        context.ExportService.Setup(value => value.ImportFromEncryptedStreamAsync(
                "backup-password",
                It.IsAny<Stream>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { importedAccount }));
        context.AccountImport.Setup(value => value.RestoreBackupWithConflictResolutionAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                IReadOnlyList<Account> _,
                Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve,
                CancellationToken cancellationToken) =>
            {
                var resolution = await resolve(
                    new AccountImportPreview(1, 1, ImportConflictStrategy.SkipExisting)
                    {
                        UnchangedCount = 1
                    },
                    cancellationToken);
                return Result.Ok(resolution is not null
                    ? new AccountImportOutcome(AccountImportStatus.Completed, Added: 0, Skipped: 1)
                    : new AccountImportOutcome(AccountImportStatus.Cancelled));
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ImportPassword = "backup-password";

        var importTask = context.Sut.ImportBackupAsync();
        for (var attempt = 0;
             attempt < 20 && !context.Sut.IsImportConfirmationVisible;
             attempt++)
        {
            await Task.Yield();
        }

        Assert.True(context.Sut.IsImportConfirmationVisible);
        Assert.True(context.Sut.IsImportConfirmationAcknowledgementOnly);
        Assert.False(context.Sut.IsImportConfirmationCancelVisible);
        Assert.Equal(context.Strings.Get(MobileStringKeys.NoImportTitle),
            context.Sut.ImportConfirmationTitle);
        Assert.Equal(context.Strings.Get(MobileStringKeys.NoImportIdentical),
            context.Sut.ImportConfirmationText);
        Assert.Equal(context.Strings.Get(MobileStringKeys.Ok), context.Sut.ConfirmImportText);

        await context.Sut.ResolveImportConfirmationAsync(true);
        await importTask;

        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.Empty(context.Sut.ImportPassword);
        Assert.Empty(context.Sut.NotificationText);
    }

    [Fact]
    public async Task ImportBackupAsync_WhenExtensionIsUnsupported_RejectsBeforeDecoding()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "backup.json"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ImportPassword = "backup-password";

        await context.Sut.ImportBackupAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.BackupImportRejected),
            context.Sut.NotificationText);
        Assert.False(context.Sut.IsBusy);
        context.ExportService.Verify(value => value.ImportFromEncryptedStreamAsync(
            It.IsAny<string>(),
            It.IsAny<Stream>(),
            It.IsAny<CancellationToken>()), Times.Never);
        context.AutomaticBackupSnapshots.Verify(value => value.ReadAccountsAsync(
            It.IsAny<Stream>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportBackupAsync_AutomaticBackup_UsesMasterPasswordSnapshotReader()
    {
        var importedAccount = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var storedAccounts = new List<Account>();
        var context = CreateContext(isConfigured: true, storedAccounts);
        using var sut = context.Sut;
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "backup.otphbackup"));
        context.AutomaticBackupSnapshots.Setup(value => value.ReadAccountsAsync(
                It.IsAny<Stream>(),
                "master-password",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([importedAccount]));
        context.AccountImport.Setup(value => value.RestoreBackupWithConflictResolutionAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Callback(() => storedAccounts.Add(importedAccount))
            .ReturnsAsync(Result.Ok(new AccountImportOutcome(
                AccountImportStatus.Completed,
                Added: 1)));
        await OpenAccountListWithRotatingCodesAsync(context);
        await context.Sut.ShowSettingsAsync();
        context.Sut.ImportPassword = "master-password";

        await context.Sut.ImportBackupAsync();

        context.AutomaticBackupSnapshots.Verify(value => value.ReadAccountsAsync(
            It.IsAny<Stream>(),
            "master-password",
            It.IsAny<CancellationToken>()), Times.Once);
        context.ExportService.Verify(value => value.ImportFromEncryptedStreamAsync(
            It.IsAny<string>(),
            It.IsAny<Stream>(),
            It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("1", sut.ImportResult!.Metrics[0].Count);
        await sut.DismissImportResultAsync();
        await sut.ShowAccountsAsync();
        Assert.Equal(importedAccount.ID, Assert.Single(sut.Accounts).Id);
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task ImportBackupAsync_EmptyAutomaticBackup_ShowsSafeNoOpInsteadOfError()
    {
        var context = CreateContext(isConfigured: true, cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "empty.otphbackup"));
        context.AutomaticBackupSnapshots.Setup(value => value.ReadAccountsAsync(
                It.IsAny<Stream>(),
                "master-password",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<Account>>([]));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ImportPassword = "master-password";

        await context.Sut.ImportBackupAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.BackupContainsNoAccounts),
            context.Sut.NotificationText);
        Assert.Equal(NotificationSeverity.Information, context.Sut.NotificationSeverity);
        context.AccountImport.Verify(value => value.RestoreBackupWithConflictResolutionAsync(
            It.IsAny<IReadOnlyList<Account>>(),
            It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportAccountFileAsync_WhenEveryTotpAlreadyExists_StillReportsExcludedNonOtpEntries()
    {
        var account = new Account(Guid.NewGuid(), "Demo", ValidSecret, "alice");
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(new MemoryStream([1]), "export.json"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(), "export.json", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { account })
                .WithSuccess(new AccountImportReadSummary(1, nonOtpCount: 3)));
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (IReadOnlyList<Account> _,
                Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve,
                CancellationToken token) =>
            {
                await resolve(new AccountImportPreview(1, 1, ImportConflictStrategy.SkipExisting)
                {
                    UnchangedCount = 1,
                    Entries = [new AccountImportEntryPreview("Demo", "alice", "SHA1", 6, 30) { Existing = new("Demo", "alice", "SHA1", 6, 30) }]
                }, token);
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.Completed, Skipped: 1));
            });
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var importing = context.Sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => context.Sut.MigrationImport.HasSelectedFile);
        Assert.False(context.Sut.IsExternalImportReviewVisible);
        context.Sut.MigrationImport.ReviewFileCommand.Execute(null);
        await WaitUntilAsync(() => context.Sut.IsExternalImportReviewVisible);
        Assert.False(context.Sut.MigrationImport.HasSelectedFile);
        var review = Assert.IsType<TOTP.Avalonia.Shared.Import.ImportReviewViewModel>(context.Sut.ExternalImportReview);
        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.Equal(3, review.UnsupportedCount);
        Assert.Equal(1, review.DuplicateCount);
        Assert.False(review.CanImport);
        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        await importing;
        Assert.False(context.Sut.IsExternalImportReviewVisible);
    }

    [Theory]
    [InlineData(false, "en")]
    [InlineData(true, "en")]
    [InlineData(true, "de")]
    [InlineData(true, "fr")]
    [InlineData(true, "es")]
    public async Task ImportAccountFileAsync_UsesPortableParserAndTransactionalImportWorkflow(bool fromSettings, string culture)
    {
        var importedAccount = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice");
        var context = CreateContext(isConfigured: true, cultureName: culture);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "authenticator-export.txt"));
        context.ExportService.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(),
                "authenticator-export.txt",
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { importedAccount }));
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(
                It.Is<IReadOnlyList<Account>>(accounts =>
                    accounts.Count == 1 && ReferenceEquals(accounts[0], importedAccount)),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new AccountImportOutcome(
                AccountImportStatus.Completed,
                Added: 1,
                Replaced: 0,
                Skipped: 0)));
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(context.Sut.MigrationImport);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        if (fromSettings) await context.Sut.ShowSettingsAsync();
        Assert.True(context.Sut.MigrationImport.FileCommand.CanExecute(null));

        await context.Sut.ImportAccountFileAsync();

        context.ExportService.VerifyAll();
        context.AccountImport.VerifyAll();
        Assert.True(context.Sut.IsImportResultVisible);
        var result = Assert.IsType<TOTP.Avalonia.Shared.Import.ImportResultPresentation>(context.Sut.ImportResult);
        Assert.Equal(context.Strings.Get(CommonStringKeys.ImportResultComplete), result.Title);
        Assert.Equal(context.Strings.Get(CommonStringKeys.ImportResultSaved), result.Subtitle);
        Assert.Equal(["1", "0", "0", "0", "0", "0"], result.Metrics.Select(metric => metric.Count));
        Assert.Empty(context.Sut.NotificationText);
        Assert.Equal(fromSettings, context.Sut.IsSettingsVisible);

        await context.Sut.DismissImportResultAsync();
        Assert.False(context.Sut.IsImportResultVisible);
        Assert.Null(context.Sut.ImportResult);
    }

    [Fact]
    public async Task ImportAccountFileAsync_FromEmptyAccounts_CancelledPickerKeepsAccountsVisibleWithoutWrites()
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((MobileReadableDocument?)null);
        await sut.InitializeAsync();
        Assert.True(sut.HasNoAccounts);
        Assert.True(sut.MigrationImport.FileCommand.CanExecute(null));

        await sut.ImportAccountFileAsync();

        context.Documents.Verify(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()), Times.Once);
        context.AccountManager.Verify(value => value.BackupOtpEntriesStorageFileAsync(), Times.Never);
        context.AccountManager.Verify(value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
        Assert.True(sut.IsAccountListVisible);
        Assert.False(sut.IsSettingsVisible);
        Assert.True(sut.HasNoAccounts);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task ImportAccountFileAsync_WhenLocked_DoesNotOpenThePicker()
    {
        var context = CreateContext(isConfigured: true);
        using var sut = context.Sut;
        await sut.InitializeAsync();

        Assert.False(sut.MigrationImport.FileCommand.CanExecute(null));
        await sut.ImportAccountFileAsync();

        context.Documents.Verify(value => value.OpenAccountImportAsync(It.IsAny<CancellationToken>()), Times.Never);
        context.AccountManager.Verify(value => value.CommitImportAsync(It.IsAny<IReadOnlyCollection<Account>>()), Times.Never);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ImportAccountFileAsync_MixedDesktopAndroidScenario_ResolvesOrReturnsToLiveList(bool fromSettings, bool cancel)
    {
        var currentAccounts = await LoadScenarioFixtureAsync("mixed-account-current-v3.json");
        var olderAccounts = await LoadScenarioFixtureAsync("mixed-account-older.json");
        var olderPath = GetScenarioFixturePath("mixed-account-older.json");
        var olderBytes = await File.ReadAllBytesAsync(
            olderPath, global::Xunit.TestContext.Current.CancellationToken);
        var workingAccounts = currentAccounts.ToList();
        var context = CreateContext(isConfigured: true, accounts: workingAccounts);
        using var sut = context.Sut;
        context.Documents.Setup(value => value.OpenAccountImportAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MobileReadableDocument(
                new MemoryStream(olderBytes, writable: false),
                "mixed-account-older.json"));
        var parser = new ExportService(NullLogger<ExportService>.Instance);
        context.ExportService.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(),
                "mixed-account-older.json",
                null,
                It.IsAny<CancellationToken>()))
            .Returns((Stream stream, string name, string? password, CancellationToken token) =>
                parser.ImportFromStreamAsync(stream, name, password, token));
        context.AccountManager.Setup(value => value.BackupOtpEntriesStorageFileAsync())
            .ReturnsAsync(Result.Ok());
        context.AccountManager.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(),
                It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<AccountVaultSnapshot, IReadOnlyCollection<Account>>((_, batch) =>
            {
                workingAccounts.Clear();
                workingAccounts.AddRange(batch);
            })
            .ReturnsAsync(Result.Ok());
        var sharedImport = new AccountImportService(context.AccountManager.Object);
        context.AccountImport.Setup(value => value.ImportWithConflictResolutionAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns((
                IReadOnlyList<Account> imported,
                Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve,
                CancellationToken token) =>
                sharedImport.ImportWithConflictResolutionAsync(imported, resolve, token));
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(context.Sut.MigrationImport);
        await OpenAccountListWithRotatingCodesAsync(context);
        if (fromSettings) await context.Sut.ShowSettingsAsync();

        var importTask = context.Sut.ImportAccountFileAsync();
        await WaitUntilAsync(() => context.Sut.IsExternalImportReviewVisible);
        var review = Assert.IsType<TOTP.Avalonia.Shared.Import.ImportReviewViewModel>(context.Sut.ExternalImportReview);
        Assert.False(context.Sut.IsBackupConflictResolutionVisible);
        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.Equal(1, review.ReadyCount);
        Assert.Equal(1, review.DuplicateCount);
        var conflict = Assert.Single(review.Rows, row => row.IsConflict);
        Assert.Contains("Scenario Collision", conflict.Identity);
        if (cancel)
        {
            context.AccountTotp.Invocations.Clear();
            review.CancelCommand.Execute(null);
            await importTask;

            Assert.True(context.Sut.IsAccountListVisible);
            Assert.Equal(currentAccounts, workingAccounts);
            context.AccountTotp.Verify(value => value.GenerateManyAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == currentAccounts.Count)), Times.Once);
            await AssertDisplayedCodesKeepRefreshingAsync(sut);
            return;
        }
        conflict.IsReplace = true;
        Assert.Equal(2, review.ImportCount);
        review.ImportCommand.Execute(null);
        await importTask;

        var currentCollisionId = currentAccounts.Single(
            account => account.Issuer == "Scenario Collision").ID;
        var olderCollision = olderAccounts.Single(
            account => account.Issuer == "Scenario Collision");
        var olderNewId = olderAccounts.Single(
            account => account.Issuer == "Scenario Older New").ID;
        Assert.Equal(4, workingAccounts.Count);
        Assert.Contains(workingAccounts, account =>
            account.ID == currentCollisionId && account.Secret == olderCollision.Secret);
        Assert.DoesNotContain(workingAccounts, account => account.ID == olderCollision.ID);
        Assert.Contains(workingAccounts, account => account.ID == olderNewId);
        Assert.Equal(["1", "1", "0", "1", "0", "0"], context.Sut.ImportResult!.Metrics.Select(metric => metric.Count));
        Assert.True(context.Sut.IsImportResultVisible);
        Assert.Empty(context.Sut.NotificationText);
        await sut.DismissImportResultAsync();
        if (fromSettings) await sut.ShowAccountsAsync();
        await AssertDisplayedCodesKeepRefreshingAsync(sut);
    }

    [Fact]
    public async Task ImportAccountFileAsync_WhenParsingTakesLong_ShowsLocalizedProgressAfterDelay()
    {
        var context = CreateContext(isConfigured: true, cultureName: "de");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenAccountImportAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "large-import.json"));
        var parsing = new TaskCompletionSource<Result<List<Account>>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        context.ExportService.Setup(value => value.ImportFromStreamAsync(
                It.IsAny<Stream>(),
                "large-import.json",
                null,
                It.IsAny<CancellationToken>()))
            .Returns(parsing.Task);
        TestUtilities.ImportReviewTestActions.BridgeDetectedRead(context.ExportService.Object);
        TestUtilities.ImportReviewTestActions.ReviewFirstSelectedFile(context.Sut.MigrationImport);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var importTask = context.Sut.ImportAccountFileAsync();
        await Task.Delay(
            TimeSpan.FromMilliseconds(1650),
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.True(context.Sut.IsImportProgressVisible);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.ImportingAccounts),
            context.Sut.ImportProgressText);

        parsing.SetResult(Result.Fail("synthetic parse failure"));
        await importTask;

        Assert.False(context.Sut.IsImportProgressVisible);
        Assert.Empty(context.Sut.ImportProgressText);
    }

    [Theory]
    [InlineData("de", "icons.OTPHICONS", true, true)]
    [InlineData("fr", "icons.otphicons", false, false)]
    [InlineData("es", "icons.zip", true, false)]
    public async Task BrandIconAttachment_RequiresUnlockExtensionAndLocalizedConfirmation(
        string cultureName, string fileName, bool confirm, bool shouldImport)
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status).Returns(new BrandIconPackStatus(false, null, 0));
        brandIcons.Setup(value => value.ImportAsync(It.IsAny<Stream>(), fileName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new BrandIconPackImportResult("1", 1, BrandIconPackFormat.OtpHarbor)));
        var context = CreateContext(isConfigured: true, cultureName: cultureName, brandIconPackService: brandIcons.Object);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        using var stream = new MemoryStream([1]);
        var openCount = 0;
        Task<MobileReadableDocument?> Open(CancellationToken token)
        {
            openCount++;
            return Task.FromResult<MobileReadableDocument?>(new MobileReadableDocument(stream, fileName));
        }

        await context.Sut.InitializeAsync();
        await context.Sut.ReviewBrandIconAttachmentAsync(Open);
        Assert.Equal(0, openCount);
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        var importing = context.Sut.ReviewBrandIconAttachmentAsync(Open);
        Assert.Equal(1, openCount);
        brandIcons.Verify(value => value.ImportAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        if (context.Sut.IsImportConfirmationVisible)
        {
            Assert.Equal(context.Strings.Get(MobileStringKeys.ImportSimpleIconsPack), context.Sut.ImportConfirmationTitle);
            Assert.Equal(context.Strings.Get(MobileStringKeys.ConfirmAttachedIconPack) + "\n\n"
                + context.Strings.Get(MobileStringKeys.FaqImportIconPacksDisclaimer), context.Sut.ImportConfirmationText);
            await context.Sut.ResolveImportConfirmationAsync(confirm);
        }
        else
        {
            Assert.Equal(context.Strings.Get(MobileStringKeys.BrandIconPackImportFailed), context.Sut.NotificationText);
        }
        await importing;

        brandIcons.Verify(value => value.ImportAsync(It.IsAny<Stream>(), fileName, It.IsAny<CancellationToken>()),
            shouldImport ? Times.Once() : Times.Never());
        Assert.False(context.Sut.IsImportConfirmationVisible);
        Assert.False(context.Sut.IsBusy);
        Assert.False(stream.CanRead);
    }

    [Fact]
    public async Task ImportBrandIconsAsync_WhenImportTakesLong_ShowsIconPackProgressImmediately()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status)
            .Returns(new BrandIconPackStatus(false, null, 0));
        var context = CreateContext(
            isConfigured: true,
            cultureName: "en",
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenBrandIconPackAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "simple-icons.zip"));
        var importing = new TaskCompletionSource<Result<BrandIconPackImportResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        brandIcons.Setup(value => value.ImportAsync(
                It.IsAny<Stream>(),
                "simple-icons.zip",
                It.IsAny<CancellationToken>()))
            .Returns(importing.Task);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var importTask = context.Sut.ImportBrandIconsAsync();

        Assert.True(context.Sut.IsImportProgressVisible);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.ImportingBrandIcons),
            context.Sut.ImportProgressText);
        Assert.Contains(
            "might take some time",
            context.Sut.ImportProgressText,
            StringComparison.OrdinalIgnoreCase);

        importing.SetResult(Result.Fail("synthetic icon import failure"));
        await importTask;

        Assert.False(context.Sut.IsImportProgressVisible);
        Assert.Empty(context.Sut.ImportProgressText);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("exception")]
    [InlineData("cancel")]
    public async Task ImportBrandIconsAsync_ViewRecreationPreservesSessionSettingsAndProgress(string outcome)
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status).Returns(new BrandIconPackStatus(false, null, 0));
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user@example.test");
        var context = CreateContext(isConfigured: true, [account], brandIconPackService: brandIcons.Object);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        var picker = new TaskCompletionSource<MobileReadableDocument?>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Documents.Setup(value => value.OpenBrandIconPackAsync(It.IsAny<CancellationToken>()))
            .Returns(picker.Task);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var importing = new TaskCompletionSource<Result<BrandIconPackImportResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        brandIcons.Setup(value => value.ImportAsync(It.IsAny<Stream>(), "synthetic.otphicons", It.IsAny<CancellationToken>()))
            .Callback(() => started.SetResult()).Returns(importing.Task);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        var projectedAccount = Assert.Single(context.Sut.Accounts);

        var importTask = context.Sut.ImportBrandIconsAsync();
        context.Sut.OnEnteredBackground(lockImmediately: false);
        context.Time.Advance(TimeSpan.FromSeconds(1));
        context.Sut.OnReturnedToForeground();
        await context.Sut.InitializeAsync(); // The recreated Android view reuses this shell.
        Assert.True(context.Sut.IsInitialized);
        Assert.True(context.Sut.IsSettingsVisible);
        Assert.False(context.Sut.IsStartingVisible);

        picker.SetResult(outcome == "cancel" ? null
            : new MobileReadableDocument(new MemoryStream([1, 2, 3]), "synthetic.otphicons"));
        if (outcome != "cancel")
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            context.Time.Advance(TimeSpan.FromMinutes(2)); // Long foreground imports must not relock.
            await context.Sut.InitializeAsync();
            Assert.True(context.Sut.IsImportProgressVisible);
            Assert.Equal(context.Strings.Get(MobileStringKeys.ImportingBrandIcons), context.Sut.ImportProgressText);
            Assert.True(context.Sut.IsSettingsVisible);
            Assert.True(context.State.IsUnlocked);
            if (outcome == "exception") importing.SetException(new IOException("synthetic import failure"));
            else importing.SetResult(outcome == "success"
                ? Result.Ok(new BrandIconPackImportResult("3", 1, BrandIconPackFormat.OtpHarbor))
                : Result.Fail("synthetic import failure"));
        }
        await importTask;
        await context.Sut.InitializeAsync();

        Assert.True(context.State.IsUnlocked);
        Assert.True(context.Sut.IsSettingsVisible);
        Assert.True(context.Sut.IsInitialAccountLoadComplete);
        Assert.Same(projectedAccount, Assert.Single(context.Sut.Accounts));
        Assert.False(context.Sut.IsStartingVisible);
        Assert.False(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.IsBusy);
        Assert.False(context.Sut.IsImportProgressVisible);
        Assert.False(context.Sut.InitializeCommand.CanExecute(null));
        context.Authorization.Verify(value => value.InitializeAsync(), Times.Once);
        context.Authorization.Verify(value => value.Lock(), Times.Never);
        context.Authorization.Verify(value => value.Logout(), Times.Never);
        context.Settings.Verify(value => value.LoadAsync(), Times.Once);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task InitializeAsync_AfterStartupFailure_CanRetrySuccessfully()
    {
        var context = CreateContext(isConfigured: true);
        context.Settings.SetupSequence(value => value.LoadAsync())
            .ReturnsAsync(Result.Fail<IAppSettings>("synthetic settings failure"))
            .ReturnsAsync(Result.Ok<IAppSettings>(context.SettingsValue));
        await context.Sut.InitializeAsync();
        Assert.False(context.Sut.IsInitialized);
        Assert.True(context.Sut.CanRetry);
        Assert.True(context.Sut.InitializeCommand.CanExecute(null));

        await context.Sut.InitializeAsync();

        Assert.True(context.Sut.IsInitialized);
        Assert.True(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.CanRetry);
        context.Settings.Verify(value => value.LoadAsync(), Times.Exactly(2));
        context.Sut.Dispose();
    }

    [Fact]
    public async Task ResetBrandIconsAsync_WhenRemovalTakesLong_ShowsProgressImmediately()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status)
            .Returns(new BrandIconPackStatus(true, "1", 100));
        var context = CreateContext(
            isConfigured: true,
            cultureName: "en",
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        var removing = new TaskCompletionSource<Result>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        brandIcons.Setup(value => value.ResetAsync(It.IsAny<CancellationToken>()))
            .Returns(removing.Task);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        var resetTask = context.Sut.ResetBrandIconsAsync();

        Assert.True(context.Sut.IsImportProgressVisible);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.RemovingBrandIcons),
            context.Sut.ImportProgressText);

        removing.SetResult(Result.Ok());
        await resetTask;

        Assert.False(context.Sut.IsImportProgressVisible);
        Assert.Empty(context.Sut.ImportProgressText);
    }

    [Fact]
    public async Task BrandIconPackStatusText_IncludesInstalledProviderAndVersion()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.Status).Returns(new BrandIconPackStatus(
            true,
            "264",
            3460,
            BrandIconPackFormat.Aegis,
            "Aegis Simple Icons"));
        var context = CreateContext(
            isConfigured: true,
            cultureName: "en",
            brandIconPackService: brandIcons.Object);

        await context.Sut.InitializeAsync();

        Assert.Equal(
            "3460 local icons installed (Aegis Simple Icons v264).",
            context.Sut.BrandIconPackStatusText);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task BrandIconPackStatusText_DescribesCombinedProviders()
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
        brandIcons.SetupGet(value => value.Status).Returns(new BrandIconPackStatus(
            true, null, 3_250, InstalledPacks: installations));
        var context = CreateContext(
            isConfigured: true,
            cultureName: "en",
            brandIconPackService: brandIcons.Object);

        await context.Sut.InitializeAsync();

        Assert.Equal(
            "3250 local icons available from 2 installed packs (Aegis Icons, Simple Icons).",
            context.Sut.BrandIconPackStatusText);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task SelectThemeAsync_PersistsAndUpdatesVisibleSelection()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();

        await context.Sut.SelectThemeAsync(AppThemePreference.Light);

        Assert.True(context.Sut.IsLightThemeSelected);
        Assert.False(context.Sut.IsDarkThemeSelected);
        context.Appearance.Verify(value => value.SetThemePreferenceAsync(
            AppThemePreference.Light,
            CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ImportBackupAsync_WithChangedAccount_OffersPerAccountRadioResolution()
    {
        var importedAccount = new Account(Guid.NewGuid(), "Microsoft", ValidSecret, "backup-name");
        var context = CreateContext(isConfigured: true, cultureName: "en");
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenEncryptedBackupAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "backup.totp"));
        context.ExportService.Setup(value => value.ImportFromEncryptedStreamAsync(
                "backup-password",
                It.IsAny<Stream>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new List<Account> { importedAccount }));
        context.AccountImport.Setup(value => value.RestoreBackupWithConflictResolutionAsync(
                It.IsAny<IReadOnlyList<Account>>(),
                It.IsAny<Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                IReadOnlyList<Account> _,
                Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolve,
                CancellationToken cancellationToken) =>
            {
                var resolution = await resolve(
                    new AccountImportPreview(4, 3, ImportConflictStrategy.SkipExisting)
                    {
                        NewCount = 1,
                        UnchangedCount = 2,
                        ChangedConflicts =
                        [
                            new AccountImportConflict(
                                1,
                                "Microsoft",
                                "current-name",
                                "Microsoft",
                                "backup-name",
                                IssuerChanged: false,
                                AccountNameChanged: true,
                                SecretChanged: false,
                                PeriodChanged: false)
                        ]
                    },
                    cancellationToken);
                Assert.NotNull(resolution);
                var decision = Assert.Single(resolution.Conflicts);
                Assert.Equal(AccountImportConflictAction.Replace, decision.Action);
                return Result.Ok(new AccountImportOutcome(
                    AccountImportStatus.Completed,
                    Added: 1,
                    Replaced: 1,
                    Skipped: 2));
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ImportPassword = "backup-password";

        var importTask = context.Sut.ImportBackupAsync();
        await WaitUntilAsync(() => context.Sut.IsBackupConflictResolutionVisible);

        var conflict = Assert.Single(context.Sut.BackupImportConflicts);
        Assert.True(conflict.IsSkipSelected);
        Assert.False(conflict.IsReplaceSelected);
        Assert.True(context.Sut.IsAllBackupConflictsSkipped);
        Assert.False(context.Sut.ConfirmBackupConflictResolutionCommand.CanExecute(null));
        Assert.Contains("1 new, 2 unchanged, 1 need review", context.Sut.BackupConflictResolutionText);
        Assert.Equal("Changed: account name", conflict.ChangedFieldsText);

        await context.Sut.SelectAllBackupConflictsAsync(AccountImportConflictAction.Replace);
        Assert.True(conflict.IsReplaceSelected);
        Assert.True(context.Sut.IsAllBackupConflictsReplaced);
        Assert.True(context.Sut.ConfirmBackupConflictResolutionCommand.CanExecute(null));
        await context.Sut.ConfirmBackupConflictResolutionAsync();
        await importTask;

        Assert.False(context.Sut.IsBackupConflictResolutionVisible);
        Assert.Empty(context.Sut.BackupImportConflicts);
        Assert.Equal(["1", "1", "0", "0", "2", "0"], context.Sut.ImportResult!.Metrics.Select(metric => metric.Count));
        Assert.Empty(context.Sut.NotificationText);
    }

    [Fact]
    public async Task BackNavigation_WithDirtyAccountEditorPromptsBeforeDiscarding()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);

        Assert.False(context.Sut.HasUnsavedAccountChanges);
        context.Sut.EditorIssuer = "Example";
        Assert.True(context.Sut.HasUnsavedAccountChanges);
        Assert.True(context.Sut.CanHandleSystemBack);

        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        Assert.True(context.Sut.IsAccountEditorExitConfirmationVisible);
        Assert.True(context.Sut.IsEditorVisible);

        await context.Sut.CancelAccountNavigationAsync();
        Assert.False(context.Sut.IsAccountEditorExitConfirmationVisible);
        Assert.True(context.Sut.IsEditorVisible);

        await context.Sut.TryHandleBackNavigationAsync();
        await context.Sut.DiscardAccountChangesAsync();

        Assert.False(context.Sut.IsAccountEditorExitConfirmationVisible);
        Assert.False(context.Sut.IsEditorVisible);
        Assert.False(context.Sut.CanHandleSystemBack);
        context.AccountManager.Verify(
            value => value.AddNewAsync(It.IsAny<Account>()),
            Times.Never);
    }

    [Fact]
    public async Task BackNavigation_SaveChoicePersistsDirtyAccountAndClosesEditor()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .ReturnsAsync(Result.Ok());
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorAccountName = "alice@example.test";
        context.Sut.EditorSecret = ValidSecret;

        await context.Sut.TryHandleBackNavigationAsync();
        await context.Sut.SaveAccountAndNavigateBackAsync();

        Assert.False(context.Sut.IsAccountEditorExitConfirmationVisible);
        Assert.False(context.Sut.IsEditorVisible);
        context.AccountManager.Verify(
            value => value.AddNewAsync(It.Is<Account>(account =>
                account.Issuer == "Example"
                && account.AccountName == "alice@example.test")),
            Times.Once);
    }

    [Fact]
    public async Task SaveAccountAsync_WithInvalidSecret_DoesNotPersistAccount()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = "not-valid-*";

        await context.Sut.SaveAccountAsync();

        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.SecretInvalid),
            context.Sut.EditorSecretMessage);
        Assert.Empty(context.Sut.NotificationText);
        Assert.Empty(context.Sut.EditorSecret);
    }

    [Fact]
    public async Task SaveAccountAsync_WithValidInput_PersistsOnlyNormalizedAccount()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        Account? persisted = null;
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => persisted = account)
            .ReturnsAsync(Result.Ok());
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "  Example  ";
        context.Sut.EditorAccountName = " user@example.test ";
        context.Sut.EditorSecret = "GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ";
        context.Sut.EditorPeriodSeconds = 600;

        await context.Sut.SaveAccountAsync();

        Assert.NotNull(persisted);
        Assert.Equal("Example", persisted.Issuer);
        Assert.Equal("user@example.test", persisted.AccountName);
        Assert.Equal(ValidSecret, persisted.Secret);
        Assert.Equal(600, persisted.PeriodSeconds);
        Assert.Empty(context.Sut.EditorSecret);
        Assert.False(context.Sut.IsEditorVisible);
    }

    [Fact]
    public async Task EditAccount_CanImportAccountSpecificCustomSvg()
    {
        var account = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice");
        var custom = new BrandDefinition(
            "custom_0123456789abcdef01234567",
            "personal-mark",
            "#334155",
            "custom_0123456789abcdef01234567.svg",
            "personal-mark.svg");
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ImportCustomIconAsync(
                account.ID,
                It.IsAny<Stream>(),
                "personal-mark.svg",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(custom));
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenCustomIconAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "personal-mark.svg"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        await context.Sut.ImportCustomIconAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.CustomIconImported),
            context.Sut.NotificationText);
        Assert.Equal("personal-mark.svg", context.Sut.SelectedEditorBrandIconFileName);
        Assert.True(context.Sut.HasSelectedEditorCustomIconFileName);
        Assert.Equal(
            "Custom image: personal-mark.svg",
            context.Sut.SelectedEditorCustomIconFileName);
        brandIcons.Verify(value => value.ImportCustomIconAsync(
            account.ID,
            It.IsAny<Stream>(),
            "personal-mark.svg",
            It.IsAny<CancellationToken>()), Times.Once);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AccountBrandIconPicker_SearchSelectionAndBackAreModal()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns(
        [
            new BrandDefinition("digitalocean", "DigitalOcean", "#0080FF", "digitalocean.svg"),
            new BrandDefinition("github", "GitHub", "#181717", "github.svg"),
            new BrandDefinition("git", "Git", "#F05032", "git.svg"),
            new BrandDefinition("gitlab", "GitLab", "#FC6D26", "gitlab.svg"),
            new BrandDefinition("google", "Google", "#4285F4", "google.svg")
        ]);
        var context = CreateContext(
            isConfigured: false,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);

        await context.Sut.OpenAccountBrandIconPickerAsync();

        Assert.True(context.Sut.IsAccountBrandIconPickerVisible);
        Assert.True(context.Sut.CanHandleSystemBack);
        Assert.True(context.Sut.HasSearchableBrandIcons);
        Assert.False(context.Sut.HasNoInstalledBrandIconPack);
        Assert.Equal(360d, context.Sut.AccountBrandIconResultsMaxHeight);
        Assert.Equal(
            context.Sut.EditorBrandIconOptions,
            context.Sut.FilteredEditorBrandIconOptions);

        context.Sut.AccountBrandIconSearchText = "git";

        Assert.Equal(
            ["Git", "GitHub", "GitLab", "DigitalOcean"],
            context.Sut.FilteredEditorBrandIconOptions.Select(option => option.DisplayName));
        Assert.False(context.Sut.HasNoBrandIconSearchResults);

        context.Sut.AccountBrandIconSearchText = "not-installed";
        Assert.Empty(context.Sut.FilteredEditorBrandIconOptions);
        Assert.True(context.Sut.HasNoBrandIconSearchResults);

        Assert.True(await context.Sut.TryHandleBackNavigationAsync());
        Assert.False(context.Sut.IsAccountBrandIconPickerVisible);
        Assert.Empty(context.Sut.AccountBrandIconSearchText);
        Assert.True(context.Sut.IsEditorVisible);

        await context.Sut.OpenAccountBrandIconPickerAsync();
        var selected = context.Sut.EditorBrandIconOptions
            .Single(option => option.Id == "google");
        await context.Sut.SelectAccountBrandIconAsync(selected);

        Assert.Same(selected, context.Sut.SelectedEditorBrandIconOption);
        Assert.False(context.Sut.IsAccountBrandIconPickerVisible);
        Assert.Empty(context.Sut.AccountBrandIconSearchText);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AccountBrandIconPicker_WithoutInstalledPackUsesDirectCustomSvgAction()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns([]);
        var context = CreateContext(
            isConfigured: false,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);

        await context.Sut.OpenAccountBrandIconPickerAsync();

        Assert.False(context.Sut.IsAccountBrandIconPickerVisible);
        Assert.False(context.Sut.HasSearchableBrandIcons);
        Assert.True(context.Sut.HasNoInstalledBrandIconPack);
        Assert.False(context.Sut.HasBrandIconChoices);
        Assert.Equal(66d, context.Sut.AccountBrandIconResultsMaxHeight);
        Assert.Equal(
            ["Choose custom SVG or PNG…"],
            context.Sut.FilteredEditorBrandIconOptions.Select(option => option.DisplayName));
        Assert.Contains("Settings", context.Sut.NoBrandIconPackInstructionsText);
        Assert.Contains("Icon packs", context.Sut.NoBrandIconPackInstructionsText);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AccountBrandIconPicker_DeviceLockAndCancelledBiometricCannotBleedIntoUnlockScreen()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "alice");
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns(
        [
            new BrandDefinition("example", "Example", "#334155", "example.svg")
        ]);
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            biometricAvailable: true,
            preferredUnlockMethod: PreferredUnlockMethod.PlatformQuickUnlock,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.TryUnlockWithHelloAsync())
            .ReturnsAsync(AuthorizationResult.Cancelled);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();
        await context.Sut.OpenAccountBrandIconPickerAsync();
        context.Sut.AccountBrandIconSearchText = "example";

        context.Sut.OnEnteredBackground(lockImmediately: true);
        context.Sut.OnReturnedToForeground();
        await WaitUntilAsync(() =>
            context.Authorization.Invocations.Any(invocation =>
                invocation.Method.Name == nameof(IAuthorizationService.TryUnlockWithHelloAsync))
            && !context.Sut.IsBusy);

        Assert.True(context.Sut.IsUnlockVisible);
        Assert.False(context.Sut.IsAccountBrandIconPickerVisible);
        Assert.Empty(context.Sut.AccountBrandIconSearchText);
        Assert.Empty(context.Sut.NotificationText);
        context.Authorization.Verify(value => value.TryUnlockWithHelloAsync(), Times.Once);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AddAccount_DirectCustomSvgActionDefersImportUntilAccountExists()
    {
        Account? created = null;
        var custom = new BrandDefinition(
            "custom_0123456789abcdef01234567",
            "personal-mark",
            "#334155",
            "custom_0123456789abcdef01234567.svg",
            "personal-mark.svg");
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns([]);
        brandIcons.Setup(value => value.ImportCustomIconAsync(
                It.IsAny<Guid>(),
                It.IsAny<Stream>(),
                "personal-mark.svg",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(custom));
        var context = CreateContext(
            isConfigured: false,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => created = account)
            .ReturnsAsync(Result.Ok());
        context.Documents.Setup(value => value.OpenCustomIconAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "personal-mark.svg"));
        await ConfigureAndBeginAddAsync(context);

        var pickerOption = Assert.Single(context.Sut.EditorBrandIconOptions);
        Assert.True(pickerOption.IsCustomPickerAction);
        Assert.Equal("Choose custom SVG or PNG…", pickerOption.DisplayName);
        await context.Sut.ImportCustomIconAsync();
        Assert.True(context.Sut.SelectedEditorBrandIconOption?.IsPendingCustomIcon);
        brandIcons.Verify(value => value.ImportCustomIconAsync(
            It.IsAny<Guid>(),
            It.IsAny<Stream>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);

        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = ValidSecret;
        await context.Sut.SaveAccountAsync();

        Assert.NotNull(created);
        brandIcons.Verify(value => value.ImportCustomIconAsync(
            created.ID,
            It.IsAny<Stream>(),
            "personal-mark.svg",
            It.IsAny<CancellationToken>()), Times.Once);
        brandIcons.Verify(value => value.SetAccountBrandIdAsync(
            created.ID,
            It.IsAny<string?>(),
            It.IsAny<CancellationToken>()), Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AddAccount_CancelingCustomSvgPickerRestoresPreviousIconSelection()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns(
        [
            new BrandDefinition("github", "GitHub", "#181717", "github.svg")
        ]);
        var context = CreateContext(
            isConfigured: false,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenCustomIconAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((MobileReadableDocument?)null);
        await ConfigureAndBeginAddAsync(context);
        var previous = context.Sut.EditorBrandIconOptions
            .Single(option => option.Id == "github");
        context.Sut.SelectedEditorBrandIconOption = previous;

        context.Sut.SelectedEditorBrandIconOption = context.Sut.EditorBrandIconOptions[1];
        await WaitUntilAsync(() =>
            context.Documents.Invocations.Count == 1 && !context.Sut.IsBusy);

        Assert.Same(previous, context.Sut.SelectedEditorBrandIconOption);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task EditAccount_CancelAfterCustomIconPickerRestoresCurrentAndNextCodes()
    {
        var source = new Account(Guid.NewGuid(), "Example", ValidSecret,
            periodSeconds: 60, algorithm: "SHA512", digits: 8);
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns(Array.Empty<BrandDefinition>());
        var context = CreateContext(isConfigured: true, accounts: [source], brandIconPackService: brandIcons.Object);
        context.SettingsValue.ShowNextToken = true;
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult>
                {
                    [source.ID] = new("00123456", 5, 60, "00789012")
                }, new HashSet<Guid>())));
        context.Documents.Setup(value => value.OpenCustomIconAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                context.Sut.OnEnteredBackground(lockImmediately: false);
                context.Sut.OnReturnedToForeground();
                return (MobileReadableDocument?)null;
            });
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var row = Assert.Single(context.Sut.Accounts);
        await WaitUntilAsync(() => row.HasVisibleNextCode);
        await context.Sut.BeginEditForAccountAsync(row);
        context.AccountTotp.Invocations.Clear();

        await context.Sut.ImportCustomIconAsync();

        Assert.True(context.Sut.IsEditorVisible);
        Assert.Empty(row.Code);
        Assert.False(row.HasVisibleNextCode);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()), Times.Never);

        await context.Sut.CancelEditAsync();
        await WaitUntilAsync(() => row.Code == "00123456" && row.HasVisibleNextCode);

        Assert.True(context.Sut.IsAccountListVisible);
        Assert.Equal("0012 3456", row.DisplayCode);
        Assert.Equal("0078 9012", row.DisplayNextCode);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()), Times.Once);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task EditAccount_LoadsAllAdvancedSettingsFromCurrentStoredAccount()
    {
        var accountId = Guid.NewGuid();
        var initial = new Account(accountId, "Example", ValidSecret, "alice");
        var accounts = new List<Account> { initial };
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns(
        [
            new BrandDefinition("github", "GitHub", "#181717", "github.svg")
        ]);
        brandIcons.Setup(value => value.GetAccountBrandId(accountId)).Returns("github");
        var context = CreateContext(
            isConfigured: true,
            accounts,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        accounts[0] = new Account(
            accountId,
            "Example",
            ValidSecret,
            "alice",
            periodSeconds: 60,
            isFavorite: true);

        await context.Sut.BeginEditAsync();

        Assert.True(context.Sut.EditorIsFavorite);
        Assert.Equal(60, context.Sut.EditorPeriodSeconds);
        Assert.Equal("github", context.Sut.SelectedEditorBrandIconOption?.Id);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task AddAccount_OversizedCustomSvgIsRejectedBeforeAccountSave()
    {
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns([]);
        var context = CreateContext(
            isConfigured: false,
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenCustomIconAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream(new byte[(1024 * 1024) + 1]),
                "oversized.svg"));
        await ConfigureAndBeginAddAsync(context);

        await context.Sut.ImportCustomIconAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.CustomIconImportTooLarge),
            context.Sut.NotificationText);
        Assert.NotEqual(true, context.Sut.SelectedEditorBrandIconOption?.IsPendingCustomIcon);
        brandIcons.Verify(value => value.ImportCustomIconAsync(
            It.IsAny<Guid>(),
            It.IsAny<Stream>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task EditAccount_BrandIconPickerLoadsAndPersistsExplicitSelection()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "alice");
        var original = new BrandDefinition("example", "Example", "#334155", "example.svg");
        var selected = new BrandDefinition("github", "GitHub", "#181717", "github.svg");
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.AvailableBrands).Returns([original, selected]);
        brandIcons.Setup(value => value.GetAccountBrandId(account.ID)).Returns(original.Id);
        brandIcons.Setup(value => value.SetAccountBrandIdAsync(
                account.ID,
                selected.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager.Setup(value => value.UpdateAsync(account, It.IsAny<Account>()))
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        Assert.Equal(original.Id, context.Sut.SelectedEditorBrandIconOption?.Id);
        context.Sut.SelectedEditorBrandIconOption = context.Sut.EditorBrandIconOptions
            .Single(option => option.Id == selected.Id);

        await context.Sut.SaveAccountAsync();

        brandIcons.Verify(value => value.SetAccountBrandIdAsync(
            account.ID,
            selected.Id,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EditAccount_WhenCustomSvgHasNoVectorPath_ExplainsValidationFailure()
    {
        var account = new Account(Guid.NewGuid(), "GitHub", ValidSecret, "alice");
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.Setup(value => value.ImportCustomIconAsync(
                account.ID,
                It.IsAny<Stream>(),
                "empty-shape.svg",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail<BrandDefinition>(
                new CustomIconImportError(CustomIconImportFailureReason.MissingVectorPath)));
        var context = CreateContext(
            isConfigured: true,
            accounts: [account],
            brandIconPackService: brandIcons.Object);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Documents.Setup(value => value.OpenCustomIconAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MobileReadableDocument(
                new MemoryStream([1, 2, 3]),
                "empty-shape.svg"));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        await context.Sut.ImportCustomIconAsync();

        Assert.Equal(
            context.Strings.Get(MobileStringKeys.CustomIconImportMissingPath),
            context.Sut.NotificationText);
        context.Sut.Dispose();
    }

    [Fact]
    public async Task SaveAccountAsync_PersistsFavoriteSelection()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        Account? persisted = null;
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => persisted = account)
            .ReturnsAsync(Result.Ok());
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = ValidSecret;
        context.Sut.EditorIsFavorite = true;

        await context.Sut.SaveAccountAsync();

        Assert.NotNull(persisted);
        Assert.True(persisted.IsFavorite);
        Assert.False(context.Sut.EditorIsFavorite);
    }

    [Fact]
    public async Task SaveAccountAsync_LeavesFavoritesFilterToRevealNewNonFavorite()
    {
        var stored = new List<Account>
        {
            new(
                Guid.NewGuid(),
                "Favorite",
                ValidSecret,
                "alice",
                isFavorite: true)
        };
        var context = CreateContext(isConfigured: true, stored);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(stored.Add)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.ToggleFavoritesFilterAsync();
        Assert.True(context.Sut.IsFavoritesFilterSelected);
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "New account";
        context.Sut.EditorSecret = ValidSecret;

        await context.Sut.SaveAccountAsync();

        Assert.False(context.Sut.IsFavoritesFilterSelected);
        Assert.Equal("New account", context.Sut.SelectedAccount?.Issuer);
        Assert.Equal(2, context.Sut.Accounts.Count);
    }

    [Fact]
    public async Task BeginEditAndSave_CanRemoveFavorite()
    {
        var original = new Account(
            Guid.NewGuid(),
            "Example",
            ValidSecret,
            "user",
            isFavorite: true);
        var context = CreateContext(isConfigured: true, [original]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        Account? updated = null;
        context.AccountManager
            .Setup(value => value.UpdateAsync(original, It.IsAny<Account>()))
            .Callback<Account, Account>((_, account) => updated = account)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);

        await context.Sut.BeginEditAsync();
        Assert.True(context.Sut.EditorIsFavorite);
        context.Sut.EditorIsFavorite = false;
        await context.Sut.SaveAccountAsync();

        Assert.NotNull(updated);
        Assert.False(updated.IsFavorite);
    }

    [Fact]
    public async Task AuthorizeEditorSecretAsync_QuickUnlockGrantsAccessOncePerOpenEditor()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(
            isConfigured: true,
            [account],
            biometricAvailable: true,
            preferredUnlockMethod: PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.AuthorizeSensitiveOperationAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        Assert.True(context.Sut.RequiresEditorSecretAuthorization);
        Assert.False(context.Sut.IsEditorSecretRevealAuthorized);
        Assert.False(context.Sut.IsEditorSecretRevealed);

        await context.Sut.AuthorizeEditorSecretAsync();
        await context.Sut.AuthorizeEditorSecretAsync();

        Assert.True(context.Sut.IsEditorSecretRevealAuthorized);
        Assert.True(context.Sut.IsEditorSecretRevealed);
        Assert.False(context.Sut.RequiresEditorSecretAuthorization);
        Assert.Equal(ValidSecret, context.Sut.EditorSecret);
        context.Authorization.Verify(
            value => value.AuthorizeSensitiveOperationAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()),
            Times.Once);

        await context.Sut.CancelEditAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        Assert.True(context.Sut.RequiresEditorSecretAuthorization);
        Assert.False(context.Sut.IsEditorSecretRevealAuthorized);
        Assert.False(context.Sut.IsEditorSecretRevealed);
    }

    [Fact]
    public async Task AuthorizeEditorSecretAsync_CancelledQuickUnlockKeepsSecretProtected()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(
            isConfigured: true,
            [account],
            biometricAvailable: true,
            preferredUnlockMethod: PreferredUnlockMethod.PlatformQuickUnlock);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.Authorization
            .Setup(value => value.AuthorizeSensitiveOperationAsync(PreferredUnlockMethod.PlatformQuickUnlock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.Cancelled);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        await context.Sut.AuthorizeEditorSecretAsync();

        Assert.True(context.Sut.RequiresEditorSecretAuthorization);
        Assert.False(context.Sut.IsEditorSecretRevealAuthorized);
        Assert.False(context.Sut.IsEditorSecretRevealed);
        Assert.Equal(ValidSecret, context.Sut.EditorSecret);
        Assert.Empty(context.Sut.EditorSecretMessage);
    }

    [Fact]
    public async Task ConfirmEditorSecretAuthorizationAsync_PasswordAllowsSecretReplacement()
    {
        const string replacementSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var stored = new List<Account> { account };
        var context = CreateContext(isConfigured: true, stored);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.UpdateAsync(account, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[0] = updated)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();

        context.Sut.EditorSecret = replacementSecret;
        await context.Sut.AuthorizeEditorSecretAsync();
        Assert.True(context.Sut.IsEditorSecretPasswordPromptVisible);
        context.Sut.EditorSecretAuthorizationPassword = "synthetic password";
        await context.Sut.ConfirmEditorSecretAuthorizationAsync();
        Assert.True(context.Sut.IsEditorSecretRevealed);
        await context.Sut.SaveAccountAsync();

        Assert.False(context.Sut.IsEditorSecretPasswordPromptVisible);
        Assert.Equal(replacementSecret, stored[0].Secret);
        context.Authorization.Verify(
            value => value.TryUnlockWithPasswordAsync("synthetic password"),
            Times.Exactly(2));
    }

    [Fact]
    public async Task SaveAccountAsync_ChangedSecretWithoutEditorAuthorizationDoesNotPersist()
    {
        const string replacementSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();
        context.Sut.EditorSecret = replacementSecret;

        await context.Sut.SaveAccountAsync();

        context.AccountManager.Verify(value => value.UpdateAsync(
            It.IsAny<Account>(), It.IsAny<Account>()), Times.Never);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.AccountSecretAuthorizationRequired),
            context.Sut.EditorSecretMessage);
        Assert.True(context.Sut.IsEditorVisible);
    }

    [Fact]
    public async Task BeginAddAsync_DoesNotRequireSecretEditorAuthorization()
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();

        await context.Sut.BeginAddAsync();

        Assert.True(context.Sut.IsEditorSecretRevealAuthorized);
        Assert.False(context.Sut.RequiresEditorSecretAuthorization);
    }

    [Fact]
    public async Task SaveAccountAsync_ChangingIssuerUpdatesOnlyEditedItemMetadata()
    {
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var before = new Account(Guid.NewGuid(), "Alpha", ValidSecret, "before");
        var edited = new Account(
            Guid.NewGuid(),
            "Beta",
            ValidSecret,
            "edited",
            group: group);
        var after = new Account(Guid.NewGuid(), "Gamma", ValidSecret, "after");
        var stored = new List<Account> { before, edited, after };
        var context = CreateContext(isConfigured: true, stored);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.UpdateAsync(edited, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[1] = updated)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await WaitUntilAsync(() => context.Sut.Accounts.All(account => account.Code.Length > 0));
        var beforeItem = context.Sut.Accounts.Single(account => account.Id == before.ID);
        var editedItem = context.Sut.Accounts.Single(account => account.Id == edited.ID);
        var afterItem = context.Sut.Accounts.Single(account => account.Id == after.ID);
        var beforeCode = beforeItem.Code;
        var afterCode = afterItem.Code;
        var collectionChanges = 0;
        var beforeChanges = new List<string?>();
        var afterChanges = new List<string?>();
        context.Sut.Accounts.CollectionChanged += (_, _) => collectionChanges++;
        beforeItem.PropertyChanged += (_, args) => beforeChanges.Add(args.PropertyName);
        afterItem.PropertyChanged += (_, args) => afterChanges.Add(args.PropertyName);
        context.Sut.SelectedAccount = editedItem;
        context.AccountTotp.Invocations.Clear();

        await context.Sut.BeginEditAsync();
        context.Sut.EditorIssuer = "Beta Updated";
        await context.Sut.SaveAccountAsync();

        Assert.Same(beforeItem, context.Sut.Accounts.Single(account => account.Id == before.ID));
        Assert.Same(editedItem, context.Sut.Accounts.Single(account => account.Id == edited.ID));
        Assert.Same(afterItem, context.Sut.Accounts.Single(account => account.Id == after.ID));
        Assert.Equal("Beta Updated", editedItem.Issuer);
        Assert.Equal(group, stored[1].Group);
        Assert.Equal(0, collectionChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.Code), beforeChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.RemainingSeconds), beforeChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.Code), afterChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.RemainingSeconds), afterChanges);
        Assert.Equal(beforeCode, beforeItem.Code);
        Assert.Equal(afterCode, afterItem.Code);
        Assert.True(beforeItem.RemainingSeconds > 0);
        Assert.True(afterItem.RemainingSeconds > 0);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.IsAny<IReadOnlyCollection<Guid>>()), Times.Never);
    }

    [Fact]
    public async Task SaveAccountAsync_ChangingIssuerPreservesEqualIssuerNeighborOrder()
    {
        var edited = new Account(Guid.NewGuid(), "112rvhh", ValidSecret, "edited");
        var stored = new List<Account> { edited };
        stored.AddRange(Enumerable.Range(0, 600).Select(index => new Account(
            Guid.NewGuid(),
            "1Password",
            ValidSecret,
            $"loadtest-{index:0000}")));
        var context = CreateContext(isConfigured: true, stored);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.UpdateAsync(edited, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[0] = updated)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var orderBeforeSave = context.Sut.Accounts.Select(account => account.Id).ToArray();
        var collectionChanges = 0;
        context.Sut.Accounts.CollectionChanged += (_, _) => collectionChanges++;
        context.Sut.SelectedAccount = context.Sut.Accounts.Single(account => account.Id == edited.ID);

        await context.Sut.BeginEditAsync();
        context.Sut.EditorIssuer = "112rvhhgv";
        await context.Sut.SaveAccountAsync();

        Assert.Equal(orderBeforeSave, context.Sut.Accounts.Select(account => account.Id));
        Assert.Equal(0, collectionChanges);
        Assert.Equal(edited.ID, context.Sut.AccountRevealRequest?.AccountId);
    }

    [Fact]
    public async Task SaveAccountAsync_ChangingPeriodRefreshesOnlyEditedAccountWithoutListReset()
    {
        var edited = new Account(Guid.NewGuid(), "Alpha", ValidSecret, "edited");
        var neighbor = new Account(Guid.NewGuid(), "Beta", ValidSecret, "neighbor");
        var stored = new List<Account> { edited, neighbor };
        var context = CreateContext(isConfigured: true, stored);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager
            .Setup(value => value.UpdateAsync(edited, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[0] = updated)
            .ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await WaitUntilAsync(() => context.Sut.Accounts.All(account => account.Code.Length > 0));
        var editedItem = context.Sut.Accounts.Single(account => account.Id == edited.ID);
        var neighborItem = context.Sut.Accounts.Single(account => account.Id == neighbor.ID);
        var collectionResetCount = 0;
        var neighborChanges = new List<string?>();
        context.Sut.Accounts.CollectionChanged += (_, _) => collectionResetCount++;
        neighborItem.PropertyChanged += (_, args) => neighborChanges.Add(args.PropertyName);
        context.Sut.SelectedAccount = editedItem;
        context.AccountTotp.Invocations.Clear();

        await context.Sut.BeginEditAsync();
        context.Sut.EditorPeriodSeconds = 60;
        await context.Sut.SaveAccountAsync();
        await WaitUntilAsync(() => editedItem.PeriodSeconds == 60);

        Assert.Same(editedItem, context.Sut.Accounts.Single(account => account.Id == edited.ID));
        Assert.Same(neighborItem, context.Sut.Accounts.Single(account => account.Id == neighbor.ID));
        Assert.Equal(0, collectionResetCount);
        Assert.DoesNotContain(nameof(MobileAccountItem.Code), neighborChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.DisplayCode), neighborChanges);
        Assert.DoesNotContain(nameof(MobileAccountItem.PeriodSeconds), neighborChanges);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids =>
                ids.Count == 1 && ids.Single() == edited.ID)), Times.Once);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Any(id => id != edited.ID))), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAccountAsync_ResumesStoppedCountdownForAllRows(bool changePeriod)
    {
        var edited = new Account(Guid.NewGuid(), "Alpha", ValidSecret, "edited");
        var neighbor = new Account(Guid.NewGuid(), "Beta", ValidSecret, "neighbor");
        var stored = new List<Account> { edited, neighbor };
        var context = CreateContext(isConfigured: true, stored);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager.Setup(value => value.UpdateAsync(edited, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[0] = updated).ReturnsAsync(Result.Ok());
        var currentCode = "123456";
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((IReadOnlyCollection<Guid> ids) => Task.FromResult(Result.Ok(new AccountTotpGenerationBatch(
                stored.Where(account => ids.Contains(account.ID)).ToDictionary(account => account.ID,
                    account => new TotpGenerationResult(currentCode, 20, account.PeriodSeconds)),
                new HashSet<Guid>()))));
        await sut.InitializeAsync();
        sut.UnlockPassword = "synthetic password";
        await sut.UnlockAsync();
        var editedRow = sut.Accounts.Single(account => account.Id == edited.ID);
        var neighborRow = sut.Accounts.Single(account => account.Id == neighbor.ID);
        await sut.BeginEditForAccountAsync(editedRow);
        sut.EditorAccountName = "updated";
        if (changePeriod) sut.EditorPeriodSeconds = 60;
        // Let the next refresh tick see that the list is hidden and exit.
        await Task.Delay(TimeSpan.FromMilliseconds(1300), global::Xunit.TestContext.Current.CancellationToken);
        currentCode = "654321";
        context.AccountTotp.Invocations.Clear();

        await sut.SaveAccountAsync();

        Assert.True(sut.IsAccountListVisible);
        Assert.Equal("654321", editedRow.Code);
        Assert.Equal("654321", neighborRow.Code);
        Assert.Equal(changePeriod ? 60 : edited.PeriodSeconds, editedRow.PeriodSeconds);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(edited.ID) && ids.Contains(neighbor.ID))), Times.Once);
        await WaitUntilAsync(() => editedRow.RemainingSeconds < 20 && neighborRow.RemainingSeconds < 20);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAccountAsync_ManualAddStartsOrRestartsCountdown(bool hasExistingAccount)
    {
        var stored = new List<Account>();
        if (hasExistingAccount) stored.Add(new Account(Guid.NewGuid(), "Alpha", ValidSecret));
        var context = CreateContext(isConfigured: true, stored);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager.Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(stored.Add).ReturnsAsync(Result.Ok());
        await sut.InitializeAsync();
        sut.UnlockPassword = "synthetic password";
        await sut.UnlockAsync();
        await sut.BeginAddAsync();
        sut.EditorIssuer = "Beta";
        sut.EditorSecret = ValidSecret;
        if (hasExistingAccount)
            await Task.Delay(TimeSpan.FromMilliseconds(1300), global::Xunit.TestContext.Current.CancellationToken);
        context.AccountTotp.Invocations.Clear();

        await sut.SaveAccountAsync();

        Assert.True(sut.IsAccountListVisible);
        Assert.Equal(hasExistingAccount ? 2 : 1, sut.Accounts.Count);
        Assert.All(sut.Accounts, row => Assert.Equal("123456", row.Code));
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == stored.Count)), Times.Once);
        await WaitUntilAsync(() => sut.Accounts.All(row => row.RemainingSeconds < 20));
    }

    [Fact]
    public async Task SaveAccountAsync_WithUnsupportedPeriod_DoesNotPersistAccount()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = ValidSecret;
        context.Sut.EditorPeriodSeconds = 3601;

        await context.Sut.SaveAccountAsync();

        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.TotpPeriodInvalid),
            context.Sut.EditorPeriodMessage);
        Assert.True(context.Sut.IsAdvancedOptionsExpanded);
        Assert.Empty(context.Sut.NotificationText);
        Assert.Empty(context.Sut.EditorSecret);
    }

    [Fact]
    public async Task SaveAccountAsync_WithEmptyPeriod_ShowsFieldErrorWithoutPersisting()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = ValidSecret;
        context.Sut.EditorPeriodSeconds = null;

        await context.Sut.SaveAccountAsync();

        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.TotpPeriodInvalid),
            context.Sut.EditorPeriodMessage);
        Assert.Empty(context.Sut.EditorIssuerMessage);
        Assert.Empty(context.Sut.EditorSecretMessage);
    }

    [Fact]
    public async Task AccountEditor_FieldErrorsResetForTheNextAddForm()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);

        await context.Sut.SaveAccountAsync();
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.IssuerRequired),
            context.Sut.EditorIssuerMessage);

        context.Sut.EditorIssuer = "Example";
        await context.Sut.SaveAccountAsync();
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.SecretRequired),
            context.Sut.EditorSecretMessage);

        await context.Sut.CancelEditAsync();
        await context.Sut.BeginAddAsync();

        Assert.Equal(30, context.Sut.EditorPeriodSeconds);
        Assert.Empty(context.Sut.EditorIssuerMessage);
        Assert.Empty(context.Sut.EditorSecretMessage);
        Assert.Empty(context.Sut.EditorPeriodMessage);
    }

    [Fact]
    public async Task EditAccount_EmptyPeriodErrorIsResetWhenEditorIsReopened()
    {
        var account = new Account(Guid.NewGuid(), "Example", ValidSecret, "user");
        var context = CreateContext(isConfigured: true, [account]);
        context.Authorization
            .Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock)
            .ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await context.Sut.BeginEditAsync();
        context.Sut.EditorPeriodSeconds = null;

        await context.Sut.SaveAccountAsync();

        context.AccountManager.Verify(value => value.UpdateAsync(
            It.IsAny<Account>(),
            It.IsAny<Account>()), Times.Never);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.TotpPeriodInvalid),
            context.Sut.EditorPeriodMessage);

        await context.Sut.CancelEditAsync();
        await context.Sut.BeginEditAsync();

        Assert.Equal(30, context.Sut.EditorPeriodSeconds);
        Assert.Empty(context.Sut.EditorPeriodMessage);
    }

    [Fact]
    public async Task AdvancedOptions_AfterCancellingEditor_StartsExpandedForNextAction()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);
        Assert.True(context.Sut.IsAdvancedOptionsExpanded);
        context.Sut.IsAdvancedOptionsExpanded = false;

        await context.Sut.CancelEditAsync();
        await context.Sut.BeginAddAsync();

        Assert.True(context.Sut.IsAdvancedOptionsExpanded);
    }

    private static async Task ConfigureAndBeginAddAsync(TestContext context)
    {
        await context.Sut.InitializeAsync();
        await context.Sut.FinishOnboardingAsync();
        context.Sut.SetupPassword = "synthetic password";
        context.Sut.SetupConfirmation = "synthetic password";
        await context.Sut.ConfigureAsync();
        if (context.Sut.IsInitialQuickUnlockOfferVisible)
        {
            context.Sut.ChooseInitialMasterPasswordCommand.Execute(null);
            await WaitUntilAsync(() => !context.Sut.IsBusy);
        }
        await context.Sut.BeginAddAsync();
    }

    [Fact]
    public async Task ClearEditorPeriodCommand_ClearsCurrentPeriodAndDisablesItself()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        await ConfigureAndBeginAddAsync(context);

        Assert.Equal(30, context.Sut.EditorPeriodSeconds);
        Assert.True(context.Sut.HasEditorPeriodSeconds);
        Assert.True(context.Sut.ClearEditorPeriodCommand.CanExecute(null));

        context.Sut.ClearEditorPeriodCommand.Execute(null);

        Assert.Null(context.Sut.EditorPeriodSeconds);
        Assert.False(context.Sut.HasEditorPeriodSeconds);
        Assert.False(context.Sut.ClearEditorPeriodCommand.CanExecute(null));
    }

    [Fact]
    public async Task SaveAccountAsync_WithMalformedBase32Secret_DoesNotPersistNewAccount()
    {
        var context = CreateContext(isConfigured: false);
        context.Authorization
            .Setup(value => value.ConfigurePasswordAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => { context.State.SetConfiguration(true, PreferredUnlockMethod.Password); context.State.Unlock(); })
            .ReturnsAsync(AuthorizationResult.Success);
        Account? persisted = null;
        context.AccountManager
            .Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => persisted = account)
            .ReturnsAsync(Result.Ok());
        await ConfigureAndBeginAddAsync(context);
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = "not*base32";

        await context.Sut.SaveAccountAsync();

        Assert.Null(persisted);
        Assert.Equal(
            context.Strings.Get(MobileStringKeys.SecretInvalid),
            context.Sut.EditorSecretMessage);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    public async Task SharedRecoveryFaqs_UseCurrentLocaleAndRefreshWhenLanguageChanges(string cultureName)
    {
        var context = CreateContext(isConfigured: true, appLockEnabled: false, cultureName: cultureName);
        using var sut = context.Sut;
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await sut.InitializeAsync();
        await sut.ShowSettingsAsync();
        sut.ShowFaqSettingsCommand.Execute(null);
        Assert.Equal(context.Strings.Get(MobileStringKeys.InfoDescription), sut.InfoDescriptionText);
        Assert.Equal(context.Strings.Get(MobileStringKeys.MiscSettingsDescription), sut.MiscSettingsDescriptionText);
        var values = new (string Key, string Property, Func<string> Read)[]
        {
            (MobileStringKeys.FaqMasterPasswordRecoveryQuestion, nameof(sut.FaqMasterPasswordRecoveryQuestionText), () => sut.FaqMasterPasswordRecoveryQuestionText),
            (MobileStringKeys.FaqMasterPasswordRecoveryAnswer, nameof(sut.FaqMasterPasswordRecoveryAnswerText), () => sut.FaqMasterPasswordRecoveryAnswerText),
            (MobileStringKeys.FaqOlderVaultsQuestion, nameof(sut.FaqOlderVaultsQuestionText), () => sut.FaqOlderVaultsQuestionText),
            (MobileStringKeys.FaqOlderVaultsAnswer, nameof(sut.FaqOlderVaultsAnswerText), () => sut.FaqOlderVaultsAnswerText),
            (MobileStringKeys.FaqCreateBackupQuestion, nameof(sut.FaqCreateBackupQuestionText), () => sut.FaqCreateBackupQuestionText),
            (MobileStringKeys.FaqCreateBackupAnswer, nameof(sut.FaqCreateBackupAnswerText), () => sut.FaqCreateBackupAnswerText),
            (MobileStringKeys.FaqImportIconPacksIntro, nameof(sut.FaqImportIconPacksIntroText), () => sut.FaqImportIconPacksIntroText),
            (MobileStringKeys.FaqImportIconPacksStepsTitle, nameof(sut.FaqImportIconPacksStepsTitleText), () => sut.FaqImportIconPacksStepsTitleText),
            (MobileStringKeys.FaqImportIconPacksDownloadTitle, nameof(sut.FaqImportIconPacksDownloadTitleText), () => sut.FaqImportIconPacksDownloadTitleText),
            (MobileStringKeys.FaqImportIconPacksBuildTitle, nameof(sut.FaqImportIconPacksBuildTitleText), () => sut.FaqImportIconPacksBuildTitleText),
            (MobileStringKeys.FaqImportIconPacksImportTitle, nameof(sut.FaqImportIconPacksImportTitleText), () => sut.FaqImportIconPacksImportTitleText),
            (MobileStringKeys.FaqImportIconPacksCustomTitle, nameof(sut.FaqImportIconPacksCustomTitleText), () => sut.FaqImportIconPacksCustomTitleText),
            (MobileStringKeys.FaqIconPackFileExtension, nameof(sut.FaqIconPackFileExtensionText), () => sut.FaqIconPackFileExtensionText)
        };
        foreach (var entry in values)
            Assert.Equal(context.Strings.Get(entry.Key), entry.Read());
        var changed = new List<string?>();
        sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        await sut.SelectLanguageAsync(cultureName == "de" ? "en" : "de");
        foreach (var entry in values)
        {
            Assert.Contains(entry.Property, changed);
            Assert.Equal(context.Strings.Get(entry.Key), entry.Read());
        }
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("de", false)]
    [InlineData("fr", true)]
    [InlineData("es", false)]
    public async Task ReportOnGitHubAsync_FromMiscWithoutLogs_UsesLocalizedResult(string cultureName, bool opened)
    {
        var reporter = new Mock<IGitHubIssueReporter>();
        reporter.Setup(value => value.OpenAsync()).ReturnsAsync(opened);
        var context = CreateContext(isConfigured: true, appLockEnabled: false, cultureName: cultureName,
            gitHubIssueReporter: reporter.Object);
        context.Authorization.Setup(value => value.TryUnlockOnStartupAsync())
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        await context.Sut.ShowSettingsAsync();
        context.Sut.ShowMiscSettingsCommand.Execute(null);
        Assert.True(context.Sut.ReportOnGitHubCommand.CanExecute(null));
        Assert.Equal(context.Strings.Get(MobileStringKeys.ReportOnGitHub), context.Sut.ReportOnGitHubText);
        await context.Sut.ReportOnGitHubAsync();
        Assert.Equal(context.Strings.Get(opened ? MobileStringKeys.GitHubReportOpened : MobileStringKeys.GitHubReportFailed),
            context.Sut.NotificationText);
        Assert.True(context.Sut.ReportOnGitHubCommand.CanExecute(null));
        reporter.Verify(value => value.OpenAsync(), Times.Once);
    }

    [Theory]
    [MemberData(nameof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests.Configurations), MemberType = typeof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests))]
    public async Task Editor_SavesConfigurationWithoutChangingSecretAndRefreshesCode(string algorithm, int digits)
    {
        var original = new Account(Guid.NewGuid(), "Example", ValidSecret.ToLowerInvariant(), "alice", algorithm: algorithm, digits: digits);
        var stored = new List<Account> { original };
        var context = CreateContext(isConfigured: true, stored);
        var generator = new TOTP.Infrastructure.Services.OtpNetTotpGenerator(
            new TOTP.Tests.Infrastructure.Services.TotpConfigurationTests.FixedClock(1111111109));
        var codes = new TOTP.Infrastructure.Services.AccountTotpService(context.AccountManager.Object, generator);
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns<IReadOnlyCollection<Guid>>(ids => codes.GenerateManyAsync(ids));
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountManager.Setup(value => value.UpdateAsync(original, It.IsAny<Account>()))
            .Callback<Account, Account>((_, updated) => stored[0] = updated).ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        context.Sut.SelectedAccount = Assert.Single(context.Sut.Accounts);
        await WaitUntilAsync(() => context.Sut.SelectedAccount.Code.Length == digits);
        Assert.Equal(generator.Generate(ValidSecret, 30, algorithm, digits).Code, context.Sut.SelectedAccount.Code);
        await context.Sut.BeginEditAsync();
        Assert.Equal(algorithm, context.Sut.EditorAlgorithm);
        Assert.Equal(digits, context.Sut.EditorDigits);
        context.AccountTotp.Invocations.Clear();
        context.Sut.EditorAlgorithmIndex = algorithm == "SHA512" ? 0 : 2;
        context.Sut.EditorDigits = digits == 8 ? 6 : 8;
        await context.Sut.SaveAccountAsync();
        Assert.Equal(algorithm == "SHA512" ? "SHA1" : "SHA512", stored[0].Algorithm);
        Assert.Equal(digits == 8 ? 6 : 8, stored[0].Digits);
        Assert.Equal(original.Secret, stored[0].Secret);
        var item = Assert.Single(context.Sut.Accounts);
        Assert.Equal(generator.Generate(ValidSecret, 30, stored[0].Algorithm, stored[0].Digits).Code, item.Code);
        Assert.Equal(item.Code.Insert(item.Code.Length / 2, " "), item.DisplayCode);
        context.AccountTotp.Verify(value => value.GenerateManyAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(original.ID))), Times.AtLeastOnce);
        await context.Sut.BeginAddAsync();
        Assert.Equal("SHA1", context.Sut.EditorAlgorithm);
        Assert.Equal(6, context.Sut.EditorDigits);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    public async Task Editor_InvalidConfigurationUsesActiveLocaleAndDoesNotPersist(string culture)
    {
        var context = CreateContext(isConfigured: true, cultureName: culture);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = ValidSecret;
        context.Sut.EditorAlgorithmIndex = -1;
        context.Sut.EditorDigits = 7;
        await context.Sut.SaveAccountAsync();
        Assert.Equal(context.Strings.Get(MobileStringKeys.TotpConfigurationInvalid), context.Sut.EditorPeriodMessage);
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
    }

    [Fact]
    public async Task CopyAccountCodeAsync_BlocksClipboardWhileAccountQrIsVisible()
    {
        var source = new Account(Guid.NewGuid(), "Example", ValidSecret,
            periodSeconds: 60, algorithm: "SHA512", digits: 8);
        var context = CreateContext(isConfigured: true, [source]);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult> { [source.ID] = new("00123456", 40, 60) },
                new HashSet<Guid>())));
        context.AccountQrCode.Setup(value => value.GenerateAsync(source.ID))
            .ReturnsAsync(() => Result.Ok(SensitiveBuffer.CopyFrom([1, 2, 3])));
        context.QrImageFactory.Setup(value => value.Create(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns(new MobileQrImageHandle(Mock.Of<IImage>(), Mock.Of<IDisposable>()));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var item = Assert.Single(context.Sut.Accounts);
        await WaitUntilAsync(() => item.Code == "00123456");

        await context.Sut.ShowQrForAccountAsync(item);
        Assert.True(context.Sut.HasQrImage);
        await context.Sut.CopyAccountCodeAsync(item);

        Assert.True(context.Sut.HasQrImage);
        Assert.Empty(item.CopyConfirmation);
        context.Clipboard.Verify(value => value.CopyAndScheduleClearAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);

        await context.Sut.DismissQrAsync();
        await context.Sut.CopyAccountCodeAsync(item);

        context.Clipboard.Verify(value => value.CopyAndScheduleClearAsync(
            "00123456", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(context.Strings.Get(MobileStringKeys.CodeCopied), item.CopyConfirmation);
    }

    [Fact]
    public async Task CopyAccountCodeAsync_PreservesAllEightDigitsAndLeadingZeros()
    {
        var source = new Account(Guid.NewGuid(), "Example", ValidSecret, algorithm: "SHA512", digits: 8);
        var context = CreateContext(isConfigured: true, [source]);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        context.AccountTotp.Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Result.Ok(new AccountTotpGenerationBatch(
                new Dictionary<Guid, TotpGenerationResult> { [source.ID] = new("00123456", 20, 30) },
                new HashSet<Guid>())));
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        var item = Assert.Single(context.Sut.Accounts);
        await WaitUntilAsync(() => item.Code == "00123456");
        await context.Sut.CopyAccountCodeAsync(item);
        context.Clipboard.Verify(value => value.CopyAndScheduleClearAsync("00123456", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("0012 3456", item.DisplayCode);
    }

    [Theory]
    [MemberData(nameof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests.Configurations), MemberType = typeof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests))]
    public async Task Editor_CreatesEveryConfiguration(string algorithm, int digits)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        Account? saved = null;
        context.AccountManager.Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => saved = account).ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = "JBSWY3DPEHPK3PXP";
        context.Sut.EditorAlgorithmIndex = Array.IndexOf(new[] { "SHA1", "SHA256", "SHA512" }, algorithm);
        context.Sut.EditorDigits = digits;
        await context.Sut.SaveAccountAsync();
        Assert.NotNull(saved);
        Assert.Equal(algorithm, saved.Algorithm);
        Assert.Equal(digits, saved.Digits);
        Assert.Equal("JBSWY3DPEHPK3PXP", saved.Secret);
    }

    [Theory]
    [MemberData(nameof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests.Configurations), MemberType = typeof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests))]
    public async Task Editor_CreatesEveryConfiguration_WithDecoderCompatibleSecret(string algorithm, int digits)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        Account? saved = null;
        context.AccountManager.Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => saved = account).ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = "ASDF";
        context.Sut.EditorAlgorithmIndex = Array.IndexOf(new[] { "SHA1", "SHA256", "SHA512" }, algorithm);
        context.Sut.EditorDigits = digits;
        await context.Sut.SaveAccountAsync();
        Assert.NotNull(saved);
        Assert.Equal(algorithm, saved.Algorithm);
        Assert.Equal(digits, saved.Digits);
        Assert.Equal("ASDF", saved.Secret);
    }

    [Theory]
    [InlineData("AA")]
    [InlineData("ORSXG5A")]
    [InlineData("ANYTHING")]
    [InlineData("TEST")]
    [InlineData("ASDF")]
    [InlineData("FOO")]
    public async Task Editor_AcceptsValidBase32BelowEightyBits(string secret)
    {
        var context = CreateContext(isConfigured: true);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        Account? saved = null;
        context.AccountManager.Setup(value => value.AddNewAsync(It.IsAny<Account>()))
            .Callback<Account>(account => saved = account).ReturnsAsync(Result.Ok());
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = secret;
        await context.Sut.SaveAccountAsync();
        Assert.NotNull(saved);
        Assert.Equal(secret, saved.Secret);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    public async Task Editor_MalformedBase32ErrorUsesActiveLocale(string culture)
    {
        var context = CreateContext(isConfigured: true, cultureName: culture);
        context.Authorization.Setup(value => value.TryUnlockWithPasswordAsync("synthetic password"))
            .Callback(context.State.Unlock).ReturnsAsync(AuthorizationResult.Success);
        await context.Sut.InitializeAsync();
        context.Sut.UnlockPassword = "synthetic password";
        await context.Sut.UnlockAsync();
        await context.Sut.BeginAddAsync();
        context.Sut.EditorIssuer = "Example";
        context.Sut.EditorSecret = "not*base32";
        await context.Sut.SaveAccountAsync();
        Assert.Equal(context.Strings.Get(MobileStringKeys.SecretInvalid), context.Sut.EditorSecretMessage);
        context.AccountManager.Verify(value => value.AddNewAsync(It.IsAny<Account>()), Times.Never);
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan? timeoutDuration = null)
    {
        using var timeout = new CancellationTokenSource(timeoutDuration ?? TimeSpan.FromSeconds(2));
        while (!predicate())
            await Task.Delay(10, timeout.Token);
    }

    private static TestContext CreateContext(
        bool isConfigured,
        IReadOnlyList<Account>? accounts = null,
        bool biometricAvailable = false,
        bool deviceCredentialAvailable = false,
        TOTP.Core.Enums.PreferredUnlockMethod preferredUnlockMethod =
            TOTP.Core.Enums.PreferredUnlockMethod.Password,
        string cultureName = "en",
        bool appLockEnabled = true,
        IBrandIconPackService? brandIconPackService = null,
        string? logFilePath = null,
        IAutomaticBackupCoordinator? automaticBackup = null,
        IAccountListSnapshotService? accountListSnapshots = null,
        IDiagnosticEnvironmentProvider? diagnosticEnvironment = null,
        ILogger<MobileShellViewModel>? logger = null,
        IGitHubIssueReporter? gitHubIssueReporter = null,
        IApplicationStorageLocations? storageLocations = null,
        IMobileAccountLayoutPreference? accountLayoutPreference = null)
    {
        accounts ??= [];
        var state = new AuthorizationState();
        state.SetConfiguration(isConfigured, preferredUnlockMethod);
        var authorization = new Mock<IAuthorizationService>();
        authorization.SetupGet(value => value.State).Returns(state);
        authorization.Setup(value => value.InitializeAsync()).Returns(Task.CompletedTask);
        authorization.Setup(value => value.TryUnlockOnStartupAsync()).Callback(state.Unlock).ReturnsAsync(AuthorizationResult.Success);
        authorization.Setup(value => value.TryUnlockWithHelloAsync()).Callback(state.Unlock).ReturnsAsync(AuthorizationResult.Success);
        authorization.Setup(value => value.AuthorizeSensitiveOperationAsync(It.IsAny<PreferredUnlockMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.NotAvailable);
        authorization.Setup(value => value.SetAppLockEnabledWithPlatformAsync(It.IsAny<bool>(), It.IsAny<PreferredUnlockMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.NotAvailable);
        authorization.Setup(value => value.ReactivateAppLockWithPlatformAsync(It.IsAny<PreferredUnlockMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.NotAvailable);
        authorization.Setup(value => value.ConfigureUnlockMethodWithPlatformAsync(It.IsAny<PreferredUnlockMethod>(), It.IsAny<PreferredUnlockMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthorizationResult.NotAvailable);
        authorization.Setup(value => value.CompleteInitialQuickUnlockSetupAsync(It.IsAny<PreferredUnlockMethod?>(), It.IsAny<CancellationToken>()))
            .Returns((PreferredUnlockMethod? method, CancellationToken _) => Task.FromResult(method is null ? AuthorizationResult.Success : AuthorizationResult.NotAvailable));
        authorization.Setup(value => value.IsHelloAvailableAsync())
            .ReturnsAsync(biometricAvailable);
        authorization.Setup(value => value.IsUnlockMethodAvailableAsync(
                TOTP.Core.Enums.PreferredUnlockMethod.PlatformDeviceCredential))
            .ReturnsAsync(deviceCredentialAvailable);

        var passwordValidation = new Mock<IPasswordValidationService>();
        passwordValidation.SetupGet(value => value.MinimumLength).Returns(8);
        passwordValidation.Setup(value => value.IsValidNew(It.IsAny<string?>()))
            .Returns(new TOTP.Infrastructure.Security.PasswordValidationService().IsValidNew);

        var accountManager = new Mock<IAccountManager>();
        accountManager.Setup(value => value.GetAllOtpEntriesSortedAsync())
            .ReturnsAsync(() => Result.Ok(accounts));

        accountManager.Setup(value => value.ReadImportSnapshotAsync())
            .ReturnsAsync(() => Result.Ok(new AccountVaultSnapshot(accounts, "reviewed")));

        var accountTotp = new Mock<IAccountTotpService>();
        accountTotp
            .Setup(value => value.GenerateManyAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .Returns((IReadOnlyCollection<Guid> accountIds) =>
            {
                var periods = accounts.ToDictionary(
                    account => account.ID,
                    account => account.PeriodSeconds);
                var codes = accountIds
                    .Distinct()
                    .ToDictionary(
                        accountId => accountId,
                        accountId => new TotpGenerationResult(
                            "123456",
                            20,
                            periods.GetValueOrDefault(accountId, TotpPeriodPolicy.DefaultSeconds)));
                return Task.FromResult(Result.Ok(new AccountTotpGenerationBatch(
                    codes,
                    new HashSet<Guid>())));
            });
        var clipboard = new Mock<IAsyncClipboardService>();
        clipboard.SetupGet(value => value.Capabilities)
            .Returns(ClipboardCapabilities.WriteText | ClipboardCapabilities.ConditionalClear);
        clipboard.Setup(value => value.CopyAsync(It.IsAny<string>()))
            .ReturnsAsync(Result.Ok());
        clipboard.Setup(value => value.CopyAndScheduleClearAsync(
                It.IsAny<string>(),
                It.IsAny<TimeSpan>()))
            .ReturnsAsync(Result.Ok());
        var qrScanner = new Mock<IMobileQrScanner>();
        var qrPayloadValidator = new Mock<IQrPayloadValidator>();
        qrPayloadValidator.Setup(value => value.Validate(It.IsAny<string>()))
            .Returns(new QrPayloadValidationResult(true, string.Empty, string.Empty));
        var qrImport = new Mock<IQrAccountImportService>();
        var accountQrCode = new Mock<IAccountQrCodeService>();
        var qrImageFactory = new Mock<IMobileQrImageFactory>();
        var documents = new Mock<IMobileDocumentService>();
        var exportService = new Mock<IExportService>();
        var accountImport = new Mock<IAccountImportService>();
        var diagnosticLogEmail = new Mock<IDiagnosticLogEmailService>();
        var logSwitch = new Mock<ILogSwitchService>();
        var automaticBackupSnapshots = new Mock<IAutomaticBackupSnapshotService>();

        var settingsValue = new AppSettings
        {
            CultureName = cultureName,
            AppLockEnabled = appLockEnabled,
            PreferredUnlockMethod = preferredUnlockMethod
        };
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(settingsValue);
        settings.Setup(value => value.LoadAsync())
            .ReturnsAsync(Result.Ok<IAppSettings>(settingsValue));
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());

        var paths = new Mock<IPlatformApplicationPaths>();
        paths.SetupGet(value => value.AuthorizationEnvelopeFilePath)
            .Returns(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.bin"));
        paths.SetupGet(value => value.LogFilePath)
            .Returns(logFilePath ?? Path.Combine(Path.GetTempPath(), $"missing-log-{Guid.NewGuid():N}.txt"));
        paths.SetupGet(value => value.LogDirectory)
            .Returns(logFilePath is null
                ? Path.GetTempPath()
                : Path.GetDirectoryName(logFilePath)!);

        var strings = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));
        var time = new ManualTimeProvider();
        var themePreference = AppThemePreference.Dark;
        var appearance = new Mock<IAppearanceSettingsService>();
        appearance.SetupGet(value => value.ThemePreference)
            .Returns(() => themePreference);
        appearance.Setup(value => value.SetThemePreferenceAsync(
                It.IsAny<AppThemePreference>(),
                CancellationToken.None))
            .Callback<AppThemePreference, CancellationToken>((value, _) =>
                themePreference = value)
            .ReturnsAsync(Result.Ok());
        var sut = new MobileShellViewModel(
            authorization.Object,
            passwordValidation.Object,
            accountManager.Object,
            accountTotp.Object,
            clipboard.Object,
            qrScanner.Object,
            qrPayloadValidator.Object,
            qrImport.Object,
            accountQrCode.Object,
            qrImageFactory.Object,
            documents.Object,
            exportService.Object,
            accountImport.Object,
            settings.Object,
            paths.Object,
            strings,
            time,
            brandIconPackService: brandIconPackService,
            appearanceSettingsService: appearance.Object,
            logSwitchService: logSwitch.Object,
            automaticBackup: automaticBackup,
            automaticBackupSnapshots: automaticBackupSnapshots.Object,
            accountListSnapshots: accountListSnapshots,
            diagnosticLogEmail: diagnosticLogEmail.Object,
            diagnosticEnvironment: diagnosticEnvironment,
            logger: logger,
            gitHubIssueReporter: gitHubIssueReporter,
            storageLocations: storageLocations is null ? null : new TOTP.Avalonia.Shared.Storage.StorageLocationsViewModel(
                storageLocations, clipboard.Object, strings.Get),
            accountLayoutPreference: accountLayoutPreference);
        return new TestContext(
            sut,
            state,
            authorization,
            accountManager,
            accountTotp,
            clipboard,
            qrScanner,
            qrPayloadValidator,
            qrImport,
            accountQrCode,
            qrImageFactory,
            documents,
            exportService,
            accountImport,
            settings,
            settingsValue,
            strings,
            time,
            appearance,
            logSwitch,
            automaticBackupSnapshots,
            diagnosticLogEmail);
    }

    private sealed record TestContext(
        MobileShellViewModel Sut,
        AuthorizationState State,
        Mock<IAuthorizationService> Authorization,
        Mock<IAccountManager> AccountManager,
        Mock<IAccountTotpService> AccountTotp,
        Mock<IAsyncClipboardService> Clipboard,
        Mock<IMobileQrScanner> QrScanner,
        Mock<IQrPayloadValidator> QrPayloadValidator,
        Mock<IQrAccountImportService> QrImport,
        Mock<IAccountQrCodeService> AccountQrCode,
        Mock<IMobileQrImageFactory> QrImageFactory,
        Mock<IMobileDocumentService> Documents,
        Mock<IExportService> ExportService,
        Mock<IAccountImportService> AccountImport,
        Mock<ISettingsService> Settings,
        AppSettings SettingsValue,
        MobileStringCatalog Strings,
        ManualTimeProvider Time,
        Mock<IAppearanceSettingsService> Appearance,
        Mock<ILogSwitchService> LogSwitch,
        Mock<IAutomaticBackupSnapshotService> AutomaticBackupSnapshots,
        Mock<IDiagnosticLogEmailService> DiagnosticLogEmail);

    private static async Task<List<Account>> LoadScenarioFixtureAsync(string name)
    {
        var path = GetScenarioFixturePath(name);
        await using var stream = File.OpenRead(path);
        var parser = new ExportService(NullLogger<ExportService>.Instance);
        var result = await parser.ImportFromStreamAsync(
            stream, name, cancellationToken: global::Xunit.TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static string GetScenarioFixturePath(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OtpHarbor.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "testing", "fixtures", name);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long GetTimestamp() => _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
