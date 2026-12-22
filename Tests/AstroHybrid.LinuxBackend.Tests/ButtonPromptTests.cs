using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstroHybrid.App.Tests;
using AstroHybrid.Input;
using AstroHybrid.Input.Prompts;

/// <summary>Both launchers' tests run these. The textures are drawn here, in the format and the size of the game's.</summary>
internal static class ButtonPromptTests
{
    private const string Folder = "data/prein/ui/gfx/";
    private static readonly IReadOnlyDictionary<int, string> UsLayout = new Dictionary<int, string>();

    private sealed class Settings : IKeyboardMouseSettings
    {
        public Dictionary<string, string?[]>? KeyBindings { get; set; }
        public double? MouseSensitivity { get; set; }
        public bool MouseInvertY { get; set; }
    }

    public static void Check()
    {
        CheckFormat();
        CheckLabels();
        CheckPictures();
        CheckTable();
    }

    private static void CheckFormat()
    {
        var bytes = new byte[ButtonTexture.Size];
        new Random(7).NextBytes(bytes);
        Require(ButtonTexture.Tile(ButtonTexture.Untile(bytes)).SequenceEqual(bytes), "Tiling lost blocks");

        var gradient = Enumerable.Range(0, 64).Select(i => (byte)(new[] { 20, 60, 140, 255 }[i % 4] + new[] { 15, 12, 7, -8 }[i % 4] * (i / 4))).ToArray();
        var block = new byte[16];
        var decoded = new byte[64];
        Bc7.EncodeBlockMode6(gradient, block, 0);
        Bc7.DecodeBlock(block, 0, decoded);
        Require((block[0] & 0x7F) == 0x40 && gradient.Zip(decoded, (a, b) => Math.Abs(a - b)).Max() <= 6, "BC7 encoding changed the colours");
    }

    private static void CheckLabels()
    {
        var layout = new Dictionary<int, string> { [0x1A] = "Ő", [0x21] = "Ф", [0x2C] = "Y" };
        foreach (var (input, label) in new[]
        {
            ("Space", "Space"), ("Left Ctrl", "Left\nCtrl"), ("Backspace", "Back\nspace"), ("Return", "Enter"), ("Escape", "Esc"), ("PageDown", "Page\nDown"),
            ("Keypad 7", "Num\n7"), ("Up", "↑"), ("[", "Ő"), ("F", "F"), ("Z", "Y"), ("Mouse:Left", "Mouse:Left"),
        })
            Require(KeyPicture.Label(input, layout) == label, $"Wrong label for {input}: {KeyPicture.Label(input, layout)}");

        const int size = 64;
        var pictures = new HashSet<string>();
        foreach (var input in PhysicalKeys.NamesByScanCode.Values.Where(PhysicalKeys.CanBind).Concat(new[] { "Mouse:Left", "Mouse:Right", "Mouse:Middle", "Mouse:X1", "Mouse:X2" }))
        {
            var picture = KeyPicture.Draw(KeyPicture.Label(input, UsLayout), size);
            Require(pictures.Add(Convert.ToBase64String(picture)), $"{input} looks like another key");
            Require(picture.Sum(coverage => coverage) > 40 * 255, $"{input} is hard to see");
            for (var i = 0; i < picture.Length; i++)
            {
                double x = i % size + 0.5 - size / 2, y = i / size + 0.5 - size / 2;
                Require(picture[i] == 0 || Math.Sqrt(x * x + y * y) < 0.8 * size / 2, $"{input} reaches the rim of the badge");
            }
        }
    }

