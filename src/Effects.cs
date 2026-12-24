// Hallow Paint 1.6 - effects: vignette, noise, outline, drop shadow, and auto levels' measuring. They run like the adjustments (from a
// frozen copy of the layer, multi-threaded, cancellable) and give the new pixels of rectangle r; Adjust.Mask then keeps them inside
// the selection. Pure code - the tests check the numbers.
using System;
using System.Threading.Tasks;

namespace HallowPaint
{
    public static class Effects
    {
        static int C(double v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5); }
        static double Unit(double pct) { return Math.Max(0, Math.Min(1, pct / 100)); }

        // ---- vignette: darker towards the corners of r (the selection's box, or the whole picture). t is 0 inside the clear middle and
        // reaches 1 where the soft edge ends; Size and Softness 100 end exactly at the corners. Alpha is never changed.
        public static uint[] Vignette(Surface src, PxRect r, AdjustParams p, ParallelOptions po)
        {
            var o = new uint[r.W * r.H]; double k = Unit(p.Strength), start = Unit(p.Size), width = (1 - start) * Unit(p.Softness);
            Parallel.For(0, r.H, po, y =>
            {
                double dy = (2 * y + 1 - r.H) / (double)r.H; dy *= dy;
                for (int x = 0; x < r.W; x++)
                {
                    uint c = src.P[(r.Y + y) * src.W + r.X + x];
                    double dx = (2 * x + 1 - r.W) / (double)r.W, dist = Math.Sqrt((dx * dx + dy) / 2);   // 0 = the centre, 1 = a corner
                    double t = dist <= start ? 0 : dist >= start + width ? 1 : (dist - start) / width;
                    double f = 1 - k * t * t * (3 - 2 * t);
                    o[y * r.W + x] = f >= 1 ? c : Px.Argb(Px.A(c), C(Px.R(c) * f), C(Px.G(c) * f), C(Px.B(c) * f));
                }
            });
            return o;
        }

