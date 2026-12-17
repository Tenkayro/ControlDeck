using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Localization;
using ControlDeck.Networking;
using QRCoder;

namespace ControlDeck.Editor;

public sealed record PairedDeviceItem(string Id, string Name, long Added, long? Connected, long? LastPress);

public sealed partial class DevicesViewModel : ObservableObject, IDisposable
{
    private readonly LocalStore store;
    private readonly DeckServer server;
    private readonly Func<string, Task> copy;
    private readonly Func<string, string, Task<bool>> confirm;
    private PairOffer? offer;

    [ObservableProperty] public partial string[] Addresses { get; set; }
    [ObservableProperty] public partial string? Address { get; set; }
    [ObservableProperty] public partial string? Qr { get; set; }
    [ObservableProperty] public partial string Expiry { get; set; }
    [ObservableProperty] public partial bool HasLink { get; set; }
    [ObservableProperty] public partial PairedDeviceItem[] Devices { get; set; }
    [ObservableProperty] public partial PairedDeviceItem? SelectedDevice { get; set; }
    [ObservableProperty] public partial string Message { get; set; }

    internal DevicesViewModel(LocalStore store, DeckServer server, Func<string, Task> copy, Func<string, string, Task<bool>> confirm)
    {
        Addresses = [];
        Expiry = "";
        Devices = [];
        Message = "";
        this.store = store;
        this.server = server;
        this.copy = copy;
        this.confirm = confirm;
        Tick();
    }

    partial void OnAddressChanged(string? value) => RefreshQr();

    [RelayCommand]
    private void CreateOffer()
    {
        var old = Address;
        CancelOffer();
        Addresses = Pairing.Addresses();
        Address = Addresses.Contains(old) ? old : Addresses.FirstOrDefault();
        if (Address is null) { Message = Strings.Get("devices.noAddress"); Tick(); return; }
        offer = server.Pairing.CreateOffer();
        Message = "";
        RefreshQr();
        Tick();
    }

    [RelayCommand]
    private async Task Copy()
    {
        if (Link() is not { } link) return;
        try { await copy(link); Message = Strings.Get("devices.copied"); }
        catch (Exception error) { Debug.WriteLine(error); Message = Strings.Get("error.clipboard"); }
    }

    [RelayCommand]
    private async Task Revoke()
    {
        if (SelectedDevice is not { } device || !await confirm(Strings.Get("devices.title"),
            Strings.Format("devices.revokeConfirm", device.Name))) return;
        try { server.Revoke(device.Id); Tick(); }
        catch (Exception error) { Debug.WriteLine(error); Message = Strings.Get("error.revoke"); }
    }

    private string? Link() => offer is { } current && server.Pairing.IsOfferActive(current) &&
        Address is { } local ? current.Uri(local) : null;

    private void RefreshQr()
    {
        Message = "";
        if (Link() is not { } link) { Qr = null; return; }
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(link, QRCodeGenerator.ECCLevel.M);
        using var png = new PngByteQRCode(data);
        Qr = Convert.ToBase64String(png.GetGraphic(5));
    }

    internal void Tick()
    {
        if (offer is { } pending && !server.Pairing.IsOfferActive(pending))
        {
            Message = Strings.Get(pending.Expires > DateTimeOffset.UtcNow ? "devices.used" : "devices.expired");
            CancelOffer();
        }
        HasLink = offer != null;
        Expiry = offer == null ? "" : Strings.Format("devices.expiry",
            Math.Max(0, (int)Math.Ceiling((offer.Expires - DateTimeOffset.UtcNow).TotalSeconds)));
        Devices = store.Data.Devices.Select(item =>
        {
            var (connected, press) = server.Activity(item.Id);
            return new PairedDeviceItem(item.Id, item.Name, item.Added.ToUnixTimeMilliseconds(), connected, press);
        }).OrderByDescending(item => item.Connected).ThenByDescending(item => item.Added).ToArray();
    }

    public void Dispose() => CancelOffer();

    internal void CancelOffer()
    {
        if (offer is { } current) server.Pairing.CancelOffer(current);
        offer = null;
        HasLink = false;
        Qr = null;
    }
}
