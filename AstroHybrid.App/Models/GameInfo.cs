using System;

namespace AstroHybrid.App.Models
{
    public class GameInfo
    {
        public string Path { get; set; } = "";
        public string EbootPath { get; set; } = "";
        public long EbootSize { get; set; }
        public string TitleId { get; set; } = "";
        public string Version { get; set; } = "";
        public bool IsValid { get; set; }
        public string? ValidationError { get; set; }
        // A valid dump that is known to have problems (for example a game version that crashes): shown to the
        // player before setup, never a refusal.
        public string? Warning { get; set; }
        public DateTime? LastValidated { get; set; }
    }

    // One graphics adapter as Windows reports it. Laptops with hybrid graphics list two: the
    // processor's integrated GPU (which drives the built-in screen) and the discrete card, so the
    // launcher must not assume the first one is the card the game renders on (issue #24).
    public class GpuAdapter
    {
        public string Name { get; set; } = "Unknown GPU";
        public string Vendor { get; set; } = "";
        public string DriverVersion { get; set; } = "";
        public string PnpDeviceId { get; set; } = "";
        public bool IsDiscrete { get; set; } = false;
        public bool IsIntegrated { get; set; } = false;
        public bool IsPrimaryDisplay { get; set; } = false;
        // Dedicated video memory in MiB from the display driver's registry entry; 0 when unknown.
        public int VramMb { get; set; } = 0;

        public string KindLabel => IsDiscrete ? "discrete" : IsIntegrated ? "integrated" : "graphics";

        public string Label => $"{Name} ({KindLabel}){(IsPrimaryDisplay ? ", drives the screen" : "")}";
    }

    public class HardwareInfo
    {
        // Every real adapter, in the order Windows reports them. Empty when enumeration fails.
        public System.Collections.Generic.List<GpuAdapter> Gpus { get; set; } = new();

        // Index into Gpus, or -1 for automatic (a discrete card over integrated graphics).
        public int SelectedGpuIndex { get; set; } = -1;

        public void SelectGpu(int index)
        {
            if (index >= -1 && index < Gpus.Count) SelectedGpuIndex = index;
        }

        // The card the game is expected to render on.
        public GpuAdapter? SelectedGpu
        {
            get
            {
                if (Gpus.Count == 0) return null;
                if (SelectedGpuIndex >= 0 && SelectedGpuIndex < Gpus.Count) return Gpus[SelectedGpuIndex];
                // Automatic mirrors what the renderer does: a discrete card wins over integrated
                // graphics.
                foreach (var gpu in Gpus)
                    if (gpu.IsDiscrete) return gpu;
                foreach (var gpu in Gpus)
                    if (gpu.IsPrimaryDisplay) return gpu;
                return Gpus[0];
            }
        }

        public string GpuName => SelectedGpu?.Name ?? "Unknown GPU";
        public string GpuVendor => SelectedGpu?.Vendor ?? "";

        public string CpuName { get; set; } = "Unknown CPU";
        public int CpuThreads { get; set; } = Environment.ProcessorCount;
        public int RamGb { get; set; } = 0;
        public int ScreenWidth { get; set; } = 1920;
        public int ScreenHeight { get; set; } = 1080;
        public int RefreshRate { get; set; } = 60;
    }

    public class ControllerInfo
    {
        public string Name { get; set; } = "";
        public string InstanceId { get; set; } = "";
        public bool IsConnected { get; set; } = false;
    }

    public class InstallationState
    {
        public bool IsInstalled { get; set; } = false;
        public string? InstallPath { get; set; }
        public string? GameDumpPath { get; set; }
        public string? GameVersion { get; set; }
        public string? GameTitleId { get; set; }
        public DateTime? InstalledAt { get; set; }
        public InstallationManifest? Manifest { get; set; }
        public bool IsValid { get; set; } = false;
        public string? ValidationError { get; set; }
        public long InstallSizeBytes { get; set; }
    }

    public class SetupStep
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public bool IsComplete { get; set; } = false;
        public bool HasError { get; set; } = false;
        public string? ErrorMessage { get; set; }
        public int ProgressPercent { get; set; } = 0;
    }
}