using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class InstallationView : UserControl, IPageRefresh
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _outputTimer;
    private bool _confirmUninstall;

    public InstallationView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        // The game can print many lines per frame, so the box follows at a fixed rate while it is visible.
        _outputTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => ShowGameOutput());
        Loaded += (_, _) =>
        {
            RefreshPage();
            _outputTimer.Start();
        };
        Unloaded += (_, _) => _outputTimer.Stop();
    }

    public void RefreshPage()
    {
        var installed = _backend.HybridReady;
        StatusValue.Text = installed ? "Ready" : "Not Installed";
        StatusValue.Foreground = this.FindResource(installed ? "StatusReadyBrush" : "StatusMissingBrush") as IBrush;

        InstallPathValue.Text = installed ? _backend.HybridDirectory : "Not installed";
        DumpValue.Text = Directory.Exists(_settings.GamePath) ? _settings.GamePath
            : string.IsNullOrWhiteSpace(_settings.GamePath) ? "Not configured"
            : $"{_settings.GamePath} (not found)";

        var (titleId, version) = _backend.GameInfo;
        VersionValue.Text = version.Length > 0 ? version : "Unknown";
        TitleIdValue.Text = titleId.Length > 0 ? titleId : "Unknown";
        InstalledValue.Text = _backend.InstalledAt;
        (AnyPs5Value.Text, KytyValue.Text) = _backend.ToolVersions();
        _ = LoadSizeAsync();

        _confirmUninstall = false;
        UninstallButton.Content = "Uninstall AstroHybrid";
        ShowGameOutput();
    }

    private async Task LoadSizeAsync()
    {
        var size = await _backend.InstallSizeAsync();
        SizeValue.Text = size.Length > 0 ? size : "Unknown";
    }

    private void ShowGameOutput() => GameOutputBox.Show(_backend.GameOutputText);

    private void ClearGameOutput(object? sender, RoutedEventArgs e)
    {
        _backend.ClearGameOutput();
        ShowGameOutput();
    }

    public async Task RunSetupAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        await new SetupWindow(_backend, _settings).ShowDialog(owner);
        RefreshPage();
    }

    private async void RunSetup(object? sender, RoutedEventArgs e) => await RunSetupAsync();

    private void OpenInstallFolder(object? sender, RoutedEventArgs e) => Open(_backend.HybridDirectory);

    private void OpenLogFolder(object? sender, RoutedEventArgs e) => Open(_backend.LogDirectory);

    private void Open(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { path }, UseShellExecute = false });
        }
        catch (Exception exception)
        {
            _backend.SetStatus($"Could not open the folder: {exception.Message}");
        }
    }

    private void ExportSupportLogs(object? sender, RoutedEventArgs e)
    {
        try
        {
            _backend.SetStatus($"Exported support logs to {Path.GetFileName(_backend.ExportSupportLogs())}");
        }
        catch (Exception exception)
        {
            _backend.SetStatus($"Failed to export logs: {exception.Message}");
        }
    }

    private void Uninstall(object? sender, RoutedEventArgs e)
    {
        if (!_confirmUninstall)
        {
            _confirmUninstall = true;
            UninstallButton.Content = "Click again to uninstall";
            return;
        }

        if (_backend.RemoveRuntime())
        {
            _backend.SetStatus("Uninstall complete. Run setup to reinstall.");
        }

        RefreshPage();
    }
}
