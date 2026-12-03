using System.Globalization;
using System.Windows;

namespace EasyClipBoard.Services;

/// <summary>
/// Runtime UI language. Strings live in Resources/Strings.*.xaml and are looked up
/// with DynamicResource in XAML, so swapping the dictionary updates open windows
/// without a restart. Code-behind uses <see cref="T"/> / <see cref="Format"/>.
/// </summary>
internal static class Loc
{
    public const string Auto = "auto";
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    private static string? _current;

    public static string Current => _current ??= Resolve(Auto);

    /// <summary>Turn a saved preference into a concrete language code.</summary>
    public static string Resolve(string? preference)
    {
        if (string.Equals(preference, Chinese, StringComparison.OrdinalIgnoreCase)) return Chinese;
        if (string.Equals(preference, English, StringComparison.OrdinalIgnoreCase)) return English;

        // Auto: follow Windows. Chinese UI gets Chinese, everything else English.
        var culture = CultureInfo.CurrentUICulture;
        return culture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? Chinese
            : English;
    }

    public static void Apply(string? preference)
    {
        string language = Resolve(preference);
        _current = language;

        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            var dictionaries = app.Resources.MergedDictionaries;
            var existing = dictionaries.FirstOrDefault(d =>
                d.Source?.OriginalString.Contains("Strings.", StringComparison.Ordinal) == true);

            var next = new ResourceDictionary
            {
                Source = new Uri($"Resources/Strings.{language}.xaml", UriKind.Relative)
            };

            if (existing is null) dictionaries.Add(next);
            else dictionaries[dictionaries.IndexOf(existing)] = next;
        }

        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>Look up a UI string; returns the key itself when resources are absent (self-test).</summary>
    public static string T(string key) =>
        System.Windows.Application.Current?.TryFindResource(key) as string ?? key;

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);
}
