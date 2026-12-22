using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.App.Avalonia.Views;

namespace AstroHybrid.App.Avalonia;

public partial class MainWindow : Window
{
    // The upstream project's links.
    private const string SupportUrl = "https://ko-fi.com/justhappyguy";
    private const string ContributeUrl = "https://github.com/imnotsharingmyname/pcportastrobot";

    private const double TitleBarHeight = 56;

    private static readonly Animation PageFade = new()
    {
        Duration = TimeSpan.FromSeconds(0.22),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0d) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1d) } },
        },
    };

    private static readonly Animation PageSlide = new()
    {
        Duration = TimeSpan.FromSeconds(0.24),
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.YProperty, 12d) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.YProperty, 0d) } },
        },
    };

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly Dictionary<string, (RadioButton Nav, Lazy<UserControl> Page)> _pages;
    private PointerPressedEventArgs? _titleBarPress;
    private bool _firstRunChecked;

    public MainWindow()
    {
        InitializeComponent();

        _backend = new Backend();
        _settings = _backend.LoadSettings();
        if (string.IsNullOrWhiteSpace(_settings.GamePath) && Directory.Exists(_backend.DefaultGamePath))
        {
            _settings.GamePath = _backend.DefaultGamePath;
        }

        _backend.SetGamePath(_settings.GamePath);

        _pages = new()
        {
            ["Home"] = (NavHome, new(() => new HomeView(_backend, _settings, () => OpenLink(ContributeUrl), () => OpenLink(SupportUrl)))),
            ["Graphics"] = (NavGraphics, new(() => new GraphicsView(_backend, _settings, RestoreGraphicsDefaults))),
            ["Controller"] = (NavController, new(() => new ControllerView(_backend, _settings))),
            ["Installation"] = (NavInstallation, new(() => new InstallationView(_backend, _settings))),
        };

        var version = typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        Title = $"AstroHybrid v{version}";
        VersionText.Text = $"AstroHybrid v{version}";
        ToolTip.SetTip(VersionText, $"Build {Backend.BuildSha}");

        _backend.StatusChanged += OnBackendStateChanged;
        _backend.GameRunningChanged += OnGameRunningChanged;
        Closing += OnClosing;

        this.FitToWorkArea();
        Select("Home");
        SetInitialStatus();
        _ = RefreshHeroImageAsync();
    }

    private void Select(string key)
    {
        var (nav, lazyPage) = _pages[key];
        var page = lazyPage.Value;
        nav.IsChecked = true;

        if (!ReferenceEquals(PageHost.Content, page))
        {
            PageHost.Content = page;
            _ = PageFade.RunAsync(PageHost);
            _ = PageSlide.RunAsync(PageHost);
        }

        (page as IPageRefresh)?.RefreshPage();
        PageVeil.Opacity = key == "Home" ? 0 : 0.86;
        BestSettingsButton.IsVisible = key == "Graphics";
        RefreshChrome();
    }

    private void SetInitialStatus() => _backend.SetStatus(
        !_backend.HybridReady ? "Setup required"
        : Directory.Exists(_settings.GamePath) ? "Ready"
        : "Game dump not found");

    private void OnBackendStateChanged() => Dispatcher.UIThread.Post(RefreshChrome);

    private void OnGameRunningChanged(bool running) => Dispatcher.UIThread.Post(() =>
    {
        RefreshChrome();
        _ = RefreshHeroImageAsync();
    });

    private void RefreshChrome()
    {
        StatusText.Text = _backend.StatusMessage;
        StatusProgress.IsVisible = _backend.IsBusy;

        var installed = _backend.HybridReady;
        BuildText.Text = installed ? "NATIVE LINUX BUILD" : "SETUP REQUIRED";
        BuildText.Foreground = Brush(installed ? "TextSecondaryBrush" : "WarningBrush");
        BuildDot.Fill = Brush(installed ? "SuccessBrush" : "WarningBrush");

        InstallButton.IsVisible = !installed;
        StopButton.IsVisible = _backend.GameRunning;
        PlayButton.IsEnabled = installed && Directory.Exists(_settings.GamePath) && !_backend.GameRunning && !_backend.IsBusy;
    }

    private IBrush? Brush(string key) => this.FindResource(key) as IBrush;

    /// <summary>Key art from the player's own dump, freed while the game runs.</summary>
    private async Task RefreshHeroImageAsync()
    {
        if (_backend.GameRunning)
        {
            var old = HeroImage.Source as Bitmap;
            HeroImage.Source = null;
            old?.Dispose();
            return;
        }

        if (HeroImage.Source is not null)
        {
            return;
        }

        var image = await Task.Run(() =>
        {
            foreach (var file in _backend.KeyArtFiles())
            {
                try
                {
                    // Decode at window size: a 4K image then costs about 6 MB instead of 33 MB.
                    using var stream = File.OpenRead(file);
                    return Bitmap.DecodeToWidth(stream, 1600);
                }
                catch
                {
                    // An unreadable picture only means the next one is tried.
                }
            }

            return null;
        });

        if (_backend.GameRunning || HeroImage.Source is not null)
        {
            image?.Dispose();
        }
        else
        {
            HeroImage.Source = image;
        }
    }

    private void ShowHome(object? sender, RoutedEventArgs e) => Select("Home");
    private void ShowGraphics(object? sender, RoutedEventArgs e) => Select("Graphics");
    private void ShowController(object? sender, RoutedEventArgs e) => Select("Controller");
    private void ShowInstallation(object? sender, RoutedEventArgs e) => Select("Installation");

    private void OpenSupport(object? sender, RoutedEventArgs e) => OpenLink(SupportUrl);

    private async void OpenLink(string url)
    {
        if (!await Launcher.LaunchUriAsync(new Uri(url)))
        {
            _backend.SetStatus($"Could not open {url}");
        }
    }

    private async void PlayGame(object? sender, RoutedEventArgs e)
    {
        if (_backend.IsBusy) return;
        _backend.SetStatus("Checking shaders...", true);
        if (await _backend.ShadersNeedPreparingAsync(_settings))
        {
            _backend.SetStatus("Preparing shaders...", true);
            var preparation = new ShaderPrepWindow(_backend, _settings);
            if (!await preparation.ShowDialog<bool>(this))
            {
                if (preparation.StopError is { } error) _backend.SetStatus($"Could not stop the shader preparation: {error}");
                else SetInitialStatus();
                return;
            }
        }
        _backend.SetStatus("Preparing the button prompts...", true);
        var keyboardLayout = X11Keyboard.ReadLayout();
        await Task.Run(() => _backend.WriteButtonPrompts(_settings, keyboardLayout));
        _backend.StartGame(_settings);
    }

    private void StopGame(object? sender, RoutedEventArgs e) => _backend.StopGame();

    private async void Install(object? sender, RoutedEventArgs e)
    {
        Select("Installation");
        await ((InstallationView)_pages["Installation"].Page.Value).RunSetupAsync();
        _ = RefreshHeroImageAsync();
    }

    private void ApplyBestSettings(object? sender, RoutedEventArgs e) => ApplyBestSettings("Applied best settings for this PC");

    private void RestoreGraphicsDefaults()
    {
        _settings.GpuIndex = -1;
        ApplyBestSettings("Graphics settings restored to the defaults for this PC");
    }

    private void ApplyBestSettings(string status)
    {
        if (this.MainScreen() is not { } screen)
        {
            _backend.SetStatus("No display detected");
            return;
        }

        var workArea = screen.WorkingArea.Size;
        var best = DisplaySizes.BestFit(workArea.Width, workArea.Height);
        _settings.Width = best.Width;
        _settings.Height = best.Height;
        _settings.Fullscreen = best.Width >= workArea.Width && best.Height >= workArea.Height;
        _backend.SaveSettings(_settings);

        ((GraphicsView)_pages["Graphics"].Page.Value).RefreshPage();
        _backend.SetStatus(status);
    }

    // Buttons handle their own presses, so only the empty parts of the title bar reach this.
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.GetPosition(this).Y > TitleBarHeight)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            _titleBarPress = null;
            ToggleMaximized(null, e);
        }
        else
        {
            _titleBarPress = e;
        }
    }

    // The window manager takes over the pointer once a move starts, so a move on the first press would hide a double click.
    private void OnTitleBarMoved(object? sender, PointerEventArgs e)
    {
        if (_titleBarPress is not { } press)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _titleBarPress = null;
            return;
        }

        var distance = e.GetPosition(this) - press.GetPosition(this);
        if (Math.Abs(distance.X) > 3 || Math.Abs(distance.Y) > 3)
        {
            _titleBarPress = null;
            BeginMoveDrag(press);
        }
    }

    private void OnResizeBorderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Border { Tag: string edge } && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginResizeDrag(Enum.Parse<WindowEdge>(edge), e);
        }
    }

    private void MinimizeWindow(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void ToggleMaximized(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object? sender, RoutedEventArgs e) => Close();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            ResizeBorder.IsVisible = WindowState == WindowState.Normal;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_firstRunChecked)
        {
            return;
        }

        _firstRunChecked = true;
        if (!_backend.HybridReady)
        {
            _ = RunFirstRunSetupAsync();
        }
    }

    /// <summary>
    /// Without a runtime, setup is shown before the launcher, as in App.xaml.cs.
    /// Cancelling with a dump present opens the launcher; without one the app exits.
    /// </summary>
    private async Task RunFirstRunSetupAsync()
    {
        Hide();
        var setup = new SetupWindow(_backend, _settings);
        var closed = new TaskCompletionSource();
        setup.Closed += (_, _) => closed.TrySetResult();
        setup.Show();
        await closed.Task;

        if (_backend.HybridReady || Directory.Exists(_settings.GamePath))
        {
            Show();
            Select("Home");
            SetInitialStatus();
            _ = RefreshHeroImageAsync();
        }
        else
        {
            Close();
        }
    }

    // Closing the launcher leaves a running game alone, so a session in progress is not lost.
    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        _backend.StatusChanged -= OnBackendStateChanged;
        _backend.GameRunningChanged -= OnGameRunningChanged;
    }
}
