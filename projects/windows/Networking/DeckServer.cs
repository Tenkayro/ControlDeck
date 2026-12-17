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
    internal event Action? ConnectionsChanged;
    internal int ConnectedCount => store.Data.Devices.Count(device => Activity(device.Id).Connected != null);
    private Task? monitoring;
    private Task? obsMonitoring;
    private Task? discordMonitoring;
    public Pairing Pairing { get; }
    internal event Action? Sampled { add => runtime.Sampled += value; remove => runtime.Sampled -= value; }
    internal object Preview => new
    {
        runtime.Hardware,
        phones = store.Data.Devices.Select(device => new
        {
            device.Id, device.Name,
            display = sessions.TryGetValue(device.Id, out var session) ? session.Display : null
        }).Where(phone => phone.display != null).ToArray()
    };
    internal object? Song => runtime.CurrentSong;
    internal event Action? SongChanged { add => runtime.SongChanged += value; remove => runtime.SongChanged -= value; }
    internal DiscordRpc Discord => runtime.Discord;
    internal string[] ObsChoices(string action, string field, string dependency) => runtime.ObsChoices(action, field, dependency);

    public DeckServer(LocalStore store)
    {
        this.store = store;
        runtime = new(store);
        runtime.Refreshed += () =>
        {
            foreach (var session in sessions.Values) session.Wake();
        };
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
        application.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10), KeepAliveTimeout = TimeSpan.FromSeconds(15) });
        application.MapPost("/pair", (Func<HttpContext, Task<IResult>>)Pair);
        application.MapGet("/deck", Connect);
    }

    internal async Task<string> RunLocal(DeckKey key)
    {
        var revision = store.Configuration.Revision;
        var (error, notice) = await Task.Run(() => runtime.Execute(key,
            () => !stopping.IsCancellationRequested && store.Configuration.Revision == revision, stopping.Token));
        return error?.Message ?? (notice == null ? "" : Strings.Format(notice.Key, notice.Arguments));
    }

    public async Task Start()
    {
        await application.StartAsync();
        monitoring = Task.Run(() => runtime.Monitor(stopping.Token));
        discordMonitoring = Task.Run(() => Discord.Monitor(stopping.Token));
        obsMonitoring = Task.Run(() => runtime.MonitorObs(stopping.Token));
    }

    internal (long? Connected, long? LastPress) Activity(string id)
    {
        if (!sessions.TryGetValue(id, out var session) || session.Socket.State != WebSocketState.Open)
            return (null, null);
        var press = Interlocked.Read(ref session.LastPress);
        return (session.Connected, press == 0 ? null : press);
    }

    public void Revoke(string id)
    {
        Pairing.Revoke(id);
        if (sessions.TryGetValue(id, out var session)) session.Cancel();
        ConnectionsChanged?.Invoke();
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
        try
        {
            if (!Pairing.IsPaired(device.Id)) return;
            ConnectionsChanged?.Invoke();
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
        finally
        {
            if (sessions.TryRemove(new KeyValuePair<string, Session>(device.Id, session)))
                ConnectionsChanged?.Invoke();
        }
    }

    private async Task Publish(Session session)
    {
        object? lastSong = null;
        string? revision = null;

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

            var song = Song;
            if (!ReferenceEquals(lastSong, song))
            {
                await session.Send(new { type = "spotify", song });
                lastSong = song;
            }
            var states = runtime.States.Concat(runtime.ObsStates).Concat(Discord.States)
                .ToDictionary(pair => WireStateId(pair.Key), pair => pair.Value, StringComparer.Ordinal);
            var lease = session.MakeLease();
            await session.Send(new { type = "live", lease, hardware = runtime.Hardware, states });
        }
        while (await session.WaitForUpdate());
    }

    internal static byte[] ConfigurationMessage(DeckConfiguration configuration) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        type = "configuration",
        pcName = Environment.MachineName,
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
            page.Columns, page.TilesPerScreen,
            tileCount = Math.Min(page.TilesPerScreen, page.Keys.Length - screen * page.TilesPerScreen),
            // Keep the original 15-entry wire shape for smaller layouts.
            keys = Enumerable.Range(screen * page.TilesPerScreen, Math.Max(15, page.TilesPerScreen))
                .Select(index => WireKey(index < page.Keys.Length && index < (screen + 1) * page.TilesPerScreen ? page.Keys[index] : EmptyKey, profile))
        });

    private static WireTile WireKey(DeckKey key, DeckProfile? profile = null)
    {
        var folder = key.Action == NavigationActions.Folder ? NavigationActions.FindFolder(profile, key.Argument) : null;
        return new(key.Action, ActionCatalog.Label(key, folder?.DisplayName),
            key.Label.Length == 0 && folder is null ? ActionCatalog.Find(key.Action)?.LabelKey : null,
            ActionCatalog.LegacyIcon(key), ActionCatalog.IconId(key), key.Color, key.Image, key.IconSize == 100 ? null : key.IconSize, key.IconColor,
            WireStateId(ActionRuntime.StateId(key)), NavigationActions.HasTarget(key.Action) ? key.Argument : null);
    }

    private sealed record WireTile(string Action, string Label, string? LabelKey, string Icon, string? IconId,
        string Color, string? Image,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? IconSize,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IconColor, string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target);

    internal static DeckKey? FindKey(DeckProfile profile, string? pageId, int index)
    {
        if (string.IsNullOrEmpty(pageId) || index is < 0 or >= DeckPage.MaxPerScreen) return null;
        var separator = pageId.LastIndexOf(':');
        var screen = 0;
        if (separator >= 0)
        {
            if (!int.TryParse(pageId.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out screen) || screen < 1)
                return null;
            pageId = pageId[..separator];
        }
        var page = Array.Find(profile.Pages, item => item.Id == pageId);
        if (page is null || screen >= page.ScreenCount || index >= page.TilesPerScreen) return null;
        var slot = screen * page.TilesPerScreen + index;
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
                if (command is { Type: "preview", Display: { } display } && display.Valid)
                {
                    session.Display = display;
                    continue;
                }
                if (command?.Type != "press" ||
                    command.Sequence <= session.LastSequence) continue;
                session.LastSequence = command.Sequence;
                if (!running.IsCompleted)
                {
                    await SendResult(session, command.Sequence, new("error.busy"));
                    continue;
                }
                await running;
                running = Execute(session, device, command);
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
        Interlocked.Exchange(ref session.LastPress, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var outcome = await Task.Run(() => runtime.Execute(key, () => IsCurrent(session, device, command), session.Token), session.Token);
        await SendResult(session, command.Sequence, outcome.Error, outcome.Notice);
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
        try { await Task.WhenAll(monitoring ?? Task.CompletedTask, obsMonitoring ?? Task.CompletedTask, discordMonitoring ?? Task.CompletedTask); }
        catch (OperationCanceledException) { }
        runtime.Dispose();
        certificate.Dispose();
        stopping.Dispose();
    }

    private sealed record PairRequest(string? Code, string? Name);
    private sealed record PressRequest(string? Type, string? Revision, string? Profile, string? Page, int Index, string? Lease, long Sequence, PhoneDisplay? Display);

    private sealed record PhoneDisplay(int Width, int Height, bool Portrait, string Position, string[] Metrics,
        bool Bars, bool Artwork, bool Light, string Accent)
    {
        [JsonIgnore]
        public bool Valid => Width is >= 100 and <= 4096 && Height is >= 80 and <= 4096 &&
            Position is "AUTO" or "TOP" or "BOTTOM" or "LEFT" or "RIGHT" &&
            Metrics is { Length: <= 8 } && Metrics.Distinct().Count() == Metrics.Length &&
            Metrics.All(m => m is "CPU" or "GPU" or "RAM" or "TEMPERATURE" or "MEMORY" or "DOWNLOAD" or "UPLOAD" or "UPTIME") &&
            Accent is { Length: 7 } && Accent[0] == '#' && Accent.Skip(1).All(char.IsAsciiHexDigit);
    }

    private sealed class Session(WebSocket socket, CancellationToken connection, CancellationToken shutdown) : IDisposable
    {
        private readonly CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(connection, shutdown);
        private readonly SemaphoreSlim sender = new(1);
        private Lease? current;
        private Lease? previous;
        public WebSocket Socket { get; } = socket;
        public CancellationToken Token => cancellation.Token;
        public long Connected { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public long LastPress;
        public volatile PhoneDisplay? Display;
        public long LastSequence { get; set; }

        private readonly SemaphoreSlim updates = new(0, 1);

        public void Wake()
        {
            lock (updates)
                if (updates.CurrentCount == 0) updates.Release();
        }

        public async Task<bool> WaitForUpdate()
        {
            await updates.WaitAsync(750, Token);
            return !Token.IsCancellationRequested;
        }

        public string MakeLease()
        {
            if (current is { } recent && Stopwatch.GetElapsedTime(recent.Issued) < TimeSpan.FromMilliseconds(600))
                return recent.Id;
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
            sender.Dispose();
            cancellation.Dispose();
        }

        private sealed record Lease(string Id, long Issued);
    }
}
