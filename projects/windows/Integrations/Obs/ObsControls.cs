using System.Diagnostics;
using ControlDeck.Deck;
using ControlDeck.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OBSWebsocketDotNet;

namespace ControlDeck.Integrations.Obs;

internal sealed class ObsControls : IDisposable
{
    private readonly OBSWebsocket client = new() { WSTimeout = TimeSpan.FromSeconds(1) };
    private Preferences? preferences;
    private ObsSetup.Endpoint? endpoint;
    private HashSet<string>? supported;
    private long nextDiscovery;
    private long nextConnect;

    internal void Execute(DeckKey key)
    {
        if (!client.IsConnected) throw new LocalizedError("error.obsOffline");
        new ObsActions(Send).Execute(key);
    }

    internal string[] Choices(string action, string field, string dependency) => client.IsConnected
        ? new ObsActions(Send).Choices(action, field, dependency) : [];

    internal void Read(Preferences configuration, DeckKey[] keys, Dictionary<string, string> states, CancellationToken stopping)
    {
        if (keys.Length == 0)
        {
            if (preferences is not null) Dispose();
            preferences = null;
            endpoint = null;
            return;
        }

        RefreshConnection(configuration);
        var responses = new Dictionary<(string, string?), JObject>();
        var actions = new ObsActions((request, data) =>
        {
            var id = (request, data?.ToString(Formatting.None));
            if (!responses.TryGetValue(id, out var response)) responses[id] = response = Send(request, data);
            return response;
        });
        foreach (var key in keys)
        {
            if (stopping.IsCancellationRequested) return;
            var id = ActionRuntime.StateId(key);
            if (!client.IsConnected) { states[id] = "unavailable"; continue; }
            try
            {
                if (actions.Read(key) is { } state) states[id] = state;
            }
            catch (Exception)
            {
                states[id] = "unavailable";
            }
        }
    }

    private JObject Send(string request, JObject? data)
    {
        if (supported is not null && !supported.Contains(request)) throw new LocalizedError("obs.unsupported");
        return client.SendRequest(request, data);
    }

    private void RefreshConnection(Preferences configuration)
    {
        var now = Stopwatch.GetTimestamp();
        if (preferences != configuration || now >= nextDiscovery)
        {
            nextDiscovery = now + 5 * Stopwatch.Frequency;
            preferences = configuration;
            ObsSetup.Endpoint? discovered;
            try
            {
                discovered = configuration.UseAutomaticObs ? ObsSetup.Discover() :
                    new(configuration.ObsPort, LocalStore.Unprotect(configuration.ObsSecret));
            }
            catch (Exception error)
            {
                Debug.WriteLine(error.GetType().Name);
                discovered = null;
            }
            if (discovered != endpoint)
            {
                client.Disconnect();
                supported = null;
                endpoint = discovered;
                nextConnect = 0;
            }
        }

        if (!client.IsConnected && endpoint is { } target && now >= nextConnect)
        {
            nextConnect = now + 5 * Stopwatch.Frequency;
            supported = null;
            try { client.ConnectAsync($"ws://127.0.0.1:{target.Port}", target.Password); }
            catch (Exception error) { Debug.WriteLine(error.GetType().Name); }
        }
        if (client.IsConnected && supported is null)
        {
            try
            {
                supported = client.SendRequest("GetVersion")["availableRequests"]?.Values<string>().OfType<string>()
                    .ToHashSet(StringComparer.Ordinal);
            }
            catch (Exception error) { Debug.WriteLine(error.GetType().Name); }
        }
    }

    public void Dispose() => client.Disconnect();
}
