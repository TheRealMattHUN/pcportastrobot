using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstroHybrid.Input;
using AstroHybrid.Input.Prompts;

namespace AstroHybrid.App.Avalonia.Services;

public sealed class AppSettings : IKeyboardMouseSettings
{
    public string GamePath { get; set; } = "";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public bool Fullscreen { get; set; }
    public int GpuIndex { get; set; } = -1;
    public int Language { get; set; } = -1;
    public bool DirectAudio { get; set; } = true;
    public string AudioSink { get; set; } = "";
    public bool DsWirelessSpeaker { get; set; }
    public bool DsWirelessHaptics { get; set; }
    public Dictionary<string, string?[]>? KeyBindings { get; set; }
    public double? MouseSensitivity { get; set; }
    public bool MouseInvertY { get; set; }
    public bool ShowKeysInPrompts { get; set; } = true;

    /// <summary>Settings files from the full launcher can hold a 21:9 size; the game renders 16:9.</summary>
    internal void NormalizeResolution()
    {
        if (Width * 9 > Height * 16)
        {
            Width = Height * 16 / 9;
        }
    }
}

public sealed class AppSettingsStore
{
    private static readonly string ConfigDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "astrohybrid");
    private static readonly string ConfigFile = System.IO.Path.Combine(ConfigDirectory, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigFile))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(ConfigFile)) ?? new AppSettings();
                settings.NormalizeResolution();
                return settings;
            }
        }
        catch
        {
            // A damaged settings file falls back to defaults; the user can save again.
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(ConfigFile, JsonSerializer.Serialize(settings,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    public string ConfigPath => ConfigFile;
}

public sealed class ProcessResult
{
    public int ExitCode { get; init; }
    public string Output { get; init; } = "";
    public bool Success => ExitCode == 0;
}

public sealed record GamePadInfo(string Name, string Type);

public sealed class Backend
{
    public string Root { get; }
    public string Script { get; }
    public string Python { get; }
    public string RunDirectory => Path.Combine(Root, "Build", "Run");
    public string HybridDirectory => Path.Combine(Root, "Build", "RunHybrid");
    public string DefaultGamePath => Path.Combine(Root, "Game", "PPSA21567-app");
    public string LogDirectory => Path.Combine(Root, "Logs");

    private Process? _game;
    private bool _stopping;
    private const int MaxGameOutputLines = 500;
    private readonly Queue<string> _gameOutput = new();
    private string _statusMessage = "Loading…";
    private bool _isBusy;
    private readonly AppSettingsStore _store = new();

    public event Action<bool>? GameRunningChanged;
    public event Action<string>? GameOutput;
    public event Action? StatusChanged;

    public string StatusMessage => _statusMessage;
    public bool IsBusy => _isBusy;

    public void SetStatus(string message, bool busy = false)
    {
        _statusMessage = message;
        _isBusy = busy;
        StatusChanged?.Invoke();
    }

    public Backend() : this(FindRoot()) { }

    internal Backend(string root)
    {
        Root = Path.GetFullPath(root);
        Script = Path.Combine(Root, "Tools", "linux", "astrohybrid.py");
        Python = "python3";
    }

    private string _gamePath = "";

    public AppSettings LoadSettings()
    {
        var settings = _store.Load();
        _gamePath = settings.GamePath;
        return settings;
    }

    public void SaveSettings(AppSettings settings)
    {
        _gamePath = settings.GamePath;
        _store.Save(settings);
    }

    public void SetGamePath(string path) => _gamePath = path;

    public bool HybridReady =>
        File.Exists(Path.Combine(HybridDirectory, "AstroBot")) &&
        File.Exists(Path.Combine(HybridDirectory, "libs", "kyty_gpu.so")) &&
        File.Exists(Path.Combine(HybridDirectory, "libs", "libAstroHybridHost.prx"));

    // Keep ownership until output has drained and exit cleanup has completed.
    public bool GameRunning => _game is not null;

    public async Task<ProcessResult> CheckAsync(string gamePath, Action<string>? onLine = null,
        CancellationToken cancellationToken = default) =>
        await RunAsync(["check", "--game", gamePath], null, onLine, cancellationToken);

    public async Task<ProcessResult> SetupAsync(string gamePath, bool hybrid,
        Action<string>? onLine = null, CancellationToken cancellationToken = default)
    {
        var arguments = new List<string> { "setup", "--game", gamePath };
        if (hybrid)
        {
            arguments.Add("--hybrid");
        }

        return await RunAsync(arguments, null, onLine, cancellationToken);
    }

    public async Task<ProcessResult> RunToolAsync(IEnumerable<string> arguments,
        Action<string>? onLine = null, CancellationToken cancellationToken = default) =>
        await RunAsync(arguments, null, onLine, cancellationToken);

    internal static IEnumerable<string> RunArguments(AppSettings settings)
    {
        yield return "run";
        yield return "--hybrid";
        if (settings.DirectAudio)
        {
            yield return "--direct-audio";
            if (!string.IsNullOrWhiteSpace(settings.AudioSink))
            {
                yield return "--audio-sink";
                yield return settings.AudioSink.Trim();
            }
        }

        foreach (var argument in EnvironmentArguments(settings)) yield return argument;
    }

    private static IEnumerable<string> EnvironmentArguments(AppSettings settings) =>
        GameEnvironment(settings).SelectMany(variable =>
            new[] { "--env", variable.Name, variable.Value.ToString(CultureInfo.InvariantCulture) });

    // Only what the user can choose; astrohybrid.py holds the fixed defaults.
    private static IEnumerable<(string Name, int Value)> GameEnvironment(AppSettings settings)
    {
        yield return ("KYTY_GPU_WIDTH", settings.Width);
        yield return ("KYTY_GPU_HEIGHT", settings.Height);
        yield return ("KYTY_GPU_FULLSCREEN", settings.Fullscreen ? 1 : 0);
        yield return ("ASTROHYBRID_DS_WIRELESS_SPEAKER", settings.DsWirelessSpeaker ? 1 : 0);
        yield return ("ASTROHYBRID_DS_WIRELESS_HAPTICS", settings.DsWirelessHaptics ? 1 : 0);
        if (settings.GpuIndex >= 0) yield return ("KYTY_GPU_INDEX", settings.GpuIndex);
        if (settings.Language >= 0) yield return ("ANYPS5_LANGUAGE", settings.Language);
    }

    // The exit code of "astrohybrid.py prepare --check" when the shaders need preparing.
    private const int NeedsPreparing = 3;

    public async Task<bool> ShadersNeedPreparingAsync(AppSettings settings)
    {
        try
        {
            var check = await RunAsync(["prepare", "--check", .. EnvironmentArguments(settings)], null, null, default);
            return check.ExitCode == NeedsPreparing;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    public async Task<bool> PrepareShadersAsync(AppSettings settings, IProgress<string> status, CancellationToken cancellationToken)
    {
        var pass = "";
        try
        {
            var result = await RunAsync(["prepare", .. EnvironmentArguments(settings)], null, line =>
            {
                Emit(line);
                if (Regex.Match(line, @"^== preparing shaders (\(\d+ of \d+\))$") is { Success: true } match) pass = match.Groups[1].Value;
                if (ShaderPrepStep(line) is { } step) status.Report($"{step} {pass}");
            }, cancellationToken);
            return result.Success;
        }
        catch (OperationCanceledException)
        {
            await WaitForRendererExitAsync();
            throw;
        }
    }

    // Kyty is the script's child, so the script's exit does not mean that it has ended too.
    private static async Task WaitForRendererExitAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var process in Process.GetProcessesByName("AstroBot"))
        {
            using (process)
            {
                try
                {
                    await process.WaitForExitAsync(limit.Token);
                }
                catch (OperationCanceledException)
                {
                    throw new TimeoutException($"AstroBot (process {process.Id}) is still running");
                }
            }
        }
    }

    public void ReportShaderPrepFailure(Exception exception) => Emit($"Could not prepare the shaders: {exception.Message}");

    /// <summary>The step a line of Kyty's output starts, or null.</summary>
    internal static string? ShaderPrepStep(string line) => line switch
    {
        _ when line.StartsWith("Pipeline list:", StringComparison.Ordinal) && line.Contains("shaders match") => "Loading shader list...",
        _ when line.StartsWith("Prepare shaders: building", StringComparison.Ordinal) => "Compiling shaders and pipelines...",
        _ when line.StartsWith("Pipeline journal: replay done", StringComparison.Ordinal) => "Saving shader cache...",
        _ => null,
    };

    /// <param name="keysInPrompts">Whether the table of the button prompts shows these keys.</param>
    public void StartGame(AppSettings settings, bool keysInPrompts)
    {
        if (GameRunning)
        {
            return;
        }

        if (!Directory.Exists(settings.GamePath))
        {
            SetStatus("Game dump not found");
            return;
        }

        if (!HybridReady)
        {
            SetStatus("Setup required");
            return;
        }

        var keysWritten = WriteKeyBindings(settings);
        keysInPrompts &= keysWritten;

        var start = new ProcessStartInfo(Python)
        {
            WorkingDirectory = Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Script);
        foreach (var argument in RunArguments(settings))
        {
            start.ArgumentList.Add(argument);
        }
        // Empty means the default keys. Without it, astrohybrid.py gives an old file that could not be removed to the game.
        if (!keysWritten && Environment.GetEnvironmentVariable(KeyBindings.PathVariable) is null)
        {
            foreach (var argument in new[] { "--env", KeyBindings.PathVariable, "" }) start.ArgumentList.Add(argument);
        }
        if (!keysInPrompts && Environment.GetEnvironmentVariable(ButtonPrompts.PathVariable) is null)
        {
            foreach (var argument in new[] { "--env", ButtonPrompts.PathVariable, "0" }) start.ArgumentList.Add(argument);
        }
        start.Environment["PYTHONUNBUFFERED"] = "1";

        var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Emit(e.Data);
        process.ErrorDataReceived += (_, e) => Emit(e.Data);

        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Could not start game process");
            _game = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            SetStatus("Running");
            GameRunningChanged?.Invoke(true);
            // An immediate exit cannot dispose the Process before the readers
            // have started. WaitForExitAsync also waits for asynchronous output.
            _ = ObserveGameExitAsync(process);
        }
        catch (Exception exception)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch { }
            _game = null;
            _stopping = false;
            process.Dispose();
            SetStatus($"Launch failed: {exception.Message}");
            GameRunningChanged?.Invoke(false);
        }
    }

    // astrohybrid.py gives the file to the game, also when it is started from a terminal.
    public bool WriteKeyBindings(AppSettings settings)
    {
        if (KeyBindings.TryWriteFile(settings, HybridDirectory, out var error)) return true;
        if (HybridReady) Emit(error);
        return false;
    }

    /// <summary>
    /// Draws the bound keys into the game's button pictures, away from the calling thread, because it takes a second or two
    /// after a change. Returns whether the game can show them.
    /// </summary>
    public async Task<bool> WriteButtonPromptsAsync(AppSettings settings)
    {
        if (!HybridReady || new[] { ButtonPrompts.PathVariable, KeyBindings.PathVariable }.Any(name => Environment.GetEnvironmentVariable(name) is not null)) return false;
        return await ButtonPrompts.UpdateAsync(() => ButtonPrompts.Labels(settings, X11Keyboard.ReadLayout()), FindPromptFiles, HybridDirectory, Emit);
    }

    public void RemoveOutdatedButtonPrompts(AppSettings settings) =>
        ButtonPrompts.RemoveOutdated(ButtonPrompts.Labels(settings, X11Keyboard.ReadLayout()), FindPromptFiles, HybridDirectory);

    private PromptSource? FindPromptFiles() => PromptSource.FirstOf(
        PromptSource.FromDataFolder(Path.Combine(HybridDirectory, "app0", "data")), PromptSource.FromArchive(Path.Combine(HybridDirectory, "app0.zar")));

    private async Task ObserveGameExitAsync(Process process)
    {
        string status;
        try
        {
            await process.WaitForExitAsync();
            status = _stopping ? "Game stopped" : process.ExitCode == 0
                ? "Game exited" : $"Game exited (code {process.ExitCode})";
        }
        catch (Exception exception)
        {
            status = $"Game process monitoring failed: {exception.Message}";
        }
        finally
        {
            _stopping = false;
            _game = null;
            process.Dispose();
        }
        SetStatus(status);
        GameRunningChanged?.Invoke(false);
    }

    public void StopGame()
    {
        var process = _game;
        if (process is null)
        {
            return;
        }

        _stopping = true;
        SetStatus("Stopping…");

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // The game may have exited between the check and the kill.
        }
    }

    public IReadOnlyList<GamePadInfo> DetectGamePads()
    {
        try
        {
            return FindDualSensePads(File.ReadAllText("/proc/bus/input/devices"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // The touchpad and motion sensors are separate entries of the same pad, without a joystick handler.
    private static readonly Regex DualSenseEntry = new(
        @"^I: .*Vendor=054c Product=(0ce6|0df2)\b.*\nN: Name=""(.*)""\n(?:.+\n)*?H: Handlers=.*\bjs\d",
        RegexOptions.Multiline);

    /// <summary>The DualSense controllers in the text of /proc/bus/input/devices.</summary>
    internal static IReadOnlyList<GamePadInfo> FindDualSensePads(string devices) =>
        DualSenseEntry.Matches(devices)
            .Select(match => new GamePadInfo(match.Groups[2].Value,
                match.Groups[1].Value == "0df2" ? "DualSense Edge" : "DualSense"))
            .ToList();

    /// <summary>Short commit the launcher was built from.</summary>
    public static string BuildSha
    {
        get
        {
            try
            {
                var file = Path.Combine(AppContext.BaseDirectory, "build-info.txt");
                if (File.Exists(file))
                {
                    var text = File.ReadAllText(file).Trim();
                    if (text.Length > 0)
                    {
                        return text;
                    }
                }
            }
            catch
            {
            }

            // Development runs from a checkout: ask git directly.
            try
            {
                var start = new ProcessStartInfo("git")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                start.ArgumentList.Add("rev-parse");
                start.ArgumentList.Add("--short");
                start.ArgumentList.Add("HEAD");
                using var git = Process.Start(start);
                if (git is not null)
                {
                    var text = git.StandardOutput.ReadToEnd().Trim();
                    git.WaitForExit(1000);
                    if (text.Length > 0)
                    {
                        return text;
                    }
                }
            }
            catch
            {
            }

            return "unknown";
        }
    }

    public (string TitleId, string Version) GameInfo => ReadGameInfo();

    private (string TitleId, string Version) ReadGameInfo()
    {
        var path = Path.Combine(GamePathOrDefault(), "sce_sys", "param.json");
        try
        {
            if (!File.Exists(path))
            {
                return ("", "");
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            string Get(string name) =>
                document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? ""
                    : "";
            return (Get("titleId"), Get("contentVersion"));
        }
        catch
        {
            return ("", "");
        }
    }

    private string GamePathOrDefault() =>
        _gamePath.Length > 0 ? _gamePath : DefaultGamePath;

    private string _installSize = "";
    private DateTime _installSizeAt;

    /// <summary>Removes Kyty's persisted pipeline cache for this title.</summary>
    public void ClearPipelineCache()
    {
        try
        {
            var directory = Path.Combine(HybridDirectory, "_PipelineCache");
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(directory, "*.bin"))
            {
                File.Delete(file);
            }
        }
        catch
        {
            // A cache that cannot be cleared only costs a recompile.
        }
    }

    public string InstalledAt
    {
        get
        {
            try
            {
                var binary = Path.Combine(HybridDirectory, "AstroBot");
                return File.Exists(binary)
                    ? File.GetLastWriteTime(binary).ToString("yyyy-MM-dd HH:mm")
                    : "Never";
            }
            catch
            {
                return "Never";
            }
        }
    }

    /// <summary>Size of Build/RunHybrid, cached for half a minute.</summary>
    public async Task<string> InstallSizeAsync()
    {
        if (_installSize.Length > 0 && (DateTime.UtcNow - _installSizeAt).TotalSeconds < 30)
        {
            return _installSize;
        }

        if (!Directory.Exists(HybridDirectory))
        {
            _installSize = "";
            return _installSize;
        }

        try
        {
            var start = new ProcessStartInfo("du")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("-sB1");
            start.ArgumentList.Add(HybridDirectory);
            using var du = Process.Start(start);
            if (du is null)
            {
                return "";
            }

            var output = await du.StandardOutput.ReadToEndAsync();
            await du.WaitForExitAsync();
            _installSize = FormatBytes(long.Parse(output.Split('\t')[0], CultureInfo.InvariantCulture));
            _installSizeAt = DateTime.UtcNow;
        }
        catch
        {
            _installSize = "";
        }

        return _installSize;
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        for (; size >= 1024 && unit < units.Length - 1; unit++) size /= 1024;
        return $"{size:F1} {units[unit]}";
    }

    /// <summary>Pinned AnyPS5 and Kyty commits the runtime was built from.</summary>
    public (string AnyPs5, string Kyty) ToolVersions()
    {
        string Read(string script)
        {
            try
            {
                var path = Path.Combine(Root, "Tools", "linux", script);
                if (!File.Exists(path))
                {
                    return "Unknown";
                }

                foreach (var line in File.ReadLines(path))
                {
                    if (line.StartsWith("PIN=", StringComparison.Ordinal))
                    {
                        var pin = line[4..].Trim();
                        return pin.Length >= 7 ? pin[..7] + " (pinned)" : pin;
                    }
                }
            }
            catch
            {
            }

            return "Unknown";
        }

        return (Read("prepare-anyps5.sh"), Read("prepare-kyty.sh"));
    }

    // The saves and trophies, and the shader lists, which a release has no other copy of.
    private static readonly string[] KeptDirectories = ["_sd_mem", "_sd", "_trophy", "PipelineLists"];

    /// <summary>Removes Build/RunHybrid except the saves and the shader lists. The game dump is never touched.</summary>
    public bool RemoveRuntime()
    {
        try
        {
            if (GameRunning)
            {
                SetStatus("Stop the game before removing the runtime");
                return false;
            }

            var runtime = new DirectoryInfo(HybridDirectory);
            if (runtime.Exists)
            {
                foreach (var entry in runtime.EnumerateFileSystemInfos())
                {
                    if (KeptDirectories.Contains(entry.Name)) continue;
                    if (entry is DirectoryInfo { LinkTarget: null } directory) directory.Delete(true);
                    else entry.Delete();
                }
            }

            _installSize = "";
            SetStatus("Runtime removed");
            return true;
        }
        catch (Exception exception)
        {
            SetStatus($"Could not remove the runtime: {exception.Message}");
            return false;
        }
    }

    private async Task<ProcessResult> RunAsync(IEnumerable<string> arguments,
        IDictionary<string, string>? environment, Action<string>? onLine, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(Python)
        {
            WorkingDirectory = Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Script);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        if (environment is not null)
        {
            foreach (var pair in environment)
            {
                start.Environment[pair.Key] = pair.Value;
            }
        }
        start.Environment["PYTHONUNBUFFERED"] = "1";

        var output = new StringBuilder();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Append(e.Data, output, onLine);
        process.ErrorDataReceived += (_, e) => Append(e.Data, output, onLine);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }

        return new ProcessResult { ExitCode = process.ExitCode, Output = output.ToString() };
    }

    private void Emit(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_gameOutput)
        {
            _gameOutput.Enqueue(line);
            if (_gameOutput.Count > MaxGameOutputLines) _gameOutput.Dequeue();
        }
        GameOutput?.Invoke(line);
    }

    /// <summary>The last lines the game printed, across starts.</summary>
    public string GameOutputText
    {
        get
        {
            lock (_gameOutput) return string.Join('\n', _gameOutput);
        }
    }

    public void ClearGameOutput()
    {
        lock (_gameOutput) _gameOutput.Clear();
    }

    /// <summary>Zips the logs, the settings and the last game output into the log folder and returns the zip's path.</summary>
    public string ExportSupportLogs()
    {
        Directory.CreateDirectory(LogDirectory);
        var zipPath = Path.Combine(LogDirectory, $"astrohybrid-support-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in Directory.GetFiles(LogDirectory, "*.log").Append(_store.ConfigPath).Where(File.Exists))
        {
            archive.CreateEntryFromFile(file, Path.GetFileName(file));
        }

        using var writer = new StreamWriter(archive.CreateEntry("game-output.txt").Open());
        writer.Write(GameOutputText);
        return zipPath;
    }

    /// <summary>The key art pictures found in the dump, best first.</summary>
    public IEnumerable<string> KeyArtFiles() =>
        from root in new[] { GamePathOrDefault(), Path.Combine(HybridDirectory, "app0") }
        from name in new[] { "pic0.png", "pic1.png", "pic2.png" }
        let file = Path.Combine(root, "sce_sys", name)
        where File.Exists(file)
        select file;

    private static void Append(string? line, StringBuilder output, Action<string>? onLine)
    {
        if (line is null)
        {
            return;
        }
        // Stdout and stderr callbacks can run at the same time.
        lock (output)
        {
            output.AppendLine(line);
            onLine?.Invoke(line);
        }
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Tools", "linux", "astrohybrid.py")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }

        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Tools", "linux", "astrohybrid.py")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }

        throw new InvalidOperationException("Cannot find the AstroHybrid project root (Tools/linux/astrohybrid.py).");
    }
}
