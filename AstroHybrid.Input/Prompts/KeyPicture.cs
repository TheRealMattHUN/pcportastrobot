using System;
using System.Collections.Generic;
using System.Linq;

namespace AstroHybrid.Input.Prompts
{
    /// <summary>Draws a key's label, or a mouse for its buttons, as the coverage (0 to 255) of a square badge.</summary>
    internal static class KeyPicture
    {
        // Shares of the badge's radius.
        private const double TextRadius = 0.74, TallestLetter = 0.95, MouseHeight = 1.3;
        private const double LineDistance = 1.4; // in capital letters
        private const int SubRows = 8;

        /// <summary>
        /// What a badge shows for an input: the name in the launcher, on 2 lines if it has 2 words. A character that the
        /// font does not have, such as a Cyrillic one, becomes the Latin letter that is printed on the same key.
        /// </summary>
        public static string Label(string input, IReadOnlyDictionary<int, string> layout)
        {
            if (input.StartsWith("Mouse:", StringComparison.Ordinal)) return input;
            if (input == "Backspace") return "Back\nspace";
            var label = PhysicalKeys.Label(input, layout);
            if (!label.All(CanDraw)) label = PhysicalKeys.Label(input, new Dictionary<int, string>());
            return label.Replace(' ', '\n');
        }

        /// <summary>A shorter form of a long label, for a badge of a few pixels.</summary>
        public static string Short(string label) => label switch
        {
            "Page\nUp" => "Pg\nUp",
            "Page\nDown" => "Pg\nDn",
            "Back\nspace" => "Bk\nsp",
            "Num\nEnter" => "Num\nEnt",
            "Caps\nLock" => "Cap",
            "Left\nShift" => "L\nShft",
            "Right\nShift" => "R\nShft",
            _ => label,
        };

        private static bool CanDraw(char character) => character is ' ' or '↑' or '↓' or '←' or '→' || TrueTypeFont.SelawikBold.Has(character);

        public static byte[] Draw(string label, int size) =>
            label.StartsWith("Mouse:", StringComparison.Ordinal) ? DrawMouse(label.Substring(6), size) : DrawText(label, size);

        private static byte[] DrawText(string label, int size)
        {
            var font = TrueTypeFont.SelawikBold;
            var lines = label.Split('\n').Select((text, index) => Line(font, text, -index * LineDistance * font.CapHeight)).ToList();
            var points = lines.SelectMany(line => line).SelectMany(contour => contour).ToList();
            double bottom = points.Min(p => p.Y), top = points.Max(p => p.Y), middle = (bottom + top) / 2;
            var reach = points.Max(p => Math.Sqrt(p.X * p.X + (p.Y - middle) * (p.Y - middle)));
            // Punctuation is drawn up to twice as large as it is next to letters.
            var scale = size / 2.0 * Math.Min(TextRadius / reach, TallestLetter / Math.Min(font.CapHeight, Math.Max(top - bottom, font.CapHeight / 2.0)));
            return Fill(lines.SelectMany(line => line).Select(contour => contour
                .Select(p => new Point(size / 2.0 + p.X * scale, size / 2.0 - (p.Y - middle) * scale)).ToArray()), size);
        }

        // One line of text with the middle of its ink at x = 0.
        private static List<Point[]> Line(TrueTypeFont font, string text, double y)
        {
            var contours = new List<Point[]>();
            double x = 0;
            foreach (var character in text)
            {
                int advance;
                var outline = character is '↑' or '↓' or '←' or '→' ? Arrow(character, font.CapHeight, out advance) : font.Outline(character, out advance);
                contours.AddRange(outline.Select(contour => contour.Select(p => new Point(p.X + x, p.Y + y)).ToArray()));
                x += advance;
            }
            var all = contours.SelectMany(contour => contour).ToList();
            var middle = (all.Min(p => p.X) + all.Max(p => p.X)) / 2;
            return contours.Select(contour => contour.Select(p => new Point(p.X - middle, p.Y)).ToArray()).ToList();
        }

