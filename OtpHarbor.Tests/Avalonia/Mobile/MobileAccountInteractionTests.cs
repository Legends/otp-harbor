using System.Xml.Linq;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed class MobileAccountInteractionTests
{
    [Fact]
    public void AndroidSelections_UseSwitchesInPortableViewsAndNativeSurfaces()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var view = XDocument.Load(Path.Combine(fixtures, "Avalonia", "MobileMainView.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        Assert.Empty(view.Descendants(ui + "CheckBox"));
        foreach (var property in new[] { "ShowNextToken", "ShowIssuerLogo", "AllowScreenshots", "EditorIsFavorite", "IsSelected" })
            Assert.Contains(view.Descendants(ui + "ToggleSwitch"), control =>
                control.Attribute("IsChecked")?.Value == $"{{Binding {property}, Mode=TwoWay}}");
        var review = File.ReadAllText(Path.Combine(fixtures, "Android", "NativeImportReviewRecyclerView.cs"));
        var group = File.ReadAllText(Path.Combine(fixtures, "Android", "NativeGroupAccountPickerRecyclerView.cs"));
        Assert.DoesNotContain("CheckBox", review);
        Assert.DoesNotContain("CheckBox", group);
        Assert.Contains("android.widget.Switch", group);
    }

    [Fact]
    public void PasswordChangeEditor_RevealsThreeFieldsAndUsesSeparateOpenChangeAndCancelActions()
    {
        var view = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia", "MobileMainView.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace controls = "using:TOTP.Avalonia.Shared.Controls";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var panel = Assert.Single(view.Descendants(ui + "Border"),
            value => (string?)value.Attribute(xaml + "Name") == "MasterPasswordChangePanel");
        var reveal = Assert.Single(panel.Descendants(controls + "VerticalReveal"));
        Assert.Equal("{Binding IsMasterPasswordChangeExpanded}", (string?)reveal.Attribute("IsExpanded"));
        Assert.Null(reveal.Attribute("Height"));
        Assert.Null(reveal.Attribute("MaxHeight"));
        Assert.Equal(3, reveal.Descendants(controls + "RevealableSecretInput").Count());
        Assert.Equal("{Binding IsMasterPasswordChangeExpanded}", (string?)reveal.Elements(ui + "StackPanel").Single().Attribute("IsEnabled"));
        var begin = Assert.Single(panel.Descendants(ui + "Button"),
            value => (string?)value.Attribute("Command") == "{Binding BeginMasterPasswordChangeCommand}");
        Assert.Equal("{Binding !IsMasterPasswordChangeExpanded}", (string?)begin.Attribute("IsVisible"));
        var change = Assert.Single(panel.Descendants(ui + "Button"),
            value => (string?)value.Attribute("Command") == "{Binding ChangeMasterPasswordCommand}");
        var cancel = Assert.Single(panel.Descendants(ui + "Button"),
            value => (string?)value.Attribute("Command") == "{Binding CancelMasterPasswordChangeCommand}");
        Assert.Same(change.Parent, cancel.Parent);
        Assert.Equal("*,*", (string?)change.Parent!.Attribute("ColumnDefinitions"));
        Assert.Equal("0", (string?)change.Attribute("Grid.Column"));
        Assert.Equal("1", (string?)cancel.Attribute("Grid.Column"));
        Assert.Equal("{Binding ChangeText}", (string?)change.Elements(controls + "SymbolIconLabel").Single().Attribute("Text"));
        Assert.Equal("{Binding CancelText}", (string?)cancel.Elements(controls + "SymbolIconLabel").Single().Attribute("Text"));
        var code = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia", "MobileMainView.axaml.cs"));
        Assert.Contains("nameof(MobileShellViewModel.IsMasterPasswordChangeExpanded)", code);
        Assert.Contains("input.Conceal();", code);
    }

    [Fact]
    public void ProtectedActions_UseSharedAvailableMethodChooserAndConditionalPasswordFields()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia");
        var view = XDocument.Load(Path.Combine(directory, "MobileMainView.axaml"));
        var selector = XDocument.Load(Path.Combine(directory, "SensitiveAuthenticationSelector.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace views = "using:TOTP.Avalonia.Mobile.Views";
        Assert.Equal(3, view.Descendants(views + "SensitiveAuthenticationSelector").Count());
        foreach (var field in new[] { "AppLockRecoveryPassword", "BiometricRecoveryPassword", "EditorSecretAuthorizationPassword" })
        {
            var input = Assert.Single(view.Descendants().Where(value => value.Name.LocalName == "RevealableSecretInput"), value =>
                (string?)value.Attribute("Text") == "{Binding " + field + ", Mode=TwoWay}");
            Assert.Equal("{Binding IsPasswordAuthorizationSelected}", (string?)input.Attribute("IsVisible"));
        }
        var choices = Assert.Single(selector.Descendants(ui + "ComboBox"));
        Assert.Equal("{Binding AuthenticationMethods}", (string?)choices.Attribute("ItemsSource"));
        Assert.Equal("{Binding SelectedAuthenticationMethod, Mode=TwoWay}", (string?)choices.Attribute("SelectedItem"));
        Assert.Equal("{Binding !IsBusy}", (string?)choices.Attribute("IsEnabled"));
    }

    [Fact]
    public void InitialQuickUnlockOffer_IsOptionalAvailableOnlyAndScrollableInShortViewports()
    {
        var view = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia", "MobileMainView.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace controls = "using:TOTP.Avalonia.Shared.Controls";
        XNamespace views = "using:TOTP.Avalonia.Mobile.Views";
        var offer = Assert.Single(view.Descendants(controls + "DeferredContent"), value =>
            (string?)value.Attribute("IsVisible") == "{Binding IsInitialQuickUnlockOfferVisible}");
        Assert.Single(offer.Descendants(views + "InitialAuthenticationSetupView"));
        var setup = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia", "InitialAuthenticationSetupView.axaml"));
        var scroller = Assert.Single(setup.Descendants(ui + "ScrollViewer"));
        Assert.Equal("Disabled", (string?)scroller.Attribute("HorizontalScrollBarVisibility"));
        Assert.Equal("Auto", (string?)scroller.Attribute("VerticalScrollBarVisibility"));
        var actions = setup.Descendants(ui + "Button").ToArray();
        Assert.Equal(new[] { "{Binding IsBiometricAvailable}", "{Binding IsDeviceCredentialAvailable}", null, null },
            actions.Select(value => (string?)value.Attribute("IsVisible")));
        Assert.Equal("{Binding ChooseInitialMasterPasswordCommand}", (string?)actions[2].Attribute("Command"));
        Assert.Equal("{Binding ChooseInitialNoAppLockCommand}", (string?)actions[3].Attribute("Command"));
    }

    [Fact]
    public void EmptyAccountActions_DeclareLocalizedWrappingLabelsAndSemanticColors()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia");
        var view = XDocument.Load(Path.Combine(directory, "MobileMainView.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var (name, binding, brush) in new[]
        {
            ("AddFirstAccountButton", "{Binding AddAccountText}", "{DynamicResource BrushOnAccent}"),
            ("ScanFirstAccountButton", "{Binding ScanQrText}", "{DynamicResource BrushTextPrimary}"),
            ("ImportFirstAccountButton", "{Binding MigrationImport.Title}", "{DynamicResource BrushTextPrimary}")
        })
        {
            var button = Assert.Single(view.Descendants(ui + "Button"),
                element => (string?)element.Attribute(xaml + "Name") == name);
            var label = Assert.Single(button.Elements(ui + "TextBlock"));
            Assert.Equal(binding, (string?)label.Attribute("Text"));
            Assert.Equal(brush, (string?)label.Attribute("Foreground"));
            Assert.Equal("Wrap", (string?)label.Attribute("TextWrapping"));
        }
    }

    [Fact]
    public void EmptyAccountImportAction_ReusesFileImportAndRemainsReachableInShortViewports()
    {
        var view = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia", "MobileMainView.axaml"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var card = Assert.Single(view.Descendants(ui + "Border"),
            value => (string?)value.Attribute(xaml + "Name") == "FirstAccountOnboardingCard");
        var scroller = Assert.IsType<XElement>(card.Parent);
        Assert.Equal(ui + "ScrollViewer", scroller.Name);
        Assert.Equal("Disabled", (string?)scroller.Attribute("HorizontalScrollBarVisibility"));
        Assert.Equal("Hidden", (string?)scroller.Attribute("VerticalScrollBarVisibility"));
        var actions = card.Descendants(ui + "Button").ToArray();
        Assert.Equal(new[] { "AddFirstAccountButton", "ScanFirstAccountButton", "ImportFirstAccountButton" },
            actions.Select(value => (string?)value.Attribute(xaml + "Name")));
        Assert.Equal("{Binding MigrationImport.FileCommand}", (string?)actions[2].Attribute("Command"));
    }

    [Fact]
    public void IconImport_RestoredViewRetainsTheModalProgressDialogInsteadOfStartupOverlay()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia");
        var view = XDocument.Load(Path.Combine(directory, "MobileMainView.axaml"));
        var code = File.ReadAllText(Path.Combine(directory, "MobileMainView.axaml.cs"));
        XNamespace ui = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var overlay = Assert.Single(view.Descendants(ui + "Grid"),
            element => (string?)element.Attribute(xaml + "Name") == "ImportProgressOverlay");
        Assert.Equal("{Binding IsImportProgressVisible}", (string?)overlay.Attribute("IsVisible"));
        Assert.Equal("{DynamicResource BrushOverlayLight}", (string?)overlay.Attribute("Background"));
        Assert.Single(overlay.Descendants(ui + "ProgressBar"));
        Assert.Contains(overlay.Descendants(ui + "TextBlock"),
            element => (string?)element.Attribute("Text") == "{Binding ImportProgressText}");
        var restoreStart = code.IndexOf("if (_startupViewModel?.IsInitialized == true)", StringComparison.Ordinal);
        Assert.True(restoreStart >= 0);
        var restoreEnd = code.IndexOf("private void StartupViewModelPropertyChanged", restoreStart, StringComparison.Ordinal);
        Assert.True(restoreEnd > restoreStart);
        var restore = code[restoreStart..restoreEnd];
        Assert.Contains("if (IsNativeStartupSplashPending)", restore);
        Assert.Contains("EvaluateStartupTransition();", restore);
        Assert.Contains("StartupLoadingOverlay.IsVisible = false;", restore);
        Assert.Contains("StartupContentRevealRequested?.Invoke", restore);
        Assert.Contains("CompleteStartupTransition(this, EventArgs.Empty);", restore);
    }

    [Fact]
    public void AndroidScrolling_HidesVerticalScrollbarsWithoutDisablingScrolling()
    {
        var fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var app = XDocument.Load(Path.Combine(fixtureRoot, "Avalonia", "MobileStyles.axaml"));
        var view = XDocument.Load(Path.Combine(fixtureRoot, "Avalonia", "MobileMainView.axaml"));
        var accountListSource = File.ReadAllText(Path.Combine(
            fixtureRoot,
            "Android",
            "NativeAccountRecyclerView.cs"));
        var groupListSource = File.ReadAllText(Path.Combine(
            fixtureRoot,
            "Android",
            "NativeAccountGroupRecyclerView.cs"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var globalScrollViewerStyle = app
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "ScrollViewer");
        Assert.Contains(
            globalScrollViewerStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "VerticalScrollBarVisibility"
                && setter.Attribute("Value")?.Value == "Hidden");
        Assert.DoesNotContain(
            view.Descendants().Attributes(),
            attribute => attribute.Name.LocalName.Contains(
                    "VerticalScrollBarVisibility",
                    StringComparison.Ordinal)
                && attribute.Value is "Auto" or "Visible");
        Assert.Contains("VerticalScrollBarEnabled = false", accountListSource);
        Assert.Contains("VerticalScrollBarEnabled = false", groupListSource);
    }

    [Fact]
    public void AndroidActivity_ResizesTheAppViewportAboveTheSoftwareKeyboard()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "MainActivity.cs"));

        Assert.Contains("WindowSoftInputMode = SoftInput.AdjustResize", source);
    }

    [Fact]
    public void AndroidScreenCaptureProtection_FollowsTheRuntimePolicyAcrossTheApp()
    {
        var activitySource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "MainActivity.cs"));
        var scannerSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "LiveQrScannerActivity.cs"));
        var applicationSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "OtpHarborApplication.cs"));

        Assert.Contains(
            "_screenCapturePolicy?.IsScreenCaptureProtectionRequired != false",
            activitySource);
        Assert.Contains("ApplyScreenCapturePolicy();", activitySource);
        Assert.Contains("RunOnUiThread", activitySource);
        Assert.Contains("window.SetFlags(flags, WindowManagerFlags.Secure);", activitySource);
        Assert.Contains("host.IsScreenCaptureProtectionRequired", scannerSource);
        Assert.Contains("Window?.SetFlags(flags, WindowManagerFlags.Secure);", scannerSource);
        Assert.Contains("internal bool IsScreenCaptureProtectionRequired", applicationSource);
    }

    [Fact]
    public void AndroidUnhandledExceptions_AreWrittenToTheSystemLogThroughTheRedactor()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "OtpHarborApplication.cs"));

        Assert.Contains("AndroidEnvironment.UnhandledExceptionRaiser +=", source);
        Assert.Contains("AppDomain.CurrentDomain.UnhandledException +=", source);
        Assert.Contains("SensitiveTextRedactor.Sanitize", source);
        Assert.Contains("\"OtpHarborCrash\"", source);
        Assert.DoesNotContain("Log.Fatal(\n            exception,", source);
    }

    [Fact]
    public void AndroidAutomaticBackupRetention_UsesTheSafDocumentDeleteContract()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "AndroidAutomaticBackupDestinationAdapter.cs"));

        Assert.Contains("DocumentsContract.DeleteDocument(resolver, documentUri)", source);
        Assert.DoesNotContain("resolver.Delete(documentUri", source);
    }

    [Fact]
    public void AndroidAccountSwipe_OpensDeletePromptWithoutQueueingBehindDispatcherWork()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountRowView.cs"));

        Assert.Contains("if (Dispatcher.UIThread.CheckAccess())", source);
        Assert.Contains("_ = action();", source);
        Assert.Contains("BeginDeleteForAccountAsync(_row?.Account)", source);
    }

    [Fact]
    public void AndroidNativeAccountList_DisposalToleratesAnAlreadyDestroyedNativePeer()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountRecyclerView.cs"));

        Assert.Contains("if (_disposed) return;", source);
        Assert.Contains("_disposed = true;", source);
        Assert.DoesNotContain("RemoveOnScrollListener(_scrollListener);", source);
        Assert.DoesNotContain("SetAdapter(null);", source);
    }

    [Fact]
    public void AndroidAccountList_ShowsImmediatelyAndPrewarmsSixHundredIntoAnApplicationCache()
    {
        var recyclerSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountRecyclerView.cs"));
        var rowSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountRowView.cs"));
        var iconSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeBrandIcon.cs"));
        var cacheSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeBrandIconCache.cs"));
        var applicationSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "OtpHarborApplication.cs"));

        Assert.Contains("_adapter.SetListScrolling(scrolling);", recyclerSource);
        Assert.Contains("holder.Row.SetListScrolling(scrolling);", recyclerSource);
        Assert.Contains("Bind(_items[position], _isListScrolling)", recyclerSource);
        Assert.Contains("if (_animating || _row is null || _isListScrolling) return;", rowSource);
        Assert.Contains("if (_brandIcon is null) PrepareBrandIcon();", rowSource);
        Assert.Contains("if (account.ShowNextTokenSlot)", rowSource);
        Assert.Contains("PlaceholderForDigits(_rawCode.Length)", rowSource);
        Assert.Contains("SetFittedTextSize(_displayCode, 22, 16, CodeAvailableWidth);", rowSource);
        Assert.Contains("CompactCode(row.Account.DisplayCode)", rowSource);
        Assert.Contains("CodeColumnWidthDp(Width / _density, 8)", rowSource);
        Assert.Contains("FullIconPrewarmAccountLimit = 640", recyclerSource);
        Assert.Contains("FullIconPrewarmBrandLimit = 40", recyclerSource);
        Assert.Contains("InitialIconPrewarmAccountCount = 640", recyclerSource);
        Assert.Contains("IconPrewarmBatchSize = 100", recyclerSource);
        Assert.Contains("RuntimeIconPrewarmConcurrency = 16", recyclerSource);
        Assert.Contains("RefreshIconPrewarmProfile();", recyclerSource);
        var adapterAttach = recyclerSource.IndexOf("SetAdapter(_adapter);", StringComparison.Ordinal);
        var initialSchedule = recyclerSource.IndexOf("_ = StartInitialIconPrewarm();", StringComparison.Ordinal);
        Assert.True(adapterAttach >= 0);
        Assert.True(initialSchedule > adapterAttach);
        Assert.Contains("if (requestKey == _iconPrewarmRequestKey) return;", recyclerSource);
        Assert.Contains("AddBatch(currentBatch);", recyclerSource);
        Assert.Contains("AddBatch(lookaheadBatch);", recyclerSource);
        Assert.Contains("_hasAccountListScrolled = true;", recyclerSource);
        Assert.Contains("CancelIconPrewarm();", recyclerSource);
        Assert.Contains("Post(ScheduleIconPrewarm);", recyclerSource);
        Assert.Contains("Task.Run(", recyclerSource);
        Assert.Contains("TryGetMaterializedBrand(metadata, out var cached)", recyclerSource);
        Assert.Contains("finally", recyclerSource);
        Assert.Contains("prepared.TrySetResult();", recyclerSource);
        Assert.Contains("owner.HandleIdleScroll();", recyclerSource);
        Assert.Contains("owner.ScheduleIconPrewarm();", recyclerSource);
        Assert.Contains("TryGetMaterializedBrand(account.Brand", rowSource);
        Assert.Contains("allowTemplateCreation: !_isListScrolling", rowSource);
        Assert.Contains("public NativeBrandIcon Clone()", iconSource);
        Assert.Contains("return existing.Template.Clone();", cacheSource);
        Assert.Contains("IconPayloadMatches(existing, brand)", cacheSource);
        Assert.Contains("existing.IconLayers.SequenceEqual(brand.IconLayers)", cacheSource);
        Assert.DoesNotContain("ReferenceEquals(existing.Brand, brand)", cacheSource);
        Assert.Contains("PrewarmRuntimeAsync", recyclerSource);
        Assert.Contains("Parallel.ForEachAsync", recyclerSource);
        Assert.Contains("_initialIconPrewarmLifetime", recyclerSource);
        Assert.Contains("Math.Min(items.Length, InitialIconPrewarmAccountCount)", recyclerSource);
        Assert.Contains("CancelAllIconPrewarm();", recyclerSource);
        Assert.Contains("SetPinnedRuntimeIcons(pinnedBrands)", recyclerSource);
        Assert.DoesNotContain("AttachAdapterAfterPrewarmAsync", recyclerSource);
        Assert.Contains("if (metadata.HasRuntimeIcon)", recyclerSource);
        Assert.Contains("if (account.Brand.HasRuntimeIcon)", rowSource);
        Assert.Contains("var inset = appearance is null ? Dp(9) : 0;", rowSource);
        Assert.Contains(
            "_drawBrandBackground = appearance?.BackgroundMode != BrandIconBackgroundMode.Embedded;",
            rowSource);
        Assert.DoesNotContain("File.ReadAllBytes", cacheSource);
        Assert.DoesNotContain("SHA256.HashData", cacheSource);
        Assert.Contains("load = Task.Run(", cacheSource);
        Assert.Contains("MaximumRuntimeEntries = 640", cacheSource);
        Assert.Contains("MaximumRuntimeBytes = 48L * 1024 * 1024", cacheSource);
        Assert.Contains("_pinnedRuntimeKeys", cacheSource);
        Assert.Contains("!_pinnedRuntimeKeys.Contains(pair.Key)", cacheSource);
        Assert.Contains("RuntimeBrandIconAssetReader.ReadValidatedAsync", cacheSource);
        Assert.Contains("BitmapFactory.DecodeByteArray", cacheSource);
        Assert.DoesNotContain("BitmapFactory.DecodeFile", cacheSource);
        Assert.Contains("RuntimeIconFor(brand) is", cacheSource);
        Assert.Contains("PrepareBrandIcon(bool requireRuntimeIconOnFirstDraw = true)", rowSource);
        Assert.Contains("requireRuntimeIconOnFirstDraw);", rowSource);
        Assert.Contains("if (requireRuntimeIconOnFirstDraw)", cacheSource);
        Assert.Contains(".ConfigureAwait(false)", cacheSource);
        Assert.Contains(".GetAwaiter()", cacheSource);
        Assert.Contains(".GetResult();", cacheSource);
        Assert.Contains("_brandIconCache ??= new NativeBrandIconCache();", applicationSource);
        Assert.Contains("_brandIconCache?.Dispose();", applicationSource);
        Assert.DoesNotContain("_brandIcons.Dispose();", recyclerSource);
        Assert.Contains("revision != Volatile.Read(ref _submitRevision)", recyclerSource);
        Assert.Contains("_adapter.ReplaceAll(CaptureRows());", recyclerSource);
        Assert.Contains(
            "args.PropertyName == nameof(MobileShellViewModel.AccountBrandCatalogRevision)",
            recyclerSource);
        var catalogRefresh = recyclerSource.IndexOf(
            "args.PropertyName == nameof(MobileShellViewModel.AccountBrandCatalogRevision)",
            StringComparison.Ordinal);
        var catalogSubmit = recyclerSource.IndexOf("SubmitRows();", catalogRefresh, StringComparison.Ordinal);
        Assert.True(catalogRefresh >= 0);
        Assert.True(catalogSubmit > catalogRefresh);
        Assert.Contains("HasStableIds = true;", recyclerSource);
        Assert.DoesNotContain("DiffUtil.CalculateDiff", recyclerSource);
    }

    [Fact]
    public void AndroidStartup_KeepsOneAnimatedSurfaceUntilTheInitialContentIsRendered()
    {
        var viewSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        var viewCodeSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml.cs"));
        var recyclerSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountRecyclerView.cs"));
        var applicationSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "OtpHarborApplication.cs"));
        var accountListHostSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "AndroidAccountListHost.cs"));
        var accountGroupStripHostSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "AndroidAccountGroupStripHost.cs"));

        Assert.Contains("x:Name=\"StartupLoadingOverlay\"", viewSource);
        Assert.Contains("Classes=\"startup-loading-logo\"", viewSource);
        Assert.Contains("Classes=\"startup-loading-orbit\"", viewSource);
        Assert.Contains("RotateTransform.Angle", viewSource);
        Assert.DoesNotContain("ScaleTransform.ScaleX", viewSource);
        Assert.Contains("avares://TOTP.UI.Avalonia.Mobile/Assets/app-1024.png", viewSource);
        Assert.Contains("IterationCount=\"Infinite\"", viewSource);
        Assert.Contains("<DoubleTransition", viewSource);
        Assert.DoesNotContain("IsVisible=\"{Binding IsStartingVisible}\"", viewSource);
        Assert.Contains("viewModel.IsBusy", viewCodeSource);
        Assert.Contains("viewModel.IsInitialAccountLoadComplete", viewCodeSource);
        Assert.Contains("nameof(MobileShellViewModel.IsInitialQuickUnlockOfferVisible)", viewCodeSource);
        Assert.Contains("IsInitialQuickUnlockOfferVisible: false", viewCodeSource);
        Assert.Contains("if (viewModel.IsInitialQuickUnlockOfferVisible || !viewModel.IsAccountListVisible) return true;", viewCodeSource);
        Assert.True(viewCodeSource.IndexOf("if (viewModel.IsInitialQuickUnlockOfferVisible || !viewModel.IsAccountListVisible) return true;", StringComparison.Ordinal)
            < viewCodeSource.IndexOf("if (!viewModel.IsInitialAccountLoadComplete) return false;", StringComparison.Ordinal));
        Assert.Contains(
            "return !_usesNativeAccountList || !viewModel.HasAccounts",
            viewCodeSource);
        Assert.Contains(
            "|| !viewModel.IsNativeAccountListVisible || _nativeAccountListRendered;",
            viewCodeSource);
        Assert.Contains("!CanCompleteStartupTransition()", viewCodeSource);
        Assert.Contains("BeginAccountReloadTransitionIfNeeded", viewCodeSource);
        Assert.Contains("IsInitialAccountLoadComplete: false", viewCodeSource);
        Assert.Contains("NotifyNativeAccountListRendered", viewCodeSource);
        Assert.Contains("StartupContentRevealRequested?.Invoke", viewCodeSource);
        Assert.Contains("StartupTransitionCompleted?.Invoke", viewCodeSource);
        Assert.True(
            viewCodeSource.IndexOf("StartupContentRevealRequested?.Invoke", StringComparison.Ordinal)
            < viewCodeSource.IndexOf("StartupLoadingOverlay.Opacity = 0", StringComparison.Ordinal));
        Assert.Contains("protected override void OnLayout", recyclerSource);
        Assert.Contains("_adapter.ItemCount != _viewModel.Accounts.Count", recyclerSource);
        Assert.Contains("ChildCount == 0", recyclerSource);
        Assert.Contains("_accountListRendered();", recyclerSource);
        Assert.Contains("view.NotifyNativeAccountListRendered", applicationSource);
        Assert.Contains("view.StartupContentRevealRequested +=", applicationSource);
        Assert.Contains("accountList.Alpha = 1f", accountListHostSource);
        Assert.Contains("groupStrip.Alpha = 1f", accountGroupStripHostSource);
        Assert.DoesNotContain("SetDuration", accountListHostSource);
        Assert.DoesNotContain("SetDuration", accountGroupStripHostSource);
    }

    [Fact]
    public void AndroidQrScanner_OffersALocalImageWithoutDelayingTheLiveCamera()
    {
        var activitySource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "LiveQrScannerActivity.cs"));
        var scannerSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "AndroidQrScanner.cs"));
        var mainViewSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));

        Assert.Contains("StartCamera();", activitySource);
        Assert.Contains("Intent.ActionOpenDocument", activitySource);
        Assert.Contains("intent.SetType(\"image/*\")", activitySource);
        Assert.Contains("MaximumEncodedImageBytes", activitySource);
        Assert.Contains("MaximumDecodedImageDimension", activitySource);
        Assert.Contains("Array.Clear(encoded);", activitySource);
        Assert.Contains("Array.Clear(luminance);", activitySource);
        Assert.Contains("RunOnUiThread(() => Complete(payload, null));", activitySource);
        Assert.Contains("RunOnUiThread(ShowImageScanFailure);", activitySource);
        Assert.Contains("MobileStringKeys.UploadQrImage", scannerSource);
        Assert.DoesNotContain("RequestPermissions([Manifest.Permission.Read", activitySource);
        Assert.Contains("IsQrImportResolutionVisible", mainViewSource);
        Assert.Contains("SkipAllQrConflictsCommand", mainViewSource);
        Assert.Contains("ReplaceAllQrConflictsCommand", mainViewSource);
        Assert.Contains("KeepBothAllQrConflictsCommand", mainViewSource);
        Assert.Contains("CancelQrImportResolutionCommand", mainViewSource);
        Assert.Contains("Content=\"{Binding ImportCancelText}\"", mainViewSource);
        Assert.Contains("IsQrImportResultVisible", mainViewSource);
        Assert.Contains("DismissQrImportResultCommand", mainViewSource);
    }

    [Fact]
    public void AndroidGroupStrip_RedrawsRegularGroupsWithAnOpaqueStableBackground()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountGroupRecyclerView.cs"));

        Assert.Contains(
            ": BlendOver(_groupColor, palette.WindowBackground, 52);",
            source);
        Assert.Contains("Color WindowBackground", source);
        Assert.DoesNotContain(": WithAlpha(_groupColor, 52);", source);
    }

    [Fact]
    public void AndroidGroupStrip_RebindsTheCompleteSmallDataSetAfterGroupChanges()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeAccountGroupRecyclerView.cs"));

        Assert.Contains("internal void Submit(NativeAccountGroupRow[] items)", source);
        Assert.Equal(2, source.Split("NotifyDataSetChanged();").Length - 1);
        Assert.DoesNotContain("DiffUtil.CalculateDiff", source);
        Assert.DoesNotContain("GroupDiffCallback", source);
    }

    [Fact]
    public void MobileIconPicker_AppliesAvaloniaInputPaneOcclusionToItsOverlay()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml.cs"));

        Assert.Contains("inputPane.StateChanged += InputPaneStateChanged", source);
        Assert.Contains("state == InputPaneState.Open", source);
        Assert.Contains("Math.Max(0, occludedRect.Height)", source);
        Assert.Contains("AccountBrandIconPickerModalOverlay.Margin", source);
    }

    [Fact]
    public void AndroidDeleteConfirmation_KeepsTheNativeAccountListBehindANativeDialog()
    {
        var viewSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml.cs"));
        var dialogSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "NativeDeleteConfirmationDialog.cs"));
        var applicationSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Android",
            "OtpHarborApplication.cs"));

        Assert.Contains("AccountList.IsVisible = false", viewSource);
        Assert.Contains("viewModel.IsSharedDeleteConfirmationVisible", viewSource);
        Assert.Contains("viewModel.UseNativeDeleteConfirmation()", applicationSource);
        Assert.Contains("new AlertDialog.Builder", dialogSource);
        Assert.Contains("builder.SetView(CreateContent())", dialogSource);
        Assert.Contains("CreateRoundedBackground", dialogSource);
        Assert.Contains("BrandLogoView", dialogSource);
        Assert.Contains("MaterializeBrand(account.Brand)", dialogSource);
        Assert.Contains("DeleteWarningText", dialogSource);
        Assert.Contains("warningIcon.SetScaleType", dialogSource);
        Assert.Contains("SetTextSize(ComplexUnitType.Sp, 13)", dialogSource);
        Assert.Contains("window.SetLayout(width", dialogSource);
        Assert.Contains("content.SetPadding(Dp(22)", dialogSource);
        Assert.Contains("Color.ParseColor(\"#B42318\")", dialogSource);
        Assert.Contains("ConfirmDeleteAsync()", dialogSource);
        Assert.Contains("CancelDeleteAsync()", dialogSource);

        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        var deleteOverlay = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute("IsVisible")?.Value ==
                "{Binding IsSharedDeleteConfirmationVisible}");
        Assert.Equal("101", deleteOverlay.Attribute("Panel.ZIndex")?.Value);
    }

    [Fact]
    public void OnboardingSlides_UseFullScreenArtworkWithLocalizedOverlayControls()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var slides = new[]
        {
            (Visibility: "{Binding IsOnboardingAddAccountsVisible}", Title: "{Binding OnboardingAddAccountsTitleText}", Artwork: "{DynamicResource MobileOnboardingAddAccountsArtwork}"),
            (Visibility: "{Binding IsOnboardingMoveAccountsVisible}", Title: "{Binding OnboardingMoveAccountsTitleText}", Artwork: "{DynamicResource MobileOnboardingMoveAccountsArtwork}"),
            (Visibility: "{Binding IsOnboardingOrganizeAccountsVisible}", Title: "{Binding OnboardingOrganizeAccountsTitleText}", Artwork: "{DynamicResource MobileOnboardingOrganizeAccountsArtwork}"),
            (Visibility: "{Binding IsOnboardingIconPackVisible}", Title: "{Binding OnboardingIconPackTitleText}", Artwork: "{DynamicResource MobileOnboardingIconPackArtwork}"),
            (Visibility: "{Binding IsOnboardingQuickUnlockVisible}", Title: "{Binding OnboardingQuickUnlockTitleText}", Artwork: "{DynamicResource MobileOnboardingQuickUnlockArtwork}")
        };

        var overlay = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "MobileOnboardingOverlay");
        Assert.Equal("3", overlay.Attribute("Grid.RowSpan")?.Value);

        foreach (var expected in slides)
        {
            var image = overlay
                .Descendants(avalonia + "Image")
                .Single(element => element.Attribute("IsVisible")?.Value == expected.Visibility);
            Assert.Equal(expected.Artwork, image.Attribute("Source")?.Value);
            Assert.Equal("UniformToFill", image.Attribute("Stretch")?.Value);

            var textPanel = overlay
                .Descendants(avalonia + "StackPanel")
                .Single(element => element.Attribute("IsVisible")?.Value == expected.Visibility);
            var intent = Assert.Single(
                textPanel.Descendants(avalonia + "TextBlock"),
                element => element.Attribute("Text")?.Value == expected.Title);
            Assert.Equal(
                "{DynamicResource BrushMobileOnboardingForeground}",
                intent.Attribute("Foreground")?.Value);
        }

        var skipButton = overlay
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "SkipOnboardingButton");
        Assert.Equal("{Binding FinishOnboardingCommand}", skipButton.Attribute("Command")?.Value);
        Assert.Equal("{Binding IsFirstOnboardingSlide}", skipButton.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding OnboardingSkipText}", skipButton.Attribute("Content")?.Value);
        Assert.Equal("mobile-onboarding-action", skipButton.Attribute("Classes")?.Value);
        Assert.Equal("0", skipButton.Attribute("Grid.Column")?.Value);

        var actionStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "Button.mobile-onboarding-action");
        var actionSetters = actionStyle
            .Elements(avalonia + "Setter")
            .ToDictionary(
                element => element.Attribute("Property")?.Value ?? string.Empty,
                element => element.Attribute("Value")?.Value ?? string.Empty);
        Assert.Equal("Transparent", actionSetters["Background"]);
        Assert.Equal("1", actionSetters["BorderThickness"]);
        Assert.Equal(
            "{DynamicResource BrushMobileOnboardingAccentText}",
            actionSetters["BorderBrush"]);
        Assert.Equal(
            "{DynamicResource BrushMobileOnboardingAccentText}",
            actionSetters["Foreground"]);
        Assert.Equal("Center", actionSetters["VerticalContentAlignment"]);

        var actionTemplate = actionStyle
            .Elements(avalonia + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Template")
            .Descendants(avalonia + "ControlTemplate")
            .Single();
        var actionContent = actionTemplate
            .Descendants(avalonia + "ContentPresenter")
            .Single();
        Assert.Equal("OnboardingButtonContent", actionContent.Attribute("Name")?.Value);
        Assert.Equal(
            "{TemplateBinding VerticalContentAlignment}",
            actionContent.Attribute("VerticalContentAlignment")?.Value);
        Assert.Equal(
            "{TemplateBinding Foreground}",
            actionContent.Attribute("TextElement.Foreground")?.Value);
        Assert.DoesNotContain(
            actionTemplate.Descendants(),
            element => element.Attribute("Name")?.Value is "PART_Border" or "PART_ContentPresenter");

        var pressedStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "Button.mobile-onboarding-action:pressed");
        var pressedSetters = pressedStyle
            .Elements(avalonia + "Setter")
            .ToDictionary(
                element => element.Attribute("Property")?.Value ?? string.Empty,
                element => element.Attribute("Value")?.Value ?? string.Empty);
        Assert.Equal("Transparent", pressedSetters["Background"]);
        Assert.Equal(actionSetters["BorderBrush"], pressedSetters["BorderBrush"]);
        Assert.Equal(actionSetters["Foreground"], pressedSetters["Foreground"]);

        var navigation = Assert.IsType<XElement>(skipButton.Parent);
        Assert.Equal("Auto,*,Auto", navigation.Attribute("ColumnDefinitions")?.Value);
        Assert.All(
            navigation.Elements(avalonia + "Button"),
            button => Assert.Equal("mobile-onboarding-action", button.Attribute("Classes")?.Value));
        var navigationButtons = navigation.Elements(avalonia + "Button").ToArray();
        foreach (var expected in new[]
                 {
                     (Command: "{Binding PreviousOnboardingCommand}", Visibility: "{Binding !IsFirstOnboardingSlide}"),
                     (Command: "{Binding NextOnboardingCommand}", Visibility: "{Binding !IsLastOnboardingSlide}"),
                     (Command: "{Binding FinishOnboardingCommand}", Visibility: "{Binding IsLastOnboardingSlide}")
                 })
        {
            var button = navigationButtons.Single(
                element => element.Attribute("Command")?.Value == expected.Command
                    && element.Attribute("IsVisible")?.Value == expected.Visibility);
            Assert.Equal("mobile-onboarding-action", button.Attribute("Classes")?.Value);
        }

        var contentPanel = Assert.IsType<XElement>(
            overlay.Descendants(avalonia + "Border").Single());
        Assert.Equal(
            "{DynamicResource BrushMobileOnboardingPanel}",
            contentPanel.Attribute("Background")?.Value);
    }

    [Fact]
    public void ImportedIconRemoval_UsesDeleteSymbol()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var removeButton = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Command")?.Value == "{Binding ResetBrandIconsCommand}");
        var label = removeButton
            .Descendants()
            .Single(element => element.Name.LocalName == "SymbolIconLabel");

        Assert.Equal("Delete", label.Attribute("Kind")?.Value);
    }

    [Fact]
    public void AppHeader_UsesOtpHarborLogoInsteadOfLockSymbol()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var header = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "MobileAppHeader");
        var logo = header
            .Descendants(avalonia + "Image")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "MobileAppLogo");
        var headerContent = Assert.Single(header.Elements(avalonia + "Grid"));

        Assert.Equal(
            "avares://TOTP.UI.Avalonia.Shared/Assets/Biometric/otp-harbor-mark.png",
            logo.Attribute("Source")?.Value);
        Assert.Equal("48", headerContent.Attribute("MinHeight")?.Value);
        Assert.DoesNotContain(
            header.Elements(),
            element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Grid.Column")?.Value == "0");
    }

    [Fact]
    public void AccountEditor_AdvancedOptionsOwnFavoriteAndBrandIconControls()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace controls = "using:TOTP.Avalonia.Shared.Controls";

        var advanced = document
            .Descendants(avalonia + "Expander")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountAdvancedOptions");

        Assert.Equal(
            "{Binding Bounds.Width, ElementName=AccountIssuerBox}",
            advanced.Attribute("Width")?.Value);
        Assert.Equal("Left", advanced.Attribute("HorizontalAlignment")?.Value);
        Assert.Contains(
            advanced.Descendants(avalonia + "ToggleSwitch"),
            control => control.Attribute("IsChecked")?.Value
                == "{Binding EditorIsFavorite, Mode=TwoWay}");
        var brandIconPicker = advanced
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountBrandIconPickerButton");
        Assert.Equal("account-brand-icon-picker", brandIconPicker.Attribute("Classes")?.Value);
        Assert.Equal(
            "{Binding OpenAccountBrandIconPickerCommand}",
            brandIconPicker.Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding HasSearchableBrandIcons}",
            brandIconPicker.Attribute("IsVisible")?.Value);
        Assert.Equal("Stretch", brandIconPicker.Attribute("HorizontalAlignment")?.Value);
        Assert.Null(brandIconPicker.Attribute("Width"));
        var periodInput = advanced
            .Descendants(avalonia + "NumericUpDown")
            .Single(control => control.Attribute("Classes")?.Value == "mobile-period");
        Assert.Null(periodInput.Attribute("Width"));
        var customIconButton = advanced
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountCustomIconButton");
        Assert.Equal(
            "{Binding ImportCustomIconCommand}",
            customIconButton.Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding HasNoInstalledBrandIconPack}",
            customIconButton.Attribute("IsVisible")?.Value);
        var noPackCallout = advanced
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "NoBrandIconPackCallout");
        Assert.Equal(
            "{Binding HasNoInstalledBrandIconPack}",
            noPackCallout.Attribute("IsVisible")?.Value);
        Assert.Contains(
            noPackCallout.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value
                == "{Binding NoBrandIconPackInstalledText}");
        Assert.Contains(
            noPackCallout.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value
                == "{Binding NoBrandIconPackInstructionsText}");
        Assert.DoesNotContain(
            advanced.Descendants(),
            element => element.Name.LocalName == "SearchableComboBox");
        var brandIconPickerButtonStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value
                == "Button.account-brand-icon-picker");
        Assert.Contains(
            brandIconPickerButtonStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Padding"
                && setter.Attribute("Value")?.Value == "12,8");
        Assert.DoesNotContain(
            advanced.Descendants(avalonia + "TextBlock"),
            control => control.Attribute("Text")?.Value == "{Binding OrText}");
        Assert.Contains(
            advanced.Descendants(avalonia + "TextBlock"),
            control => control.Attribute("Text")?.Value
                == "{Binding SelectedEditorCustomIconFileName}");
        Assert.Equal(
            2,
            advanced.Descendants(avalonia + "Border")
                .Count(border => border.Attribute("Height")?.Value == "1"
                    && border.Attribute("Background")?.Value
                        == "{DynamicResource BrushBorder}"));

        var editorHeader = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "MobileAccountEditorHeader");
        Assert.DoesNotContain(editorHeader.Ancestors(), element => element.Name == avalonia + "ScrollViewer");
        Assert.Equal("{DynamicResource BrushWindowBackground}", editorHeader.Attribute("Background")?.Value);
        var saveButton = editorHeader
            .Descendants(avalonia + "Button")
            .Single(button => button.Attribute("Command")?.Value == "{Binding SaveAccountCommand}");
        var cancelButton = editorHeader
            .Descendants(avalonia + "Button")
            .Single(button => button.Attribute("Command")?.Value == "{Binding CancelEditCommand}");
        Assert.Contains(
            saveButton.Descendants(),
            icon => icon.Name.LocalName == "SymbolIcon"
                && icon.Attribute("Kind")?.Value == "Check"
                && icon.Attribute("Foreground")?.Value == "{DynamicResource BrushSuccess}");
        Assert.Contains(
            cancelButton.Descendants(),
            icon => icon.Name.LocalName == "SymbolIcon"
                && icon.Attribute("Kind")?.Value == "Close"
                && icon.Attribute("Foreground")?.Value == "{DynamicResource BrushDanger}");
        Assert.Single(
            document.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value == "{Binding SaveAccountCommand}");

        var exitModal = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountEditorExitModalOverlay");
        Assert.Equal(
            "{Binding IsAccountEditorExitConfirmationVisible}",
            exitModal.Attribute("IsVisible")?.Value);
        Assert.Contains(
            exitModal.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value
                == "{Binding SaveAccountAndNavigateBackCommand}");
        Assert.Contains(
            exitModal.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value
                == "{Binding DiscardAccountChangesCommand}");

        var brandIconModal = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountBrandIconPickerModalOverlay");
        Assert.Equal("3", brandIconModal.Attribute("Grid.RowSpan")?.Value);
        Assert.Equal("104", brandIconModal.Attribute("Panel.ZIndex")?.Value);
        Assert.Equal(
            "{Binding IsAccountBrandIconPickerVisible}",
            brandIconModal.Attribute("IsVisible")?.Value);
        Assert.Empty(brandIconModal.Ancestors(avalonia + "Popup"));
        var modalSurface = Assert.Single(brandIconModal.Elements(avalonia + "Border"));
        Assert.Equal("520", modalSurface.Attribute("MaxWidth")?.Value);
        Assert.Equal("620", modalSurface.Attribute("MaxHeight")?.Value);
        Assert.Equal("Top", modalSurface.Attribute("VerticalAlignment")?.Value);
        var modalLayout = Assert.Single(modalSurface.Elements(avalonia + "Grid"));
        Assert.Equal("Auto,Auto,*", modalLayout.Attribute("RowDefinitions")?.Value);
        var modalSearch = brandIconModal
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountBrandIconSearchBox");
        Assert.Equal(
            "{Binding AccountBrandIconSearchText, Mode=TwoWay}",
            modalSearch.Attribute("Text")?.Value);
        Assert.Equal(
            "{Binding HasSearchableBrandIcons}",
            modalSearch.Parent?.Attribute("IsVisible")?.Value);
        Assert.Null(modalSearch.Attribute("IsFocused"));
        var clearSearchButton = brandIconModal
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountBrandIconClearSearchButton");
        Assert.Equal("False", clearSearchButton.Attribute("Focusable")?.Value);
        Assert.Equal("Center", clearSearchButton.Attribute("HorizontalContentAlignment")?.Value);
        Assert.Equal("Center", clearSearchButton.Attribute("VerticalContentAlignment")?.Value);
        Assert.Equal("0", clearSearchButton.Attribute("Padding")?.Value);
        var clearSearchIcon = Assert.Single(
            clearSearchButton.Elements(controls + "SymbolIcon"));
        Assert.Equal("Close", clearSearchIcon.Attribute("Kind")?.Value);
        Assert.Null(clearSearchIcon.Attribute("IconSize"));
        Assert.DoesNotContain(
            brandIconModal.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value
                == "{Binding NoBrandIconPackInstalledText}");
        var resultsScroller = brandIconModal
            .Descendants(avalonia + "ListBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "AccountBrandIconResultsScroller");
        Assert.Equal(
            "Hidden",
            resultsScroller.Attribute("ScrollViewer.VerticalScrollBarVisibility")?.Value);
        Assert.Equal(
            "{Binding AccountBrandIconResultsMaxHeight}",
            resultsScroller.Parent?.Attribute("MaxHeight")?.Value);
        Assert.Single(resultsScroller.Descendants(avalonia + "VirtualizingStackPanel"));
        var resultItemStyles = resultsScroller
            .Descendants(avalonia + "Style")
            .Where(style => style.Attribute("Selector")?.Value?.StartsWith(
                "ListBoxItem",
                StringComparison.Ordinal) == true)
            .ToArray();
        var neutralResultItemStyle = resultItemStyles.Single(style =>
            style.Attribute("Selector")?.Value == "ListBoxItem");
        Assert.Single(
            neutralResultItemStyle.Descendants(avalonia + "ControlTemplate"));
        Assert.Contains(
            resultItemStyles,
            style => style.Attribute("Selector")?.Value == "ListBoxItem:selected"
                && style.Elements(avalonia + "Setter").Any(setter =>
                    setter.Attribute("Property")?.Value == "Background"
                    && setter.Attribute("Value")?.Value == "Transparent"));
        Assert.Contains(
            resultItemStyles,
            style => style.Attribute("Selector")?.Value == "ListBoxItem:pressed"
                && style.Elements(avalonia + "Setter").Any(setter =>
                    setter.Attribute("Property")?.Value == "Background"
                    && setter.Attribute("Value")?.Value == "Transparent"));
        var brandChoice = Assert.Single(
            resultsScroller.Descendants(avalonia + "Button"),
            button => button.Attribute("Classes")?.Value == "brand-icon-choice");
        Assert.Equal(
            "{Binding IsBrandEntry}",
            brandChoice.Attribute("Classes.brand-entry")?.Value);
        Assert.Equal(
            "{Binding IsPickerAction}",
            brandChoice.Attribute("Classes.picker-action")?.Value);
        Assert.Equal(
            "Center",
            brandChoice
                .Descendants(avalonia + "TextBlock")
                .Single()
                .Attribute("VerticalAlignment")?.Value);
        var brandChoiceStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value
                == "Button.brand-icon-choice");
        Assert.Single(brandChoiceStyle.Descendants(avalonia + "ControlTemplate"));
        var pressedChoiceStyles = document
            .Descendants(avalonia + "Style")
            .Where(style => style.Attribute("Selector")?.Value is
                "Button.brand-icon-choice.picker-action:pressed"
                or "Button.brand-icon-choice.brand-entry:pressed")
            .ToArray();
        Assert.Equal(2, pressedChoiceStyles.Length);
        Assert.DoesNotContain(
            pressedChoiceStyles.SelectMany(style => style.Elements(avalonia + "Setter")),
            setter => setter.Attribute("Value")?.Value
                == "{DynamicResource BrushSurfacePressed}");
        Assert.DoesNotContain(
            brandIconModal.Descendants(avalonia + "ItemsControl"),
            element => element.Attribute("ItemsSource")?.Value
                == "{Binding FilteredEditorBrandIconOptions}");
        Assert.DoesNotContain(
            brandIconModal.Descendants(avalonia + "Button"),
            button => button.Attribute("Content")?.Value == "{Binding CancelText}");
    }

    [Fact]
    public void Settings_UsesCategoryPagesWithLanguagePickerAndMiscLogging()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var categories = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsSettingsCategoryListVisible}");
        var categoryButtons = categories.Elements(avalonia + "Button").ToArray();
        Assert.Equal(7, categoryButtons.Length);
        Assert.Equal(
            ["Palette", "ImageStack", "Vault", "BackupRestore", "Diagnostics", "Help", "Information"],
            categoryButtons.Select(button => button
                .Descendants()
                .Single(element => element.Name.LocalName == "SymbolIcon")
                .Attribute("Kind")?.Value));
        Assert.Equal(
            "{Binding ShowInfoSettingsCommand}",
            categoryButtons[^1].Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding ShowFaqSettingsCommand}",
            categoryButtons[^2].Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding ShowMiscSettingsCommand}",
            categoryButtons[^3].Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding ShowBackupSettingsCommand}",
            categoryButtons[^4].Attribute("Command")?.Value);

        var info = document.Descendants(avalonia + "Border").Single(element =>
            element.Attribute("IsVisible")?.Value == "{Binding IsInfoSettingsVisible}");
        Assert.DoesNotContain(info.Descendants(), element => element.Name.LocalName == "StorageLocationsPanel");
        var supportStorage = document.Descendants(avalonia + "Border").Single(element =>
            (string?)element.Attribute(xaml + "Name") == "SupportStorageLocationsPanel");
        Assert.Equal("{Binding IsMiscSettingsVisible}", (string?)supportStorage.Attribute("IsVisible"));
        Assert.Equal("card", (string?)supportStorage.Attribute("Classes"));
        var storagePanel = Assert.Single(supportStorage.Descendants(), element => element.Name.LocalName == "StorageLocationsPanel");
        Assert.Equal("{Binding StorageLocations}", storagePanel.Attribute("DataContext")?.Value);

        var appearance = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsAppearanceSettingsVisible}");
        var languagePicker = Assert.Single(appearance.Descendants(avalonia + "ComboBox"));
        Assert.Equal("{Binding Languages}", languagePicker.Attribute("ItemsSource")?.Value);
        Assert.Equal(
            "{Binding SelectedLanguage, Mode=TwoWay}",
            languagePicker.Attribute("SelectedItem")?.Value);
        Assert.Equal("88", languagePicker.Attribute("Width")?.Value);
        XNamespace controls = "using:TOTP.Avalonia.Shared.Controls";
        Assert.Equal(2, languagePicker.Descendants(controls + "LanguageFlagImage").Count());
        Assert.All(
            languagePicker.Descendants(controls + "LanguageFlagImage"),
            image =>
            {
                Assert.Equal("{Binding CultureName}", image.Attribute("CultureName")?.Value);
                Assert.Equal("40", image.Attribute("Width")?.Value);
                Assert.Equal("30", image.Attribute("Height")?.Value);
            });
        Assert.Contains(
            languagePicker.Descendants(avalonia + "ComboBox.SelectionBoxItemTemplate"),
            _ => true);
        Assert.Contains(
            appearance.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding ThemeText}");
        var appearanceSections = new[]
        {
            "AppearanceLanguageSection",
            "AppearanceThemeSection",
            "AppearanceNextTokenSection",
            "AppearanceIssuerLogoSection"
        }.Select(name => appearance
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute(xaml + "Name")?.Value == name))
            .ToArray();
        Assert.Equal(4, appearanceSections.Length);
        var appearanceDividers = new[]
        {
            "AppearanceLanguageDivider",
            "AppearanceThemeDivider",
            "AppearanceNextTokenDivider"
        }.Select(name => appearance
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value == name))
            .ToArray();
        Assert.All(appearanceDividers, divider =>
        {
            Assert.Equal("1", divider.Attribute("Height")?.Value);
            Assert.Equal("{DynamicResource BrushBorder}", divider.Attribute("Background")?.Value);
        });
        var appearanceIssuerLogo = Assert.Single(
            appearanceSections[^1].Descendants(avalonia + "ToggleSwitch"));
        Assert.Equal("{Binding ShowIssuerLogoText}", appearanceIssuerLogo.Attributes().Single(attribute => attribute.Name.LocalName == "AutomationProperties.Name")?.Value);
        Assert.Equal(
            "{Binding ShowIssuerLogo, Mode=TwoWay}",
            appearanceIssuerLogo.Attribute("IsChecked")?.Value);
        var iconPacks = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsBrandIconSettingsVisible}");
        Assert.Contains(
            iconPacks.Descendants(avalonia + "ToggleSwitch"),
            checkBox => checkBox.Attribute("IsChecked")?.Value
                == "{Binding ShowIssuerLogo, Mode=TwoWay}");

        var security = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsSecuritySettingsVisible}");
        Assert.Equal("12", security.Attribute("Spacing")?.Value);
        Assert.DoesNotContain(
            document.Descendants(avalonia + "Border"),
            element => element.Attribute("IsVisible")?.Value
                == "{Binding IsSecuritySettingsVisible}");
        Assert.DoesNotContain(
            security.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding SecurityText}");
        var securitySectionPanels = new[]
        {
            "AppLockPanel",
            "UnlockMethodPanel"
        }.Select(name => security
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value == name))
            .ToArray();
        Assert.All(
            securitySectionPanels,
            panel => Assert.Equal("1", panel.Attribute("BorderThickness")?.Value));
        Assert.Contains(
            security.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value
                == "{Binding ChangeMasterPasswordCommand}");
        var appLockToggle = security
            .Descendants(avalonia + "Button")
            .Single(button => button.Attribute("Command")?.Value
                == "{Binding ToggleAppLockCommand}");
        Assert.Equal("RevealAppLockConfirmation", appLockToggle.Attribute("Click")?.Value);
        var disableConfirmation = security
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "DisableAppLockConfirmationPanel");
        Assert.Equal("app-lock-confirmation", disableConfirmation.Attribute("Classes")?.Value);
        Assert.Equal(
            "{Binding IsDisableAppLockConfirmationVisible}",
            disableConfirmation.Attributes().Single(attribute =>
                attribute.Name.LocalName == "Classes.revealed").Value);
        Assert.Equal(
            "{DynamicResource BrushWarning}",
            disableConfirmation
                .Descendants(avalonia + "TextBlock")
                .Single(text => text.Attribute("Text")?.Value
                    == "{Binding DisableAppLockWarningText}")
                .Attribute("Foreground")?.Value);
        Assert.Contains(
            disableConfirmation.Descendants(),
            element => element.Attribute(xaml + "Name")?.Value
                == "DisableAppLockPasswordBox");
        var confirmationFadeStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Border.app-lock-confirmation.revealed");
        var confirmationFade = confirmationFadeStyle
            .Descendants(avalonia + "Animation")
            .Single();
        Assert.Equal("0:0:0.22", confirmationFade.Attribute("Duration")?.Value);
        Assert.Equal("CubicEaseOut", confirmationFade.Attribute("Easing")?.Value);
        Assert.Equal("OnlyIfVisible", confirmationFade.Attribute("PlaybackBehavior")?.Value);
        Assert.Equal(
            ["0", "1"],
            confirmationFade
                .Descendants(avalonia + "Setter")
                .Where(setter => setter.Attribute("Property")?.Value == "Opacity")
                .Select(setter => setter.Attribute("Value")?.Value ?? string.Empty)
                .ToArray());
        var unlockConfirmation = security
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "UnlockMethodConfirmationPanel");
        var unlockPrompt = unlockConfirmation
            .Descendants(avalonia + "TextBlock")
            .Single(text => text.Attribute("Text")?.Value
                == "{Binding UnlockMethodPasswordPromptText}");
        Assert.Equal("unlock-method-prompt", unlockPrompt.Attribute("Classes")?.Value);
        Assert.Equal(
            "{Binding IsAppLockReactivationPending}",
            unlockPrompt.Attributes().Single(attribute =>
                attribute.Name.LocalName == "Classes.app-lock-reactivation").Value);
        var mainViewSource = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml.cs"));
        Assert.Contains("RevealAppLockConfirmation", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("DisableAppLockConfirmationPanel", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("UnlockMethodConfirmationPanel", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("ScrollConfirmationIntoView", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("panelBottom <= viewportHeight - bottomMargin", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("BeginConfirmationScrollAnimation", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("Stopwatch.GetElapsedTime", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("UpdatePasswordConfirmationInputPane", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("CalculateInputPaneOverlap", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("RepositionActivePasswordConfirmation", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("DispatcherPriority.Render", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("ClearValue(Layoutable.MarginProperty)", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("baseMargin.Bottom + CalculateInputPaneOverlap()", mainViewSource, StringComparison.Ordinal);
        Assert.DoesNotContain("MobileMainContent.Margin = default", mainViewSource, StringComparison.Ordinal);
        Assert.DoesNotContain("TimeSpan.FromMilliseconds(250)", mainViewSource, StringComparison.Ordinal);

        var misc = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attributes().Any(attribute =>
                attribute.Name.LocalName == "Name" && attribute.Value == "DiagnosticLogSettingsPanel"));
        var report = document.Descendants(avalonia + "Border").Single(element =>
            element.Attributes().Any(attribute => attribute.Name.LocalName == "Name" && attribute.Value == "ProblemReportSettingsPanel"));
        Assert.Same(
            misc.Ancestors().Single(element => element.Attribute(xaml + "Name")?.Value == "SettingsRoot"),
            report.Ancestors().Single(element => element.Attribute(xaml + "Name")?.Value == "SettingsRoot"));
        Assert.Equal("card", report.Attribute("Classes")?.Value);
        Assert.Equal(misc.Attribute("Padding")?.Value, report.Attribute("Padding")?.Value);
        Assert.Equal("{Binding IsMiscSettingsVisible}", misc.Attribute("IsVisible")?.Value);
        Assert.Equal(misc.Attribute("IsVisible")?.Value, report.Attribute("IsVisible")?.Value);
        Assert.Null(report.Attribute("Width"));
        Assert.Null(report.Attribute("Height"));
        Assert.DoesNotContain(misc.Descendants(avalonia + "TextBlock"), text =>
            text.Attribute("Text")?.Value == "{Binding ReportProblemTitleText}");
        Assert.Contains(report.Descendants(avalonia + "TextBlock"), text =>
            text.Attribute("Text")?.Value == "{Binding ReportProblemTitleText}"
            && text.Attribute("TextWrapping")?.Value == "Wrap");
        var loggingPicker = Assert.Single(misc.Descendants(avalonia + "ComboBox"));
        Assert.Equal("{Binding LogLevels}", loggingPicker.Attribute("ItemsSource")?.Value);
        Assert.Equal(
            "{Binding MinimumLogLevel, Mode=TwoWay}",
            loggingPicker.Attribute("SelectedItem")?.Value);

        var imports = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsBackupSettingsVisible}");
        Assert.Null(imports.Attribute("Classes"));
        Assert.DoesNotContain(
            imports.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding ImportSectionText}");
        var migrationPanel = Assert.Single(imports.Descendants(), element => element.Name.LocalName == "AuthenticatorImportPanel");
        Assert.Equal("{Binding MigrationImport}", migrationPanel.Attribute("DataContext")?.Value);
        var diagnosticExport = Assert.Single(
            misc.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value == "{Binding ExportDiagnosticLogCommand}");
        Assert.Equal(
            "{Binding ExportDiagnosticLogCommand}",
            diagnosticExport.Attribute("Command")?.Value);
        var diagnosticLabel = Assert.Single(
            diagnosticExport.Elements(),
            element => element.Name.LocalName == "SymbolIconLabel");
        Assert.Equal("Export", diagnosticLabel.Attribute("Kind")?.Value);
        var diagnosticEmail = Assert.Single(
            misc.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value == "{Binding EmailDiagnosticLogCommand}");
        var diagnosticEmailLabel = Assert.Single(
            diagnosticEmail.Elements(),
            element => element.Name.LocalName == "SymbolIconLabel");
        Assert.Equal("Diagnostics", diagnosticEmailLabel.Attribute("Kind")?.Value);
        var githubReport = Assert.Single(report.Descendants(avalonia + "Button"),
            button => button.Attribute("Command")?.Value == "{Binding ReportOnGitHubCommand}");
        Assert.Equal("wide secondary", githubReport.Attribute("Classes")?.Value);
        Assert.Equal("{Binding ReportOnGitHubText}", Assert.Single(githubReport.Elements()).Attribute("Text")?.Value);
        Assert.Contains(report.Descendants(avalonia + "TextBlock"), text =>
            text.Attribute("Text")?.Value == "{Binding GitHubReportNoticeText}"
            && text.Attribute("TextWrapping")?.Value == "Wrap");
        Assert.Contains(
            misc.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding DiagnosticLogSharingNoticeText}");


        var backup = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsBackupSettingsVisible}");
        Assert.Null(backup.Attribute("Classes"));
        Assert.DoesNotContain(
            backup.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding BackupDescription}");
        var backupExportPanel = backup.Descendants(avalonia + "Border").Single(element =>
            element.Attribute(xaml + "Name")?.Value == "BackupExportPanel");
        Assert.Equal("{Binding BackupSectionText}", backupExportPanel.Descendants(avalonia + "TextBlock").First().Attribute("Text")?.Value);
        Assert.DoesNotContain(backup.Descendants(), element => element.Attribute(xaml + "Name")?.Value == "BackupRestorePanel");
        Assert.DoesNotContain(backup.Descendants(avalonia + "Button"), element => element.Attribute("Command")?.Value == "{Binding ImportBackupCommand}");

        var settingsRoot = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute("Classes")?.Value == "settings-root");
        Assert.Equal("SettingsRoot", settingsRoot.Attribute(xaml + "Name")?.Value);
        Assert.Equal("{Binding IsSettingsVisible}", settingsRoot.Attribute("IsVisible")?.Value);
        var settingsBlend = Assert.Single(
            settingsRoot
                .Elements(avalonia + "StackPanel.Transitions")
                .Descendants(avalonia + "DoubleTransition"));
        Assert.Equal("Opacity", settingsBlend.Attribute("Property")?.Value);
        Assert.Equal("0:0:0.2", settingsBlend.Attribute("Duration")?.Value);
        Assert.Equal("CubicEaseOut", settingsBlend.Attribute("Easing")?.Value);
        Assert.Contains(
            document.Descendants(avalonia + "Style"),
            style => style.Attribute("Selector")?.Value == "StackPanel.settings-root Button.wide");
        Assert.Contains("BlendInSettingsSurface", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("IsSettingsCategoryListVisible", mainViewSource, StringComparison.Ordinal);
        Assert.Contains("IsSettingsCategoryDetailVisible", mainViewSource, StringComparison.Ordinal);
        var categoryStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value
                == "StackPanel.settings-root Button.wide.settings-category");
        Assert.Contains(
            categoryStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value == "{DynamicResource BrushSurface}");
        var categoryBaseStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value == "Button.settings-category");
        Assert.Contains(
            categoryBaseStyle.Descendants(avalonia + "ControlTemplate"),
            template => template.Descendants(avalonia + "Border").Any(border =>
                border.Attribute("Background")?.Value == "{TemplateBinding Background}"));
        var pressedCategoryStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value
                == "StackPanel.settings-root Button.wide.settings-category:pressed");
        Assert.Contains(
            pressedCategoryStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value
                    == "{DynamicResource BrushSettingsCategoryPressed}");
        var app = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileApp.axaml"));
        Assert.Equal("#EDEDED", ThemeResourceColor(
            app,
            "Light",
            "BrushSettingsCategoryPressed"));
        Assert.Equal("#35547F", ThemeResourceColor(
            app,
            "Dark",
            "BrushSettingsCategoryPressed"));

        var faq = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsFaqSettingsVisible}");
        var faqSections = faq
            .Descendants(avalonia + "Expander")
            .Where(section => section.Attribute("Classes")?.Value == "mobile-faq-section")
            .ToArray();
        Assert.Equal(5, faqSections.Length);
        Assert.All(
            faqSections,
            section => Assert.Equal(
                "FaqSectionExpanded",
                section.Attribute("Expanded")?.Value));
        Assert.Equal(
            ["{Binding FaqMasterPasswordRecoveryQuestionText}", "{Binding FaqOlderVaultsQuestionText}",
                "{Binding FaqCreateBackupQuestionText}", "{Binding FaqImportIconPacksQuestionText}", "{Binding FaqImportFormatsQuestionText}"],
            faqSections.Select(section => section
                .Descendants(avalonia + "TextBlock")
                .First()
                .Attribute("Text")?.Value));
        Assert.Equal(
            ["Key", "BackupRestore", "Export", "Folder", "QrCode"],
            faqSections.Select(section => section
                .Element(avalonia + "Expander.Header")!
                .Descendants()
                .Single(element => element.Name.LocalName == "SymbolIcon")
                .Attribute("Kind")?.Value));
        Assert.Equal(
            [
                "https://github.com/Legends/otp-harbor-icon-pack-builder/releases/latest",
                "https://github.com/simple-icons/simple-icons/blob/develop/DISCLAIMER.md",
                "https://github.com/aegis-icons/aegis-icons#disclaimer",
                "https://github.com/homarr-labs/dashboard-icons#legal"
            ],
            faqSections[3]
                .Descendants(avalonia + "HyperlinkButton")
                .Select(link => link.Attribute("NavigateUri")?.Value));
        var iconPackSteps = faqSections[3]
            .Descendants(avalonia + "TextBlock")
            .Where(text => text.Attribute("Text")?.Value is
                "{Binding FaqImportIconPacksStepDownloadText}" or
                "{Binding FaqImportIconPacksStepBuildText}" or
                "{Binding FaqImportIconPacksStepImportText}")
            .ToArray();
        Assert.Equal(3, iconPackSteps.Length);
        Assert.Equal(
            [
                "{Binding FaqImportIconPacksStepDownloadText}",
                "{Binding FaqImportIconPacksStepBuildText}",
                "{Binding FaqImportIconPacksStepImportText}"
            ],
            iconPackSteps.Select(step => step.Attribute("Text")?.Value));
        Assert.Contains(
            faqSections[3].Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value
                == "{Binding FaqImportIconPacksCustomIconTipText}");
        Assert.Contains(
            faqSections[4].Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Text")?.Value
                == "{Binding FaqImportFormatsAegisDescriptionText}");
        Assert.Contains(
            faqSections[4].Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Text")?.Value
                == "{Binding FaqImportFormatsSupportedText}");
        var importFormatSections = faqSections[4]
            .Descendants(avalonia + "Expander")
            .Where(section => section.Attribute("Classes")?.Value == "mobile-faq-subsection")
            .ToArray();
        Assert.Equal(3, importFormatSections.Length);
        Assert.All(
            importFormatSections,
            section => Assert.Equal(
                "FaqImportFormatSectionExpanded",
                section.Attribute("Expanded")?.Value));
        Assert.Equal(
            [
                "{Binding FaqImportFormatsAegisTitleText}",
                "{Binding FaqImportFormatsTwoFasTitleText}",
                "{Binding FaqImportFormatsOtpAuthTitleText}"
            ],
            importFormatSections.Select(section => section
                .Descendants(avalonia + "TextBlock")
                .First()
                .Attribute("Text")?.Value));
        foreach (var state in new[] { "pointerover", "pressed" })
        {
            var stateStyle = document
                .Descendants(avalonia + "Style")
                .Single(style => style.Attribute("Selector")?.Value
                    == $"Expander.mobile-faq-subsection /template/ ToggleButton#ExpanderHeader:{state}");
            Assert.Contains(
                stateStyle.Elements(avalonia + "Setter"),
                setter => setter.Attribute("Property")?.Value == "Background"
                    && setter.Attribute("Value")?.Value == "Transparent");
        }
        Assert.All(
            faqSections,
            section =>
            {
                var card = section.Ancestors(avalonia + "Border").First();
                Assert.Equal(avalonia + "Border", card.Name);
                Assert.Equal("Stretch", card.Attribute("HorizontalAlignment")?.Value);
                Assert.Equal("{DynamicResource BrushFaqHeaderBackground}", card.Attribute("Background")?.Value);
                Assert.Equal("{DynamicResource ElevationCard}", card.Attribute("BoxShadow")?.Value);
                Assert.Null(card.Attribute("BorderBrush"));
                Assert.Equal("Stretch", section.Attribute("HorizontalAlignment")?.Value);
                var content = section.Elements(avalonia + "Border").Single();
                Assert.Equal("{DynamicResource BrushFaqContentBackground}", content.Attribute("Background")?.Value);
                Assert.Null(content.Attribute("BorderBrush"));
            });

        var backToTop = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "SettingsBackToTopButton");
        Assert.Equal("ScrollMainViewToTop", backToTop.Attribute("Click")?.Value);
        Assert.Equal("settings-back-to-top", backToTop.Attribute("Classes")?.Value);
        Assert.Equal("12", backToTop.Attribute("Padding")?.Value);
        var backToTopStyle = document
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value
                == "Button.settings-back-to-top");
        var backToTopSetters = backToTopStyle
            .Elements(avalonia + "Setter")
            .ToDictionary(
                setter => setter.Attribute("Property")?.Value ?? string.Empty,
                setter => setter.Attribute("Value")?.Value ?? string.Empty);
        Assert.Equal("{DynamicResource BrushSurfaceAlternate}", backToTopSetters["Background"]);
        Assert.Equal("{DynamicResource BrushAccent}", backToTopSetters["BorderBrush"]);
        Assert.Equal("{DynamicResource BrushAccent}", backToTopSetters["Foreground"]);
        var backToTopIcon = Assert.Single(backToTop.Descendants(), element =>
            element.Name.LocalName == "SymbolIcon");
        Assert.Equal("22", backToTopIcon.Attribute("IconSize")?.Value);
        Assert.Equal("ArrowUp", backToTopIcon.Attribute("Kind")?.Value);
        Assert.Null(backToTopIcon.Attribute("Opacity"));
    }

    [Fact]
    public void LockScreen_UsesAccessibleFingerprintButtonForBiometricUnlock()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var button = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "FingerprintUnlockButton");

        Assert.Equal("{Binding BiometricUnlockCommand}", button.Attribute("Command")?.Value);
        Assert.Null(button.Attribute("Content"));
        Assert.Contains(
            "BiometricUnlockText",
            button.Attributes().Single(attribute =>
                attribute.Name.LocalName == "AutomationProperties.Name").Value);
        Assert.Equal("92", button.Attribute("Width")?.Value);
        Assert.Equal("primary biometric-unlock", button.Attribute("Classes")?.Value);
        Assert.Equal("1", button.Attribute("Grid.Row")?.Value);
        Assert.Equal("Center", button.Attribute("VerticalAlignment")?.Value);
        var fingerprint = button
            .Descendants()
            .Single(element => element.Name.LocalName == "FingerprintIcon");
        Assert.Equal("72", fingerprint.Attribute("IconSize")?.Value);

        var anchor = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "FingerprintUnlockAnchor");
        Assert.Equal("1", anchor.Attribute("Grid.Row")?.Value);
        Assert.Equal("5*,0,*", anchor.Attribute("RowDefinitions")?.Value);
        Assert.Equal(
            "{Binding IsFingerprintUnlockVisible}",
            anchor.Attribute("IsVisible")?.Value);
        Assert.Same(anchor, button.Parent);

        var artwork = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "MobileLockScreenArtwork");
        Assert.Equal(
            "{DynamicResource BrushBiometricLockScreenArtwork}",
            artwork.Attribute("Background")?.Value);
        Assert.Equal("{Binding IsUnlockVisible}", artwork.Attribute("IsVisible")?.Value);
    }

    [Fact]
    public void LockScreen_DeviceCredentialButtonUsesDedicatedLocalizedTextBinding()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var button = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsDeviceCredentialUnlockVisible}");

        Assert.Equal("{Binding UnlockWithDevicePinText}", button.Attribute("ToolTip.Tip")?.Value);
        Assert.Equal("68", button.Attribute("MinHeight")?.Value);
        Assert.Equal("Stretch", button.Attribute("HorizontalContentAlignment")?.Value);
        Assert.Equal("Center", button.Attribute("VerticalContentAlignment")?.Value);
        var buttonText = button
            .Elements(avalonia + "TextBlock")
            .Single();
        Assert.Equal(
            "{Binding DeviceCredentialUnlockButtonText}",
            buttonText.Attribute("Text")?.Value);
        Assert.Equal("Center", buttonText.Attribute("TextAlignment")?.Value);
        Assert.Equal("Wrap", buttonText.Attribute("TextWrapping")?.Value);
    }

    [Fact]
    public void LongImports_ShowAnIndeterminateProgressOverlay()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var overlay = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding IsImportProgressVisible}");

        Assert.Equal("90", overlay.Attribute("Panel.ZIndex")?.Value);
        Assert.Contains(
            overlay.Descendants(avalonia + "ProgressBar"),
            progress => progress.Attribute("IsIndeterminate")?.Value == "True");
        Assert.Contains(
            overlay.Descendants(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding ImportProgressText}");
    }

    [Fact]
    public void AccountSearch_ClearButtonUsesCenteredVectorIcon()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var searchBox = document
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountSearchBox");
        var clearButton = searchBox.Parent?
            .Elements(avalonia + "Button")
            .Single();

        Assert.NotNull(clearButton);
        Assert.Equal("{Binding ClearSearchCommand}", clearButton.Attribute("Command")?.Value);
        Assert.Equal("False", clearButton.Attribute("Focusable")?.Value);
        Assert.Equal(
            "KeepAccountSearchFocusedAfterClear",
            clearButton.Attribute("Click")?.Value);
        Assert.Equal("Center", clearButton.Attribute("HorizontalContentAlignment")?.Value);
        Assert.Equal("Center", clearButton.Attribute("VerticalContentAlignment")?.Value);
        var closeIcon = clearButton
            .Descendants()
            .Single(element => element.Name.LocalName == "SymbolIcon");
        Assert.Equal("Close", closeIcon.Attribute("Kind")?.Value);
        Assert.Equal("18", closeIcon.Attribute("IconSize")?.Value);
    }

    [Fact]
    public void AccountSearch_HostCanReceiveFocusWhenTheUserTapsOutsideTheSearchBox()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var root = document.Root;
        Assert.NotNull(root);
        Assert.Equal("Root", root.Attribute(xaml + "Name")?.Value);
        Assert.Equal("True", root.Attribute("Focusable")?.Value);

        var searchBox = document
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountSearchBox");
        Assert.NotNull(searchBox);
    }

    [Fact]
    public void AccountList_BuffersVirtualizedRowsForSmoothMobileScrolling()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var accountList = document
            .Descendants(avalonia + "ListBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountList");
        var itemsPanel = accountList
            .Descendants(avalonia + "VirtualizingStackPanel")
            .Single();

        Assert.Equal("1", itemsPanel.Attribute("CacheLength")?.Value);
    }

    [Fact]
    public void MainShell_DefinesCompactPhoneBreakpointsWithoutShrinkingTouchHeight()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var shell = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute("Container.Name")?.Value == "MobileShell");
        Assert.Equal("Width", shell.Attribute("Container.Sizing")?.Value);

        var compactQuery = document
            .Descendants(avalonia + "ContainerQuery")
            .Single(element => element.Attribute("Query")?.Value == "max-width:380");
        Assert.Contains(
            compactQuery.Descendants(avalonia + "Style"),
            style => style.Attribute("Selector")?.Value == "Grid#MobileMainContent");
        var compactActionStyle = compactQuery
            .Descendants(avalonia + "Style")
            .Single(style => style.Attribute("Selector")?.Value == "Button.account-toolbar-action");
        Assert.Contains(
            compactActionStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "MinWidth"
                && setter.Attribute("Value")?.Value == "48");

        var toolbar = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountToolbar");
        Assert.Equal(
            4,
            toolbar.Elements(avalonia + "Button").Count(button =>
                button.Attribute("Classes")?.Value.Contains(
                    "account-toolbar-action",
                    StringComparison.Ordinal) == true));
        var searchPanel = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountSearchPanel");
        Assert.Equal("0,-4,0,8", searchPanel.Attribute("Margin")?.Value);
    }

    [Fact]
    public void AccountRows_ExposeFavoriteActionAndCopyOnRowTap()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var favoriteButton = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountFavoriteButton");
        Assert.Equal("ToggleAccountFavorite", favoriteButton.Attribute("Click")?.Value);
        Assert.Contains(
            "FavoriteActionText",
            favoriteButton.Attributes().Single(attribute =>
                attribute.Name.LocalName == "AutomationProperties.Name").Value);

        var codeDisplay = document
            .Descendants(avalonia + "StackPanel")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountCodeDisplay");
        Assert.Null(codeDisplay.Attribute("Click"));
        var copyConfirmation = codeDisplay
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value.Contains(
                "CopyConfirmation",
                StringComparison.Ordinal) == true);
        Assert.Equal("16", copyConfirmation.Parent?.Attribute("MinHeight")?.Value);
        Assert.Equal("NoWrap", copyConfirmation.Attribute("TextWrapping")?.Value);
        Assert.Null(copyConfirmation.Attribute("IsVisible"));
        Assert.Contains(
            copyConfirmation.Parent!.Elements(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "{Binding DisplayNextCode}"
                && text.Attribute("IsVisible")?.Value == "{Binding HasVisibleNextCode}"
                && text.Attribute("FontSize")?.Value == "15");
        Assert.Contains(
            copyConfirmation.Parent.Elements(avalonia + "TextBlock"),
            text => text.Attribute("Text")?.Value == "•••• ••••"
                && text.Attribute("IsVisible")?.Value == "{Binding ShowNextTokenPlaceholder}"
                && text.Attribute("FontSize")?.Value == "15");

        var countdown = document
            .Descendants(avalonia + "ProgressBar")
            .Single(element => element.Attribute("Classes")?.Value == "account-countdown");
        Assert.Equal(
            "{Binding IsCodeLoading}",
            countdown.Attribute("IsIndeterminate")?.Value);

        var groupItems = document
            .Descendants(avalonia + "ItemsControl")
            .Single(element => element.Attribute("ItemsSource")?.Value == "{Binding Groups}");
        var groupButton = groupItems
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Classes")?.Value.Contains(
                "account-group",
                StringComparison.Ordinal) == true);
        Assert.Equal("{Binding SelectCommand}", groupButton.Attribute("Command")?.Value);
        var groupCard = groupButton
            .Ancestors(avalonia + "Border")
            .Single(element => element.Attribute("Classes")?.Value.Contains(
                "group-card",
                StringComparison.Ordinal) == true);
        Assert.Equal("{Binding Background}", groupCard.Attribute("Background")?.Value);
        Assert.Contains("group-card", groupCard.Attribute("Classes")?.Value);
        Assert.Equal("{Binding IsSelected}", groupCard.Attributes().Single(attribute =>
            attribute.Name.LocalName == "Classes.selected").Value);
        var editGroupButton = groupCard
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Command")?.Value == "{Binding EditCommand}");
        Assert.Equal("1", editGroupButton.Attribute("Grid.Column")?.Value);
        var groupName = groupButton
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value == "{Binding Name}");
        Assert.Equal("CharacterEllipsis", groupName.Attribute("TextTrimming")?.Value);
        Assert.Equal("NoWrap", groupName.Attribute("TextWrapping")?.Value);

        var favoriteName = document
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value == "{Binding FavoritesText}"
                && element.Ancestors(avalonia + "ToggleButton").Any());
        Assert.Equal("CharacterEllipsis", favoriteName.Attribute("TextTrimming")?.Value);
        Assert.Equal("NoWrap", favoriteName.Attribute("TextWrapping")?.Value);

        var groupsStrip = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountGroupsStrip");
        Assert.Equal("{Binding HasAccountNavigationCards}", groupsStrip.Attribute("IsVisible")?.Value);
        var groupsFallbackPresenter = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountGroupsFallbackPresenter");
        Assert.Equal("2", groupsFallbackPresenter.Attribute("Grid.Row")?.Value);
        Assert.Equal("56", groupsFallbackPresenter.Attribute("MinHeight")?.Value);
        Assert.Equal("0,2,0,6", groupsFallbackPresenter.Attribute("Margin")?.Value);
        Assert.Equal("Center", groupsFallbackPresenter.Attribute("VerticalAlignment")?.Value);
        Assert.Equal(
            "{Binding HasAccountNavigationCards}",
            groupsFallbackPresenter.Attribute("IsVisible")?.Value);

        var createGroupButton = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Command")?.Value == "{Binding BeginAddGroupCommand}");
        Assert.Equal("2", createGroupButton.Attribute("Grid.Column")?.Value);
        Assert.Contains("icon-action", createGroupButton.Attribute("Classes")?.Value);
        Assert.Contains(
            createGroupButton.Descendants(),
            element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "FolderAdd");
        var cameraIcon = document
            .Descendants()
            .Single(element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Camera");
        Assert.Equal("0,2,0,0", cameraIcon.Attribute("Margin")?.Value);

        var accountCountSummary = document
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value == "{Binding SearchResultSummary}");
        var accountCountFooter = accountCountSummary
            .Ancestors(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountCountFooter");
        Assert.NotNull(accountCountFooter);
        Assert.Equal("AccountCountFooter", accountCountFooter.Attribute(xaml + "Name")?.Value);
        var accountListFooter = accountCountFooter.Parent;
        Assert.NotNull(accountListFooter);
        Assert.Equal("AccountListFooter", accountListFooter.Attribute(xaml + "Name")?.Value);
        Assert.Equal("2", accountListFooter.Attribute("Grid.Row")?.Value);
        Assert.Equal("38", accountListFooter.Attribute("Height")?.Value);
        Assert.Equal("10,4", accountCountFooter.Attribute("Padding")?.Value);
        Assert.Equal("{Binding IsAccountListVisible}", accountListFooter.Attribute("IsVisible")?.Value);
        var accountListNotification = accountListFooter
            .Elements()
            .Single(element => element.Name.LocalName == "NotificationBanner");
        Assert.Equal("{Binding NotificationText}", accountListNotification.Attribute("Text")?.Value);
        Assert.Equal("Stretch", accountListNotification.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("Center", accountCountSummary.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("12", accountCountSummary.Attribute("FontSize")?.Value);
        Assert.Contains(
            accountCountFooter.Descendants(),
            element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Layers"
                && element.Attribute("IconSize")?.Value == "18");
        Assert.Contains(
            accountCountFooter.Descendants(),
            element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Layers");
        Assert.Contains(
            accountCountFooter.Descendants(),
            element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Check");
        Assert.DoesNotContain(
            document.Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Text")?.Value == "{Binding AccountSwipeHintText}");

        var accountList = document
            .Descendants(avalonia + "ListBox")
            .Single(element => element.Attribute("Classes")?.Value.Contains(
                "mobile-accounts",
                StringComparison.Ordinal) == true);
        Assert.Equal("4", accountList.Attribute("Grid.Row")?.Value);
        Assert.Equal("-14,0", accountList.Attribute("Margin")?.Value);
        Assert.Equal(
            "Disabled",
            accountList.Attribute("ScrollViewer.HorizontalScrollBarVisibility")?.Value);
        Assert.Equal(
            "False",
            accountList.Attribute("ScrollViewer.IsScrollChainingEnabled")?.Value);
        Assert.Single(accountList.Descendants(avalonia + "VirtualizingStackPanel"));
        var accountContainer = favoriteButton
            .Ancestors(avalonia + "Border")
            .Single(element => element.Attribute("Margin")?.Value == "2,4");
        Assert.NotNull(accountContainer);

        var swipeRow = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute("SwipeGesture")?.Value == "TrackAccountSwipe");
        Assert.Equal("CompleteAccountSwipe", swipeRow.Attribute("SwipeGestureEnded")?.Value);
        Assert.Equal("CopyAccountCode", swipeRow.Attribute("Tapped")?.Value);
        Assert.Contains(
            swipeRow.Descendants(),
            element => element.Name.LocalName == "SwipeGestureRecognizer"
                && element.Attribute("CanHorizontallySwipe")?.Value == "True"
                && element.Attribute("Threshold")?.Value == "24");
    }

    [Fact]
    public void GroupEditor_ExposesLocalizedCreateEditAndDeleteWorkflow()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var nameBox = document
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "GroupNameBox");
        Assert.Equal("64", nameBox.Attribute("MaxLength")?.Value);
        Assert.Contains("GroupNameText", nameBox.Attribute("PlaceholderText")?.Value);

        var colorPicker = document
            .Descendants(avalonia + "ListBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "GroupColorPicker");
        Assert.Equal("{Binding GroupColorOptions}", colorPicker.Attribute("ItemsSource")?.Value);
        Assert.Equal("{Binding SelectedGroupColor, Mode=TwoWay}", colorPicker.Attribute("SelectedItem")?.Value);

        var nativeGroupStrip = document
            .Descendants(avalonia + "ContentControl")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "NativeAccountGroupsPresenter");
        Assert.Equal(
            "{Binding IsNativeAccountGroupsVisible}",
            nativeGroupStrip.Attribute("IsVisible")?.Value);
        Assert.Equal("56", nativeGroupStrip.Attribute("MinHeight")?.Value);
        Assert.Equal("0,2,0,6", nativeGroupStrip.Attribute("Margin")?.Value);

        var accountPicker = document
            .Descendants(avalonia + "ListBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "GroupAccountPicker");
        Assert.Equal("{Binding GroupEditorAccounts}", accountPicker.Attribute("ItemsSource")?.Value);
        Assert.Equal("220", accountPicker.Parent?.Attribute("Height")?.Value);
        Assert.Contains(
            accountPicker.Descendants(avalonia + "VirtualizingStackPanel"),
            element => element.Attribute("CacheLength")?.Value == "0.5");
        var nativeAccountPicker = document
            .Descendants(avalonia + "ContentControl")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "NativeGroupAccountPickerPresenter");
        Assert.Same(accountPicker.Parent, nativeAccountPicker.Parent);
        Assert.Equal("False", nativeAccountPicker.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal(
            "{Binding !IsDeleteGroupConfirmationVisible}",
            nativeAccountPicker.Attribute("IsVisible")?.Value);
        var accountSearch = document
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute(xaml + "Name")?.Value == "GroupAccountSearchBox");
        Assert.Equal(
            "{Binding GroupEditorSearchText, Mode=TwoWay}",
            accountSearch.Attribute("Text")?.Value);
        var clearGroupSearchButton = accountSearch.Parent?
            .Elements(avalonia + "Button")
            .Single();
        Assert.Equal(
            "{Binding ClearGroupEditorSearchCommand}",
            clearGroupSearchButton?.Attribute("Command")?.Value);
        Assert.Equal(
            "{Binding HasGroupEditorSearchText}",
            clearGroupSearchButton?.Attribute("IsVisible")?.Value);
        Assert.Equal("False", clearGroupSearchButton?.Attribute("Focusable")?.Value);
        Assert.Equal(
            "KeepGroupAccountSearchFocusedAfterClear",
            clearGroupSearchButton?.Attribute("Click")?.Value);
        Assert.Equal("Hidden", accountPicker.Attribute("ScrollViewer.VerticalScrollBarVisibility")?.Value);
        Assert.Equal("False", accountPicker.Attribute("ScrollViewer.IsScrollChainingEnabled")?.Value);
        var accountSelection = accountPicker
            .Descendants(avalonia + "ToggleSwitch")
            .Single(element => element.Attribute("IsChecked")?.Value.Contains(
                "IsSelected",
                StringComparison.Ordinal) == true);
        Assert.Equal("Center", accountSelection.Attribute("VerticalContentAlignment")?.Value);
        var editorHeader = document
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "MobileGroupEditorHeader");
        Assert.DoesNotContain(editorHeader.Ancestors(), element => element.Name == avalonia + "ScrollViewer");
        var saveButton = editorHeader
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Command")?.Value == "{Binding SaveGroupCommand}");
        var cancelButton = editorHeader
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Command")?.Value == "{Binding CancelGroupEditCommand}");
        Assert.Contains(
            saveButton.Descendants(),
            icon => icon.Name.LocalName == "SymbolIcon"
                && icon.Attribute("Kind")?.Value == "Check"
                && icon.Attribute("Foreground")?.Value == "{DynamicResource BrushSuccess}");
        Assert.Contains(
            cancelButton.Descendants(),
            icon => icon.Name.LocalName == "SymbolIcon"
                && icon.Attribute("Kind")?.Value == "Close"
                && icon.Attribute("Foreground")?.Value == "{DynamicResource BrushDanger}");
        Assert.Single(
            document.Descendants(avalonia + "Button"),
            element => element.Attribute("Command")?.Value == "{Binding SaveGroupCommand}");
        Assert.Contains(
            document.Descendants(avalonia + "Button"),
            element => element.Attribute("Command")?.Value == "{Binding BeginDeleteGroupCommand}");
        var deleteOverlay = document
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "GroupDeleteModalOverlay");
        Assert.Equal("3", deleteOverlay.Attribute("Grid.RowSpan")?.Value);
        Assert.Equal("102", deleteOverlay.Attribute("Panel.ZIndex")?.Value);
        Assert.Equal(
            "{Binding IsDeleteGroupConfirmationVisible}",
            deleteOverlay.Attribute("IsVisible")?.Value);
        var deleteDialog = deleteOverlay.Elements(avalonia + "Border").Single();
        Assert.Null(deleteDialog.Attribute("BorderBrush"));
        Assert.Null(deleteDialog.Attribute("BorderThickness"));
        Assert.Contains(
            deleteOverlay.Descendants(avalonia + "Button"),
            element => element.Attribute("Command")?.Value
                == "{Binding ConfirmDeleteGroupCommand}");

        var noSearchResults = document
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("IsVisible")?.Value
                == "{Binding HasNoSearchResults}");
        Assert.Equal("Center", noSearchResults.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("Center", noSearchResults.Attribute("TextAlignment")?.Value);
        Assert.Equal("0,24,0,0", noSearchResults.Attribute("Margin")?.Value);
    }

    [Fact]
    public void FavoriteFilter_UsesPastelYellowPaletteWithoutDisabledFlicker()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        var view = XDocument.Load(Path.Combine(fixtureDirectory, "MobileMainView.axaml"));
        var favoriteFilter = view
            .Descendants()
            .Single(element => element.Name.LocalName == "ToggleButton"
                && element.Attribute("Classes")?.Value == "favorites-filter");
        Assert.NotNull(favoriteFilter);
        var favoriteIcon = favoriteFilter
            .Descendants()
            .Single(element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Favorite");
        Assert.Equal(
            "{DynamicResource BrushFavoriteFilterIcon}",
            favoriteIcon.Attribute("Foreground")?.Value);
        var favoriteContent = favoriteFilter
            .Elements()
            .Single(element => element.Name.LocalName == "Grid");
        Assert.Equal("Auto,*,Auto", favoriteContent.Attribute("ColumnDefinitions")?.Value);
        Assert.Equal("7", favoriteContent.Attribute("ColumnSpacing")?.Value);
        Assert.Equal(2, favoriteContent.Elements().Count(element => element.Name.LocalName == "TextBlock"));
        Assert.DoesNotContain(
            favoriteContent.Elements(),
            element => element.Name.LocalName == "StackPanel");

        var app = XDocument.Load(Path.Combine(fixtureDirectory, "MobileApp.axaml"));
        Assert.Equal("#FFF4C2", ThemeResourceColor(app, "Light", "BrushFavoriteFilterBackground"));
        Assert.Equal("#FFE89A", ThemeResourceColor(app, "Light", "BrushFavoriteFilterBackgroundActive"));
        Assert.Equal("#FABD62", ThemeResourceColor(app, "Light", "BrushFavoriteFilterIcon"));
        Assert.Equal("#40361F", ThemeResourceColor(app, "Dark", "BrushFavoriteFilterBackground"));
        Assert.Equal("#514526", ThemeResourceColor(app, "Dark", "BrushFavoriteFilterBackgroundActive"));
        Assert.Equal("#9CA3AF", ThemeResourceColor(app, "Light", "BrushFavoriteFilterForeground"));
        Assert.Equal("#E5E7EB", ThemeResourceColor(app, "Dark", "BrushFavoriteFilterForeground"));
        Assert.Equal("#FFD58A", ThemeResourceColor(app, "Dark", "BrushFavoriteFilterIcon"));

        var styles = XDocument.Load(Path.Combine(fixtureDirectory, "MobileStyles.axaml"));
        var stableDisabledSelectors = styles
            .Descendants()
            .Where(element => element.Name.LocalName == "Style")
            .Where(element => element.Attribute("Selector")?.Value is
                "Button.icon-action:disabled" or
                "ToggleButton.favorites-filter:disabled")
            .ToArray();
        Assert.Equal(2, stableDisabledSelectors.Length);
        Assert.All(stableDisabledSelectors, style => Assert.Contains(
            style.Elements(),
            setter => setter.Attribute("Property")?.Value == "Opacity"
                && setter.Attribute("Value")?.Value == "1"));
        var disabledIconActionStyle = stableDisabledSelectors.Single(
            style => style.Attribute("Selector")?.Value == "Button.icon-action:disabled");
        var disabledIconActionSetters = disabledIconActionStyle
            .Elements()
            .Where(element => element.Name.LocalName == "Setter")
            .ToDictionary(
                element => element.Attribute("Property")?.Value ?? string.Empty,
                element => element.Attribute("Value")?.Value ?? string.Empty);
        Assert.Equal("Transparent", disabledIconActionSetters["Background"]);
        Assert.Equal("Transparent", disabledIconActionSetters["BorderBrush"]);
        Assert.Equal(
            "{DynamicResource BrushDisabledIcon}",
            disabledIconActionSetters["Foreground"]);
        var sharedStyles = XDocument.Load(Path.Combine(fixtureDirectory, "SharedStyles.axaml"));
        Assert.Equal("#9CA3AF", ThemeResourceColor(sharedStyles, "Light", "BrushDisabledIcon"));
        Assert.Equal("#A7B0BE", ThemeResourceColor(sharedStyles, "Dark", "BrushDisabledIcon"));
        var iconActionStyle = styles
            .Descendants()
            .Single(element => element.Name.LocalName == "Style"
                && element.Attribute("Selector")?.Value == "Button.icon-action");
        var iconActionTemplate = iconActionStyle
            .Elements()
            .Single(element => element.Name.LocalName == "Setter"
                && element.Attribute("Property")?.Value == "Template");
        Assert.Contains(
            iconActionTemplate.Descendants(),
            element => element.Attribute("Name")?.Value == "IconActionBorder");
        Assert.DoesNotContain(
            iconActionTemplate.Descendants(),
            element => element.Attribute("Name")?.Value == "PART_Border");
        var disabledSymbolStyle = styles
            .Descendants()
            .Single(element => element.Name.LocalName == "Style"
                && element.Attribute("Selector")?.Value ==
                    "Button.icon-action:disabled controls|SymbolIcon");
        Assert.Contains(
            disabledSymbolStyle.Elements(),
            setter => setter.Attribute("Property")?.Value == "Foreground"
                && setter.Attribute("Value")?.Value == "{DynamicResource BrushDisabledIcon}");

        var selectedGroupStyle = styles
            .Descendants()
            .Single(element => element.Name.LocalName == "Style"
                && element.Attribute("Selector")?.Value == "Border.group-card.selected");
        Assert.Contains(
            selectedGroupStyle.Elements(),
            setter => setter.Attribute("Property")?.Value == "BorderThickness"
                && setter.Attribute("Value")?.Value == "1");
    }

    private static string ThemeResourceColor(
        XDocument document,
        string theme,
        string resourceKey)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var themeDictionary = document
            .Descendants()
            .Single(element => element.Name.LocalName == "ResourceDictionary"
                && element.Attribute(xaml + "Key")?.Value == theme);

        return themeDictionary
            .Elements()
            .Single(element => element.Attribute(xaml + "Key")?.Value == resourceKey)
            .Attribute("Color")!
            .Value;
    }
}
