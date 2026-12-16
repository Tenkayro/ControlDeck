using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ControlDeck.Deck;
using ControlDeck.Localization;

namespace ControlDeck.Integrations.Obs;

internal static class ObsSetup
{
    internal sealed record Endpoint(int Port, string Password);

    private const int DefaultPort = 4455;
    private const string Section = "[OBSWebSocket]";
    private static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");

    internal static Endpoint? Discover(string? directory = null) => Load(directory ?? DefaultDirectory)?.ReadEndpoint();

    internal static string Enable() => Enable(DefaultDirectory, IsRunning);

    internal static string Enable(string directory, Func<bool> isRunning)
    {
        var configuration = Load(directory) ?? throw new LocalizedError("obs.setupFirstLaunch");
        if (configuration.ReadEndpoint() is not null) return "obs.setupAlreadyEnabled";
        if (isRunning()) throw new LocalizedError("obs.setupCloseObs");
        configuration.Enable();
        return "obs.setupStartObs";
    }

    private static bool IsRunning()
    {
        var processes = Process.GetProcessesByName("obs64");
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    private static Configuration? Load(string root)
    {
        var path = Path.Combine(root, "plugin_config", "obs-websocket", "config.json");
        if (File.Exists(path)) return new Configuration(path, JsonNode.Parse(File.ReadAllText(path))!.AsObject());

        foreach (var name in new[] { "user.ini", "global.ini" })
        {
            path = Path.Combine(root, name);
            if (!File.Exists(path)) continue;
            var lines = File.ReadAllLines(path);
            var start = Array.FindIndex(lines, line => line.Trim().Equals(Section, StringComparison.OrdinalIgnoreCase));
            if (start < 0) continue;
            var end = Array.FindIndex(lines, start + 1, line => line.TrimStart().StartsWith('['));
            return new Configuration(path, lines, start + 1, end < 0 ? lines.Length : end);
        }
        return null;
    }

    private sealed class Configuration(string path)
    {
        private readonly JsonObject? json;
        private readonly string[] lines = [];
        private readonly int start;
        private readonly int end;

        public Configuration(string path, JsonObject json) : this(path) => this.json = json;
        public Configuration(string path, string[] lines, int start, int end) : this(path) =>
            (this.lines, this.start, this.end) = (lines, start, end);

        private string? Get(string key, string jsonKey)
        {
            if (json is not null) return json[jsonKey]?.ToString();
            for (var index = start; index < end; index++)
            {
                var separator = lines[index].IndexOf('=');
                if (separator >= 0 && lines[index][..separator].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    return lines[index][(separator + 1)..];
            }
            return null;
        }

        private int Port => int.TryParse(Get("ServerPort", "server_port"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 ? port : DefaultPort;

        private string Password => Get("ServerPassword", "server_password") ?? "";

        public Endpoint? ReadEndpoint()
        {
            if (!Enabled(Get("ServerEnabled", "server_enabled"))) return null;
            var auth = Get("AuthRequired", "auth_required");
            return new Endpoint(Port, auth is null || Enabled(auth) ? Password : "");
        }

        public void Enable()
        {
            var password = Password;
            if (string.IsNullOrWhiteSpace(password)) password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            if (json is not null)
            {
                json["server_enabled"] = true;
                json["auth_required"] = true;
                json["server_port"] = Port;
                json["server_password"] = password;
                json["first_load"] = false;
                LocalStore.WriteAtomic(path, Encoding.UTF8.GetBytes(json.ToJsonString()));
                return;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ServerEnabled"] = "true", ["AuthRequired"] = "true", ["FirstLoad"] = "false",
                ["ServerPort"] = Port.ToString(CultureInfo.InvariantCulture), ["ServerPassword"] = password
            };
            var kept = lines[start..end].Where(line => !values.ContainsKey(line.Split('=', 2)[0].Trim()));
            var output = lines[..start].Concat(kept).Concat(values.Select(item => $"{item.Key}={item.Value}")).Concat(lines[end..]);
            LocalStore.WriteAtomic(path, Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, output) + Environment.NewLine));
        }

        private static bool Enabled(string? value) => value?.Trim() is { } text &&
            (text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase));
    }
}
