using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AstroHybrid.App.Tests;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.Input;
using AstroHybrid.Input.Prompts;

CheckRunArguments();
CheckFullVersionSettings();
CheckDualSenseDetection();
DisplaySizeTests.Check();
KeyBindingTests.Check();
ButtonPromptTests.Check();
if (!OperatingSystem.IsLinux())
{
    Console.WriteLine("Settings and argument checks passed. Process lifecycle checks require Linux.");
    return;
}
var root = Directory.CreateTempSubdirectory("astrohybrid-backend-test-").FullName;
try
{
    var scripts = Path.Combine(root, "Tools", "linux");
    Directory.CreateDirectory(scripts);
    var backend = new Backend(root);
    Directory.CreateDirectory(Path.Combine(backend.HybridDirectory, "libs"));
    foreach (var name in new[] { "AstroBot", "libs/kyty_gpu.so", "libs/libAstroHybridHost.prx" })
        File.WriteAllText(Path.Combine(backend.HybridDirectory, name), "");
    var settings = new AppSettings { GamePath = root, DirectAudio = false, MouseSensitivity = 2 };
    File.WriteAllText(backend.Script, """
import sys
import threading

def emit(stream, prefix):
    for n in range(2000):
        print(f"{prefix}{n}", file=stream, flush=True)

if sys.argv[1] == "prepare":
    if "--check" in sys.argv:
        sys.exit(3)
    print("== preparing shaders (2 of 2)", flush=True)
    print("Prepare shaders: building the pipeline list's shaders and pipelines", flush=True)
    sys.exit(0)
if sys.argv[1] == "run":
    print("final stdout", flush=True)
    print("arguments", *sys.argv, flush=True)
    print("final stderr", file=sys.stderr, flush=True)
    sys.exit(17)
a = threading.Thread(target=emit, args=(sys.stdout, "out-"))
b = threading.Thread(target=emit, args=(sys.stderr, "err-"))
a.start()
b.start()
a.join()
b.join()
""");

    var output = new ConcurrentQueue<string>();
    var states = new ConcurrentQueue<bool>();
    backend.GameOutput += output.Enqueue;
    var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    backend.GameRunningChanged += running =>
    {
        states.Enqueue(running);
        if (!running) exited.TrySetResult(true);
    };
    ZArchiveFixture.Write(Path.Combine(backend.HybridDirectory, "app0.zar"), ButtonPromptTests.GameFiles(), compressed: true);
    var prompts = Path.Combine(backend.HybridDirectory, ButtonPrompts.FileName);
    Environment.SetEnvironmentVariable(KeyBindings.PathVariable, "/mine.txt");
    Require(!await backend.WriteButtonPromptsAsync(settings) && !File.Exists(prompts), "Prompts were drawn for a player's own key file");
    Environment.SetEnvironmentVariable(KeyBindings.PathVariable, null);
    Require(await backend.WriteButtonPromptsAsync(settings) && File.Exists(prompts), "The button prompts were not drawn");
    backend.StartGame(settings, keysInPrompts: false);
    await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Require(!backend.GameRunning && backend.StatusMessage == "Game exited (code 17)",
        "Incorrect game exit state: " + backend.StatusMessage);
    Require(states.SequenceEqual(new[] { true, false }), "Invalid game state transition");
    Require(output.Any(line => line.EndsWith("--env ASTROHYBRID_PROMPTS 0")), "The game was not told to keep its own button pictures");
    Require(output.Contains("final stdout") && output.Contains("final stderr"), "Final process output was lost");
    Require(File.ReadLines(Path.Combine(backend.HybridDirectory, "keymap.txt")).Contains("MouseSensitivity=2.0"),
        "The key bindings were not written before the game started");
    Require(!output.Any(line => line.Contains(KeyBindings.PathVariable)), "The keys just written were not used");
    CheckSupportLogs(backend);

    var keymap = Path.Combine(backend.HybridDirectory, KeyBindings.FileName);
    File.Delete(keymap);
    Directory.CreateDirectory(keymap);
    exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    backend.StartGame(settings, keysInPrompts: true);
    await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Directory.Delete(keymap);
    Require(output.Any(line => line.EndsWith("--env ASTROHYBRID_KEYMAP  --env ASTROHYBRID_PROMPTS 0")),
        "The game was not told to use its default keys and buttons after the key bindings could not be written");

    var result = await backend.CheckAsync(root).WaitAsync(TimeSpan.FromSeconds(10));
    var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    Require(result.Success && lines.Length == 4000 && lines.Distinct().Count() == 4000,
        "Concurrent setup output was lost or corrupted");

    Require(await backend.ShadersNeedPreparingAsync(settings), "The launcher missed that shaders need preparing");
    var steps = new StepList();
    Require(await backend.PrepareShadersAsync(settings, steps, default) &&
            steps.SequenceEqual(new[] { "Compiling shaders and pipelines... (2 of 2)" }),
        "Wrong shader preparation steps: " + string.Join(", ", steps));

    CheckRemoveRuntime(backend, root);
    Console.WriteLine("Linux backend regression checks passed.");
}
finally { Directory.Delete(root, true); }

