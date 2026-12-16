using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using ControlDeck.Deck;
using ControlDeck.Integrations.SystemActions;
using ControlDeck.Localization;

namespace ControlDeck.Integrations.Discord;

internal static partial class DiscordActions
{
    private static readonly string[] ProcessNames = ["Discord", "DiscordPTB", "DiscordCanary", "DiscordDevelopment"];
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(5) };

    internal static bool IsHold(string action) => action is "discord.pushToTalk" or "discord.pushToMute";

    internal static async Task<ActionNotice?> Execute(DeckKey key, CancellationToken stopping)
    {
        switch (key.Action)
        {
            case "discord.textChannel":
            case "discord.voiceChannel":
                WindowsActions.Open(ChannelLink(key.Argument));
                break;
            case "discord.devices":
                WindowsActions.Open("ms-settings:apps-volume");
                break;
            case "discord.server":
                return await ReadInvite(InviteCode(key.Argument), stopping);
            case "discord.volumeUp":
            case "discord.volumeDown":
            case "discord.volumeSet":
                DiscordVolume.Execute(key.Action, key.Argument);
                break;
            case "discord.inbox":
                Send("Ctrl+I", requireForeground: true);
                break;
            case "discord.mute":
            case "discord.deafen":
            case "discord.soundboard":
                var fallback = key.Action switch
                {
                    "discord.mute" => "Ctrl+Shift+M",
                    "discord.deafen" => "Ctrl+Shift+D",
                    _ => "Ctrl+Oem3"
                };
                var usesDefault = string.IsNullOrWhiteSpace(key.Argument);
                Send(usesDefault ? fallback : key.Argument, usesDefault && key.Action != "discord.soundboard");
                break;
            case "discord.video":
            case "discord.stream":
            case "discord.voiceMode":
                Send(RequireChord(key.Argument), requireForeground: false);
                break;
            case "discord.pushToTalk":
            case "discord.pushToMute":
                throw new LocalizedError("discord.holdNeedsUpdate");
            default:
                throw new LocalizedError("error.unavailable");
        }
        return null;
    }

    internal static Action BeginHold(DeckKey key)
    {
        if (!IsHold(key.Action)) throw new LocalizedError("error.unavailable");
        var shortcut = RequireChord(key.Argument);
        if (ProcessIds().Count == 0) throw new LocalizedError("discord.offline");
        return WindowsActions.HoldShortcut(shortcut);
    }

    internal static string ChannelLink(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || !uri.IsDefaultPort || uri.UserInfo.Length > 0 ||
            !(uri.Scheme == "https" && uri.Host is "discord.com" or "discordapp.com" || uri.Scheme == "discord" && uri.Host == "-"))
            throw new LocalizedError("discord.channelLink");

        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 3 || parts[0] != "channels" || !IsId(parts[1]) || !IsId(parts[2]))
            throw new LocalizedError("discord.channelLink");
        return $"discord://-/channels/{parts[1]}/{parts[2]}";
    }

    private static bool IsId(string value) => value.Length is >= 17 and <= 20 &&
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;

    internal static string InviteCode(string value)
    {
        value = value.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0)
                throw new LocalizedError("discord.invite");
            var path = uri.AbsolutePath.Trim('/');
            if (uri.Host == "discord.gg") value = path;
            else if (uri.Host is "discord.com" or "discordapp.com" && path.StartsWith("invite/", StringComparison.Ordinal))
                value = path[7..];
            else throw new LocalizedError("discord.invite");
        }
        if (!InvitePattern().IsMatch(value)) throw new LocalizedError("discord.invite");
        return value;
    }

    private static async Task<ActionNotice> ReadInvite(string code, CancellationToken stopping)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://discord.com/api/v10/invites/{code}?with_counts=true");
        request.Headers.UserAgent.ParseAdd("DiscordBot (https://github.com/Tenkayro/ControlDeck, 1.0)");
        using var response = await Http.SendAsync(request, stopping);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) throw new LocalizedError("discord.inviteExpired");
        response.EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(stopping));
        var root = result.RootElement;
        if (!root.TryGetProperty("guild", out var guild) || !guild.TryGetProperty("name", out var name) ||
            !root.TryGetProperty("approximate_member_count", out var members) || !members.TryGetInt32(out var count) ||
            !root.TryGetProperty("approximate_presence_count", out var presence) || !presence.TryGetInt32(out var online))
            throw new LocalizedError("discord.inviteStatsUnavailable");
        return new ActionNotice("discord.serverStats", name.GetString() ?? "Discord", count, online);
    }

    internal static HashSet<uint> ProcessIds()
    {
        var ids = new HashSet<uint>();
        foreach (var name in ProcessNames)
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process) ids.Add((uint)process.Id);
            }
        return ids;
    }

    private static void Send(string chord, bool requireForeground)
    {
        var ids = ProcessIds();
        if (ids.Count == 0) throw new LocalizedError("discord.offline");
        if (requireForeground)
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out var id);
            if (!ids.Contains(id)) throw new LocalizedError("discord.foreground");
        }
        WindowsActions.SendShortcut(chord);
    }

    private static string RequireChord(string chord) => !string.IsNullOrWhiteSpace(chord)
        ? chord : throw new LocalizedError("discord.configureShortcut");

    [GeneratedRegex("\\A[A-Za-z0-9_-]{1,32}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex InvitePattern();

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}
