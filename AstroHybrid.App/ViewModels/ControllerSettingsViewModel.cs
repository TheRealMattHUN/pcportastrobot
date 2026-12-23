using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using AstroHybrid.Input;
using AstroHybrid.Input.Prompts;

namespace AstroHybrid.App.ViewModels
{
    public class ControllerSettingsViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public ControllerSettingsViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            Keyboard = new KeyBindingEditor(() => _mainViewModel.Settings, WindowsKeyboard.ReadLayout, SaveKeyboard);
            _mainViewModel.PropertyChanged += (sender, e) =>
            {
                OnPropertyChanged(string.Empty);
                if (e.PropertyName == nameof(MainWindowViewModel.Settings)) Keyboard.Refresh();
            };
        }

        public KeyBindingEditor Keyboard { get; }

        // DualSense speaker on or off (#143).
        public bool DualSenseSpeaker
        {
            get => _mainViewModel.Settings.DualSenseSpeaker;
            set
            {
                if (_mainViewModel.Settings.DualSenseSpeaker != value)
                {
                    _mainViewModel.Settings.DualSenseSpeaker = value;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        public ObservableCollection<ControllerInfo> ConnectedControllers => _mainViewModel.Controllers;

        public ICommand RefreshControllersCommand => _mainViewModel.RefreshControllersCommand;

        // For a start with Run-AstroHybrid.bat.
        private void SaveKeyboard()
        {
            _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
            var runHybrid = Path.Combine(_mainViewModel.RootDirectory, "Build", "RunHybrid");
            KeyBindings.TryWriteFile(_mainViewModel.Settings, runHybrid, out _);
            ButtonPrompts.RemoveOutdated(ButtonPrompts.Labels(_mainViewModel.Settings, WindowsKeyboard.ReadLayout()), () => PromptFiles.Find(runHybrid), runHybrid);
        }
    }
}
