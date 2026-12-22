using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class HomeView : UserControl, IPageRefresh
{
    private readonly Backend _backend;
    private readonly AppSettings _settings;

    public HomeView(Backend backend, AppSettings settings, Action openContribute, Action openSupport)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        ContributeButton.Click += (_, _) => openContribute();
        SupportButton.Click += (_, _) => openSupport();
        Loaded += (_, _) => RefreshPage();
    }

    public void RefreshPage()
    {
        var (text, brush) = !_backend.HybridReady ? ("Not Installed", "StatusMissingBrush")
            : Directory.Exists(_settings.GamePath) ? ("Installed and Ready", "StatusReadyBrush")
            : ("Game dump not found", "StatusWarningBrush");
        StatusText.Text = text;
        StatusText.Foreground = this.FindResource(brush) as IBrush;
    }
}