        // Drawn pointing up in a square of 1, then turned.
        private static List<Point[]> Arrow(char direction, double height, out int advance)
        {
            var up = new[] { (0.0, 0.5), (0.48, 0.0), (0.16, 0.0), (0.16, -0.5), (-0.16, -0.5), (-0.16, 0.0), (-0.48, 0.0) };
            advance = (int)height;
            Point Turn(double x, double y) => direction switch
            {
                '↑' => new Point(x, y),
                '↓' => new Point(-x, -y),
                '←' => new Point(-y, x),
                _ => new Point(y, -x),
            };
            return new List<Point[]>
            {
                up.Select(p => Turn(p.Item1, p.Item2)).Select(p => new Point((p.X + 0.5) * height, (p.Y + 0.5) * height)).ToArray(),
            };
        }

        // The outline of a mouse with the button that is meant filled. The side buttons have their number instead.
        private static byte[] DrawMouse(string button, int size)
        {
            double height = MouseHeight * size / 2, width = height * 0.68, line = Math.Max(1, height * 0.075);
            double left = (size - width) / 2, top = (size - height) / 2, middle = size / 2.0, split = top + height * 0.42;
            var body = Fill(new[] { Capsule(left, top, width, height) }, size);
            var inside = Fill(new[] { Capsule(left + line, top + line, width - 2 * line, height - 2 * line) }, size);
            var details = new List<Point[]>();
            if (button is "X1" or "X2")
            {
                var font = TrueTypeFont.SelawikBold;
                var scale = height * 0.42 / font.CapHeight;
                details.AddRange(Line(font, button == "X1" ? "4" : "5", -font.CapHeight / 2)
                    .Select(contour => contour.Select(p => new Point(middle + p.X * scale, middle - p.Y * scale)).ToArray()));
            }
            else
            {
                details.Add(Box(left, split - line / 2, width, line));
                details.Add(Box(middle - line / 2, top, line, split - top));
                if (button == "Left") details.Add(Box(left, top, width / 2, split - top));
                if (button == "Right") details.Add(Box(middle, top, width / 2, split - top));
                if (button == "Middle") details.Add(Capsule(middle - width * 0.17, top + height * 0.12, width * 0.34, height * 0.28));
            }
            var drawn = Fill(details, size);
            return body.Select((coverage, i) => (byte)Math.Max(coverage - inside[i], Math.Min(coverage, drawn[i]))).ToArray();
        }

        private static Point[] Box(double x, double y, double width, double height) =>
            new Point[] { new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height) };

        private static Point[] Capsule(double x, double y, double width, double height)
        {
            const int steps = 24;
            var radius = width / 2;
            return Enumerable.Range(0, 2 * steps + 2).Select(i =>
            {
                var lower = i > steps;
                var angle = Math.PI * (lower ? i - 1 : i) / steps;
                return new Point(x + radius - radius * Math.Cos(angle), (lower ? y + height - radius : y + radius) - radius * Math.Sin(angle));
            }).ToArray();
        }

        // Fills closed contours by the nonzero winding rule, exact along each of the 8 rows a pixel is split into.
        private static byte[] Fill(IEnumerable<Point[]> contours, int size)
        {
            var edges = contours.SelectMany(contour => contour.Select((from, i) => (From: from, To: contour[(i + 1) % contour.Length])))
                .Where(edge => edge.From.Y != edge.To.Y).ToList();
            var coverage = new double[size * size];
            for (var row = 0; row < size * SubRows; row++)
            {
                var y = (row + 0.5) / SubRows;
                var crossings = edges.Where(edge => edge.From.Y <= y != edge.To.Y <= y)
                    .Select(edge => (X: edge.From.X + (y - edge.From.Y) / (edge.To.Y - edge.From.Y) * (edge.To.X - edge.From.X), Turn: edge.From.Y < edge.To.Y ? 1 : -1))
                    .OrderBy(crossing => crossing.X).ToList();
                var winding = 0;
                for (var i = 0; i + 1 < crossings.Count; i++)
                {
                    winding += crossings[i].Turn;
                    if (winding == 0) continue;
                    double from = Math.Max(0, crossings[i].X), to = Math.Min(size, crossings[i + 1].X);
                    for (var x = (int)from; x < to; x++)
                        coverage[row / SubRows * size + x] += (Math.Min(to, x + 1) - Math.Max(from, x)) / SubRows;
                }
            }
            return coverage.Select(share => (byte)Math.Round(255 * Math.Min(1, share))).ToArray();
        }
    }
}
