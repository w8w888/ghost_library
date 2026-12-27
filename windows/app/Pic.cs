// Pictures as plain bytes, so surfaces can be put together the way SSP does it.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GhostLibrary
{
    /// <summary>A picture with premultiplied blue, green, red and alpha.</summary>
    class Pic
    {
        const int Largest = 5000;
        public readonly int W, H;
        public readonly byte[] P;
        public Pic(int w, int h) { W = w; H = h; P = new byte[w * h * 4]; }

        static BitmapSource Decode(byte[] b)
        {
            if (b == null || b.Length < 8) return null;
            try
            {
                using (var m = new MemoryStream(b, false))
                {
                    var f = BitmapDecoder.Create(m, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
                    if (f.PixelWidth < 1 || f.PixelHeight < 1 || f.PixelWidth > Largest || f.PixelHeight > Largest) return null;
                    return f;
                }
            }
            catch (Exception e)     // a broken picture can fail in many ways, and one of them must not stop the scan
            {
                if (e is OutOfMemoryException && b.Length < 1 << 20 || e is NotSupportedException || e is FileFormatException || e is IOException || e is ArgumentException || e is OverflowException
                    || e is InvalidOperationException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.COMException) return null;
                throw;
            }
        }
        static byte[] Pixels(BitmapSource s)
        {
            var c = s.Format == PixelFormats.Bgra32 ? s : new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            var p = new byte[s.PixelWidth * s.PixelHeight * 4];
            c.CopyPixels(p, s.PixelWidth * 4, 0);
            return p;
        }

        /// <summary>
        /// Transparency comes from the .pna mask if there is one, then from the picture itself, and otherwise the color of
        /// the top left pixel is see-through.
        /// </summary>
        public static Pic Load(byte[] png, byte[] pna, bool ownAlpha)
        {
            var s = Decode(png);
            if (s == null) return null;
            var p = Pixels(s);
            var r = new Pic(s.PixelWidth, s.PixelHeight);
            var mask = ownAlpha ? null : Decode(pna);
            if (mask != null && mask.PixelWidth == r.W && mask.PixelHeight == r.H)
            {
                var a = Pixels(mask);
                for (int i = 0; i < p.Length; i += 4) p[i + 3] = a[i + 2];
            }
            else
            {
                bool clear = false;
                for (int i = 3; i < p.Length && !clear; i += 4) clear = p[i] != 255;
                if (!clear)
                {
                    byte b0 = p[0], g0 = p[1], r0 = p[2];
                    for (int i = 0; i < p.Length; i += 4) if (p[i] == b0 && p[i + 1] == g0 && p[i + 2] == r0) p[i + 3] = 0;
                }
            }
            for (int i = 0; i < p.Length; i += 4)
            {
                int a = p[i + 3];
                for (int k = 0; k < 3; k++) r.P[i + k] = (byte)((p[i + k] * a + 127) / 255);
                r.P[i + 3] = (byte)a;
            }
            return r;
        }

        /// <summary>This picture on a canvas that also has room for w × h.</summary>
        public Pic Room(int w, int h)
        {
            if (w <= W && h <= H) return this;
            var r = new Pic(Math.Min(Largest, Math.Max(w, W)), Math.Min(Largest, Math.Max(h, H)));
            for (int y = 0; y < H; y++) Buffer.BlockCopy(P, y * W * 4, r.P, y * r.W * 4, W * 4);
            return r;
        }
        public Pic Copy() { var r = new Pic(W, H); Buffer.BlockCopy(P, 0, r.P, 0, P.Length); return r; }

        /// <summary>Puts a picture on this one, with one of SERIKO's drawing methods. Changes this picture.</summary>
        public void Put(Pic s, int dx, int dy, string method)
        {
            for (int y = Math.Max(0, -dy); y < s.H && y + dy < H; y++)
            {
                int si = (y * s.W + Math.Max(0, -dx)) * 4, di = ((y + dy) * W + Math.Max(0, dx)) * 4;
                for (int x = Math.Max(0, -dx); x < s.W && x + dx < W; x++, si += 4, di += 4)
                {
                    int sa = s.P[si + 3], da = P[di + 3];
                    switch (method)
                    {
                        case "replace": for (int k = 0; k < 4; k++) P[di + k] = s.P[si + k]; break;
                        case "reduce": for (int k = 0; k < 4; k++) P[di + k] = (byte)(P[di + k] * sa / 255); break;
                        case "interpolate":         // only behind what's already there
                            for (int k = 0; k < 4; k++) P[di + k] = (byte)Math.Min(255, P[di + k] + s.P[si + k] * (255 - da) / 255); break;
                        case "overlayfast":         // only where something already is
                            for (int k = 0; k < 3; k++) P[di + k] = (byte)Math.Min(255, s.P[si + k] * da / 255 + P[di + k] * (255 - sa) / 255); break;
                        case "overlaymultiply":
                            for (int k = 0; k < 3; k++) P[di + k] = (byte)Math.Min(255, (s.P[si + k] * P[di + k] + P[di + k] * (255 - sa)) / 255); break;
                        default:
                            if (sa == 0) break;
                            for (int k = 0; k < 4; k++) P[di + k] = (byte)Math.Min(255, s.P[si + k] + P[di + k] * (255 - sa) / 255); break;
                    }
                }
            }
        }

        /// <summary>Without its empty edges, or null if there's nothing to see.</summary>
        public Pic Trim()
        {
            int l = W, t = H, r = -1, b = -1;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (P[(y * W + x) * 4 + 3] > 8) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; b = y; }
            if (r < l || r - l + 1 < 3 || b - t + 1 < 3) return null;       // many ghosts hide the partner as a speck
            if (l == 0 && t == 0 && r == W - 1 && b == H - 1) return this;
            var c = new Pic(r - l + 1, b - t + 1);
            for (int y = 0; y < c.H; y++) Buffer.BlockCopy(P, ((y + t) * W + l) * 4, c.P, y * c.W * 4, c.W * 4);
            return c;
        }

        public BitmapSource Bitmap() { var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, P, W * 4); b.Freeze(); return b; }

        /// <summary>Pictures side by side, standing on the same ground, shrunk to fit. Never enlarged.</summary>
        public static BitmapSource Stand(Pic[] who, int most)
        {
            who = who.Where(p => p != null).ToArray();
            if (who.Length == 0) return null;
            const int gap = 6;
            double w = who.Sum(p => p.W) + gap * (who.Length - 1), h = who.Max(p => p.H), z = Math.Min(1, most / Math.Max(w, h));
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var c = v.RenderOpen())
            {
                double x = 0;
                foreach (var p in who) { c.DrawImage(p.Bitmap(), new Rect(x * z, (h - p.H) * z, p.W * z, p.H * z)); x += p.W + gap; }
            }
            return Render(v, (int)Math.Ceiling(w * z), (int)Math.Ceiling(h * z));
        }
        public static BitmapSource Render(Visual v, int w, int h)
        {
            var r = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            r.Freeze();
            return r;
        }
    }
}
