using System.Globalization;

namespace TOTP.Localization;

public static class LocalizationCulture
{
    public static CultureInfo English { get; } = CultureInfo.GetCultureInfo("en");

    public static CultureInfo SimplifiedChinese { get; } = CultureInfo.GetCultureInfo("zh-CN");

    public static IReadOnlyList<CultureInfo> Supported { get; } = Array.AsReadOnly(
        new[]
        {
            English, CultureInfo.GetCultureInfo("de"), CultureInfo.GetCultureInfo("fr"),
            CultureInfo.GetCultureInfo("es"), SimplifiedChinese
        });

    public static CultureInfo Resolve(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (culture.TwoLetterISOLanguageName == "zh")
        {
            for (var candidate = culture; !candidate.Equals(CultureInfo.InvariantCulture); candidate = candidate.Parent)
            {
                if (candidate.Name == "zh-Hant") return English;
                if (candidate.Name is "zh-Hans" or "zh-CN") return SimplifiedChinese;
            }

            return culture.Name == "zh" ? SimplifiedChinese : English;
        }

        return Supported.FirstOrDefault(candidate => candidate.Name == culture.TwoLetterISOLanguageName) ?? English;
    }

    public static CultureInfo Resolve(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName)) return English;
        try { return Resolve(CultureInfo.GetCultureInfo(cultureName)); }
        catch (CultureNotFoundException) { return English; }
    }
}
