using NAudio.CoreAudioApi;
using ControlDeck.Localization;
using Windows.Media.Control;

namespace ControlDeck.Integrations.Audio;

internal static class AudioControls
{
    internal static void Execute(string action, string argument)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(
            action == "audio.mic" ? DataFlow.Capture : DataFlow.Render, Role.Multimedia);
        using var volume = device.AudioEndpointVolume;
        switch (action)
        {
            case "audio.mute":
            case "audio.mic":
                volume.Mute = !volume.Mute;
                break;
            case "audio.up":
                volume.MasterVolumeLevelScalar = Math.Min(1, volume.MasterVolumeLevelScalar + .05f);
                break;
            case "audio.down":
                volume.MasterVolumeLevelScalar = Math.Max(0, volume.MasterVolumeLevelScalar - .05f);
                break;
            case "audio.set":
                if (!int.TryParse(argument, out var level) || level is < 0 or > 100)
                    throw new LocalizedError("error.audioLevel");
                volume.MasterVolumeLevelScalar = level / 100f;
                break;
        }
    }

    internal static void Read(Dictionary<string, string> states)
    {
        using var enumerator = new MMDeviceEnumerator();
        ReadEndpoint(DataFlow.Render, "audio.mute", true);
        ReadEndpoint(DataFlow.Capture, "audio.mic", false);

        void ReadEndpoint(DataFlow flow, string muteId, bool output)
        {
            if (!enumerator.HasDefaultAudioEndpoint(flow, Role.Multimedia))
            {
                states[muteId] = "unavailable";
                if (output)
                    foreach (var id in new[] { "audio.up", "audio.down", "audio.set" }) states[id] = "unavailable";
                return;
            }

            using var endpoint = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            using var volume = endpoint.AudioEndpointVolume;
            states[muteId] = volume.Mute ? "on" : "off";
            if (!output) return;
            var level = (int)Math.Round(volume.MasterVolumeLevelScalar * 100);
            states["audio.level"] = level.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var text = Strings.Format("status.percent", level);
            foreach (var id in new[] { "audio.up", "audio.down", "audio.set" }) states[id] = text;
        }
    }
}

internal sealed class MediaStatus
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;

    public async Task Read(Dictionary<string, string> states, CancellationToken stopping)
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(stopping);
        var status = manager.GetCurrentSession()?.GetPlaybackInfo()?.PlaybackStatus;
        if (status is not null)
            states["media.play"] = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? "on" : "off";
    }
}
