using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Localization;

namespace ControlDeck.Updates;

public sealed partial class ReleaseUpdates(Action<string> install) : ObservableObject
{
    private const string RepoUrl = "https://github.com/Tenkayro/ControlDeck";
    private const string AssetName = "ControlDeck-Setup.exe";
    private const long MaxSize = 100 * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();
    private ReleaseAsset? asset;
    private string? latest;
    private string? readyPath;
    private bool busy;

    [ObservableProperty] public partial string Status { get; set; }
        = Strings.Get("update.idle");
    [ObservableProperty] public partial bool CanInstall { get; set; }

    [RelayCommand]
    internal async Task Check()
    {
        if (busy) return;
        busy = true;
        CanInstall = false;
        readyPath = null;
        Status = Strings.Get("update.checking");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await Http.GetAsync("https://api.github.com/repos/Tenkayro/ControlDeck/releases/latest", timeout.Token);
            var release = response.StatusCode == System.Net.HttpStatusCode.NotFound ? null :
                await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Release>(cancellationToken: timeout.Token);
            var current = Assembly.GetExecutingAssembly().GetName().Version!;
            if (release is null || !Version.TryParse(release.Tag.TrimStart('v'), out var version) ||
                version <= new Version(current.Major, current.Minor, current.Build))
            {
                asset = null;
                Status = Strings.Get("update.current");
                return;
            }
            asset = release.Assets.SingleOrDefault(item => item.Name == AssetName &&
                item.Url == $"{RepoUrl}/releases/download/{release.Tag}/{AssetName}" &&
                item.Size is > 0 and <= MaxSize && item.Digest is { Length: 71 } digest &&
                digest.StartsWith("sha256:") && digest.AsSpan(7).ToArray().All(char.IsAsciiHexDigit));
            if (asset is null) throw new InvalidDataException();
            latest = version.ToString();
            Status = Strings.Get("update.downloading");
            try
            {
                readyPath = await DownloadFile(asset);
                Status = Strings.Format("update.ready", latest);
                CanInstall = true;
            }
            catch (Exception error)
            {
                System.Diagnostics.Debug.WriteLine(error);
                Status = Strings.Get("update.downloadFailed");
            }
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error);
            asset = null;
            Status = Strings.Get("update.checkFailed");
        }
        finally { busy = false; }
    }

    [RelayCommand]
    private void Install()
    {
        if (busy || readyPath is null) return;
        try
        {
            install(readyPath);
            Status = Strings.Get("update.installing");
            CanInstall = false;
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error);
            Status = Strings.Get("update.downloadFailed");
        }
    }

    private async Task<string> DownloadFile(ReleaseAsset target)
    {
        string? path = null;
        try
        {
            var directory = Path.Combine(Deck.LocalStore.DefaultDirectory, "updates");
            Directory.CreateDirectory(directory);
            var destination = Path.Combine(directory, $"ControlDeck-{latest}.exe");
            if (File.Exists(destination))
            {
                await using var saved = File.OpenRead(destination);
                if (saved.Length == target.Size && CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(saved), Convert.FromHexString(target.Digest![7..]))) return destination;
            }
            path = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var response = await Http.GetAsync(target.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            await using var source = await response.EnsureSuccessStatusCode().Content.ReadAsStreamAsync(timeout.Token);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                var buffer = new byte[65536];
                long total = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    if ((total += count) > target.Size) throw new InvalidDataException();
                    hash.AppendData(buffer.AsSpan(0, count));
                    await file.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
                }
                if (total != target.Size || !CryptographicOperations.FixedTimeEquals(
                    hash.GetHashAndReset(), Convert.FromHexString(target.Digest![7..]))) throw new InvalidDataException();
            }
            File.Move(path, destination, overwrite: true);
            return destination;
        }
        finally
        {
            if (path is not null)
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ControlDeck");
        return client;
    }

    private sealed record Release([property: JsonPropertyName("tag_name")] string Tag, ReleaseAsset[] Assets);
    private sealed record ReleaseAsset(string Name, long Size, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string Url);
}
