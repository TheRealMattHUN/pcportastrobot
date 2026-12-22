using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using AstroHybrid.App.Services;

namespace AstroHybrid.Input.Prompts
{
    /// <summary>Where the button prompts read the player's game from. Nothing is ever written there.</summary>
    /// <param name="stamp">Changes when the files do. It has to be cheap, because it is made at every start.</param>
    /// <param name="read">Reads the files that exist, by their path in the game.</param>
    public sealed class PromptSource(string stamp, Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, byte[]>> read)
    {
        public string Stamp { get; } = stamp;
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, byte[]>> Read { get; } = read;

        /// <summary>The game's data folder as loose files, or null when it does not exist.</summary>
        public static PromptSource? FromDataFolder(string data)
        {
            var pictures = new DirectoryInfo(Path.Combine(data, "prein", "ui", "gfx"));
            if (!pictures.Exists) return null;
            var stamps = pictures.EnumerateFiles("*.gnfp").Where(file => file.Name.Contains("_buuton_") || file.Name.Contains("_btn_"))
                .Select(StampOf).OrderBy(text => text, StringComparer.Ordinal);
            return new PromptSource(string.Join("\n", stamps), paths => paths
                .Select(path => (Path: path, File: Path.Combine(data, path.Substring("data/".Length).Replace('/', Path.DirectorySeparatorChar))))
                .Where(item => File.Exists(item.File)).ToDictionary(item => item.Path, item => File.ReadAllBytes(item.File)));
        }

        /// <summary>A ZArchive, or null when it does not exist.</summary>
        public static PromptSource? FromArchive(string path)
        {
            var file = new FileInfo(path);
            return !file.Exists ? null : new PromptSource(StampOf(file), paths =>
            {
                using var archive = ZArchiveReader.Open(path);
                return paths.Where(archive.Entries.ContainsKey).ToDictionary(entry => entry, entry => archive.ReadEntry(archive.Entries[entry], CancellationToken.None));
            });
        }

        public static string StampOf(FileInfo file) => $"{file.FullName} {file.Length} {file.LastWriteTimeUtc.Ticks}";
    }
}
