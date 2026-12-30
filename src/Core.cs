// Hallow Paint - the image model: 32-bit straight-alpha pixels (uint 0xAARRGGBB, which is Bgra32 in memory), layers with opacity,
// blend mode (v1.6: 13 of them, see Blend.cs), visibility and an optional mask (v1.7, see Masks.cs), the composite, and a selection
// mask. Pure code - the tests check every number here exactly.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace HallowPaint
{
    public struct PxRect
    {
        public int X, Y, W, H;
        public PxRect(int x, int y, int w, int h) { X = x; Y = y; W = Math.Max(0, w); H = Math.Max(0, h); }
        public int Right { get { return X + W; } }
        public int Bottom { get { return Y + H; } }
        public bool IsEmpty { get { return W <= 0 || H <= 0; } }
        public long Area { get { return (long)W * H; } }
        public static PxRect LTRB(int l, int t, int r, int b) { return new PxRect(l, t, r - l, b - t); }
        public PxRect Intersect(PxRect o)
        {
            int l = Math.Max(X, o.X), t = Math.Max(Y, o.Y), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
            return r <= l || b <= t ? new PxRect() : LTRB(l, t, r, b);
        }
        public PxRect Union(PxRect o)
        {
            if (IsEmpty) return o; if (o.IsEmpty) return this;
            return LTRB(Math.Min(X, o.X), Math.Min(Y, o.Y), Math.Max(Right, o.Right), Math.Max(Bottom, o.Bottom));
        }
        public PxRect Inflate(int n) { return LTRB(X - n, Y - n, Right + n, Bottom + n); }
        public bool Contains(int x, int y) { return x >= X && y >= Y && x < Right && y < Bottom; }
        // the pixels a floating-point rectangle touches
        public static PxRect Around(Rect r) { if (r.IsEmpty) return new PxRect(); return LTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top), (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom)); }
        public override string ToString() { return X + "," + Y + " " + W + "x" + H; }
    }

    // v1.6: Darken and on. The order is the blend lists' order; Hue and on work on the whole colour instead of channel by channel.
    public enum BlendMode { Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, Difference, Hue, Saturation, Color, Luminosity }

    public static class Px
    {
        public const uint Transparent = 0;
        public static uint Argb(int a, int r, int g, int b) { return (uint)((a << 24) | (r << 16) | (g << 8) | b); }
        public static uint Rgb(int r, int g, int b) { return Argb(255, r, g, b); }
        public static int A(uint c) { return (int)(c >> 24); }
        public static int R(uint c) { return (int)((c >> 16) & 255); }
        public static int G(uint c) { return (int)((c >> 8) & 255); }
        public static int B(uint c) { return (int)(c & 255); }
        public static uint WithAlpha(uint c, int a) { return (c & 0xFFFFFF) | ((uint)a << 24); }
        public static Color ToColor(uint c) { return Color.FromArgb((byte)A(c), (byte)R(c), (byte)G(c), (byte)B(c)); }
        public static uint FromColor(Color c) { return Argb(c.A, c.R, c.G, c.B); }
        public static string Hex(uint c) { return A(c) == 255 ? "#" + (c & 0xFFFFFF).ToString("X6") : "#" + c.ToString("X8"); }
        // "#RGB", "#RRGGBB", "#AARRGGBB" (the # is optional)
        public static bool TryHex(string s, out uint c)
        {
            c = 0; if (s == null) return false; s = s.Trim().TrimStart('#');
            if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            uint v; if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            if (s.Length == 6) { c = 0xFF000000 | v; return true; }
            if (s.Length == 8) { c = v; return true; }
            return false;
        }
        // v / 255, rounded to nearest (exact for 0..65535)
        public static int Div255(int v) { v += 128; return (v + (v >> 8)) >> 8; }
        static int Clamp(int v) { return v < 0 ? 0 : v > 255 ? 255 : v; }

        // the separable blend functions B(backdrop, source), 0..255 (W3C Compositing and Blending)
        public static int BlendChannel(BlendMode m, int cb, int cs)
        {
            switch (m)
            {
                case BlendMode.Multiply: return Div255(cb * cs);
                case BlendMode.Screen: return cb + cs - Div255(cb * cs);
                case BlendMode.Overlay: return cb <= 127 ? Div255(2 * cs * cb) : 255 - Div255(2 * (255 - cs) * (255 - cb));
                case BlendMode.Darken: return cb < cs ? cb : cs;
                case BlendMode.Lighten: return cb > cs ? cb : cs;
                case BlendMode.ColorDodge: return cb == 0 ? 0 : cb + cs >= 255 ? 255 : (cb * 255 + ((255 - cs) >> 1)) / (255 - cs);
                case BlendMode.ColorBurn: return cb == 255 ? 255 : cb + cs <= 255 ? 0 : 255 - ((255 - cb) * 255 + (cs >> 1)) / cs;
                case BlendMode.Difference: return cb > cs ? cb - cs : cs - cb;
                default: return cs;
            }
        }
        // src composited over dst with the layer's opacity (0..255) and blend mode, straight alpha in and out:
        //   Cs' = (1 - ab) Cs + ab B(Cb, Cs);  ao = as + ab (1 - as);  Co = (as Cs' + (1 - as) ab Cb) / ao
        public static uint Over(uint dst, uint src, int opacity, BlendMode mode)
        {
            int sa = (int)(src >> 24); if (opacity != 255) sa = Div255(sa * opacity);
            if (sa == 0) return dst;
            int da = (int)(dst >> 24);
            if (da == 0) return ((uint)sa << 24) | (src & 0xFFFFFF);
            if (sa == 255 && mode == BlendMode.Normal) return src | 0xFF000000;
            int ao255 = sa * 255 + da * (255 - sa);       // 255 x the result alpha (exact)
            int k = (255 - sa) * da;
            uint o = (uint)Div255(ao255) << 24;
            bool whole = mode >= BlendMode.Hue; uint bc = whole ? Blend.Color(mode, dst, src) : 0;   // v1.6
            for (int sh = 0; sh <= 16; sh += 8)
            {
                int cs = (int)((src >> sh) & 255), cb = (int)((dst >> sh) & 255);
                int bl = mode == BlendMode.Normal ? cs : whole ? (int)((bc >> sh) & 255) : BlendChannel(mode, cb, cs);
                int csp = (255 - da) * cs + da * bl;     // 255 x Cs'
                int num = sa * csp + k * cb;             // 255 x 255 x ao x Co
                int co = (num + ao255 / 2) / ao255;
                o |= (uint)Clamp(co) << sh;
            }
            return o;
        }
        // a straight-alpha mix of a toward b by t / 255, done premultiplied (no dark fringes at transparent edges)
        public static uint Lerp(uint a, uint b, int t)
        {
            if (t <= 0) return a; if (t >= 255) return b;
            int aa = A(a), ba = A(b), u = 255 - t;
            int oa255 = aa * u + ba * t; if (oa255 == 0) return 0;
            uint o = (uint)Div255(oa255) << 24;
            for (int sh = 0; sh <= 16; sh += 8)
            {
                int ca = (int)((a >> sh) & 255), cb = (int)((b >> sh) & 255);
                int c = (ca * aa * u + cb * ba * t + oa255 / 2) / oa255;
                o |= (uint)Clamp(c) << sh;
            }
            return o;
        }
        // the largest channel difference (alpha included); two fully transparent pixels count as equal
        public static int Diff(uint a, uint b)
        {
            if ((a >> 24) == 0 && (b >> 24) == 0) return 0;
            int d = Math.Abs(A(a) - A(b));
            d = Math.Max(d, Math.Abs(R(a) - R(b))); d = Math.Max(d, Math.Abs(G(a) - G(b))); return Math.Max(d, Math.Abs(B(a) - B(b)));
        }
        public static int Luma(uint c) { return (R(c) * 299 + G(c) * 587 + B(c) * 114 + 500) / 1000; }
    }

    // one layer's pixels
    public class Surface
    {
        public const int MaxSide = 32768;
        public const long MaxPixels = 16384L * 16384L;   // 1 GB per layer
        public readonly int W, H;
        public readonly uint[] P;
        public Surface(int w, int h)
        {
            if (w < 1 || h < 1 || w > MaxSide || h > MaxSide || (long)w * h > MaxPixels) throw new ArgumentException("Images can be up to " + MaxSide + " pixels a side and 268 megapixels.");
            W = w; H = h; P = new uint[w * h];
        }
        public Surface(int w, int h, uint[] px) { if (px.Length != w * h) throw new ArgumentException("size"); W = w; H = h; P = px; }
        public long Bytes { get { return (long)W * H * 4; } }
        public PxRect Bounds { get { return new PxRect(0, 0, W, H); } }
        public uint this[int x, int y] { get { return P[y * W + x]; } set { P[y * W + x] = value; } }
        public Surface Clone() { var s = new Surface(W, H); Buffer.BlockCopy(P, 0, s.P, 0, P.Length * 4); return s; }
        public void Fill(uint c) { for (int i = 0; i < P.Length; i++) P[i] = c; }
        public uint[] CopyRect(PxRect r)
        {
            r = r.Intersect(Bounds); var d = new uint[r.W * r.H];
            for (int y = 0; y < r.H; y++) Buffer.BlockCopy(P, ((r.Y + y) * W + r.X) * 4, d, y * r.W * 4, r.W * 4);
            return d;
        }
        public void PutRect(PxRect r, uint[] d)
        {
            for (int y = 0; y < r.H; y++) Buffer.BlockCopy(d, y * r.W * 4, P, ((r.Y + y) * W + r.X) * 4, r.W * 4);
        }
        public bool SameAs(Surface o) { if (o == null || o.W != W || o.H != H) return false; for (int i = 0; i < P.Length; i++) if (P[i] != o.P[i]) return false; return true; }
    }

    public class Layer
    {
        public string Name;
        public Surface S;
        public int Opacity = 255;
        public BlendMode Mode = BlendMode.Normal;
        public bool Visible = true;
        // v1.5: an editable text layer (null = plain pixels). S always holds the text drawn, so everything else (the composite, saving
        // flat, thumbnails) just works; editing the text draws S again. Treated as read-only - an edit puts in a new TextInfo.
        public TextInfo Text;
        // v1.5: how long this layer shows as a frame of an animated GIF (milliseconds)
        public int Delay = DefaultDelay;
        public const int DefaultDelay = 100;
        // v1.7: a layer mask (null = none): solid greys the size of S, white shows and black hides. Off = kept, but not at work.
        public Surface Mask; public bool MaskOff;
        public Surface Masking { get { return MaskOff ? null : Mask; } }
        public bool IsText { get { return Text != null; } }
        public Layer(string name, Surface s) { Name = name; S = s; }
        public Layer Duplicate(string name) { return new Layer(name, S.Clone()) { Opacity = Opacity, Mode = Mode, Visible = Visible, Text = Text, Delay = Delay, Mask = Mask == null ? null : Mask.Clone(), MaskOff = MaskOff }; }
        public static string ModeName(BlendMode m) { return Blend.Name(m); }
        public static BlendMode ParseMode(string s) { return Blend.Parse(s); }
    }

    public enum SelMode { Replace, Add, Subtract, Intersect }

    // a mask the size of the image; null on the document = everything. 0 = out, 255 = in; v1.2: values in between are partly selected
    // (feathered / anti-aliased edges) and every tool scales its effect by them.
    public class Selection
    {
        public readonly int W, H;
        public readonly byte[] M;
        public PxRect Bounds;
        public bool IsRect;   // a plain rectangle (crop keeps every pixel inside)
        public Selection(int w, int h) { W = w; H = h; M = new byte[w * h]; }
        public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H && M[y * W + x] != 0; }
        public long Bytes { get { return M.Length; } }
        public bool IsEmpty { get { return Bounds.IsEmpty; } }
        public void ComputeBounds()
        {
            int l = W, t = H, r = -1, b = -1;
            for (int y = 0; y < H; y++)
            {
                int row = y * W, first = -1, last = -1;
                for (int x = 0; x < W; x++) if (M[row + x] != 0) { if (first < 0) first = x; last = x; }
                if (first < 0) continue;
                if (first < l) l = first; if (last > r) r = last; if (y < t) t = y; b = y;
            }
            Bounds = r < 0 ? new PxRect() : PxRect.LTRB(l, t, r + 1, b + 1);
        }
        public Selection Clone() { var s = new Selection(W, H); Buffer.BlockCopy(M, 0, s.M, 0, M.Length); s.Bounds = Bounds; s.IsRect = IsRect; return s; }

        public static Selection Rect(int w, int h, PxRect r)
        {
            var s = new Selection(w, h); var c = r.Intersect(new PxRect(0, 0, w, h));
            for (int y = c.Y; y < c.Bottom; y++) for (int x = c.X; x < c.Right; x++) s.M[y * w + x] = 255;
            s.Bounds = c; s.IsRect = true; return s;
        }
        public static Selection All(int w, int h) { return Rect(w, h, new PxRect(0, 0, w, h)); }
        // pixel centres inside the ellipse that fits r
        public static Selection Ellipse(int w, int h, PxRect r)
        {
            var s = new Selection(w, h); if (r.IsEmpty) return s;
            double cx = r.X + r.W / 2.0, cy = r.Y + r.H / 2.0, rx = r.W / 2.0, ry = r.H / 2.0;
            var c = r.Intersect(new PxRect(0, 0, w, h));
            for (int y = c.Y; y < c.Bottom; y++)
            {
                double dy = (y + 0.5 - cy) / ry;
                for (int x = c.X; x < c.Right; x++) { double dx = (x + 0.5 - cx) / rx; if (dx * dx + dy * dy <= 1.0) s.M[y * w + x] = 255; }
            }
            s.ComputeBounds(); return s;
        }
        // even-odd fill at pixel centres (the lasso)
        public static Selection Polygon(int w, int h, IList<Point> pts)
        {
            var s = new Selection(w, h); if (pts == null || pts.Count < 3) return s;
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var p in pts) { minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
            int y0 = Math.Max(0, (int)Math.Floor(minY)), y1 = Math.Min(h - 1, (int)Math.Ceiling(maxY));
            var xs = new List<double>();
            for (int y = y0; y <= y1; y++)
            {
                double sy = y + 0.5; xs.Clear();
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                {
                    Point a = pts[i], b = pts[j];
                    if ((a.Y <= sy && b.Y > sy) || (b.Y <= sy && a.Y > sy)) xs.Add(a.X + (sy - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int xa = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5)), xb = Math.Min(w - 1, (int)Math.Floor(xs[k + 1] - 0.5));
                    for (int x = xa; x <= xb; x++) s.M[y * w + x] = 255;
                }
            }
            s.ComputeBounds(); return s;
        }
        public static Selection FromMask(int w, int h, byte[] m) { var s = new Selection(w, h); Buffer.BlockCopy(m, 0, s.M, 0, m.Length); s.ComputeBounds(); return s; }

        // v1.2: smooth (anti-aliased) edges - each pixel gets the share of it inside the shape: exact across, 4 samples down
        public static Selection Ellipse(int w, int h, PxRect r, bool smooth)
        {
            if (!smooth) return Ellipse(w, h, r);
            var s = new Selection(w, h); if (r.IsEmpty) return s;
            double cx = r.X + r.W / 2.0, cy = r.Y + r.H / 2.0, rx = r.W / 2.0, ry = r.H / 2.0;
            Coverage(s, Math.Max(0, r.Y), Math.Min(h, r.Bottom), (sy, spans) =>
            {
                double t = (sy - cy) / ry; if (t <= -1 || t >= 1) return;
                double hw = rx * Math.Sqrt(1 - t * t); spans.Add(cx - hw); spans.Add(cx + hw);
            });
            return s;
        }
        public static Selection Polygon(int w, int h, IList<Point> pts, bool smooth)
        {
            if (!smooth) return Polygon(w, h, pts);
            var s = new Selection(w, h); if (pts == null || pts.Count < 3) return s;
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var p in pts) { minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
            Coverage(s, Math.Max(0, (int)Math.Floor(minY)), Math.Min(h, (int)Math.Ceiling(maxY) + 1), (sy, xs) =>
            {
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                {
                    Point a = pts[i], b = pts[j];
                    if ((a.Y <= sy && b.Y > sy) || (b.Y <= sy && a.Y > sy)) xs.Add(a.X + (sy - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                xs.Sort();
            });
            return s;
        }
        // rows y0..y1: spans(subRowY, list) fills in pairs of x (in, out); four sub-rows per pixel row, horizontal coverage exact
        static void Coverage(Selection s, int y0, int y1, Action<double, List<double>> spans)
        {
            int w = s.W; var row = new double[w + 1]; var xs = new List<double>();
            for (int y = y0; y < y1; y++)
            {
                Array.Clear(row, 0, row.Length);
                for (int k = 0; k < 4; k++)
                {
                    xs.Clear(); spans(y + (k + 0.5) / 4, xs);
                    for (int i = 0; i + 1 < xs.Count; i += 2)
                    {
                        double a = Math.Max(0, xs[i]), b = Math.Min(w, xs[i + 1]); if (b <= a) continue;
                        int ia = (int)Math.Floor(a), ib = (int)Math.Floor(b);
                        if (ia == ib) { row[ia] += (b - a) / 4; continue; }
                        row[ia] += (ia + 1 - a) / 4;
                        for (int x = ia + 1; x < ib; x++) row[x] += 0.25;
                        if (ib < w) row[ib] += (b - ib) / 4;
                    }
                }
                int line = y * w;
                for (int x = 0; x < w; x++) { double v = row[x]; if (v > 0) s.M[line + x] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }
            }
            s.ComputeBounds();
        }

        // this selection (null = none) combined with a new one. Partly selected pixels: add = the larger, subtract = what's left,
        // intersect = the smaller (the same as or / and-not / and for hard edges)
        public static Selection Combine(Selection old, Selection add, SelMode mode)
        {
            if (mode == SelMode.Replace || old == null) { if (mode == SelMode.Subtract || mode == SelMode.Intersect) return old == null ? null : old; return add; }
            var o = old.Clone(); o.IsRect = false;
            for (int i = 0; i < o.M.Length; i++)
            {
                int a = o.M[i], b = add.M[i];
                int r = mode == SelMode.Add ? Math.Max(a, b) : mode == SelMode.Subtract ? Math.Min(a, 255 - b) : Math.Min(a, b);
                o.M[i] = (byte)r;
            }
            o.ComputeBounds(); return o.IsEmpty ? null : o;
        }
        public Selection Inverted() { var o = new Selection(W, H); for (int i = 0; i < M.Length; i++) o.M[i] = (byte)(255 - M[i]); o.ComputeBounds(); return o; }
        public Selection Offset(int dx, int dy)
        {
            var o = new Selection(W, H);
            for (int y = Bounds.Y; y < Bounds.Bottom; y++)
            {
                int ny = y + dy; if (ny < 0 || ny >= H) continue;
                for (int x = Bounds.X; x < Bounds.Right; x++) { int nx = x + dx; if (nx >= 0 && nx < W && M[y * W + x] != 0) o.M[ny * W + nx] = M[y * W + x]; }
            }
            o.ComputeBounds(); o.IsRect = IsRect; return o;
        }
        // true when every pixel inside the bounds is fully selected (a plain rectangle)
        public bool AllFull()
        {
            if (IsEmpty) return false;
            for (int y = Bounds.Y; y < Bounds.Bottom; y++) for (int x = Bounds.X; x < Bounds.Right; x++) if (M[y * W + x] != 255) return false;
            return true;
        }
        // the share of a pixel that's selected, 0..255 (no selection = everything)
        public static int At(Selection s, int i) { return s == null ? 255 : s.M[i]; }
    }

    // ---------------------------------------------------------------- the document
    public class Document
    {
        public int W, H;
        public List<Layer> Layers = new List<Layer>();
        int active;
        public int Active { get { return active; } set { active = Math.Max(0, Math.Min(Layers.Count - 1, value)); LeaveMask(); } }
        public Layer ActiveLayer { get { return Layers[active]; } }
        // v1.7: painting on the active layer's mask instead of its pixels. Picking another layer goes back to pixels.
        Layer maskLayer;
        void LeaveMask() { if (maskLayer != null && (Layers.Count == 0 || Layers[active] != maskLayer)) maskLayer = null; }
        public bool OnMask { get { return maskLayer != null && maskLayer == Layers[active] && maskLayer.Mask != null; } }
        public Surface Target { get { return OnMask ? maskLayer.Mask : ActiveLayer.S; } }
        public void EditMask(bool on)
        {
            var l = on && ActiveLayer.Mask != null ? ActiveLayer : null; if (l == maskLayer) return;
            Settle(); maskLayer = l; FireStructure();
        }
        // there is more here than a flat picture can hold (only .hpaint keeps it)
        public bool HasLayers { get { return Layers.Count > 1 || Layers.Exists(l => l.Mask != null); } }
        public string OpenNote;      // something to tell after opening (null = nothing)
        public uint[] Comp;          // the visible layers flattened (straight alpha)
        public Selection Sel;        // null = no selection (tools work everywhere)
        public readonly History History;
        public string Path;          // where it was opened from / saved to (null = new)
        public string Name { get { return Path == null ? (Untitled ?? "Untitled") : System.IO.Path.GetFileName(Path); } }
        public string Untitled;
        // v1.4: the opened file's photo details (EXIF / GPS / XMP, frozen) and the kind of file they came from, and its resolution
        // (printing at actual size; saved back into the file)
        public System.Windows.Media.Imaging.BitmapMetadata Meta; public string MetaKind;
        public double DpiX = 96, DpiY = 96;
        // v1.5: save the layers as the frames of an animated GIF (bottom layer = first frame); on for a GIF opened with several frames
        public bool Animated;
        public bool Dirty { get { return History.Dirty; } }
        public event Action<PxRect> Changed;   // pixels in this rectangle changed (the composite is already up to date)
        public event Action Structure;         // layers, their settings, the size or the selection changed
        byte[] scratch;

        public Document(int w, int h)
        {
            W = w; H = h; History = new History(this);
            Comp = new uint[checked(w * h)];
        }
        public static Document New(int w, int h, uint background)
        {
            var d = new Document(w, h);
            var s = new Surface(w, h); if (background != 0) s.Fill(background);
            d.Layers.Add(new Layer("Background", s)); d.RecomposeAll(); return d;
        }
        public static Document FromSurface(Surface s, string layerName)
        {
            var d = new Document(s.W, s.H); d.Layers.Add(new Layer(layerName ?? "Background", s)); d.RecomposeAll(); return d;
        }
        public PxRect Bounds { get { return new PxRect(0, 0, W, H); } }
        public long PixelBytes { get { long b = 0; foreach (var l in Layers) b += l.S.Bytes + (l.Mask == null ? 0 : l.Mask.Bytes); return b; } }
        // a coverage buffer the brush tools share (one byte per pixel, cleared after each stroke)
        public byte[] Scratch { get { if (scratch == null || scratch.Length != W * H) scratch = new byte[W * H]; return scratch; } }
        public string NextLayerName() { for (int i = Layers.Count + 1; ; i++) { var n = "Layer " + i; if (!Layers.Exists(l => l.Name == n)) return n; } }

        // ---- the composite
        public void Recompose(PxRect r)
        {
            r = r.Intersect(Bounds); if (r.IsEmpty) return;
            var vis = Layers.FindAll(l => l.Visible && l.Opacity > 0);
            Action<int> row = y =>
            {
                int start = y * W + r.X, end = start + r.W;
                bool first = true;
                foreach (var l in vis)
                {
                    var p = l.S.P; int op = l.Opacity; var m = l.Mode; var mk = l.Masking;
                    if (mk != null) { Masks.Row(Comp, start, end, p, mk.P, op, m, first); first = false; continue; }   // v1.7
                    if (first)
                    {
                        if (op == 255) Buffer.BlockCopy(p, start * 4, Comp, start * 4, r.W * 4);
                        else for (int i = start; i < end; i++) { uint c = p[i]; Comp[i] = Px.WithAlpha(c, Px.Div255((int)(c >> 24) * op)); }
                        first = false; continue;
                    }
                    for (int i = start; i < end; i++)
                    {
                        uint s = p[i]; if ((s >> 24) == 0) continue;
                        if (op == 255 && m == BlendMode.Normal && (s >> 24) == 255) { Comp[i] = s; continue; }
                        Comp[i] = Px.Over(Comp[i], s, op, m);
                    }
                }
                if (first) Array.Clear(Comp, start, r.W);
            };
            if (r.Area > 40000) Parallel.For(r.Y, r.Bottom, row); else for (int y = r.Y; y < r.Bottom; y++) row(y);
        }
        public void RecomposeAll() { if (Comp == null || Comp.Length != W * H) Comp = new uint[W * H]; Recompose(Bounds); }
        public void Touch(PxRect r) { r = r.Intersect(Bounds); if (r.IsEmpty) return; Recompose(r); var h = Changed; if (h != null) h(r); }
        public void TouchAll() { RecomposeAll(); var h = Changed; if (h != null) h(Bounds); }
        public void FireStructure() { var h = Structure; if (h != null) h(); }
        public Surface Flatten() { RecomposeAll(); var s = new Surface(W, H); Buffer.BlockCopy(Comp, 0, s.P, 0, Comp.Length * 4); return s; }

        // ---- structural snapshots (layers, sizes) for undo
        public DocState Capture()
        {
            var st = new DocState { W = W, H = H, Active = active };
            foreach (var l in Layers) st.Layers.Add(new LayerState { L = l, Name = l.Name, S = l.S, Opacity = l.Opacity, Mode = l.Mode, Visible = l.Visible, Text = l.Text, Delay = l.Delay, Mask = l.Mask, MaskOff = l.MaskOff });
            return st;
        }
        public void Restore(DocState st)
        {
            bool resized = st.W != W || st.H != H;
            W = st.W; H = st.H; Layers = new List<Layer>();
            foreach (var ls in st.Layers) { var l = ls.L; l.Name = ls.Name; l.S = ls.S; l.Opacity = ls.Opacity; l.Mode = ls.Mode; l.Visible = ls.Visible; l.Text = ls.Text; l.Delay = ls.Delay; l.Mask = ls.Mask; l.MaskOff = ls.MaskOff; Layers.Add(l); }
            active = Math.Max(0, Math.Min(Layers.Count - 1, st.Active)); LeaveMask();
            if (resized) { Comp = new uint[W * H]; scratch = null; }
            RecomposeAll();
        }

        // one undoable change of layers / size: change() runs now, the before and after states are kept
        public void Structural(string name, Action change) { Structural(name, change, false); }
        // v1.2: runs before a layer / selection change (the canvas finishes a free transform first)
        public Action BeforeEdit;
        public void Settle() { var h = BeforeEdit; if (h != null) h(); }
        public void Structural(string name, Action change, bool selectionToo)
        {
            Settle();
            var before = Capture(); var selBefore = Sel;
            change();
            var after = Capture();
            var e = new UndoEntry { Name = name, Before = before, After = after };
            if (selectionToo || Sel != selBefore) { e.HasSel = true; e.SelBefore = selBefore; e.SelAfter = Sel; }
            History.Push(e);
            TouchAll(); FireStructure();
        }
        public void SetSelection(Selection s, string name)
        {
            Settle();
            if (s != null && s.IsEmpty) s = null;
            if (s == Sel) return;
            History.Push(new UndoEntry { Name = name, HasSel = true, SelBefore = Sel, SelAfter = s });
            Sel = s; FireStructure();
        }
    }

    public class LayerState { public Layer L; public string Name; public Surface S; public int Opacity; public BlendMode Mode; public bool Visible; public TextInfo Text; public int Delay; public Surface Mask; public bool MaskOff; }
    public class DocState
    {
        public int W, H, Active;
        public List<LayerState> Layers = new List<LayerState>();
    }
}
