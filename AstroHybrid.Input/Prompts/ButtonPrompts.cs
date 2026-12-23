using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AstroHybrid.Input.Prompts
{
    /// <summary>
    /// Writes the table with which the game's button pictures show the bound keys while the player uses the keyboard or the
    /// mouse. It holds each button texture of the player's own game and a version with the key drawn in. Kyty patch 0009
    /// uploads that version in place of the game's. The list of textures is saulob's, from the original port.
    /// </summary>
    public static class ButtonPrompts
    {
        public const string FileName = "prompts.bin";
        public const string PathVariable = "ASTROHYBRID_PROMPTS";

        // Raise it when the pictures change, so that existing tables are built again.
        private const int PictureVersion = 2;

        // The table: this magic number and version, the number of textures, their size, a checksum of the textures, a hash
        // of everything the pictures depend on, then the game's and the keyboard version of each texture. Little-endian.
        private const uint Magic = 0x50424841, FormatVersion = 2;
        private const int ChecksumAt = 16, KeyAt = 24, HeaderSize = 56;

        private const string Folder = "data/prein/ui/gfx/";

        private sealed class Texture(string control, string name, string? round = null)
        {
            public string Control { get; } = control;
            public string Path { get; } = Folder + name + ".gnfp";

            /// <summary>For a shoulder button, the face button in the same style whose round badge it gets.</summary>
            public string? Round { get; } = round == null ? null : Folder + round + ".gnfp";
        }

        private static readonly Texture[] Textures =
        {
            new("Cross", "ui_buuton_ps5_cross"), new("Cross", "nx_ui_btn_shapes_cross"), new("Cross", "nx_ui_btn_shapes_cross_2"),
            new("Cross", "ui_buuton_1"), new("Cross", "ui_buuton_2"), new("Cross", "ui_buuton_3"), new("Cross", "ui_buuton_4"),
            new("Circle", "ui_buuton_ps5_circle"), new("Circle", "nx_ui_btn_shapes_circle"), new("Circle", "nx_ui_btn_shapes_circle_2"),
            new("Square", "ui_buuton_ps5_square"), new("Square", "nx_ui_btn_shapes_square"),
            new("Triangle", "ui_buuton_ps5_triangle"), new("Triangle", "nx_ui_btn_shapes_tri"),
            new("L1", "nx_ui_btn_basic_09", "ui_buuton_ps5_cross"), new("R1", "nx_ui_btn_basic_08", "ui_buuton_ps5_cross"),
            new("L2", "ui_buuton_ps5_l2", "ui_buuton_ps5_cross"), new("L2", "nx_ui_btn_basic_07", "ui_buuton_ps5_cross"),
            new("R2", "ui_buuton_ps5_r2", "ui_buuton_ps5_cross"), new("R2", "nx_ui_btn_basic_06", "ui_buuton_ps5_cross"),
            new("R2", "nx_ui_btn_basic_06_3", "ui_buuton_ps5_cross"), new("R2", "ui_buuton_1_r2", "ui_buuton_1"),
            new("R2", "ui_buuton_2_r2", "ui_buuton_2"), new("R2", "ui_buuton_3_r2", "ui_buuton_3"), new("R2", "ui_buuton_4_r2", "ui_buuton_4"),
        };

        /// <summary>
        /// What each texture shows, or null for a control without a key. Nothing at all when the player turned the prompts off.
        /// </summary>
        /// <param name="layout">The characters of the keyboard layout by scan code.</param>
        public static IReadOnlyList<string?> Labels(IKeyboardMouseSettings settings, IReadOnlyDictionary<int, string> layout)
        {
            if (!settings.ShowKeysInPrompts) return [];
            var bindings = KeyBindings.Effective(settings);
            return Textures.Select(texture => bindings[texture.Control].FirstOrDefault(input => input != null) is { } input ? KeyPicture.Label(input, layout) : null).ToList();
        }

        /// <summary>
        /// Updates the table on another thread, and again when the player changed a key meanwhile. The caller continues on its
        /// own thread, so it can write the key file for the same keys.
        /// </summary>
        /// <param name="labels">Runs on the calling thread.</param>
        public static async Task<bool> UpdateAsync(Func<IReadOnlyList<string?>> labels, Func<PromptSource?> findSource, string runFolder, Action<string> report)
        {
            while (true)
            {
                var current = labels();
                var error = "";
                var updated = await Task.Run(() => TryUpdate(current, findSource, runFolder, out error));
                if (!labels().SequenceEqual(current)) continue;
                if (error.Length > 0) report(error);
                return updated;
            }
        }

        /// <summary>
        /// Makes sure that the folder has a table for these labels, and only builds one when something it depends on changed.
        /// When this fails the game keeps its own pictures, and the error is a sentence that says why.
        /// </summary>
        public static bool TryUpdate(IReadOnlyList<string?> labels, Func<PromptSource?> findSource, string runFolder, out string error)
        {
            var path = Path.Combine(runFolder, FileName);
            error = "";
            byte[]? key = null;
            try
            {
                if (labels.Count == 0)
                {
                    TryDelete(path);
                    return false;
                }
                var source = findSource() ?? throw new FileNotFoundException("The game's data folder was not found.");
                key = Key(labels, source);
                var textures = TexturesIn(path, key) ?? Build(path, key, labels, source.Read(Textures.Select(texture => texture.Path).ToList()));
                if (textures == 0) error = "The game keeps its own button pictures, because its files have none that can show a key.";
                return textures > 0;
            }
            // The game has to start whatever went wrong here.
            catch (Exception exception)
            {
                error = "The game keeps its own button pictures: " + (exception is AggregateException { InnerException: { } inner } ? inner : exception).Message;
                // Another start of the launcher may have finished the same table meanwhile.
                if (key == null || !HasKey(path, key)) TryDelete(path);
                return false;
            }
        }

        /// <summary>
        /// For a change of the keys while the game is not started from here: a start without the launcher must not show the
        /// old ones.
        /// </summary>
        public static void RemoveOutdated(IReadOnlyList<string?> labels, Func<PromptSource?> findSource, string runFolder)
        {
            var path = Path.Combine(runFolder, FileName);
            if (!File.Exists(path)) return;
            try
            {
                if (labels.Count > 0 && findSource() is { } source && HasKey(path, Key(labels, source))) return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
            TryDelete(path);
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        private static byte[] Key(IEnumerable<string?> labels, PromptSource source)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\0", labels.Prepend(source.Stamp).Prepend(PictureVersion.ToString()))));
        }

        private static bool HasKey(string path, byte[] key)
        {
            try
            {
                using var file = File.OpenRead(path);
                return ReadHeader(file) is { } header && header.Skip(KeyAt).SequenceEqual(key);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        // The header of a table with the right format and exactly the size it says, or null.
        private static byte[]? ReadHeader(FileStream file)
        {
            var header = new byte[HeaderSize];
            if (file.Read(header, 0, HeaderSize) != HeaderSize || BitConverter.ToUInt32(header, 0) != Magic || BitConverter.ToUInt32(header, 4) != FormatVersion) return null;
            int count = BitConverter.ToInt32(header, 8), size = BitConverter.ToInt32(header, 12);
            return count >= 0 && count <= Textures.Length && size == ButtonTexture.Size && file.Length == HeaderSize + 2L * count * size ? header : null;
        }

        // How many textures a whole and current table has, or null when it has to be built.
        private static int? TexturesIn(string path, byte[] key)
        {
            if (!File.Exists(path)) return null;
            using var file = File.OpenRead(path);
            if (ReadHeader(file) is not { } header || !header.Skip(KeyAt).SequenceEqual(key)) return null;
            using var memory = new MemoryStream((int)file.Length);
            memory.Write(header, 0, HeaderSize);
            file.CopyTo(memory);
            return BitConverter.ToUInt64(header, ChecksumAt) == Checksum(memory.ToArray()) ? BitConverter.ToInt32(header, 8) : null;
        }

        private static int Build(string path, byte[] key, IReadOnlyList<string?> labels, IReadOnlyDictionary<string, byte[]> files)
        {
            byte[]? Pixels(string? file)
            {
                if (file == null || !files.TryGetValue(file, out var bytes) || bytes.Length != PromptSource.FileSize) return null;
                return bytes.Skip(bytes.Length - ButtonTexture.Size).ToArray();
            }
            var pairs = Textures.Zip(labels, (texture, label) => (Texture: texture, Label: label)).AsParallel().AsOrdered().Select(item =>
            {
                var game = Pixels(item.Texture.Path);
                var round = Pixels(item.Texture.Round);
                return game == null || item.Label == null || item.Texture.Round != null && round == null
                    ? null : new[] { game, ButtonTexture.WithKey(game, item.Label, round) };
            }).Where(pair => pair != null).ToList();

            using var memory = new MemoryStream();
            using var writer = new BinaryWriter(memory);
            writer.Write(Magic);
            writer.Write(FormatVersion);
            writer.Write(pairs.Count);
            writer.Write(ButtonTexture.Size);
            writer.Write(0UL);
            writer.Write(key);
            foreach (var texture in pairs.SelectMany(pair => pair!)) writer.Write(texture);
            var table = memory.ToArray();
            BitConverter.GetBytes(Checksum(table)).CopyTo(table, ChecksumAt);

            Replace(path, table);
            return pairs.Count;
        }

        // A game that starts meanwhile never sees half a table, and neither does a second launcher that writes one too.
        private static void Replace(string path, byte[] table)
        {
            const int attempts = 5;
            var partial = $"{path}.{Guid.NewGuid():N}.new";
            try
            {
                File.WriteAllBytes(partial, table);
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        if (File.Exists(path)) File.Replace(partial, path, null);
                        else File.Move(partial, path);
                        return;
                    }
                    // The other launcher created, replaced or removed the table between the two calls.
                    catch (IOException) when (attempt < attempts)
                    {
                        Thread.Sleep(20);
                    }
                }
            }
            finally
            {
                TryDelete(partial);
            }
        }

        // FNV-1a.
        private static ulong Checksum(byte[] table)
        {
            var hash = 0xcbf29ce484222325;
            for (var i = HeaderSize; i < table.Length; i++) hash = unchecked((hash ^ table[i]) * 0x100000001b3);
            return hash;
        }
    }
}
