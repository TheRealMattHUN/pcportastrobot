using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AstroHybrid.App.Avalonia.Services;

public sealed class AppSettings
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

        foreach (var (name, value) in GameEnvironment(settings))
        {
            yield return "--env";
            yield return name;
            yield return value.ToString(CultureInfo.InvariantCulture);
        }
    }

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

    public void StartGame(AppSettings settings)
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

    public string CpuName
    {
        get
        {
            try
            {
                foreach (var line in File.ReadLines("/proc/cpuinfo"))
                {
                    if (line.StartsWith("model name", StringComparison.Ordinal))
                    {
                        return line.Split(':', 2)[1].Trim();
                    }
                }
            }
            catch
            {
            }

            return "Unknown CPU";
        }
    }

    public string MemoryLabel
    {
        get
        {
            try
            {
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                    {
                        var kb = double.Parse(line.Split(':')[1].Trim().Split(' ')[0]);
                        return $"{kb / 1024 / 1024:0} GiB";
                    }
                }
            }
            catch
            {
            }

            return "";
        }
    }

    public string GpuName
    {
        get
        {
            try
            {
                var start = new ProcessStartInfo("lspci")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                };
                start.ArgumentList.Add("-nn");
                using var lspci = Process.Start(start);
                if (lspci is null)
                {
                    return "";
                }

                var output = lspci.StandardOutput.ReadToEnd();
                lspci.WaitForExit(1000);
                var gpuLine = output.Split('\n')
                    .FirstOrDefault(line => line.Contains("VGA", StringComparison.Ordinal) ||
                                            line.Contains("3D controller", StringComparison.Ordinal));
                if (gpuLine is null)
                {
                    return "";
                }

                var classEnd = gpuLine.IndexOf("]: ", StringComparison.Ordinal);
                var rest = classEnd >= 0 ? gpuLine[(classEnd + 3)..] : gpuLine;
                rest = Regex.Replace(rest, @"\s*\[[0-9a-fA-F]{4}:[0-9a-fA-F]{4}\].*$", "");
                var brackets = Regex.Matches(rest, @"\[([^\]]+)\]");
                return brackets.Count > 0 ? brackets[^1].Groups[1].Value.Trim() : rest.Trim();
            }
            catch
            {
                return "";
            }
        }
    }

    /// <summary>Game version from the dump's sce_sys/param.json, or empty.</summary>
    public string GameVersion => GameInfo.Version;

    /// <summary>Title id from the dump's sce_sys/param.json, or the tested id.</summary>
    public string GameTitleId => GameInfo.TitleId.Length > 0 ? GameInfo.TitleId : "PPSA21567";

    public bool GameInfoAvailable => GameInfo.Version.Length > 0 || GameInfo.TitleId.Length > 0;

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
                    : "—";
            }
            catch
            {
                return "—";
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
            start.ArgumentList.Add("-sh");
            start.ArgumentList.Add(HybridDirectory);
            using var du = Process.Start(start);
            if (du is null)
            {
                return "";
            }

            var output = await du.StandardOutput.ReadToEndAsync();
            await du.WaitForExitAsync();
            _installSize = output.Split('\t')[0].Trim();
            _installSizeAt = DateTime.UtcNow;
        }
        catch
        {
            _installSize = "";
        }

        return _installSize;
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
                    return "—";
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

            return "—";
        }

        return (Read("prepare-anyps5.sh"), Read("prepare-kyty.sh"));
    }

    // The game writes its saves and trophies below the runtime.
    private static readonly string[] UserDataDirectories = ["_sd_mem", "_sd", "_trophy"];

    /// <summary>Removes Build/RunHybrid except the saves. The game dump is never touched.</summary>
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
                    if (UserDataDirectories.Contains(entry.Name)) continue;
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

    public string HardwareSummary()
    {
        var cpu = CpuName;
        var memory = MemoryLabel;
        var gpu = GpuName;
        var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "unknown session";
        return $"{cpu}{(memory.Length > 0 ? $" · {memory} RAM" : "")}" +
               $"{(gpu.Length > 0 ? $"\nGPU: {gpu}" : "")}\nDisplay: {session}";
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
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
            }
            throw;
        }

        return new ProcessResult { ExitCode = process.ExitCode, Output = output.ToString() };
    }

    private void Emit(string? line)
    {
        if (line is not null)
        {
            GameOutput?.Invoke(line);
        }
    }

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
