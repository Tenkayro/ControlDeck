namespace ControlDeck.Integrations.Discord;

internal sealed class DiscordHold : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(1250);
    private readonly CancellationTokenSource watchdog;
    private readonly CancellationTokenRegistration release;

    public DiscordHold(long id, string revision, Action keyUp, CancellationToken connection)
    {
        Id = id;
        Revision = revision;
        watchdog = CancellationTokenSource.CreateLinkedTokenSource(connection);
        release = watchdog.Token.Register(keyUp);
        watchdog.CancelAfter(Timeout);
    }

    public long Id { get; }
    public string Revision { get; }

    public bool Renew()
    {
        if (watchdog.IsCancellationRequested) return false;
        watchdog.CancelAfter(Timeout);
        return true;
    }

    public void Dispose()
    {
        watchdog.Cancel();
        release.Dispose();
        watchdog.Dispose();
    }
}
