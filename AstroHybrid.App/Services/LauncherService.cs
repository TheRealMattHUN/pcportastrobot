using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AstroHybrid.App.Models;
using AstroHybrid.App.Views;
using AstroHybrid.Input;
using AstroHybrid.Input.Prompts;

namespace AstroHybrid.App.Services
{
    public class LauncherService
    {
        private readonly string _rootDirectory;
        private readonly SettingsManager _settingsManager;

        public LauncherService(string rootDirectory)
        {
            _rootDirectory = rootDirectory;
            _settingsManager = new SettingsManager(rootDirectory);
        }

        private void AppendDebugLog(string message)
        {
            try
            {
                var logPath = Path.Combine(_rootDirectory, "Logs", "astrohybrid-debug.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
            }
            catch { }
        }

        public async Task<int> LaunchGameAsync(AppSettings settings, HardwareInfo? hardware = null)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid.bat");
            if (!File.Exists(batPath))
            {
                throw new FileNotFoundException("Run-AstroHybrid.bat not found", batPath);
            }

            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            if (!File.Exists(Path.Combine(runHybridPath, "AstroBot.exe")))
            {
                throw new FileNotFoundException("AstroBot.exe not found in RunHybrid", runHybridPath);
            }

            // An installation moved into a deeper folder after its setup: the game would stop at the first of its
            // files whose path Windows refuses (GameSetup.MaxGameFilePath), so say where to move the folder instead.
            var tooLongPath = GameSetup.DescribeTooLongGameFilePath(_rootDirectory);
            if (tooLongPath != null)
                throw new InvalidOperationException(tooLongPath + ".");

            // Save settings before launch
            settings.LastLaunched = DateTime.Now;
            _settingsManager.Save(settings);

            // Build environment variables from settings
            var launchSettings = new SettingsManager(_rootDirectory).Load();
            var selectedGpuName = hardware?.SelectedGpu?.Name;
            var envVars = await Task.Run(() => BuildEnvironmentVariables(launchSettings, selectedGpuName, hardware?.SelectedGpu?.Vendor));

            if (await Task.Run(() => ShaderPrep.Needed(runHybridPath, envVars, ReadLaunchEnvironment(envVars))))
            {
                bool proceed = true;
                var app = Application.Current;
                if (app?.Dispatcher != null)
                {
                    proceed = app.Dispatcher.Invoke(() => ShaderPrepWindow.PrepareBeforePlay(this, envVars));
                }
                if (!proceed) return 0;
            }

            await AddButtonPromptsAsync(envVars, settings, WindowsKeyboard.ReadLayout);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                WorkingDirectory = _rootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var kvp in envVars)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

            var tcs = new TaskCompletionSource<int>();

            process.Exited += (sender, e) =>
            {
                tcs.SetResult(process.ExitCode);
            };

