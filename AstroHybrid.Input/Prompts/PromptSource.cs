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
        /// <summary>The size of a button picture's file: a header of 64 KB and the texture. A file of another size is not one.</summary>
        public const int FileSize = 0x10000 + ButtonTexture.Size;

        public string Stamp { get; } = stamp;
        public Func<IReadOnlyCollection<string>, IReadOnlyDictionary<string, byte[]>> Read { get; } = read;

        /// <summary>
        /// Several places in the order the game looks for a file, or null when there are none. A later one is only read for
        /// the files that the ones before it do not have.
        /// </summary>
        public static PromptSource? FirstOf(params PromptSource?[] places)
        {
            var sources = places.OfType<PromptSource>().ToList();
            return sources.Count == 0 ? null : new PromptSource(string.Join("\n\n", sources.Select(source => source.Stamp)), paths =>
            {
                var files = new Dictionary<string, byte[]>();
                foreach (var source in sources)
                {
                    var missing = paths.Where(path => !files.ContainsKey(path)).ToList();
                    if (missing.Count == 0) break;
                    foreach (var file in source.Read(missing)) files[file.Key] = file.Value;
                }
                return files;
            });
        }

        /// <summary>The game's data folder as loose files, or null when it does not exist.</summary>
        public static PromptSource? FromDataFolder(string data)
        {
            var pictures = new DirectoryInfo(Path.Combine(data, "prein", "ui", "gfx"));
            if (!pictures.Exists) return null;
            var stamps = pictures.EnumerateFiles("*.gnfp").Where(file => file.Name.Contains("_buuton_") || file.Name.Contains("_btn_"))
                .Select(StampOf).OrderBy(text => text, StringComparer.Ordinal);
            return new PromptSource(string.Join("\n", stamps), paths => paths
                .Select(path => (Path: path, File: Path.Combine(data, path.Substring("data/".Length).Replace('/', Path.DirectorySeparatorChar))))
                .Where(item => new FileInfo(item.File) is { Exists: true, Length: FileSize }).ToDictionary(item => item.Path, item => File.ReadAllBytes(item.File)));
        }

        /// <summary>A ZArchive, or null when it does not exist.</summary>
        public static PromptSource? FromArchive(string path)
        {
            var file = new FileInfo(path);
            return !file.Exists ? null : new PromptSource(StampOf(file), paths =>
            {
                using var archive = ZArchiveReader.Open(path);
                return paths.Where(path => archive.Entries.TryGetValue(path, out var entry) && entry is { IsDirectory: false, Size: FileSize }).ToDictionary(entry => entry, entry => archive.ReadEntry(archive.Entries[entry], CancellationToken.None));
            });
        }

        public static string StampOf(FileInfo file) => $"{file.FullName} {file.Length} {file.LastWriteTimeUtc.Ticks}";
    }
}
