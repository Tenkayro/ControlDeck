using System.Diagnostics;
using System.Text.Json;
using ControlDeck.Deck;
using ControlDeck.Integrations.Obs;
using ControlDeck.Localization;
using Microsoft.Win32;

namespace ControlDeck.Editor;

internal sealed class SettingsViewModel(LocalStore store)
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "ControlDeck";
    private string obsMessage = Strings.Get("obs.setupDetails");
    internal event Action<Preferences>? Saved;

    internal object Snapshot()
    {
        var current = store.Data.Preferences;
        using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
        return new
        {
            current.Light, accentHex = current.Accent, autostart = key?.GetValue(StartupName) is string,
            automaticObs = current.UseAutomaticObs, current.ReduceMotion, current.AlwaysShowScrollbars,
            current.CheckUpdates, version = typeof(ShellWindow).Assembly.GetName().Version?.ToString(3),
            port = current.ObsPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            hasPassword = current.ObsSecret.Length > 0, obsMessage
        };
    }

    internal void SetupObs()
    {
        try
        {
            var message = ObsSetup.Enable();
            store.Update(data => data with { Preferences = data.Preferences with { ObsAutomatic = true } });
            obsMessage = Strings.Get(message);
        }
        catch (LocalizedError error) { obsMessage = error.Message; }
        catch (Exception error)
        {
            Debug.WriteLine(error.GetType().Name);
            obsMessage = Strings.Get("obs.setupFailed");
        }
    }

    internal void Change(string field, JsonElement value)
    {
        try
        {
            if (field == "autostart")
            {
                using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
                if (value.GetBoolean()) key.SetValue(StartupName, $"\"{Environment.ProcessPath}\" --tray");
                else key.DeleteValue(StartupName, throwOnMissingValue: false);
                return;
            }
            var current = store.Data.Preferences;
            var next = field switch
            {
                "light" => current with { Light = value.GetBoolean() },
                "reduceMotion" => current with { ReduceMotion = value.GetBoolean() },
                "alwaysShowScrollbars" => current with { AlwaysShowScrollbars = value.GetBoolean() },
                "checkUpdates" => current with { CheckUpdates = value.GetBoolean() },
                "automaticObs" => current with { ObsAutomatic = value.GetBoolean() },
                "accentHex" when ThemeColors.TryHex(value.GetString() ?? "", out var color) =>
                    current with { Accent = ThemeColors.Hex(color) },
                "accentHex" => throw new LocalizedError("app.accentInvalid"),
                "port" when int.TryParse(value.GetString(), out var port) && port is >= 1 and <= 65535 =>
                    current with { ObsPort = port },
                "port" => throw new LocalizedError("error.obsPort"),
                "password" when value.GetString() is { Length: > 0 and <= 256 } password =>
                    current with { ObsSecret = LocalStore.Protect(password) },
                "clearPassword" when value.GetBoolean() => current with { ObsSecret = "" },
                _ => throw new InvalidDataException()
            };
            if (next == current) return;
            store.Update(data => data with { Preferences = next });
            if (current.Light != next.Light || current.Accent != next.Accent) Saved?.Invoke(next);
        }
        catch (LocalizedError) { throw; }
        catch (Exception error)
        {
            Debug.WriteLine(error.GetType().Name);
            throw new LocalizedError("error.saveSettings");
        }
    }
}
