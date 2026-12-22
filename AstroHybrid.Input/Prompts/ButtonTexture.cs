using System;
using System.Collections.Generic;
using System.Linq;

namespace AstroHybrid.Input.Prompts
{
    /// <summary>
    /// One of the game's button textures: 64 KB of BC7 in the console's 64 KB tiles. Seen as one image of 256 by 256, it
    /// holds the 128 by 128 picture and its smaller mip levels next to each other. The layout, the badges and the change
    /// from shoulder buttons to round badges follow saulob's and Mücahit Püren's work in the original port.
    /// </summary>
    internal static class ButtonTexture
    {
        public const int Size = 0x10000;
        public const int Side = 256;
        private const int Blocks = Side / 4;
        private const int BlockSize = 16;

        // The 3 largest mip levels. On the others a symbol is a few pixels.
        private const int DrawnLevels = 3;
        private const int Opaque = 200;
        private const int SmallBadge = 28;

        // The part of a round badge's radius that every symbol reaches into and the rim does not.
        private const double Middle = 0.7;

        private sealed class Badge(int left, int top, int right, int bottom)
        {
            public int Left { get; } = left;
            public int Top { get; } = top;
            public int Right { get; } = right;
            public int Bottom { get; } = bottom;
            public int Width => Right - Left + 1;
            public int Height => Bottom - Top + 1;
            public bool Contains(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
            public int Offset(int i) => At(Left + i % Width, Top + i / Width);
            public double X(int i) => (i % Width + 0.5) / Width * 2 - 1;
            public double Y(int i) => (i / Width + 0.5) / Height * 2 - 1;
            public double Radius(int i) => Math.Sqrt(X(i) * X(i) + Y(i) * Y(i));
            public IEnumerable<int> Disc(double radius) => Enumerable.Range(0, Width * Height).Where(i => Radius(i) < radius);
        }

        /// <summary>
        /// The colours of a round badge, measured on the largest level. On a small one the symbol covers so much of the
        /// face that the two cannot be told apart.
        /// </summary>
        private sealed class Look
        {
            // Each channel of the face as a + b * x + c * y, because most badges are lighter at the top.
            private readonly double[][] _face = new double[4][];

            public byte[] Symbol { get; private set; } = [];

            /// <summary>How much the symbol differs from the face.</summary>
            public double Contrast { get; private set; }

            public byte Face(Badge badge, int i, int channel) =>
                ToByte(_face[channel][0] + _face[channel][1] * badge.X(i) + _face[channel][2] * badge.Y(i));

            public int Difference(byte[] pixels, Badge badge, int i) =>
                Enumerable.Range(0, 3).Sum(channel => Math.Abs(pixels[badge.Offset(i) + channel] - Face(badge, i, channel)));

            public static Look Of(byte[] pixels, Badge badge)
            {
                const double core = 0.8;
                var look = new Look();
                var disc = badge.Disc(Middle).ToArray();
                for (var channel = 0; channel < 4; channel++) look._face[channel] = Fit(pixels, badge, disc, channel);
                var differences = disc.Select(i => look.Difference(pixels, badge, i)).ToArray();
                look.Contrast = differences.OrderBy(difference => difference).ElementAt(disc.Length * 98 / 100);
                look.Symbol = Median(pixels, disc.Where((_, index) => differences[index] >= core * look.Contrast).Select(badge.Offset));
                return look;
            }

