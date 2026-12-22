using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class GraphicsView : UserControl, IPageRefresh
{
    // The console language numbers the game asks for (AnyPS5's ANYPS5_LANGUAGE), after "Auto".
    private static readonly string[] LanguageLabels =
    [
        "Auto (Linux language)", "Japanese", "English (United States)", "French", "Spanish", "German", "Italian", "Dutch",
        "Portuguese (Portugal)", "Russian", "Korean", "Chinese (Traditional)", "Chinese (Simplified)", "Finnish", "Swedish",
        "Danish", "Norwegian", "Polish", "Portuguese (Brazil)", "English (United Kingdom)", "Turkish", "Spanish (Latin America)",
        "Arabic", "French (Canada)", "Czech", "Hungarian", "Greek", "Romanian", "Thai", "Vietnamese", "Indonesian", "Ukrainian",
    ];

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly Lazy<IReadOnlyList<VulkanDevices.Device>> _devices = new(VulkanDevices.Enumerate);
    private DisplaySize[] _sizes = [];
    private bool _loading = true;

    public GraphicsView(Backend backend, AppSettings settings, Action restoreDefaults)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        LanguageBox.ItemsSource = LanguageLabels;
        RestoreButton.Click += (_, _) => restoreDefaults();
        Loaded += (_, _) => RefreshPage();
    }

    public void RefreshPage()
    {
        _loading = true;

        var (sizes, selectedSize) = DisplaySizes.ForSavedSize(_settings.Width, _settings.Height);
        var display = TopLevel.GetTopLevel(this)?.MainScreen()?.Bounds;
        _sizes = sizes;
        ResolutionBox.ItemsSource = sizes.Select(size =>
            display is { } bounds && (size.Width > bounds.Width || size.Height > bounds.Height)
                ? $"{size}, exceeds display"
                : size.ToString()).ToArray();
        ResolutionBox.SelectedIndex = selectedSize;
        FullscreenBox.IsChecked = _settings.Fullscreen;

        var devices = _devices.Value;
        var selectedDevice = _settings.GpuIndex >= 0 && _settings.GpuIndex < devices.Count ? _settings.GpuIndex : -1;
        GpuBox.ItemsSource = devices.Select(device => device.Label).Prepend("Automatic - best graphics card").ToArray();
        GpuBox.IsEnabled = devices.Count > 1;
        GpuBox.SelectedIndex = selectedDevice + 1;
        ShowGpuNote(selectedDevice);

        LanguageBox.SelectedIndex = Math.Clamp(_settings.Language + 1, 0, LanguageLabels.Length - 1);

        DirectAudioBox.IsChecked = _settings.DirectAudio;
        AudioSinkBox.Text = _settings.AudioSink;
        AudioSinkBox.IsEnabled = _settings.DirectAudio;

        _loading = false;
    }

    private void ShowGpuNote(int selectedDevice) =>
        GpuNote.Text = _devices.Value.Count == 0
            ? "No graphics card detected."
            : $"Detected: {string.Join(", ", _devices.Value.Select(device => device.Label))}. " + (selectedDevice < 0
                ? "Automatic lets the driver choose."
                : "The game runs on the card you picked.");

    private void OnCommitted(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (ResolutionBox.SelectedIndex >= 0)
        {
            var size = _sizes[ResolutionBox.SelectedIndex];
            _settings.Width = size.Width;
            _settings.Height = size.Height;
        }

        _settings.Fullscreen = FullscreenBox.IsChecked == true;
        // Without a choice the saved card stays, so a driver that is missing for one start does not reset it.
        if (GpuBox.IsEnabled)
        {
            _settings.GpuIndex = Math.Max(0, GpuBox.SelectedIndex) - 1;
        }

        _settings.Language = Math.Max(0, LanguageBox.SelectedIndex) - 1;
        _settings.DirectAudio = DirectAudioBox.IsChecked == true;
        AudioSinkBox.IsEnabled = _settings.DirectAudio;
        ShowGpuNote(GpuBox.SelectedIndex - 1);
        _backend.SaveSettings(_settings);
    }

    private void OnAudioSinkLostFocus(object? sender, RoutedEventArgs e)
    {
        _settings.AudioSink = AudioSinkBox.Text ?? "";
        _backend.SaveSettings(_settings);
    }
}
