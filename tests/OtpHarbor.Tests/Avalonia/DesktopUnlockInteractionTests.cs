using System.Xml.Linq;

namespace TOTP.Tests.Avalonia;

public sealed class DesktopUnlockInteractionTests
{
    [Fact]
    public void LockScreenBindsUnlockMethodsToTheAvailableActions()
    {
        var document = XDocument.Load(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Avalonia", "DesktopMainWindow.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace automation = "using:Avalonia.Automation";

        XElement Named(string name) => document.Descendants()
            .Single(element => element.Attribute(xaml + "Name")?.Value == name);

        var biometric = Named("BiometricUnlockButton");
        Assert.Equal("{Binding IsBiometricUnlockVisible}", biometric.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding QuickUnlockCommand}", biometric.Attribute("Command")?.Value);
        Assert.Equal("{Binding IsQuickUnlockAvailable}", biometric.Attribute("IsEnabled")?.Value);
        Assert.Equal("{Binding QuickUnlockActionText}", biometric.Attribute(automation + "AutomationProperties.Name")?.Value);
        Assert.Equal("{Binding IsFingerprintUnlockArtworkVisible}", Named("LockScreenFingerprint").Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding !IsFingerprintUnlockArtworkVisible}", Named("LockScreenShieldLock").Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding IsBiometricUnlockVisible}", Named("BiometricUnlockHint").Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding !IsBiometricUnlockVisible}", Named("PasswordUnlockHint").Attribute("IsVisible")?.Value);
        var passwordLink = Named("ShowPasswordUnlockLink");
        Assert.Equal("{Binding IsPasswordUnlockLinkVisible}", passwordLink.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding ShowPasswordUnlockCommand}", passwordLink.Attribute("Command")?.Value);
        Assert.Equal("{DynamicResource UseMasterPassword}", passwordLink.Attribute(automation + "AutomationProperties.Name")?.Value);
        Assert.Equal("link", passwordLink.Attribute("Classes")?.Value);
        var returnLink = Named("ReturnToBiometricUnlockLink");
        Assert.Equal("{Binding IsReturnToBiometricUnlockVisible}", returnLink.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding ReturnToQuickUnlockCommand}", returnLink.Attribute("Command")?.Value);
        Assert.Equal("{Binding !PasswordUnlock.IsBusy}", returnLink.Attribute("IsEnabled")?.Value);
        Assert.Equal("{Binding ReturnToQuickUnlockText}", returnLink.Attribute(automation + "AutomationProperties.Name")?.Value);
        Assert.Equal("link", returnLink.Attribute("Classes")?.Value);

        var card = Named("UnlockCard");
        Assert.Equal("{Binding IsUnlockVisible}", card.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding IsUnlockVisible}", Named("VaultLockHeader").Attribute("IsVisible")?.Value);
        var shield = Named("LockScreenShield");
        Assert.Equal("{Binding IsUnlockVisible}", shield.Attribute("IsVisible")?.Value);
        Assert.Equal("False", shield.Attribute("IsHitTestVisible")?.Value);
        Assert.Contains(shield, Named("LockScreenFingerprint").Ancestors());

        var password = Named("PasswordUnlockInput");
        var passwordForm = Named("PasswordUnlockForm");
        Assert.Equal("{Binding IsPasswordUnlockVisible}", passwordForm.Attribute("IsVisible")?.Value);
        Assert.Contains(passwordForm, password.Ancestors());
        Assert.Equal("{Binding PasswordUnlock.Password, Mode=TwoWay}", password.Attribute("Text")?.Value);
        Assert.Equal("{Binding !IsQuickUnlockBusy}", password.Attribute("IsEnabled")?.Value);
        var unlock = Named("MasterPasswordUnlockButton");
        Assert.Contains(passwordForm, unlock.Ancestors());
        Assert.Equal("{Binding PasswordUnlock.UnlockCommand}", unlock.Attribute("Command")?.Value);
        Assert.Equal("{DynamicResource Unlock}", unlock.Attribute(automation + "AutomationProperties.Name")?.Value);
        Assert.Equal("True", unlock.Attribute("IsDefault")?.Value);
        Assert.Equal("{Binding !IsQuickUnlockBusy}", unlock.Attribute("IsEnabled")?.Value);

        var passwordMessage = Named("PasswordUnlockValidationMessage");
        Assert.Equal("{Binding PasswordUnlock.Message}", passwordMessage.Attribute("Text")?.Value);
        Assert.Equal("Error", passwordMessage.Attribute("Severity")?.Value);
        Assert.Equal("32", Named("PasswordUnlockMessageSlot").Attribute("MinHeight")?.Value);

        var progress = Assert.Single(card.Descendants(avalonia + "ProgressBar"));
        Assert.Equal("{Binding IsQuickUnlockBusy}", progress.Attribute("IsVisible")?.Value);
        Assert.Equal("{Binding IsQuickUnlockBusy}", progress.Attribute("IsIndeterminate")?.Value);
        var message = Assert.Single(card.Descendants(), element => element.Attribute("Text")?.Value == "{Binding QuickUnlockMessage}");
        Assert.DoesNotContain(biometric, message.Ancestors());

        var scroller = Named("AuthorizationScroller");
        var visibility = scroller.Element(avalonia + "ScrollViewer.IsVisible")!.Element(avalonia + "MultiBinding")!;
        Assert.Equal("{x:Static BoolConverters.And}", visibility.Attribute("Converter")?.Value);
        Assert.Equal(new[] { "!IsShellVisible", "!IsPasswordSetupVisible" },
            visibility.Elements(avalonia + "Binding").Select(binding => binding.Attribute("Path")?.Value));
        Assert.Equal("Auto", scroller.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("540", document.Root?.Attribute("MinHeight")?.Value);

        var authorizedShell = Named("AuthorizedShell");
        Assert.Equal("{Binding IsShellVisible}", authorizedShell.Attribute("IsVisible")?.Value);
        Assert.Null(authorizedShell.Attribute("Opacity"));
        Assert.DoesNotContain(document.Descendants(avalonia + "Style"),
            element => element.Attribute("Selector")?.Value?.Contains("authorized-shell") == true);
    }
}
