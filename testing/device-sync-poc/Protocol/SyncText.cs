using System.Globalization;
using TOTP.Localization;

namespace OtpHarbor.SyncPoc;

public static class SyncText
{
    private static readonly LocalizationCatalog Catalog = new();

    public static string Text(string key) => Catalog.Get(key, CultureInfo.CurrentUICulture);

    public static string Format(string key, params object[] values) =>
        string.Format(CultureInfo.CurrentUICulture, Text(key), values);
}
