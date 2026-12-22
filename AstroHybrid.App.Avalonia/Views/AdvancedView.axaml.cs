using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;

namespace AstroHybrid.App.Avalonia.Views;

public partial class AdvancedView : UserControl, IPageRefresh
{
    private static readonly string[] LanguageLabels =
    {
        "Auto (desktop language)", "Japanese", "English (United States)", "French", "Spanish", "German",
        "Italian", "Dutch", "Portuguese (Portugal)", "Russian", "Korean", "Chinese (Traditional)",
        "Chinese (Simplified)", "Finnish", "Swedish", "Danish", "Norwegian", "Polish",
        "Portuguese (Brazil)", "English (United Kingdom)", "Turkish", "Spanish (Latin America)",
        "Arabic", "French (Canada)", "Czech", "Hungarian", "Greek", "Romanian", "Thai", "Vietnamese",
        "Indonesian", "Ukrainian",
    };

    // WPF keeps the last 500 lines; a ring keeps the log bounded while the game runs.
    private const int MaxLogLines = 500;

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly LinkedList<string> _logLines = new();
    private bool _loading = true;
    private bool _logDirty;

    public AdvancedView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        LanguageBox.ItemsSource = LanguageLabels;

        _backend.GameOutput += OnGameOutput;
        Loaded += (_, _) => RefreshPage();
        Unloaded += (_, _) => _backend.GameOutput -= OnGameOutput;
    }

    public void RefreshPage()
    {
        _loading = true;

        LanguageBox.SelectedIndex = Math.Clamp(_settings.Language + 1, 0, LanguageLabels.Length - 1);

        DirectAudioBox.IsChecked = _settings.DirectAudio;
        AudioSinkBox.Text = _settings.AudioSink;

        RuntimeText.Text =
            $"project:    {_backend.Root}\n" +
            $"python:     {_backend.Python}\n" +
            $"runtime:    {_backend.HybridDirectory}\n" +
            $"hybrid:     {(_backend.HybridReady ? "installed" : "missing")}";

        _loading = false;
        FlushLog();
    }

    private void OnCommitted(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.Language = Math.Max(0, LanguageBox.SelectedIndex) - 1;
        Save();
    }

    private void OnCheckCommitted(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.DirectAudio = DirectAudioBox.IsChecked == true;
        Save();
    }

    private void OnAudioSinkLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.AudioSink = AudioSinkBox.Text ?? "";
        Save();
    }

    private void Save()
    {
        _backend.SaveSettings(_settings);
        _backend.SetStatus("Settings saved");
    }

    private void OnGameOutput(string line)
    {
        lock (_logLines)
        {
            _logLines.AddLast(line);
            while (_logLines.Count > MaxLogLines)
            {
                _logLines.RemoveFirst();
            }

            if (_logDirty)
            {
                return;
            }

            _logDirty = true;
        }

        // Batch redraws instead of rebuilding the whole document per line.
        DispatcherTimer.RunOnce(FlushLog, TimeSpan.FromMilliseconds(100));
    }

    private void FlushLog()
    {
        lock (_logLines)
        {
            _logDirty = false;
            LogBox.Text = string.Join(Environment.NewLine, _logLines);
        }

        LogBox.CaretIndex = LogBox.Text?.Length ?? 0;
    }

    private void ClearLog(object? sender, RoutedEventArgs e)
    {
        lock (_logLines)
        {
            _logLines.Clear();
        }

        LogBox.Text = "";
    }
}
