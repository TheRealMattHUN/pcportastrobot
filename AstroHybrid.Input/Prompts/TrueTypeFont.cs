using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AstroHybrid.Input.Prompts
{
    internal readonly struct Point(double x, double y)
    {
        public double X { get; } = x;
        public double Y { get; } = y;
    }

    /// <summary>
    /// Reads glyph outlines from the TrueType font both launchers carry. The WPF and the Avalonia launcher have no text
    /// renderer in common, and this one draws the same pictures on both without a window.
    /// </summary>
    internal sealed class TrueTypeFont
    {
        private const int CurveSteps = 6;

        private readonly byte[] _data;
        private readonly Dictionary<string, int> _tables;
        private readonly Dictionary<int, int> _glyphs;
        private readonly int _advances;
        private readonly bool _longOffsets;

        public double CapHeight { get; }

        public static TrueTypeFont SelawikBold { get; } = Load();

        private static TrueTypeFont Load()
        {
            using var stream = typeof(TrueTypeFont).Assembly.GetManifestResourceStream("selawkb.ttf")
                ?? throw new InvalidOperationException("The font of the button prompts is missing from the launcher.");
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return new TrueTypeFont(copy.ToArray());
        }

        private TrueTypeFont(byte[] data)
        {
            _data = data;
            _tables = Enumerable.Range(0, U16(4)).Select(i => 12 + 16 * i)
                .ToDictionary(entry => System.Text.Encoding.ASCII.GetString(data, entry, 4), entry => (int)U32(entry + 8));
            _advances = U16(_tables["hhea"] + 34);
            _longOffsets = U16(_tables["head"] + 50) != 0;
            _glyphs = ReadCharacters();
            CapHeight = Outline('H', out _).SelectMany(contour => contour).Max(point => point.Y);
        }

        public bool Has(char character) => _glyphs.ContainsKey(character);

        /// <summary>The closed contours of a character in font units, with the y axis up.</summary>
        public List<Point[]> Outline(char character, out int advance)
        {
            var glyph = _glyphs[character];
            advance = U16(_tables["hmtx"] + 4 * Math.Min(glyph, _advances - 1));
            var contours = new List<Point[]>();
            AddGlyph(glyph, contours);
            return contours;
        }

        // Format 4 of the Unicode character map.
        private Dictionary<int, int> ReadCharacters()
        {
            var cmap = _tables["cmap"];
            var map = cmap + (int)Enumerable.Range(0, U16(cmap + 2)).Select(i => cmap + 4 + 8 * i)
                .Where(entry => U16(entry) == 3 && U16(entry + 2) == 1).Select(entry => U32(entry + 4)).First();
            var segments = U16(map + 6) / 2;
            int ends = map + 14, starts = ends + 2 * segments + 2, deltas = starts + 2 * segments, offsets = deltas + 2 * segments;
            var glyphs = new Dictionary<int, int>();
            for (var segment = 0; segment < segments; segment++)
            {
                int start = U16(starts + 2 * segment), end = U16(ends + 2 * segment), delta = U16(deltas + 2 * segment);
                var offsetAt = offsets + 2 * segment;
                for (var character = start; character <= end && character != 0xFFFF; character++)
                {
                    var glyph = character;
                    if (U16(offsetAt) != 0) glyph = U16(offsetAt + U16(offsetAt) + 2 * (character - start));
                    if (glyph != 0 && ((glyph + delta) & 0xFFFF) is not 0 and var mapped) glyphs[character] = mapped;
                }
            }
            return glyphs;
        }

        private void AddGlyph(int glyph, List<Point[]> contours)
        {
            int loca = _tables["loca"], glyf = _tables["glyf"];
            var start = _longOffsets ? (int)U32(loca + 4 * glyph) : 2 * U16(loca + 2 * glyph);
            var end = _longOffsets ? (int)U32(loca + 4 * glyph + 4) : 2 * U16(loca + 2 * glyph + 2);
            if (start == end) return;
            var at = glyf + start;
            var count = S16(at);
            if (count >= 0) AddSimpleGlyph(at + 10, count, contours);
            else AddCompositeGlyph(at + 10, contours);
        }

        private void AddSimpleGlyph(int at, int count, List<Point[]> contours)
        {
            const int onCurve = 1, xShort = 2, yShort = 4, repeat = 8, xSame = 16, ySame = 32;
            var ends = Enumerable.Range(0, count).Select(i => U16(at + 2 * i)).ToArray();
            at += 2 * count;
            at += 2 + U16(at);
            var flags = new List<byte>();
            while (flags.Count <= ends[count - 1])
            {
                var flag = _data[at++];
                flags.Add(flag);
                if ((flag & repeat) != 0) flags.AddRange(Enumerable.Repeat(flag, _data[at++]));
            }
            int[] ReadAxis(int shortBit, int sameBit)
            {
                var value = 0;
                return flags.Select(flag =>
                {
                    if ((flag & shortBit) != 0) value += (flag & sameBit) != 0 ? _data[at++] : -_data[at++];
                    else if ((flag & sameBit) == 0)
                    {
                        value += S16(at);
                        at += 2;
                    }
                    return value;
                }).ToArray();
            }
            var xs = ReadAxis(xShort, xSame);
            var ys = ReadAxis(yShort, ySame);
            var first = 0;
            foreach (var last in ends)
            {
                contours.Add(Flatten(Enumerable.Range(first, last - first + 1)
                    .Select(i => (new Point(xs[i], ys[i]), (flags[i] & onCurve) != 0)).ToArray()));
                first = last + 1;
            }
        }

        // Characters made of others, such as a letter with an accent. Each part has its own place and may be scaled or mirrored.
        private void AddCompositeGlyph(int at, List<Point[]> contours)
        {
            const int words = 1, offsets = 2, scale = 8, more = 32, scaleXY = 64, matrix = 128;
            int flags;
            do
            {
                flags = U16(at);
                var part = new List<Point[]>();
                AddGlyph(U16(at + 2), part);
                at += 4;
                if ((flags & offsets) == 0) throw new NotSupportedException("The font places a glyph by its points.");
                double dx = (flags & words) != 0 ? S16(at) : (sbyte)_data[at];
                double dy = (flags & words) != 0 ? S16(at + 2) : (sbyte)_data[at + 1];
                at += (flags & words) != 0 ? 4 : 2;
                var factors = Enumerable.Range(0, (flags & matrix) != 0 ? 4 : (flags & scaleXY) != 0 ? 2 : (flags & scale) != 0 ? 1 : 0)
                    .Select(i => S16(at + 2 * i) / 16384.0).ToArray();
                at += 2 * factors.Length;
                var (xx, xy, yx, yy) = factors.Length switch
                {
                    0 => (1.0, 0.0, 0.0, 1.0),
                    1 => (factors[0], 0.0, 0.0, factors[0]),
                    2 => (factors[0], 0.0, 0.0, factors[1]),
                    _ => (factors[0], factors[1], factors[2], factors[3]),
                };
                contours.AddRange(part.Select(contour => contour.Select(p => new Point(p.X * xx + p.Y * yx + dx, p.X * xy + p.Y * yy + dy)).ToArray()));
            } while ((flags & more) != 0);
        }

        // Quadratic curves. Between two control points in a row lies an implied point on the curve.
        private static Point[] Flatten((Point Point, bool OnCurve)[] points)
        {
            static Point Middle(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var result = new List<Point>();
            for (var i = 0; i < points.Length; i++)
            {
                var (point, onCurve) = points[i];
                if (onCurve)
                {
                    result.Add(point);
                    continue;
                }
                var before = points[(i + points.Length - 1) % points.Length];
                var after = points[(i + 1) % points.Length];
                var from = before.OnCurve ? before.Point : Middle(before.Point, point);
                var to = after.OnCurve ? after.Point : Middle(point, after.Point);
                for (var step = before.OnCurve ? 1 : 0; step <= CurveSteps; step++)
                {
                    double t = (double)step / CurveSteps, u = 1 - t;
                    result.Add(new Point(u * u * from.X + 2 * u * t * point.X + t * t * to.X, u * u * from.Y + 2 * u * t * point.Y + t * t * to.Y));
                }
            }
            return result.ToArray();
        }

        private int U16(int at) => _data[at] << 8 | _data[at + 1];
        private int S16(int at) => (short)U16(at);
        private uint U32(int at) => (uint)U16(at) << 16 | (uint)U16(at + 2);
    }
}
