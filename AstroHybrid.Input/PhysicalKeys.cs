using System;
using System.Collections.Generic;
using System.Linq;

namespace AstroHybrid.Input
{
    /// <summary>The keys a control can have: their SDL3 scancode names, how the systems report them, and their labels.</summary>
    public static class PhysicalKeys
    {
        // ScanCode is the Windows scan code, with 0xE000 added for extended keys. For the character keys it is also the
        // Linux evdev code. Code is the key's name in the W3C UI Events standard, which Avalonia's PhysicalKey follows.
        private sealed class Key(string name, int scanCode, string code, string? label = null)
        {
            public string Name { get; } = name;
            public int ScanCode { get; } = scanCode;
            public string Code { get; } = code;

            /// <summary>Null for a key whose character depends on the keyboard layout.</summary>
            public string? Label { get; } = label;
        }

        private static readonly Key[] Keys =
        {
            new("1", 0x02, "Digit1"), new("2", 0x03, "Digit2"), new("3", 0x04, "Digit3"), new("4", 0x05, "Digit4"),
            new("5", 0x06, "Digit5"), new("6", 0x07, "Digit6"), new("7", 0x08, "Digit7"), new("8", 0x09, "Digit8"),
            new("9", 0x0A, "Digit9"), new("0", 0x0B, "Digit0"), new("-", 0x0C, "Minus"), new("=", 0x0D, "Equal"),
            new("Q", 0x10, "Q"), new("W", 0x11, "W"), new("E", 0x12, "E"), new("R", 0x13, "R"), new("T", 0x14, "T"),
            new("Y", 0x15, "Y"), new("U", 0x16, "U"), new("I", 0x17, "I"), new("O", 0x18, "O"), new("P", 0x19, "P"),
            new("[", 0x1A, "BracketLeft"), new("]", 0x1B, "BracketRight"),
            new("A", 0x1E, "A"), new("S", 0x1F, "S"), new("D", 0x20, "D"), new("F", 0x21, "F"), new("G", 0x22, "G"),
            new("H", 0x23, "H"), new("J", 0x24, "J"), new("K", 0x25, "K"), new("L", 0x26, "L"),
            new(";", 0x27, "Semicolon"), new("'", 0x28, "Quote"), new("`", 0x29, "Backquote"), new("\\", 0x2B, "Backslash"),
            new("Z", 0x2C, "Z"), new("X", 0x2D, "X"), new("C", 0x2E, "C"), new("V", 0x2F, "V"), new("B", 0x30, "B"),
            new("N", 0x31, "N"), new("M", 0x32, "M"), new(",", 0x33, "Comma"), new(".", 0x34, "Period"), new("/", 0x35, "Slash"),
            new("NonUSBackslash", 0x56, "IntlBackslash"),

            new("Escape", 0x01, "Escape", "Esc"), new("Backspace", 0x0E, "Backspace", "Backspace"), new("Tab", 0x0F, "Tab", "Tab"),
            new("Return", 0x1C, "Enter", "Enter"), new("Space", 0x39, "Space", "Space"), new("CapsLock", 0x3A, "CapsLock", "Caps Lock"),
            new("Left Ctrl", 0x1D, "ControlLeft", "Left Ctrl"), new("Right Ctrl", 0xE01D, "ControlRight", "Right Ctrl"),
            new("Left Shift", 0x2A, "ShiftLeft", "Left Shift"), new("Right Shift", 0x36, "ShiftRight", "Right Shift"),
            new("Left Alt", 0x38, "AltLeft", "Left Alt"), new("Right Alt", 0xE038, "AltRight", "Right Alt"),
            new("Up", 0xE048, "ArrowUp", "↑"), new("Down", 0xE050, "ArrowDown", "↓"),
            new("Left", 0xE04B, "ArrowLeft", "←"), new("Right", 0xE04D, "ArrowRight", "→"),
            new("Insert", 0xE052, "Insert", "Insert"), new("Delete", 0xE053, "Delete", "Delete"),
            new("Home", 0xE047, "Home", "Home"), new("End", 0xE04F, "End", "End"),
            new("PageUp", 0xE049, "PageUp", "Page Up"), new("PageDown", 0xE051, "PageDown", "Page Down"),
            new("Pause", 0xE046, "Pause", "Pause"), new("ScrollLock", 0x46, "ScrollLock", "Scroll Lock"),

            new("Numlock", 0xE045, "NumLock", "Num Lock"),
            new("Keypad 7", 0x47, "NumPad7", "Num 7"), new("Keypad 8", 0x48, "NumPad8", "Num 8"), new("Keypad 9", 0x49, "NumPad9", "Num 9"),
            new("Keypad 4", 0x4B, "NumPad4", "Num 4"), new("Keypad 5", 0x4C, "NumPad5", "Num 5"), new("Keypad 6", 0x4D, "NumPad6", "Num 6"),
            new("Keypad 1", 0x4F, "NumPad1", "Num 1"), new("Keypad 2", 0x50, "NumPad2", "Num 2"), new("Keypad 3", 0x51, "NumPad3", "Num 3"),
            new("Keypad 0", 0x52, "NumPad0", "Num 0"), new("Keypad .", 0x53, "NumPadDecimal", "Num ."),
            new("Keypad /", 0xE035, "NumPadDivide", "Num /"), new("Keypad *", 0x37, "NumPadMultiply", "Num *"),
            new("Keypad -", 0x4A, "NumPadSubtract", "Num -"), new("Keypad +", 0x4E, "NumPadAdd", "Num +"),
            new("Keypad Enter", 0xE01C, "NumPadEnter", "Num Enter"),

            new("F1", 0x3B, "F1", "F1"), new("F2", 0x3C, "F2", "F2"), new("F3", 0x3D, "F3", "F3"), new("F4", 0x3E, "F4", "F4"),
            new("F5", 0x3F, "F5", "F5"), new("F6", 0x40, "F6", "F6"), new("F7", 0x41, "F7", "F7"), new("F8", 0x42, "F8", "F8"),
            new("F9", 0x43, "F9", "F9"), new("F10", 0x44, "F10", "F10"), new("F11", 0x57, "F11", "F11"), new("F12", 0x58, "F12", "F12"),
            new("F13", 0x64, "F13", "F13"), new("F14", 0x65, "F14", "F14"), new("F15", 0x66, "F15", "F15"), new("F16", 0x67, "F16", "F16"),
            new("F17", 0x68, "F17", "F17"), new("F18", 0x69, "F18", "F18"), new("F19", 0x6A, "F19", "F19"), new("F20", 0x6B, "F20", "F20"),
            new("F21", 0x6C, "F21", "F21"), new("F22", 0x6D, "F22", "F22"), new("F23", 0x6E, "F23", "F23"), new("F24", 0x76, "F24", "F24"),
        };

