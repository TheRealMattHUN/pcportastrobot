using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class GraphicsView : UserControl, IPageRefresh
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private bool _loading = true;

    public GraphicsView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        Loaded += (_, _) => RefreshPage();
    }

    public void RefreshPage()
    {
        _loading = true;

        var displaySizes = DisplaySizes.ForSavedSize(_settings.Width, _settings.Height);
        ResolutionBox.ItemsSource = displaySizes.Choices;
        ResolutionBox.SelectedIndex = displaySizes.SelectedIndex;
        FullscreenBox.IsChecked = _settings.Fullscreen;

        var devices = VulkanDevices.Enumerate();
        var gpuLabels = new List<string> { "Automatic - best graphics card" };
        foreach (var device in devices)
        {
            gpuLabels.Add(device.Name);
        }

        GpuBox.ItemsSource = gpuLabels;
        GpuBox.IsEnabled = devices.Count > 1;
        GpuBox.SelectedIndex = _settings.GpuIndex >= 0 && _settings.GpuIndex < devices.Count
            ? _settings.GpuIndex + 1
            : 0;
        GpuNote.Text = devices.Count > 1
            ? "The selected adapter is passed to the renderer; Automatic lets the driver choose."
            : "Only one Vulkan device was found, so there is nothing to choose.";

        HardwareText.Text = _backend.HardwareSummary();

        _loading = false;
    }

    private void OnCommitted(object? sender, SelectionChangedEventArgs e) => Commit();

    private void OnCheckCommitted(object? sender, RoutedEventArgs e) => Commit();

    private void Commit()
    {
        if (_loading)
        {
            return;
        }

        if (ResolutionBox.SelectedItem is DisplaySize resolution)
        {
            _settings.Width = resolution.Width;
            _settings.Height = resolution.Height;
        }
        _settings.Fullscreen = FullscreenBox.IsChecked == true;
        _settings.GpuIndex = GpuBox.SelectedIndex > 0 ? GpuBox.SelectedIndex - 1 : -1;

        _backend.SaveSettings(_settings);
        _backend.SetStatus("Settings saved");
    }

    /// <summary>Largest 16:9 preset that fits the pixel work area, used by Best Settings.</summary>
    public static (int Width, int Height) PickResolution(PixelSize available)
    {
        var best = DisplaySizes.BestFit(available.Width, available.Height);
        return (best.Width, best.Height);
    }
}
