using System.Globalization;
using System.Text.Json;

namespace ControlDeck.Localization;

public static class Strings
{
    private static readonly Dictionary<string, string> Values = Load();

    internal static IReadOnlyDictionary<string, string> All => Values;
    public static string Get(string key) => Values.GetValueOrDefault(key, key);
    public static string Format(string key, params object?[] values) =>
        string.Format(CultureInfo.CurrentUICulture, Get(key), values);

    private static Dictionary<string, string> Load()
    {
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        var culture = CultureInfo.CurrentUICulture;
        var locales = new Stack<string>();
        for (; culture != CultureInfo.InvariantCulture; culture = culture.Parent)
            locales.Push(culture.Name);
        foreach (var locale in new[] { "en" }.Concat(locales).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var file = typeof(Strings).Assembly.GetManifestResourceStream($"ControlDeck.Localization.{locale}.json");
            if (file is null) continue;
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(file)!)
                strings[key] = value;
        }
        return strings;
    }
}

[Microsoft.UI.Xaml.Markup.MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed class TextExtension : Microsoft.UI.Xaml.Markup.MarkupExtension
{
    public string Key { get; set; } = "";
    protected override object ProvideValue() => Strings.Get(Key);
}

internal sealed class LocalizedError(string key, params object?[] arguments) : Exception(Strings.Format(key, arguments))
{
    public string Key { get; } = key;
    public object?[] Arguments { get; } = arguments;
}
