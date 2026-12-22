using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using AstroHybrid.Input;

namespace AstroHybrid.App.Services
{
    // WPF's own key events name the character of a key, not its place on the keyboard, and hide which Enter or Home was pressed.
    internal static class WindowsKeyboard
    {
        internal const int WmKeyDown = 0x100, WmKeyUp = 0x101, WmSysKeyDown = 0x104, WmSysKeyUp = 0x105;
        private const uint KeyToScanCode = 4;
        private const int VkControl = 0x11, VkMenu = 0x12;
        private const long ExtendedKey = 1L << 24, WasDown = 1L << 30;

        /// <summary>The SDL name of the key in a key message, read as SDL reads it, or null when it has none.</summary>
        internal static string? KeyName(int virtualKey, long lParam)
        {
            var scanCode = (int)(lParam >> 16) & 0x7F;
            if (scanCode == 0)
            {
                // Remapping software may send a key without a scan code.
                scanCode = (int)MapVirtualKeyEx((uint)virtualKey, KeyToScanCode, GetKeyboardLayout(0));
                if (scanCode == 0xE11D) scanCode = 0xE046;
            }
            else if ((lParam & ExtendedKey) != 0) scanCode |= 0xE000;
            // Pause reports Num Lock's scan code without the extended flag.
            else if (scanCode == 0x45) scanCode = 0xE046;
            return PhysicalKeys.NamesByScanCode.TryGetValue(scanCode, out var name) ? name : null;
        }

        internal static bool IsRepeat(long lParam) => (lParam & WasDown) != 0;

        /// <summary>Windows sends a left Ctrl press just before AltGr.</summary>
        internal static bool IsAltGrControl(MSG message) =>
            (int)message.wParam == VkControl && ((long)message.lParam & ExtendedKey) == 0 &&
            PeekMessage(out var next, IntPtr.Zero, 0, 0, 0) && next.message is WmKeyDown or WmSysKeyDown &&
            (int)next.wParam == VkMenu && ((long)next.lParam & ExtendedKey) != 0 && next.time == message.time;

        /// <summary>The characters of the calling thread's keyboard layout by scan code.</summary>
        internal static IReadOnlyDictionary<int, string> ReadLayout() => ReadLayout(GetKeyboardLayout(0));

        internal static IReadOnlyDictionary<int, string> ReadLayout(IntPtr layout)
        {
            const uint scanCodeToKey = 3, keepKeyboardState = 4;
            var characters = new Dictionary<int, string>();
            var noKeysDown = new byte[256];
            foreach (var scanCode in PhysicalKeys.CharacterScanCodes)
            {
                var text = new StringBuilder(8);
                var key = MapVirtualKeyEx((uint)scanCode, scanCodeToKey, layout);
                // A negative count is a dead key, such as ^ on a French keyboard. Its character is in the text too.
                if (ToUnicodeEx(key, (uint)scanCode, noKeysDown, text, text.Capacity, keepKeyboardState, layout) == 0 || text.Length == 0) continue;
                var character = text[0];
                if (!char.IsWhiteSpace(character) && !char.IsControl(character)) characters[scanCode] = char.ToUpperInvariant(character).ToString();
            }
            return characters;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PeekMessage(out MSG message, IntPtr window, uint first, uint last, uint options);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint key, uint scanCode, byte[] keyState, StringBuilder text, int size, uint flags, IntPtr layout);
    }
}
