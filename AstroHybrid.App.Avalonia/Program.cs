using System;
using Avalonia;
using Avalonia.Media;

namespace AstroHybrid.App.Avalonia;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        // Selawik has no ✓ (U+2713); Inter does.
        .With(new FontManagerOptions
        {
            FontFallbacks = new[]
            {
                new FontFallback { FontFamily = new FontFamily("Inter") }
            }
        })
        .LogToTrace();
}
