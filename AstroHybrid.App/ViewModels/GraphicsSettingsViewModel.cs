using System;
using System.Collections.Generic;
using System.Linq;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;

namespace AstroHybrid.App.ViewModels
{
    public class GraphicsSettingsViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public GraphicsSettingsViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _mainViewModel.PropertyChanged += (sender, e) => OnPropertyChanged(string.Empty);
            RestoreDefaultsCommand = new RelayCommand(() => { _mainViewModel.RestoreGraphicsDefaults(); OnPropertyChanged(string.Empty); });
        }

        public System.Windows.Input.ICommand RestoreDefaultsCommand { get; }

        public string[] ResolutionLabels => AppSettings.ResolutionPresets.Select(preset =>
            preset.Label +
            (HardwareDetector.ResolutionExceedsDisplay(_mainViewModel.HardwareInfo, preset) ? ", exceeds display" : "")).ToArray();

        public int ResolutionIndex
        {
            get => Array.IndexOf(AppSettings.ResolutionPresets, _mainViewModel.Settings.Resolution);
            set
            {
                if (value < 0 || value >= AppSettings.ResolutionPresets.Length) return;
                int size = AppSettings.ResolutionPresets[value].Id;
                if (_mainViewModel.Settings.Size != size)
                {
                    _mainViewModel.Settings.Size = size;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        public bool Fullscreen
        {
            get => _mainViewModel.Settings.Fullscreen;
            set
            {
                if (_mainViewModel.Settings.Fullscreen != value)
                {
                    _mainViewModel.Settings.Fullscreen = value;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        // Graphics card (issue #24). A laptop with hybrid graphics reports two adapters, and the one
        // that drives the built-in screen is usually the integrated GPU.
        public bool HasGpuChoice => (_mainViewModel.HardwareInfo?.Gpus.Count ?? 0) > 1;

        public string[] GpuLabels
        {
            get
            {
                var labels = new List<string> { "Automatic - best graphics card" };
                foreach (var gpu in _mainViewModel.HardwareInfo?.Gpus ?? new List<GpuAdapter>())
                    labels.Add(gpu.Label);
                return labels.ToArray();
            }
        }

        public int GpuIndex
        {
            get => (_mainViewModel.HardwareInfo?.SelectedGpuIndex ?? -1) + 1;
            set
            {
                var hardware = _mainViewModel.HardwareInfo;
                var selected = value - 1;
                if (hardware == null || selected < -1 || selected >= hardware.Gpus.Count || hardware.SelectedGpuIndex == selected)
                    return;

                hardware.SelectGpu(selected);
                _mainViewModel.Settings.Gpu = selected;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GpuNote));
                _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.HardwareInfo));
                _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
            }
        }

        public string GpuNote
        {
            get
            {
                var hardware = _mainViewModel.HardwareInfo;
                if (hardware == null || hardware.Gpus.Count == 0)
                    return "No graphics card detected.";

                var detected = "Detected: " + string.Join(", ", hardware.Gpus.Select(g => $"{g.Name} ({g.KindLabel})")) + ".";
                return hardware.SelectedGpuIndex < 0
                    ? detected + " Automatic prefers a discrete card over integrated graphics."
                    : detected + " The game runs on the card you picked.";
            }
        }

        // The console language numbers the game asks for (AnyPS5's ANYPS5_LANGUAGE), after "Auto".
        public string[] LanguageLabels { get; } =
        {
            "Auto (Windows language)", "Japanese", "English (United States)", "French", "Spanish", "German", "Italian", "Dutch",
            "Portuguese (Portugal)", "Russian", "Korean", "Chinese (Traditional)", "Chinese (Simplified)", "Finnish", "Swedish",
            "Danish", "Norwegian", "Polish", "Portuguese (Brazil)", "English (United Kingdom)", "Turkish", "Spanish (Latin America)",
            "Arabic", "French (Canada)", "Czech", "Hungarian", "Greek", "Romanian", "Thai", "Vietnamese", "Indonesian", "Ukrainian",
        };

        public int LanguageIndex
        {
            get => _mainViewModel.Settings.Language < 0 || _mainViewModel.Settings.Language > 30 ? 0 : _mainViewModel.Settings.Language + 1;
            set
            {
                int language = value <= 0 ? -1 : value - 1;
                if (_mainViewModel.Settings.Language != language)
                {
                    _mainViewModel.Settings.Language = language;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }
    }
}