            // The plane with the smallest sum of absolute errors, which the symbol cannot pull away from the face. Each round
            // is a least squares fit that counts a pixel less the further it was from the plane before.
            private static double[] Fit(byte[] pixels, Badge badge, int[] disc, int channel)
            {
                const int rounds = 30;
                var plane = new double[3];
                var weights = Enumerable.Repeat(1.0, disc.Length).ToArray();
                for (var round = 0; round < rounds; round++)
                {
                    double n = 0, x = 0, y = 0, xx = 0, xy = 0, yy = 0, v = 0, xv = 0, yv = 0;
                    for (var index = 0; index < disc.Length; index++)
                    {
                        double w = weights[index], px = badge.X(disc[index]), py = badge.Y(disc[index]), value = pixels[badge.Offset(disc[index]) + channel];
                        n += w;
                        x += w * px;
                        y += w * py;
                        xx += w * px * px;
                        xy += w * px * py;
                        yy += w * py * py;
                        v += w * value;
                        xv += w * px * value;
                        yv += w * py * value;
                    }
                    double cxx = xx - x * x / n, cxy = xy - x * y / n, cyy = yy - y * y / n, cxv = xv - x * v / n, cyv = yv - y * v / n;
                    var determinant = cxx * cyy - cxy * cxy;
                    plane[1] = (cxv * cyy - cyv * cxy) / determinant;
                    plane[2] = (cyv * cxx - cxv * cxy) / determinant;
                    plane[0] = (v - plane[1] * x - plane[2] * y) / n;
                    for (var index = 0; index < disc.Length; index++)
                    {
                        var i = disc[index];
                        weights[index] = 1 / Math.Max(1, Math.Abs(pixels[badge.Offset(i) + channel] - plane[0] - plane[1] * badge.X(i) - plane[2] * badge.Y(i)));
                    }
                }
                return plane;
            }
        }

        /// <summary>
        /// The texture with the label in place of the PlayStation symbol. A shoulder button takes the round badge of
        /// <paramref name="round"/>, a face button in the same style, because a word does not fit in its own shape.
        /// </summary>
        public static byte[] WithKey(byte[] tiled, string label, byte[]? round)
        {
            var blocks = Untile(tiled);
            var original = Decode(blocks);
            var pixels = (byte[])original.Clone();
            if (round == null)
            {
                var badges = FindBadges(pixels);
                if (badges.Count == 0) return tiled;
                var look = Look.Of(pixels, badges[0]);
                foreach (var badge in badges)
                {
                    EraseSymbol(pixels, badge, look);
                    DrawLabel(pixels, badge, label, look.Symbol);
                }
            }
            else
            {
                var template = Decode(Untile(round));
                var source = FindBadges(template).FirstOrDefault();
                if (source == null) return tiled;
                var look = Look.Of(template, source);
                EraseSymbol(template, source, look);
                foreach (var badge in FindBadges(pixels)) DrawLabel(pixels, ReplaceBadge(pixels, badge, template, source), label, look.Symbol);
            }
            EncodeChanges(blocks, original, pixels);
            return Tile(blocks);
        }

        // The place of a 4 by 4 block in a 64 KB tile.
        private static int TiledOffset(int x, int y) =>
            (x << 6 & 0xC0) ^ (x << 7 & 0x200) ^ (x << 8 & 0x800) ^ (x << 9 & 0x2000) ^ (x << 10 & 0x8000) ^
            (y << 4 & 0x30) ^ (y << 6 & 0x100) ^ (y << 7 & 0x400) ^ (y << 8 & 0x1000) ^ (y << 9 & 0x4000);

        public static byte[] Untile(byte[] tiled)
        {
            var blocks = new byte[Size];
            for (var i = 0; i < Blocks * Blocks; i++) Buffer.BlockCopy(tiled, TiledOffset(i % Blocks, i / Blocks), blocks, i * BlockSize, BlockSize);
            return blocks;
        }

        public static byte[] Tile(byte[] blocks)
        {
            var tiled = new byte[Size];
            for (var i = 0; i < Blocks * Blocks; i++) Buffer.BlockCopy(blocks, i * BlockSize, tiled, TiledOffset(i % Blocks, i / Blocks), BlockSize);
            return tiled;
        }

        /// <summary>RGBA bytes, row by row.</summary>
        public static byte[] Decode(byte[] blocks)
        {
            var pixels = new byte[Side * Side * 4];
            var block = new byte[64];
            for (var i = 0; i < Blocks * Blocks; i++)
            {
                Bc7.DecodeBlock(blocks, i * BlockSize, block);
                for (var row = 0; row < 4; row++) Buffer.BlockCopy(block, row * 16, pixels, PixelRow(i, row), 16);
            }
            return pixels;
        }

