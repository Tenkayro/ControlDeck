using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ControlDeck.Deck;
using ControlDeck.Integrations;
using ControlDeck.Integrations.Discord;
using ControlDeck.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ControlDeck.Networking;

internal sealed class DeckServer : IAsyncDisposable
{
    internal const int Port = 47831;
    internal const int MaxConfigurationBytes = 6 * 1024 * 1024;
    internal static readonly int MaxTileCount = MaxConfigurationBytes /
        JsonSerializer.SerializeToUtf8Bytes(WireKey(new DeckKey()), LocalStore.Json).Length;
    private static readonly DeckKey EmptyKey = new();
    private readonly LocalStore store;
    private readonly ActionRuntime runtime;
    private readonly X509Certificate2 certificate;
    private readonly WebApplication application;
    private readonly CancellationTokenSource stopping = new();
    private readonly ConcurrentDictionary<string, Session> sessions = new();
    private Task? monitoring;
    private Task? obsMonitoring;
    public Pairing Pairing { get; }
    internal string[] ObsChoices(string action, string field, string dependency) => runtime.ObsChoices(action, field, dependency);

    public DeckServer(LocalStore store)
    {
        this.store = store;
        runtime = new(store);
        certificate = Pairing.Certificate(store);
        Pairing = new(store, certificate.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant());
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [],
            ApplicationName = typeof(DeckServer).Assembly.GetName().Name,
            ContentRootPath = store.DirectoryPath
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.AddServerHeader = false;
            server.Limits.MaxRequestBodySize = 1024;
            server.ListenAnyIP(Port, endpoint =>
            {
                endpoint.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
                endpoint.UseHttps(certificate);
            });
        });
        application = builder.Build();
        application.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10) });
        application.MapPost("/pair", (Func<HttpContext, Task<IResult>>)Pair);
        application.MapGet("/deck", Connect);
    }

    public async Task Start()
    {
        await application.StartAsync();
        monitoring = Task.Run(() => runtime.Monitor(stopping.Token));
        obsMonitoring = Task.Run(() => runtime.MonitorObs(stopping.Token));
    }

    public void Revoke(string id)
    {
        Pairing.Revoke(id);
        if (sessions.TryGetValue(id, out var session)) session.Cancel();
    }

    private async Task<IResult> Pair(HttpContext context)
    {
        PairRequest? request;
        try { request = await context.Request.ReadFromJsonAsync<PairRequest>(LocalStore.Json, context.RequestAborted); }
        catch (JsonException) { return Results.BadRequest(); }
        catch (InvalidOperationException) { return Results.BadRequest(); }
        if (request?.Code is not { Length: 64 } code || request.Name?.Trim() is not { Length: > 0 and <= 80 } name)
            return Results.BadRequest();
        var token = Pairing.Pair(code, name);
        return token is null ? Results.Unauthorized() : Results.Json(new { token }, LocalStore.Json);
    }

    private async Task Connect(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        var device = authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? Pairing.Authenticate(authorization[7..]) : null;
        if (device is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var session = new Session(socket, context.RequestAborted, stopping.Token);
        sessions.AddOrUpdate(device.Id, session, (_, previous) =>
        {
            previous.Cancel();
            return session;
        });
        if (!Pairing.IsPaired(device.Id)) session.Cancel();

        try
        {
            var send = Publish(session);
            var receive = Receive(session, device.Id);
            await Task.WhenAny(send, receive);
            session.Cancel();
            await Task.WhenAll(send, receive);
        }
        catch (Exception error) when (error is OperationCanceledException or WebSocketException or IOException or JsonException)
        {
            Debug.WriteLine(error);
        }
        finally { sessions.TryRemove(new KeyValuePair<string, Session>(device.Id, session)); }
    }

    private async Task Publish(Session session)
    {
        string? revision = null;
        using var interval = new PeriodicTimer(TimeSpan.FromMilliseconds(750));
        do
        {
            var configuration = store.Configuration;
            if (configuration.Revision != revision)
            {
                var message = ConfigurationMessage(configuration);
                if (message.Length > MaxConfigurationBytes)
                    throw new InvalidDataException(Strings.Get("error.deckSize"));
                await session.Send(message);
                revision = configuration.Revision;
            }

            var states = runtime.States.Concat(runtime.ObsStates)
                .ToDictionary(pair => WireStateId(pair.Key), pair => pair.Value, StringComparer.Ordinal);
            var lease = session.MakeLease();
            await session.Send(new { type = "live", lease, hardware = runtime.Hardware, states });
        }
        while (await interval.WaitForNextTickAsync(session.Token));
    }

    internal static byte[] ConfigurationMessage(DeckConfiguration configuration) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        type = "configuration",
        protocol = 1,
        configuration.Revision,
        profiles = configuration.Profiles.Select(profile => new
        {
            profile.Id,
            name = profile.DisplayName,
            profile.NameKey,
            pages = profile.Pages.Where(page => !page.IsFolder).SelectMany(page => WireScreens(profile, page)),
            folders = profile.Pages.Where(page => page.IsFolder).Select(page => new
            {
                page.Id,
                pages = WireScreens(profile, page)
            })
        })
    }, LocalStore.Json);

    private static IEnumerable<object> WireScreens(DeckProfile profile, DeckPage page) =>
        Enumerable.Range(0, page.ScreenCount).Select(screen => new
        {
            id = page.ScreenId(screen),
            name = page.ScreenName(screen),
            nameKey = page.ScreenCount == 1 ? page.NameKey : null,
            tileCount = Math.Min(DeckPage.TilesPerScreen, page.Keys.Length - screen * DeckPage.TilesPerScreen),
            // Older Android versions expect exactly 15 entries per wire page.
            keys = Enumerable.Range(screen * DeckPage.TilesPerScreen, DeckPage.TilesPerScreen)
                .Select(index => WireKey(index < page.Keys.Length ? page.Keys[index] : EmptyKey, profile))
        });

    private static WireTile WireKey(DeckKey key, DeckProfile? profile = null)
    {
        var folder = key.Action == NavigationActions.Folder ? NavigationActions.FindFolder(profile, key.Argument) : null;
        return new(key.Action, ActionCatalog.Label(key, folder?.DisplayName),
            key.Label.Length == 0 && folder is null ? ActionCatalog.Find(key.Action)?.LabelKey : null,
            ActionCatalog.LegacyIcon(key), ActionCatalog.IconId(key), key.Color, key.Image,
            WireStateId(ActionRuntime.StateId(key)), NavigationActions.HasTarget(key.Action) ? key.Argument : null);
    }

    private sealed record WireTile(string Action, string Label, string? LabelKey, string Icon, string? IconId,
        string Color, string? Image, string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target);

    internal static DeckKey? FindKey(DeckProfile profile, string? pageId, int index)
    {
        if (string.IsNullOrEmpty(pageId) || index is < 0 or >= DeckPage.TilesPerScreen) return null;
        var separator = pageId.LastIndexOf(':');
        var screen = 0;
        if (separator >= 0)
        {
            if (!int.TryParse(pageId.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out screen) || screen < 1)
                return null;
            pageId = pageId[..separator];
        }
        var page = Array.Find(profile.Pages, item => item.Id == pageId);
        if (page is null || screen >= page.ScreenCount) return null;
        var slot = screen * DeckPage.TilesPerScreen + index;
        return slot < page.Keys.Length ? page.Keys[slot] : null;
    }

    private static string WireStateId(string id) => id.Contains(':')
        ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))
        : id;

    private async Task Receive(Session session, string device)
    {
        var buffer = new byte[2048];
        var running = Task.CompletedTask;
        try
        {
            while (!session.Token.IsCancellationRequested)
            {
                var length = 0;
                ValueWebSocketReceiveResult result;
                do
                {
                    if (length == buffer.Length) return;
                    result = await session.Socket.ReceiveAsync(buffer.AsMemory(length), session.Token);
                    if (result.MessageType != WebSocketMessageType.Text) return;
                    length += result.Count;
                }
                while (!result.EndOfMessage);

                var command = JsonSerializer.Deserialize<PressRequest>(buffer.AsSpan(0, length), LocalStore.Json);
                if (command?.Type is not ("press" or "holdStart" or "holdRenew" or "holdStop") ||
                    command.Sequence <= session.LastSequence) continue;
                session.LastSequence = command.Sequence;
                if (command.Type == "holdStop")
                {
                    if (session.Hold?.Id == command.HoldId) session.ClearHold();
                    continue;
                }
                if (command.Type == "holdRenew")
                {
                    if (session.Hold is { } hold && hold.Id == command.HoldId &&
                        (hold.Revision != command.Revision || !IsCurrent(session, device, command) || !hold.Renew()))
                        session.ClearHold();
                    continue;
                }
                if (!running.IsCompleted)
                {
                    await SendResult(session, command.Sequence, new("error.busy"));
                    continue;
                }
                await running;
                if (command.Type == "holdStart") await StartHold(session, device, command);
                else running = Execute(session, device, command);
            }
        }
        finally
        {
            session.Cancel();
            await running;
        }
    }

    private async Task Execute(Session session, string device, PressRequest command)
    {
        var (key, error) = ResolveKey(session, device, command);
        if (key is null) { await SendResult(session, command.Sequence, error); return; }
        var outcome = await Task.Run(() => runtime.Execute(key, () => IsCurrent(session, device, command), session.Token), session.Token);
        await SendResult(session, command.Sequence, outcome.Error, outcome.Notice);
    }

    private async Task StartHold(Session session, string device, PressRequest command)
    {
        var (key, error) = ResolveKey(session, device, command);
        if (key is not null)
        {
            try
            {
                if (!DiscordActions.IsHold(key.Action)) throw new LocalizedError("error.unavailable");
                session.ClearHold();
                session.Hold = new DiscordHold(command.Sequence, command.Revision!, DiscordActions.BeginHold(key), session.Token);
            }
            catch (LocalizedError failure) { error = failure; }
            catch (Exception failure)
            {
                Debug.WriteLine(failure.GetType().Name);
                error = new("discord.failed");
            }
        }
        await SendResult(session, command.Sequence, error);
    }

    private (DeckKey? Key, LocalizedError? Error) ResolveKey(Session session, string device, PressRequest command)
    {
        var configuration = store.Configuration;
        if (command.Revision != configuration.Revision || !session.IsFresh(command.Lease)) return (null, new("error.outdated"));
        var profile = Array.Find(configuration.Profiles, item => item.Id == command.Profile);
        var key = profile is null ? null : FindKey(profile, command.Page, command.Index);
        return key is null || ActionCatalog.Find(key.Action) is null || !Pairing.IsPaired(device)
            ? (null, new("error.unavailable")) : (key, null);
    }

    private bool IsCurrent(Session session, string device, PressRequest command) =>
        store.Configuration.Revision == command.Revision && session.IsFresh(command.Lease) && Pairing.IsPaired(device);

    private static Task SendResult(Session session, long sequence, LocalizedError? failure, ActionNotice? notice = null) => session.Send(new
    {
        type = "result", sequence, error = failure?.Message, errorKey = failure?.Key, errorArgs = failure?.Arguments,
        noticeKey = notice?.Key, noticeArgs = notice?.Arguments
    });

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await application.StopAsync(timeout.Token);
        await application.DisposeAsync();
        try { await Task.WhenAll(monitoring ?? Task.CompletedTask, obsMonitoring ?? Task.CompletedTask); }
        catch (OperationCanceledException) { }
        runtime.Dispose();
        certificate.Dispose();
        stopping.Dispose();
    }

    private sealed record PairRequest(string? Code, string? Name);
    private sealed record PressRequest(string? Type, string? Revision, string? Profile, string? Page, int Index, string? Lease, long Sequence, long HoldId);

    private sealed class Session(WebSocket socket, CancellationToken connection, CancellationToken shutdown) : IDisposable
    {
        private readonly CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(connection, shutdown);
        private readonly SemaphoreSlim sender = new(1);
        private Lease? current;
        private Lease? previous;
        public WebSocket Socket { get; } = socket;
        public CancellationToken Token => cancellation.Token;
        public long LastSequence { get; set; }
        public DiscordHold? Hold { get; set; }

        public string MakeLease()
        {
            var lease = new Lease(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)), Stopwatch.GetTimestamp());
            Volatile.Write(ref previous, Volatile.Read(ref current));
            Volatile.Write(ref current, lease);
            return lease.Id;
        }

        public bool IsFresh(string? id) => Valid(Volatile.Read(ref current), id) || Valid(Volatile.Read(ref previous), id);

        private bool Valid(Lease? lease, string? id) =>
            lease is not null && lease.Id == id && Stopwatch.GetElapsedTime(lease.Issued) <= TimeSpan.FromMilliseconds(1500);

        public async Task Send(object message)
        {
            var payload = message as byte[] ?? JsonSerializer.SerializeToUtf8Bytes(message, LocalStore.Json);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await sender.WaitAsync(timeout.Token);
            try { await Socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, timeout.Token); }
            finally { sender.Release(); }
        }

        public void Cancel()
        {
            try { cancellation.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            ClearHold();
            sender.Dispose();
            cancellation.Dispose();
        }

        public void ClearHold()
        {
            Hold?.Dispose();
            Hold = null;
        }

        private sealed record Lease(string Id, long Issued);
    }
}
