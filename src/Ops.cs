// Hallow Paint - what the tools do to pixels, without any UI: brush / eraser / clone / blur / pixelate strokes, the pencil, fill,
// shapes and text (drawn by WPF, then blended in), the magic wand, the colour picker, moving the selected pixels, delete / fill
// selection. Each operation backs up only the tiles it touches and ends with one undo step. The tests drive these directly.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    public enum StrokeKind { Brush, Eraser, Clone, Blur, Pixelate, Smudge, Recolor }

    public class BrushSettings
    {
        public double Size = 20;          // px (diameter)
        public double Hardness = 0.75;    // 0..1
        public double Opacity = 1.0;      // 0..1
        public bool Antialias = true;
        public bool PressureSize = true;  // a pen's pressure scales the size (mice always draw at full size)
        public bool PressureOpacity;
        public int Strength = 6;          // blur radius / pixelate block size
        public double Spacing = 0.15;     // v1.2: the distance between dabs, as a share of the diameter
        public double Scatter;            // v1.2: dabs land up to this share of the diameter away from the line
        public double Smudge = 0.5;       // v1.2: smudge strength 0..1 (how much colour the brush drags along)
        public int Tolerance = 76;        // v1.2: recolour - how different (0..255) a colour can be and still be replaced
        public BrushSettings Copy() { return (BrushSettings)MemberwiseClone(); }
    }

    // one stroke of a round-tipped tool. Coverage builds up to the maximum of the dabs (not the sum), so a 50% brush stays 50% where
    // its own dabs overlap; the colour is always mixed with the pixels from before the stroke.
    public class Stroke
    {
        readonly Document doc; readonly Surface s; readonly TileBackup bk; readonly byte[] cov; readonly Selection sel; readonly bool onMask;
        public readonly StrokeKind Kind; public readonly BrushSettings B; public readonly uint Color;
        public int CloneDx, CloneDy;       // clone: the source is this far from the brush
        public uint Target;                // recolour: the colour being replaced
        Point last; double lastP, carry; bool begun;
        readonly Random scatter = new Random(1207);   // fixed seed: the same stroke scatters the same way (tests)
        uint[] pick; int pickN;            // smudge: the colour the brush carries (brush-sized, centred on the dab)
        public PxRect Dirty;               // everything changed so far
        readonly Dictionary<long, uint> blocks = new Dictionary<long, uint>();   // pixelate: block averages (from the untouched pixels)

        public Stroke(Document d, StrokeKind kind, BrushSettings b, uint color)
        {
            doc = d; s = d.Target; onMask = d.OnMask; bk = new TileBackup(s); cov = d.Scratch; sel = d.Sel; Kind = kind; B = b; Color = onMask ? Masks.Ink(color) : color;
        }
        public double RadiusAt(double pressure)
        {
            double r = B.Size / 2.0;
            if (B.PressureSize) r *= Math.Max(0.08, Math.Min(1, pressure));
            return Math.Max(0.5, r);
        }
        public PxRect Begin(Point p, double pressure)
        {
            begun = true; last = p; lastP = pressure; carry = 0;
            Scattered(p.X, p.Y, pressure); return Dirty;
        }
        PxRect Scattered(double x, double y, double pressure)
        {
            if (B.Scatter > 0)
            {
                double r = RadiusAt(pressure) * 2 * B.Scatter * Math.Sqrt(scatter.NextDouble()), a = scatter.NextDouble() * Math.PI * 2;
                x += Math.Cos(a) * r; y += Math.Sin(a) * r;
            }
            return Dab(x, y, pressure);
        }
        // the pixels changed by this move
        public PxRect MoveTo(Point p, double pressure)
        {
            if (!begun) return Begin(p, pressure);
            var changed = new PxRect();
            double dx = p.X - last.X, dy = p.Y - last.Y, dist = Math.Sqrt(dx * dx + dy * dy);
            double t = 0;
            while (true)
            {
                double pr = lastP + (pressure - lastP) * (dist <= 0 ? 1 : Math.Min(1, t / dist));
                double step = Math.Max(1.0, RadiusAt(pr) * 2 * Math.Max(0.01, B.Spacing));
                double need = step - carry;
                if (t + need > dist) { carry += dist - t; break; }
                t += need; carry = 0;
                double k = dist <= 0 ? 1 : t / dist;
                changed = changed.Union(Scattered(last.X + dx * k, last.Y + dy * k, lastP + (pressure - lastP) * k));
            }
            last = p; lastP = pressure;
            return changed;
        }
        PxRect Dab(double cx, double cy, double pressure)
        {
            double r = RadiusAt(pressure);
            double op = B.Opacity * (B.PressureOpacity ? Math.Max(0, Math.Min(1, pressure)) : 1);
            int op255 = (int)Math.Round(op * 255);
            var box = PxRect.LTRB((int)Math.Floor(cx - r - 1), (int)Math.Floor(cy - r - 1), (int)Math.Ceiling(cx + r + 1), (int)Math.Ceiling(cy + r + 1)).Intersect(s.Bounds);
            if (sel != null) box = box.Intersect(sel.Bounds);
            if (box.IsEmpty || op255 == 0) return new PxRect();
            bk.Ensure(Kind == StrokeKind.Clone ? box.Union(new PxRect(box.X + CloneDx, box.Y + CloneDy, box.W, box.H)) : box);
            double soft = B.Antialias ? Math.Max(1.0, r * (1 - B.Hardness)) : 1;
            int W = s.W;
            int icx = (int)Math.Floor(cx), icy = (int)Math.Floor(cy);
            if (Kind == StrokeKind.Smudge && pick == null) PickUp(icx, icy);
            int k255 = (int)Math.Round(Math.Max(0, Math.Min(1, B.Smudge)) * op255);
            for (int y = box.Y; y < box.Bottom; y++)
            {
                double ddy = y + 0.5 - cy;
                for (int x = box.X; x < box.Right; x++)
                {
                    double ddx = x + 0.5 - cx, d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    double a;
                    if (!B.Antialias) a = d <= r ? 1 : 0;
                    else { a = (r + 0.5 - d) / soft; if (a <= 0) continue; if (a > 1) a = 1; if (soft > 1) a = a * a * (3 - 2 * a); }
                    int ia = (int)(a * 255 + 0.5); if (ia == 0) continue;
                    int i = y * W + x;
                    if (sel != null && sel.M[i] == 0) continue;
                    if (Kind == StrokeKind.Smudge) { SmudgePixel(x, y, i, icx, icy, sel == null ? ia : Px.Div255(ia * sel.M[i]), k255); continue; }
                    if (ia <= cov[i]) continue;
                    cov[i] = (byte)ia;
                    int eff = Px.Div255(ia * op255);
                    if (sel != null) eff = Px.Div255(eff * sel.M[i]);   // partly selected pixels get part of the paint
                    s.P[i] = Mix(x, y, bk.Orig(x, y), eff);
                }
            }
            Dirty = Dirty.Union(box);
            return box;
        }
        // smudge: the brush carries colour - each dab mixes what it carries into the picture, then picks up some of the picture
        void PickUp(int icx, int icy)
        {
            pickN = (int)Math.Ceiling(B.Size) + 5; pick = new uint[pickN * pickN]; int h = pickN / 2;
            for (int j = 0; j < pickN; j++)
                for (int i = 0; i < pickN; i++)
                {
                    int x = icx - h + i, y = icy - h + j;
                    if (onMask) { x = Math.Max(0, Math.Min(s.W - 1, x)); y = Math.Max(0, Math.Min(s.H - 1, y)); }   // a mask has no see-through outside to pick up
                    pick[j * pickN + i] = x < 0 || y < 0 || x >= s.W || y >= s.H ? 0 : s.P[y * s.W + x];
                }
        }
        void SmudgePixel(int x, int y, int i, int icx, int icy, int a, int k255)
        {
            int h = pickN / 2, lx = x - icx + h, ly = y - icy + h;
            if (lx < 0 || ly < 0 || lx >= pickN || ly >= pickN) return;
            int j = ly * pickN + lx; uint cur = s.P[i], carried = pick[j];
            uint o = Px.Lerp(cur, carried, Px.Div255(a * k255));
            s.P[i] = o;
            pick[j] = Px.Lerp(carried, cur, Px.Div255(a * (255 - k255)));
        }
        uint Mix(int x, int y, uint orig, int eff)
        {
            switch (Kind)
            {
                case StrokeKind.Brush: return Px.Over(orig, Color, eff, BlendMode.Normal);
                case StrokeKind.Eraser: if (onMask) return Px.Lerp(orig, Masks.Hide, eff); return Px.WithAlpha(orig, Px.Div255(Px.A(orig) * (255 - eff)));
                case StrokeKind.Clone:
                    {
                        int sx = x + CloneDx, sy = y + CloneDy;
                        if (sx < 0 || sy < 0 || sx >= s.W || sy >= s.H) return orig;
                        return Px.Lerp(orig, bk.Orig(sx, sy), eff);
                    }
                case StrokeKind.Blur: return Px.Lerp(orig, BoxAt(x, y, Math.Max(1, B.Strength)), eff);
                case StrokeKind.Recolor: return Recolor(orig, onMask ? Masks.Solid(Target) : Target, Color, B.Tolerance, eff);
                default: return Px.Lerp(orig, BlockAt(x, y, Math.Max(2, B.Strength)), eff);
            }
        }
        // recolour: a pixel close to the target colour takes the new colour, keeping its own light and shade (the difference from the
        // target is carried over) and its alpha. The closer it is, the more it changes, so anti-aliased edges blend.
        public static uint Recolor(uint orig, uint target, uint color, int tol, int eff)
        {
            if ((orig >> 24) == 0) return orig;
            int d = Math.Max(Math.Abs(Px.R(orig) - Px.R(target)), Math.Max(Math.Abs(Px.G(orig) - Px.G(target)), Math.Abs(Px.B(orig) - Px.B(target))));
            if (d > tol) return orig;
            int inner = tol * 2 / 3, w = d <= inner ? 255 : (255 * (tol + 1 - d)) / (tol + 1 - inner);   // fades out over the last third
            Func<int, int, int, int> ch = (o, t, c) => Math.Max(0, Math.Min(255, c + o - t));
            uint rep = Px.Argb(Px.A(orig), ch(Px.R(orig), Px.R(target), Px.R(color)), ch(Px.G(orig), Px.G(target), Px.G(color)), ch(Px.B(orig), Px.B(target), Px.B(color)));
            return Px.Lerp(orig, rep, Px.Div255(eff * w));
        }
        // the average of the untouched pixels around (x, y), premultiplied
        uint BoxAt(int x, int y, int rad)
        {
            long sa = 0, sr = 0, sg = 0, sb = 0; int n = 0;
            int x0 = Math.Max(0, x - rad), x1 = Math.Min(s.W - 1, x + rad), y0 = Math.Max(0, y - rad), y1 = Math.Min(s.H - 1, y + rad);
            bk.Ensure(PxRect.LTRB(x0, y0, x1 + 1, y1 + 1));
            for (int yy = y0; yy <= y1; yy++) for (int xx = x0; xx <= x1; xx++)
                {
                    uint c = bk.Orig(xx, yy); int a = Px.A(c); sa += a; sr += Px.R(c) * a; sg += Px.G(c) * a; sb += Px.B(c) * a; n++;
                }
            if (sa == 0) return 0;
            return Px.Argb((int)((sa + n / 2) / n), (int)((sr + sa / 2) / sa), (int)((sg + sa / 2) / sa), (int)((sb + sa / 2) / sa));
        }
        // the average of this pixel's block (a fixed grid from the image's corner, so neighbouring dabs line up)
        uint BlockAt(int x, int y, int block)
        {
            int bx = x / block, by = y / block; long key = ((long)by << 32) | (uint)bx;
            uint c; if (blocks.TryGetValue(key, out c)) return c;
            int x0 = bx * block, y0 = by * block, x1 = Math.Min(s.W, x0 + block), y1 = Math.Min(s.H, y0 + block);
            bk.Ensure(PxRect.LTRB(x0, y0, x1, y1));
            long sa = 0, sr = 0, sg = 0, sb = 0; int n = 0;
            for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++)
                {
                    uint p = bk.Orig(xx, yy); int a = Px.A(p); sa += a; sr += Px.R(p) * a; sg += Px.G(p) * a; sb += Px.B(p) * a; n++;
                }
            c = sa == 0 ? 0 : Px.Argb((int)((sa + n / 2) / n), (int)((sr + sa / 2) / sa), (int)((sg + sa / 2) / sa), (int)((sb + sa / 2) / sa));
            blocks[key] = c; return c;
        }
        public UndoEntry End(string name)
        {
            // clear the coverage buffer where this stroke used it
            bk.ForEachTile(r => { for (int y = r.Y; y < r.Bottom; y++) Array.Clear(cov, y * s.W + r.X, r.W); });
            if (bk.Count == 0) return null;
            var e = new UndoEntry { Name = Masks.Step(name, onMask), Patches = bk.ChangedPatches(), Dirty = Dirty };
            if (e.Patches.Count == 0) return null;
            doc.History.Push(e);
            return e;
        }
        public void Cancel() { bk.RestoreAll(); bk.ForEachTile(r => { for (int y = r.Y; y < r.Bottom; y++) Array.Clear(cov, y * s.W + r.X, r.W); }); }
    }

    public static class Ops
    {
        public static string StrokeName(StrokeKind k)
        {
            switch (k)
            {
                case StrokeKind.Eraser: return "Eraser"; case StrokeKind.Clone: return "Clone stamp"; case StrokeKind.Blur: return "Blur brush"; case StrokeKind.Pixelate: return "Pixelate brush";
                case StrokeKind.Smudge: return "Smudge"; case StrokeKind.Recolor: return "Recolour"; default: return "Brush";
            }
        }
        // whole pixel positions (the pixel a point falls in)
        public static int Fl(double v) { return (int)Math.Floor(v); }

        // ---- pencil: exactly the colour, one pixel wide, no smoothing (Bresenham between points)
        public class PencilStroke
        {
            readonly Document doc; readonly Surface s; readonly TileBackup bk; readonly Selection sel; readonly uint color; readonly bool onMask;
            int lx, ly; bool begun; public PxRect Dirty;
            public PencilStroke(Document d, uint c) { doc = d; s = d.Target; onMask = d.OnMask; bk = new TileBackup(s); sel = d.Sel; color = onMask ? Masks.Solid(c) : c; }
            public PxRect To(int x, int y)
            {
                var changed = new PxRect();
                if (!begun) { begun = true; Plot(x, y, ref changed); lx = x; ly = y; return changed; }
                int x0 = lx, y0 = ly, dx = Math.Abs(x - x0), dy = -Math.Abs(y - y0), sx = x0 < x ? 1 : -1, sy = y0 < y ? 1 : -1, err = dx + dy;
                while (true)
                {
                    Plot(x0, y0, ref changed);
                    if (x0 == x && y0 == y) break;
                    int e2 = 2 * err; if (e2 >= dy) { err += dy; x0 += sx; } if (e2 <= dx) { err += dx; y0 += sy; }
                }
                lx = x; ly = y; return changed;
            }
            void Plot(int x, int y, ref PxRect changed)
            {
                if (x < 0 || y < 0 || x >= s.W || y >= s.H) return;
                if (sel != null && !sel.In(x, y)) return;
                var r = new PxRect(x, y, 1, 1); bk.Ensure(r);
                int m = Selection.At(sel, y * s.W + x);
                s.P[y * s.W + x] = m == 255 ? color : Px.Lerp(bk.Orig(x, y), color, m);
                changed = changed.Union(r); Dirty = Dirty.Union(r);
            }
            public UndoEntry End()
            {
                var p = bk.ChangedPatches(); if (p.Count == 0) return null;
                var e = new UndoEntry { Name = Masks.Step("Pencil", onMask), Patches = p, Dirty = Dirty }; doc.History.Push(e); return e;
            }
        }

        // ---- flood region: pixels connected to (sx, sy) (or anywhere, when not contiguous) within tolerance (0..255, largest channel
        // difference). Returns a mask (255 = in) and its bounds.
        public static byte[] Region(uint[] px, int w, int h, int sx, int sy, int tol, bool contiguous, out PxRect bounds)
        {
            var m = new byte[w * h]; bounds = new PxRect();
            if (sx < 0 || sy < 0 || sx >= w || sy >= h) return m;
            uint seed = px[sy * w + sx];
            int l = w, t = h, r = -1, b = -1;
            if (!contiguous)
            {
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x; if (Px.Diff(px[i], seed) > tol) continue;
                        m[i] = 255; if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y;
                    }
            }
            else
            {
                var stack = new Stack<long>(); stack.Push(((long)sy << 32) | (uint)sx);
                while (stack.Count > 0)
                {
                    long v = stack.Pop(); int y = (int)(v >> 32), x = (int)(v & 0xFFFFFFFF);
                    int row = y * w;
                    if (m[row + x] != 0) continue;
                    int x0 = x, x1 = x;
                    while (x0 > 0 && m[row + x0 - 1] == 0 && Px.Diff(px[row + x0 - 1], seed) <= tol) x0--;
                    while (x1 < w - 1 && m[row + x1 + 1] == 0 && Px.Diff(px[row + x1 + 1], seed) <= tol) x1++;
                    for (int xx = x0; xx <= x1; xx++) m[row + xx] = 255;
                    if (x0 < l) l = x0; if (x1 > r) r = x1; if (y < t) t = y; if (y > b) b = y;
                    for (int ny = y - 1; ny <= y + 1; ny += 2)
                    {
                        if (ny < 0 || ny >= h) continue;
                        int nrow = ny * w; bool run = false;
                        for (int xx = x0; xx <= x1; xx++)
                        {
                            bool ok = m[nrow + xx] == 0 && Px.Diff(px[nrow + xx], seed) <= tol;
                            if (ok && !run) { stack.Push(((long)ny << 32) | (uint)xx); run = true; } else if (!ok) run = false;
                        }
                    }
                }
            }
            if (r >= 0) bounds = PxRect.LTRB(l, t, r + 1, b + 1);
            return m;
        }
        public static int TolFromPercent(double pct) { return (int)Math.Round(Math.Max(0, Math.Min(100, pct)) * 255 / 100.0); }

        // ---- fill bucket: the region gets exactly the colour (inside the selection, if there is one)
        public static UndoEntry Fill(Document d, int x, int y, uint color, double tolPct, bool contiguous, bool sampleImage)
        {
            if (x < 0 || y < 0 || x >= d.W || y >= d.H) return null;
            if (d.Sel != null && !d.Sel.In(x, y)) return null;
            var s = d.Target; PxRect bounds; if (d.OnMask) color = Masks.Solid(color);
            var m = Region(sampleImage ? d.Comp : s.P, d.W, d.H, x, y, TolFromPercent(tolPct), contiguous, out bounds);
            if (bounds.IsEmpty) return null;
            var bk = new TileBackup(s); bk.Ensure(bounds);
            var sel = d.Sel;
            for (int yy = bounds.Y; yy < bounds.Bottom; yy++)
                for (int xx = bounds.X; xx < bounds.Right; xx++)
                {
                    int i = yy * d.W + xx; if (m[i] == 0 || (sel != null && sel.M[i] == 0)) continue;
                    int k = Selection.At(sel, i);
                    s.P[i] = k == 255 ? color : Px.Lerp(s.P[i], color, k);
                }
            return Finish(d, bk, "Fill", bounds);
        }
        static UndoEntry Finish(Document d, TileBackup bk, string name, PxRect dirty)
        {
            var p = bk.ChangedPatches(); if (p.Count == 0) return null;
            var e = new UndoEntry { Name = Masks.Step(name, bk.S != d.ActiveLayer.S), Patches = p, Dirty = dirty }; d.History.Push(e); d.Touch(dirty); return e;
        }

        // ---- magic wand: a selection from a flood region (combined with the current one by mode)
        public static Selection Wand(Document d, int x, int y, double tolPct, bool contiguous, bool sampleImage)
        {
            if (x < 0 || y < 0 || x >= d.W || y >= d.H) return null;
            PxRect b; var m = Region(sampleImage ? d.Comp : d.Target.P, d.W, d.H, x, y, TolFromPercent(tolPct), contiguous, out b);
            var s = new Selection(d.W, d.H); Buffer.BlockCopy(m, 0, s.M, 0, m.Length); s.Bounds = b; return s;
        }

        // ---- colour picker
        public static uint Pick(Document d, int x, int y, bool sampleImage)
        {
            if (x < 0 || y < 0 || x >= d.W || y >= d.H) return 0;
            return sampleImage ? d.Comp[y * d.W + x] : d.Target.P[y * d.W + x];
        }

        // ---- delete / fill the selection (everything when there's none)
        public static UndoEntry FillSelection(Document d, uint color, string name)
        {
            if (d.OnMask) color = Masks.Solid(color);   // erasing a mask (0) hides
            var s = d.Target; var sel = d.Sel; var r = sel == null ? d.Bounds : sel.Bounds; if (r.IsEmpty) return null;
            var bk = new TileBackup(s); bk.Ensure(r);
            for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x++)
                {
                    int i = y * d.W + x, k = Selection.At(sel, i); if (k == 0) continue;
                    s.P[i] = k == 255 ? color : Px.Lerp(s.P[i], color, k);
                }
            return Finish(d, bk, name, r);
        }

        // ---- shapes and text: drawn by WPF into a bitmap the size of what they cover, then blended over the layer (normal blend,
        // inside the selection). aa = false draws hard edges (aliased), so a 1 px rectangle is exactly 1 px.
        public static UndoEntry DrawVector(Document d, Rect cover, bool aa, Action<DrawingContext> draw, string name)
        {
            var r = PxRect.Around(cover).Inflate(1).Intersect(d.Bounds);
            if (d.Sel != null) r = r.Intersect(d.Sel.Bounds);
            if (r.IsEmpty) return null;
            // RenderTargetBitmap ignores EdgeMode on a visual, but honours it on a DrawingGroup
            var dg = new DrawingGroup();
            RenderOptions.SetEdgeMode(dg, aa ? EdgeMode.Unspecified : EdgeMode.Aliased);
            using (var dc = dg.Open()) { dc.PushTransform(new TranslateTransform(-r.X, -r.Y)); draw(dc); dc.Pop(); }
            var dv = new DrawingVisual();
            TextOptions.SetTextFormattingMode(dv, TextFormattingMode.Ideal);
            using (var dc = dv.RenderOpen()) dc.DrawDrawing(dg);
            var rtb = new RenderTargetBitmap(r.W, r.H, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            var buf = new uint[r.W * r.H]; rtb.CopyPixels(buf, r.W * 4, 0);
            var s = d.Target; bool onMask = d.OnMask; var sel = d.Sel; var bk = new TileBackup(s); bk.Ensure(r);
            for (int y = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++)
                {
                    uint p = buf[y * r.W + x]; int a = (int)(p >> 24); if (a == 0) continue;
                    int ix = r.X + x, iy = r.Y + y, i = iy * d.W + ix;
                    if (sel != null && sel.M[i] == 0) continue;
                    uint straight = a == 255 ? p : Px.Argb(a, Math.Min(255, (Px.R(p) * 255 + a / 2) / a), Math.Min(255, (Px.G(p) * 255 + a / 2) / a), Math.Min(255, (Px.B(p) * 255 + a / 2) / a));
                    if (onMask) straight = Masks.Ink(straight);
                    s.P[i] = Px.Over(s.P[i], straight, Selection.At(sel, i), BlendMode.Normal);
                }
            return Finish(d, bk, name, r);
        }
        public static Brush Solid(uint c) { var b = new SolidColorBrush(Px.ToColor(c)); b.Freeze(); return b; }

        // a line between pixel centres (or any two points)
        public static UndoEntry Line(Document d, Point a, Point b, double width, uint color, bool aa)
        {
            var pen = new Pen(Solid(color), Math.Max(1, width)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (!aa) { pen.StartLineCap = PenLineCap.Square; pen.EndLineCap = PenLineCap.Square; }
            var cover = new Rect(a, b); cover.Inflate(width, width);
            return DrawVector(d, cover, aa, dc => dc.DrawLine(pen, a, b), "Line");
        }
        // an arrow from a to b: the line, then a filled head at b
        public static Geometry ArrowHead(Point a, Point b, double width)
        {
            var v = b - a; if (v.Length < 0.5) return Geometry.Empty; v.Normalize();
            double head = Math.Max(10, width * 4); var n = new Vector(-v.Y, v.X); var bas = b - v * head;
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(b, true, true); c.LineTo(bas + n * head * 0.55, true, false); c.LineTo(bas - n * head * 0.55, true, false); }
            g.Freeze(); return g;
        }
        public static UndoEntry Arrow(Document d, Point a, Point b, double width, uint color, bool aa)
        {
            var br = Solid(color); var pen = new Pen(br, Math.Max(1, width)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Flat };
            var v = b - a; double head = Math.Max(10, width * 4);
            var g = ArrowHead(a, b, width);
            Point shaftEnd = b; if (v.Length > 0.5) { v.Normalize(); shaftEnd = b - v * (head * 0.8); }
            var cover = new Rect(a, b); cover.Inflate(head + width, head + width);
            return DrawVector(d, cover, aa, dc => { dc.DrawLine(pen, a, shaftEnd); dc.DrawGeometry(br, null, g); }, "Arrow");
        }
        public enum ShapeStyle { Outline, Fill, Both }
        // a rectangle / ellipse that fills exactly the dragged pixel box: the outline sits inside it
        public static UndoEntry Shape(Document d, bool ellipse, PxRect box, ShapeStyle style, double width, uint outline, uint fill, bool aa)
        {
            if (box.IsEmpty) return null;
            double t = Math.Max(1, width);
            if (ellipse && !aa) return HardEllipse(d, box, style, t, outline, fill);
            var outer = new Rect(box.X, box.Y, box.W, box.H);
            var inner = outer; if (style != ShapeStyle.Fill) inner.Inflate(-t / 2, -t / 2);
            if (inner.Width < 0 || inner.Height < 0) inner = new Rect(outer.X + outer.Width / 2, outer.Y + outer.Height / 2, 0, 0);
            Brush fb = style == ShapeStyle.Outline ? null : Solid(style == ShapeStyle.Fill ? outline : fill);
            Pen pen = style == ShapeStyle.Fill ? null : new Pen(Solid(outline), t) { LineJoin = PenLineJoin.Miter };
            var geo = style == ShapeStyle.Fill ? outer : inner;
            return DrawVector(d, outer, aa, dc =>
            {
                if (ellipse) dc.DrawEllipse(fb, pen, new Point(geo.X + geo.Width / 2, geo.Y + geo.Height / 2), geo.Width / 2, geo.Height / 2);
                else dc.DrawRectangle(fb, pen, geo);
            }, ellipse ? "Ellipse" : "Rectangle");
        }
        // a hard-edged ellipse decided at pixel centres (exact and symmetric; WPF's aliased ellipses are neither)
        static UndoEntry HardEllipse(Document d, PxRect box, ShapeStyle style, double t, uint outline, uint fill)
        {
            var r = box.Intersect(d.Bounds); if (d.Sel != null) r = r.Intersect(d.Sel.Bounds); if (r.IsEmpty) return null;
            double cx = box.X + box.W / 2.0, cy = box.Y + box.H / 2.0, rx = box.W / 2.0, ry = box.H / 2.0, ix = rx - t, iy = ry - t;
            if (d.OnMask) { outline = Masks.Ink(outline); fill = Masks.Ink(fill); }
            var s = d.Target; var sel = d.Sel; var bk = new TileBackup(s); bk.Ensure(r);
            for (int y = r.Y; y < r.Bottom; y++)
                for (int x = r.X; x < r.Right; x++)
                {
                    int i = y * d.W + x; if (sel != null && sel.M[i] == 0) continue;
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                    if ((dx * dx) / (rx * rx) + (dy * dy) / (ry * ry) > 1) continue;
                    bool inner = ix > 0 && iy > 0 && (dx * dx) / (ix * ix) + (dy * dy) / (iy * iy) <= 1;
                    uint c;
                    if (style == ShapeStyle.Fill) c = outline;
                    else if (!inner) c = outline;
                    else if (style == ShapeStyle.Both) c = fill;
                    else continue;
                    s.P[i] = Px.Over(s.P[i], c, Selection.At(sel, i), BlendMode.Normal);
                }
            return Finish(d, bk, "Ellipse", r);
        }
        public class TextStyle
        {
            public string Font = "Segoe UI"; public double Size = 32; public bool Bold, Italic; public uint Color = 0xFF000000; public bool Antialias = true;
            public int Align;   // v1.5: 0 left, 1 centre, 2 right (text layers)
            public FormattedText Format(string text)
            {
                var tf = new Typeface(new FontFamily(Font), Italic ? FontStyles.Italic : FontStyles.Normal, Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
#pragma warning disable 618
                return new FormattedText(text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Math.Max(1, Size), Solid(Color));
#pragma warning restore 618
            }
        }
        public static UndoEntry Text(Document d, Point at, string text, TextStyle st)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var ft = st.Format(text);
            var cover = new Rect(at.X - 2, at.Y - 2, ft.WidthIncludingTrailingWhitespace + st.Size * 0.5 + 4, ft.Height + 4);
            if (st.Antialias) return DrawVector(d, cover, true, dc => dc.DrawText(ft, at), "Text");
            var g = ft.BuildGeometry(at); g.Freeze(); var br = Solid(st.Color);   // hard edges: the glyph outlines, drawn aliased
            return DrawVector(d, cover, false, dc => dc.DrawGeometry(br, null, g), "Text");
        }

        // ---- moving the selected pixels (the whole layer when nothing is selected)
        public class MoveOp
        {
            readonly Document doc; readonly Surface s; readonly TileBackup bk; readonly Selection sel0; readonly PxRect src;
            readonly uint[] lifted; public int Dx, Dy; PxRect lastDest;
            // v1.7: a move on a mask leaves the mask's "outside" shade behind; a whole layer takes its mask along (link)
            readonly bool onMask; readonly uint outside; readonly Surface link, link0;
            public MoveOp(Document d)
            {
                doc = d; s = d.Target; onMask = d.OnMask; if (onMask) outside = Masks.Outside(s); bk = new TileBackup(s); sel0 = d.Sel;
                if (!onMask && sel0 == null && d.ActiveLayer.Mask != null) { link = d.ActiveLayer.Mask; link0 = link.Clone(); }
                src = sel0 == null ? d.Bounds : sel0.Bounds;
                lifted = s.CopyRect(src); bk.Ensure(src);
                if (sel0 != null) for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++) { int m = sel0.M[(src.Y + y) * d.W + src.X + x]; if (m < 255) lifted[y * src.W + x] = Lift(lifted[y * src.W + x], m); }
                lastDest = src;
            }
            // a partly selected pixel: that share of it moves, the rest stays behind
            public static uint Lift(uint c, int m) { return m == 0 ? 0 : m == 255 ? c : Px.WithAlpha(c, Px.Div255(Px.A(c) * m)); }
            public static uint Leave(uint c, int m) { return m == 255 ? 0 : m == 0 ? c : Px.WithAlpha(c, Px.Div255(Px.A(c) * (255 - m))); }
            public string Name = "Move selection";
            // the pixels to redraw
            public PxRect To(int dx, int dy)
            {
                Dx = dx; Dy = dy;
                var dest = new PxRect(src.X + dx, src.Y + dy, src.W, src.H).Intersect(s.Bounds);
                bk.Ensure(dest);
                bk.RestoreAll();
                for (int y = src.Y; y < src.Bottom; y++) for (int x = src.X; x < src.Right; x++) { int i = y * s.W + x; int m = Selection.At(sel0, i); s.P[i] = onMask ? Px.Lerp(s.P[i], outside, m) : Leave(s.P[i], m); }
                for (int y = 0; y < src.H; y++)
                {
                    int ty = src.Y + y + dy; if (ty < 0 || ty >= s.H) continue;
                    for (int x = 0; x < src.W; x++)
                    {
                        int tx = src.X + x + dx; if (tx < 0 || tx >= s.W) continue;
                        uint c = lifted[y * src.W + x]; if ((c >> 24) == 0) continue;
                        int i = ty * s.W + tx; s.P[i] = Px.Over(s.P[i], c, 255, BlendMode.Normal);
                    }
                }
                if (link != null) Buffer.BlockCopy(Masks.Shifted(link0, dx, dy).P, 0, link.P, 0, link.P.Length * 4);
                var changed = src.Union(lastDest).Union(dest); lastDest = dest; return changed;
            }
            public UndoEntry End()
            {
                if (Dx == 0 && Dy == 0) { Cancel(); return null; }
                var e = new UndoEntry { Name = Masks.Step(Name, onMask), Patches = bk.ChangedPatches(), Dirty = src.Union(lastDest) };
                if (link != null) e.Patches.Add(new RectPatch(link, link.Bounds, link0.P));
                if (sel0 != null) { e.HasSel = true; e.SelBefore = sel0; e.SelAfter = sel0.Offset(Dx, Dy); doc.Sel = e.SelAfter.IsEmpty ? null : e.SelAfter; e.SelAfter = doc.Sel; }
                doc.History.Push(e); return e;
            }
            public void Cancel() { bk.RestoreAll(); if (link != null) Buffer.BlockCopy(link0.P, 0, link.P, 0, link.P.Length * 4); }
        }

        // ---- v1.2: gradient - linear (along the drag) or radial (from the start outwards), colour to colour or to transparent,
        // blended over the layer inside the selection. Draw() can run again and again while dragging (it starts from the pixels before).
        public class GradientOp
        {
            readonly Document doc; readonly Surface s; readonly TileBackup bk; readonly Selection sel; readonly bool onMask; public readonly PxRect Area;
            public GradientOp(Document d) { doc = d; s = d.Target; onMask = d.OnMask; bk = new TileBackup(s); sel = d.Sel; Area = sel == null ? d.Bounds : sel.Bounds; }
            public bool Drawn;
            public PxRect Draw(Point a, Point b, bool radial, uint c1, uint c2, double opacity)
            {
                // the 256 colours along the way, mixed premultiplied (no dark fringe going to transparent)
                var lut = new uint[256]; for (int i = 0; i < 256; i++) lut[i] = Px.Lerp(c1, c2, i);
                return Draw(a, b, radial, lut, opacity);
            }
            // v1.5: any 256 colours along the way (multi-stop gradients, Gradients.Lut)
            public PxRect Draw(Point a, Point b, bool radial, uint[] lut, double opacity)
            {
                if (Area.IsEmpty) return new PxRect();
                if (onMask) lut = lut.Select(Masks.Ink).ToArray();
                bk.Ensure(Area); bk.RestoreAll(); Drawn = false;
                double vx = b.X - a.X, vy = b.Y - a.Y, len2 = vx * vx + vy * vy;
                if (len2 < 0.25) return Area;   // a click, not a drag: nothing yet
                double len = Math.Sqrt(len2); int op = (int)Math.Round(Math.Max(0, Math.Min(1, opacity)) * 255);
                var r = Area; int W = s.W; var px = s.P; var m = sel;
                Action<int> row = y =>
                {
                    double py = y + 0.5 - a.Y;
                    for (int x = r.X; x < r.Right; x++)
                    {
                        int i = y * W + x, k = m == null ? 255 : m.M[i]; if (k == 0) continue;
                        double pxx = x + 0.5 - a.X, t = radial ? Math.Sqrt(pxx * pxx + py * py) / len : (pxx * vx + py * vy) / len2;
                        int ti = t <= 0 ? 0 : t >= 1 ? 255 : (int)(t * 255 + 0.5);
                        px[i] = Px.Over(px[i], lut[ti], k == 255 ? op : Px.Div255(op * k), BlendMode.Normal);
                    }
                };
                if (r.Area > 40000) System.Threading.Tasks.Parallel.For(r.Y, r.Bottom, row); else for (int y = r.Y; y < r.Bottom; y++) row(y);
                Drawn = true; return Area;
            }
            public UndoEntry End()
            {
                if (!Drawn) { bk.RestoreAll(); return null; }
                var p = bk.ChangedPatches(); if (p.Count == 0) return null;
                var e = new UndoEntry { Name = Masks.Step("Gradient", onMask), Patches = p, Dirty = Area }; doc.History.Push(e); return e;
            }
            public void Cancel() { bk.RestoreAll(); Drawn = false; }
        }
        public static UndoEntry Gradient(Document d, Point a, Point b, bool radial, uint c1, uint c2, double opacity)
        {
            var g = new GradientOp(d); var r = g.Draw(a, b, radial, c1, c2, opacity); var e = g.End(); d.Touch(r); return e;
        }
        public static UndoEntry Gradient(Document d, Point a, Point b, bool radial, List<GradientStop> stops, double opacity)
        {
            var g = new GradientOp(d); var r = g.Draw(a, b, radial, Gradients.Lut(stops), opacity); var e = g.End(); d.Touch(r); return e;
        }
    }
}
