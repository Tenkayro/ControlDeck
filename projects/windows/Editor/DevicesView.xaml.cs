using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Localization;
using ControlDeck.Networking;
using QRCoder;

namespace ControlDeck.Editor;

public sealed record PairedDeviceItem(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class DevicesView : UserControl
{
    internal DevicesView(LocalStore store, DeckServer server, Func<string, string, Task<bool>> confirm)
    {
        InitializeComponent();
        var model = new DevicesViewModel(store, server, value =>
        {
            var content = new DataPackage();
            content.SetText(value);
            Clipboard.SetContent(content);
            return Task.CompletedTask;
        }, confirm);
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) => model.Tick();
        Loaded += (_, _) => { model.CreateOfferCommand.Execute(null); timer.Start(); };
        Unloaded += (_, _) => { timer.Stop(); model.Dispose(); };
        DataContext = model;
    }
}

public sealed partial class DevicesViewModel : ObservableObject, IDisposable
{
    private readonly LocalStore store;
    private readonly DeckServer server;
    private readonly Func<string, Task> copy;
    private readonly Func<string, string, Task<bool>> confirm;
    private PairOffer? offer;
    private PairedDevice[] previous = [];

    [ObservableProperty] public partial string[] Addresses { get; set; }
    [ObservableProperty] public partial string? Address { get; set; }
    [ObservableProperty] public partial BitmapImage? Qr { get; set; }
    [ObservableProperty] public partial string Expiry { get; set; }
    [ObservableProperty] public partial bool HasLink { get; set; }
    [ObservableProperty] public partial PairedDeviceItem[] Devices { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))] public partial PairedDeviceItem? SelectedDevice { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] public partial string Message { get; set; }

    public bool HasSelection => SelectedDevice is not null;
    public bool HasMessage => Message.Length > 0;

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
    }

    partial void OnAddressChanged(string? value) => RefreshQr();

    [RelayCommand]
    private void CreateOffer()
    {
        var old = Address;
        if (offer is { } current) server.Pairing.CancelOffer(current);
        offer = null;
        Addresses = Pairing.Addresses();
        Address = Addresses.Contains(old) ? old : Addresses.FirstOrDefault();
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
        if (Link() is not { } link) { SetQr(null); return; }
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(link, QRCodeGenerator.ECCLevel.M);
        using var png = new PngByteQRCode(data);
        using var stream = new MemoryStream(png.GetGraphic(5));
        using var source = stream.AsRandomAccessStream();
        var image = new BitmapImage();
        image.SetSource(source);
        SetQr(image);
        Tick();
    }

    internal void Tick()
    {
        HasLink = Link() is not null;
        if (!HasLink) SetQr(null);
        Expiry = Address is null ? Strings.Get("devices.noAddress") :
            offer is null ? "" : !server.Pairing.IsOfferActive(offer) ?
            Strings.Get(offer.Expires > DateTimeOffset.UtcNow ? "devices.used" : "devices.expired") :
            Strings.Format("devices.expiry", Math.Max(0, (int)Math.Ceiling((offer.Expires - DateTimeOffset.UtcNow).TotalSeconds)));

        var current = store.Data.Devices;
        if (ReferenceEquals(current, previous)) return;
        var id = SelectedDevice?.Id;
        Devices = current.Select(item => new PairedDeviceItem(item.Id, item.Name)).ToArray();
        SelectedDevice = Array.Find(Devices, item => item.Id == id);
        previous = current;
    }

    private void SetQr(BitmapImage? bitmap) => Qr = bitmap;

    public void Dispose()
    {
        if (offer is { } current) server.Pairing.CancelOffer(current);
        SetQr(null);
    }
}
