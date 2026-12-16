using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Localization;
using ControlDeck.Updates;
using Microsoft.Win32;

namespace ControlDeck.Editor;

public sealed partial class SettingsView : UserControl
{
    internal SettingsView(LocalStore store, Action<Preferences> apply, ReleaseUpdates updates)
    {
        InitializeComponent();
        var model = new SettingsViewModel(store);
        model.Saved += apply;
        DataContext = model;
        UpdatePanel.DataContext = updates;
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "ControlDeck";
    private readonly LocalStore store;
    private readonly Preferences current;
    private bool updatingColor;

    [ObservableProperty] public partial bool Light { get; set; }
    [ObservableProperty] public partial bool Autostart { get; set; }
    [ObservableProperty] public partial string Port { get; set; }
    [ObservableProperty] public partial string Password { get; set; }
    [ObservableProperty] public partial bool ClearPassword { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ManualObs))] public partial bool AutomaticObs { get; set; }
    [ObservableProperty] public partial string ObsMessage { get; set; } = Strings.Get("obs.setupDetails");
    [ObservableProperty] public partial Color Accent { get; set; }
    [ObservableProperty] public partial string AccentHex { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] public partial string Message { get; set; }

    public bool HasPassword => current.ObsSecret.Length > 0;
    public bool ManualObs => !AutomaticObs;
    public bool HasMessage => Message.Length > 0;
    public Brush AccentPreview => new SolidColorBrush(Accent);
    internal event Action<Preferences>? Saved;

    internal SettingsViewModel(LocalStore store)
    {
        Password = "";
        Message = "";
        this.store = store;
        current = store.Data.Preferences;
        Light = current.Light;
        AutomaticObs = current.UseAutomaticObs;
        Port = current.ObsPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Accent = ThemeColors.TryHex(current.Accent, out var saved) ? saved : ThemeColors.KeyColor(Preferences.DefaultAccent);
        AccentHex = ThemeColors.Hex(Accent);
        using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
        Autostart = key?.GetValue(StartupName) is string;
    }

    partial void OnAccentChanged(Color value)
    {
        OnPropertyChanged(nameof(AccentPreview));
        if (!updatingColor) AccentHex = ThemeColors.Hex(value);
    }

    partial void OnAccentHexChanged(string value)
    {
        if (!ThemeColors.TryHex(value, out var color)) return;
        updatingColor = true;
        Accent = color;
        updatingColor = false;
    }

    [RelayCommand]
    private void ResetAccent() => AccentHex = Preferences.DefaultAccent;

    [RelayCommand]
    private void SetupObs()
    {
        try
        {
            var message = ObsSetup.Enable();
            if (!store.Data.Preferences.UseAutomaticObs)
                store.Update(data => data with { Preferences = data.Preferences with { ObsAutomatic = true } });
            AutomaticObs = true;
            ObsMessage = Strings.Get(message);
        }
        catch (LocalizedError error) { ObsMessage = error.Message; }
        catch (Exception error)
        {
            Debug.WriteLine(error.GetType().Name);
            ObsMessage = Strings.Get("obs.setupFailed");
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!ThemeColors.TryHex(AccentHex, out var color)) { Message = Strings.Get("app.accentInvalid"); return; }
        var number = current.ObsPort;
        if (ManualObs && (!int.TryParse(Port, out number) || number is < 1 or > 65535))
        {
            Message = Strings.Get("error.obsPort");
            return;
        }

        try
        {
            var secret = Password.Length > 0 ? LocalStore.Protect(Password) : ClearPassword ? "" : current.ObsSecret;
            using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
            if (Autostart) key.SetValue(StartupName, $"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue(StartupName, throwOnMissingValue: false);
            var next = new Preferences(Light, number, secret, ThemeColors.Hex(color), AutomaticObs);
            store.Update(data => data with { Preferences = next });
            Saved?.Invoke(next);
            Message = Strings.Get("deck.saved");
        }
        catch (Exception failure)
        {
            Debug.WriteLine(failure);
            Message = Strings.Get("error.saveSettings");
        }
    }
}
