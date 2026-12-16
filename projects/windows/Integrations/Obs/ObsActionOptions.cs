using System.Globalization;
using System.Text.Json;
using ControlDeck.Localization;

namespace ControlDeck.Integrations.Obs;

internal sealed record ObsField(string Name, string[]? Choices = null, bool Optional = false,
    int? Minimum = null, int Maximum = 0, string Default = "")
{
    public string Label => Strings.Get("obs.field." + Name);

    public bool IsValid(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Optional;
        if (Choices is not null) return Choices.Contains(value, StringComparer.Ordinal);
        return Minimum is not { } minimum || (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            && number >= minimum && number <= Maximum);
    }
}

internal static class ObsActionOptions
{
    private const string Prefix = "obs:";
    private static readonly ObsField Scene = new("scene");
    private static readonly ObsField Input = new("input");
    private static readonly ObsField Source = new("source");
    private static readonly ObsField Transition = new("transition");
    private static readonly ObsField Duration = new("duration", Optional: true, Minimum: 50, Maximum: 20000);
    private static readonly Dictionary<string, ObsField[]> Options = new(StringComparer.Ordinal)
    {
        ["obs.chapter"] = [new("chapter", Optional: true)],
        ["obs.collection"] = [new("collection")],
        ["obs.profile"] = [new("profile")],
        ["obs.scene"] = [Scene, new("mode", ["program", "preview"], Default: "program")],
        ["obs.source"] = [Scene, Source],
        ["obs.mute"] = [Input, new("mode", ["toggle", "mute", "unmute"], Default: "toggle")],
        ["obs.volume"] = [Input, new("mode", ["set", "increase", "decrease"], Default: "set"),
            new("volume", Minimum: 0, Maximum: 100, Default: "50")],
        ["obs.media"] = [Input, new("mode", ["playPause", "play", "pause", "restart", "stop", "next", "previous"], Default: "playPause")],
        ["obs.transition"] = [Transition, Duration],
        ["obs.filter"] = [Source, new("filter")],
        ["obs.screenshot"] = [Source with { Optional = true }],
        ["obs.sceneTransition"] = [Scene, Transition with { Optional = true }, Duration]
    };

    internal static ObsField[] For(string? action) => action is not null && Options.TryGetValue(action, out var fields) ? fields : [];

    internal static Dictionary<string, string> Read(string action, string raw)
    {
        // Existing OBS scene and mute tiles stored just the name.
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (raw.StartsWith(Prefix + "{", StringComparison.Ordinal))
            values = JsonSerializer.Deserialize<Dictionary<string, string>>(raw[Prefix.Length..]) ?? values;
        else if (action is "obs.scene" or "obs.mute") values[For(action)[0].Name] = raw;

        return For(action).ToDictionary(field => field.Name, field => values.GetValueOrDefault(field.Name) ?? field.Default,
            StringComparer.Ordinal);
    }

    internal static string Write(Dictionary<string, string> values) => Prefix + JsonSerializer.Serialize(values);

    internal static Dictionary<string, string> Required(string action, string raw)
    {
        var values = Read(action, raw);
        if (For(action).Any(field => !field.IsValid(values[field.Name]))) throw new LocalizedError("obs.configureFirst");
        return values;
    }
}
