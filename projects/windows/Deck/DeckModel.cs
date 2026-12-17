using ControlDeck.Localization;
using System.Text.Json.Serialization;

namespace ControlDeck.Deck;

public sealed record DeckKey(string Action = "", string Label = "", string Icon = "",
    string Color = "#2A353D", string Argument = "", string? Image = null, int IconSize = 100, string? IconColor = null);

public sealed record DeckPage(string Id, string Name, DeckKey[] Keys, string? NameKey = null, bool IsFolder = false,
    int Columns = 5, int TilesPerScreen = 15)
{
    public const int MaxColumns = 10;
    public const int MaxRows = 6;
    public const int MaxPerScreen = MaxColumns * MaxRows;
    public static bool ValidLayout(int columns, int capacity) =>
        columns is >= 1 and <= MaxColumns && capacity >= columns && capacity <= columns * MaxRows;

    public static DeckPage Create(string? name = null) =>
        new(Guid.NewGuid().ToString("N"), name ?? Strings.Format("deck.pageDefault", 1),
            Enumerable.Repeat(new DeckKey(), 15).ToArray(), name is null ? "deck.pageDefault" : "");

    [JsonIgnore]
    public int ScreenCount => (Keys.Length + TilesPerScreen - 1) / TilesPerScreen;

    [JsonIgnore]
    public string DisplayName => string.IsNullOrEmpty(NameKey) ? Name : Strings.Format(NameKey, 1);

    public string ScreenId(int screen) => screen == 0 ? Id : FormattableString.Invariant($"{Id}:{screen}");

    public string ScreenName(int screen) => ScreenCount == 1 ? DisplayName :
        Strings.Format("deck.screenName", DisplayName, screen + 1, ScreenCount);
}

public sealed record DeckProfile(string Id, string Name, DeckPage[] Pages, string? NameKey = null)
{
    public static DeckProfile Create(string? name = null) =>
        new(Guid.NewGuid().ToString("N"), name ?? Strings.Get("deck.profileDefault"), [DeckPage.Create()],
            name is null ? "deck.profileDefault" : null);

    [JsonIgnore]
    public string DisplayName => NameKey is null ? Name : Strings.Get(NameKey);
}

public sealed record ActionDefinition(string Id, string Icon, string Category, string LegacyIcon, bool HasArgument = false)
{
    public string LabelKey => $"action.{Id}.name";
    public string Name => Strings.Get(LabelKey);
    public string ArgumentHint => HasArgument ? Strings.Get($"action.{Id}.argument") : "";
}

internal static class NavigationActions
{
    public const string Folder = "nav.folder";
    public const string Profile = "nav.profile";
    public const string GoTo = "nav.goTo";

    public static bool HasTarget(string action) => action is Folder or Profile or GoTo;

    public static DeckPage? FindFolder(DeckProfile? profile, string id) =>
        profile?.Pages.FirstOrDefault(page => page.IsFolder && page.Id == id);
}

