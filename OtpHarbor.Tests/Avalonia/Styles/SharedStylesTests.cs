using System.Xml.Linq;

namespace TOTP.Tests.Avalonia.Styles;

public sealed class SharedStylesTests
{
    [Fact]
    public void MobileApp_LoadsExtractedMobileStyles()
    {
        var fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Avalonia");
        var app = XDocument.Load(Path.Combine(fixtureDirectory, "MobileApp.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        Assert.Single(app.Descendants(avalonia + "StyleInclude"), element =>
            element.Attribute("Source")?.Value ==
                "avares://TOTP.UI.Avalonia.Mobile/Styles/MobileStyles.axaml");
        var styles = XDocument.Load(Path.Combine(fixtureDirectory, "MobileStyles.axaml"));
        Assert.Equal(avalonia + "Styles", styles.Root?.Name);
        Assert.NotEmpty(styles.Descendants(avalonia + "Style"));
    }

    [Fact]
    public void DesktopIndeterminateProgressBarsAnimateOnlyWhileActive()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        var expectedBindings = new Dictionary<string, string>
        {
            ["SharedStyles.axaml"] = "{TemplateBinding IsBusy}",
            ["DesktopMainWindow.axaml"] = "{Binding IsQuickUnlockBusy}",
            ["DesktopSettingsWindow.axaml"] =
                "{Binding NativeFilePicker.IsImportProgressVisible}",
            ["DesktopCameraScannerDialogWindow.axaml"] =
                "{Binding IsWaitingForPreview}"
        };

        foreach (var (fixtureName, expectedBinding) in expectedBindings)
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var indeterminateValues = document
                .Descendants()
                .Where(element => element.Name.LocalName == "ProgressBar")
                .Select(element => element.Attribute("IsIndeterminate")?.Value)
                .Where(value => value is not null)
                .ToArray();

            Assert.DoesNotContain("True", indeterminateValues);
            Assert.Contains(expectedBinding, indeterminateValues);
        }
    }

    [Fact]
    public void SearchableComboBox_UsesCenteredClearButtonInsideSearchField()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var clearButton = document
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Name")?.Value == "PART_ClearSearch");
        var searchBox = document
            .Descendants(avalonia + "TextBox")
            .Single(element => element.Attribute("Name")?.Value == "PART_SearchBox");

        Assert.Equal("Center", clearButton.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("Center", clearButton.Attribute("VerticalContentAlignment")?.Value);
        Assert.Equal("36", clearButton.Attribute("Height")?.Value);
        Assert.Equal("10,7,40,7", searchBox.Attribute("Padding")?.Value);
        Assert.Equal(
            "{Binding SearchText, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}",
            searchBox.Attribute("Text")?.Value);
    }

    [Fact]
    public void DesktopBrandIconPopup_UsesCompactBounds()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopMainWindow.axaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var picker = document
            .Descendants()
            .Single(element => element.Name.LocalName == "SearchableComboBox"
                && element.Attribute(xaml + "Name")?.Value == "AccountBrandIconComboBox");

        Assert.Equal("260", picker.Attribute("PopupWidth")?.Value);
        Assert.Equal("180", picker.Attribute("PopupMaxHeight")?.Value);
    }

    [Fact]
    public void DesktopCustomIconValidation_IsPlacedBelowFullWidthPickerAndFadesIn()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopMainWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var picker = document
            .Descendants()
            .Single(element => element.Name.LocalName == "SearchableComboBox"
                && element.Attribute(xaml + "Name")?.Value == "AccountBrandIconComboBox");
        var message = document
            .Descendants()
            .Single(element => element.Name.LocalName == "ValidationMessage"
                && element.Attribute(xaml + "Name")?.Value
                    == "AccountCustomIconValidationMessage");

        Assert.Null(picker.Attribute("Width"));
        Assert.Equal("Stretch", picker.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("{Binding EditorCustomIconMessage}", message.Attribute("Text")?.Value);
        Assert.Same(picker.Parent, message.Parent);
        Assert.True(
            picker.Parent!.Elements().ToList().IndexOf(message)
                > picker.Parent.Elements().ToList().IndexOf(picker));

        var fadeStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "shared|ValidationMessage.custom-icon-message[IsVisible=true]");
        var animation = Assert.Single(fadeStyle.Descendants(avalonia + "Animation"));
        Assert.Equal("0:0:0.18", animation.Attribute("Duration")?.Value);
        Assert.Equal(
            ["0", "1"],
            animation
                .Descendants(avalonia + "Setter")
                .Where(element => element.Attribute("Property")?.Value == "Opacity")
                .Select(element => element.Attribute("Value")?.Value ?? string.Empty)
                .ToArray());
    }

    [Fact]
    public void FluentThemeUsesStaticWindowsBlueAcrossPlatforms()
    {
        var sourcePath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "App.axaml");
        var document = XDocument.Load(sourcePath);
        XNamespace avalonia = "https://github.com/avaloniaui";

        var palettes = document
            .Descendants(avalonia + "ColorPaletteResources")
            .ToArray();

        Assert.Equal(2, palettes.Length);
        Assert.Equal(
            ["Dark", "Light"],
            palettes
                .Select(GetResourceKey)
                .Order(StringComparer.Ordinal)
                .ToArray());
        Assert.All(
            palettes,
            palette => Assert.Equal("#0078D4", palette.Attribute("Accent")?.Value));
    }

    [Fact]
    public void ProgressBarsUseThemeAccentAcrossPlatforms()
    {
        var sourcePath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml");
        var document = XDocument.Load(sourcePath);
        XNamespace avalonia = "https://github.com/avaloniaui";

        var progressStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "ProgressBar");
        var foregroundSetter = progressStyle
            .Elements(avalonia + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Foreground");

        Assert.Equal(
            "{DynamicResource BrushAccent}",
            foregroundSetter.Attribute("Value")?.Value);
    }

    [Fact]
    public void EveryBuiltInThemeProvidesTheSemanticPresentationPalette()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        var themeDictionaries = document
            .Descendants(avalonia + "ResourceDictionary.ThemeDictionaries")
            .Single()
            .Elements(avalonia + "ResourceDictionary")
            .ToArray();
        var requiredBrushes = new[]
        {
            "BrushWindowBackground",
            "BrushSurface",
            "BrushTextPrimary",
            "BrushTextSecondary",
            "BrushDisabledIcon",
            "BrushToolbarSearchIcon",
            "BrushFaqHeaderBackground",
            "BrushFaqHeaderForeground",
            "BrushFaqHeaderIcon",
            "BrushFaqContentBackground",
            "BrushAccent",
            "BrushAccentHover",
            "BrushAccentPressed",
            "BrushOnAccent",
            "BrushDanger",
            "BrushDangerPressed",
            "BrushOnDanger",
            "BrushSuccess",
            "BrushQrBackground",
            "BrushQrForeground",
            "BrushBrandTileForeground",
            "BrushCustomBrandTileBackground",
            "BrushCustomBrandTileForeground",
            "BrushOverlayLight",
            "BrushOverlayStrong",
            "BrushOverlayForeground",
            "BrushOnboardingCaptionBackground",
            "BrushOnboardingCaptionForeground"
        };

        Assert.Equal(4, themeDictionaries.Length);
        Assert.All(themeDictionaries, dictionary =>
        {
            var brushKeys = dictionary
                .Elements(avalonia + "SolidColorBrush")
                .Select(GetResourceKey)
                .ToHashSet(StringComparer.Ordinal);
            Assert.All(requiredBrushes, key => Assert.Contains(key, brushKeys));
        });
    }

    [Fact]
    public void OnboardingArtworkUsesLightAndDarkThemeSpecificAssets()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var themeDictionaries = document
            .Descendants(avalonia + "ResourceDictionary.ThemeDictionaries")
            .Single()
            .Elements(avalonia + "ResourceDictionary")
            .ToArray();
        string[] artworkKeys =
        [
            "OnboardingAddAccountsArtwork",
            "OnboardingMoveAccountsArtwork",
            "OnboardingOrganizeAccountsArtwork",
            "OnboardingIconPackArtwork",
            "OnboardingQuickUnlockArtwork"
        ];

        foreach (var dictionary in themeDictionaries)
        {
            var variant = dictionary.Attribute(xaml + "Key")?.Value;
            var artwork = dictionary
                .Elements(avalonia + "Bitmap")
                .Where(element => artworkKeys.Contains(
                    element.Attribute(xaml + "Key")?.Value,
                    StringComparer.Ordinal))
                .ToArray();

            Assert.Equal(artworkKeys.Length, artwork.Length);
            Assert.All(artwork, element =>
            {
                var source = element.Value.Trim();
                if (variant is "Default" or "Light")
                    Assert.EndsWith("-light.png", source, StringComparison.Ordinal);
                else
                    Assert.DoesNotContain("-light.png", source, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public void MobileOnboardingArtworkUsesDedicatedPortraitAssetsForEverySlideAndTheme()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var themeDictionaries = document
            .Descendants(avalonia + "ResourceDictionary.ThemeDictionaries")
            .Single()
            .Elements(avalonia + "ResourceDictionary")
            .ToArray();
        string[] artworkKeys =
        [
            "MobileOnboardingAddAccountsArtwork",
            "MobileOnboardingMoveAccountsArtwork",
            "MobileOnboardingOrganizeAccountsArtwork",
            "MobileOnboardingIconPackArtwork",
            "MobileOnboardingQuickUnlockArtwork"
        ];

        foreach (var dictionary in themeDictionaries)
        {
            var variant = dictionary.Attribute(xaml + "Key")?.Value;
            var artwork = dictionary
                .Elements(avalonia + "Bitmap")
                .Where(element => artworkKeys.Contains(
                    element.Attribute(xaml + "Key")?.Value,
                    StringComparer.Ordinal))
                .ToArray();

            Assert.Equal(artworkKeys.Length, artwork.Length);
            Assert.All(artwork, element =>
            {
                var source = element.Value.Trim();
                Assert.Contains("/mobile-", source, StringComparison.Ordinal);
                if (variant is "Default" or "Light")
                    Assert.EndsWith("-light.png", source, StringComparison.Ordinal);
                else
                    Assert.EndsWith("-dark.png", source, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public void LightThemesUseTransparentPastelOnboardingPalettes()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var lightDictionaries = document
            .Descendants(avalonia + "ResourceDictionary.ThemeDictionaries")
            .Single()
            .Elements(avalonia + "ResourceDictionary")
            .Where(dictionary => dictionary.Attribute(xaml + "Key")?.Value is "Default" or "Light")
            .ToArray();

        Assert.Equal(2, lightDictionaries.Length);
        Assert.All(lightDictionaries, dictionary =>
        {
            var panel = dictionary
                .Elements(avalonia + "LinearGradientBrush")
                .Single(element => GetResourceKey(element) == "BrushMobileOnboardingPanel");
            Assert.Equal("50%,0%", panel.Attribute("StartPoint")?.Value);
            Assert.Equal("50%,100%", panel.Attribute("EndPoint")?.Value);
            Assert.All(panel.Elements(avalonia + "GradientStop"), stop =>
                Assert.True(GetAlpha(stop) < byte.MaxValue));

            var primaryButton = dictionary
                .Elements(avalonia + "LinearGradientBrush")
                .Single(element => GetResourceKey(element) == "BrushMobileOnboardingPrimary");
            Assert.All(primaryButton.Elements(avalonia + "GradientStop"), stop =>
                Assert.True(GetAlpha(stop) < byte.MaxValue));

            var foreground = dictionary
                .Elements(avalonia + "SolidColorBrush")
                .Single(element => GetResourceKey(element) == "BrushMobileOnboardingForeground");
            Assert.Equal("#1C2944", foreground.Attribute("Color")?.Value);

            var desktopPanel = dictionary
                .Elements(avalonia + "LinearGradientBrush")
                .Single(element => GetResourceKey(element) == "BrushDesktopOnboardingPanel");
            Assert.Equal("50%,0%", desktopPanel.Attribute("StartPoint")?.Value);
            Assert.Equal("50%,100%", desktopPanel.Attribute("EndPoint")?.Value);
            Assert.All(desktopPanel.Elements(avalonia + "GradientStop"), stop =>
                Assert.True(GetAlpha(stop) < byte.MaxValue));

            var desktopPrimaryButton = dictionary
                .Elements(avalonia + "LinearGradientBrush")
                .Single(element => GetResourceKey(element) == "BrushDesktopOnboardingPrimary");
            Assert.All(desktopPrimaryButton.Elements(avalonia + "GradientStop"), stop =>
                Assert.True(GetAlpha(stop) < byte.MaxValue));

            var desktopForeground = dictionary
                .Elements(avalonia + "SolidColorBrush")
                .Single(element => GetResourceKey(element) == "BrushDesktopOnboardingForeground");
            Assert.Equal("#1C2944", desktopForeground.Attribute("Color")?.Value);
        });

        static byte GetAlpha(XElement stop)
        {
            var color = stop.Attribute("Color")?.Value;
            Assert.NotNull(color);
            Assert.Matches("^#[0-9A-Fa-f]{8}$", color);
            return Convert.ToByte(color[1..3], 16);
        }
    }

    [Fact]
    public void AppViewsUseSemanticThemeResourcesInsteadOfLiteralColors()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        var colorProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "Background",
            "BorderBrush",
            "Fill",
            "Foreground",
            "Stroke"
        };
        var namedColors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Black",
            "Blue",
            "Green",
            "Red",
            "White",
            "Yellow"
        };

        foreach (var fixtureName in new[]
                 {
                     "DesktopMainWindow.axaml",
                     "DesktopSettingsWindow.axaml",
                     "MobileMainView.axaml"
                 })
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var literalColors = document
                .Descendants()
                .Attributes()
                .Where(attribute => colorProperties.Contains(attribute.Name.LocalName))
                .Where(attribute => attribute.Value.StartsWith('#') || namedColors.Contains(attribute.Value))
                .Select(attribute => $"{attribute.Parent?.Name.LocalName}.{attribute.Name.LocalName}={attribute.Value}")
                .ToArray();

            Assert.Empty(literalColors);
        }
    }

    [Fact]
    public void AccountAdvancedSectionsUseOnlySemanticThemeResources()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var sharedStyles = XDocument.Load(Path.Combine(fixtureDirectory, "SharedStyles.axaml"));

        var expectedSetters = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["Expander.account-advanced"] = new Dictionary<string, string>
            {
                ["Background"] = "{DynamicResource BrushSurface}",
                ["BorderBrush"] = "{DynamicResource BrushBorder}",
                ["Foreground"] = "{DynamicResource BrushTextPrimary}"
            },
            ["Expander.account-advanced /template/ ToggleButton#ExpanderHeader"] = new Dictionary<string, string>
            {
                ["Background"] = "{DynamicResource BrushSurface}",
                ["BorderBrush"] = "{DynamicResource BrushBorder}",
                ["Foreground"] = "{DynamicResource BrushTextPrimary}"
            },
            ["Expander.account-advanced /template/ ToggleButton#ExpanderHeader:pointerover"] = new Dictionary<string, string>
            {
                ["Background"] = "{DynamicResource BrushSurfaceAlternate}",
                ["BorderBrush"] = "{DynamicResource BrushBorder}",
                ["Foreground"] = "{DynamicResource BrushTextPrimary}"
            },
            ["Expander.account-advanced /template/ ToggleButton#ExpanderHeader:pressed"] = new Dictionary<string, string>
            {
                ["Background"] = "{DynamicResource BrushSurfaceAlternate}",
                ["BorderBrush"] = "{DynamicResource BrushBorder}",
                ["Foreground"] = "{DynamicResource BrushTextPrimary}"
            }
        };

        foreach (var (selector, expected) in expectedSetters)
        {
            var style = sharedStyles
                .Descendants(avalonia + "Style")
                .Single(element => element.Attribute("Selector")?.Value == selector);
            var setters = style
                .Elements(avalonia + "Setter")
                .Where(setter => expected.ContainsKey(setter.Attribute("Property")?.Value ?? string.Empty))
                .ToDictionary(
                    setter => setter.Attribute("Property")!.Value,
                    setter => setter.Attribute("Value")!.Value);

            Assert.Equal(expected, setters);
        }

        foreach (var fixtureName in new[] { "DesktopMainWindow.axaml", "MobileMainView.axaml" })
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var advanced = document
                .Descendants(avalonia + "Expander")
                .Single(element => element.Attribute(xaml + "Name")?.Value == "AccountAdvancedOptions");
            Assert.Equal("account-advanced", advanced.Attribute("Classes")?.Value);
        }
    }

    [Fact]
    public void DesktopEditorActionsStayInFixedThemeAwareHeaders()
    {
        var mainWindow = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopMainWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        foreach (var specification in new[]
                 {
                     (Header: "AccountEditorHeader", Save: "{Binding SaveAccountCommand}", Cancel: "{Binding CancelEditCommand}"),
                     (Header: "GroupEditorHeader", Save: "{Binding SaveGroupCommand}", Cancel: "{Binding CancelGroupEditCommand}")
                 })
        {
            var header = mainWindow
                .Descendants(avalonia + "Grid")
                .Single(element => element.Attribute(xaml + "Name")?.Value == specification.Header);
            Assert.DoesNotContain(header.Ancestors(), element => element.Name == avalonia + "ScrollViewer");

            var saveButton = header
                .Descendants(avalonia + "Button")
                .Single(button => button.Attribute("Command")?.Value == specification.Save);
            var cancelButton = header
                .Descendants(avalonia + "Button")
                .Single(button => button.Attribute("Command")?.Value == specification.Cancel);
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
                mainWindow.Descendants(avalonia + "Button"),
                button => button.Attribute("Command")?.Value == specification.Save);
        }
    }

    [Fact]
    public void DesktopSearchIconAndFaqUseThemeableInteractivePresentation()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        XNamespace avalonia = "https://github.com/avaloniaui";
        var mainWindow = XDocument.Load(Path.Combine(fixtureDirectory, "DesktopMainWindow.axaml"));
        var searchIcon = mainWindow
            .Descendants()
            .Single(element => element.Name.LocalName == "SymbolIcon"
                && element.Attribute("Kind")?.Value == "Search");
        Assert.Equal(
            "{DynamicResource BrushToolbarSearchIcon}",
            searchIcon.Attribute("Foreground")?.Value);

        var settings = XDocument.Load(Path.Combine(fixtureDirectory, "DesktopSettingsWindow.axaml"));
        var faqTab = settings
            .Descendants(avalonia + "TabItem")
            .Single(element => element
                .Element(avalonia + "TabItem.Header")?
                .Descendants(avalonia + "TextBlock")
                .Any(text => text.Attribute("Text")?.Value == "{DynamicResource Faq}") == true);
        var faqSections = faqTab
            .Descendants(avalonia + "Expander")
            .Where(section => section.Attribute("Classes")?.Value == "faq-section")
            .ToArray();
        Assert.Equal(7, faqSections.Length);
        Assert.All(
            faqSections,
            section => Assert.Equal(
                "FaqSectionExpanded",
                section.Attribute("Expanded")?.Value));
        Assert.Equal(
            ["{DynamicResource FaqMasterPasswordRecoveryQuestion}",
                "{DynamicResource FaqOlderVaultsQuestion}", "{DynamicResource FaqImportIconPacksQuestion}", "{DynamicResource FaqImportFormatsQuestion}",
                "{DynamicResource FaqCreateBackupQuestion}", "{DynamicResource FaqBackupLocationsQuestion}", "{DynamicResource FaqForgottenPasswordQuestion}"],
            faqSections.Select(section => section
                .Descendants(avalonia + "TextBlock")
                .First()
                .Attribute("Text")?.Value));
        Assert.Equal(
            ["Key", "BackupRestore", "Folder", "QrCode", "Export", "Vault", "Lock"],
            faqSections.Select(section => section
                .Element(avalonia + "Expander.Header")!
                .Descendants()
                .Single(element => element.Name.LocalName == "SymbolIcon")
                .Attribute("Kind")?.Value));
        var iconPacksSection = faqSections.Single(section =>
            section.Attribute("{http://schemas.microsoft.com/winfx/2006/xaml}Name")?.Value == "FaqIconPacksExpander");
        var importFormatsSection = faqSections.Single(section =>
            section.Attribute("{http://schemas.microsoft.com/winfx/2006/xaml}Name")?.Value == "FaqImportFormatsExpander");
        Assert.Equal(
            [
                "https://github.com/Legends/otp-harbor-icon-pack-builder/releases/latest",
                "https://github.com/simple-icons/simple-icons/blob/develop/DISCLAIMER.md",
                "https://github.com/aegis-icons/aegis-icons#disclaimer",
                "https://github.com/homarr-labs/dashboard-icons#legal"
            ],
            iconPacksSection
                .Descendants(avalonia + "HyperlinkButton")
                .Select(link => link.Attribute("NavigateUri")?.Value));
        Assert.Contains(
            importFormatsSection.Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Text")?.Value
                == "{DynamicResource FaqImportFormatsAegisDescription}");
        var importFormatSections = importFormatsSection
            .Descendants(avalonia + "Expander")
            .Where(section => section.Attribute("Classes")?.Value == "faq-subsection")
            .ToArray();
        Assert.Equal(3, importFormatSections.Length);
        Assert.All(
            importFormatSections,
            section => Assert.Equal(
                "FaqImportFormatSectionExpanded",
                section.Attribute("Expanded")?.Value));
        Assert.Equal(
            [
                "{DynamicResource FaqImportFormatsAegisTitle}",
                "{DynamicResource FaqImportFormatsTwoFasTitle}",
                "{DynamicResource FaqImportFormatsOtpAuthTitle}"
            ],
            importFormatSections.Select(section => section
                .Descendants(avalonia + "TextBlock")
                .First()
                .Attribute("Text")?.Value));
        foreach (var state in new[] { "pointerover", "pressed" })
        {
            var stateStyle = settings
                .Descendants(avalonia + "Style")
                .Single(style => style.Attribute("Selector")?.Value
                    == $"Expander.faq-subsection /template/ ToggleButton#ExpanderHeader:{state}");
            Assert.Contains(
                stateStyle.Elements(avalonia + "Setter"),
                setter => setter.Attribute("Property")?.Value == "Background"
                    && setter.Attribute("Value")?.Value == "Transparent");
        }
        Assert.All(
            faqSections,
            section =>
            {
                var card = Assert.IsType<XElement>(section.Parent);
                Assert.Equal(avalonia + "Border", card.Name);
                Assert.Equal("faq-card", card.Attribute("Classes")?.Value);
                Assert.NotNull(card.Attribute("Classes.expanded"));
                Assert.Equal("Stretch", section.Attribute("HorizontalAlignment")?.Value);
                var content = section.Elements(avalonia + "Border").Single();
                Assert.Equal("Transparent", content.Attribute("Background")?.Value);
                Assert.Null(content.Attribute("BorderBrush"));
            });
        Assert.DoesNotContain(
            faqTab.Descendants(avalonia + "Border"),
            border => border.Attribute("Classes")?.Value == "panel");

        var styles = XDocument.Load(Path.Combine(fixtureDirectory, "SharedStyles.axaml"));
        var light = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Light");
        var dark = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Dark");
        Assert.Equal("#FFFFFF", BrushColor(light, avalonia, "BrushFaqHeaderBackground"));
        Assert.Equal("#4F6EF7", BrushColor(light, avalonia, "BrushFaqHeaderIcon"));
        Assert.Equal("#F8FAFC", BrushColor(light, avalonia, "BrushFaqContentBackground"));
        Assert.Equal("#0E192D", BrushColor(dark, avalonia, "BrushFaqHeaderBackground"));
        Assert.Equal("#4EA1FF", BrushColor(dark, avalonia, "BrushFaqHeaderIcon"));
        Assert.Equal("#12203A", BrushColor(dark, avalonia, "BrushFaqContentBackground"));
    }

    [Fact]
    public void DesktopSettingsCategoriesHideVerticalScrollbarsWithoutDisablingScrolling()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopSettingsWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var categoryScrollViewers = document
            .Descendants(avalonia + "TabItem")
            .Select(tab => tab.Descendants(avalonia + "ScrollViewer").First(element => element.Attribute("VerticalScrollBarVisibility") is not null))
            .ToArray();

        Assert.Equal(7, categoryScrollViewers.Length);
        Assert.All(
            categoryScrollViewers,
            scrollViewer => Assert.Equal(
                "Hidden",
                scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value));
    }

    [Fact]
    public void DesktopLoggingControlsLiveInMiscAndAboutPanelIsRemoved()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopSettingsWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var appearanceTab = document
            .Descendants(avalonia + "TabItem")
            .Single(element => element
                .Element(avalonia + "TabItem.Header")?
                .Descendants(avalonia + "TextBlock")
                .Any(text => text.Attribute("Text")?.Value == "{DynamicResource Appearance}") == true);
        var miscTab = document
            .Descendants(avalonia + "TabItem")
            .Single(element => element
                .Element(avalonia + "TabItem.Header")?
                .Descendants(avalonia + "TextBlock")
                .Any(text => text.Attribute("Text")?.Value == "{DynamicResource Miscellaneous}") == true);
        var aboutTab = document
            .Descendants(avalonia + "TabItem")
            .Single(element => element
                .Element(avalonia + "TabItem.Header")?
                .Descendants(avalonia + "TextBlock")
                .Any(text => text.Attribute("Text")?.Value == "{DynamicResource About}") == true);

        Assert.DoesNotContain(
            appearanceTab.Descendants(avalonia + "ComboBox"),
            element => element.Attribute(xaml + "Name")?.Value == "MinimumLoggingLevelPicker");
        Assert.Contains(
            appearanceTab.Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Text")?.Value == "{DynamicResource Theme}");
        Assert.Single(
            miscTab.Descendants(avalonia + "ComboBox"),
            element => element.Attribute(xaml + "Name")?.Value == "MinimumLoggingLevelPicker");
        Assert.Single(
            miscTab.Descendants(avalonia + "Button"),
            element => element.Attribute(xaml + "Name")?.Value == "OpenLogFolderButton"
                && element.Attribute("Command")?.Value == "{Binding OpenLogFolderCommand}");
        Assert.DoesNotContain(
            aboutTab.Descendants(avalonia + "TextBlock"),
            element => element.Attribute("Classes")?.Value == "section-title"
                && element.Attribute("Text")?.Value == "{DynamicResource About}");
        Assert.DoesNotContain(
            aboutTab.Descendants(avalonia + "Button"),
            element => element.Attribute("Command")?.Value == "{Binding OpenLogFolderCommand}");
    }

    [Fact]
    public void MobileDarkTheme_PreservesOriginalNavyAndPurplePalette()
    {
        var sourcePath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileApp.axaml");
        var document = XDocument.Load(sourcePath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        var dark = document
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Dark");

        Assert.Equal("#0C1C33", BrushColor(dark, avalonia, "BrushWindowBackground"));
        Assert.Equal("#10213F", BrushColor(dark, avalonia, "BrushSurface"));
        Assert.Equal("#7D7FF4", BrushColor(dark, avalonia, "BrushAccent"));
    }

    [Fact]
    public void CopyConfirmationAndSelectedFavorite_UseDarkOnlyEmphasis()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");
        XNamespace avalonia = "https://github.com/avaloniaui";
        var styles = XDocument.Load(Path.Combine(fixtureDirectory, "SharedStyles.axaml"));
        var light = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Light");
        var dark = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Dark");

        Assert.Equal("#137333", BrushColor(light, avalonia, "BrushCopyConfirmation"));
        Assert.Equal("#282828", BrushColor(light, avalonia, "BrushQrInstruction"));
        Assert.Equal("#168AE0", BrushColor(light, avalonia, "BrushFavoriteStarFill"));
        Assert.Equal("Transparent", BrushColor(light, avalonia, "BrushFavoriteStarOutline"));
        Assert.Equal("#B7FF4A", BrushColor(dark, avalonia, "BrushCopyConfirmation"));
        Assert.Equal("#F4CA16", BrushColor(dark, avalonia, "BrushQrInstruction"));
        Assert.Equal("Transparent", BrushColor(dark, avalonia, "BrushFavoriteStarFill"));
        Assert.Equal("#FFD166", BrushColor(dark, avalonia, "BrushFavoriteStarOutline"));
        Assert.Equal("Transparent", BrushColor(dark, avalonia, "BrushFavoriteButtonInteractiveBackground"));
        Assert.Equal("Transparent", BrushColor(dark, avalonia, "BrushFavoriteButtonPressedBackground"));
        Assert.Equal("Transparent", BrushColor(dark, avalonia, "BrushFavoriteButtonInteractiveBorder"));
        Assert.Equal("Transparent", BrushColor(dark, avalonia, "BrushFavoriteButtonFocusBorder"));

        var mainWindow = XDocument.Load(Path.Combine(fixtureDirectory, "DesktopMainWindow.axaml"));
        var confirmation = mainWindow
            .Descendants(avalonia + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value == "{Binding CopyConfirmation}");
        Assert.Equal(
            "{DynamicResource BrushCopyConfirmation}",
            confirmation.Attribute("Foreground")?.Value);

        var selectedFavoriteButton = mainWindow
            .Descendants(avalonia + "Button")
            .Single(element => element.Attribute("Classes")?.Value == "icon account-favorite-selected");
        var selectedFavoritePath = selectedFavoriteButton
            .Descendants(avalonia + "Path")
            .Single();
        Assert.Equal(
            "{DynamicResource BrushFavoriteStarFill}",
            selectedFavoritePath.Attribute("Fill")?.Value);
        Assert.Equal(
            "{DynamicResource BrushFavoriteStarOutline}",
            selectedFavoritePath.Attribute("Stroke")?.Value);
    }

    [Fact]
    public void FingerprintUnlock_UsesDistinctThemeAwareSharedArtwork()
    {
        var styles = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var light = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Light");
        var dark = styles
            .Descendants(avalonia + "ResourceDictionary")
            .Single(element => GetResourceKeyOrDefault(element) == "Dark");

        Assert.Equal("#087FC1", BrushColor(light, avalonia, "BrushBiometricIconPrimary"));
        Assert.Equal("#6859E8", BrushColor(light, avalonia, "BrushBiometricIconSecondary"));
        Assert.Equal("#07162F", BrushColor(dark, avalonia, "BrushBiometricButtonBackground"));
        Assert.Equal("#48DAFF", BrushColor(dark, avalonia, "BrushBiometricIconPrimary"));
        Assert.Equal("#8587FF", BrushColor(dark, avalonia, "BrushBiometricIconSecondary"));
        Assert.Equal("#2DD9FF", BrushColor(dark, avalonia, "BrushBiometricButtonBorder"));

        var fingerprintStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "controls|FingerprintIcon");
        Assert.Empty(fingerprintStyle.Descendants(avalonia + "Path"));
        Assert.True(fingerprintStyle.Descendants(avalonia + "Ellipse").Count() >= 3);
        var fingerprintImage = fingerprintStyle
            .Descendants(avalonia + "Image")
            .Single(image => image.Attribute("Source")?.Value.EndsWith(
                "/fingerprint.png",
                StringComparison.Ordinal) == true);
        Assert.Equal("36", fingerprintImage.Attribute("Width")?.Value);
        Assert.Equal("42", fingerprintImage.Attribute("Height")?.Value);
        Assert.Equal("Fill", fingerprintImage.Attribute("Stretch")?.Value);
        Assert.Contains(
            fingerprintStyle.Descendants(avalonia + "Image"),
            image => image.Attribute("Source")?.Value.EndsWith(
                "/otp-harbor-mark.png",
                StringComparison.Ordinal) == true);
        var orbit = fingerprintStyle
            .Descendants(avalonia + "Grid")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "PART_FingerprintOrbit");
        Assert.Equal("0", orbit.Attribute("Opacity")?.Value);
        Assert.Equal(6, orbit.Elements(avalonia + "Ellipse").Count());
        Assert.All(
            orbit.Elements(avalonia + "Ellipse"),
            particle => Assert.Contains(
                particle.Attribute("Fill")?.Value,
                new[]
                {
                    "{DynamicResource BrushBiometricIconPrimary}",
                    "{DynamicResource BrushBiometricIconSecondary}"
                }));
        var scanLine = fingerprintStyle
            .Descendants(avalonia + "Border")
            .Single(element => element.Attribute(xaml + "Name")?.Value
                == "PART_FingerprintScanLine");
        Assert.Equal("{DynamicResource BrushBiometricIconPrimary}", scanLine.Attribute("Background")?.Value);
        Assert.Equal("0", scanLine.Attribute("Opacity")?.Value);

        var buttonStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "Button.biometric-unlock");
        Assert.Contains(
            buttonStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "CornerRadius"
                && setter.Attribute("Value")?.Value == "48");
        Assert.Contains(
            buttonStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "BorderThickness"
                && setter.Attribute("Value")?.Value == "2");

        var hoverStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Button.biometric-unlock:pointerover");
        Assert.Contains(
            hoverStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value
                == "{DynamicResource BrushBiometricButtonBackground}");
        Assert.Contains(
            hoverStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "BorderBrush"
                && setter.Attribute("Value")?.Value
                == "{DynamicResource BrushBiometricButtonBorder}");

        var rippleStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value.Contains(
                "PART_FingerprintRipple",
                StringComparison.Ordinal) == true);
        Assert.Contains(":pressed", rippleStyle.Attribute("Selector")?.Value);
        var rippleAnimation = rippleStyle.Descendants(avalonia + "Animation").Single();
        Assert.Equal("0:0:0.5", rippleAnimation.Attribute("Duration")?.Value);
        Assert.Equal(2, rippleAnimation.Descendants(avalonia + "KeyFrame").Count());

        var orbitHoverStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value.Contains(
                "PART_FingerprintOrbit",
                StringComparison.Ordinal) == true);
        Assert.Contains(":pointerover", orbitHoverStyle.Attribute("Selector")?.Value);
        var orbitAnimation = orbitHoverStyle.Descendants(avalonia + "Animation").Single();
        Assert.Equal("0:0:2.8", orbitAnimation.Attribute("Duration")?.Value);
        Assert.Equal("Infinite", orbitAnimation.Attribute("IterationCount")?.Value);
        Assert.Contains(
            orbitAnimation.Descendants(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "RotateTransform.Angle"
                && setter.Attribute("Value")?.Value == "360");

        var scanHoverStyle = styles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value.Contains(
                "PART_FingerprintScanLine",
                StringComparison.Ordinal) == true);
        Assert.Contains(":pointerover", scanHoverStyle.Attribute("Selector")?.Value);
        var scanAnimation = scanHoverStyle.Descendants(avalonia + "Animation").Single();
        Assert.Equal("0:0:1.8", scanAnimation.Attribute("Duration")?.Value);
        Assert.Equal("Infinite", scanAnimation.Attribute("IterationCount")?.Value);
        Assert.Contains(
            scanAnimation.Descendants(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "TranslateTransform.Y"
                && setter.Attribute("Value")?.Value == "16");
    }

    [Fact]
    public void MobileAccountPresentation_UsesStableSelectionColorAndHairlineCountdown()
    {
        var viewPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileMainView.axaml");
        var view = XDocument.Load(viewPath);
        XNamespace avalonia = "https://github.com/avaloniaui";

        var accountList = view
            .Descendants(avalonia + "ListBox")
            .Single(element =>
                element.Attribute("Classes")?.Value.Contains(
                    "mobile-accounts",
                    StringComparison.Ordinal) == true);
        Assert.Contains("accounts", accountList.Attribute("Classes")?.Value);
        Assert.Equal(
            "Hidden",
            accountList.Attribute("ScrollViewer.VerticalScrollBarVisibility")?.Value);

        var countdown = accountList
            .Descendants(avalonia + "ProgressBar")
            .Single(element => element.Attribute("Classes")?.Value == "account-countdown");
        Assert.Null(countdown.Attribute("Height"));

        var sharedStylesPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml");
        var sharedStyles = XDocument.Load(sharedStylesPath);
        var countdownStyle = sharedStyles
            .Descendants(avalonia + "Style")
            .Single(element =>
                element.Attribute("Selector")?.Value == "ProgressBar.account-countdown");
        Assert.Contains(
            countdownStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Height"
                && setter.Attribute("Value")?.Value == "1");
        Assert.Contains(
            countdownStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "MinHeight"
                && setter.Attribute("Value")?.Value == "0");
        Assert.Contains(
            countdownStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "ClipToBounds"
                && setter.Attribute("Value")?.Value == "True");

        var appPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "MobileStyles.axaml");
        var app = XDocument.Load(appPath);
        var iconStyle = app
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "Button.icon-action");
        Assert.Contains(
            iconStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "VerticalContentAlignment"
                && setter.Attribute("Value")?.Value == "Center");
    }

    [Fact]
    public void AccountLists_HideVerticalScrollBarsWithoutDisablingScrolling()
    {
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");

        foreach (var (fixtureName, listClass) in new[]
                 {
                     ("DesktopMainWindow.axaml", "desktop-accounts"),
                     ("MobileMainView.axaml", "mobile-accounts"),
                 })
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var accountList = document
                .Descendants()
                .Single(element =>
                    element.Name.LocalName.EndsWith("ListBox", StringComparison.Ordinal)
                    && element.Attribute("Classes")?.Value.Contains(
                        listClass,
                        StringComparison.Ordinal) == true);

            Assert.Equal(
                "Hidden",
                accountList.Attribute("ScrollViewer.VerticalScrollBarVisibility")?.Value);
        }
    }

    [Fact]
    public void RecentlyAddedAccount_AnimatesOnlyAReservedGoldenOutline()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var rowStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Border.account-row-container");
        Assert.Contains(
            rowStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "BorderThickness"
                && setter.Attribute("Value")?.Value == "2");

        var highlightStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Border.account-row-container.recently-added");
        var animation = highlightStyle.Descendants(avalonia + "Animation").Single();
        Assert.Equal("0:0:1", animation.Attribute("Duration")?.Value);
        Assert.Equal("None", animation.Attribute("FillMode")?.Value);
        var setters = animation.Descendants(avalonia + "Setter").ToArray();
        Assert.DoesNotContain(
            setters,
            setter => setter.Attribute("Property")?.Value == "Background");
        Assert.All(
            setters,
            setter => Assert.Equal("BorderBrush", setter.Attribute("Property")?.Value));
        Assert.Contains(
            setters,
            setter => setter.Attribute("Value")?.Value
                == "{DynamicResource BrushRecentAccountHighlight}");
    }

    [Fact]
    public void DesktopAccountRowsUseThemeAwareHoverAndPressedSurfaces()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var hoverStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "ListBox.desktop-accounts ListBoxItem:pointerover Border.account-row-container");
        Assert.Contains(
            hoverStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value == "{DynamicResource BrushAccountItemHover}");
        Assert.Contains(
            hoverStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "BorderBrush"
                && setter.Attribute("Value")?.Value == "{DynamicResource BrushAccent}");

        var pressedStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "ListBox.desktop-accounts ListBoxItem:pressed Border.account-row-container");
        Assert.Contains(
            pressedStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value == "{DynamicResource BrushSurfacePressed}");
    }

    [Fact]
    public void AccountCodeHoverUsesThemeAwareForegroundWithoutButtonOverlay()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "SharedStyles.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var hoverStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Button.row-code:pointerover");
        Assert.Contains(
            hoverStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Foreground"
                && setter.Attribute("Value")?.Value
                    == "{DynamicResource BrushAccountItemTokenHover}");

        var presenterStyle = document
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value
                == "Button.row-code:pointerover /template/ ContentPresenter#PART_ContentPresenter");
        Assert.Contains(
            presenterStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Background"
                && setter.Attribute("Value")?.Value == "Transparent");
        Assert.Contains(
            presenterStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "BorderBrush"
                && setter.Attribute("Value")?.Value == "Transparent");
    }

    [Fact]
    public void PeriodEditors_UseFiveSecondStepAndClearAffordance()
    {
        XNamespace avalonia = "https://github.com/avaloniaui";
        var fixtureDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia");

        foreach (var fixtureName in new[] { "DesktopMainWindow.axaml", "MobileMainView.axaml" })
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var periodEditor = document
                .Descendants(avalonia + "NumericUpDown")
                .Single(element =>
                    element.Attribute("Value")?.Value.Contains(
                        "EditorPeriodSeconds",
                        StringComparison.Ordinal) == true);
            Assert.Equal("5", periodEditor.Attribute("Increment")?.Value);

            var innerRightContent = periodEditor
                .Elements(avalonia + "NumericUpDown.InnerRightContent")
                .Single();
            var clearButton = innerRightContent
                .Elements(avalonia + "Button")
                .Single(element => element.Attribute("Classes")?.Value == "numeric-clear");
            Assert.Equal(
                "{Binding ClearEditorPeriodCommand}",
                clearButton.Attribute("Command")?.Value);
            Assert.Equal(
                "{Binding HasEditorPeriodSeconds}",
                clearButton.Attribute("IsVisible")?.Value);
            Assert.Equal(
                "RefocusAccountPeriodAfterClear",
                clearButton.Attribute("Click")?.Value);
        }

        foreach (var fixtureName in new[] { "DesktopMainWindow.axaml", "MobileMainView.axaml" })
        {
            var document = XDocument.Load(Path.Combine(fixtureDirectory, fixtureName));
            var searchEditor = document
                .Descendants(avalonia + "TextBox")
                .Single(element => element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "AccountSearchBox"));
            var searchContainer = searchEditor.Parent
                ?? throw new InvalidOperationException("The search editor container is missing.");
            var clearSearchButton = searchContainer
                .Elements(avalonia + "Button")
                .Single(element => element.Attribute("Command")?.Value.Contains(
                    "ClearSearchCommand",
                    StringComparison.Ordinal) == true);
            Assert.Equal(
                fixtureName == "MobileMainView.axaml"
                    ? "KeepAccountSearchFocusedAfterClear"
                    : "RefocusAccountSearchAfterClear",
                clearSearchButton.Attribute("Click")?.Value);
        }

        var mobileApp = XDocument.Load(Path.Combine(fixtureDirectory, "MobileStyles.axaml"));
        var mobilePeriodStyle = mobileApp
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "NumericUpDown.mobile-period");
        Assert.Contains(
            mobilePeriodStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "VerticalContentAlignment"
                && setter.Attribute("Value")?.Value == "Center");

        var spinnerButtonStyle = mobileApp
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value ==
                "NumericUpDown.mobile-period /template/ ButtonSpinner#PART_Spinner /template/ RepeatButton");
        Assert.Contains(
            spinnerButtonStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "MinWidth"
                && setter.Attribute("Value")?.Value == "48");

        var sharedStyles = XDocument.Load(Path.Combine(fixtureDirectory, "SharedStyles.axaml"));
        var clearStyle = sharedStyles
            .Descendants(avalonia + "Style")
            .Single(element => element.Attribute("Selector")?.Value == "Button.numeric-clear");
        Assert.Contains(
            clearStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "VerticalAlignment"
                && setter.Attribute("Value")?.Value == "Center");
        Assert.Contains(
            clearStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "HorizontalContentAlignment"
                && setter.Attribute("Value")?.Value == "Center");
        Assert.Contains(
            clearStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "VerticalContentAlignment"
                && setter.Attribute("Value")?.Value == "Center");
        Assert.Contains(
            clearStyle.Elements(avalonia + "Setter"),
            setter => setter.Attribute("Property")?.Value == "Margin"
                && setter.Attribute("Value")?.Value == "0");
    }

    [Fact]
    public void DesktopIssuerLogoSwitchesShareOneTwoWaySettingBinding()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Avalonia",
            "DesktopSettingsWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";

        var issuerLogoCheckBoxes = document
            .Descendants(avalonia + "ToggleSwitch")
            .Where(checkBox => checkBox.Attribute("IsChecked")?.Value
                == "{Binding ShowIssuerLogo, Mode=TwoWay}")
            .ToArray();

        Assert.Equal(2, issuerLogoCheckBoxes.Length);
        Assert.All(
            issuerLogoCheckBoxes,
            checkBox => Assert.Equal(
                "{Binding ShowIssuerLogo, Mode=TwoWay}",
                checkBox.Attribute("IsChecked")?.Value));
    }

    private static string BrushColor(XElement dictionary, XNamespace avalonia, string key) =>
        dictionary
            .Elements(avalonia + "SolidColorBrush")
            .Single(element => GetResourceKey(element) == key)
            .Attribute("Color")?.Value
        ?? throw new InvalidOperationException($"The {key} color is missing.");

    private static string? GetResourceKeyOrDefault(XElement element) =>
        element.Attributes()
            .SingleOrDefault(attribute => attribute.Name.LocalName == "Key")?
            .Value;

    private static string GetResourceKey(XElement element) =>
        element.Attributes().Single(attribute => attribute.Name.LocalName == "Key").Value;
}
