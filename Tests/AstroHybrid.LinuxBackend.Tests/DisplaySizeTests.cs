using System;
using AstroHybrid.App.Avalonia.Services;

internal static class DisplaySizeTests
{
    internal static void Check()
    {
        var preset = DisplaySizes.ForSavedSize(2560, 1440);
        Require(preset.Choices.Length == 5 && preset.Choices[preset.SelectedIndex] == new DisplaySize(2560, 1440),
            "A built-in preset should stay selected");

        var lowRes = DisplaySizes.ForSavedSize(960, 540);
        Require(lowRes.Choices[lowRes.SelectedIndex] == new DisplaySize(960, 540, "540p"),
            "540p preset should be selectable as a built-in resolution");

        var custom = DisplaySizes.ForSavedSize(3840, 2160);
        Require(custom.Choices[custom.SelectedIndex] == new DisplaySize(3840, 2160, "saved"),
            "The saved 4K dimensions were replaced by a preset");

        var malformed = DisplaySizes.ForSavedSize(-1, 1080);
        Require(malformed.Choices[malformed.SelectedIndex] == new DisplaySize(1920, 1080),
            "Invalid dimensions should show the default preset");
        Require(DisplaySizes.BestFit(1919, 1080) == new DisplaySize(1600, 900),
            "The Best Settings recommendation changed");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
