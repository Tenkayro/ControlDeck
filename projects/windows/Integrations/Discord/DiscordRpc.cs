using System.Text.Json;
using ControlDeck.Deck;
using ControlDeck.Localization;

namespace ControlDeck.Integrations.Discord;

internal sealed record DiscordChoice(string Id, string Name);

internal sealed class DiscordRpc(string directory) : IDisposable
{
    private readonly DiscordOAuth oauth = new(directory);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private DiscordPipe? pipe;
    private volatile string? account;
    private volatile string? problem;
    private volatile Dictionary<string, string> states = new();
    private volatile bool reconnectRequired;

    internal event Action? Changed;
    internal IReadOnlyDictionary<string, string> States => states;
    internal object Status => new { linked = oauth.Linked, account, message = problem };

    internal async Task Monitor(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            if (!reconnectRequired && oauth.Linked && await gate.WaitAsync(0, stopping))
            {
                try
                {
                    if (!oauth.Linked || reconnectRequired) continue;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                    timeout.CancelAfter(TimeSpan.FromSeconds(15));
                    if (pipe == null || oauth.Expiring) await Connect(false, timeout.Token);
                    ReadVoice(await pipe!.Call("GET_VOICE_SETTINGS", new { }, timeout.Token));
                }
                catch (Exception error) { Failed(error); }
                finally { gate.Release(); }
            }
            await Task.Delay(TimeSpan.FromSeconds(pipe == null && oauth.Linked ? 10 : 3), stopping);
        }
    }

    internal async Task Link(bool connect, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(100));
        await gate.WaitAsync(timeout.Token);
        try
        {
            Reset();
            reconnectRequired = false;
            problem = null;
            if (connect) await Connect(true, timeout.Token);
            else oauth.Forget();
        }
        catch (Exception error) { Failed(error); }
        finally { gate.Release(); Changed?.Invoke(); }
    }

    private async Task Connect(bool interactive, CancellationToken cancel)
    {
        Reset();
        pipe = await DiscordPipe.Connect(cancel);
        var access = interactive ? await oauth.Authorize(pipe, cancel) : await oauth.Restore(cancel);
        var auth = await pipe.Call("AUTHENTICATE", new { access_token = access }, cancel);
        var scopes = auth.GetProperty("scopes").EnumerateArray().Select(s => s.GetString()).ToHashSet();
        if (!DiscordOAuth.Scopes.All(scopes.Contains)) throw new LocalizedError("discord.permissions");
        if (auth.GetProperty("application").GetProperty("id").GetString() != DiscordOAuth.ClientId)
            throw new LocalizedError("discord.reconnect");
        account = auth.GetProperty("user").GetProperty("username").GetString();
        problem = null;
        Changed?.Invoke();
    }

    internal async Task Execute(DeckKey key, Func<bool> isCurrent, CancellationToken cancel)
    {
        await Use(async (client, token) =>
        {
            void Check()
            {
                if (!isCurrent()) throw new LocalizedError("error.outdated");
            }
            switch (key.Action)
            {
                case "discord.mute":
                case "discord.deafen":
                case "discord.voiceMode":
                    var voice = await client.Call("GET_VOICE_SETTINGS", new { }, token);
                    object changes = key.Action switch
                    {
                        "discord.mute" => new { mute = !voice.GetProperty("mute").GetBoolean() },
                        "discord.deafen" => new { deaf = !voice.GetProperty("deaf").GetBoolean() },
                        _ => new { mode = new { type = PushToTalk(voice) ? "VOICE_ACTIVITY" : "PUSH_TO_TALK" } }
                    };
                    Check();
                    ReadVoice(await client.Call("SET_VOICE_SETTINGS", changes, token));
                    break;
                case "discord.textChannel":
                case "discord.voiceChannel":
                case "discord.leave":
                    var channel = key.Action == "discord.leave" ? null : DiscordActions.ChannelLink(key.Argument).Split('/')[^1];
                    Check();
                    await client.Call(key.Action == "discord.textChannel" ? "SELECT_TEXT_CHANNEL" : "SELECT_VOICE_CHANNEL",
                        new { channel_id = channel, timeout = 3000 }, token);
                    break;
                default: throw new LocalizedError("error.unavailable");
            }
            return true;
        }, cancel);
    }

    internal Task<DiscordChoice[]> Choices(string? guild, bool voice, CancellationToken cancel) =>
        Use(async (client, token) =>
        {
            var data = guild == null ? await client.Call("GET_GUILDS", new { }, token) :
                await client.Call("GET_CHANNELS", new { guild_id = guild }, token);
            return data.GetProperty(guild == null ? "guilds" : "channels").EnumerateArray()
                .Where(item => guild == null || item.GetProperty("type").GetInt32() == (voice ? 2 : 0))
                .Select(item => new DiscordChoice(item.GetProperty("id").GetString()!, item.GetProperty("name").GetString()!))
                .OrderBy(item => item.Name).ToArray();
        }, cancel);

    private async Task<T> Use<T>(Func<DiscordPipe, CancellationToken, Task<T>> work, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        if (!await gate.WaitAsync(400, timeout.Token)) throw new LocalizedError("error.busy");
        try
        {
            if (pipe == null || account == null) throw new LocalizedError(reconnectRequired ? "discord.reconnect" :
                oauth.Linked ? "discord.offline" : "discord.connectFirst");
            return await work(pipe, timeout.Token);
        }
        catch (LocalizedError ex) when (ex.Key != "discord.reconnect") { throw; }
        catch (Exception error)
        {
            Failed(error);
            throw new LocalizedError("discord.failed");
        }
        finally { gate.Release(); }
    }

    private static bool PushToTalk(JsonElement voice) =>
        voice.GetProperty("mode").GetProperty("type").GetString() == "PUSH_TO_TALK";

    private void ReadVoice(JsonElement voice) => states = new()
    {
        ["discord.mute"] = voice.GetProperty("mute").GetBoolean() ? "on" : "off",
        ["discord.deafen"] = voice.GetProperty("deaf").GetBoolean() ? "on" : "off",
        ["discord.voiceMode"] = PushToTalk(voice) ? "on" : "off"
    };

    private void Failed(Exception error)
    {
        Reset();
        reconnectRequired = error is LocalizedError { Key: "discord.reconnect" or "discord.denied" or "discord.permissions" };
        problem = error is LocalizedError localized ? localized.Message :
            Strings.Get(error is OperationCanceledException ? "discord.timeout" : "discord.failed");
        Changed?.Invoke();
    }

    private void Reset()
    {
        pipe?.Dispose();
        pipe = null;
        account = null;
        states = new();
    }

    public void Dispose()
    {
        lifetime.Cancel();
        Reset();
    }
}
