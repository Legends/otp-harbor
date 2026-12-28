namespace TOTP.Avalonia.Mobile.Platform;

public interface IMobileAccountLayoutPreference
{
    Task<bool?> ReadExpandedAsync();
    Task<bool> SaveExpandedAsync(bool expanded);
}
