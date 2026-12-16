using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ControlDeck.Deck;

namespace ControlDeck.Networking;

public sealed record PairOffer(string Pin, string Code, DateTimeOffset Expires)
{
    public string Uri(string address) => $"controldeck://{address}:{DeckServer.Port}/pair?pin={Pin}&code={Code}";
}

public sealed class Pairing(LocalStore store, string fingerprint)
{
    private readonly object gate = new();
    private PairOffer? offer;

    public PairOffer CreateOffer()
    {
        lock (gate)
            return offer = new(fingerprint, Secret(), DateTimeOffset.UtcNow.AddMinutes(2));
    }

    public void CancelOffer(PairOffer item)
    {
        lock (gate)
            if (ReferenceEquals(offer, item)) offer = null;
    }

    public bool IsOfferActive(PairOffer item)
    {
        lock (gate) return ReferenceEquals(item, offer) && item.Expires > DateTimeOffset.UtcNow;
    }

    public string? Pair(string code, string name)
    {
        lock (gate)
        {
            if (offer is not { } current || current.Expires <= DateTimeOffset.UtcNow ||
                !Equal(Hash(current.Code), Hash(code)))
                return null;

            var token = Secret();
            var device = new PairedDevice(Guid.NewGuid().ToString("N"), name, Hash(token), DateTimeOffset.UtcNow);
            store.Update(data => data with { Devices = [.. data.Devices, device] });
            offer = null;
            return token;
        }
    }

    public PairedDevice? Authenticate(string token)
    {
        if (token.Length != 64) return null;
        var hash = Hash(token);
        return Array.Find(store.Data.Devices, device => Equal(hash, device.TokenHash));
    }

    public bool IsPaired(string id) => Array.Exists(store.Data.Devices, device => device.Id == id);

    public void Revoke(string id) => store.Update(data => data with
    {
        Devices = data.Devices.Where(device => device.Id != id).ToArray()
    });

    public static string[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
        .Select(adapter => adapter.GetIPProperties())
        .OrderByDescending(properties => properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
        .SelectMany(properties => properties.UnicastAddresses)
        .Select(entry => entry.Address)
        .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
        .Select(address => address.ToString())
        .Distinct()
        .ToArray();

    public static X509Certificate2 Certificate(LocalStore store)
    {
        var path = Path.Combine(store.DirectoryPath, "server.pfx.dpapi");
        if (File.Exists(path))
            return X509CertificateLoader.LoadPkcs12(LocalStore.Unprotect(File.ReadAllBytes(path)), null,
                X509KeyStorageFlags.UserKeySet);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=ControlDeck", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        var now = DateTimeOffset.UtcNow;
        using var created = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
        var pfx = created.Export(X509ContentType.Pfx);
        LocalStore.WriteAtomic(path, LocalStore.Protect(pfx));
        // Schannel needs a user key container for TLS on Windows.
        return X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet);
    }

    private static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    private static bool Equal(string left, string right) => CryptographicOperations.FixedTimeEquals(
        Convert.FromHexString(left), Convert.FromHexString(right));
}
