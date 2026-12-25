using System.Globalization;

namespace TOTP.Localization;

public static class LocalizationCulture
{
    public static CultureInfo English { get; } = CultureInfo.GetCultureInfo("en");
    public static CultureInfo SimplifiedChinese { get; } = CultureInfo.GetCultureInfo("zh-Hans");

    public static IReadOnlyList<CultureInfo> Supported { get; } = Array.AsReadOnly(
        new[] { English, CultureInfo.GetCultureInfo("de"), CultureInfo.GetCultureInfo("fr"), CultureInfo.GetCultureInfo("es"), SimplifiedChinese });

    public static CultureInfo Resolve(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (culture.Name is "zh" or "zh-CHS")
            return SimplifiedChinese;

        for (var candidate = culture; !candidate.Equals(CultureInfo.InvariantCulture); candidate = candidate.Parent)
        {
            var supported = Supported.FirstOrDefault(item =>
                item.Name.Equals(candidate.Name, StringComparison.OrdinalIgnoreCase));
            if (supported is not null)
                return supported;
        }

        return English;
    }

    public static CultureInfo Resolve(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName)) return English;
        try { return Resolve(CultureInfo.GetCultureInfo(cultureName)); }
        catch (CultureNotFoundException) { return English; }
    }
}
