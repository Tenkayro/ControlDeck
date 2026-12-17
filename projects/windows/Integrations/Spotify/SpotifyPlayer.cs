using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using ControlDeck.Deck;
using ControlDeck.Integrations.Audio;
using ControlDeck.Localization;
using Windows.Media;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Playback = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace ControlDeck.Integrations.Spotify;

internal sealed class SpotifyPlayer
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private DateTimeOffset? pauseAt;
    private readonly object timerLock = new();

    private async Task<Session?> Find(CancellationToken cancel)
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancel);
        return manager.GetSessions().Where(session =>
        {
            var id = session.SourceAppUserModelId;
            return id.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(id), "Spotify.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "Spotify", StringComparison.OrdinalIgnoreCase);
        }).OrderByDescending(s => s.GetPlaybackInfo()?.PlaybackStatus == Playback.Playing).FirstOrDefault();
    }

    private static int? Volume(string? argument = null)
    {
        var ids = new HashSet<uint>();
        foreach (var process in Process.GetProcessesByName("Spotify"))
        {
            using (process) ids.Add((uint)process.Id);
        }
        var level = 0;
        if (argument != null && (!int.TryParse(argument, out level) || level is < -100 or > 100))
            throw new LocalizedError("spotify.volume");
        int? result = null;
        AppVolume.VisitSessions(ids, session =>
        {
            if (argument != null)
            {
                var relative = argument[0] is '+' or '-';
                session.Volume = Math.Clamp((relative ? session.Volume : 0f) + level / 100f, 0f, 1f);
            }
            result = Math.Max(result ?? 0, (int)Math.Round(session.Volume * 100));
        });
        return result;
    }

    internal bool TimerActive { get { lock (timerLock) return pauseAt != null; } }

    internal async Task Read(Dictionary<string, string> states, bool readVolume, CancellationToken cancel)
    {
        var session = await Find(cancel);
        var info = session?.GetPlaybackInfo();
        bool due;
        lock (timerLock)
        {
            due = pauseAt <= DateTimeOffset.UtcNow;
            if (due) pauseAt = null;
            states["spotify.sleep"] = pauseAt != null ? "on" : "off";
        }
        if (due && session != null && info?.PlaybackStatus == Playback.Playing)
            await session.TryPauseAsync().AsTask(cancel);
        if (readVolume && Volume() is int volume) states["spotify.volume"] = Strings.Format("status.percent", volume);
        if (info == null) return;
        states["spotify.play"] = info.PlaybackStatus == Playback.Playing ? "on" : "off";
        if (info.IsShuffleActive is bool shuffle) states["spotify.shuffle"] = shuffle ? "on" : "off";
        if (info.AutoRepeatMode is { } repeat) states["spotify.repeat"] = repeat == MediaPlaybackAutoRepeatMode.None ? "off" : "on";
    }

    private static void Open(DeckKey key)
    {
        var arg = key.Argument.Trim();
        string uri;
        if (key.Action == "spotify.collection")
        {
            var match = Regex.Match(arg, @"^(?:spotify:|https://open\.spotify\.com/(?:intl-[a-z]+/)?)(album|artist|playlist)[:/]([A-Za-z0-9]{22})/?(?:\?.*)?$");
            if (!match.Success) throw new LocalizedError("spotify.link");
            uri = $"spotify:{match.Groups[1].Value}:{match.Groups[2].Value}";
        }
        else
        {
            if (arg.Length == 0) throw new LocalizedError("spotify.query");
            uri = "spotify:search:" + Uri.EscapeDataString(arg);
        }
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
    }

    internal async Task<ActionNotice?> Execute(DeckKey key, Func<bool> current, CancellationToken cancel)
    {
        var arg = key.Argument.Trim();
        if (key.Action is "spotify.collection" or "spotify.search")
        {
            Open(key);
            return null;
        }
        if (key.Action == "spotify.volume")
            return new("status.percent", Volume(arg) ?? throw new LocalizedError("spotify.missing"));
        if (key.Action == "spotify.sleep" && arg == "0")
        {
            lock (timerLock) pauseAt = null;
            return new("spotify.stopped");
        }

        var session = await Find(cancel) ?? throw new LocalizedError("spotify.missing");
        if (!current()) throw new LocalizedError("error.outdated");
        var info = session.GetPlaybackInfo();
        switch (key.Action)
        {
            case "spotify.info":
                var track = await session.TryGetMediaPropertiesAsync().AsTask(cancel);
                if (string.IsNullOrWhiteSpace(track?.Title)) throw new LocalizedError("spotify.missing");
                return new("spotify.title", string.IsNullOrWhiteSpace(track.Artist) ? track.Title : $"{track.Artist} - {track.Title}");
            case "spotify.sleep":
                if (!int.TryParse(arg, out var minutes) || minutes is < 1 or > 1440)
                    throw new LocalizedError("spotify.minutes");
                lock (timerLock) pauseAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
                return new("spotify.started", minutes);
        }

        var operation = key.Action switch
        {
            "spotify.play" => session.TryTogglePlayPauseAsync(),
            "spotify.next" => session.TrySkipNextAsync(),
            "spotify.previous" => session.TrySkipPreviousAsync(),
            "spotify.shuffle" when info.IsShuffleActive is bool active => session.TryChangeShuffleActiveAsync(!active),
            "spotify.repeat" when info.AutoRepeatMode is { } mode => session.TryChangeAutoRepeatModeAsync(mode switch
            {
                MediaPlaybackAutoRepeatMode.None => MediaPlaybackAutoRepeatMode.List,
                MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
                _ => MediaPlaybackAutoRepeatMode.None
            }),
            _ => throw new LocalizedError("spotify.unsupported")
        };
        if (!await operation.AsTask(cancel)) throw new LocalizedError("spotify.unsupported");
        return null;
    }
}