    private static void CheckPictures()
    {
        byte[] blue = { 20, 80, 190 }, black = { 12, 12, 12 }, white = { 255, 255, 255 };
        var cross = Texture(blue, blue, white, round: true);
        var withKey = ButtonTexture.WithKey(cross, "I", null);
        byte[] before = Pixels(cross), after = Pixels(withKey);
        foreach (var (x, y, radius) in Badges)
        {
            var arm = (int)(radius * 0.45);
            Require(Near(before, x + arm, y + arm, white), "The test texture has no symbol");
            foreach (var (dx, dy) in new[] { (arm, arm), (-arm, arm), (arm, -arm), (-arm, -arm) })
                Require(Near(after, x + dx, y + dy, blue), "The symbol was not erased");
            Require(Near(after, x, y, white), "The key was not drawn");
            Require(Near(after, x, y - radius, white) && PixelAt(after, x, y - (int)(radius * 1.3))[3] == 0, "The rim or its surroundings changed");
        }
        // A light top, a dark bottom and a white rim: neither may be taken for the symbol.
        byte[] light = { 90, 220, 170 }, dark = { 10, 120, 80 };
        after = Pixels(ButtonTexture.WithKey(Texture(light, dark, white, round: true), "I", null));
        foreach (var (x, y, radius) in Badges)
            Require(Near(after, x, y, white) && Near(after, x, y - radius, white) && Near(after, x + radius / 5, y - radius * 3 / 4, light) &&
                Near(after, x + radius / 5, y + radius * 3 / 4, dark), "A badge with a gradient was damaged");
        var same = Enumerable.Range(0, ButtonTexture.Size / 16).Count(block => Enumerable.Range(block * 16, 16).All(i => cross[i] == withKey[i]));
        Require(same > 3000, "Blocks without a change were encoded again");

        var shoulder = Texture(black, black, white, round: false);
        after = Pixels(ButtonTexture.WithKey(shoulder, "I", cross));
        var (centerX, centerY, size) = Badges[0];
        Require(Near(after, centerX - size / 2, centerY, blue) && PixelAt(after, centerX - size + 3, centerY - size + 3)[3] == 0, "A shoulder button did not become a round badge");

        var empty = new byte[ButtonTexture.Size];
        Require(ButtonTexture.WithKey(empty, "I", null).SequenceEqual(empty) && ButtonTexture.WithKey(cross, "I", empty).SequenceEqual(cross),
            "A texture without a badge was changed");
    }

