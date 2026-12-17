using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Editor;
using ControlDeck.Localization;
using ControlDeck.Networking;
using ControlDeck.Updates;
using H.NotifyIcon;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace ControlDeck;

public sealed partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? showRequest;
    private RegisteredWaitHandle? showRegistration;
    private DeckServer? server;
    private ShellWindow? window;
    private TaskbarIcon? tray;
    private Window? errorWindow;
    private bool exiting;

    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var name = "Local\\ControlDeck." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..16];
        showRequest = new(false, EventResetMode.AutoReset, name + ".Show");
        instance = new(true, name, out var first);
        if (!first)
        {
            showRequest.Set();
            Exit();
            return;
        }

        try
        {
            var store = new LocalStore(LocalStore.DefaultDirectory);
            server = new DeckServer(store);
            var updates = new ReleaseUpdates(InstallUpdate);
            window = new ShellWindow(store, server, updates);
            window.ApplyTheme(store.Data.Preferences);
            var exitOnClose = Environment.GetCommandLineArgs().Contains("--exit-on-close");
            window.AppWindow.Closing += (_, e) =>
            {
                if (exiting) return;
                e.Cancel = true;
                if (exitOnClose)
                {
                    window.DispatcherQueue.TryEnqueue(async () => await Quit());
                    return;
                }
                window.AppWindow.Hide();
                window.ReleaseEditor();
            };

            var open = new RelayCommand(ShowWindow);
            var menu = new MenuFlyout();
            menu.Items.Add(new MenuFlyoutItem { Text = Strings.Get("tray.open"), Command = open });
            menu.Items.Add(new MenuFlyoutItem { Text = Strings.Get("tray.quit"), Command = new AsyncRelayCommand(Quit) });
            tray = new TaskbarIcon
            {
                IconSource = new BitmapImage(new Uri("ms-appx:///ControlDeck.ico")),
                ToolTipText = Strings.Get("app.name"),
                ContextFlyout = menu, ContextMenuMode = ContextMenuMode.PopupMenu, LeftClickCommand = open
            };
            tray.ForceCreate(enablesEfficiencyMode: false);
            showRegistration = ThreadPool.RegisterWaitForSingleObject(showRequest,
                (_, _) => window.DispatcherQueue.TryEnqueue(ShowWindow), null, Timeout.Infinite, false);
            if (!Environment.GetCommandLineArgs().Contains("--tray")) ShowWindow();
            if (store.Data.Preferences.CheckUpdates) _ = updates.Check();

            try
            {
                await server.Start();
                window.Model.ServerReady = true;
                window.Model.ServerStatus = Strings.Get("devices.available");
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                window.Model.ServerStatus = Strings.Format("devices.serverFailed", DeckServer.Port);
                ShowWindow();
            }
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            errorWindow = new Window
            {
                Title = Strings.Get("app.name"),
                Content = new TextBlock { Text = Strings.Get("app.startupFailed"), Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap }
            };
            errorWindow.AppWindow.Resize(new Windows.Graphics.SizeInt32(440, 160));
            errorWindow.Closed += async (_, _) => await Quit();
            errorWindow.Activate();
        }
    }

    private void ShowWindow()
    {
        if (exiting || window is null) return;
        if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter
            { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        window.Activate();
        window.OpenEditor();
    }

    private void InstallUpdate(string path)
    {
        // Inno Setup's silent mode still displays the installation progress window.
        using var setup = Process.Start(new ProcessStartInfo(path, "/SP- /SILENT /NORESTART /ControlDeckUpdate=1")
            { UseShellExecute = true })
            ?? throw new InvalidOperationException();
        _ = Quit();
    }

    private async Task Quit()
    {
        if (exiting) return;
        exiting = true;
        showRegistration?.Unregister(null);
        tray?.Dispose();
        try { if (server is not null) await server.DisposeAsync(); }
        catch (Exception error) { Debug.WriteLine(error); }
        window?.Close();
        showRequest?.Dispose();
        instance?.Dispose();
        Exit();
    }
}

internal static class ThemeColors
{
    public static bool TryHex(string? value, out Color color)
    {
        color = default;
        if (value is not { Length: 7 } || value[0] != '#' ||
            !uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    public static Color KeyColor(string? hex) =>
        TryHex(hex, out var parsed) ? parsed : Color.FromArgb(255, 42, 53, 61);

    public static Color ReadableAccent(string? hex, bool light)
    {
        if (!TryHex(hex, out var color)) TryHex(Preferences.DefaultAccent, out color);
        var background = light ? Color.FromArgb(255, 243, 246, 247) : Color.FromArgb(255, 28, 28, 28);
        var target = light ? Colors.Black : Colors.White;
        for (var step = 0; step < 24 && Contrast(color, background) < 4.5; step++)
            color = Mix(color, target, .15);
        return color;
    }

    public static bool UseDarkForeground(Color color) => Luminance(color) > .179;
    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Color Mix(Color first, Color second, double amount) =>
        Color.FromArgb(255, Blend(first.R, second.R, amount), Blend(first.G, second.G, amount), Blend(first.B, second.B, amount));

    private static double Contrast(Color left, Color right)
    {
        var first = Luminance(left);
        var second = Luminance(right);
        return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
    }

    private static double Luminance(Color color) => Channel(color.R) * .2126 + Channel(color.G) * .7152 + Channel(color.B) * .0722;

    private static double Channel(byte channel)
    {
        var value = channel / 255.0;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }

    private static byte Blend(byte first, byte second, double amount) =>
        (byte)Math.Round(first + (second - first) * amount);
}