        // The other blocks keep the game's own encoding.
        private static void EncodeChanges(byte[] blocks, byte[] before, byte[] after)
        {
            var block = new byte[64];
            for (var i = 0; i < Blocks * Blocks; i++)
            {
                var changed = false;
                for (var row = 0; row < 4; row++)
                {
                    var at = PixelRow(i, row);
                    Buffer.BlockCopy(after, at, block, row * 16, 16);
                    for (var j = 0; j < 16; j++) changed |= before[at + j] != after[at + j];
                }
                if (changed) Bc7.EncodeBlockMode6(block, blocks, i * BlockSize);
            }
        }

        private static int PixelRow(int block, int row) => ((block / Blocks * 4 + row) * Side + block % Blocks * 4) * 4;

        private static int At(int x, int y) => (y * Side + x) * 4;

        // The opaque shapes, one per mip level, largest first.
        private static List<Badge> FindBadges(byte[] pixels)
        {
            const int smallestArea = 80;
            var seen = new bool[Side * Side];
            var shapes = new List<(int Area, Badge Badge)>();
            var open = new Stack<(int X, int Y)>();
            for (var start = 0; start < seen.Length; start++)
            {
                int left = Side, top = Side, right = 0, bottom = 0, area = 0;
                void Visit(int x, int y)
                {
                    if (x < 0 || y < 0 || x >= Side || y >= Side || seen[y * Side + x] || pixels[At(x, y) + 3] <= Opaque) return;
                    seen[y * Side + x] = true;
                    open.Push((x, y));
                }
                Visit(start % Side, start / Side);
                while (open.Count > 0)
                {
                    var (x, y) = open.Pop();
                    area++;
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                    Visit(x + 1, y);
                    Visit(x - 1, y);
                    Visit(x, y + 1);
                    Visit(x, y - 1);
                }
                if (area >= smallestArea) shapes.Add((area, new Badge(left, top, right, bottom)));
            }
            var badges = new List<Badge>();
            foreach (var (_, badge) in shapes.OrderByDescending(shape => shape.Area))
            {
                if (badges.Count == DrawnLevels) break;
                if (!badges.Any(other => other.Contains((badge.Left + badge.Right) / 2, (badge.Top + badge.Bottom) / 2))) badges.Add(badge);
            }
            return badges;
        }

        // Replaces the symbol of a round badge with the colours around it. The symbol is every part that differs from the
        // badge's face and reaches into its middle.
        private static void EraseSymbol(byte[] pixels, Badge badge, Look look)
        {
            const double differs = 0.3;
            int width = badge.Width, height = badge.Height;
            bool Differs(int i) => look.Difference(pixels, badge, i) > differs * look.Contrast;

            var symbol = new bool[width * height];
            var open = new Stack<int>(badge.Disc(Middle).Where(Differs));
            while (open.Count > 0)
            {
                var i = open.Pop();
                if (symbol[i] || badge.Radius(i) >= 1 || !Differs(i)) continue;
                symbol[i] = true;
                if (i % width > 0) open.Push(i - 1);
                if (i % width < width - 1) open.Push(i + 1);
                if (i >= width) open.Push(i - width);
                if (i < symbol.Length - width) open.Push(i + width);
            }

            // With the symbol's soft edge and shadow.
            var margin = Math.Max(1, width / 18);
            var erased = Enumerable.Range(0, symbol.Length).Where(i =>
            {
                int left = badge.Left + i % width, top = badge.Top + i / width;
                if (badge.Radius(i) >= 0.98 || left == 0 || top == 0 || left == Side - 1 || top == Side - 1) return false;
                for (var y = Math.Max(0, i / width - margin); y <= Math.Min(height - 1, i / width + margin); y++)
                    for (var x = Math.Max(0, i % width - margin); x <= Math.Min(width - 1, i % width + margin); x++)
                        if (symbol[y * width + x]) return true;
                return false;
            }).ToArray();
            FillFromAround(pixels, badge, erased, look);
        }

        // Gives every pixel the average of its 4 neighbours until the colours around the area have spread over it.
        private static void FillFromAround(byte[] pixels, Badge badge, int[] area, Look look)
        {
            const int rounds = 200;
            const double overshoot = 1.8;
            var offsets = area.Select(badge.Offset).ToArray();
            for (var channel = 0; channel < 4; channel++)
            {
                var values = Enumerable.Range(0, Side * Side).Select(i => (double)pixels[i * 4 + channel]).ToArray();
                foreach (var i in area) values[badge.Offset(i) / 4] = look.Face(badge, i, channel);
                for (var round = 0; round < rounds; round++)
                {
                    foreach (var offset in offsets)
                    {
                        var i = offset / 4;
                        values[i] += overshoot * ((values[i - 1] + values[i + 1] + values[i - Side] + values[i + Side]) / 4 - values[i]);
                    }
                }
                foreach (var offset in offsets) pixels[offset + channel] = ToByte(values[offset / 4]);
            }
        }

