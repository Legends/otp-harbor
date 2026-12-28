using System.Globalization;
using Avalonia.Controls;
using TOTP.Localization;

namespace TOTP.Avalonia.Desktop.Localization;

public sealed class AvaloniaLocalizationService : IAvaloniaLocalizationService
{
    private readonly IResourceDictionary _resources;
    private readonly AvaloniaStringCatalog _catalog;
    private bool _hasAppliedCulture;

    public AvaloniaLocalizationService(
        IResourceDictionary resources,
        AvaloniaStringCatalog catalog,
        ILanguageFlagProvider? flags = null)
    {
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        SupportedLanguages =
        [
            CreateLanguage("en", AvaloniaStringKeys.EnglishLanguage, flags),
            CreateLanguage("de", AvaloniaStringKeys.GermanLanguage, flags),
            CreateLanguage("fr", AvaloniaStringKeys.FrenchLanguage, flags),
            CreateLanguage("es", AvaloniaStringKeys.SpanishLanguage, flags),
            CreateLanguage(LocalizationCulture.SimplifiedChinese.Name, AvaloniaStringKeys.SimplifiedChineseLanguage, flags)
        ];
        CurrentLanguage = SupportedLanguages[0];
    }

    public IReadOnlyList<LanguageOption> SupportedLanguages { get; }

    public event EventHandler? CultureChanged;

    public LanguageOption CurrentLanguage { get; private set; }

    public void ApplyCulture(string cultureName)
    {
        var requested = LocalizationCulture.Resolve(cultureName);
        var language = SupportedLanguages.First(option => option.CultureName == requested.Name);
        if (_hasAppliedCulture && language == CurrentLanguage) return;

        var translations = AvaloniaStringKeys.All.Select(key =>
            new KeyValuePair<object, object?>(key, _catalog.Get(key, requested))).ToArray();
        CurrentLanguage = language;
        if (_resources is ResourceDictionary dictionary)
            dictionary.SetItems(translations);
        else
            foreach (var translation in translations)
                _resources[translation.Key] = translation.Value;
        _hasAppliedCulture = true;
        CultureChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetString(string key) =>
        _catalog.Get(key, CultureInfo.GetCultureInfo(CurrentLanguage.CultureName));

    private LanguageOption CreateLanguage(string name, string labelKey, ILanguageFlagProvider? flags) =>
        new(name, _catalog.Get(labelKey, CultureInfo.GetCultureInfo(name)))
        {
            Icon = flags?.GetFlag(name)
        };
}
