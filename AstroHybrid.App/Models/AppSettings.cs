using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using AstroHybrid.Input;

namespace AstroHybrid.App.Models
{
    public sealed class ResolutionPreset
    {
        public ResolutionPreset(int id, int width, int height, string label)
        {
            Id = id;
            Width = width;
            Height = height;
            Label = label;
        }

        // The number stored in the settings file.
        public int Id { get; }
        public int Width { get; }
        public int Height { get; }
        public string Label { get; }
    }

    public class AppSettings : IKeyboardMouseSettings
    {
        internal const int DefaultResolutionId = 2;

        // Smallest first.
        public static readonly ResolutionPreset[] ResolutionPresets =
        {
            new(10, 960, 540, "960 x 540 (540p)"),
            new(0, 1280, 720, "1280 x 720"),
            new(1, 1600, 900, "1600 x 900"),
            new(2, 1920, 1080, "1920 x 1080"),
            new(3, 2560, 1440, "2560 x 1440"),
            new(9, 3840, 2160, "3840 x 2160 (4K)"),
        };

        // A ResolutionPreset.Id.
        [JsonPropertyName("size")]
        public int Size { get; set; } = DefaultResolutionId;

        [JsonPropertyName("fullscreen")]
        public bool Fullscreen { get; set; } = true;

        // Off keeps the sounds the game plays on the controller's own speaker silent; they do not move to the PC speakers.
        [JsonPropertyName("dsSpeaker")]
        public bool DualSenseSpeaker { get; set; } = true;

        // The full build saves its whole layout under this key, in the same form.
        [JsonPropertyName("keyBindings")]
        public Dictionary<string, string?[]>? KeyBindings { get; set; }

        [JsonPropertyName("mouseSensitivity")]
        public double? MouseSensitivity { get; set; }

        [JsonPropertyName("mouseInvertY")]
        public bool MouseInvertY { get; set; }
        public bool ShowKeysInPrompts { get; set; } = true;

        // Console language number (ANYPS5_LANGUAGE), or -1 to follow Windows.
        [JsonPropertyName("language")]
        public int Language { get; set; } = -1;

        // Index into the detected adapters, or -1 for automatic (a discrete card over integrated graphics).
        [JsonPropertyName("gpu")]
        public int Gpu { get; set; } = -1;

        [JsonPropertyName("installPath")]
        public string? InstallPath { get; set; }

        [JsonPropertyName("gameDumpPath")]
        public string? GameDumpPath { get; set; }

        [JsonPropertyName("gameVersion")]
        public string? GameVersion { get; set; }

        [JsonPropertyName("gameTitleId")]
        public string? GameTitleId { get; set; }

        [JsonPropertyName("installationManifest")]
        public InstallationManifest? InstallationManifest { get; set; }

        // Set by the setup wizard: the main window picks the best settings for this PC once.
        [JsonPropertyName("applyBestOnStart")]
        public bool ApplyBestOnStart { get; set; } = false;

        [JsonPropertyName("firstRunComplete")]
        public bool FirstRunComplete { get; set; } = false;

        [JsonPropertyName("lastLaunched")]
        public DateTime? LastLaunched { get; set; }

        [JsonIgnore]
        public ResolutionPreset Resolution =>
            ResolutionPresets.FirstOrDefault(preset => preset.Id == Size) ??
            ResolutionPresets.First(preset => preset.Id == DefaultResolutionId);

        // Settings files from the full build can hold a 21:9 or 32:9 size: use the 16:9 one with the same height.
        internal void NormalizeResolution()
        {
            Size = Size switch
            {
                4 or 7 => 2,
                5 or 6 => 3,
                8 => 9,
                _ => Resolution.Id,
            };
        }
    }

    public class InstallationManifest
    {
        [JsonPropertyName("installedAt")]
        public DateTime InstalledAt { get; set; }

        [JsonPropertyName("gameVersion")]
        public string GameVersion { get; set; } = "";

        [JsonPropertyName("gameTitleId")]
        public string GameTitleId { get; set; } = "";

        [JsonPropertyName("anyps5Version")]
        public string AnyPs5Version { get; set; } = "";

        [JsonPropertyName("kytyVersion")]
        public string KytyVersion { get; set; } = "";

        [JsonPropertyName("installationPath")]
        public string InstallationPath { get; set; } = "";

        [JsonPropertyName("gameDumpPath")]
        public string GameDumpPath { get; set; } = "";

        [JsonPropertyName("files")]
        public string[] Files { get; set; } = Array.Empty<string>();
    }
}