        private static byte[] Median(byte[] pixels, IEnumerable<int> offsets)
        {
            var all = offsets.ToList();
            return Enumerable.Range(0, 4).Select(channel => all.Select(offset => pixels[offset + channel]).OrderBy(value => value).ElementAt(all.Count / 2)).ToArray();
        }

        // Puts a copy of a round badge, with its soft shadow, where a shoulder button was.
        private static Badge ReplaceBadge(byte[] pixels, Badge old, byte[] template, Badge source)
        {
            const double shadow = 0.16;
            var margin = (int)Math.Round(Math.Max(old.Width, old.Height) * shadow) + 1;
            for (var y = Math.Max(0, old.Top - margin); y <= Math.Min(Side - 1, old.Bottom + margin); y++)
                for (var x = Math.Max(0, old.Left - margin); x <= Math.Min(Side - 1, old.Right + margin); x++)
                    Array.Clear(pixels, At(x, y), 4);

            var size = Math.Min(old.Width, old.Height);
            var badge = new Badge(old.Left + (old.Width - size) / 2, old.Top + (old.Height - size) / 2,
                old.Left + (old.Width - size) / 2 + size - 1, old.Top + (old.Height - size) / 2 + size - 1);
            var scale = (double)source.Width / size;
            margin = (int)Math.Round(size * shadow);
            for (var y = Math.Max(0, badge.Top - margin); y <= Math.Min(Side - 1, badge.Bottom + margin); y++)
                for (var x = Math.Max(0, badge.Left - margin); x <= Math.Min(Side - 1, badge.Right + margin); x++)
                    Sample(template, source.Left + (x - badge.Left + 0.5) * scale, source.Top + (y - badge.Top + 0.5) * scale, Math.Max(1, scale), pixels, At(x, y));
            return badge;
        }

        // One resized pixel. The colours count by their opacity, so transparent surroundings do not darken the rim.
        private static void Sample(byte[] source, double centerX, double centerY, double reach, byte[] target, int offset)
        {
            double weights = 0, opacity = 0;
            var color = new double[3];
            for (var y = (int)Math.Floor(centerY - reach); y <= centerY + reach; y++)
            {
                for (var x = (int)Math.Floor(centerX - reach); x <= centerX + reach; x++)
                {
                    var weight = Math.Max(0, 1 - Math.Abs(x + 0.5 - centerX) / reach) * Math.Max(0, 1 - Math.Abs(y + 0.5 - centerY) / reach);
                    weights += weight;
                    if (weight == 0 || x < 0 || y < 0 || x >= Side || y >= Side) continue;
                    var alpha = weight * source[At(x, y) + 3];
                    opacity += alpha;
                    for (var channel = 0; channel < 3; channel++) color[channel] += alpha * source[At(x, y) + channel];
                }
            }
            if (opacity <= 0) return;
            for (var channel = 0; channel < 3; channel++) target[offset + channel] = ToByte(color[channel] / opacity);
            target[offset + 3] = ToByte(opacity / weights);
        }

        private static void DrawLabel(byte[] pixels, Badge badge, string label, byte[] color)
        {
            var size = Math.Min(badge.Width, badge.Height);
            int left = badge.Left + (badge.Width - size) / 2, top = badge.Top + (badge.Height - size) / 2;
            var picture = KeyPicture.Draw(size < SmallBadge ? KeyPicture.Short(label) : label, size);
            for (var i = 0; i < picture.Length; i++)
            {
                var offset = At(left + i % size, top + i / size);
                var share = picture[i] / 255.0;
                for (var channel = 0; channel < 3; channel++)
                    pixels[offset + channel] = ToByte(pixels[offset + channel] * (1 - share) + color[channel] * share);
            }
        }

        private static byte ToByte(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value)));
    }
}