        // ---- noise: every pixel moves by an even spread of -n..n (n = 127 at 100%). The amount comes only from the seed and the pixel's
        // place in the picture, so the same seed always gives the same grain, whatever the selection or the number of threads.
        public static uint[] Noise(Surface src, PxRect r, AdjustParams p, ParallelOptions po)
        {
            var o = new uint[r.W * r.H]; int n = (int)Math.Round(127 * Unit(p.Amount)); bool mono = p.Mono; int seed = p.Seed;
            Parallel.For(0, r.H, po, y =>
            {
                for (int x = 0; x < r.W; x++)
                {
                    uint c = src.P[(r.Y + y) * src.W + r.X + x]; int i = y * r.W + x;
                    if (n == 0 || (c >> 24) == 0) { o[i] = c; continue; }
                    ulong h = Hash(seed, r.X + x, r.Y + y);
                    int dr = Spread(h, n), dg = mono ? dr : Spread(h >> 16, n), db = mono ? dr : Spread(h >> 32, n);
                    o[i] = Px.Argb(Px.A(c), Clamp(Px.R(c) + dr), Clamp(Px.G(c) + dg), Clamp(Px.B(c) + db));
                }
            });
            return o;
        }
        static int Clamp(int v) { return v < 0 ? 0 : v > 255 ? 255 : v; }
        static int Spread(ulong h, int n) { return ((int)(h & 0xFFFF) * (2 * n + 1) >> 16) - n; }
        // SplitMix64's mixing step over (seed, y, x). Never change it: saved seeds would give a different picture.
        public static ulong Hash(int seed, int x, int y)
        {
            unchecked
            {
                ulong z = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (((ulong)(uint)y << 32) | (uint)x);
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31);
            }
        }

        // where the layer has any paint at all, the strongest alpha there, and whether anything on it is see-through
        public class Shape { public PxRect Bounds; public int MaxAlpha; public bool SeeThrough; }
        public static Shape Measure(Surface s)
        {
            var res = new Shape(); int l = s.W, t = s.H, rr = -1, b = -1; object gate = new object();
            Parallel.For(0, s.H, y =>
            {
                int row = y * s.W, first = -1, last = -1, max = 0, min = 255;
                for (int x = 0; x < s.W; x++) { int a = (int)(s.P[row + x] >> 24); if (a < min) min = a; if (a == 0) continue; if (first < 0) first = x; last = x; if (a > max) max = a; }
                lock (gate)
                {
                    if (min < 255) res.SeeThrough = true;
                    if (first < 0) return;
                    if (first < l) l = first; if (last > rr) rr = last; if (y < t) t = y; if (y > b) b = y; if (max > res.MaxAlpha) res.MaxAlpha = max;
                }
            });
            if (rr >= 0) res.Bounds = PxRect.LTRB(l, t, rr + 1, b + 1);
            return res;
        }
        static uint[] Copy(Surface src, PxRect r) { return src.CopyRect(r); }

        // ---- outline: a line `Width` px wide around the outside of what's painted (exact distances, so corners come out round and the
        // outer edge is smooth). The shape's edge is where the alpha passes half of the layer's strongest alpha, so a faint layer gets
        // a line too. Under soft edge pixels the line fills only what they leave open: no gap, and it doesn't show through a
        // see-through shape. The picture's own edge isn't outlined.
        public static uint[] Outline(Surface src, PxRect r, AdjustParams p, ParallelOptions po)
        {
            var o = Copy(src, r); double w = Math.Max(0, Math.Min(200, p.Width)); int ca = C(Unit(p.Opacity) * Px.A(p.Color)); if (w <= 0 || ca == 0) return o;
            var m = Measure(src); if (m.MaxAlpha == 0) return o;
            int half = Math.Max(1, (m.MaxAlpha + 1) / 2), pad = (int)Math.Ceiling(w) + 1;
            var reg = m.Bounds.Inflate(pad).Intersect(r.Inflate(pad)).Intersect(src.Bounds); if (reg.IsEmpty) return o;
            var d = new float[reg.W * reg.H];
            Parallel.For(0, reg.H, po, y => { int row = (reg.Y + y) * src.W + reg.X; for (int x = 0; x < reg.W; x++) d[y * reg.W + x] = (int)(src.P[row + x] >> 24) >= half ? 0 : SelectOps.Far; });
            SelectOps.Distances(d, reg.W, reg.H, po);
            var q = reg.Intersect(r); int cr = Px.R(p.Color), cg = Px.G(p.Color), cb = Px.B(p.Color);
            Parallel.For(q.Y, q.Bottom, po, y =>
            {
                for (int x = q.X; x < q.Right; x++)
                {
                    float dd = d[(y - reg.Y) * reg.W + x - reg.X]; if (dd >= (w + 1) * (w + 1)) continue;
                    int i = (y - r.Y) * r.W + x - r.X; uint c = o[i]; int a = Px.A(c);
                    int open = 255 - (a * 255 + m.MaxAlpha / 2) / m.MaxAlpha; if (open <= 0) continue;
                    int la = Px.Div255(Px.Div255(ca * C((w + 1 - Math.Sqrt(dd)) * 255)) * open); if (la == 0) continue;
                    int ao = a + la;   // never past 255: la is at most 255 - a
                    o[i] = Px.Argb(ao, (a * Px.R(c) + la * cr + ao / 2) / ao, (a * Px.G(c) + la * cg + ao / 2) / ao, (a * Px.B(c) + la * cb + ao / 2) / ao);
                }
            });
            return o;
        }

        // ---- drop shadow: the layer's alpha moved by (Dx, Dy), blurred (the same Gaussian as Gaussian blur), in one colour, laid under
        // the layer's own pixels. Past the picture's edge there is nothing, so nothing casts a shadow from there.
        public static uint[] Shadow(Surface src, PxRect r, AdjustParams p, ParallelOptions po)
        {
            var o = Copy(src, r); double op = Unit(p.Opacity) * Px.A(p.Color) / 255.0; if (op <= 0) return o;
            var m = Measure(src); if (m.MaxAlpha == 0) return o;
            var k = p.Radius <= 0 ? new[] { 1f } : Adjust.Kernel(p.Radius); int half = k.Length / 2, W = src.W;
            var from = m.Bounds; int dx = p.Dx, dy = p.Dy;                                // where the paint is, and where its shadow lands
            var land = new PxRect(from.X + dx, from.Y + dy, from.W, from.H);
            var q = land.Inflate(half).Intersect(r); if (q.IsEmpty) return o;
            int y0 = Math.Max(land.Y, q.Y - half), y1 = Math.Min(land.Bottom, q.Bottom + half); if (y1 <= y0) return o;
            var tmp = new float[(y1 - y0) * q.W];
            Parallel.For(y0, y1, po, y =>
            {
                int row = (y - dy) * W - dx, line = (y - y0) * q.W;
                for (int x = q.X; x < q.Right; x++)
                {
                    float v = 0; int a = Math.Max(land.X, x - half), b = Math.Min(land.Right - 1, x + half);
                    for (int xx = a; xx <= b; xx++) v += k[xx - x + half] * (src.P[row + xx] >> 24);
                    tmp[line + x - q.X] = v;
                }
            });
            uint rgb = p.Color & 0xFFFFFF;
            Parallel.For(q.Y, q.Bottom, po, () => new float[q.W], (y, st, sum) =>
            {
                Array.Clear(sum, 0, sum.Length);
                int a = Math.Max(y0, y - half), b = Math.Min(y1 - 1, y + half);
                for (int yy = a; yy <= b; yy++) { float w = k[yy - y + half]; int line = (yy - y0) * q.W; for (int x = 0; x < sum.Length; x++) sum[x] += w * tmp[line + x]; }
                int to = (y - r.Y) * r.W + q.X - r.X;
                for (int x = 0; x < sum.Length; x++) { int sa = C(sum[x] * op); if (sa != 0) o[to + x] = Px.Over(((uint)sa << 24) | rgb, o[to + x], 255, BlendMode.Normal); }
                return sum;
            }, sum => { });
            return o;
        }

        // ---- auto levels: the darkest and brightest channel values in use (red, green and blue counted together, so the colours keep
        // their balance), leaving out the outermost 0.1% at each end. Only painted pixels inside the selection count.
        // null = nothing to stretch (one flat value, an empty layer, or the full range is in use already).
        public static int[] AutoRange(Surface s, PxRect r, Selection sel)
        {
            var bins = new long[256]; long n = 0;
            for (int y = r.Y; y < r.Bottom; y++)
                for (int x = r.X; x < r.Right; x++)
                {
                    int i = y * s.W + x; uint c = s.P[i]; if ((c >> 24) == 0 || (sel != null && sel.M[i] == 0)) continue;
                    bins[(c >> 16) & 255]++; bins[(c >> 8) & 255]++; bins[c & 255]++; n += 3;
                }
            if (n == 0) return null;
            long cut = n / 1000, sum = 0; int lo = 0, hi = 255;
            for (; lo < 255; lo++) { sum += bins[lo]; if (sum > cut) break; }
            for (sum = 0; hi > 0; hi--) { sum += bins[hi]; if (sum > cut) break; }
            return hi <= lo || (lo == 0 && hi == 255) ? null : new[] { lo, hi };
        }
        // Adjustments > Auto levels: one undo step, or null when there's nothing to do
        public static UndoEntry AutoLevels(Document d)
        {
            var r = d.Sel == null ? d.Bounds : d.Sel.Bounds; var a = AutoRange(d.ActiveLayer.S, r, d.Sel); if (a == null) return null;
            return Adjust.Apply(d, AdjustKind.AutoLevels, new AdjustParams { InBlack = a[0], InWhite = a[1] });
        }
    }
}
