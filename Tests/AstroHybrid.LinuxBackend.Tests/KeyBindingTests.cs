using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Input;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.Input;

internal static class KeyBindingTests
{
    private static readonly Dictionary<int, string> UsLayout = [];

    internal static void Check()
    {
        CheckKeyNames();
        CheckLabels();
        CheckConflicts();
        CheckSettings();
        CheckEditor();
        var folder = Directory.CreateTempSubdirectory("astrohybrid-keymap-test-").FullName;
        try { CheckFile(folder); }
        finally { Directory.Delete(folder, true); }
    }

    private static void CheckKeyNames()
    {
        var sdl = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "sdl-scancodes.txt")).Where(line => !line.StartsWith('#'))
            .Select(line => line.Split('\t')).ToDictionary(row => Convert.ToInt32(row[0], 16), row => row[1]);
        foreach (var (scanCode, name) in PhysicalKeys.NamesByScanCode)
            Require(sdl.GetValueOrDefault(scanCode) == name, $"SDL calls key {scanCode:X} {sdl.GetValueOrDefault(scanCode)}, not {name}");

        foreach (var (code, name) in PhysicalKeys.NamesByCode)
            Require(Enum.TryParse<PhysicalKey>(code, out _), $"Avalonia has no physical key {code} for {name}");
        Require(PhysicalKeys.NamesByCode[nameof(PhysicalKey.IntlBackslash)] == "NonUSBackslash" &&
                PhysicalKeys.NamesByCode[nameof(PhysicalKey.NumPad7)] == "Keypad 7" &&
                PhysicalKeys.NamesByCode[nameof(PhysicalKey.ControlRight)] == "Right Ctrl", "Wrong key name");
        Require(PhysicalKeys.Refusal("Escape") is null && PhysicalKeys.Refusal(null) is not null, "Wrong refusal");
        foreach (var reserved in new[] { "F1", "F2", "F7", "F8", "F11" })
            Require(PhysicalKeys.Refusal(reserved) is not null && !PhysicalKeys.CanBind(reserved), reserved + " can be bound");
    }

    private static void CheckLabels()
    {
        var hungarian = new Dictionary<int, string> { [0x15] = "Z", [0x2C] = "Y", [0x27] = "É", [0x56] = "Í" };
        Require(PhysicalKeys.Label("Z", hungarian) == "Y" && PhysicalKeys.Label(";", hungarian) == "É" &&
                PhysicalKeys.Label("NonUSBackslash", hungarian) == "Í", "A label does not follow the keyboard layout");
        Require(PhysicalKeys.Label("Z", UsLayout) == "Z" && PhysicalKeys.Label("Return", hungarian) == "Enter" &&
                PhysicalKeys.Label("Mouse:X1", hungarian) == "Mouse 4", "Wrong fallback label");
        // ú, ő and a dead ^.
        Require(X11Keyboard.Character(0xFA) == "Ú" && X11Keyboard.Character(0x1F5) == "Ő" && X11Keyboard.Character(0xFE52) == "^" &&
                X11Keyboard.Character(0) is null, "Wrong character for an X11 key symbol");
    }

    private static void CheckConflicts()
    {
        var settings = new AppSettings();
        KeyBindings.Assign(settings, "Cross", 1, "F");
        var bindings = KeyBindings.Effective(settings);
        Require(bindings["Cross"].SequenceEqual(new[] { "Space", "F" }) && bindings["Triangle"].SequenceEqual(new string?[] { null, null }),
            "A moved key did not leave its old control");
        Require(settings.KeyBindings!.Keys.Order().SequenceEqual(new[] { "Cross", "Triangle" }), "Unchanged controls were saved");

        KeyBindings.Assign(settings, "Cross", 1, "Return");
        KeyBindings.Assign(settings, "Triangle", 0, "F");
        Require(settings.KeyBindings is null, "Bindings that equal the defaults were saved");

        KeyBindings.Assign(settings, "Options", 0, null);
        Require(KeyBindings.Effective(settings)["Options"].SequenceEqual(new[] { null, "Tab" }), "Clearing a key changed the other one");

        // As after an update that gives Triangle a default the player already uses for Jump.
        var older = new AppSettings { KeyBindings = new() { ["Cross"] = ["F", null] } };
        Require(KeyBindings.Effective(older)["Cross"][0] == "F" && KeyBindings.Effective(older)["Triangle"][0] is null,
            "A default took a key the player had chosen");

        var edited = new AppSettings { KeyBindings = new() { ["Cross"] = ["F7", "Nonsense", "W"], ["Unknown"] = ["P"], ["Circle"] = null! } };
        Require(KeyBindings.Effective(edited)["Cross"].All(key => key is null) && KeyBindings.Effective(edited)["LeftStickUp"][0] == "W" &&
                KeyBindings.Effective(edited)["Circle"][0] == "Left Ctrl", "An invalid saved binding was used");
    }

    private static void CheckSettings()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("""{ "GamePath": "/dump", "DsWirelessHaptics": true }""")!;
        Require(old is { GamePath: "/dump", DsWirelessHaptics: true, KeyBindings: null, MouseSensitivity: null, MouseInvertY: false, ShowKeysInPrompts: true } &&
                KeyBindings.Sensitivity(old) == 1.0, "An older settings file did not load with the default keys");

        KeyBindings.Assign(old, "Shake", 1, "Mouse:X2");
        old.MouseSensitivity = 2.5;
        old.MouseInvertY = true;
        old.ShowKeysInPrompts = false;
        var loaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(old))!;
        Require(KeyBindings.Effective(loaded)["Shake"].SequenceEqual(new[] { "R", "Mouse:X2" }) && loaded.KeyBindings!.Count == 1 &&
                loaded is { MouseSensitivity: 2.5, MouseInvertY: true, ShowKeysInPrompts: false, GamePath: "/dump" }, "The bindings were not saved");
    }

    private static void CheckEditor()
    {
        var settings = new AppSettings();
        var saves = 0;
        var editor = new KeyBindingEditor(() => settings, () => UsLayout, () => saves++);
        var rows = editor.LeftGroups.Concat(editor.RightGroups).SelectMany(group => group.Rows).ToArray();
        Require(rows.Length == KeyBindings.Controls.Count, "A control is missing from the page");
        var jump = rows.Single(row => row.Main.Control.Name == "Cross").Main;
        var pause = rows.Single(row => row.Main.Control.Name == "Options").Main;

        editor.Listen(jump);
        editor.Press("F7");
        Require(editor is { IsRefused: true, Listening: not null } && editor.Hint.StartsWith("F7 frees") && saves == 0, "A reserved key was not refused");
        editor.Press("Escape");
        Require(editor is { IsRefused: false, Listening: null } && jump.Text == "Esc" && pause.Text == "" && saves == 1, "Escape was not bound");

        editor.Listen(jump);
        editor.Cancel();
        Require(jump is { Text: "Esc", IsListening: false } && saves == 1, "Cancelling changed the key");
        editor.Listen(jump);
        editor.Clear();
        Require(jump.Text == "" && saves == 2, "The key was not cleared");
        editor.Sensitivity = 1.7000000000000002;
        Require(settings.MouseSensitivity == 1.7 && editor.CanRestoreDefaults, "The sensitivity was not saved");
        editor.RestoreDefaults();
        Require(jump.Text == "Space" && pause.Text == "Esc" && settings is { KeyBindings: null, MouseSensitivity: null } && !editor.CanRestoreDefaults,
            "The defaults were not restored");
    }

    private static void CheckFile(string folder)
    {
        var path = Path.Combine(folder, "keymap.txt");
        Require(KeyBindings.TryWriteFile(new AppSettings(), folder, out _), "The file was not written");
        // These are also the defaults built into the native side.
        Require(File.ReadLines(path).Where(line => !line.StartsWith('#')).SequenceEqual("""
            LeftStickUp=W
            LeftStickDown=S
            LeftStickLeft=A
            LeftStickRight=D
            Cross=Space
            Cross=Return
            Square=Mouse:Left
            Triangle=F
            Circle=Left Ctrl
            Circle=Backspace
            L2=Q
            R2=E
            Tilt=Mouse:Right
            Shake=R
            Options=Escape
            Options=Tab
            L1=Z
            R1=C
            L3=Left Shift
            R3=Mouse:Middle
            Up=Up
            Down=Down
            Down=G
            Left=Left
            Right=Right
            TouchPad=T
            TouchPadSwipeUp=I
            TouchPadSwipeDown=K
            TouchPadSwipeLeft=J
            TouchPadSwipeRight=L
            MouseSensitivity=1.0
            MouseInvertY=0
            """.ReplaceLineEndings("\n").Split('\n')), "Wrong default file: " + File.ReadAllText(path));

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new("hu-HU");
        var settings = new AppSettings { MouseSensitivity = 2.5, MouseInvertY = true };
        KeyBindings.Assign(settings, "RightStickUp", 0, "=");
        KeyBindings.TryWriteFile(settings, folder, out _);
        System.Globalization.CultureInfo.CurrentCulture = culture;
        var lines = File.ReadAllLines(path);
        Require(new[] { "RightStickUp==", "MouseSensitivity=2.5", "MouseInvertY=1" }.All(lines.Contains), "The choices are not in the file");
        Require(File.ReadAllBytes(path)[0] == '#', "The file starts with a byte order mark");

        Require(!KeyBindings.TryWriteFile(settings, Path.Combine(folder, "missing"), out var error) && error != "", "A failed write was not reported");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Require(KeyBindings.TryWriteFile(new AppSettings(), folder, out _) && File.ReadLines(path).Contains("MouseSensitivity=1.0"), "A read-only file kept the previous keys");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
