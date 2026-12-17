using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Integrations.Discord;
using ControlDeck.Localization;
using ControlDeck.Networking;
using ControlDeck.Updates;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace ControlDeck.Editor;

public sealed partial class ShellWindow : Window, IEditorDialogs
{
    private readonly LocalStore store;
    private readonly DeckServer server;
    private readonly ReleaseUpdates updates;

    internal EditorViewModel Model { get; }

    internal ShellWindow(LocalStore store, DeckServer server, ReleaseUpdates updates)
    {
        this.store = store;
        this.server = server;
        this.updates = updates;
        Model = new EditorViewModel(store, this);
        InitializeComponent();
        Title = Strings.Get("app.name");
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Header);
        AppWindow.Resize(new SizeInt32(1110, 770));
        var icon = Path.Combine(AppContext.BaseDirectory, "ControlDeck.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);
        server.SongChanged += () => DispatcherQueue.TryEnqueue(() => Send(new { server.Song }));
        server.ConnectionsChanged += () => DispatcherQueue.TryEnqueue(SendStatus);
        server.Discord.Changed += () => DispatcherQueue.TryEnqueue(SendStatus);
        updates.PropertyChanged += (_, _) => SendStatus();
        Model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(Model.ServerStatus) or nameof(Model.ServerReady)) SendStatus();
        };
        Closed += (_, _) => ReleaseEditor();
    }

    internal void ApplyTheme(Preferences preferences)
    {
        Root.RequestedTheme = preferences.Light ? ElementTheme.Light : ElementTheme.Dark;
        var bar = AppWindow.TitleBar;
        var background = preferences.Light ? Microsoft.UI.Colors.White : Windows.UI.Color.FromArgb(255, 17, 17, 17);
        Header.BorderBrush = new SolidColorBrush(preferences.Light
            ? Windows.UI.Color.FromArgb(255, 228, 228, 228)
            : Windows.UI.Color.FromArgb(255, 48, 48, 48));
        Header.Background = new SolidColorBrush(background);
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonForegroundColor = preferences.Light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
        bar.ButtonHoverBackgroundColor = preferences.Light ? Windows.UI.Color.FromArgb(255, 238, 238, 238)
            : Windows.UI.Color.FromArgb(255, 37, 37, 37);
        bar.ButtonHoverForegroundColor = bar.ButtonForegroundColor;
        var accent = ThemeColors.ReadableAccent(preferences.Accent, preferences.Light);
        ((SolidColorBrush)Application.Current.Resources["DeckAccent"]).Color = accent;
    }

    async Task<string?> IEditorDialogs.Name(string title, string initial)
    {
        var input = new TextBox
        {
            Text = initial, MaxLength = 40, Header = Strings.Get("deck.name"), MinWidth = 250
        };
        var dialog = CreateDialog(title, input, Strings.Get("app.save"));
        dialog.IsPrimaryButtonEnabled = initial.Trim().Length > 0;
        input.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = input.Text.Trim().Length > 0;
        dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? input.Text.Trim() : null;
    }

    async Task<int?> IEditorDialogs.TileCount(int current, int maximum)
    {
        var input = new TextBox { Text = current.ToString(), MinWidth = 160 };
        var dialog = CreateDialog(Strings.Get("deck.tileCount"), input, Strings.Get("app.save"));
        input.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled =
            int.TryParse(input.Text, out var count) && count >= 1 && count <= maximum;
        dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
        return await dialog.ShowAsync() == ContentDialogResult.Primary && int.TryParse(input.Text, out var selected)
            && selected >= 1 && selected <= maximum ? selected : null;
    }

    private async Task ChooseDiscordChannel()
    {
        var voice = Model.IsDiscordVoiceChannel;
        var discord = server.Discord;
        var guild = await Choose("discord.guild", await discord.Choices(null, voice, CancellationToken.None));
        if (guild == null) return;
        var channel = await Choose("discord.channel", await discord.Choices(guild.Id, voice, CancellationToken.None));
        if (channel != null)
            Model.SetDiscordChannel(DiscordActions.ChannelLink($"https://discord.com/channels/{guild.Id}/{channel.Id}"), channel.Name);

        async Task<DiscordChoice?> Choose(string title, DiscordChoice[] choices)
        {
            if (choices.Length == 0) throw new LocalizedError("discord.noChoices");
            var list = new ListView { ItemsSource = choices, DisplayMemberPath = nameof(DiscordChoice.Name),
                MaxHeight = 360, MinWidth = 280, SelectionMode = ListViewSelectionMode.Single };
            var dialog = CreateDialog(Strings.Get(title), list, Strings.Get("app.done"));
            dialog.IsPrimaryButtonEnabled = false;
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem != null;
            return await dialog.ShowAsync() == ContentDialogResult.Primary ? list.SelectedItem as DiscordChoice : null;
        }
    }

    async Task<string?> IEditorDialogs.ConfigureObs(string action, string argument)
    {
        var fields = ObsActionOptions.For(action);
        if (fields.Length == 0) return null;
        var values = ObsActionOptions.Read(action, argument);
        var panel = new StackPanel { Spacing = 10, MinWidth = 250 };
        var dialog = CreateDialog(ActionCatalog.Find(action)!.Name, panel, Strings.Get("app.save"));

        void Set(ObsField field, string value)
        {
            values[field.Name] = value;
            dialog.IsPrimaryButtonEnabled = fields.All(item => item.IsValid(values[item.Name]));
        }

        foreach (var field in fields)
        {
            if (field.Choices is { } choices)
            {
                var options = choices.Select(choice => new DeckChoice(choice, Strings.Get("obs.mode." + choice))).ToArray();
                var combo = new ComboBox
                {
                    Header = field.Label, ItemsSource = options, DisplayMemberPath = nameof(DeckChoice.Name),
                    SelectedItem = options.FirstOrDefault(choice => choice.Id == values[field.Name]),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                combo.SelectionChanged += (_, _) => Set(field, (combo.SelectedItem as DeckChoice)?.Id ?? "");
                panel.Children.Add(combo);
            }
            else if (field.Minimum is not null || field.Name == "chapter")
            {
                var input = new TextBox { Header = field.Label, Text = values[field.Name], MaxLength = field.Minimum is null ? 120 : 5 };
                input.TextChanged += (_, _) => Set(field, input.Text);
                panel.Children.Add(input);
            }
            else
            {
                var input = new AutoSuggestBox { Header = field.Label, Text = values[field.Name], MaxSuggestionListHeight = 180 };
                string[] suggestions = [];
                input.GotFocus += async (_, _) =>
                {
                    var dependency = field.Name == "filter" ? values.GetValueOrDefault("source", "") : values.GetValueOrDefault("scene", "");
                    suggestions = await Task.Run(() => server.ObsChoices(action, field.Name, dependency));
                    if (input.IsLoaded && input.FocusState != FocusState.Unfocused)
                    {
                        input.ItemsSource = suggestions;
                        input.IsSuggestionListOpen = suggestions.Length > 0;
                    }
                };
                input.TextChanged += (_, args) =>
                {
                    Set(field, input.Text);
                    if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                        input.ItemsSource = suggestions.Where(value => value.Contains(input.Text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
                };
                panel.Children.Add(input);
            }
        }

        var hint = Strings.Get("obs.hint." + action);
        if (hint != "obs.hint." + action) panel.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 });
        dialog.IsPrimaryButtonEnabled = fields.All(field => field.IsValid(values[field.Name]));
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? ObsActionOptions.Write(values) : null;
    }

    Task<bool> IEditorDialogs.Confirm(string title, string message) =>
        Confirm(title, message, Strings.Get("app.delete"));

    private Task<bool> ConfirmRevoke(string title, string message) =>
        Confirm(title, message, Strings.Get("devices.revoke"));

    private async Task<bool> Confirm(string title, string message, string action)
    {
        var dialog = CreateDialog(title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, action);
        dialog.DefaultButton = ContentDialogButton.Close;
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private ContentDialog CreateDialog(string title, FrameworkElement content, string action) => new()
    {
        XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, Title = title, Content = content,
        PrimaryButtonText = action, CloseButtonText = Strings.Get("app.cancel"), DefaultButton = ContentDialogButton.Primary
    };

    async Task<string?> IEditorDialogs.PickImage() =>
        await PickFile([".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".webp"]);

    async Task<string?> IEditorDialogs.PickPath(bool folder, bool executable)
    {
        if (folder)
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add("*");
            return (await picker.PickSingleFolderAsync())?.Path;
        }
        return await PickFile(executable ? [".exe"] : ["*"]);
    }

    private async Task<string?> PickFile(string[] extensions)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        foreach (var extension in extensions) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }
}