static void CheckRunArguments()
{
    var defaults = Backend.RunArguments(new AppSettings());
    Require(defaults.SequenceEqual(new[]
    {
        "run", "--hybrid", "--direct-audio",
        "--env", "KYTY_GPU_WIDTH", "1920",
        "--env", "KYTY_GPU_HEIGHT", "1080",
        "--env", "KYTY_GPU_FULLSCREEN", "0",
        "--env", "ASTROHYBRID_DS_WIRELESS_SPEAKER", "0",
        "--env", "ASTROHYBRID_DS_WIRELESS_HAPTICS", "0",
    }), "Incorrect default launch arguments: " + string.Join(' ', defaults));

    var chosen = Backend.RunArguments(new AppSettings
    {
        Width = 2560, Height = 1440, Fullscreen = true, GpuIndex = 1, Language = 0, AudioSink = " sink ",
        DsWirelessSpeaker = true, DsWirelessHaptics = true,
    });
    Require(chosen.SequenceEqual(new[]
    {
        "run", "--hybrid", "--direct-audio", "--audio-sink", "sink",
        "--env", "KYTY_GPU_WIDTH", "2560",
        "--env", "KYTY_GPU_HEIGHT", "1440",
        "--env", "KYTY_GPU_FULLSCREEN", "1",
        "--env", "ASTROHYBRID_DS_WIRELESS_SPEAKER", "1",
        "--env", "ASTROHYBRID_DS_WIRELESS_HAPTICS", "1",
        "--env", "KYTY_GPU_INDEX", "1",
        "--env", "ANYPS5_LANGUAGE", "0",
    }), "The chosen settings did not reach the game: " + string.Join(' ', chosen));
}

static void CheckFullVersionSettings()
{
    var settings = JsonSerializer.Deserialize<AppSettings>("""
        { "GamePath": "/dump", "Width": 3440, "Height": 1440, "FpsLimit": 30, "Ultrawide": true, "Fsr": "fsr4",
          "ExtraEnv": "A=1", "CheatNoClip": 1, "TrophyNotificationPosition": "top", "DsWirelessHaptics": true }
        """)!;
    settings.NormalizeResolution();
    Require(settings is { GamePath: "/dump", Width: 2560, Height: 1440, DsWirelessHaptics: true },
        "A settings file from the full version did not load");

    var custom = new AppSettings { Width = 3840, Height = 2160 };
    custom.NormalizeResolution();
    Require(custom is { Width: 3840, Height: 2160 }, "A saved 16:9 size was changed");
}

static void CheckDualSenseDetection()
{
    var pads = Backend.FindDualSensePads("""
        I: Bus=0005 Vendor=054c Product=0ce6 Version=8100
        N: Name="DualSense Wireless Controller"
        P: Phys=aa:bb
        H: Handlers=event20 js0
        B: EV=20000b

        I: Bus=0005 Vendor=054c Product=0ce6 Version=8100
        N: Name="DualSense Wireless Controller Touchpad"
        P: Phys=aa:bb
        H: Handlers=mouse2 event22

        I: Bus=0003 Vendor=054c Product=0df2 Version=8111
        N: Name="Sony Interactive Entertainment DualSense Edge Wireless Controller"
        H: Handlers=event25 js1

        I: Bus=0003 Vendor=045e Product=028e Version=0114
        N: Name="Microsoft X-Box 360 pad"
        H: Handlers=event30 js2

        """.ReplaceLineEndings("\n"));
    Require(pads.SequenceEqual(new[]
    {
        new GamePadInfo("DualSense Wireless Controller", "DualSense"),
        new GamePadInfo("Sony Interactive Entertainment DualSense Edge Wireless Controller", "DualSense Edge"),
    }), "Incorrect DualSense detection: " + string.Join(", ", pads));
}

static void CheckSupportLogs(Backend backend)
{
    Directory.CreateDirectory(backend.LogDirectory);
    File.WriteAllText(Path.Combine(backend.LogDirectory, "setup.log"), "log");
    using var archive = ZipFile.OpenRead(backend.ExportSupportLogs());
    Require(archive.GetEntry("setup.log") is not null, "The log is missing from the support zip");
    using var reader = new StreamReader(archive.GetEntry("game-output.txt")!.Open());
    var exported = reader.ReadToEnd();
    Require(exported.Contains("final stdout") && exported.Contains("final stderr"), "The game output is missing from the support zip");
    backend.ClearGameOutput();
    Require(backend.GameOutputText == "", "Clear kept the game output");
}

static void CheckRemoveRuntime(Backend backend, string root)
{
    var dumpFile = Path.Combine(root, "dump", "eboot.bin");
    var save = Path.Combine(backend.HybridDirectory, "_sd_mem", "slot0.bin");
    var shaderList = Path.Combine(backend.HybridDirectory, "PipelineLists", "PPSA21567.kyplst");
    foreach (var file in new[] { dumpFile, save, shaderList })
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "keep");
    }
    Directory.CreateSymbolicLink(Path.Combine(backend.HybridDirectory, "app0"), Path.GetDirectoryName(dumpFile)!);

    Require(backend.RemoveRuntime(), backend.StatusMessage);
    Require(File.Exists(save), "Removing the runtime deleted the saves");
    Require(File.Exists(shaderList), "Removing the runtime deleted the shader lists");
    Require(File.Exists(dumpFile), "Removing the runtime reached into the game dump");
    Require(Directory.GetFileSystemEntries(backend.HybridDirectory).Length == 2, "The runtime was not removed");
}

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

// Progress<T> reports later on another thread; this one records at once.
sealed class StepList : System.Collections.Generic.List<string>, IProgress<string>
{
    public void Report(string value) => Add(value);
}
