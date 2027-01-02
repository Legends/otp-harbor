using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TOTP.Avalonia.Desktop;
using TOTP.Avalonia.Desktop.Dialogs;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Avalonia.Desktop.Platform;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Presentation.Dialogs;
using TOTP.Avalonia.Shared.Controls;
using TOTP.Core.Models;
using TOTP.Core.Services.Interfaces;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Headless;

public sealed partial class MainWindowSmokeTests
{
    [AvaloniaFact]
    public async Task EmptyDesktopList_FileImportShowsFirstAccountAfterClosingTheResult()
    {
        var window = new MainWindow();
        var windows = new AvaloniaWindowCoordinator();
        windows.RegisterMainWindow(window);
        var localization = new AvaloniaLocalizationService(window.Resources, new AvaloniaStringCatalog());
        localization.ApplyCulture("en");
        var preferences = new TestSettingsService();
        var dialogs = new AvaloniaDialogService(windows, new AvaloniaActivityMonitor(Mock.Of<IActivityHeartbeat>()));
        var manager = new Mock<IAccountManager>();
        IReadOnlyList<Account> persisted = [];
        manager.Setup(value => value.GetAllOtpEntriesSortedAsync()).ReturnsAsync(() => Result.Ok(persisted));
        manager.Setup(value => value.ReadImportSnapshotAsync()).ReturnsAsync(() => Result.Ok(new AccountVaultSnapshot(persisted, "reviewed")));
        manager.Setup(value => value.BackupOtpEntriesStorageFileAsync()).ReturnsAsync(Result.Ok());
        manager.Setup(value => value.CommitReviewedImportAsync(It.IsAny<AccountVaultSnapshot>(), It.IsAny<IReadOnlyCollection<Account>>()))
            .Callback<AccountVaultSnapshot, IReadOnlyCollection<Account>>((_, accounts) => persisted = accounts.ToArray()).ReturnsAsync(Result.Ok());
        var file = new Mock<INativeStorageFile>();
        file.SetupGet(value => value.Name).Returns("synthetic.2fas");
        file.Setup(value => value.OpenReadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new MemoryStream(
            """
            {"schemaVersion":4,"services":[
             {"name":"Synthetic","secret":"JBSWY3DPEHPK3PXP","otp":{"account":"example"}},
             {"name":"Synthetic","secret":"JBSWY3DPEHPK3PXP","otp":{"account":"example"}}
            ]}
            """u8.ToArray()));
        var picker = new Mock<IAvaloniaFilePicker>();
        picker.Setup(value => value.PickImportFileAsync(It.IsAny<CancellationToken>())).ReturnsAsync(file.Object);
        using var import = new NativeFilePickerViewModel(picker.Object, new ExportService(NullLogger<ExportService>.Instance),
            manager.Object, new AccountImportService(manager.Object), dialogs, new PasswordValidationService(),
            Mock.Of<IPlatformFileSecurity>(), preferences, Mock.Of<IPlatformFolderLauncher>(), localization);
        using var list = new AccountListViewModel(manager.Object, Mock.Of<IAccountTotpService>(),
            Mock.Of<IAsyncClipboardService>(), Mock.Of<IAccountQrCodeService>(), Mock.Of<IAvaloniaQrImageFactory>(),
            dialogs, localization, settingsService: preferences);
        using var shell = CreateStoreShell(list, localization, new LayoutDialogs(), preferences, fileImport: import);
        window.DataContext = shell;

        try
        {
            window.Show();
            await WaitForStoreShellAsync(window, shell, () => list.HasNoAccounts);
            var button = Named<Button>(window, "ImportFirstAccountButton");
            Assert.True(button.IsEffectivelyVisible && button.IsEffectivelyEnabled);
            Assert.Same(import.ImportCommand, button.Command);
            button.Command!.Execute(null);

            await WaitForStoreShellAsync(window, shell, () => windows.CurrentActivationTarget is ConfirmationDialogWindow);
            var confirmation = Assert.IsType<ConfirmationDialogViewModel>(windows.CurrentActivationTarget!.DataContext);
            Assert.Equal("Import the ready entries (1) and skip the exact duplicates within this file (1)?", confirmation.Message);
            confirmation.ConfirmCommand.Execute(null);

            await WaitForStoreShellAsync(window, shell, () => windows.CurrentActivationTarget is ImportResultWindow);
            var result = Assert.IsType<ImportResultWindow>(windows.CurrentActivationTarget);
            result.FindControl<ImportResultPanel>("ResultPanel")!.CloseCommand!.Execute(null);

            await WaitForStoreShellAsync(window, shell, () => windows.CurrentActivationTarget == window && list.Accounts.Count == 1);
            Assert.Equal("Synthetic", Assert.Single(list.Accounts).Issuer);
            Assert.False(button.IsEffectivelyVisible);
            Assert.False(shell.IsSettingsVisible);
        }
        finally
        {
            if (windows.CurrentActivationTarget is { } dialog && !ReferenceEquals(dialog, window)) dialog.Close();
            window.Close();
        }
    }
}
