using Avalonia.Controls;
using Avalonia.Interactivity;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class ControllerView : UserControl, IPageRefresh
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private bool _loading = true;

    public ControllerView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        Loaded += (_, _) => RefreshPage();
    }

    public void RefreshPage()
    {
        _loading = true;
        DsSpeakerBox.IsChecked = _settings.DsWirelessSpeaker;
        DsHapticsBox.IsChecked = _settings.DsWirelessHaptics;
        _loading = false;

        RefreshControllers(null, null);
    }

    private void OnCheckCommitted(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.DsWirelessSpeaker = DsSpeakerBox.IsChecked == true;
        _settings.DsWirelessHaptics = DsHapticsBox.IsChecked == true;
        _backend.SaveSettings(_settings);
        _backend.SetStatus("Settings saved");
    }

    private void RefreshControllers(object? sender, RoutedEventArgs? e)
    {
        var pads = _backend.DetectGamePads();
        PadList.ItemsSource = pads;
        EmptyText.IsVisible = pads.Count == 0;
    }
}
