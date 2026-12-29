using System.Globalization;
using FluentResults;
using Moq;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Avalonia.Desktop.Presentation;
using TOTP.Avalonia.Desktop.Localization;
using TOTP.Core.Enums;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Avalonia.Shared.Diagnostics;

namespace TOTP.Tests.Avalonia.Presentation;

public sealed class SettingsPageViewModelTests
{
    [Fact]
    public async Task LogLevelChoices_LocalizeAndRetainSelectionWithoutSavingOnCultureChange()
    {
        var localization = new AvaloniaLocalizationService(new global::Avalonia.Controls.ResourceDictionary(), new AvaloniaStringCatalog());
        var settings = CreateSettings(new AppSettings { MinimumLogLevel = AppLogLevel.Warning });
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        using var model = new SettingsPageViewModel(settings.Object, localization, autoSaveDelay: TimeSpan.FromHours(1));
        foreach (var locale in new[] { "en", "de", "fr", "es" })
        {
            localization.ApplyCulture(locale);
            Assert.Equal(AppLogLevel.Warning, model.SelectedLogLevel!.Level);
            Assert.Equal(Enum.GetValues<AppLogLevel>(), model.LogLevelOptions.Select(option => option.Level));
            Assert.Equal(new[]
            {
                AvaloniaStringKeys.DiagnosticLogLevelVerbose, AvaloniaStringKeys.DiagnosticLogLevelDebug,
                AvaloniaStringKeys.DiagnosticLogLevelInformation, AvaloniaStringKeys.DiagnosticLogLevelWarning,
                AvaloniaStringKeys.DiagnosticLogLevelError, AvaloniaStringKeys.DiagnosticLogLevelFatal
            }.Select(localization.GetString), model.LogLevelOptions.Select(option => option.Label));
            Assert.Equal(model.LogLevelOptions.Single(option => option.Level == AppLogLevel.Warning), model.SelectedLogLevel);
        }
        settings.Verify(value => value.SaveAsync(), Times.Never);

        model.SelectedLogLevel = model.LogLevelOptions.Single(option => option.Level == AppLogLevel.Error);
        Assert.Equal(AppLogLevel.Error, model.MinimumLogLevel);
        await model.SaveAsync();
        Assert.Equal(AppLogLevel.Error, settings.Object.Current.MinimumLogLevel);
        settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Fact]
    public async Task StorageLocations_LanguageChangeUpdatesLabelsAndActionFeedback()
    {
        var localization = new AvaloniaLocalizationService(new global::Avalonia.Controls.ResourceDictionary(), new AvaloniaStringCatalog());
        localization.ApplyCulture("en");
        var locations = new Mock<IApplicationStorageLocations>();
        locations.Setup(value => value.GetLocations()).Returns(new[]
        {
            new ApplicationStorageLocation(ApplicationStorageLocationKind.DataDirectory, "demo", "demo")
        });
        var clipboard = new Mock<IAsyncClipboardService>();
        clipboard.SetupGet(value => value.Capabilities).Returns(ClipboardCapabilities.WriteText);
        clipboard.Setup(value => value.CopyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok());
        var storage = new TOTP.Avalonia.Shared.Storage.StorageLocationsViewModel(locations.Object, clipboard.Object, localization.GetString);
        using var sut = new SettingsPageViewModel(CreateSettings(new AppSettings()).Object,
            localization, storageLocations: storage);
        var item = Assert.Single(sut.StorageLocations!.Locations);
        await item.CopyPathAsync();

        localization.ApplyCulture("de");

        Assert.Equal("App-Datenverzeichnis", item.Label);
        Assert.Equal("Der Pfad wurde kopiert.", item.StatusText);
        sut.Reload();
        Assert.False(Assert.Single(storage.Locations).HasStatus);
        locations.Verify(value => value.GetLocations(), Times.Exactly(3));
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("de", false)]
    [InlineData("fr", true)]
    [InlineData("es", false)]
    public async Task ReportOnGitHubAsync_WithoutLogFile_UsesLocalizedResult(string cultureName, bool opened)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(cultureName);
        var catalog = new AvaloniaStringCatalog();
        var language = new LanguageOption(cultureName, cultureName);
        var localization = new Mock<IAvaloniaLocalizationService>();
        localization.SetupGet(value => value.CurrentLanguage).Returns(language);
        localization.SetupGet(value => value.SupportedLanguages).Returns([language]);
        localization.Setup(value => value.GetString(It.IsAny<string>())).Returns((string key) => catalog.Get(key, culture));
        var reporter = new Mock<IGitHubIssueReporter>();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        reporter.Setup(value => value.OpenAsync()).Returns(completion.Task);
        using var sut = new SettingsPageViewModel(CreateSettings(new AppSettings()).Object,
            localization.Object, gitHubIssueReporter: reporter.Object);
        Assert.True(sut.ReportOnGitHubCommand.CanExecute(null));
        var report = sut.ReportOnGitHubAsync();
        Assert.False(sut.ReportOnGitHubCommand.CanExecute(null));
        completion.SetResult(opened);
        await report;
        Assert.True(sut.ReportOnGitHubCommand.CanExecute(null));
        Assert.Equal(catalog.Get(opened ? AvaloniaStringKeys.GitHubReportOpened : AvaloniaStringKeys.GitHubReportFailed, culture),
            sut.LogFolderMessage);
        reporter.Verify(value => value.OpenAsync(), Times.Once);
    }

    [Theory]
    [InlineData(AppLogLevel.Verbose)]
    [InlineData(AppLogLevel.Debug)]
    [InlineData(AppLogLevel.Information)]
    [InlineData(AppLogLevel.Warning)]
    [InlineData(AppLogLevel.Error)]
    [InlineData(AppLogLevel.Fatal)]
    public async Task SaveAsync_AppliesLogLevelOnlyAfterPersistenceCompletes(AppLogLevel level)
    {
        var settings = CreateSettings(new AppSettings());
        var saved = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        settings.Setup(value => value.SaveAsync()).Returns(saved.Task);
        var logSwitch = new Mock<ILogSwitchService>();
        using var sut = new SettingsPageViewModel(settings.Object,
            autoSaveDelay: TimeSpan.FromHours(1), logSwitchService: logSwitch.Object);
        sut.MinimumLogLevel = level;

        var save = sut.SaveAsync();
        logSwitch.Verify(value => value.SetLevel(It.IsAny<AppLogLevel>()), Times.Never);
        saved.SetResult(Result.Ok());
        await save;

        Assert.Equal(level, settings.Object.Current.MinimumLogLevel);
        logSwitch.Verify(value => value.SetLevel(level), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_WhenLogLevelPersistenceFails_DoesNotChangeRuntimeLevel(bool throws)
    {
        var settings = CreateSettings(new AppSettings { MinimumLogLevel = AppLogLevel.Information });
        if (throws) settings.Setup(value => value.SaveAsync()).ThrowsAsync(new IOException("synthetic failure"));
        else settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Fail("synthetic failure"));
        var logSwitch = new Mock<ILogSwitchService>();
        using var sut = new SettingsPageViewModel(settings.Object,
            autoSaveDelay: TimeSpan.FromHours(1), logSwitchService: logSwitch.Object);
        sut.MinimumLogLevel = AppLogLevel.Verbose;

        await sut.SaveAsync();

        Assert.Equal(AppLogLevel.Information, settings.Object.Current.MinimumLogLevel);
        logSwitch.Verify(value => value.SetLevel(It.IsAny<AppLogLevel>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithCommandLineOverride_PersistsPreferenceWithoutReplacingOverride()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var logSwitch = new Mock<ILogSwitchService>();
        logSwitch.SetupGet(value => value.IsCliOverrideActive).Returns(true);
        using var sut = new SettingsPageViewModel(settings.Object,
            autoSaveDelay: TimeSpan.FromHours(1), logSwitchService: logSwitch.Object);
        sut.MinimumLogLevel = AppLogLevel.Verbose;

        await sut.SaveAsync();

        Assert.Equal(AppLogLevel.Verbose, settings.Object.Current.MinimumLogLevel);
        logSwitch.Verify(value => value.SetLevel(It.IsAny<AppLogLevel>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenSelectionChangesDuringSave_AppliesPersistedLevel()
    {
        var settings = CreateSettings(new AppSettings());
        var saved = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        settings.Setup(value => value.SaveAsync()).Returns(saved.Task);
        var logSwitch = new Mock<ILogSwitchService>();
        using var sut = new SettingsPageViewModel(settings.Object,
            autoSaveDelay: TimeSpan.FromHours(1), logSwitchService: logSwitch.Object);
        sut.MinimumLogLevel = AppLogLevel.Warning;
        var save = sut.SaveAsync();
        sut.MinimumLogLevel = AppLogLevel.Verbose;

        saved.SetResult(Result.Ok());
        await save;

        logSwitch.Verify(value => value.SetLevel(AppLogLevel.Warning), Times.Once);
        logSwitch.Verify(value => value.SetLevel(AppLogLevel.Verbose), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUnrelatedBrandSettingFails_StillAppliesPersistedLogLevel()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var brands = new Mock<IBrandIconPackService>();
        brands.Setup(value => value.SetShowIssuerLogoAsync(It.IsAny<bool>()))
            .ReturnsAsync(Result.Fail("synthetic failure"));
        var logSwitch = new Mock<ILogSwitchService>();
        using var sut = new SettingsPageViewModel(settings.Object,
            autoSaveDelay: TimeSpan.FromHours(1), brandIconPackService: brands.Object,
            logSwitchService: logSwitch.Object);
        sut.MinimumLogLevel = AppLogLevel.Verbose;

        await sut.SaveAsync();

        Assert.Equal(AppLogLevel.Verbose, settings.Object.Current.MinimumLogLevel);
        logSwitch.Verify(value => value.SetLevel(AppLogLevel.Verbose), Times.Once);
    }

    [Fact]
    public void TransientNotices_UseReadableSeverityAwareDefaults()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), TransientNotificationDefaults.Duration);
        Assert.Equal(
            TimeSpan.FromSeconds(4),
            TransientNotificationDefaults.ForSeverity(NotificationSeverity.Success));
        Assert.Equal(
            TimeSpan.FromSeconds(6),
            TransientNotificationDefaults.ForSeverity(NotificationSeverity.Warning));
        Assert.Equal(
            TimeSpan.FromSeconds(6),
            TransientNotificationDefaults.ForSeverity(NotificationSeverity.Error));
        Assert.Equal(
            TimeSpan.FromMilliseconds(1500),
            TransientNotificationDefaults.CopyConfirmationDuration);
    }

    [Fact]
    public void Constructor_DoesNotPersistValuesWhileLoading()
    {
        var settings = CreateSettings(new AppSettings());

        using var sut = new SettingsPageViewModel(
            settings.Object,
            autoSaveDelay: TimeSpan.Zero);

        settings.Verify(value => value.SaveAsync(), Times.Never);
    }

    [Fact]
    public void AutoLockOptions_ExposeRequestedDurationsAndPreserveExistingCustomValue()
    {
        var current = new AppSettings { IdleTimeout = TimeSpan.FromMinutes(12) };

        using var sut = new SettingsPageViewModel(CreateSettings(current).Object);

        var expected = new[]
        {
            TimeSpan.Zero,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(2),
            TimeSpan.FromMinutes(3),
            TimeSpan.FromMinutes(4),
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(10),
            TimeSpan.FromMinutes(12)
        };
        Assert.Equal(expected, sut.AutoLockOptions.Select(option => option.Timeout));
        Assert.Equal(TimeSpan.FromMinutes(12), sut.SelectedAutoLock?.Timeout);
    }

    [Fact]
    public async Task SaveAsync_PersistsReviewedSecurityPreferences()
    {
        var current = new AppSettings();
        var settings = CreateSettings(current);
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(settings.Object)
        {
            LockOnMinimize = false
        };
        sut.SelectedAutoLock = AutoLock(sut, TimeSpan.FromSeconds(30));

        await sut.SaveAsync();

        Assert.Equal(TimeSpan.FromSeconds(30), current.IdleTimeout);
        Assert.False(current.LockOnMinimize);
        Assert.Equal(new AvaloniaStringCatalog().Get(AvaloniaStringKeys.SettingsSavedAutomatically, CultureInfo.CurrentUICulture),
            sut.Message);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
    }

    [Fact]
    public async Task SaveAsync_SuccessNoticeClearsAfterConfiguredTransientDuration()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(
            settings.Object,
            transientMessageDuration: TimeSpan.FromMilliseconds(20));
        var cleared = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        sut.SettingsNotification.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(NotificationState.Text) && sut.Message.Length == 0)
                cleared.TrySetResult();
        };

        await sut.SaveAsync();
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
        Assert.False(string.IsNullOrWhiteSpace(sut.Message));

        await cleared.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task SaveAsync_WhenPersistenceFails_RestoresActiveSettings()
    {
        var current = new AppSettings
        {
            IdleTimeout = TimeSpan.FromSeconds(30),
            LockOnMinimize = true
        };
        var settings = CreateSettings(current);
        settings.Setup(value => value.SaveAsync())
            .ReturnsAsync(Result.Fail("synthetic failure"));
        using var sut = new SettingsPageViewModel(settings.Object)
        {
            LockOnMinimize = false
        };
        sut.SelectedAutoLock = AutoLock(sut, TimeSpan.FromMinutes(2));

        await sut.SaveAsync();

        Assert.Equal(TimeSpan.FromSeconds(30), current.IdleTimeout);
        Assert.True(current.LockOnMinimize);
        Assert.DoesNotContain("synthetic", sut.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(NotificationSeverity.Error, sut.MessageSeverity);
    }

    [Fact]
    public void SelectedLanguage_AppliesImmediatelyWithoutChangingSecuritySettings()
    {
        var current = new AppSettings
        {
            IdleTimeout = TimeSpan.FromMinutes(12),
            LockOnMinimize = true
        };
        var localization = new Mock<IAvaloniaLocalizationService>();
        var english = new LanguageOption("en", "English");
        var german = new LanguageOption("de", "Deutsch");
        localization.SetupGet(value => value.SupportedLanguages).Returns([english, german]);
        localization.SetupGet(value => value.CurrentLanguage).Returns(english);
        using var sut = new SettingsPageViewModel(CreateSettings(current).Object, localization.Object);

        sut.SelectedLanguage = german;

        localization.Verify(value => value.ApplyCulture("de"), Times.Once);
        Assert.Equal(TimeSpan.FromMinutes(12), current.IdleTimeout);
        Assert.True(current.LockOnMinimize);
    }

    [Fact]
    public void CultureChanged_AfterStoredSettingsLoad_SynchronizesLanguageSelector()
    {
        var english = new LanguageOption("en", "English");
        var german = new LanguageOption("de", "Deutsch");
        var currentLanguage = english;
        var localization = new Mock<IAvaloniaLocalizationService>();
        localization.SetupGet(value => value.SupportedLanguages).Returns([english, german]);
        localization.SetupGet(value => value.CurrentLanguage)
            .Returns(() => currentLanguage);
        using var sut = new SettingsPageViewModel(
            CreateSettings(new AppSettings { CultureName = "de" }).Object,
            localization.Object,
            autoSaveDelay: TimeSpan.Zero);

        currentLanguage = german;
        localization.Raise(value => value.CultureChanged += null, EventArgs.Empty);

        Assert.Same(german, sut.SelectedLanguage);
        localization.Verify(value => value.ApplyCulture(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_PersistsCompletePortablePreferenceSet()
    {
        var current = new AppSettings();
        var settings = CreateSettings(current);
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(settings.Object, supportsInterfaceScale: () => true)
        {
            LockOnMinimize = false,
            LockOnSessionLock = false,
            QrPreviewScaleFactor = 2.5m,
            OpenExportFileAfterExport = false,
            ShowNextToken = true,
            MinimumLogLevel = AppLogLevel.Warning
        };
        sut.SelectedAutoLock = AutoLock(sut, TimeSpan.FromMinutes(5));
        sut.SelectedClipboardLifetime = ClipboardLifetime(sut, 20);
        sut.SelectedInterfaceScale = Assert.Single(
            sut.InterfaceScales,
            option => option.Percent == 175);

        await sut.SaveAsync();

        Assert.Equal(TimeSpan.FromMinutes(5), current.IdleTimeout);
        Assert.False(current.LockOnMinimize);
        Assert.False(current.LockOnSessionLock);
        Assert.True(current.ClearClipboardEnabled);
        Assert.Equal(20, current.ClearClipboardSeconds);
        Assert.Equal(2.5, current.QrPreviewScaleFactor);
        Assert.Equal(175, current.InterfaceScalePercent);
        Assert.False(current.OpenExportFileAfterExport);
        Assert.True(current.ShowNextToken);
        Assert.Equal(AppLogLevel.Warning, current.MinimumLogLevel);
    }

    [Fact]
    public void ClipboardLifetime_UsesRequiredFixedValuesAndNormalizesLegacySettings()
    {
        var current = new AppSettings
        {
            ClearClipboardEnabled = false,
            ClearClipboardSeconds = 12
        };
        var settings = CreateSettings(current);

        using var sut = new SettingsPageViewModel(settings.Object);

        Assert.Equal(
            [5, 10, 15, 20, 30, 60],
            sut.ClipboardLifetimeOptions.Select(option => option.Seconds));
        Assert.Equal(10, sut.SelectedClipboardLifetime?.Seconds);
        settings.Verify(value => value.SaveAsync(), Times.Never);
    }


    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    public async Task SaveAsync_WhenInterfaceScaleChanges_ExplainsRestartRequirement(string locale)
    {
        var current = new AppSettings();
        var settings = CreateSettings(current);
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var localization = new AvaloniaLocalizationService(
            new global::Avalonia.Controls.ResourceDictionary(), new AvaloniaStringCatalog());
        localization.ApplyCulture(locale);
        using var sut = new SettingsPageViewModel(
            settings.Object,
            localization,
            transientMessageDuration: TimeSpan.FromMilliseconds(20),
            supportsInterfaceScale: () => true);
        var shown = new List<NotificationShownEventArgs>();
        sut.SettingsNotification.Shown += (_, args) => shown.Add(args);
        var cleared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sut.SettingsNotification.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(NotificationState.HasMessage) && !sut.SettingsNotification.HasMessage)
                cleared.TrySetResult();
        };
        sut.SelectedInterfaceScale = Assert.Single(
            sut.InterfaceScales,
            option => option.Percent == 200);

        await sut.SaveAsync();

        Assert.Equal(200, current.InterfaceScalePercent);
        var notification = Assert.Single(shown);
        Assert.Equal(localization.GetString(AvaloniaStringKeys.InterfaceScaleRestartRequired), notification.Text);
        Assert.Equal(NotificationSeverity.Information, notification.Severity);
        await cleared.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task SaveAsync_WithoutInterfaceScaling_PreservesTheSavedX11Preference()
    {
        var current = new AppSettings { InterfaceScalePercent = 175 };
        var settings = CreateSettings(current);
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(settings.Object, supportsInterfaceScale: () => false);
        Assert.False(sut.IsInterfaceScaleAvailable);
        sut.SelectedInterfaceScale = null;
        sut.QrPreviewScaleFactor = 2m;

        await sut.SaveAsync();

        Assert.Equal(175, current.InterfaceScalePercent);
        Assert.Equal(2, current.QrPreviewScaleFactor);
        settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Fact]
    public void InterfaceScale_RefreshesSystemDefaultLabelWhenLanguageChanges()
    {
        var localization = new AvaloniaLocalizationService(
            new global::Avalonia.Controls.ResourceDictionary(), new AvaloniaStringCatalog());
        localization.ApplyCulture("en");
        using var sut = new SettingsPageViewModel(CreateSettings(new AppSettings()).Object,
            localization, supportsInterfaceScale: () => true);

        localization.ApplyCulture("de");

        Assert.Equal("Systemstandard (empfohlen)", sut.SelectedInterfaceScale?.Label);
        Assert.Contains(sut.SelectedInterfaceScale!, sut.InterfaceScales);
    }

    [Fact]
    public async Task OpenLogFolderAsync_UsesPlatformPathWithoutDisplayingIt()
    {
        var settings = CreateSettings(new AppSettings());
        var paths = new Mock<IPlatformApplicationPaths>();
        paths.SetupGet(value => value.LogDirectory).Returns(@"C:\synthetic\logs");
        var launcher = new Mock<IPlatformFolderLauncher>();
        launcher.Setup(value => value.OpenFolderAsync(
                @"C:\synthetic\logs",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(
            settings.Object,
            applicationPaths: paths.Object,
            folderLauncher: launcher.Object);

        await sut.OpenLogFolderAsync();

        Assert.Equal(new AvaloniaStringCatalog().Get(AvaloniaStringKeys.LogFolderOpened, CultureInfo.CurrentUICulture),
            sut.LogFolderMessage);
        Assert.DoesNotContain("synthetic", sut.LogFolderMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task EmailDiagnosticLogAsync_UsesSupportRecipientAndLatestLogWithoutDisplayingPath()
    {
        var environment = new Mock<IDiagnosticEnvironmentProvider>();
        environment.Setup(value => value.Capture()).Returns(DiagnosticEnvironmentTests.Sample());
        var root = Path.Combine(Path.GetTempPath(), $"otp-harbor-settings-email-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(root);
            var configuredPath = Path.Combine(root, "app.log");
            var latestPath = Path.Combine(root, "app20261105.log");
            await File.WriteAllTextAsync(latestPath, "redacted",
                TestContext.Current.CancellationToken);
            var paths = new Mock<IPlatformApplicationPaths>();
            paths.SetupGet(value => value.LogDirectory).Returns(root);
            paths.SetupGet(value => value.LogFilePath).Returns(configuredPath);
            DiagnosticLogEmailRequest? request = null;
            var email = new Mock<IDiagnosticLogEmailService>();
            email.Setup(value => value.OpenDraftAsync(
                    It.IsAny<DiagnosticLogEmailRequest>(),
                    It.IsAny<CancellationToken>()))
                .Callback<DiagnosticLogEmailRequest, CancellationToken>((value, _) => request = value)
                .ReturnsAsync(Result.Ok(DiagnosticLogEmailOutcome.AttachmentIncluded));
            using var sut = new SettingsPageViewModel(
                CreateSettings(new AppSettings()).Object,
                applicationPaths: paths.Object,
                diagnosticLogEmail: email.Object,
                diagnosticEnvironment: environment.Object);

            await sut.EmailDiagnosticLogAsync();

            Assert.NotNull(request);
            Assert.Equal(latestPath, request.SourcePath);
            Assert.Equal(DiagnosticSupportContact.EmailAddress, request.Recipient);
            Assert.EndsWith(".log", request.AttachmentFileName, StringComparison.Ordinal);
            Assert.Contains("3.0.1+synthetic-build", request.Body);
            Assert.Contains("Synthetic OS 16", request.Body);
            Assert.DoesNotContain(latestPath, request.Body);
            environment.Verify(value => value.Capture(), Times.Once);
            Assert.DoesNotContain(root, sut.LogFolderMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(NotificationSeverity.Success, sut.LogFolderMessageSeverity);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task EmailDiagnosticLogAsync_WhenAttachmentIsUnsupported_OpensLogFolderForManualChoice()
    {
        var root = Path.Combine(Path.GetTempPath(), $"otp-harbor-settings-manual-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(root);
            var logPath = Path.Combine(root, "app.log");
            await File.WriteAllTextAsync(logPath, "redacted",
                TestContext.Current.CancellationToken);
            var paths = new Mock<IPlatformApplicationPaths>();
            paths.SetupGet(value => value.LogDirectory).Returns(root);
            paths.SetupGet(value => value.LogFilePath).Returns(logPath);
            var email = new Mock<IDiagnosticLogEmailService>();
            email.Setup(value => value.OpenDraftAsync(
                    It.IsAny<DiagnosticLogEmailRequest>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Ok(DiagnosticLogEmailOutcome.ManualAttachmentRequired));
            var folder = new Mock<IPlatformFolderLauncher>();
            folder.Setup(value => value.OpenFolderAsync(root, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Ok());
            using var sut = new SettingsPageViewModel(
                CreateSettings(new AppSettings()).Object,
                applicationPaths: paths.Object,
                folderLauncher: folder.Object,
                diagnosticLogEmail: email.Object);

            await sut.EmailDiagnosticLogAsync();

            folder.Verify(value => value.OpenFolderAsync(
                root, It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(new AvaloniaStringCatalog().Get(AvaloniaStringKeys.DiagnosticLogEmailManualAttachment, CultureInfo.CurrentUICulture),
                sut.LogFolderMessage);
            Assert.Equal(NotificationSeverity.Information, sut.LogFolderMessageSeverity);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_PersistsIssuerLogoPreferenceOutsidePortablePreferences()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.ShowIssuerLogo).Returns(true);
        brandIcons.Setup(value => value.SetShowIssuerLogoAsync(false, CancellationToken.None))
            .ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(
            settings.Object,
            brandIconPackService: brandIcons.Object)
        {
            ShowIssuerLogo = false
        };

        await sut.SaveAsync();

        brandIcons.Verify(
            value => value.SetShowIssuerLogoAsync(false, CancellationToken.None),
            Times.Once);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
    }

    [Fact]
    public async Task SaveAsync_WhenIssuerLogoPreferenceFails_RestoresPersistedValue()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var brandIcons = new Mock<IBrandIconPackService>();
        brandIcons.SetupGet(value => value.ShowIssuerLogo).Returns(true);
        brandIcons.Setup(value => value.SetShowIssuerLogoAsync(false, CancellationToken.None))
            .ReturnsAsync(Result.Fail("synthetic failure"));
        using var sut = new SettingsPageViewModel(
            settings.Object,
            brandIconPackService: brandIcons.Object)
        {
            ShowIssuerLogo = false
        };

        await sut.SaveAsync();

        Assert.True(sut.ShowIssuerLogo);
        Assert.Equal(NotificationSeverity.Error, sut.MessageSeverity);
        Assert.DoesNotContain("synthetic", sut.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveAsync_PersistsThemeOutsidePortablePreferences()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var appearance = new Mock<IAppearanceSettingsService>();
        appearance.SetupGet(value => value.ThemePreference).Returns(AppThemePreference.Dark);
        appearance.Setup(value => value.SetThemePreferenceAsync(
                AppThemePreference.Light,
                CancellationToken.None))
            .ReturnsAsync(Result.Ok());
        using var sut = new SettingsPageViewModel(
            settings.Object,
            appearanceSettingsService: appearance.Object);
        sut.SelectedTheme = Assert.Single(
            sut.Themes,
            option => option.Preference == AppThemePreference.Light);

        await sut.SaveAsync();

        appearance.Verify(value => value.SetThemePreferenceAsync(
            AppThemePreference.Light,
            CancellationToken.None), Times.Once);
        Assert.Equal(NotificationSeverity.Success, sut.MessageSeverity);
    }

    [Fact]
    public async Task SaveAsync_WhenThemePersistenceFails_RestoresPersistedTheme()
    {
        var settings = CreateSettings(new AppSettings());
        settings.Setup(value => value.SaveAsync()).ReturnsAsync(Result.Ok());
        var appearance = new Mock<IAppearanceSettingsService>();
        appearance.SetupGet(value => value.ThemePreference).Returns(AppThemePreference.Dark);
        appearance.Setup(value => value.SetThemePreferenceAsync(
                AppThemePreference.Light,
                CancellationToken.None))
            .ReturnsAsync(Result.Fail("synthetic failure"));
        using var sut = new SettingsPageViewModel(
            settings.Object,
            appearanceSettingsService: appearance.Object);
        sut.SelectedTheme = Assert.Single(
            sut.Themes,
            option => option.Preference == AppThemePreference.Light);

        await sut.SaveAsync();

        Assert.Equal(AppThemePreference.Dark, sut.SelectedTheme?.Preference);
        Assert.Equal(NotificationSeverity.Error, sut.MessageSeverity);
        Assert.DoesNotContain("synthetic", sut.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpenLogFolderAsync_UsesActiveLocaleForCompleteSuccessNotice()
    {
        var paths = new Mock<IPlatformApplicationPaths>();
        paths.SetupGet(value => value.LogDirectory).Returns(@"C:\synthetic\logs");
        var launcher = new Mock<IPlatformFolderLauncher>();
        launcher.Setup(value => value.OpenFolderAsync(
                @"C:\synthetic\logs",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        var localization = new Mock<IAvaloniaLocalizationService>();
        localization.Setup(value => value.GetString(AvaloniaStringKeys.LogFolderOpened))
            .Returns("Protokollordner geöffnet.");
        using var sut = new SettingsPageViewModel(
            CreateSettings(new AppSettings()).Object,
            localization.Object,
            paths.Object,
            launcher.Object);

        await sut.OpenLogFolderAsync();

        Assert.Equal("Protokollordner geöffnet.", sut.LogFolderMessage);
        Assert.Equal(NotificationSeverity.Success, sut.LogFolderMessageSeverity);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task OpenLogFolderAsync_FailureNotice_RemainsScopedToInfoTab()
    {
        var paths = new Mock<IPlatformApplicationPaths>();
        paths.SetupGet(value => value.LogDirectory).Returns(@"C:\synthetic\logs");
        var launcher = new Mock<IPlatformFolderLauncher>();
        launcher.Setup(value => value.OpenFolderAsync(
                @"C:\synthetic\logs",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail("synthetic failure"));
        using var sut = new SettingsPageViewModel(
            CreateSettings(new AppSettings()).Object,
            applicationPaths: paths.Object,
            folderLauncher: launcher.Object);

        await sut.OpenLogFolderAsync();

        Assert.False(string.IsNullOrWhiteSpace(sut.LogFolderMessage));
        Assert.Equal(NotificationSeverity.Error, sut.LogFolderMessageSeverity);
        Assert.Empty(sut.Message);
    }

    [Fact]
    public async Task ChangedPreference_IsSavedAutomatically()
    {
        var current = new AppSettings { LockOnMinimize = true };
        var settings = CreateSettings(current);
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        settings.Setup(value => value.SaveAsync()).Returns(() =>
        {
            saved.TrySetResult();
            return Task.FromResult(Result.Ok());
        });
        using var sut = new SettingsPageViewModel(
            settings.Object,
            autoSaveDelay: TimeSpan.Zero);

        sut.LockOnMinimize = false;
        await saved.Task.WaitAsync(
            TimeSpan.FromSeconds(1),
            TestContext.Current.CancellationToken);

        Assert.False(current.LockOnMinimize);
        settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    [Fact]
    public async Task RapidPreferenceChanges_ArePersistedAsOneSnapshot()
    {
        var current = new AppSettings();
        var settings = CreateSettings(current);
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        settings.Setup(value => value.SaveAsync()).Returns(() =>
        {
            saved.TrySetResult();
            return Task.FromResult(Result.Ok());
        });
        using var sut = new SettingsPageViewModel(
            settings.Object,
            autoSaveDelay: TimeSpan.FromMilliseconds(25));

        sut.SelectedAutoLock = AutoLock(sut, TimeSpan.FromSeconds(30));
        sut.SelectedClipboardLifetime = ClipboardLifetime(sut, 20);
        sut.OpenExportFileAfterExport = false;
        await saved.Task.WaitAsync(
            TimeSpan.FromSeconds(1),
            TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromSeconds(30), current.IdleTimeout);
        Assert.Equal(20, current.ClearClipboardSeconds);
        Assert.False(current.OpenExportFileAfterExport);
        settings.Verify(value => value.SaveAsync(), Times.Once);
    }

    private static Mock<ISettingsService> CreateSettings(AppSettings current)
    {
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(value => value.Current).Returns(current);
        return settings;
    }

    private static SettingsPageViewModel.AutoLockOption AutoLock(
        SettingsPageViewModel viewModel,
        TimeSpan timeout) =>
        Assert.Single(viewModel.AutoLockOptions, option => option.Timeout == timeout);

    private static SettingsPageViewModel.ClipboardLifetimeOption ClipboardLifetime(
        SettingsPageViewModel viewModel,
        int seconds) =>
        Assert.Single(viewModel.ClipboardLifetimeOptions, option => option.Seconds == seconds);
}
