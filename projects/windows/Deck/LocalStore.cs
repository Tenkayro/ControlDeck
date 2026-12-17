using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ControlDeck.Localization;

namespace ControlDeck.Deck;

public sealed record Preferences(bool Light = false, int ObsPort = 4455, string ObsSecret = "", string Accent = Preferences.DefaultAccent,
    bool? ObsAutomatic = null, bool ReduceMotion = false, bool AlwaysShowScrollbars = false, bool CheckUpdates = true)
{
    public const string DefaultAccent = "#78E0C1";
    [JsonIgnore]
    public bool UseAutomaticObs => ObsAutomatic ?? (ObsPort == 4455 && string.IsNullOrEmpty(ObsSecret));
}
public sealed record PairedDevice(string Id, string Name, string TokenHash, DateTimeOffset Added);

public sealed record LocalData(DeckProfile[] Profiles, Preferences Preferences, PairedDevice[] Devices)
{
    public static LocalData Create() => new([DeckProfile.Create()], new(), []);
}

public sealed record DeckConfiguration(string Revision, DeckProfile[] Profiles);

public sealed class LocalStore
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ControlDeck");

    private readonly object gate = new();
    private readonly string file;
    private LocalData data;
    private DeckConfiguration configuration;
    public string DirectoryPath { get; }

    public LocalStore(string directory)
    {
        DirectoryPath = directory;
        Directory.CreateDirectory(directory);
        file = Path.Combine(directory, "settings.json");
        data = File.Exists(file)
            ? JsonSerializer.Deserialize<LocalData>(File.ReadAllText(file), Json)
                ?? throw new LocalizedError("error.loadSettings")
            : LocalData.Create();
        data = data with
        {
            Profiles = data.Profiles.Select(profile => profile with
            {
                Pages = profile.Pages.Select((page, index) => index == 0 &&
                    page is { Name: "Seite 1", NameKey: null } ? page with { NameKey = "deck.pageDefault" } : page).ToArray()
            }).ToArray()
        };
        configuration = new(Guid.NewGuid().ToString("N"), data.Profiles);
    }

    public LocalData Data { get { lock (gate) return data; } }
    public DeckConfiguration Configuration { get { lock (gate) return configuration; } }

    public void Update(Func<LocalData, LocalData> change)
    {
        lock (gate)
        {
            var next = change(data);
            WriteAtomic(file, JsonSerializer.SerializeToUtf8Bytes(next, Json));
            if (!ReferenceEquals(data.Profiles, next.Profiles))
                configuration = new(Guid.NewGuid().ToString("N"), next.Profiles);
            data = next;
        }
    }

    public static string Protect(string value) => Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(value)));
    public static string Unprotect(string value) => value.Length == 0 ? "" :
        Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(value)));
    public static byte[] Protect(byte[] bytes) => ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
    public static byte[] Unprotect(byte[] bytes) => ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);

    public static void WriteAtomic(string path, byte[] bytes)
    {
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }
}
