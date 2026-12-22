using System.Collections.ObjectModel;
using System.Windows.Input;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.ViewModels
{
    public class ControllerSettingsViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public ControllerSettingsViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _mainViewModel.PropertyChanged += (sender, e) => OnPropertyChanged(string.Empty);
        }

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
    }
}