public static class ActionCatalog
{
    public static readonly ActionDefinition[] Items =
    [
        new(NavigationActions.Folder, "FolderOpen", "navigation", "▣"),
        new(NavigationActions.Profile, "Person", "navigation", "◉"),
        new("nav.previous", "Previous", "navigation", "←"),
        new("nav.next", "Next", "navigation", "→"),
        new(NavigationActions.GoTo, "ArrowRight", "navigation", "→"),
        new("nav.pageNumber", "NumberSymbol", "navigation", "#"),
        new("obs.record", "Record", "obs", "●"),
        new("obs.recordPause", "Pause", "obs", "Ⅱ"),
        new("obs.chapter", "Bookmark", "obs", "◆", true),
        new("obs.stream", "Live", "obs", "◉"),
        new("obs.virtualCam", "Video", "obs", "▣"),
        new("obs.replay", "ArrowClockwise", "obs", "↻"),
        new("obs.replaySave", "Save", "obs", "▣"),
        new("obs.collection", "Collections", "obs", "▣", true),
        new("obs.profile", "Person", "obs", "◉", true),
        new("obs.scene", "SlideMultiple", "obs", "▣", true),
        new("obs.source", "Eye", "obs", "◉", true),
        new("obs.mute", "SpeakerMute", "obs", "◒", true),
        new("obs.volume", "SpeakerSettings", "obs", "◕", true),
        new("obs.media", "Play", "obs", "⏯", true),
        new("obs.studio", "Window", "obs", "▣"),
        new("obs.transition", "ArrowRight", "obs", "→", true),
        new("obs.filter", "Filter", "obs", "◇", true),
        new("obs.screenshot", "Camera", "obs", "▣", true),
        new("obs.take", "ArrowSwap", "obs", "⇄"),
        new("obs.sceneTransition", "SlideMultiple", "obs", "▣", true),
        new("spotify.play", "Play", "spotify", ""),
        new("spotify.next", "Next", "spotify", ""),
        new("spotify.previous", "Previous", "spotify", ""),
        new("spotify.shuffle", "Shuffle", "spotify", ""),
        new("spotify.repeat", "Repeat", "spotify", ""),
        new("spotify.volume", "Speaker2", "spotify", "", true),
        new("spotify.collection", "Spotify", "spotify", "", true),
        new("spotify.search", "Search", "spotify", "", true),
        new("spotify.info", "Spotify", "spotify", ""),
        new("spotify.sleep", "Timer", "spotify", "", true),
        new("discord.mute", "MicOff", "discord", "◒"),
        new("discord.deafen", "SpeakerOff", "discord", "◒"),
        new("discord.voiceChannel", "Call", "discord", "◉"),
        new("discord.textChannel", "Chat", "discord", "▣"),
        new("discord.voiceMode", "SpeakerSettings", "discord", "◕"),
        new("discord.leave", "Call", "discord", "◉"),
        new("discord.devices", "SpeakerSettings", "discord", "◕"),
        new("discord.server", "People", "discord", "▣", true),
        new("discord.volumeUp", "Speaker2", "discord", "＋"),
        new("discord.volumeDown", "Speaker1", "discord", "−"),
        new("discord.volumeSet", "SpeakerSettings", "discord", "◕", true),
        new("audio.up", "Speaker2", "audio", "＋"),
        new("audio.down", "Speaker1", "audio", "−"),
        new("audio.set", "SpeakerSettings", "audio", "◕", true),
        new("audio.mute", "SpeakerOff", "audio", "◒"),
        new("audio.mic", "MicOff", "audio", "♩"),
        new("media.play", "Play", "audio", "⏯"),
        new("media.next", "Next", "audio", "⏭"),
        new("media.previous", "Previous", "audio", "⏮"),
        new("system.program", "AppFolder", "system", "▷", true),
        new("system.file", "FolderOpen", "system", "▤", true),
        new("system.web", "Globe", "system", "↗", true),
        new("system.hotkey", "Keyboard", "system", "⌘", true),
        new("system.macro", "TextBoxMore", "system", "≡", true)
    ];

    public static readonly HashSet<string> Symbols = LoadSymbols();

    private static HashSet<string> LoadSymbols()
    {
        using var stream = typeof(ActionCatalog).Assembly.GetManifestResourceStream("ControlDeck.Icons.json")!;
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!.Keys.ToHashSet();
    }

    public static ActionDefinition? Find(string id) => Array.Find(Items, item => item.Id == id);
    public static string Label(DeckKey key, string? defaultLabel = null) =>
        key.Label.Length > 0 ? key.Label : defaultLabel ?? Find(key.Action)?.Name ?? "";
    public static string LegacyIcon(DeckKey key) => key.Icon.Length > 0 && !Symbols.Contains(key.Icon)
        ? key.Icon : Find(key.Action)?.LegacyIcon ?? "";
    public static string? IconId(DeckKey key) => key.Icon.Length == 0 ? Find(key.Action)?.Icon : key.Icon switch
    {
        "★" => "Star", "✓" => "Checkmark", "♡" => "Heart", "⚙" => "Settings", "☀" => "WeatherSunny",
        "⌂" => "Home", "◆" => "Diamond", "♫" => "MusicNote2", "✦" => "Sparkle",
        _ => Symbols.Contains(key.Icon) ? key.Icon : Items.FirstOrDefault(item =>
            item.Id == key.Action && item.LegacyIcon == key.Icon)?.Icon ??
            Items.FirstOrDefault(item => item.LegacyIcon == key.Icon)?.Icon
    };
}
