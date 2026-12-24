using System.Globalization;
using TOTP.Avalonia.Mobile.Localization;
using TOTP.Infrastructure.Services;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed class MobileStringCatalogTests
{
    [Theory]
    [InlineData("en", "App version, license and links.", "Report issues, manage logs and view app storage.")]
    [InlineData("de", "App-Version, Lizenz und Links.", "Probleme melden, Protokolle verwalten und App-Speicher anzeigen.")]
    [InlineData("fr", "Version de l’application, licence et liens.", "Signaler un problème, gérer les journaux et afficher le stockage de l’application.")]
    [InlineData("es", "Versión de la aplicación, licencia y enlaces.", "Informar de problemas, gestionar registros y ver el almacenamiento de la aplicación.")]
    public void CategoryDescriptions_ReflectStorageUnderSupport(string locale, string info, string support)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(locale));
        Assert.Equal(info, catalog.Get(MobileStringKeys.InfoDescription));
        Assert.Equal(support, catalog.Get(MobileStringKeys.MiscSettingsDescription));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    public void SharedRecoveryFaqs_MatchDesktopWithPlatformSpecificNavigation(string locale)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var mobile = new MobileStringCatalog(culture);
        var desktop = new TOTP.Avalonia.Desktop.Localization.AvaloniaStringCatalog();
        foreach (var key in new[] { MobileStringKeys.FaqMasterPasswordRecoveryQuestion,
                     MobileStringKeys.FaqMasterPasswordRecoveryAnswer, MobileStringKeys.FaqOlderVaultsQuestion })
            Assert.Equal(desktop.Get(key, culture), mobile.Get(key));
        var answer = mobile.Get(MobileStringKeys.FaqOlderVaultsAnswer);
        Assert.Equal(locale == "es" ? desktop.Get(MobileStringKeys.FaqOlderVaultsAnswer, culture)
            .Replace("En Ajustes →", "En Configuración →", StringComparison.Ordinal)
            : desktop.Get(MobileStringKeys.FaqOlderVaultsAnswer, culture), answer);
        foreach (var key in new[] { MobileStringKeys.Settings, TOTP.Avalonia.Shared.Import.MigrationStringKeys.DataAndBackup, TOTP.Avalonia.Shared.Import.MigrationStringKeys.Title })
            Assert.Contains(mobile.Get(key), answer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Open GitHub issue")]
    [InlineData("de", "GitHub-Issue öffnen")]
    [InlineData("fr", "Ouvrir un ticket GitHub")]
    [InlineData("es", "Abrir una incidencia en GitHub")]
    public void ReportIssueAction_UsesMobileWordingFromActiveLocale(string locale, string expected)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(locale));
        Assert.Equal(expected, catalog.Get(MobileStringKeys.ReportOnGitHub));
        Assert.Equal(expected, new TOTP.Avalonia.Desktop.Localization.AvaloniaStringCatalog()
            .Get(TOTP.Avalonia.Desktop.Localization.AvaloniaStringKeys.ReportOnGitHub, CultureInfo.GetCultureInfo(locale)));
    }
    [Theory]
    [InlineData("en", "Set up quick unlock?", "Quick unlock was not enabled. You can continue using your master password.")]
    [InlineData("de", "Schnellentsperrung einrichten?", "Die Schnellentsperrung wurde nicht aktiviert. Sie können Ihr Master-Passwort weiter verwenden.")]
    [InlineData("fr", "Configurer le déverrouillage rapide ?", "Le déverrouillage rapide n’a pas été activé. Vous pouvez continuer à utiliser votre mot de passe maître.")]
    [InlineData("es", "¿Configurar el desbloqueo rápido?", "El desbloqueo rápido no se ha activado. Puede seguir usando su contraseña maestra.")]
    public void QuickUnlockOffer_UsesCompleteActiveLocaleMessages(string culture, string title, string failure)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(culture));
        Assert.Equal(title, catalog.Get(MobileStringKeys.InitialQuickUnlockTitle));
        Assert.Equal(failure, catalog.Get(MobileStringKeys.QuickUnlockNotEnabled));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("zh-CN")]
    public void GetMissingKeys_ForSupportedCulture_ReturnsNone(string cultureName)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        var missing = catalog.GetMissingKeys(CultureInfo.GetCultureInfo(cultureName));

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("en", "Automatic assignment")]
    [InlineData("de", "Automatische Zuordnung")]
    [InlineData("fr", "Attribution automatique")]
    [InlineData("es", "Asignación automática")]
    public void Get_AutomaticBrandIconUsesConciseAssignmentLabel(
        string cultureName,
        string expected)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expected, catalog.Get(MobileStringKeys.AutomaticBrandIcon));
    }

    [Theory]
    [InlineData("en", "master password", "quick-unlock")]
    [InlineData("de", "Master-Passwort", "Schnellentsperrdaten")]
    [InlineData("fr", "mot de passe principal", "déverrouillage rapide")]
    [InlineData("es", "contraseña maestra", "desbloqueo rápido")]
    public void Get_AutomaticBackupDescriptionExplainsPortableRecoveryBoundary(
        string cultureName,
        string expectedPasswordTerm,
        string expectedQuickUnlockTerm)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));
        var description = catalog.Get(MobileStringKeys.AutomaticBackupDescription);

        Assert.Contains(expectedPasswordTerm, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedQuickUnlockTerm, description, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("en", "available on GitHub", "licenses", "trademark rights", "you are responsible")]
    [InlineData("de", "auf GitHub verfügbar", "Lizenzen", "Markenrechten", "du bist")]
    [InlineData("fr", "disponible sur GitHub", "licences", "droits de marque", "vous êtes responsable")]
    [InlineData("es", "disponible en GitHub", "licencias", "derechos de marca", "eres responsable")]
    [InlineData("zh-CN", "可在 GitHub 上获取", "许可证", "商标权", "你有责任")]
    public void Get_IconOnboardingNamesBuilderAndUserResponsibility(
        string cultureName,
        string expectedGitHubAvailability,
        string expectedLicenses,
        string expectedTrademarkRights,
        string expectedResponsibility)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        var description = catalog.Get(MobileStringKeys.OnboardingIconPackDescription);

        Assert.Contains("OTP Harbor Icon Pack Builder", description, StringComparison.Ordinal);
        Assert.Contains(expectedGitHubAvailability, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedLicenses, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedTrademarkRights, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedResponsibility, description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Get_WithGermanCulture_ReturnsCompleteGermanMessage()
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo("de"));

        var message = catalog.Get(MobileStringKeys.UnlockDescription);

        Assert.Contains("Masterpasswort", message, StringComparison.Ordinal);
        Assert.DoesNotContain("encrypted local vault", message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Support & Diagnose", catalog.Get(MobileStringKeys.Miscellaneous));
        Assert.Equal(
            "Microsoft, Outlook, GitHub usw.",
            catalog.Get(MobileStringKeys.IssuerPlaceholder));
    }

    [Fact]
    public void Get_ImportExportActions_UsesClearSeparateEnglishLabels()
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo("en"));

        Assert.Equal("Import", catalog.Get(MobileStringKeys.ImportSection));
        Assert.Equal(
            "Import from Google Authenticator",
            catalog.Get(MobileStringKeys.ImportGoogleQr));
        Assert.Equal(
            "Import accounts from other formats",
            catalog.Get(MobileStringKeys.ImportAccountFile));
        Assert.Equal("Backup & Restore", catalog.Get(MobileStringKeys.BackupTitle));
        Assert.Equal("Restore", catalog.Get(MobileStringKeys.ImportBackup));
        Assert.Equal("Export", catalog.Get(MobileStringKeys.ExportSection));
        Assert.Equal("Export", catalog.Get(MobileStringKeys.ExportBackup));
        Assert.Equal("Confirm account import", catalog.Get(MobileStringKeys.ImportConfirmationTitle));
        Assert.Equal("Replace", catalog.Get(MobileStringKeys.Override));
    }

    [Theory]
    [InlineData("en", "Scan QR code", "Upload QR code image")]
    [InlineData("de", "QR-Code scannen", "QR-Code-Bild hochladen")]
    [InlineData("fr", "Scanner un code QR", "Importer une image de code QR")]
    [InlineData("es", "Escanear código QR", "Subir imagen de código QR")]
    public void Get_QrScannerActions_AreConciseAndLocalized(
        string cultureName,
        string expectedScan,
        string expectedUpload)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expectedScan, catalog.Get(MobileStringKeys.ScanQr));
        Assert.Equal(expectedUpload, catalog.Get(MobileStringKeys.UploadQrImage));
    }

    [Theory]
    [InlineData("en", "Add account", "Edit account")]
    [InlineData("de", "Konto hinzufügen", "Konto bearbeiten")]
    [InlineData("fr", "Ajouter un compte", "Modifier le compte")]
    [InlineData("es", "Añadir cuenta", "Editar cuenta")]
    public void Get_AccountEditorTitles_AreConciseAndLocalized(
        string cultureName,
        string expectedAdd,
        string expectedEdit)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expectedAdd, catalog.Get(MobileStringKeys.EditorAddTitle));
        Assert.Equal(expectedEdit, catalog.Get(MobileStringKeys.EditorEditTitle));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    public void Get_OtherFormatImportHelpNamesEverySupportedFormat(string cultureName)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        var formats = string.Join('\n',
            catalog.Get(MobileStringKeys.ImportFormatAegis),
            catalog.Get(MobileStringKeys.ImportFormatTwoFas),
            catalog.Get(MobileStringKeys.ImportFormatOtpAuth));

        Assert.Contains("Aegis", formats, StringComparison.Ordinal);
        Assert.Contains("2FAS", formats, StringComparison.Ordinal);
        Assert.Contains(".json", formats, StringComparison.Ordinal);
        Assert.Contains(".txt", formats, StringComparison.Ordinal);
        Assert.Contains(".2fas", formats, StringComparison.Ordinal);
        Assert.Contains("otpauth://", formats, StringComparison.Ordinal);
        Assert.DoesNotContain("OTP Harbor", formats, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".csv", formats, StringComparison.OrdinalIgnoreCase);

        var supportedImports = catalog.Get(MobileStringKeys.FaqImportFormatsSupported);
        foreach (var supportedExtension in ExportService.SupportedImportFileExtensions)
        {
            Assert.Contains(supportedExtension, supportedImports, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var stableFormatName in new[]
                 {
                     "Google Authenticator",
                     "OTP Harbor",
                     "otpauth://"
                 })
        {
            Assert.Contains(stableFormatName, supportedImports, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("\"entries\"", catalog.Get(MobileStringKeys.FaqImportFormatsAegisExample));
        Assert.Contains("\"services\"", catalog.Get(MobileStringKeys.FaqImportFormatsTwoFasExample));
        Assert.StartsWith("otpauth://", catalog.Get(MobileStringKeys.FaqImportFormatsOtpAuthExample));
        Assert.False(string.IsNullOrWhiteSpace(catalog.Get(MobileStringKeys.FaqImportFormatsAegisDescription)));
        Assert.False(string.IsNullOrWhiteSpace(catalog.Get(MobileStringKeys.FaqImportFormatsTwoFasDescription)));
        Assert.False(string.IsNullOrWhiteSpace(catalog.Get(MobileStringKeys.FaqImportFormatsOtpAuthDescription)));
        Assert.Contains("OTP Harbor", catalog.Get(MobileStringKeys.IconPackBuilderLink));
        Assert.Contains("Simple Icons", catalog.Get(MobileStringKeys.FaqSimpleIconsOfficialLink));
        Assert.Contains("Aegis", catalog.Get(MobileStringKeys.FaqAegisIconPackDocsLink));
        Assert.Contains("Dashboard Icons", catalog.Get(MobileStringKeys.FaqDashboardIconsLegalLink));
        Assert.Contains("OTP Harbor", catalog.Get(MobileStringKeys.FaqImportIconPacksDisclaimer));
        Assert.Contains("GitHub", catalog.Get(MobileStringKeys.FaqImportIconPacksStepDownload));
        Assert.Contains("PNG", catalog.Get(MobileStringKeys.FaqImportIconPacksCustomIconTip));
    }

    [Theory]
    [InlineData("en", "Third-party icon packs", "does not imply affiliation")]
    [InlineData("de", "Symbolpakete und benutzerdefinierte Symbole", "bedeutet weder eine Verbindung")]
    [InlineData("fr", "packs d’icônes tiers", "n’implique aucune affiliation")]
    [InlineData("es", "paquetes de iconos de terceros", "no implica afiliación")]
    public void Get_BrandIconDescriptionIncludesLocalizedOwnershipNotice(
        string cultureName,
        string expectedOpening,
        string expectedDisclaimer)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        var description = catalog.Get(MobileStringKeys.BrandIconsDescription);

        Assert.Contains(expectedOpening, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedDisclaimer, description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OTP Harbor", description, StringComparison.Ordinal);
        Assert.Contains(".otphicons", description, StringComparison.Ordinal);
        Assert.Contains(
            "otp-harbor-icons.otphicons",
            catalog.Get(MobileStringKeys.FaqImportIconPacksStepBuild),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        "en",
        "Create a master password or restore an existing backup.",
        "OTP Harbor cannot reset a forgotten master password.",
        "After setup, create an encrypted backup and store its password separately.",
        "No accounts yet. Add one manually, scan a QR code, or use Settings → Data & backup → Import accounts.",
        "Set up your first account")]
    [InlineData(
        "de",
        "Erstellen Sie ein Master-Passwort oder stellen Sie eine vorhandene Sicherung wieder her.",
        "OTP Harbor kann ein vergessenes Masterpasswort nicht zurücksetzen.",
        "Erstellen Sie nach der Einrichtung eine verschlüsselte Sicherung und bewahren Sie deren Passwort getrennt auf.",
        "Noch keine Konten. Fügen Sie eines manuell hinzu, scannen Sie einen QR-Code oder verwenden Sie Einstellungen → Daten & Backup → Konten importieren.",
        "Erstes Konto einrichten")]
    [InlineData(
        "fr",
        "Créez un mot de passe principal ou restaurez une sauvegarde existante.",
        "OTP Harbor ne peut pas réinitialiser un mot de passe principal oublié.",
        "Après la configuration, créez une sauvegarde chiffrée et conservez son mot de passe séparément.",
        "Aucun compte. Ajoutez-en un manuellement, scannez un code QR ou utilisez Paramètres → Données et sauvegarde → Importer des comptes.",
        "Configurez votre premier compte")]
    [InlineData(
        "es",
        "Crea una contraseña maestra o restaura una copia de seguridad existente.",
        "OTP Harbor no puede restablecer una contraseña maestra olvidada.",
        "Después de la configuración, cree una copia de seguridad cifrada y guarde su contraseña por separado.",
        "Aún no hay cuentas. Añada una manualmente, escanee un código QR o use Ajustes → Datos y copias de seguridad → Importar cuentas.",
        "Configure su primera cuenta")]
    public void Get_OnboardingExplainsPasswordRecoveryAndFirstAccountOptions(
        string cultureName,
        string expectedSetupDescription,
        string expectedPasswordWarning,
        string expectedBackupAdvice,
        string expectedEmptyState,
        string expectedFirstAccountHeading)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expectedSetupDescription, catalog.Get(MobileStringKeys.SetupDescription));
        Assert.Equal(expectedPasswordWarning, catalog.Get(MobileStringKeys.SetupPasswordWarning));
        Assert.Equal(expectedBackupAdvice, catalog.Get(MobileStringKeys.SetupBackupAdvice));
        Assert.Equal(expectedEmptyState, catalog.Get(MobileStringKeys.NoAccounts));
        Assert.Equal(expectedFirstAccountHeading, catalog.Get(MobileStringKeys.SetUpFirstAccount));
    }

    [Theory]
    [InlineData("en", "Showing {0} of {1} accounts")]
    [InlineData("de", "{0} von {1} Konten angezeigt")]
    [InlineData("fr", "{0} comptes affichés sur {1}")]
    [InlineData("es", "Mostrando {0} de {1} cuentas")]
    public void Get_SearchResultSummaryUsesCompleteSelectedLocale(
        string cultureName,
        string expected)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expected, catalog.Get(MobileStringKeys.SearchResultsFormat));
    }

    [Theory]
    [InlineData("en", "Copied")]
    [InlineData("de", "Kopiert")]
    [InlineData("fr", "Copié")]
    [InlineData("es", "Copiado")]
    public void Get_CodeCopiedUsesConciseSelectedLocale(string cultureName, string expected)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(expected, catalog.Get(MobileStringKeys.CodeCopied));
    }

    [Fact]
    public void Get_BiometricRecoveryMessage_UsesOnlyActiveGermanLocale()
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo("de"));

        var message = catalog.Get(MobileStringKeys.BiometricRecoveryRequired);

        Assert.Contains("Masterpasswort", message, StringComparison.Ordinal);
        Assert.Contains("biometrischen Zugriff", message, StringComparison.Ordinal);
        Assert.DoesNotContain("recovery", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApplyCulture_ChangesTheActiveLocale()
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo("en"));

        catalog.ApplyCulture("de");

        Assert.Equal("Löschen", catalog.Get(MobileStringKeys.Delete));
        Assert.Equal("Einstellungen", catalog.Get(MobileStringKeys.Settings));
    }

    [Theory]
    [InlineData("fr-FR", "Paramètres", "Utilisez votre mot de passe principal pour déverrouiller le coffre et rétablir l’accès biométrique.")]
    [InlineData("es-ES", "Configuración", "Use su contraseña maestra para desbloquear y restaurar el acceso biométrico.")]
    public void ApplyCulture_ForAdditionalLanguage_UsesOnlyTheSelectedLocale(
        string cultureName,
        string expectedSettings,
        string expectedRecoveryMessage)
    {
        var catalog = new MobileStringCatalog(CultureInfo.GetCultureInfo("en"));

        catalog.ApplyCulture(CultureInfo.GetCultureInfo(cultureName).TwoLetterISOLanguageName);

        Assert.Equal(expectedSettings, catalog.Get(MobileStringKeys.Settings));
        Assert.Equal(expectedRecoveryMessage, catalog.Get(MobileStringKeys.BiometricRecoveryRequired));
    }
}