            process.OutputDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    System.Diagnostics.Debug.WriteLine($"[OUT] {e.Data}");
                }
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    System.Diagnostics.Debug.WriteLine($"[ERR] {e.Data}");
                }
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            return await tcs.Task;
        }

        public async Task<ShaderPrep.Result> PrepareShadersAsync(Dictionary<string, string> variables, IProgress<string>? status, CancellationToken ct)
        {
            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            var exePath = ShaderPrep.ExecutablePath(runHybridPath);
            var launchEnvironment = await Task.Run(() => ReadLaunchEnvironment(variables));
            var lists = ShaderPrep.ListSettings(runHybridPath);
            if (exePath == null || lists.Count == 0)
                return ShaderPrep.Result.NoList;

            // One helper run per list (the shipped list, then a hybrid-recorded one, ShaderPrep.ListSettings); the
            // program and driver caches build up across the runs. The marker is written once every list is prepared.
            // A failed run (the helper can end before it saves its caches) does not skip the next list: each
            // run saves its own caches. Without the marker the next start prepares again.
            var prepared = 0;
            var failed = false;
            for (var pass = 0; pass < lists.Count; pass++)
            {
                var passStatus = lists.Count == 1 || status == null ? status : new PassProgress(status, pass + 1, lists.Count);
                var result = await RunShaderPrepPassAsync(runHybridPath, exePath, lists[pass], variables, launchEnvironment, passStatus, ct);
                if (result == ShaderPrep.Result.Cancelled) return result;
                if (result == ShaderPrep.Result.Failed) failed = true;
                else if (result == ShaderPrep.Result.Done) prepared++;
                else AppendDebugLog($"Shader preparation: {lists[pass]} is not a usable pipeline list for this game; skipped.");
            }
            if (failed) return ShaderPrep.Result.Failed;
            if (prepared == 0) return ShaderPrep.Result.NoList;
            ShaderPrep.MarkDone(runHybridPath, variables, launchEnvironment);
            return ShaderPrep.Result.Done;
        }

        // "(2 of 2)" after each step of a preparation pass, reported synchronously.
        private sealed class PassProgress : IProgress<string>
        {
            private readonly IProgress<string> _inner;
            private readonly int _pass;
            private readonly int _passes;
            public PassProgress(IProgress<string> inner, int pass, int passes) { _inner = inner; _pass = pass; _passes = passes; }
            public void Report(string value) => _inner.Report($"{value} ({_pass} of {_passes})");
        }

        // One run of the preparation helper for the list KYTY_PIPELINE_LIST names.
        private async Task<ShaderPrep.Result> RunShaderPrepPassAsync(string runHybridPath, string exePath, string listSetting,
            Dictionary<string, string> variables, Dictionary<string, string>? launchEnvironment, IProgress<string>? status, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = runHybridPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            // Prepare with the environment the game starts with, so precompiled shaders and pipelines
            // match the gameplay SPIR-V codegen (issue #254): Kyty keys its program cache on every KYTY_*
            // codegen switch, including defaults that only Run-AstroHybrid.bat sets.
            if (launchEnvironment != null)
            {
                foreach (var kvp in launchEnvironment)
                {
                    psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                }
            }
            else
            {
                AppendDebugLog("Shader preparation: could not read the environment of Run-AstroHybrid.bat; using u59-preset.json and the launcher settings.");
                ApplyPresetEnvironment(psi, runHybridPath, variables);
            }
            var package = GameSetup.ReadApp0Image(runHybridPath);
            if (!psi.EnvironmentVariables.ContainsKey("APS5_APP0_IMAGE") && package != null)
                psi.EnvironmentVariables["APS5_APP0_IMAGE"] = package;
            var aliasesPath = Path.Combine(runHybridPath, "app0-aliases.txt");
            if (!psi.EnvironmentVariables.ContainsKey("APS5_PATH_ALIASES") && File.Exists(aliasesPath))
                psi.EnvironmentVariables["APS5_PATH_ALIASES"] = aliasesPath;
            psi.EnvironmentVariables["APS5_GPU_ENGINE"] = "kyty";
            psi.EnvironmentVariables["KYTY_GPU_HOST_MODULE"] = "astrohybrid_host.dll";
            psi.EnvironmentVariables["KYTY_HANG_WATCHDOG"] = "0";
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST"] = listSetting;
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST_CROSS"] = "1";
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST_PREPARE"] = "1";
            psi.EnvironmentVariables["ASTROHYBRID_CACHE_TITLE_ID"] = "PPSA21567";
            // Disable OBS's implicit Vulkan capture layer and Steam's Fossilize shader-cache layer
            // during headless shader preparation so they cannot abort or slow down pipeline builds (#456).
            psi.EnvironmentVariables["DISABLE_VULKAN_OBS_CAPTURE"] = "1";
            psi.EnvironmentVariables["DISABLE_VK_LAYER_VALVE_steam_fossilize_1"] = "1";

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var sawDone = false;
            var sawNoList = false;
            process.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                var step = ShaderPrep.Step(e.Data);
                if (step != null) status?.Report(step);
                if (ShaderPrep.IsDone(e.Data)) sawDone = true;
                if (ShaderPrep.IsNoList(e.Data)) sawNoList = true;
            };
            process.ErrorDataReceived += (s, e) => { };

            if (!process.Start()) return ShaderPrep.Result.Failed;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using (ct.Register(() => { try { if (!process.HasExited) process.Kill(); } catch { } }))
            {
                await Task.Run(() => process.WaitForExit());
            }
            if (ct.IsCancellationRequested) return ShaderPrep.Result.Cancelled;
            if (sawNoList) return ShaderPrep.Result.NoList;
            if (sawDone)
            {
                // The helper prints its done line only after every pipeline is compiled and saved, so the
                // cache is complete even when the process then fails during teardown (seen: 0xC0000409).
                if (process.ExitCode != 0)
                    AppendDebugLog($"Shader preparation finished but the helper exited with {process.ExitCode} while closing; cache kept.");
                return ShaderPrep.Result.Done;
            }
            AppendDebugLog($"Shader preparation of {listSetting} did not complete (exit {process.ExitCode}, done={sawDone}).");
            return ShaderPrep.Result.Failed;
        }

        // The environment Run-AstroHybrid.bat starts the game with: its defaults and u59-preset.cmd applied
        // over these variables (ShaderPrep.PrintEnvironmentVariable). Null when the batch file is missing,
        // fails or takes longer than 15 s. cmd /u writes "set" as UTF-16, so paths keep every character.
        internal Dictionary<string, string>? ReadLaunchEnvironment(IReadOnlyDictionary<string, string> variables)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid.bat");
            try
            {
                // A batch file without the print switch (older or edited) would start the game instead.
                if (!File.Exists(batPath) || !File.ReadAllText(batPath).Contains(ShaderPrep.PrintEnvironmentVariable))
                    return null;
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/u /c \"{batPath}\"",
                    WorkingDirectory = _rootDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.Unicode
                };
                foreach (var kvp in variables)
                {
                    psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                }
                psi.EnvironmentVariables[ShaderPrep.PrintEnvironmentVariable] = "1";
                using var process = new Process { StartInfo = psi };
                if (!process.Start()) return null;
                process.ErrorDataReceived += (s, e) => { };
                process.BeginErrorReadLine();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!output.Wait(TimeSpan.FromSeconds(15)) || !process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { }
                    return null;
                }
                if (process.ExitCode != 0) return null;
                var environment = ShaderPrep.ParseEnvironment(output.Result.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
                // The batch file sets KYTY_GPU_HOST_MODULE before it prints: without it the print ran too early.
                return environment.ContainsKey("KYTY_GPU_HOST_MODULE") ? environment : null;
            }
            catch
            {
                return null;
            }
        }

        // Fallback when the batch file's environment cannot be read: the runtime preset (u59-preset.json,
        // the source of u59-preset.cmd), the path aliases and the launcher's variables.
        private static void ApplyPresetEnvironment(ProcessStartInfo psi, string runHybridPath, IReadOnlyDictionary<string, string> variables)
        {
            var presetPath = Path.Combine(runHybridPath, "u59-preset.json");
            if (File.Exists(presetPath))
            {
                try
                {
                    var preset = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(presetPath));
                    if (preset != null)
                    {
                        foreach (var kvp in preset)
                        {
                            if (!psi.EnvironmentVariables.ContainsKey(kvp.Key))
                                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                        }
                    }
                }
                catch { }
            }
            var aliasesPath = Path.Combine(runHybridPath, "app0-aliases.txt");
            if (!psi.EnvironmentVariables.ContainsKey("APS5_PATH_ALIASES") && File.Exists(aliasesPath))
            {
                try
                {
                    var aliases = File.ReadAllText(aliasesPath).Trim();
                    if (!string.IsNullOrEmpty(aliases)) psi.EnvironmentVariables["APS5_PATH_ALIASES"] = aliases;
                }
                catch { }
            }
            foreach (var kvp in variables)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }
        }

        // Button pictures with the bound keys, unless the player uses a key file of their own. The keys may have changed since
        // the start began, so both files are written from the same ones here.
        internal async Task AddButtonPromptsAsync(Dictionary<string, string> env, AppSettings settings, Func<IReadOnlyDictionary<int, string>> readLayout)
        {
            if (Environment.GetEnvironmentVariable(ButtonPrompts.PathVariable) != null || Environment.GetEnvironmentVariable(KeyBindings.PathVariable) != null) return;
            var runHybrid = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            var drawn = await ButtonPrompts.UpdateAsync(() => ButtonPrompts.Labels(settings, readLayout()), () => PromptFiles.Find(runHybrid), runHybrid, AppendDebugLog);
            env[ButtonPrompts.PathVariable] = AddKeymap(env, settings) && drawn ? ButtonPrompts.FileName : "0";
        }

        // The keyboard and mouse bindings. The game runs in Build\RunHybrid, so its file name is enough.
        private bool AddKeymap(Dictionary<string, string> env, AppSettings settings)
        {
            var folder = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            if (KeyBindings.TryWriteFile(settings, folder, out var error))
            {
                env[KeyBindings.PathVariable] = KeyBindings.FileName;
                return true;
            }
            // Run-AstroHybrid.bat gives an old file that could not be removed to the game unless the variable is set, and to
            // a batch file an empty variable is not set. No file has this name, so the game uses its default keys.
            if (File.Exists(Path.Combine(folder, KeyBindings.FileName))) env[KeyBindings.PathVariable] = "0";
            else env.Remove(KeyBindings.PathVariable);
            AppendDebugLog(error);
            return false;
        }

        internal static void AddDisplayEnvironment(Dictionary<string, string> env, AppSettings settings)
        {
            env["KYTY_GPU_WIDTH"] = settings.Resolution.Width.ToString();
            env["KYTY_GPU_HEIGHT"] = settings.Resolution.Height.ToString();
            env["KYTY_GPU_FULLSCREEN"] = settings.Fullscreen ? "1" : "0";
        }

        internal Dictionary<string, string> BuildEnvironmentVariables(AppSettings settings, string? selectedGpuName, string? selectedGpuVendor)
        {
            var env = new Dictionary<string, string>();

            // Graphics card (issue #24): an explicit choice names the card, for kyty_gpu.dll (Kyty patch
            // 0047) and the AnyPS5 renderer. A name, not an index: this list comes from Windows, whose
            // order need not be Vulkan's. An automatic choice passes the selected GPU (discrete preferred)
            // to ensure the renderer picks the right card on dual-GPU laptops (issue #206).
            if (selectedGpuName != null)
            {
                env["ANYPS5_GPU"] = GpuMatchToken(selectedGpuName);
            }

            // Installs set up by an older version may lack these patches (#159). They are applied once; a failure
            // here never stops the game from starting.
            try
            {
                var setup = new GameSetup(_rootDirectory);
                setup.UpgradeCommandBufferTable("AstroBot.exe");
                setup.UpgradeHavokContactShapeGuard("AstroBot.exe");
            }
            catch (Exception ex)
            {
                AppendDebugLog($"command buffer upgrade skipped: {ex.Message}");
            }

            AddDisplayEnvironment(env, settings);

            // Vulkan MAILBOX presentation: no tearing, and the newest frame replaces a queued one instead of the
            // game waiting on the display. The renderer falls back to FIFO when a driver offers no mailbox mode.
            env["KYTY_GPU_PRESENT_MODE"] = "Mailbox";

            // Steam's Fossilize Vulkan layer double-serializes every Kyty pipeline on top of _PipelineCache
            // when launched through Steam, causing 10x slower startup and heavy shader stutter.
            env["DISABLE_VK_LAYER_VALVE_steam_fossilize_1"] = "1";

            // Window title
            env["ASTROHYBRID_WINDOW_TITLE"] = "Astro Bot";

            if (Environment.GetEnvironmentVariable(KeyBindings.PathVariable) == null) AddKeymap(env, settings);

            // Game language (AnyPS5 console language number); Auto maps the Windows display language.
            int language = settings.Language >= 0 && settings.Language <= 30 ? settings.Language : WindowsLanguage();
            env["ANYPS5_LANGUAGE"] = language.ToString();

            // DualSense speaker off: the controller speaker's sounds are dropped, wired or Bluetooth (#143).
            if (!settings.DualSenseSpeaker)
            {
                env["ASTROHYBRID_DS_SPEAKER"] = "0";
                env["ASTROHYBRID_DS_WIRELESS_SPEAKER"] = "0";
            }

            // The asynchronous dependency path can freeze RTX 50 cards with HAGS, so only AMD cards use it (#242).
            bool waitBeforeSignal = string.Equals(selectedGpuVendor, "AMD", StringComparison.OrdinalIgnoreCase);
            env["KYTY_SUBMIT_WAIT_BEFORE_SIGNAL"] = waitBeforeSignal ? "1" : "0";

            // Cloth/blanket/bubble stability (#30, #35).
            env["KYTY_BUFFER_RANGE_FIXES"] = "1";
            env["APS5_SAVEDATA_TRANSFER_FALLBACK"] = "1";

            return env;
        }

        // The renderer selects a card by name (ANYPS5_GPU, a case-insensitive substring of the Vulkan
        // device name). The model token is used instead of the full Windows name so it still matches
        // the shorter name Vulkan reports ("NVIDIA GeForce RTX 4050 Laptop GPU" -> "RTX 4050").
        public static string GpuMatchToken(string name)
        {
            var match = Regex.Match(name, @"(?:RTX|GTX)\s*\d{3,4}(?:\s*(?:Ti|SUPER))?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            // "Intel(R) Arc(TM) B390 GPU" -> "Arc(TM) B390", "Intel(R) Arc(TM) A770 Graphics" -> "Arc(TM) A770".
            match = Regex.Match(name, @"Arc(?:\(TM\))?\s*(?:Pro\s*)?[AB]?\d{2,3}[MVT]?\b", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            match = Regex.Match(name, @"(?:UHD|Iris(?:\s*Xe)?|HD)\s*Graphics(?:\s*\d{3})?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            match = Regex.Match(name, @"RX\s*\d{4}(?:\s*XT)?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            return name;
        }

        // The console language number for the Windows display language; English (United States) when unknown.
        public static int WindowsLanguage()
        {
            var culture = System.Globalization.CultureInfo.CurrentUICulture;
            string name = culture.Name, two = culture.TwoLetterISOLanguageName;
            switch (name)
            {
                case "pt-BR": return 17;
                case "en-GB": return 18;
                case "fr-CA": return 22;
                case "zh-TW": case "zh-HK": case "zh-MO": return 10;
            }
            if (two == "es") return name == "es-ES" ? 3 : 20;
            if (two == "zh") return 11;
            switch (two)
            {
                case "ja": return 0;
                case "en": return 1;
                case "fr": return 2;
                case "de": return 4;
                case "it": return 5;
                case "nl": return 6;
                case "pt": return 7;
                case "ru": return 8;
                case "ko": return 9;
                case "fi": return 12;
                case "sv": return 13;
                case "da": return 14;
                case "nb": case "nn": case "no": return 15;
                case "pl": return 16;
                case "tr": return 19;
                case "ar": return 21;
                case "cs": return 23;
                case "hu": return 24;
                case "el": return 25;
                case "ro": return 26;
                case "th": return 27;
                case "vi": return 28;
                case "id": return 29;
                case "uk": return 30;
                default: return 1;
            }
        }
    }
}
