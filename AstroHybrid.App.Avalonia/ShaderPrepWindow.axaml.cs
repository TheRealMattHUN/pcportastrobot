using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia;

/// <summary>
/// Prepares the shaders. The dialog result says whether to start the game, false when the player closed the window.
/// The window stays open until the preparation has stopped, so nothing else starts beside it.
/// </summary>
public partial class ShaderPrepWindow : Window
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;
    private bool _playNow;
    private bool _stopped;

    /// <summary>Why the preparation could not be stopped, or null.</summary>
    public string? StopError { get; private set; }

    public ShaderPrepWindow(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => ElapsedText.Text = $"Elapsed: {(int)_clock.Elapsed.TotalSeconds}s");
        Opened += async (_, _) => await PrepareAsync();
        Closing += (_, e) =>
        {
            if (_stopped) return;
            e.Cancel = e.CloseReason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown);
            Stop();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private async Task PrepareAsync()
    {
        // Without prepared shaders the game still runs, so a failed preparation starts it too.
        var play = true;
        try
        {
            await _backend.PrepareShadersAsync(_settings, new Progress<string>(step => StatusText.Text = step), _stop.Token);
        }
        catch (OperationCanceledException)
        {
            play = _playNow;
        }
        catch (Exception exception) when (_stop.IsCancellationRequested)
        {
            StopError = exception.Message;
            play = false;
        }
        catch (Exception exception)
        {
            _backend.ReportShaderPrepFailure(exception);
        }
        _stopped = true;
        Close(play);
    }

    private void Stop()
    {
        _stop.Cancel();
        StatusText.Text = "Stopping...";
    }

    private void PlayNow(object? sender, RoutedEventArgs e)
    {
        _playNow = true;
        Stop();
    }
}
