// Hallow Paint - adjustments (brightness / contrast, hue / saturation, levels, curves, invert, black and white, sharpen, Gaussian
// blur; v1.6: auto levels and the effects in Effects.cs) and image geometry (bicubic resize, canvas size, rotate, flip, crop). Adjustments work on one layer, inside the selection,
// from a frozen copy of the layer (so a live preview can be recomputed as often as a slider moves). Multi-threaded where it pays.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HallowPaint
{
    public enum AdjustKind { BrightnessContrast, HueSaturation, Levels, Curves, Invert, Grayscale, Sharpen, GaussianBlur, AutoLevels, Vignette, Noise, Outline, DropShadow }

    public class AdjustParams
    {
        public double Brightness, Contrast;                 // -100..100
        public double Hue, Saturation, Lightness;           // -180..180, -100..100, -100..100
        public int InBlack = 0, InWhite = 255, OutBlack = 0, OutWhite = 255; public double Gamma = 1.0;
        public List<int[]> Curve = new List<int[]> { new[] { 0, 0 }, new[] { 255, 255 } };   // (input, output) points
        public double Amount = 100;                         // sharpen %; noise %
        public double Radius = 2;                           // sharpen / blur / drop shadow blur radius, px
        // v1.6 effects
        public double Strength = 60, Size = 40, Softness = 100;   // vignette: how dark, the clear middle, the soft edge (all %)
        public int Seed = 1; public bool Mono;              // noise: the same seed = the same grain; one amount for all three channels
        public double Width = 4;                            // outline, px
        public int Dx = 8, Dy = 8;                          // drop shadow offset, px
        public uint Color = 0xFF000000; public double Opacity = 100;   // outline / drop shadow
        // v1.7: levels and curves for one channel, used before the ones above (which stay "RGB", all three together). null = none.
        public AdjustParams[] Channels;                     // red, green, blue
        public AdjustParams For(int channel)                // 0 = RGB, 1 red, 2 green, 3 blue
        {
            if (channel == 0) return this;
            if (Channels == null) Channels = new[] { new AdjustParams(), new AdjustParams(), new AdjustParams() };
            return Channels[channel - 1];
        }
        public AdjustParams Clone()
        {
            var p = (AdjustParams)MemberwiseClone(); p.Curve = Curve.Select(c => new[] { c[0], c[1] }).ToList();
            if (Channels != null) p.Channels = Channels.Select(c => c.Clone()).ToArray();
            return p;
        }
    }

    public static class Adjust
    {
        public static string Title(AdjustKind k)
        {
            switch (k)
            {
                case AdjustKind.BrightnessContrast: return "Brightness / contrast"; case AdjustKind.HueSaturation: return "Hue / saturation";
                case AdjustKind.Levels: return "Levels"; case AdjustKind.Curves: return "Curves"; case AdjustKind.Invert: return "Invert colours";
                case AdjustKind.Grayscale: return "Black and white"; case AdjustKind.Sharpen: return "Sharpen";
                case AdjustKind.AutoLevels: return "Auto levels"; case AdjustKind.Vignette: return "Vignette"; case AdjustKind.Noise: return "Noise";
                case AdjustKind.Outline: return "Outline"; case AdjustKind.DropShadow: return "Drop shadow"; default: return "Gaussian blur";
            }
        }
        public static bool HasDialog(AdjustKind k) { return k != AdjustKind.Invert && k != AdjustKind.Grayscale && k != AdjustKind.AutoLevels; }
        static int C(double v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5); }
        static byte B(double v) { return (byte)C(v); }

        // ---- look-up tables (alpha is never changed). The same table for R, G and B...
        public static byte[] Lut(AdjustKind k, AdjustParams p)
        {
            var t = new byte[256];
            switch (k)
            {
                case AdjustKind.Invert: for (int i = 0; i < 256; i++) t[i] = (byte)(255 - i); break;
                case AdjustKind.BrightnessContrast:
                    {
                        double c = Math.Max(-100, Math.Min(100, p.Contrast)) * 2.55;
                        double f = (259 * (c + 255)) / (255 * (259 - c));
                        double b = Math.Max(-100, Math.Min(100, p.Brightness)) * 1.28;
                        for (int i = 0; i < 256; i++) t[i] = B(f * (i + b - 128) + 128);
                        break;
                    }
                case AdjustKind.Levels: case AdjustKind.AutoLevels:
                    {
                        int ib = Math.Max(0, Math.Min(254, p.InBlack)), iw = Math.Max(ib + 1, Math.Min(255, p.InWhite));
                        double g = Math.Max(0.1, Math.Min(10, p.Gamma));
                        for (int i = 0; i < 256; i++)
                        {
                            double v = Math.Max(0, Math.Min(1, (i - ib) / (double)(iw - ib)));
                            v = Math.Pow(v, 1 / g);
                            t[i] = B(p.OutBlack + v * (p.OutWhite - p.OutBlack));
                        }
                        break;
                    }
                case AdjustKind.Curves: return CurveLut(p.Curve);
                default: for (int i = 0; i < 256; i++) t[i] = (byte)i; break;
            }
            return t;
        }
        // ...or, v1.7, one each: the channel's own levels / curve, then the RGB one
        public static byte[][] Luts(AdjustKind k, AdjustParams p)
        {
            var all = Lut(k, p);
            if (p.Channels == null || (k != AdjustKind.Levels && k != AdjustKind.Curves)) return new[] { all, all, all };
            return p.Channels.Select(c => Lut(k, c).Select(v => all[v]).ToArray()).ToArray();
        }
        // monotone cubic (Fritsch-Carlson) through the points: never overshoots, so a gentle S stays gentle
        public static byte[] CurveLut(List<int[]> pts)
        {
            var t = new byte[256];
            var ps = pts.Select(q => new[] { Math.Max(0, Math.Min(255, q[0])), Math.Max(0, Math.Min(255, q[1])) }).GroupBy(q => q[0]).Select(g => g.First()).OrderBy(q => q[0]).ToList();
            if (ps.Count == 0) { for (int i = 0; i < 256; i++) t[i] = (byte)i; return t; }
            if (ps.Count == 1) { for (int i = 0; i < 256; i++) t[i] = (byte)ps[0][1]; return t; }
            int n = ps.Count; var x = ps.Select(q => (double)q[0]).ToArray(); var y = ps.Select(q => (double)q[1]).ToArray();
            var d = new double[n - 1]; var m = new double[n];
            for (int i = 0; i < n - 1; i++) d[i] = (y[i + 1] - y[i]) / (x[i + 1] - x[i]);
            m[0] = d[0]; m[n - 1] = d[n - 2];
            for (int i = 1; i < n - 1; i++) m[i] = d[i - 1] * d[i] <= 0 ? 0 : (d[i - 1] + d[i]) / 2;
            for (int i = 0; i < n - 1; i++)
            {
                if (d[i] == 0) { m[i] = 0; m[i + 1] = 0; continue; }
                double a = m[i] / d[i], b = m[i + 1] / d[i], s = a * a + b * b;
                if (s > 9) { double tau = 3 / Math.Sqrt(s); m[i] = tau * a * d[i]; m[i + 1] = tau * b * d[i]; }
            }
            for (int v = 0; v < 256; v++)
            {
                if (v <= x[0]) { t[v] = B(y[0]); continue; }
                if (v >= x[n - 1]) { t[v] = B(y[n - 1]); continue; }
                int k = 0; while (k < n - 2 && v > x[k + 1]) k++;
                double h = x[k + 1] - x[k], u = (v - x[k]) / h, u2 = u * u, u3 = u2 * u;
                double val = (2 * u3 - 3 * u2 + 1) * y[k] + (u3 - 2 * u2 + u) * h * m[k] + (-2 * u3 + 3 * u2) * y[k + 1] + (u3 - u2) * h * m[k + 1];
                t[v] = B(val);
            }
            return t;
        }

        // the adjusted pixels of rectangle r of src (src itself is not changed). cancel: stop early (returns null).
        public static uint[] Run(AdjustKind k, AdjustParams p, Surface src, PxRect r, CancellationToken cancel)
        {
            r = r.Intersect(src.Bounds); var o = new uint[r.W * r.H]; if (r.IsEmpty) return o;
            var po = new ParallelOptions { CancellationToken = cancel };
            try
            {
                switch (k)
                {
                    case AdjustKind.Grayscale:
                        Parallel.For(0, r.H, po, y => { for (int x = 0; x < r.W; x++) { uint c = src.P[(r.Y + y) * src.W + r.X + x]; int l = Px.Luma(c); o[y * r.W + x] = Px.Argb(Px.A(c), l, l, l); } });
                        break;
                    case AdjustKind.HueSaturation:
                        Parallel.For(0, r.H, po, y => { for (int x = 0; x < r.W; x++) o[y * r.W + x] = HueSat(src.P[(r.Y + y) * src.W + r.X + x], p.Hue, p.Saturation, p.Lightness); });
                        break;
                    case AdjustKind.GaussianBlur:
                        return Gaussian(src, r, p.Radius, po);
                    case AdjustKind.Vignette: return Effects.Vignette(src, r, p, po);
                    case AdjustKind.Noise: return Effects.Noise(src, r, p, po);
                    case AdjustKind.Outline: return Effects.Outline(src, r, p, po);
                    case AdjustKind.DropShadow: return Effects.Shadow(src, r, p, po);
                    case AdjustKind.Sharpen:
                        {
                            var bl = Gaussian(src, r, Math.Max(0.5, p.Radius), po); double amt = p.Amount / 100.0;
                            Parallel.For(0, r.H, po, y =>
                            {
                                for (int x = 0; x < r.W; x++)
                                {
                                    uint c = src.P[(r.Y + y) * src.W + r.X + x], b = bl[y * r.W + x];
                                    o[y * r.W + x] = Px.Argb(Px.A(c), C(Px.R(c) + amt * (Px.R(c) - Px.R(b))), C(Px.G(c) + amt * (Px.G(c) - Px.G(b))), C(Px.B(c) + amt * (Px.B(c) - Px.B(b))));
                                }
                            });
                            break;
                        }
                    default:
                        {
                            var t = Luts(k, p); byte[] tr = t[0], tg = t[1], tb = t[2];
                            Parallel.For(0, r.H, po, y =>
                            {
                                for (int x = 0; x < r.W; x++) { uint c = src.P[(r.Y + y) * src.W + r.X + x]; o[y * r.W + x] = (c & 0xFF000000) | ((uint)tr[(c >> 16) & 255] << 16) | ((uint)tg[(c >> 8) & 255] << 8) | tb[c & 255]; }
                            });
                            break;
                        }
                }
            }
            catch (OperationCanceledException) { return null; }
            return o;
        }

        public static uint HueSat(uint c, double hue, double sat, double light)
        {
            double r = Px.R(c) / 255.0, g = Px.G(c) / 255.0, b = Px.B(c) / 255.0;
            double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), l = (mx + mn) / 2, h = 0, s = 0;
            if (mx != mn)
            {
                double d = mx - mn; s = l > 0.5 ? d / (2 - mx - mn) : d / (mx + mn);
                if (mx == r) h = (g - b) / d + (g < b ? 6 : 0); else if (mx == g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
                h /= 6;
            }
            h = (h + hue / 360.0) % 1.0; if (h < 0) h += 1;
            s = sat >= 0 ? s + (1 - s) * (sat / 100.0) * (s > 0 ? 1 : 0) : s * (1 + sat / 100.0);
            l = light >= 0 ? l + (1 - l) * light / 100.0 : l * (1 + light / 100.0);
            s = Math.Max(0, Math.Min(1, s)); l = Math.Max(0, Math.Min(1, l));
            double rr, gg, bb;
            if (s == 0) rr = gg = bb = l;
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s, pp = 2 * l - q;
                rr = Hue2(pp, q, h + 1 / 3.0); gg = Hue2(pp, q, h); bb = Hue2(pp, q, h - 1 / 3.0);
            }
            return Px.Argb(Px.A(c), C(rr * 255), C(gg * 255), C(bb * 255));
        }
        static double Hue2(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1 / 6.0) return p + (q - p) * 6 * t; if (t < 0.5) return q; if (t < 2 / 3.0) return p + (q - p) * (2 / 3.0 - t) * 6; return p;
        }

        // separable Gaussian (sigma = radius / 2, kernel out to 3 sigma), premultiplied so transparent edges don't darken; edges clamp
        public static float[] Kernel(double radius)
        {
            double sigma = Math.Max(0.3, radius / 2.0); int half = Math.Max(1, (int)Math.Ceiling(sigma * 3));
            var k = new float[half * 2 + 1]; double sum = 0;
            for (int i = -half; i <= half; i++) { double v = Math.Exp(-(i * i) / (2 * sigma * sigma)); k[i + half] = (float)v; sum += v; }
            for (int i = 0; i < k.Length; i++) k[i] = (float)(k[i] / sum);
            return k;
        }
        public static uint[] Gaussian(Surface src, PxRect r, double radius, ParallelOptions po)
        {
            var o = new uint[r.W * r.H]; if (radius <= 0) { for (int y = 0; y < r.H; y++) Array.Copy(src.P, (r.Y + y) * src.W + r.X, o, y * r.W, r.W); return o; }
            var k = Kernel(radius); int half = k.Length / 2, W = src.W, H = src.H;
            int y0 = Math.Max(0, r.Y - half), y1 = Math.Min(H, r.Bottom + half), rows = y1 - y0;
            var tmp = new float[rows * r.W * 4];   // horizontal pass, premultiplied a, r, g, b
            Parallel.For(0, rows, po ?? new ParallelOptions(), yy =>
            {
                int y = y0 + yy, row = y * W;
                for (int x = 0; x < r.W; x++)
                {
                    float sa = 0, sr = 0, sg = 0, sb = 0; int cx = r.X + x;
                    for (int i = -half; i <= half; i++)
                    {
                        int xx = cx + i; if (xx < 0) xx = 0; else if (xx >= W) xx = W - 1;
                        uint c = src.P[row + xx]; float w = k[i + half], a = (c >> 24) * w;
                        sa += a; sr += ((c >> 16) & 255) * a; sg += ((c >> 8) & 255) * a; sb += (c & 255) * a;
                    }
                    int j = (yy * r.W + x) * 4; tmp[j] = sa; tmp[j + 1] = sr; tmp[j + 2] = sg; tmp[j + 3] = sb;
                }
            });
            Parallel.For(0, r.H, po ?? new ParallelOptions(), y =>
            {
                int cy = r.Y + y;
                for (int x = 0; x < r.W; x++)
                {
                    float sa = 0, sr = 0, sg = 0, sb = 0;
                    for (int i = -half; i <= half; i++)
                    {
                        int yy = cy + i; if (yy < 0) yy = 0; else if (yy >= H) yy = H - 1;
                        int j = ((yy - y0) * r.W + x) * 4; float w = k[i + half];
                        sa += tmp[j] * w; sr += tmp[j + 1] * w; sg += tmp[j + 2] * w; sb += tmp[j + 3] * w;
                    }
                    o[y * r.W + x] = sa <= 0.001f ? 0 : Px.Argb(C(sa), C(sr / sa), C(sg / sa), C(sb / sa));
                }
            });
            return o;
        }

        // the adjusted pixels blended into the original only inside the selection
        public static void Mask(uint[] adjusted, uint[] original, PxRect r, Selection sel)
        {
            if (sel == null) return;
            for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++)
                {
                    int m = sel.M[(r.Y + y) * sel.W + r.X + x], i = y * r.W + x;   // v1.2: partly selected pixels get part of the change
                    if (m == 0) adjusted[i] = original[i]; else if (m < 255) adjusted[i] = Px.Lerp(original[i], adjusted[i], m);
                }
        }

        // one-shot adjustment (no dialog): the active layer, inside the selection, as one undo step
        public static UndoEntry Apply(Document d, AdjustKind k, AdjustParams p)
        {
            var s = d.Target; var r = d.Sel == null ? d.Bounds : d.Sel.Bounds; if (r.IsEmpty) return null;
            var o = Run(k, p, s, r, CancellationToken.None); if (d.OnMask) Masks.ToGrey(o);
            var before = s.CopyRect(r); Mask(o, before, r, d.Sel);
            s.PutRect(r, o);
            var e = new UndoEntry { Name = Masks.Step(Title(k), d.OnMask), Patches = { new RectPatch(s, r, before) }, Dirty = r };
            d.History.Push(e); d.Touch(r); return e;
        }

        // ---------------------------------------------------------------- geometry
        public enum Resampling { Bicubic, Bilinear, Nearest }

        struct Contrib { public int First; public float[] W; }
        // per output position: which inputs, and their weights (the filter widens when shrinking, so nothing aliases)
        static Contrib[] Weights(int inSize, int outSize, Resampling mode)
        {
            var list = new Contrib[outSize]; double scale = (double)outSize / inSize;
            double support = mode == Resampling.Bicubic ? 2 : 1, fscale = scale < 1 ? 1 / scale : 1; double sup = support * fscale;
            for (int o = 0; o < outSize; o++)
            {
                double center = (o + 0.5) / scale - 0.5;
                if (mode == Resampling.Nearest) { int n = Math.Max(0, Math.Min(inSize - 1, (int)Math.Floor((o + 0.5) / scale))); list[o] = new Contrib { First = n, W = new[] { 1f } }; continue; }
                int first = (int)Math.Floor(center - sup) + 1, last = (int)Math.Floor(center + sup);
                var w = new double[last - first + 1]; double sum = 0;
                for (int i = first; i <= last; i++)
                {
                    double x = (i - center) / fscale, v = mode == Resampling.Bicubic ? Cubic(x) : Math.Max(0, 1 - Math.Abs(x));
                    w[i - first] = v; sum += v;
                }
                // fold the out-of-range taps onto the edge pixels
                int f2 = Math.Max(0, first), l2 = Math.Min(inSize - 1, last); var fw = new float[l2 - f2 + 1];
                for (int i = first; i <= last; i++) { int c = Math.Max(f2, Math.Min(l2, i)); fw[c - f2] += (float)(w[i - first] / sum); }
                list[o] = new Contrib { First = f2, W = fw };
            }
            return list;
        }
        // Catmull-Rom (a = -0.5)
        public static double Cubic(double x)
        {
            x = Math.Abs(x); const double a = -0.5;
            if (x <= 1) return (a + 2) * x * x * x - (a + 3) * x * x + 1;
            if (x < 2) return a * x * x * x - 5 * a * x * x + 8 * a * x - 4 * a;
            return 0;
        }
        public static Surface Resize(Surface s, int nw, int nh, Resampling mode)
        {
            var o = new Surface(nw, nh);
            if (nw == s.W && nh == s.H) { Buffer.BlockCopy(s.P, 0, o.P, 0, s.P.Length * 4); return o; }
            var wx = Weights(s.W, nw, mode); var wy = Weights(s.H, nh, mode);
            // horizontal: every source row to nw columns (premultiplied floats)
            var tmp = new float[s.H * nw * 4];
            Parallel.For(0, s.H, y =>
            {
                int row = y * s.W;
                for (int x = 0; x < nw; x++)
                {
                    var c = wx[x]; float sa = 0, sr = 0, sg = 0, sb = 0;
                    for (int i = 0; i < c.W.Length; i++)
                    {
                        uint p = s.P[row + c.First + i]; float w = c.W[i], a = (p >> 24) * w;
                        sa += a; sr += ((p >> 16) & 255) * a; sg += ((p >> 8) & 255) * a; sb += (p & 255) * a;
                    }
                    int j = (y * nw + x) * 4; tmp[j] = sa; tmp[j + 1] = sr; tmp[j + 2] = sg; tmp[j + 3] = sb;
                }
            });
            Parallel.For(0, nh, y =>
            {
                var c = wy[y];
                for (int x = 0; x < nw; x++)
                {
                    float sa = 0, sr = 0, sg = 0, sb = 0;
                    for (int i = 0; i < c.W.Length; i++)
                    {
                        int j = ((c.First + i) * nw + x) * 4; float w = c.W[i];
                        sa += tmp[j] * w; sr += tmp[j + 1] * w; sg += tmp[j + 2] * w; sb += tmp[j + 3] * w;
                    }
                    int a = C(sa);
                    o.P[y * nw + x] = a == 0 ? 0 : Px.Argb(a, C(sr / sa), C(sg / sa), C(sb / sa));
                }
            });
            return o;
        }
        // v1.7: a change of the whole picture goes over the masks too (null = that layer has none)
        static List<Surface> OnMasks(Document d, Func<Surface, Surface> f) { return d.Layers.Select(l => l.Mask == null ? null : f(l.Mask)).ToList(); }
        public static void ResizeImage(Document d, int nw, int nh, Resampling mode)
        {
            if (nw == d.W && nh == d.H) return;
            var news = d.Layers.Select(l => Resize(l.S, nw, nh, mode)).ToList(); var masks = OnMasks(d, m => Resize(m, nw, nh, mode));
            d.Structural("Resize image", () => { d.W = nw; d.H = nh; for (int i = 0; i < d.Layers.Count; i++) { d.Layers[i].S = news[i]; d.Layers[i].Mask = masks[i]; d.Layers[i].Text = null; } d.Comp = new uint[nw * nh]; d.Sel = null; }, true);
        }
        // anchor: 0..8 (row-major 3 x 3: 0 = top-left, 4 = centre, 8 = bottom-right); new area is transparent
        public static void CanvasSize(Document d, int nw, int nh, int anchor)
        {
            if (nw == d.W && nh == d.H) return;
            int ax = anchor % 3, ay = anchor / 3;
            int ox = ax == 0 ? 0 : ax == 1 ? (nw - d.W) / 2 : nw - d.W, oy = ay == 0 ? 0 : ay == 1 ? (nh - d.H) / 2 : nh - d.H;
            var news = d.Layers.Select(l => Place(l.S, nw, nh, ox, oy)).ToList(); var masks = OnMasks(d, m => Masks.Place(m, nw, nh, ox, oy));
            d.Structural("Canvas size", () => { d.W = nw; d.H = nh; for (int i = 0; i < d.Layers.Count; i++) { d.Layers[i].S = news[i]; d.Layers[i].Mask = masks[i]; d.Layers[i].Text = Shifted(d.Layers[i].Text, ox, oy); } d.Comp = new uint[nw * nh]; d.Sel = null; }, true);
        }
        static Surface Place(Surface s, int nw, int nh, int ox, int oy)
        {
            var o = new Surface(nw, nh);
            var dst = new PxRect(ox, oy, s.W, s.H).Intersect(o.Bounds);
            for (int y = dst.Y; y < dst.Bottom; y++) Array.Copy(s.P, (y - oy) * s.W + (dst.X - ox), o.P, y * nw + dst.X, dst.W);
            return o;
        }
        // quarter turns clockwise: 1 = 90, 2 = 180, 3 = 270
        public static Surface Rotate(Surface s, int quarters)
        {
            quarters = ((quarters % 4) + 4) % 4;
            if (quarters == 0) return s.Clone();
            var o = quarters == 2 ? new Surface(s.W, s.H) : new Surface(s.H, s.W);
            int W = s.W, H = s.H;
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    uint c = s.P[y * W + x];
                    if (quarters == 1) o.P[x * H + (H - 1 - y)] = c;
                    else if (quarters == 2) o.P[(H - 1 - y) * W + (W - 1 - x)] = c;
                    else o.P[(W - 1 - x) * H + y] = c;
                }
            });
            return o;
        }
        public static Surface Flip(Surface s, bool horizontal)
        {
            var o = new Surface(s.W, s.H);
            for (int y = 0; y < s.H; y++)
                for (int x = 0; x < s.W; x++)
                    o.P[y * s.W + x] = horizontal ? s.P[y * s.W + (s.W - 1 - x)] : s.P[(s.H - 1 - y) * s.W + x];
            return o;
        }
        public static void RotateImage(Document d, int quarters)
        {
            var news = d.Layers.Select(l => Rotate(l.S, quarters)).ToList(); var masks = OnMasks(d, m => Rotate(m, quarters));
            int nw = news[0].W, nh = news[0].H;
            d.Structural(quarters == 1 ? "Rotate 90 right" : quarters == 3 ? "Rotate 90 left" : "Rotate 180", () => { d.W = nw; d.H = nh; for (int i = 0; i < d.Layers.Count; i++) { d.Layers[i].S = news[i]; d.Layers[i].Mask = masks[i]; d.Layers[i].Text = null; } d.Comp = new uint[nw * nh]; d.Sel = null; }, true);
        }
        public static void FlipImage(Document d, bool horizontal)
        {
            var news = d.Layers.Select(l => Flip(l.S, horizontal)).ToList(); var masks = OnMasks(d, m => Flip(m, horizontal));
            d.Structural(horizontal ? "Flip horizontal" : "Flip vertical", () => { for (int i = 0; i < d.Layers.Count; i++) { d.Layers[i].S = news[i]; d.Layers[i].Mask = masks[i]; d.Layers[i].Text = null; } d.Sel = null; }, true);
        }
        public static void FlipLayer(Document d, bool horizontal)
        {
            var l = d.ActiveLayer; var n = Flip(l.S, horizontal); var nm = l.Mask == null ? null : Flip(l.Mask, horizontal);
            d.Structural(horizontal ? "Flip layer horizontal" : "Flip layer vertical", () => { l.S = n; l.Mask = nm; l.Text = null; });
        }
        // crop every layer to the selection's bounds; pixels outside a non-rectangular selection become transparent
        public static void CropToSelection(Document d)
        {
            var sel = d.Sel; if (sel == null || sel.IsEmpty) return;
            var r = sel.Bounds;
            var news = d.Layers.Select(l =>
            {
                var o = new Surface(r.W, r.H, l.S.CopyRect(r));
                if (!sel.IsRect) for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++) o.P[y * r.W + x] = Ops.MoveOp.Lift(o.P[y * r.W + x], sel.M[(r.Y + y) * d.W + r.X + x]);
                return o;
            }).ToList();
            var masks = OnMasks(d, m => new Surface(r.W, r.H, m.CopyRect(r)));
            d.Structural("Crop to selection", () => { d.W = r.W; d.H = r.H; for (int i = 0; i < d.Layers.Count; i++) { d.Layers[i].S = news[i]; d.Layers[i].Mask = masks[i]; d.Layers[i].Text = sel.IsRect ? Shifted(d.Layers[i].Text, -r.X, -r.Y) : null; } d.Comp = new uint[r.W * r.H]; d.Sel = null; }, true);
        }

        // ---- layers
        public static void AddLayer(Document d)
        {
            var l = new Layer(d.NextLayerName(), new Surface(d.W, d.H));
            d.Structural("Add layer", () => { d.Layers.Insert(d.Active + 1, l); d.Active = d.Active + 1; });
        }
        public static void AddLayer(Document d, Surface s, string name)
        {
            var l = new Layer(name ?? d.NextLayerName(), s);
            d.Structural("Add layer", () => { d.Layers.Insert(d.Active + 1, l); d.Active = d.Active + 1; });
        }
        public static void DeleteLayer(Document d)
        {
            if (d.Layers.Count <= 1) return;
            int i = d.Active;
            d.Structural("Delete layer", () => { d.Layers.RemoveAt(i); d.Active = Math.Min(i, d.Layers.Count - 1) - (i > 0 && i >= d.Layers.Count ? 0 : 0); if (d.Active >= d.Layers.Count) d.Active = d.Layers.Count - 1; });
        }
        public static void DuplicateLayer(Document d)
        {
            var src = d.ActiveLayer; var l = src.Duplicate(src.Name + " copy");
            d.Structural("Duplicate layer", () => { d.Layers.Insert(d.Active + 1, l); d.Active = d.Active + 1; });
        }
        // +1 = up (towards the top of the stack)
        public static void MoveLayer(Document d, int dir)
        {
            int i = d.Active, j = i + dir; if (j < 0 || j >= d.Layers.Count) return;
            d.Structural(dir > 0 ? "Move layer up" : "Move layer down", () => { var l = d.Layers[i]; d.Layers.RemoveAt(i); d.Layers.Insert(j, l); d.Active = j; });
        }
        // the active layer blended into the one below (with its opacity and blend mode)
        public static void MergeDown(Document d)
        {
            int i = d.Active; if (i <= 0) return;
            var top = d.Layers[i]; var below = d.Layers[i - 1];
            // v1.7: both masks become part of the pixels (a mask that's turned off just goes)
            var merged = below.Masking == null ? below.S.Clone() : Masks.Seen(below); var ts = top.Visible ? Masks.Seen(top) : top.S;
            if (top.Visible) Parallel.For(0, d.H, y => { int row = y * d.W; for (int x = 0; x < d.W; x++) merged.P[row + x] = Px.Over(merged.P[row + x], ts.P[row + x], top.Opacity, top.Mode); });
            d.Structural("Merge layer down", () => { below.S = merged; below.Mask = null; below.MaskOff = false; below.Text = null; d.Layers.RemoveAt(i); d.Active = i - 1; });
        }
        public static void Flatten(Document d)
        {
            if (d.Layers.Count == 1 && d.Layers[0].Opacity == 255 && d.Layers[0].Visible && d.Layers[0].Mask == null) return;
            var flat = d.Flatten();
            var l = new Layer("Background", flat);
            d.Structural("Flatten", () => { d.Layers = new List<Layer> { l }; d.Active = 0; });
        }
        // v1.5: a text layer moved with the canvas (canvas size, crop) stays editable
        static TextInfo Shifted(TextInfo t, int dx, int dy) { if (t == null) return null; var o = t.Copy(); o.X += dx; o.Y += dy; return o; }
        // v1.5: a layer's frame delay (animated GIF) - one undo step
        public static void SetLayerDelay(Document d, Layer l, int ms)
        {
            ms = Math.Max(10, Math.Min(60000, ms)); if (l.Delay == ms) return;
            d.Structural("Frame delay", () => l.Delay = ms);
        }
        public static void SetLayerProps(Document d, Layer l, string name, int opacity, BlendMode mode, bool visible, int delay, string undoName)
        {
            delay = Math.Max(10, Math.Min(60000, delay));
            if (l.Name == name && l.Opacity == opacity && l.Mode == mode && l.Visible == visible && l.Delay == delay) return;
            d.Structural(undoName, () => { l.Name = name; l.Opacity = Math.Max(0, Math.Min(255, opacity)); l.Mode = mode; l.Visible = visible; l.Delay = delay; });
        }
        public static void SetLayerProps(Document d, Layer l, string name, int opacity, BlendMode mode, bool visible, string undoName)
        {
            if (l.Name == name && l.Opacity == opacity && l.Mode == mode && l.Visible == visible) return;
            d.Structural(undoName, () => { l.Name = name; l.Opacity = Math.Max(0, Math.Min(255, opacity)); l.Mode = mode; l.Visible = visible; });
        }
    }
}
