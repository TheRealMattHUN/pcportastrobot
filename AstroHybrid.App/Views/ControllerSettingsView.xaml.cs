using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AstroHybrid.App.Services;
using AstroHybrid.App.ViewModels;
using AstroHybrid.Input;

namespace AstroHybrid.App.Views
{
    public partial class ControllerSettingsView : UserControl
    {
        private const int WmNonClientLeftButtonDown = 0xA1;

        private readonly KeyBindingEditor? _keyboard;
        private Window? _window;

        // The key a box took. The rest of its press must not reach the box, which Enter and Space would click.
        private string? _takenKey;

        public ControllerSettingsView()
        {
            // Built before the controls, so every binding sees this page's view model at once.
            if (MainWindowViewModel.Current is MainWindowViewModel main)
            {
                var viewModel = new ControllerSettingsViewModel(main);
                DataContext = viewModel;
                _keyboard = viewModel.Keyboard;
                InputLanguageManager.Current.InputLanguageChanged += (_, _) => _keyboard.Refresh();
            }
            InitializeComponent();
            Loaded += (_, _) => Attach();
            Unloaded += (_, _) => Detach();
        }

        private void Attach()
        {
            if (_window != null || Window.GetWindow(this) is not { } window) return;
            _window = window;
            window.PreviewMouseDown += OnWindowMouseDown;
            window.PreviewMouseWheel += OnWindowMouseWheel;
            window.Deactivated += OnWindowDeactivated;
            ComponentDispatcher.ThreadFilterMessage += OnMessage;
        }

        private void Detach()
        {
            CancelListening();
            if (_window == null) return;
            _window.PreviewMouseDown -= OnWindowMouseDown;
            _window.PreviewMouseWheel -= OnWindowMouseWheel;
            _window.Deactivated -= OnWindowDeactivated;
            ComponentDispatcher.ThreadFilterMessage -= OnMessage;
            _window = null;
        }

        private void KeyBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: KeySlot slot } box || _keyboard == null) return;
            _keyboard.Listen(slot);
            KeyPrompt.PlacementTarget = box;
            KeyPrompt.IsOpen = true;
        }

        // Takes a key before WPF does, so Tab, Escape, Space and F10 can be bound.
        private void OnMessage(ref MSG message, ref bool handled)
        {
            var listening = _keyboard?.Listening != null;
            switch (message.message)
            {
                case WindowsKeyboard.WmKeyDown or WindowsKeyboard.WmSysKeyDown:
                    var press = (long)message.lParam;
                    var key = WindowsKeyboard.KeyName((int)message.wParam, press);
                    var isRepeat = WindowsKeyboard.IsRepeat(press);
                    handled |= listening || isRepeat && key != null && key == _takenKey;
                    if (!listening || isRepeat || WindowsKeyboard.IsAltGrControl(message)) return;
                    _takenKey = key;
                    Press(key);
                    break;
                case WindowsKeyboard.WmKeyUp or WindowsKeyboard.WmSysKeyUp:
                    handled |= listening || _takenKey != null && WindowsKeyboard.KeyName((int)message.wParam, (long)message.lParam) == _takenKey;
                    _takenKey = null;
                    break;
                case WmNonClientLeftButtonDown:
                    CancelListening();
                    break;
            }
        }

        private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_keyboard?.Listening == null || KeyPromptPanel.IsMouseOver) return;
            if (KeyPrompt.PlacementTarget is not { IsMouseOver: true })
            {
                CancelListening();
                return;
            }
            e.Handled = true;
            // The second click of a double-click on the box is not a choice of the left button.
            if (e.ChangedButton == MouseButton.Left && e.ClickCount > 1) return;
            Press("Mouse:" + e.ChangedButton switch
            {
                MouseButton.XButton1 => "X1",
                MouseButton.XButton2 => "X2",
                var button => button.ToString(),
            });
        }

        // The prompt would not move with the page.
        private void OnWindowMouseWheel(object sender, MouseWheelEventArgs e) => e.Handled |= _keyboard?.Listening != null;

        private void OnWindowDeactivated(object? sender, EventArgs e)
        {
            CancelListening();
            // Its release goes to another window.
            _takenKey = null;
        }

        private void Press(string? input)
        {
            _keyboard?.Press(input);
            KeyPrompt.IsOpen = _keyboard?.Listening != null;
        }

        private void CancelListening()
        {
            _keyboard?.Cancel();
            KeyPrompt.IsOpen = false;
        }

        private void ClearKey_Click(object sender, RoutedEventArgs e)
        {
            _keyboard?.Clear();
            KeyPrompt.IsOpen = false;
        }

        private void CancelKey_Click(object sender, RoutedEventArgs e) => CancelListening();

        private void RestoreDefaults_Click(object sender, RoutedEventArgs e) => _keyboard?.RestoreDefaults();
    }
}
