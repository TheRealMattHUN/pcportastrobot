using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AstroHybrid.Input;

namespace AstroHybrid.App.Avalonia.Services;

internal static class X11Keyboard
{
    private const uint CoreKeyboard = 0x100;
    private const int EvdevToX11 = 8;

    // The keysyms from dead_grave (0xFE50) to dead_ogonek (0xFE5C).
    private const string DeadKeys = "`´^~¯˘˙¨°˝ˇ¸˛";

    /// <summary>The characters of the active keyboard layout by scan code. Empty without an X server.</summary>
    public static IReadOnlyDictionary<int, string> ReadLayout()
    {
        var characters = new Dictionary<int, string>();
        try
        {
            var display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero) return characters;
            try
            {
                var group = XkbGetState(display, CoreKeyboard, out var state) == 0 ? state.Group : 0;
                foreach (var scanCode in PhysicalKeys.CharacterScanCodes)
                {
                    var keysym = XkbKeycodeToKeysym(display, (uint)(scanCode + EvdevToX11), group, 0);
                    if (Character(keysym) is { } character) characters[scanCode] = character;
                }
            }
            finally
            {
                XCloseDisplay(display);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // Labels then show the US layout.
        }
        return characters;
    }

    internal static string? Character(nuint keysym)
    {
        if (keysym is >= 0xFE50 and <= 0xFE5C) return DeadKeys[(int)(keysym - 0xFE50)].ToString();
        // Latin-1 keysyms are their own character. libxkbcommon knows the older national ones, such as ő.
        var code = keysym is > 0x20 and <= 0xFF ? (uint)keysym : NationalCharacter((uint)keysym);
        return code > 0x20 && char.ConvertFromUtf32((int)code) is var text && !char.IsControl(text, 0) ? text.ToUpperInvariant() : null;
    }

    // Without libxkbcommon only the national letters lose their label.
    private static uint NationalCharacter(uint keysym)
    {
        try
        {
            return xkb_keysym_to_utf32(keysym);
        }
        catch (DllNotFoundException)
        {
            return 0;
        }
    }

    // XkbStateRec. Only the active layout is read.
    [StructLayout(LayoutKind.Sequential, Size = 32)]
    private struct XkbState
    {
        public byte Group;
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XkbGetState(IntPtr display, uint device, out XkbState state);

    [DllImport("libX11.so.6")]
    private static extern nuint XkbKeycodeToKeysym(IntPtr display, uint keycode, int group, int level);

    [DllImport("libxkbcommon.so.0")]
    private static extern uint xkb_keysym_to_utf32(uint keysym);
}
