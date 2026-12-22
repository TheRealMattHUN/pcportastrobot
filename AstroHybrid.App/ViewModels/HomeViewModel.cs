namespace AstroHybrid.App.ViewModels
{
    public class HomeViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public HomeViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _mainViewModel.PropertyChanged += (sender, e) => OnPropertyChanged(string.Empty);
        }

        public string GameStatus => _mainViewModel.InstallationState?.IsInstalled == true
            ? "Installed and Ready"
            : "Not Installed";
    }
}
