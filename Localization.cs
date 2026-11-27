using System.Collections;
using System.Globalization;
using System.Resources;
using System.Windows;

namespace QZDL4;

internal static class Localization
{
    private static readonly ResourceManager Strings = new("QZDL4.Strings", typeof(Localization).Assembly);
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private static CultureInfo culture = English;
    private static ResourceDictionary? activeResources;

    internal sealed record LanguageOption(string Code, string Name);

    internal static IReadOnlyList<LanguageOption> Languages { get; } =
        [new("en", "English"), new("de", "Deutsch"), new("fr", "Français"), new("es", "Español"), new("it", "Italiano")];

    internal static string Code => culture.Name;

    internal static string T(string key, params object[] arguments)
    {
        var value = Strings.GetString(key, culture) ?? throw new MissingManifestResourceException($"Missing UI string: {key}");
        return arguments.Length == 0 ? value : string.Format(culture, value, arguments);
    }

    internal static void Use(string? code)
    {
        var supported = Languages.FirstOrDefault(language => language.Code == code);
        culture = supported is null ? English : CultureInfo.GetCultureInfo(supported.Code);
        CultureInfo.CurrentUICulture = culture;

        if (Application.Current is not { } application)
            return;
        var resources = new ResourceDictionary();
        foreach (DictionaryEntry entry in Strings.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true)!)
        {
            var key = (string)entry.Key;
            resources[$"Loc.{key}"] = T(key);
        }
        var dictionaries = application.Resources.MergedDictionaries;
        var index = activeResources is null ? -1 : dictionaries.IndexOf(activeResources);
        if (index < 0)
            dictionaries.Add(resources);
        else
            dictionaries[index] = resources;
        activeResources = resources;
    }
}
