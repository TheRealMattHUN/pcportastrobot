using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia;

/// <summary>Prepares the shaders. The dialog result says whether to start the game, false when the player closed the window.</summary>
public partial class ShaderPrepWindow : Window
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;
    private bool _playNow;

    public ShaderPrepWindow(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => ElapsedText.Text = $"Elapsed: {(int)_clock.Elapsed.TotalSeconds}s");
        Opened += async (_, _) => await PrepareAsync();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _stop.Cancel();
        };
    }

    private async Task PrepareAsync()
    {
        try
        {
            await _backend.PrepareShadersAsync(_settings, new Progress<string>(step => StatusText.Text = step), _stop.Token);
        }
        catch (OperationCanceledException) when (!_playNow)
        {
            return;
        }
        catch (OperationCanceledException)
        {
        }
        // Without prepared shaders the game still runs, so a failed preparation starts it too.
        Close(true);
    }

    private void PlayNow(object? sender, RoutedEventArgs e)
    {
        _playNow = true;
        _stop.Cancel();
    }
}
