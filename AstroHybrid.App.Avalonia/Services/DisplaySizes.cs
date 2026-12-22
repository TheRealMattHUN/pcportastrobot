using System;

namespace AstroHybrid.App.Avalonia.Services;

internal readonly record struct DisplaySize(int Width, int Height, string? LabelSuffix = null)
{
    public override string ToString() => LabelSuffix == null
        ? $"{Width} x {Height}"
        : $"{Width} x {Height} ({LabelSuffix})";
}

internal static class DisplaySizes
{
    private static readonly DisplaySize[] Presets =
    [
        new(960, 540, "540p"), new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440),
    ];

    internal static (DisplaySize[] Choices, int SelectedIndex) ForSavedSize(int width, int height)
    {
        int index = Array.FindIndex(Presets, choice => choice.Width == width && choice.Height == height);
        if (index >= 0) return (Presets, index);
        if (width <= 0 || height <= 0)
            return (Presets, Array.FindIndex(Presets, choice => choice.Width == 1920 && choice.Height == 1080));
        return ([.. Presets, new DisplaySize(width, height, "saved")], Presets.Length);
    }

    internal static DisplaySize BestFit(double width, double height)
    {
        var best = Presets[0];
        foreach (var candidate in Presets)
        {
            if (candidate.Width <= width && candidate.Height <= height)
                best = candidate;
        }
        return best;
    }
}
