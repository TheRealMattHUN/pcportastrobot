using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AstroHybrid.Input
{
    /// <summary>The part of a launcher's settings that holds the keyboard and mouse choices.</summary>
    public interface IKeyboardMouseSettings
    {
        /// <summary>The main and second key of the controls that differ from the defaults, or null.</summary>
        Dictionary<string, string?[]>? KeyBindings { get; set; }

        /// <summary>Null for the default.</summary>
        double? MouseSensitivity { get; set; }

        bool MouseInvertY { get; set; }

        /// <summary>Whether the game's button pictures show the keys. On by default.</summary>
        bool ShowKeysInPrompts { get; set; }
    }

    public sealed class GameControl(string name, string group, string label, params string[] defaults)
    {
        /// <summary>The name keymap.txt uses.</summary>
        public string Name { get; } = name;
        public string Group { get; } = group;
        public string Label { get; } = label;
        public IReadOnlyList<string> Defaults { get; } = defaults;
    }

    /// <summary>
    /// Keyboard and mouse bindings for both launchers. Inputs are physical keys under their SDL3 scancode name
    /// ("W", "Left Ctrl") or mouse buttons ("Mouse:Left").
    /// </summary>
    public static class KeyBindings
    {
        public const string FileName = "keymap.txt";
        public const string PathVariable = "ASTROHYBRID_KEYMAP";
        public const int Slots = 2;
        public const double DefaultSensitivity = 1.0;
        public const double MinSensitivity = 0.1;
        public const double MaxSensitivity = 5.0;

        /// <summary>In the order the launchers show them. The native side has the same defaults built in.</summary>
        public static IReadOnlyList<GameControl> Controls { get; } = new GameControl[]
        {
            new("LeftStickUp", "Movement", "Forward", "W"),
            new("LeftStickDown", "Movement", "Back", "S"),
            new("LeftStickLeft", "Movement", "Left", "A"),
            new("LeftStickRight", "Movement", "Right", "D"),
            new("Cross", "Actions", "Jump, hover, confirm (Cross)", "Space", "Return"),
            new("Square", "Actions", "Punch, spin, interact (Square)", "Mouse:Left"),
            new("Triangle", "Actions", "Call the bots (Triangle)", "F"),
            new("Circle", "Actions", "Back (Circle)", "Left Ctrl", "Backspace"),
            new("L2", "Actions", "Left hand (L2)", "Q"),
            new("R2", "Actions", "Right hand (R2)", "E"),
            new("Tilt", "Actions", "Hold to tilt with the mouse", "Mouse:Right"),
            new("Shake", "Actions", "Hold to shake", "R"),
            new("Options", "Actions", "Pause (Options)", "Escape", "Tab"),
            new("L1", "Other buttons", "L1", "Z"),
            new("R1", "Other buttons", "R1", "C"),
            new("L3", "Other buttons", "L3", "Left Shift"),
            new("R3", "Other buttons", "R3", "Mouse:Middle"),
            new("RightStickUp", "Camera", "Up"),
            new("RightStickDown", "Camera", "Down"),
            new("RightStickLeft", "Camera", "Left"),
            new("RightStickRight", "Camera", "Right"),
            new("Up", "D-pad", "Up", "Up"),
            new("Down", "D-pad", "Down", "Down", "G"),
            new("Left", "D-pad", "Left", "Left"),
            new("Right", "D-pad", "Right", "Right"),
            new("TouchPad", "Touchpad", "Press", "T"),
            new("TouchPadSwipeUp", "Touchpad", "Swipe up", "I"),
            new("TouchPadSwipeDown", "Touchpad", "Swipe down", "K"),
            new("TouchPadSwipeLeft", "Touchpad", "Swipe left", "J"),
            new("TouchPadSwipeRight", "Touchpad", "Swipe right", "L"),
        };

        /// <summary>The main and second key of every control. A key is on one control only.</summary>
        public static IReadOnlyDictionary<string, string?[]> Effective(IKeyboardMouseSettings settings)
        {
            var taken = new HashSet<string>();
            string?[] KeysOf(GameControl control)
            {
                IReadOnlyList<string?> keys = settings.KeyBindings is { } custom && custom.TryGetValue(control.Name, out var saved) && saved != null
                    ? saved : control.Defaults;
                var result = new string?[Slots];
                for (var slot = 0; slot < Slots && slot < keys.Count; slot++)
                {
                    if (keys[slot] is { } key && PhysicalKeys.CanBind(key) && taken.Add(key)) result[slot] = key;
                }
                return result;
            }

            // Changed controls first, so a default never takes a key the player gave to another control.
            return Controls.OrderBy(control => settings.KeyBindings?.ContainsKey(control.Name) == true ? 0 : 1)
                .ToDictionary(control => control.Name, KeysOf);
        }

        /// <summary>Puts an input in a slot of a control and takes it from wherever it was. Null clears the slot.</summary>
        public static void Assign(IKeyboardMouseSettings settings, string control, int slot, string? input)
        {
            var bindings = Effective(settings);
            foreach (var keys in bindings.Values)
            {
                for (var i = 0; i < Slots; i++)
                {
                    if (input != null && keys[i] == input) keys[i] = null;
                }
            }
            bindings[control][slot] = input;

            var changed = Controls
                .Where(c => !bindings[c.Name].SequenceEqual(Enumerable.Range(0, Slots).Select(i => c.Defaults.ElementAtOrDefault(i))))
                .ToDictionary(c => c.Name, c => bindings[c.Name]);
            settings.KeyBindings = changed.Count > 0 ? changed : null;
        }

        public static void RestoreDefaults(IKeyboardMouseSettings settings)
        {
            settings.KeyBindings = null;
            settings.MouseSensitivity = null;
            settings.MouseInvertY = false;
            settings.ShowKeysInPrompts = true;
        }

        public static double Sensitivity(IKeyboardMouseSettings settings) =>
            Math.Max(MinSensitivity, Math.Min(MaxSensitivity, settings.MouseSensitivity ?? DefaultSensitivity));

        /// <summary>Writes the file the game reads. A failure removes the old file if it can, and error says which keys the game then uses.</summary>
        public static bool TryWriteFile(IKeyboardMouseSettings settings, string folder, out string error)
        {
            var bindings = Effective(settings);
            var lines = Controls.SelectMany(control => bindings[control.Name].Where(key => key != null).Select(key => $"{control.Name}={key}"))
                .Prepend("# The launcher writes this file at every start of the game.")
                .Append("MouseSensitivity=" + Sensitivity(settings).ToString("0.0#", CultureInfo.InvariantCulture))
                .Append("MouseInvertY=" + (settings.MouseInvertY ? "1" : "0"));
            var path = Path.Combine(folder, FileName);
            error = "";
            try
            {
                if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
                File.WriteAllLines(path, lines);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                var keys = "its default keys";
                try
                {
                    File.Delete(path);
                }
                catch (Exception deletion) when (deletion is IOException or UnauthorizedAccessException)
                {
                    if (File.Exists(path)) keys = "the previous keys";
                }
                error = $"{FileName} could not be written, so the game uses {keys}: {exception.Message}";
                return false;
            }
        }
    }
}
