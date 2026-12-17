using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Localization;
using Microsoft.Win32;

namespace ControlDeck.Editor;

public sealed partial class SettingsViewModel : ObservableObject
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "ControlDeck";
    private readonly LocalStore store;
    private Preferences current;

    [ObservableProperty] public partial bool Light { get; set; }
    [ObservableProperty] public partial bool Autostart { get; set; }
    [ObservableProperty] public partial string Port { get; set; }
    [ObservableProperty] public partial string Password { get; set; }
    [ObservableProperty] public partial bool ClearPassword { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ManualObs))] public partial bool AutomaticObs { get; set; }
    [ObservableProperty] public partial string ObsMessage { get; set; } = Strings.Get("obs.setupDetails");
    [ObservableProperty] public partial string AccentHex { get; set; }
    [ObservableProperty] public partial string Message { get; set; }

    public bool ReduceMotion { get; set; }
    public bool AlwaysShowScrollbars { get; set; }
    public bool CheckUpdates { get; set; }
    public int SaveCount { get; private set; }

    public bool HasPassword => current.ObsSecret.Length > 0;
    public bool ManualObs => !AutomaticObs;
    internal event Action<Preferences>? Saved;

    internal SettingsViewModel(LocalStore store)
    {
        Password = "";
        Message = "";
        this.store = store;
        current = store.Data.Preferences;
        Light = current.Light;
        ReduceMotion = current.ReduceMotion;
        AlwaysShowScrollbars = current.AlwaysShowScrollbars;
        CheckUpdates = current.CheckUpdates;
        AutomaticObs = current.UseAutomaticObs;
        Port = current.ObsPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AccentHex = current.Accent;
        using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
        Autostart = key?.GetValue(StartupName) is string;
    }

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
            var next = new Preferences(Light, number, secret, ThemeColors.Hex(color), AutomaticObs,
                ReduceMotion, AlwaysShowScrollbars, CheckUpdates);
            store.Update(data => data with { Preferences = next });
            current = next;
            Password = "";
            ClearPassword = false;
            SaveCount++;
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
