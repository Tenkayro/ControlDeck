using System.Globalization;
using ControlDeck.Localization;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace ControlDeck.Integrations.Discord;

internal static class DiscordVolume
{
    internal static bool IsVolume(string action) => action is "discord.volumeUp" or "discord.volumeDown" or "discord.volumeSet";

    internal static void Execute(string action, string argument)
    {
        var level = 0;
        if (action == "discord.volumeSet" && (!int.TryParse(argument, out level) || level is < 0 or > 100))
            throw new LocalizedError("error.audioLevel");

        if (!VisitSessions(volume => volume.Volume = action switch
            {
                "discord.volumeUp" => Math.Min(1, volume.Volume + .05f),
                "discord.volumeDown" => Math.Max(0, volume.Volume - .05f),
                _ => level / 100f
            })) throw new LocalizedError("discord.noAudioSession");
    }

    internal static void Read(Dictionary<string, string> states)
    {
        var volume = 0f;
        var active = VisitSessions(session => volume = Math.Max(volume, session.Volume));
        var status = active ? Math.Round(volume * 100).ToString(CultureInfo.InvariantCulture) : "unavailable";
        states["discord.volumeUp"] = states["discord.volumeDown"] = states["discord.volumeSet"] = status;
    }

    private static bool VisitSessions(Action<SimpleAudioVolume> visit)
    {
        var ids = DiscordActions.ProcessIds();
        if (ids.Count == 0) return false;
        var found = false;
        using var enumerator = new MMDeviceEnumerator();
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (endpoint)
            {
                var sessions = endpoint.AudioSessionManager.Sessions;
                for (var index = 0; index < sessions.Count; index++)
                {
                    using var session = sessions[index];
                    if (session.State == AudioSessionState.AudioSessionStateExpired || !ids.Contains(session.GetProcessID)) continue;
                    using var volume = session.SimpleAudioVolume;
                    visit(volume);
                    found = true;
                }
            }
        }
        return found;
    }
}
