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
        var english = new LanguageOption(
            "en",
            _catalog.Get(AvaloniaStringKeys.EnglishLanguage, CultureInfo.GetCultureInfo("en")))
        {
            Icon = flags?.GetFlag("en")
        };
        var german = new LanguageOption(
            "de",
            _catalog.Get(AvaloniaStringKeys.GermanLanguage, CultureInfo.GetCultureInfo("de")))
        {
            Icon = flags?.GetFlag("de")
        };
        var french = new LanguageOption(
            "fr",
            _catalog.Get(AvaloniaStringKeys.FrenchLanguage, CultureInfo.GetCultureInfo("fr")))
        {
            Icon = flags?.GetFlag("fr")
        };
        var spanish = new LanguageOption(
            "es",
            _catalog.Get(AvaloniaStringKeys.SpanishLanguage, CultureInfo.GetCultureInfo("es")))
        {
            Icon = flags?.GetFlag("es")
        };
        var chinese = new LanguageOption(
            LocalizationCulture.SimplifiedChinese.Name,
            _catalog.Get(AvaloniaStringKeys.SimplifiedChineseLanguage, LocalizationCulture.SimplifiedChinese))
        {
            Icon = flags?.GetFlag(LocalizationCulture.SimplifiedChinese.Name)
        };
        SupportedLanguages = [english, german, french, spanish, chinese];
        CurrentLanguage = english;
    }

    public IReadOnlyList<LanguageOption> SupportedLanguages { get; }

    public event EventHandler? CultureChanged;

    public LanguageOption CurrentLanguage { get; private set; }

    public void ApplyCulture(string cultureName)
    {
        var requested = LocalizationCulture.Resolve(cultureName);
        var language = SupportedLanguages.First(option => option.CultureName == requested.Name);
        if (_hasAppliedCulture && language == CurrentLanguage) return;

        var resourceCulture = CultureInfo.GetCultureInfo(language.CultureName);
        var translations = AvaloniaStringKeys.All.Select(key =>
            new KeyValuePair<object, object?>(key, _catalog.Get(key, resourceCulture))).ToArray();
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

}
