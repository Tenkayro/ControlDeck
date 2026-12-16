using ControlDeck.Deck;
using ControlDeck.Localization;
using ControlDeck.Networking;
using ControlDeck.Updates;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Data;
using Windows.Graphics;

namespace ControlDeck.Editor;

public sealed partial class ShellWindow : Window, IEditorDialogs
{
    private readonly LocalStore store;
    private readonly DeckServer server;
    private readonly ReleaseUpdates updates;
    private readonly EditorView editor;
    internal EditorViewModel Model { get; }

    internal ShellWindow(LocalStore store, DeckServer server, ReleaseUpdates updates)
    {
        this.store = store;
        this.server = server;
        this.updates = updates;
        Model = new EditorViewModel(store, this);
        editor = new EditorView { DataContext = Model };
        InitializeComponent();
        UpdateNotice.DataContext = updates;
        Title = Strings.Get("app.name");
        Root.Resources["NavigationViewSelectionIndicatorForeground"] = Application.Current.Resources["DeckAccent"];
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Header);
        AppWindow.Resize(new SizeInt32(1110, 770));
        var icon = Path.Combine(AppContext.BaseDirectory, "ControlDeck.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);
        Nav.SelectedItem = DeckTab;
        ViewHost.Content = editor;
        DevicesTab.IsEnabled = false;
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Model.ServerReady)) DevicesTab.IsEnabled = Model.ServerReady;
        };
    }

    internal void ApplyTheme(Preferences preferences)
    {
        Root.RequestedTheme = preferences.Light ? ElementTheme.Light : ElementTheme.Dark;
        var accent = ThemeColors.ReadableAccent(preferences.Accent, preferences.Light);
        ((SolidColorBrush)Application.Current.Resources["DeckAccent"]).Color = accent;
    }

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        UpdateNotice.Visibility = ReferenceEquals(args.SelectedItem, DeckTab) ? Visibility.Visible : Visibility.Collapsed;
        if (ReferenceEquals(args.SelectedItem, DevicesTab))
            ViewHost.Content = new DevicesView(store, server, ConfirmRevoke);
        else if (ReferenceEquals(args.SelectedItem, SettingsTab))
            ViewHost.Content = new SettingsView(store, ApplyTheme, updates);
        else ViewHost.Content = editor;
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

    Task IEditorDialogs.Settings()
    {
        Nav.SelectedItem = SettingsTab;
        return Task.CompletedTask;
    }

    Task IEditorDialogs.Devices()
    {
        Nav.SelectedItem = DevicesTab;
        return Task.CompletedTask;
    }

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

public sealed class VisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is Visibility.Visible;
}
