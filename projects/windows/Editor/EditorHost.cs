using System.Text.Json;
using ControlDeck.Deck;
using ControlDeck.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;

namespace ControlDeck.Editor;

public sealed partial class ShellWindow
{
    private const string Host = "editor.controldeck.invalid";
    private const string Entry = "https://" + Host + "/index.html";
    private WebView2? browser;
    private DevicesViewModel? devices;
    private SettingsViewModel? settings;
    private bool ready;
    private WebView2? handling;
    private CancellationTokenSource? discordLink;

    private async Task LinkDiscord(bool connect)
    {
        if (discordLink != null) return;
        using var cancel = new CancellationTokenSource();
        discordLink = cancel;
        SendStatus();
        try { await Task.Run(() => server.Discord.Link(connect, cancel.Token)); }
        catch (OperationCanceledException) { }
        finally { discordLink = null; SendStatus(); }
    }

    internal async void OpenEditor()
    {
        if (browser != null) return;
        Failure.Visibility = Visibility.Collapsed;
        var view = new WebView2();
        browser = view;
        ViewHost.Content = view;
        try
        {
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync(null,
                Path.Combine(store.DirectoryPath, "WebView2"), null);
            if (browser != view) return;
            await view.EnsureCoreWebView2Async(environment);
            if (browser != view) return;
            var core = view.CoreWebView2;
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "EditorWeb"),
                CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, args) => args.Cancel = args.Uri != Entry || ready;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            core.NavigationCompleted += (_, args) =>
            {
                if (browser == view && !args.IsSuccess && !ready) FailEditor();
            };
            core.WebMessageReceived += (_, args) => Receive(view, args);
            core.Navigate(Entry);
            await Task.Delay(TimeSpan.FromSeconds(15));
            if (browser == view && !ready) FailEditor();
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if (browser == view) FailEditor();
        }
    }

    private void FailEditor()
    {
        ReleaseEditor();
        Failure.Visibility = Visibility.Visible;
    }

    internal void ReleaseEditor()
    {
        ready = false;
        discordLink?.Cancel();
        devices?.Dispose();
        devices = null;
        settings = null;
        var view = browser;
        browser = null;
        ViewHost.Content = null;
        view?.Close();
    }

    private void Send(object message)
    {
        if (ready && browser?.CoreWebView2 is { Source: Entry } core)
            core.PostWebMessageAsJson(JsonSerializer.Serialize(message, LocalStore.Json));
    }

    private void SendStatus()
    {
        if (!ready) return;
        var prefs = store.Data.Preferences;
        var accent = ThemeColors.ReadableAccent(prefs.Accent, prefs.Light);
        Send(new { status = new {
            discord = server.Discord.Status, discordBusy = discordLink != null,
            prefs.ReduceMotion, prefs.AlwaysShowScrollbars,
            prefs.Light, accent = ThemeColors.Hex(accent), ink = ThemeColors.UseDarkForeground(accent) ? "black" : "white",
            Model.ServerReady, Model.ServerStatus, server.ConnectedCount,
            updates.Status, updates.Download, updates.HasUpdate, updates.IsBusy
        }});
    }

    private async void Receive(WebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (args.Source != Entry || sender != browser || sender.CoreWebView2.Source != Entry || handling == sender) return;
        handling = sender;
        try
        {
            var json = args.WebMessageAsJson;
            if (json.Length > 32768) throw new InvalidDataException();
            using var document = JsonDocument.Parse(json);
            var request = document.RootElement;
            var command = request.GetProperty("command").GetString();
            if (command == "ready" && !ready)
            {
                ready = true;
                Send(new { server.Song, strings = Strings.All, icons = Model.Icons, defaultAccent = Preferences.DefaultAccent,
                    actions = ActionCatalog.Items.Select(a => new { a.Id, a.Name, a.Icon, a.Category }) });
                SendStatus();
            }
            else if (!ready) return;
            else if (command == "tab")
            {
                devices?.Dispose();
                devices = null;
                settings = null;
                switch (request.GetProperty("value").GetString())
                {
                    case "devices" when Model.ServerReady:
                        devices = new(store, server, CopyLink, ConfirmRevoke);
                        break;
                    case "settings":
                        settings = new(store);
                        settings.Saved += ApplyTheme;
                        break;
                    case "deck": break;
                    default: throw new InvalidDataException();
                }
            }
            else if (command == "install" && updates.InstallCommand.CanExecute(null))
                _ = updates.InstallCommand.ExecuteAsync(null);
            else if (devices is { } d) await DeviceCommand(d, command, request);
            else if (command == "discordConnect" || (settings != null && command == "discordDisconnect"))
                _ = LinkDiscord(command == "discordConnect");
            else if (command == "discordCancel") discordLink?.Cancel();
            else if (settings is { } s) SettingsCommand(s, command, request);
            else if (command == "discordChannel") await ChooseDiscordChannel();
            else await Model.Handle(command, request, server);

            if (sender != browser) return;
            if (devices is { } pair)
                Send(new { pair = new { pair.Addresses, pair.Address, pair.Expiry, pair.HasLink, pair.Qr, pair.Devices, pair.Message }, done = true });
            else if (settings is { } prefs)
            {
                SendStatus();
                Send(new { prefs = new { prefs.Light, prefs.AccentHex, prefs.Autostart, prefs.AutomaticObs,
                    prefs.ReduceMotion, prefs.AlwaysShowScrollbars, prefs.CheckUpdates, prefs.SaveCount,
                    version = typeof(ShellWindow).Assembly.GetName().Version?.ToString(3),
                    prefs.Port, prefs.HasPassword, prefs.Message, prefs.ObsMessage }, done = true });
            }
            else Send(new { deck = Model.Snapshot(), preview = server.Preview, done = true });
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
            if (sender == browser) Send(new { error = error is LocalizedError localized ? localized.Message : Strings.Get("editor.commandFailed"), done = true });
        }
        finally { if (handling == sender) handling = null; }
    }

    private static Task CopyLink(string link)
    {
        var data = new DataPackage();
        data.SetText(link);
        Clipboard.SetContent(data);
        return Task.CompletedTask;
    }

    private static async Task DeviceCommand(DevicesViewModel model, string? command, JsonElement request)
    {
        switch (command)
        {
            case "tick": model.Tick(); break;
            case "stopOffer": model.CancelOffer(); model.Message = ""; break;
            case "offer": model.CreateOfferCommand.Execute(null); break;
            case "copy": await model.CopyCommand.ExecuteAsync(null); break;
            case "address":
                model.Address = model.Addresses.First(a => a == request.GetProperty("value").GetString());
                break;
            case "revoke":
                model.SelectedDevice = model.Devices.First(d => d.Id == request.GetProperty("value").GetString());
                await model.RevokeCommand.ExecuteAsync(null);
                break;
            default: throw new InvalidDataException();
        }
    }

    private void SettingsCommand(SettingsViewModel model, string? command, JsonElement request)
    {
        switch (command)
        {
            case "check":
                if (!updates.IsBusy) _ = updates.CheckCommand.ExecuteAsync(null);
                break;
            case "setup": model.SetupObsCommand.Execute(null); break;
            case "save":
                var data = request.GetProperty("value");
                model.ReduceMotion = data.GetProperty("reduceMotion").GetBoolean();
                model.AlwaysShowScrollbars = data.GetProperty("alwaysShowScrollbars").GetBoolean();
                model.CheckUpdates = data.GetProperty("checkUpdates").GetBoolean();
                model.Light = data.GetProperty("light").GetBoolean();
                model.Autostart = data.GetProperty("autostart").GetBoolean();
                model.AutomaticObs = data.GetProperty("automaticObs").GetBoolean();
                model.AccentHex = data.GetProperty("accentHex").GetString() ?? "";
                model.Port = data.GetProperty("port").GetString() ?? "";
                model.ClearPassword = data.GetProperty("clearPassword").GetBoolean();
                var password = data.GetProperty("password").GetString() ?? "";
                if (password.Length > 256) throw new InvalidDataException();
                model.Password = password;
                try { model.SaveCommand.Execute(null); }
                finally { model.Password = ""; }
                break;
            default: throw new InvalidDataException();
        }
    }
}
