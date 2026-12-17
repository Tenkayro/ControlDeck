using System.Diagnostics;
using ControlDeck.Deck;
using ControlDeck.Localization;
using ControlDeck.Integrations.Audio;
using ControlDeck.Integrations.Discord;
using ControlDeck.Integrations.Obs;
using ControlDeck.Integrations.SystemActions;
using ControlDeck.Monitoring;

namespace ControlDeck.Integrations;

internal sealed record ActionNotice(string Key, params object?[] Arguments);

internal sealed class ActionRuntime : IDisposable
{
    private readonly LocalStore store;
    private readonly ObsControls obs = new();
    private readonly HardwareMonitor hardware = new();
    private readonly MediaStatus media = new();
    private readonly SemaphoreSlim execution = new(1);
    private readonly object obsGate = new();
    private HardwareStatus hardwareStatus = new();
    private Dictionary<string, string> actionStates = new();

    internal DiscordRpc Discord { get; }

    public ActionRuntime(LocalStore store)
    {
        this.store = store;
        Discord = new(store.DirectoryPath);
    }
    public HardwareStatus Hardware => Volatile.Read(ref hardwareStatus);
    public IReadOnlyDictionary<string, string> States => Volatile.Read(ref actionStates);

    public static string StateId(DeckKey key) => ObsActionOptions.For(key.Action).Length > 0
        ? key.Action + ":" + key.Argument : key.Action;

    public async Task Monitor(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            Volatile.Write(ref hardwareStatus, hardware.Sample());
            var states = new Dictionary<string, string>(StringComparer.Ordinal);
            try { AudioControls.Read(states); }
            catch (Exception error) { Debug.WriteLine(error); }
            if (store.Configuration.Profiles.SelectMany(profile => profile.Pages).SelectMany(page => page.Keys)
                .Any(key => DiscordVolume.IsVolume(key.Action)))
            {
                try { DiscordVolume.Read(states); }
                catch (Exception error) { Debug.WriteLine(error); }
            }
            try { await media.Read(states, stopping); }
            catch (Exception error) { Debug.WriteLine(error); }
            Volatile.Write(ref actionStates, states);
        }
        while (await timer.WaitForNextTickAsync(stopping));
    }

    private Dictionary<string, string> obsStates = new();
    public IReadOnlyDictionary<string, string> ObsStates => Volatile.Read(ref obsStates);

    public async Task MonitorObs(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            var data = store.Data;
            var keys = data.Profiles.SelectMany(profile => profile.Pages).SelectMany(page => page.Keys)
                .Where(key => key.Action.StartsWith("obs.", StringComparison.Ordinal)).DistinctBy(StateId).ToArray();
            if (System.Threading.Monitor.TryEnter(obsGate))
            {
                try
                {
                    var states = new Dictionary<string, string>(StringComparer.Ordinal);
                    obs.Read(data.Preferences, keys, states, stopping);
                    Volatile.Write(ref obsStates, states);
                }
                catch (Exception error) { Debug.WriteLine(error); Volatile.Write(ref obsStates, new()); }
                finally { System.Threading.Monitor.Exit(obsGate); }
            }
        }
        while (await timer.WaitForNextTickAsync(stopping));
    }

    internal string[] ObsChoices(string action, string field, string dependency)
    {
        if (!System.Threading.Monitor.TryEnter(obsGate, 250)) return [];
        try { return obs.Choices(action, field, dependency); }
        catch (Exception) { return []; }
        finally { System.Threading.Monitor.Exit(obsGate); }
    }

    public async Task<(LocalizedError? Error, ActionNotice? Notice)> Execute(DeckKey key, Func<bool> isCurrent, CancellationToken cancel)
    {
        if (!execution.Wait(0)) return (new("error.busy"), null);
        try
        {
            cancel.ThrowIfCancellationRequested();
            if (!isCurrent()) return (new("error.outdated"), null);
            if (key.Action.StartsWith("audio.")) AudioControls.Execute(key.Action, key.Argument);
            else if (key.Action.StartsWith("discord.", StringComparison.Ordinal))
                return (null, await DiscordActions.Execute(Discord, key, isCurrent, cancel));
            else if (key.Action.StartsWith("obs."))
            {
                if (!System.Threading.Monitor.TryEnter(obsGate)) return (new("error.obsBusy"), null);
                try { obs.Execute(key); }
                finally { System.Threading.Monitor.Exit(obsGate); }
            }
            else await WindowsActions.Execute(key.Action, key.Argument, cancel);
            return (null, null);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            return (error switch
            {
                LocalizedError localized => localized,
                _ when key.Action.StartsWith("obs.") => new("error.obsFailed"),
                _ when key.Action.StartsWith("audio.") => new("error.audioUnavailable"),
                _ when key.Action.StartsWith("discord.") => new("discord.failed"),
                _ => new("error.actionFailed")
            }, null);
        }
        finally { execution.Release(); }
    }

    public void Dispose()
    {
        lock (obsGate) obs.Dispose();
        Discord.Dispose();
        hardware.Dispose();
        execution.Dispose();
    }
}
