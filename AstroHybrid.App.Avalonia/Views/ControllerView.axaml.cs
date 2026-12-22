using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.Input;

namespace AstroHybrid.App.Avalonia.Views;

public partial class ControllerView : UserControl, IPageRefresh
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly KeyBindingEditor _keyboard;
    private bool _loading = true;
    private Window? _window;

    // The key that is down, to tell its repeats from a new press.
    private PhysicalKey? _heldKey;

    // The key a box took. The rest of its press must not reach the box, which Enter and Space would click.
    private PhysicalKey? _takenKey;

    public ControllerView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;
        _keyboard = new KeyBindingEditor(() => _settings, X11Keyboard.ReadLayout, SaveKeyboard);
        KeyboardCard.DataContext = _keyboard;

        Loaded += (_, _) =>
        {
            RefreshPage();
            _window = TopLevel.GetTopLevel(this) as Window;
            if (_window is null) return;
            _window.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
            _window.AddHandler(KeyUpEvent, OnWindowKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
            _window.AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
            _window.AddHandler(PointerWheelChangedEvent, OnWindowWheel, RoutingStrategies.Tunnel);
            _window.Activated += OnWindowActivated;
            _window.Deactivated += OnWindowDeactivated;
        };
        Unloaded += (_, _) =>
        {
            CancelListening();
            if (_window is null) return;
            _window.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
            _window.RemoveHandler(KeyUpEvent, OnWindowKeyUp);
            _window.RemoveHandler(PointerPressedEvent, OnWindowPointerPressed);
            _window.RemoveHandler(PointerWheelChangedEvent, OnWindowWheel);
            _window.Activated -= OnWindowActivated;
            _window.Deactivated -= OnWindowDeactivated;
            _window = null;
        };
    }

    public void RefreshPage()
    {
        _loading = true;
        DsSpeakerBox.IsChecked = _settings.DsWirelessSpeaker;
        DsHapticsBox.IsChecked = _settings.DsWirelessHaptics;
        _loading = false;

        _keyboard.Refresh();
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
    }

    private void RefreshControllers(object? sender, RoutedEventArgs? e)
    {
        var pads = _backend.DetectGamePads();
        PadList.ItemsSource = pads.Count > 0 ? pads : [new GamePadInfo("Play with keyboard and mouse, or connect a DualSense", "")];
    }

    // For a start from a terminal.
    private void SaveKeyboard()
    {
        _backend.WriteKeyBindings(_settings);
        _backend.RemoveOutdatedButtonPrompts(_settings, X11Keyboard.ReadLayout());
        try
        {
            _backend.SaveSettings(_settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _backend.SetStatus($"Settings not saved: {exception.Message}");
        }
    }

    private void OnKeyBoxClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: KeySlot slot } box) return;
        _keyboard.Listen(slot);
        KeyPrompt.PlacementTarget = box;
        KeyPrompt.IsOpen = true;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var isRepeat = e.PhysicalKey == _heldKey;
        _heldKey = e.PhysicalKey;
        if (_keyboard.Listening is null)
        {
            e.Handled |= isRepeat && e.PhysicalKey == _takenKey;
            return;
        }
        e.Handled = true;
        if (isRepeat) return;
        _takenKey = e.PhysicalKey;
        Press(PhysicalKeys.NamesByCode.GetValueOrDefault(e.PhysicalKey.ToString()));
    }

    private void OnWindowKeyUp(object? sender, KeyEventArgs e)
    {
        e.Handled |= e.PhysicalKey == _takenKey;
        _takenKey = null;
        _heldKey = null;
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_keyboard.Listening is null || KeyPromptPanel.IsPointerOver) return;
        if (KeyPrompt.PlacementTarget is not { IsPointerOver: true })
        {
            CancelListening();
            return;
        }
        e.Handled = true;
        var button = e.GetCurrentPoint(null).Properties.PointerUpdateKind;
        // The second click of a double-click on the box is not a choice of the left button.
        if (button == PointerUpdateKind.LeftButtonPressed && e.ClickCount > 1) return;
        Press(button switch
        {
            PointerUpdateKind.LeftButtonPressed => "Mouse:Left",
            PointerUpdateKind.RightButtonPressed => "Mouse:Right",
            PointerUpdateKind.MiddleButtonPressed => "Mouse:Middle",
            PointerUpdateKind.XButton1Pressed => "Mouse:X1",
            PointerUpdateKind.XButton2Pressed => "Mouse:X2",
            _ => null,
        });
    }

    // The prompt would not move with the page.
    private void OnWindowWheel(object? sender, PointerWheelEventArgs e) => e.Handled |= _keyboard.Listening is not null;

    // The keyboard layout may have changed in the meantime.
    private void OnWindowActivated(object? sender, EventArgs e) => _keyboard.Refresh();

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        CancelListening();
        // Its release goes to another window.
        _heldKey = null;
        _takenKey = null;
    }

    private void Press(string? input)
    {
        _keyboard.Press(input);
        KeyPrompt.IsOpen = _keyboard.Listening is not null;
    }

    private void CancelListening()
    {
        _keyboard.Cancel();
        KeyPrompt.IsOpen = false;
    }

    private void OnClearKey(object? sender, RoutedEventArgs e)
    {
        _keyboard.Clear();
        KeyPrompt.IsOpen = false;
    }

    private void OnCancelKey(object? sender, RoutedEventArgs e) => CancelListening();

    private void OnRestoreDefaults(object? sender, RoutedEventArgs e) => _keyboard.RestoreDefaults();
}