        private static readonly Dictionary<string, string> MouseLabels = new()
        {
            ["Mouse:Left"] = "Left click", ["Mouse:Right"] = "Right click", ["Mouse:Middle"] = "Middle click",
            ["Mouse:X1"] = "Mouse 4", ["Mouse:X2"] = "Mouse 5",
        };

        // Kyty's own shortcuts. It handles them before the bindings.
        private static readonly Dictionary<string, string> Reserved = new()
        {
            ["F1"] = "F1 is a shortcut of the game window.", ["F2"] = "F2 is a shortcut of the game window.",
            ["F7"] = "F7 frees and captures the mouse.", ["F8"] = "F8 is a shortcut of the game window.",
            ["F11"] = "F11 switches fullscreen.",
        };

        private static readonly Dictionary<string, Key> ByName = Keys.ToDictionary(key => key.Name);
        private static readonly Dictionary<int, string> ByScanCode = Keys.ToDictionary(key => key.ScanCode, key => key.Name);
        private static readonly Dictionary<string, string> ByCode = Keys.ToDictionary(key => key.Code, key => key.Name);

        public static IReadOnlyDictionary<int, string> NamesByScanCode => ByScanCode;
        public static IReadOnlyDictionary<string, string> NamesByCode => ByCode;

        /// <summary>The scan codes of the keys whose label comes from the keyboard layout.</summary>
        public static IEnumerable<int> CharacterScanCodes => Keys.Where(key => key.Label == null).Select(key => key.ScanCode);

        public static bool CanBind(string input) =>
            MouseLabels.ContainsKey(input) || ByName.ContainsKey(input) && !Reserved.ContainsKey(input);

        /// <summary>Why a pressed key cannot be bound, or null when it can. Pass null for a key that is not in the table.</summary>
        public static string? Refusal(string? input) =>
            input == null ? "The game cannot use this key." : Reserved.TryGetValue(input, out var reason) ? reason : null;

        /// <summary>
        /// What to call an input on screen. <paramref name="layout"/> has the characters of the player's keyboard layout by
        /// scan code, from the launcher's KeyboardLayout.Read(). A key that is not in it gets its US character.
        /// </summary>
        public static string Label(string input, IReadOnlyDictionary<int, string> layout)
        {
            if (MouseLabels.TryGetValue(input, out var mouse)) return mouse;
            if (!ByName.TryGetValue(input, out var key)) return input;
            if (key.Label != null) return key.Label;
            if (layout.TryGetValue(key.ScanCode, out var character)) return character;
            return key.Name == "NonUSBackslash" ? "<" : key.Name;
        }
    }
}
