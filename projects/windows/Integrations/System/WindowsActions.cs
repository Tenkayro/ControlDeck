
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using ControlDeck.Localization;
using Windows.System;

namespace ControlDeck.Integrations.SystemActions;

internal static class WindowsActions
{
    private static readonly object InputGate = new();
    private static ushort[]? held;

    public static async Task Execute(string action, string argument, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        switch (action)
        {
            case "system.program":
                RequireLocalPath(argument);
                if (!File.Exists(argument) || !Path.GetExtension(argument).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                    throw new LocalizedError("error.program");
                Open(argument, Path.GetDirectoryName(argument));
                break;
            case "system.file":
                RequireLocalPath(argument);
                if (!File.Exists(argument) && !Directory.Exists(argument))
                    throw new LocalizedError("error.file");
                Open(argument);
                break;
            case "system.web":
                if (!Uri.TryCreate(argument, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                    throw new LocalizedError("error.web");
                Open(uri.AbsoluteUri);
                break;
            case "system.hotkey":
                Send(ParseChord(argument));
                break;
            case "system.macro":
                var steps = argument.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(ParseStep).ToArray();
                if (steps.Length is < 1 or > 32 || steps.Sum(step => step.Delay) > 4000)
                    throw new LocalizedError("error.macro");
                foreach (var (delay, keys) in steps)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (keys is not null) Send(keys);
                    else await Task.Delay(delay, cancel);
                }
                break;
            case "media.play":
                Send([0xB3]);
                break;
            case "media.next":
                Send([0xB0]);
                break;
            case "media.previous":
                Send([0xB1]);
                break;
            default:
                throw new LocalizedError("error.unavailable");
        }
    }

    private static void RequireLocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new LocalizedError("error.localPath");
    }

    internal static void Open(string target, string? directory = null)
    {
        using var process = Process.Start(new ProcessStartInfo(target)
        {
            UseShellExecute = true,
            WorkingDirectory = directory ?? ""
        });
    }

    private static (int Delay, ushort[]? Keys) ParseStep(string text)
    {
        if (!text.StartsWith("wait ", StringComparison.OrdinalIgnoreCase)) return (0, ParseChord(text));
        if (!int.TryParse(text[5..], out var delay) || delay is < 0 or > 2000)
            throw new LocalizedError("error.pause");
        return (delay, null);
    }

    private static ushort[] ParseChord(string chord)
    {
        var parts = chord.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 6) throw new LocalizedError("error.chord");
        var keys = parts.Select(ParseKey).ToArray();
        if (keys.Distinct().Count() != keys.Length) throw new LocalizedError("error.duplicateKey");
        return keys;
    }

    private static ushort ParseKey(string key)
    {
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
            return char.ToUpperInvariant(key[0]);
        var alias = key.ToUpperInvariant() switch
        {
            "CTRL" or "CONTROL" or "LEFTCTRL" => "LeftControl",
            "RIGHTCTRL" => "RightControl",
            "SHIFT" => "LeftShift",
            "ALT" or "LEFTALT" => "LeftMenu",
            "RIGHTALT" => "RightMenu",
            "WIN" or "LWIN" => "LeftWindows",
            "RWIN" => "RightWindows",
            "ESC" => "Escape",
            "DEL" => "Delete",
            "ENTER" => "Return",
            "CAPITAL" => "CapitalLock",
            "PRIOR" => "PageUp",
            "NEXT" => "PageDown",
            "APPS" => "Application",
            "SCROLL" => "Scroll",
            "SNAPSHOT" or "PRINTSCREEN" => "Snapshot",
            var digit when digit.Length == 2 && digit[0] == 'D' && char.IsAsciiDigit(digit[1]) => "Number" + digit[1],
            _ => key
        };
        if (alias.Length > 0 && char.IsAsciiLetter(alias[0]) && Enum.TryParse<VirtualKey>(alias, true, out var parsed) &&
            (uint)parsed is > 0 and <= 0xFE) return (ushort)parsed;
        if (SpecialKey(key) is { } special) return special;
        throw new LocalizedError("error.unknownKey", key);
    }

    private static ushort? SpecialKey(string key) => key.ToUpperInvariant() switch
    {
        "OEM1" or "OEMSEMICOLON" => 0xBA, "OEMPLUS" => 0xBB, "OEMCOMMA" => 0xBC, "OEMMINUS" => 0xBD,
        "OEMPERIOD" => 0xBE, "OEM2" or "OEMQUESTION" => 0xBF, "OEM3" or "OEMTILDE" => 0xC0,
        "OEM4" or "OEMOPENBRACKETS" => 0xDB, "OEM5" or "OEMPIPE" => 0xDC,
        "OEM6" or "OEMCLOSEBRACKETS" => 0xDD, "OEM7" or "OEMQUOTES" => 0xDE, "OEM8" => 0xDF,
        "OEM102" or "OEMBACKSLASH" => 0xE2, "MEDIANEXTTRACK" => 0xB0, "MEDIAPREVIOUSTRACK" => 0xB1,
        "MEDIASTOP" => 0xB2, "MEDIAPLAYPAUSE" => 0xB3, "VOLUMEMUTE" => 0xAD,
        "VOLUMEDOWN" => 0xAE, "VOLUMEUP" => 0xAF,
        _ => null
    };

    private static void Send(ushort[] keys)
    {
        var events = keys.Select(key => MakeInput(key, false))
            .Concat(keys.Reverse().Select(key => MakeInput(key, true))).ToArray();
        lock (InputGate)
        {
            if (held is not null) throw new LocalizedError("discord.holdBusy");
            if (Inject(events)) return;
            Release(keys);
            throw new LocalizedError("error.inputBlocked");
        }
    }

    internal static void SendShortcut(string chord) => Send(ParseChord(chord));

    internal static Action HoldShortcut(string chord)
    {
        var keys = ParseChord(chord);
        lock (InputGate)
        {
            if (held is not null) throw new LocalizedError("discord.holdBusy");
            if (!Inject(keys.Select(key => MakeInput(key, false)).ToArray()))
            {
                Release(keys);
                throw new LocalizedError("error.inputBlocked");
            }
            held = keys;
        }

        return () =>
        {
            lock (InputGate)
            {
                if (!ReferenceEquals(held, keys)) return;
                Release(keys);
                held = null;
            }
        };
    }

    private static void Release(ushort[] keys) => Inject(keys.Reverse().Select(key => MakeInput(key, true)).ToArray());

    private static bool Inject(Input[] events) => SendInput((uint)events.Length, events, Marshal.SizeOf<Input>()) == events.Length;

    private static Input MakeInput(ushort key, bool up) => new()
    {
        Type = 1,
        Data = new() { Key = new() { VirtualKey = key, Flags = (up ? 2u : 0u) | (IsExtended(key) ? 1u : 0u) } }
    };

    private static bool IsExtended(ushort key) => key is >= 0x21 and <= 0x2E or 0x5B or 0x5C or 0x6F or 0x90 or 0xA3 or 0xA5 or >= 0xA6 and <= 0xB7;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] events, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort VirtualKey, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
}