    private static void CheckTable()
    {
        var root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Gombképek-" + Guid.NewGuid().ToString("N"));
        var game = Path.Combine(root, "game", "data");
        var run = Path.Combine(root, "run");
        var table = Path.Combine(run, ButtonPrompts.FileName);
        Directory.CreateDirectory(run);
        try
        {
            var files = GameFiles();
            foreach (var file in files)
            {
                var path = Path.Combine(root, "game", file.Key.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, file.Value);
            }
            var settings = new Settings();
            var reads = 0;
            PromptSource Counted(PromptSource source) => new(source.Stamp, paths =>
            {
                reads++;
                return source.Read(paths);
            });
            bool Update(IReadOnlyDictionary<int, string>? layout = null) =>
                ButtonPrompts.TryUpdate(settings, layout ?? UsLayout, () => Counted(PromptSource.FromDataFolder(game)!), run, out _);

            Require(Update(), "No table was written");
            var first = File.ReadAllBytes(table);
            Require(first.Length == 56 + 3 * 2 * ButtonTexture.Size && BitConverter.ToInt32(first, 8) == 3, "The table has the wrong size");
            var cross = files[Folder + "ui_buuton_ps5_cross.gnfp"].Skip(0x10000).ToArray();
            Require(first.Skip(56).Take(cross.Length).SequenceEqual(cross), "The game's version is not in the table");
            Require(first.Skip(56 + cross.Length).Take(cross.Length).SequenceEqual(ButtonTexture.WithKey(cross, "Space", null)), "The keyboard version is not in the table");

            settings.MouseSensitivity = 3;
            Require(Update() && reads == 1, "The table was built again without a reason");
            Require(Update(new Dictionary<int, string> { [0x12] = "É" }) && reads == 2, "Another keyboard layout kept the old labels");
            Require(Update() && reads == 3 && File.ReadAllBytes(table).SequenceEqual(first), "The same keys gave another table");

            var damaged = (byte[])first.Clone();
            damaged[100000] ^= 1;
            File.WriteAllBytes(table, damaged);
            Require(Update() && File.ReadAllBytes(table).SequenceEqual(first), "A damaged table was kept");
            File.WriteAllBytes(table, first.Take(5000).ToArray());
            Require(Update() && File.ReadAllBytes(table).SequenceEqual(first), "A truncated table was kept");
            var source = Path.Combine(game, "prein", "ui", "gfx", "ui_buuton_ps5_cross.gnfp");
            File.SetLastWriteTimeUtc(source, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            reads = 0;
            Require(Update() && reads == 1, "Changed game files kept the old table");

            void RemoveOutdated() => ButtonPrompts.RemoveOutdated(settings, UsLayout, () => PromptSource.FromDataFolder(game), run);
            RemoveOutdated();
            Require(File.Exists(table), "A current table was removed");
            KeyBindings.Assign(settings, "Cross", 0, null);
            KeyBindings.Assign(settings, "Cross", 1, null);
            RemoveOutdated();
            Require(!File.Exists(table), "A table with old keys stayed");
            Require(Update() && BitConverter.ToInt32(File.ReadAllBytes(table), 8) == 2, "A control without a key did not keep the game's button");

            var archive = PromptSource.FromArchive(ZArchiveFixture.Create(root, files))!;
            Require(archive.Read(files.Keys.Append(Folder + "missing.gnfp").ToList()).OrderBy(file => file.Key).Select(file => file.Value.Length)
                .SequenceEqual(files.OrderBy(file => file.Key).Select(file => file.Value.Length)), "The textures were not read from the archive");

            foreach (var broken in new Func<PromptSource?>[] { () => null, () => new("", _ => throw new InvalidDataException("damaged")) })
            {
                Require(!ButtonPrompts.TryUpdate(settings, UsLayout, broken, run, out var error) && error.Length > 0 && !File.Exists(table), "A failure left a table");
                File.WriteAllBytes(table, first);
            }
            Require(!ButtonPrompts.TryUpdate(settings, UsLayout, () => new("", _ => new Dictionary<string, byte[]>()), run, out _), "A game without the textures got a table");
            Require(Directory.GetFiles(Path.GetDirectoryName(source)!).Length == files.Count && Directory.GetFiles(run).Length == 1, "Files were left behind");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A face button, a second one for Circle and a shoulder button.</summary>
    internal static Dictionary<string, byte[]> GameFiles()
    {
        byte[] black = { 12, 12, 12 }, white = { 255, 255, 255 }, light = { 230, 60, 60 }, dark = { 120, 0, 0 };
        return new()
        {
            [Folder + "ui_buuton_ps5_cross.gnfp"] = new byte[0x10000].Concat(Texture(black, black, white, round: true)).ToArray(),
            [Folder + "nx_ui_btn_shapes_circle.gnfp"] = new byte[0x10000].Concat(Texture(light, dark, white, round: true)).ToArray(),
            [Folder + "ui_buuton_ps5_r2.gnfp"] = new byte[0x10000].Concat(Texture(black, black, white, round: false)).ToArray(),
        };
    }

    // The centre and the radius on the 3 largest mip levels.
    internal static readonly (int X, int Y, int Radius)[] Badges = { (192, 64, 40), (32, 160, 20), (80, 16, 10) };

    /// <summary>A badge with a rim and a cross on a colour that goes from top to bottom, or the square shape of a shoulder button.</summary>
    internal static byte[] Texture(byte[] top, byte[] bottom, byte[] symbol, bool round)
    {
        var pixels = new byte[ButtonTexture.Side * ButtonTexture.Side * 4];
        foreach (var (centerX, centerY, radius) in Badges)
        {
            for (var y = centerY - radius; y < centerY + radius; y++)
            {
                for (var x = centerX - radius; x < centerX + radius; x++)
                {
                    double dx = (x + 0.5 - centerX) / radius, dy = (y + 0.5 - centerY) / radius;
                    var distance = round ? Math.Sqrt(dx * dx + dy * dy) : Math.Max(Math.Abs(dx), Math.Abs(dy));
                    if (distance > 1) continue;
                    var inSymbol = Math.Abs(Math.Abs(dx) - Math.Abs(dy)) < 0.16 && Math.Abs(dx) < 0.5;
                    for (var channel = 0; channel < 3; channel++)
                    {
                        var face = (byte)(top[channel] + (bottom[channel] - top[channel]) * (dy + 1) / 2);
                        pixels[(y * ButtonTexture.Side + x) * 4 + channel] = inSymbol || distance > 0.9 ? symbol[channel] : face;
                    }
                    pixels[(y * ButtonTexture.Side + x) * 4 + 3] = 255;
                }
            }
        }
        var blocks = new byte[ButtonTexture.Size];
        var block = new byte[64];
        for (var i = 0; i < blocks.Length / 16; i++)
        {
            for (var row = 0; row < 4; row++) Buffer.BlockCopy(pixels, ((i / 64 * 4 + row) * ButtonTexture.Side + i % 64 * 4) * 4, block, row * 16, 16);
            Bc7.EncodeBlockMode6(block, blocks, i * 16);
        }
        return ButtonTexture.Tile(blocks);
    }

    private static byte[] Pixels(byte[] tiled) => ButtonTexture.Decode(ButtonTexture.Untile(tiled));

    private static byte[] PixelAt(byte[] pixels, int x, int y) => pixels.Skip((y * ButtonTexture.Side + x) * 4).Take(4).ToArray();

    private static bool Near(byte[] pixels, int x, int y, byte[] color) => PixelAt(pixels, x, y).Take(3).Zip(color, (a, b) => Math.Abs(a - b)).Max() < 60;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
