using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia;

public partial class SetupWindow : Window
{
    private enum Step { Select, Checking, Checked, Installing }

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly StringBuilder _output = new();
    private CancellationTokenSource? _check;
    private Step _step = Step.Select;

    public SetupWindow(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;
        GamePathBox.Text = settings.GamePath;
        this.FitToWorkArea();
        ShowStep(Step.Select);

        Closing += (_, e) =>
        {
            // Closing half-way would leave the game program half-written.
            e.Cancel = _step == Step.Installing;
            if (e.Cancel) return;
            _check?.Cancel();
            _backend.SetGamePath(_settings.GamePath);
        };
    }

    // A path pasted from a terminal or file manager may come with quotes.
    private string GamePath => (GamePathBox.Text ?? "").Trim().Trim('"', '\'').Trim();

    private void ShowStep(Step step, string? error = null)
    {
        _step = step;
        var installing = step == Step.Installing;

        WelcomePanel.IsVisible = step == Step.Select && GamePath.Length == 0;
        SelectionPanel.IsVisible = !installing;
        CheckingPanel.IsVisible = step == Step.Checking;
        GameInfoPanel.IsVisible = step == Step.Checked;
        InstallPanel.IsVisible = installing;
        ErrorText.Text = error;
        ErrorText.IsVisible = error is not null;

        CancelButton.IsEnabled = !installing;
        CheckButton.IsVisible = step is Step.Select or Step.Checking;
        CheckButton.IsEnabled = step == Step.Select && GamePath.Length > 0;
        InstallButton.IsVisible = step == Step.Checked;
    }

    private void OnGamePathChanged(object? sender, TextChangedEventArgs e)
    {
        if (_step == Step.Installing) return;
        _check?.Cancel();
        OutputBox.IsVisible = false;
        ShowStep(Step.Select);
    }

    private async void Browse(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select your Astro Bot PS5 game dump folder (containing eboot.bin)",
            AllowMultiple = false,
        });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { Length: > 0 } path)
        {
            GamePathBox.Text = path;
            await CheckAsync();
        }
    }

    private async void Check(object? sender, RoutedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        _check?.Cancel();
        var path = GamePath;
        if (!Directory.Exists(path))
        {
            ShowStep(Step.Select, "Game folder not found.");
            return;
        }

        _backend.SetGamePath(path);

        using var check = new CancellationTokenSource();
        _check = check;
        ShowStep(Step.Checking);
        try
        {
            var result = await _backend.CheckAsync(path, cancellationToken: check.Token);
            if (check.IsCancellationRequested) return;
            if (!result.Success)
            {
                ShowStep(Step.Select, LastLine(result.Output) ?? $"Check failed (exit {result.ExitCode}).");
                return;
            }

            (TitleIdValue.Text, VersionValue.Text) = _backend.GameInfo;
            EbootSizeValue.Text = Backend.FormatBytes(new FileInfo(Path.Combine(path, "eboot.bin")).Length);
            ShowStep(Step.Checked);
        }
        catch (OperationCanceledException)
        {
            // The path changed or the window closed.
        }
        catch (Exception exception)
        {
            ShowStep(Step.Select, $"Validation error: {exception.Message}");
        }
        finally
        {
            if (ReferenceEquals(_check, check)) _check = null;
        }
    }

    private async void Install(object? sender, RoutedEventArgs e)
    {
        if (_backend.GameRunning)
        {
            ShowStep(Step.Checked, "Stop the game before rebuilding the installation.");
            return;
        }

        var path = GamePath;
        _settings.GamePath = path;
        _backend.SaveSettings(_settings);
        lock (_output) _output.Clear();
        OutputBox.Show("");
        OutputBox.IsVisible = true;
        ShowStep(Step.Installing);

        string? error;
        try
        {
            // Both parts run every time, so an existing install is rebuilt from the selected dump.
            error = await RunSetupAsync(path, false, "Building the base runtime...")
                    ?? await RunSetupAsync(path, true, "Laying out the hybrid runtime...");
        }
        catch (Exception exception)
        {
            error = $"Installation error: {exception.Message}";
        }

        _backend.SetStatus(error is null ? "Ready" : "Installation failed");
        if (error is null)
        {
            InstallStatusText.Text = "Installation complete!";
            InstallProgress.IsIndeterminate = false;
            await Task.Delay(1000);
            _step = Step.Select;
            Close();
        }
        else
        {
            ShowStep(Step.Select, error);
        }
    }

    private async Task<string?> RunSetupAsync(string path, bool hybrid, string status)
    {
        InstallStatusText.Text = status;
        _backend.SetStatus(status, true);
        var result = await _backend.SetupAsync(path, hybrid, AppendOutput);
        return result.Success ? null : $"Setup failed (exit {result.ExitCode}): {LastLine(result.Output)}";
    }

    private void AppendOutput(string line)
    {
        lock (_output) _output.AppendLine(line);
        Dispatcher.UIThread.Post(() =>
        {
            lock (_output) OutputBox.Show(_output.ToString());
        });
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private static string? LastLine(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
}
