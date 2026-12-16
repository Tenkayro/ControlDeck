using ControlDeck.Deck;
using ControlDeck.Localization;
using OBSWebsocketDotNet;
using System.Diagnostics;

namespace ControlDeck.Integrations.Obs;

internal sealed class ObsControls : IDisposable
{
    private readonly OBSWebsocket client = new() { WSTimeout = TimeSpan.FromSeconds(1) };
    private Preferences? settings;
    private long nextConnect;

    public void Execute(string action, string argument)
    {
        if (!client.IsConnected) throw new LocalizedError("error.obsOffline");
        switch (action)
        {
            case "obs.record": client.ToggleRecord(); break;
            case "obs.stream": client.ToggleStream(); break;
            case "obs.scene": client.SetCurrentProgramScene(RequireName(argument)); break;
            case "obs.mute": client.ToggleInputMute(RequireName(argument)); break;
        }
    }

    public void Read(Preferences configuration, string[] ids, Dictionary<string, string> states)
    {
        foreach (var id in ids) states[id] = "unavailable";
        if (ids.Length == 0)
        {
            if (settings is not null) client.Disconnect();
            settings = null;
            return;
        }
        if (settings is null || settings.ObsPort != configuration.ObsPort || settings.ObsSecret != configuration.ObsSecret)
        {
            if (settings is not null) client.Disconnect();
            settings = configuration;
            nextConnect = 0;
        }
        if (!client.IsConnected && Stopwatch.GetTimestamp() >= nextConnect)
        {
            nextConnect = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            client.ConnectAsync($"ws://127.0.0.1:{settings.ObsPort}", LocalStore.Unprotect(settings.ObsSecret));
        }
        if (!client.IsConnected) return;

        if (ids.Contains("obs.record"))
            Set("obs.record", () => client.GetRecordStatus().IsRecording);
        if (ids.Contains("obs.stream"))
            Set("obs.stream", () => client.GetStreamStatus().IsActive);
        var scenes = ids.Where(id => id.StartsWith("obs.scene:")).ToArray();
        if (scenes.Length > 0)
        {
            try
            {
                var current = client.GetCurrentProgramScene();
                foreach (var scene in scenes) states[scene] = current == scene[10..] ? "on" : "off";
            }
            catch (Exception error) { Debug.WriteLine(error); }
        }
        foreach (var id in ids.Where(id => id.StartsWith("obs.mute:")))
            Set(id, () => client.GetInputMute(id[9..]));

        void Set(string id, Func<bool> read)
        {
            try { states[id] = read() ? "on" : "off"; }
            catch (Exception error) { Debug.WriteLine(error); }
        }
    }

    private static string RequireName(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new LocalizedError("error.obsName") : name;

    public void Dispose() => client.Disconnect();
}
