using Android.Content;
using TOTP.Avalonia.Mobile.Platform;

namespace TOTP.Avalonia.Android;

internal sealed class AndroidAccountLayoutPreference(Context context) : IMobileAccountLayoutPreference
{
    private const string ExpandedKey = "expanded_account_layout";

    public Task<bool?> ReadExpandedAsync() => Task.Run<bool?>(() =>
    {
        using var preferences = OpenPreferences();
        return preferences.Contains(ExpandedKey) ? preferences.GetBoolean(ExpandedKey, false) : null;
    });

    public Task<bool> SaveExpandedAsync(bool expanded) => Task.Run(() =>
    {
        using var preferences = OpenPreferences();
        using var editor = preferences.Edit() ?? throw new InvalidOperationException("Account layout settings are unavailable.");
        editor.PutBoolean(ExpandedKey, expanded);
        return editor.Commit();
    });

    private ISharedPreferences OpenPreferences() =>
        context.GetSharedPreferences("account_appearance", FileCreationMode.Private)
        ?? throw new InvalidOperationException("Account layout settings are unavailable.");
}
