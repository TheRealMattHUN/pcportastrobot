using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Platform;

namespace AstroHybrid.App.Avalonia;

internal static class WindowSizing
{
    /// <summary>The primary display, or the first one: X11 does not have to name a primary display.</summary>
    public static Screen? MainScreen(this TopLevel window) => window.Screens?.Primary ?? window.Screens?.All.FirstOrDefault();

    /// <summary>Shrinks a window that would not fit the work area, so its bottom buttons stay on screen.</summary>
    public static void FitToWorkArea(this Window window)
    {
        if (window.MainScreen() is not { } screen)
        {
            return;
        }

        var work = screen.WorkingArea.Size.ToSize(screen.Scaling);
        if (window.Width > work.Width * 0.94) window.Width = work.Width * 0.92;
        if (window.Height > work.Height * 0.94) window.Height = work.Height * 0.92;
        window.MinWidth = Math.Min(window.MinWidth, window.Width);
        window.MinHeight = Math.Min(window.MinHeight, window.Height);
    }
}
