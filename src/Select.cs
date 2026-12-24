// Hallow Paint 1.2 - changing a selection: grow / shrink / border (exact Euclidean distances, so a grown corner is round and the new
// edge is anti-aliased), feather (a Gaussian blur of the mask), select by colour range. Only the selection's neighbourhood is worked
// on, so a small selection on an 8K picture stays quick. The canvas edge isn't an edge of the selection: a selection that touches it
// keeps touching it (like "select all" + shrink leaving everything selected). Pure code - the tests check the numbers.
using System;
using System.Threading.Tasks;

namespace HallowPaint
{
    public static class SelectOps
    {
        // the larger by r px (a pixel is in when it's within r of a selected one); null in = null out
        public static Selection Grow(Selection s, double r)
        {
            if (s == null || s.IsEmpty || r <= 0) return s;
            var reg = s.Bounds.Inflate((int)Math.Ceiling(r) + 1).Intersect(new PxRect(0, 0, s.W, s.H));
            var d = Dist(s, reg, true);
            var o = s.Clone(); o.IsRect = false;
            for (int y = 0; y < reg.H; y++)
                for (int x = 0; x < reg.W; x++)
                {
                    int i = (reg.Y + y) * s.W + reg.X + x;
                    int v = Cov(r + 1 - Math.Sqrt(d[y * reg.W + x]));
                    if (v > o.M[i]) o.M[i] = (byte)v;
                }
            o.ComputeBounds(); o.IsRect = o.AllFull(); return o;
        }
        // the smaller by r px (a pixel stays when it's more than r from an unselected one)
        public static Selection Shrink(Selection s, double r)
        {
            if (s == null || s.IsEmpty || r <= 0) return s;
            var reg = s.Bounds.Inflate(1).Intersect(new PxRect(0, 0, s.W, s.H));
            var d = Dist(s, reg, false);
            var o = s.Clone();
            for (int y = 0; y < reg.H; y++)
                for (int x = 0; x < reg.W; x++)
                {
                    int i = (reg.Y + y) * s.W + reg.X + x;
                    int v = Cov(Math.Sqrt(d[y * reg.W + x]) - r);
                    if (v < o.M[i]) o.M[i] = (byte)v;
                }
            o.ComputeBounds(); if (o.IsEmpty) return null; o.IsRect = s.IsRect && o.AllFull(); return o;
        }
        // a band w px wide along the edge (half outside, half inside)
        public static Selection Border(Selection s, double w)
        {
            if (s == null || s.IsEmpty || w <= 0) return s;
            var outer = Grow(s, w / 2); var inner = Shrink(s, w / 2);
            var o = new Selection(s.W, s.H);
            var r = outer.Bounds;
            for (int y = r.Y; y < r.Bottom; y++)
                for (int x = r.X; x < r.Right; x++)
                {
                    int i = y * s.W + x; int v = Math.Min(outer.M[i], 255 - (inner == null ? 0 : inner.M[i]));
                    o.M[i] = (byte)Math.Max(0, v);
                }
            o.ComputeBounds(); return o.IsEmpty ? null : o;
        }
        // soft edges: the mask blurred (Gaussian, sigma = radius / 2)
        public static Selection Feather(Selection s, double radius)
        {
            if (s == null || s.IsEmpty || radius <= 0) return s;
            double sigma = radius / 2; int k = Math.Max(1, (int)Math.Ceiling(sigma * 3));
            var kern = new float[2 * k + 1]; float sum = 0;
            for (int i = -k; i <= k; i++) { kern[i + k] = (float)Math.Exp(-i * i / (2 * sigma * sigma)); sum += kern[i + k]; }
            for (int i = 0; i < kern.Length; i++) kern[i] /= sum;
            int W = s.W, H = s.H; var reg = s.Bounds.Inflate(k + 1).Intersect(new PxRect(0, 0, W, H));
            var tmp = new float[reg.W * reg.H];
            // across (the canvas edge repeats the edge pixel, so it doesn't fade)
            Parallel.For(0, reg.H, y =>
            {
                int row = (reg.Y + y) * W;
                for (int x = 0; x < reg.W; x++)
                {
                    float v = 0; int cx = reg.X + x;
                    for (int t = -k; t <= k; t++) { int xx = Math.Max(0, Math.Min(W - 1, cx + t)); v += kern[t + k] * s.M[row + xx]; }
                    tmp[y * reg.W + x] = v;
                }
            });
            var o = new Selection(W, H);
            Buffer.BlockCopy(s.M, 0, o.M, 0, s.M.Length);
            // down (rows outside the worked area are the mask's own values, blurred across only where they're inside it)
            Parallel.For(0, reg.H, y =>
            {
                int cy = reg.Y + y;
                for (int x = 0; x < reg.W; x++)
                {
                    float v = 0;
                    for (int t = -k; t <= k; t++)
                    {
                        int yy = Math.Max(0, Math.Min(H - 1, cy + t)); float src;
                        if (yy >= reg.Y && yy < reg.Bottom) src = tmp[(yy - reg.Y) * reg.W + x]; else src = s.M[yy * W + reg.X + x];
                        v += kern[t + k] * src;
                    }
                    o.M[cy * W + reg.X + x] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v)));
                }
            });
            o.ComputeBounds(); return o.IsEmpty ? null : o;
        }
        // every pixel within `fuzzPct` of the colour (largest channel difference, alpha included). Soft: fully in up to half the
        // fuzziness, then fading out to the edge of it.
        public static Selection ColorRange(uint[] px, int w, int h, uint color, double fuzzPct, bool soft)
        {
            int tol = Ops.TolFromPercent(fuzzPct); var s = new Selection(w, h);
            double full = (tol + 1) * 0.5;
            Parallel.For(0, h, y =>
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int d = Px.Diff(px[row + x], color);
                    if (d <= tol && (!soft || d <= full)) { s.M[row + x] = 255; continue; }
                    if (!soft || d > tol) continue;
                    s.M[row + x] = (byte)Cov((tol + 1 - d) / ((tol + 1) - full));
                }
            });
            s.ComputeBounds(); return s.IsEmpty ? null : s;
        }

        static int Cov(double v) { return v <= 0 ? 0 : v >= 1 ? 255 : (int)Math.Round(v * 255); }

        // squared distance (in the region, row-major) from each pixel to the nearest selected (toSelected) or unselected pixel.
        // Felzenszwalb & Huttenlocher's exact transform, one pass across and one down.
        static float[] Dist(Selection s, PxRect reg, bool toSelected)
        {
            int w = reg.W, h = reg.H; var g = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool sel = s.M[(reg.Y + y) * s.W + reg.X + x] >= 128;
                    g[y * w + x] = sel == toSelected ? 0 : Far;
                }
            Distances(g, w, h, new ParallelOptions()); return g;
        }
        // v1.6: on its own (the outline effect uses it too): g holds 0 at the pixels to measure to and Far elsewhere
        public const float Far = 1e20f;
        public static void Distances(float[] g, int w, int h, ParallelOptions po)
        {
            Parallel.For(0, h, po, () => new Line(Math.Max(w, h)), (y, st, ln) => { ln.Run(g, y * w, 1, w); return ln; }, ln => { });
            Parallel.For(0, w, po, () => new Line(Math.Max(w, h)), (x, st, ln) => { ln.Run(g, x, w, h); return ln; }, ln => { });
        }
        class Line
        {
            readonly double[] f, d, z; readonly int[] v;
            public Line(int n) { f = new double[n]; d = new double[n]; z = new double[n + 1]; v = new int[n]; }
            public void Run(float[] g, int start, int step, int n)
            {
                for (int i = 0; i < n; i++) f[i] = g[start + i * step];
                int k = 0; v[0] = 0; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity;
                for (int q = 1; q < n; q++)
                {
                    double s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
                    while (s <= z[k]) { k--; s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]); }
                    k++; v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
                }
                k = 0;
                for (int q = 0; q < n; q++) { while (z[k + 1] < q) k++; double dq = q - v[k]; d[q] = dq * dq + f[v[k]]; }
                for (int i = 0; i < n; i++) g[start + i * step] = (float)Math.Min(1e20, d[i]);
            }
        }
    }
}
