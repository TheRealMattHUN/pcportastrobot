using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstroHybrid.Input.Prompts;

namespace AstroHybrid.App.Services
{
    /// <summary>Finds the game's button pictures in every kind of game source that setup accepts.</summary>
    internal static class PromptFiles
    {
        /// <summary>In the order the game reads its files: loose ones, then the archive, package or image.</summary>
        public static PromptSource? Find(string runHybrid)
        {
            var data = GameSetup.ReadApp0Aliases(runHybrid).TryGetValue("data", out var alias) ? alias : Path.Combine(runHybrid, "app0", "data");
            return PromptSource.FromDataFolder(data) ?? PromptSource.FromArchive(Path.Combine(runHybrid, "app0.zar")) ??
                (GameSetup.ReadApp0Image(runHybrid) is { } package && File.Exists(package) ? FromPackage(package) : null);
        }

        private static PromptSource FromPackage(string package) => new(PromptSource.StampOf(new FileInfo(package)), paths =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "AstroHybrid-prompts-" + Guid.NewGuid().ToString("N"));
            try
            {
                var entries = PackageReader.List(package).Entries;
                var existing = paths.Where(entries.ContainsKey).ToList();
                if (existing.Count == 0) return new Dictionary<string, byte[]>();
                PackageReader.Extract(package, folder, existing, null);
                return existing.ToDictionary(path => path, path => File.ReadAllBytes(Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar))));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
        });
    }
}
