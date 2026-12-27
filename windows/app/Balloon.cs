// Drawing a balloon with some words in it, in its own font, size, color and margins.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GhostLibrary
{
    static class Balloon
    {
        /// <summary>v: the balloon's own folder. side: s for the main character, k for the partner. Null if it has no such picture.</summary>
        public static BitmapSource Draw(View v, char side, string words)
        {
            var d = v.Pairs("descript.txt");
            foreach (var n in new[] { 0, 2, 4, 1, 3 })
            {
                var name = "balloon" + side + n;
                var file = new[] { ".png", ".bmp", ".gif", ".jpg" }.Select(e => name + e).FirstOrDefault(v.Has);
                if (file == null) continue;
                var alpha = d.Get("use_self_alpha").ToLowerInvariant();
                bool own = alpha == "1" || alpha == "true" || alpha == "full";
                var p = Pic.Load(v.Read(file), own ? null : v.Read(name + ".pna"), own);
                if (p == null || p.Trim() == null) continue;
                foreach (var o in v.Pairs(name + "s.txt")) d[o.Key] = o.Value;     // this picture's own settings
                return Write(p, d, words);
            }
            return null;
        }

        static BitmapSource Write(Pic p, Dictionary<string, string> d, string words)
        {
            Func<string, int, int, int> at = (key, other, whole) => { int n = d.Number(key, other); return n < 0 ? whole + n : n; };
            double left = at("origin.x", d.Number("validrect.left", 14), p.W), top = at("origin.y", d.Number("validrect.top", 14), p.H);
            int right = d.Number("validrect.right", 0), bottom = d.Number("validrect.bottom", -15);
            double edge = at("wordwrappoint.x", right, p.W), low = bottom <= 0 ? p.H + bottom : bottom;
            if (edge <= left + 20) edge = right > left + 20 ? Math.Min(right, p.W) : p.W - Math.Min(left, p.W / 4.0);
            if (low <= top + 8) low = p.H - 6;
            double size = Math.Max(7, Math.Min(60, Math.Abs(d.Number("font.height", 12))));
            Func<string, byte> part = c => (byte)Math.Max(0, Math.Min(255, d.Number("font.color." + c, 0)));
            var ink = new SolidColorBrush(Color.FromRgb(part("r"), part("g"), part("b")));
            ink.Freeze();
            var font = d.Get("font.name").Split(',')[0].Trim().TrimStart('@');
            if (font == "" || font.IndexOfAny(new[] { '/', '\\', '#', ':' }) >= 0) font = "MS Gothic";
            var visual = new DrawingVisual();
            TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Display);
            using (var c = visual.RenderOpen())
            {
                c.DrawImage(p.Bitmap(), new Rect(0, 0, p.W, p.H));
                if (edge - left > 12 && low - top > size * 0.8)
                {
#pragma warning disable 618     // the older form is the one every .NET Framework 4 has
                    var t = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font + ", MS Gothic, Segoe UI"), FontStyles.Normal, d.Number("font.bold", 0) == 1 ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, ink);
#pragma warning restore 618
                    t.MaxTextWidth = edge - left;
                    t.MaxTextHeight = Math.Max(size * 1.4, low - top);
                    t.Trimming = TextTrimming.None;
                    c.DrawText(t, new Point(left, top));
                }
            }
            return Pic.Render(visual, p.W, p.H);
        }

        /// <summary>The main character's balloon with the partner's below it, shrunk to fit.</summary>
        public static BitmapSource Pair(View v, int most, bool both)
        {
            var a = Draw(v, 's', "Hello! This is how my words will look.\nこんにちは。");
            var b = both || a == null ? Draw(v, 'k', "And this is my partner's.\nよろしく。") : null;
            var all = new[] { a, b }.Where(x => x != null).ToArray();
            if (all.Length == 0) return null;
            double w = all.Max(x => x.PixelWidth), h = all.Sum(x => x.PixelHeight) + 10 * (all.Length - 1), z = Math.Min(1, most / Math.Max(w, h));
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var c = visual.RenderOpen())
            {
                double y = 0;
                foreach (var x in all) { c.DrawImage(x, new Rect((x == a ? w - x.PixelWidth : 0) * z, y * z, x.PixelWidth * z, x.PixelHeight * z)); y += x.PixelHeight + 10; }
            }
            return Pic.Render(visual, (int)Math.Ceiling(w * z), (int)Math.Ceiling(h * z));
        }
    }
}
