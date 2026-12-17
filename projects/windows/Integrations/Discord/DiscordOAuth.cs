using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ControlDeck.Deck;
using ControlDeck.Localization;

namespace ControlDeck.Integrations.Discord;

internal sealed class DiscordOAuth(string directory)
{
    internal const string ClientId = "1583070596084797512";
    internal static readonly string[] Scopes = ["rpc", "rpc.voice.read", "rpc.voice.write"];
    private const string Redirect = "http://127.0.0.1/callback";
    private readonly string path = Path.Combine(directory, "discord.oauth.dpapi");
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(12) };
    private sealed record Grant(string Access, string Refresh, DateTimeOffset Expires);
    private Grant? current;

    internal bool Linked => File.Exists(path);
    internal bool Expiring => current != null && current.Expires <= DateTimeOffset.UtcNow.AddMinutes(2);

    internal async Task<string> Authorize(DiscordPipe pipe, CancellationToken cancel)
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var result = await pipe.Call("AUTHORIZE", new
        {
            client_id = ClientId, scope = Scopes, response_type = "code",
            code_challenge_method = "S256", code_challenge = challenge
        }, cancel);
        return await Exchange(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = result.GetProperty("code").GetString()!,
            ["redirect_uri"] = Redirect, ["code_verifier"] = verifier
        }, cancel);
    }

    internal async Task<string> Restore(CancellationToken cancel)
    {
        if (current == null)
        {
            if (!Linked) throw new LocalizedError("discord.connectFirst");
            try { current = JsonSerializer.Deserialize<Grant>(LocalStore.Unprotect(File.ReadAllBytes(path))); }
            catch (Exception ex) when (ex is IOException or CryptographicException or JsonException)
            {
                throw new LocalizedError("discord.reconnect");
            }
        }
        if (current == null) throw new LocalizedError("discord.reconnect");
        if (!Expiring) return current.Access;
        if (string.IsNullOrEmpty(current.Refresh)) throw new LocalizedError("discord.reconnect");
        return await Exchange(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = current.Refresh }, cancel);
    }

    private async Task<string> Exchange(Dictionary<string, string> fields, CancellationToken cancel)
    {
        fields["client_id"] = ClientId;
        using var content = new FormUrlEncodedContent(fields);
        using var response = await Http.PostAsync("https://discord.com/api/oauth2/token", content, cancel);
        if (!response.IsSuccessStatusCode)
            throw new LocalizedError(fields.ContainsKey("code") ? "discord.exchange" : "discord.reconnect");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancel));
        var data = doc.RootElement;
        var grant = new Grant(data.GetProperty("access_token").GetString()!,
            data.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() ?? "" : "",
            DateTimeOffset.UtcNow.AddSeconds(data.GetProperty("expires_in").GetInt32()));
        LocalStore.WriteAtomic(path, LocalStore.Protect(JsonSerializer.SerializeToUtf8Bytes(grant)));
        current = grant;
        return grant.Access;
    }

    internal void Forget()
    {
        File.Delete(path);
        current = null;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
