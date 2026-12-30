// Hallow Paint 1.2 - free transform of the selected pixels (or the whole layer's content when nothing is selected), or of the
// selection outline alone. The pixels are lifted once; while you drag the handles the layer shows a quick nearest-pixel preview, and
// Apply renders the result properly: scaling with the same bicubic resampler as Image > Resize (an exact copy when only moved), then
// rotation by bicubic (Catmull-Rom) sampling, premultiplied so edges don't darken. One undo step; Cancel puts everything back.
// v1.5: skew, perspective and warp. Skew slants the box (the edge handles; typed angles); perspective moves each corner on its own
// (typed top / left edge lengths for a keystone); warp bends the picture with a 4 x 4 grid of handles (a smooth Bezier patch; a typed
// bend arcs it). Those render by splitting the box into small cells and mapping each pixel back into the lifted pixels (a projective
// map per cell), bicubic on Apply and nearest-pixel while dragging.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace HallowPaint
{
    public enum TransformKind { Free, Skew, Perspective, Warp }

    public class TransformOp
    {
        public readonly Document Doc; readonly Surface s; readonly TileBackup bk; readonly Selection sel0;
        public readonly PxRect Src;            // the lifted box (image px)
        public readonly bool OutlineOnly;      // move / scale / rotate the selection, not the pixels
        readonly uint[] lifted;                // Src.W x Src.H, straight alpha (partly selected pixels lifted partly)
        readonly byte[] mask;                  // the selection inside Src (null = no selection)
        public double Cx, Cy, Sx = 1, Sy = 1, Angle;   // where the box's centre is, its scale, its rotation (radians, clockwise)
        // v1.5
        public TransformKind Kind = TransformKind.Free;
        public double SkewX, SkewY;           // radians: the top / bottom edges slide sideways (X), the left / right edges up and down (Y)
        public Point[] Quad;                   // perspective: the corners (top-left, top-right, bottom-right, bottom-left)
        public Point[] Mesh;                   // warp: 4 x 4 control points, row by row
        public double Bend, KeyTop = 100, KeyLeft = 100;   // the last typed warp bend (%) and keystone edge lengths (%)
        public const int WarpCells = 24;
        public string StepName { get { return Kind == TransformKind.Warp ? "Warp" : Kind == TransformKind.Perspective ? "Perspective" : Plain ? "Free transform" : "Skew"; } }
        PxRect lastDest; bool finished;
        // v1.7: on a mask, what is lifted leaves the mask's "outside" shade; a whole layer takes its mask along (link)
        readonly bool onMask; readonly uint outside; readonly Surface link; readonly TileBackup linkBk; readonly uint[] linkLifted;

        // null when there's nothing to transform (an empty layer, or "outline only" without a selection)
        public static TransformOp Start(Document d, bool outlineOnly)
        {
            if (outlineOnly && d.Sel == null) return null;
            var src = d.Sel != null ? d.Sel.Bounds : ContentBounds(d.Target);
            if (src.IsEmpty) return null;
            return new TransformOp(d, src, outlineOnly);
        }
        TransformOp(Document d, PxRect src, bool outlineOnly)
        {
            Doc = d; s = d.Target; onMask = d.OnMask; if (onMask) outside = Masks.Outside(s); bk = new TileBackup(s); sel0 = d.Sel; Src = src; OutlineOnly = outlineOnly;
            Cx = src.X + src.W / 2.0; Cy = src.Y + src.H / 2.0;
            if (sel0 != null) { mask = new byte[src.W * src.H]; for (int y = 0; y < src.H; y++) Buffer.BlockCopy(sel0.M, (src.Y + y) * d.W + src.X, mask, y * src.W, src.W); }
            if (!outlineOnly)
            {
                lifted = s.CopyRect(src);
                if (mask != null) for (int i = 0; i < lifted.Length; i++) lifted[i] = Ops.MoveOp.Lift(lifted[i], mask[i]);
                bk.Ensure(src);
                if (!onMask && sel0 == null && d.ActiveLayer.Mask != null) { link = d.ActiveLayer.Mask; outside = Masks.Outside(link); linkBk = new TileBackup(link); linkBk.Ensure(src); linkLifted = link.CopyRect(src); }
            }
            lastDest = src;
            d.Sel = null;   // the box and its handles show where things are; the selection comes back transformed
        }
        // the box around the layer's visible pixels
        public static PxRect ContentBounds(Surface s)
        {
            int l = s.W, t = s.H, r = -1, b = -1;
            for (int y = 0; y < s.H; y++)
            {
                int row = y * s.W, first = -1, last = -1;
                for (int x = 0; x < s.W; x++) if ((s.P[row + x] >> 24) != 0) { if (first < 0) first = x; last = x; }
                if (first < 0) continue;
                if (first < l) l = first; if (last > r) r = last; if (y < t) t = y; b = y;
            }
            return r < 0 ? new PxRect() : PxRect.LTRB(l, t, r + 1, b + 1);
        }

        // nothing would change (every kind: the box maps each point to where it already is)
        public bool IsIdentity
        {
            get
            {
                for (int j = 0; j <= 3; j++)
                    for (int i = 0; i <= 3; i++)
                    {
                        var p = Map(i / 3.0, j / 3.0);
                        if (Math.Abs(p.X - (Src.X + Src.W * i / 3.0)) > 1e-6 || Math.Abs(p.Y - (Src.Y + Src.H * j / 3.0)) > 1e-6) return false;
                    }
                if (Kind == TransformKind.Warp && Mesh != null)
                    for (int k = 0; k < 16; k++) { var e = new Point(Src.X + Src.W * (k % 4) / 3.0, Src.Y + Src.H * (k / 4) / 3.0); if ((Mesh[k] - e).Length > 1e-6) return false; }
                return true;
            }
        }
        public double Width { get { return Src.W * Sx; } }
        public double Height { get { return Src.H * Sy; } }
        // v1.5: only moved, scaled and turned (the 1.2 path: exact copies, the bicubic resizer)
        bool Plain { get { return (Kind == TransformKind.Free || Kind == TransformKind.Skew) && Math.Abs(SkewX) < 1e-12 && Math.Abs(SkewY) < 1e-12; } }
        // the box (scaled, skewed, turned) at ux, uy in -1..1
        public Point AffineAt(double ux, double uy)
        {
            double lx = ux * Src.W * Sx / 2, ly = uy * Src.H * Sy / 2, c = Math.Cos(Angle), sn = Math.Sin(Angle);
            double kx = lx - ly * Math.Tan(SkewX), ky = ly + lx * Math.Tan(SkewY);   // + across: the top leans right; + down: the right side drops
            return new Point(Cx + kx * c - ky * sn, Cy + kx * sn + ky * c);
        }
        // box point (ux, uy in -1 / 0 / 1: corners and edge middles) in image px
        public Point At(double ux, double uy) { return Map((ux + 1) / 2, (uy + 1) / 2); }
        // v1.5: where the lifted pixels' point (u, v in 0..1 across / down) lands, for every kind
        public Point Map(double u, double v)
        {
            if (Kind == TransformKind.Perspective && Quad != null)
            {
                var m = SquareToQuad(Quad[0], Quad[1], Quad[2], Quad[3]); if (m == null) return Quad[0];
                double w = m[6] * u + m[7] * v + 1; if (Math.Abs(w) < 1e-12) w = 1e-12;
                return new Point((m[0] * u + m[1] * v + m[2]) / w, (m[3] * u + m[4] * v + m[5]) / w);
            }
            if (Kind == TransformKind.Warp && Mesh != null)
            {
                // a bicubic Bezier patch (Bernstein weights across and down)
                double x = 0, y = 0;
                for (int j = 0; j < 4; j++)
                {
                    double bv = Bern(j, v);
                    for (int i = 0; i < 4; i++) { double w = Bern(i, u) * bv; x += Mesh[j * 4 + i].X * w; y += Mesh[j * 4 + i].Y * w; }
                }
                return new Point(x, y);
            }
            return AffineAt(u * 2 - 1, v * 2 - 1);
        }
        static double Bern(int i, double t) { double s = 1 - t; return i == 0 ? s * s * s : i == 1 ? 3 * t * s * s : i == 2 ? 3 * t * t * s : t * t * t; }
        public Point[] Corners { get { return new[] { At(-1, -1), At(1, -1), At(1, 1), At(-1, 1) }; } }
        // the outline (for drawing it and for "inside"): the corners, or the warped edges sampled finely
        public List<Point> Outline()
        {
            if (Kind != TransformKind.Warp) return Corners.ToList();
            var o = new List<Point>(); int n = 24;
            for (int i = 0; i < n; i++) o.Add(Map(i / (double)n, 0));
            for (int i = 0; i < n; i++) o.Add(Map(1, i / (double)n));
            for (int i = n; i > 0; i--) o.Add(Map(i / (double)n, 1));
            for (int i = n; i > 0; i--) o.Add(Map(0, i / (double)n));
            return o;
        }
        // an image point in the box's own (unrotated, unscaled-from-centre, unskewed) frame
        public Vector Local(Point p)
        {
            double c = Math.Cos(Angle), sn = Math.Sin(Angle), dx = p.X - Cx, dy = p.Y - Cy;
            double kx = dx * c + dy * sn, ky = -dx * sn + dy * c;
            double tx = Math.Tan(SkewX), ty = Math.Tan(SkewY), det = 1 + tx * ty;
            if (Math.Abs(det) < 1e-9) return new Vector(kx, ky);
            return new Vector((kx + tx * ky) / det, (ky - ty * kx) / det);
        }
        public bool Inside(Point p)
        {
            if (Plain || Kind == TransformKind.Skew) { var v = Local(p); return Math.Abs(v.X) <= Math.Abs(Width) / 2 && Math.Abs(v.Y) <= Math.Abs(Height) / 2; }
            var poly = Outline(); bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
            return inside;
        }
        PxRect DestBounds()
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            IEnumerable<Point> pts = Kind == TransformKind.Warp && Mesh != null ? Mesh.Concat(Corners) : (IEnumerable<Point>)Corners;
            foreach (var p in pts) { l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y); }
            // a perspective corner pulled far away (or a fold) can't make the box bigger than the picture around it
            l = Math.Max(l, -1); t = Math.Max(t, -1); r = Math.Min(r, s.W + 1); b = Math.Min(b, s.H + 1);
            if (r < l || b < t) return new PxRect();
            return PxRect.LTRB((int)Math.Floor(l) - 1, (int)Math.Floor(t) - 1, (int)Math.Ceiling(r) + 1, (int)Math.Ceiling(b) + 1).Intersect(s.Bounds);
        }

        // ---- v1.5: switching kinds (the shape so far carries over), typed values, moving every handle at once
        public void SetKind(TransformKind k)
        {
            if (k == Kind) return;
            if (k == TransformKind.Perspective) Quad = new[] { Map(0, 0), Map(1, 0), Map(1, 1), Map(0, 1) };
            else if (k == TransformKind.Warp)
            {
                var m = new Point[16]; for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) m[j * 4 + i] = Map(i / 3.0, j / 3.0);
                Mesh = m; Bend = 0;
            }
            else { Quad = null; Mesh = null; }   // back to the box: perspective / warp shapes don't carry back
            if (k == TransformKind.Free) { /* the skew stays (Free just hides its handles) */ }
            Kind = k; UpdateKeystone();
        }
        public void SetSkew(double? xDeg, double? yDeg)
        {
            if (xDeg.HasValue) SkewX = Math.Max(-80, Math.Min(80, xDeg.Value)) * Math.PI / 180;
            if (yDeg.HasValue) SkewY = Math.Max(-80, Math.Min(80, yDeg.Value)) * Math.PI / 180;
        }
        // perspective as a keystone: the top edge's length and the left edge's (% of the box's), from the plain box
        public void SetKeystone(double? topPct, double? leftPct)
        {
            if (topPct.HasValue) KeyTop = Math.Max(1, Math.Min(400, topPct.Value));
            if (leftPct.HasValue) KeyLeft = Math.Max(1, Math.Min(400, leftPct.Value));
            Point tl = AffineAt(-1, -1), tr = AffineAt(1, -1), br = AffineAt(1, 1), bl = AffineAt(-1, 1);
            double kt = KeyTop / 100, kl = KeyLeft / 100;
            // a top edge longer than 100% is the same as a shorter bottom edge (so it doesn't grow past the box)
            if (kt <= 1) { var mt = Mid(tl, tr); tl = mt + (tl - mt) * kt; tr = mt + (tr - mt) * kt; }
            else { var mb = Mid(bl, br); bl = mb + (bl - mb) / kt; br = mb + (br - mb) / kt; }
            if (kl <= 1) { var ml = Mid(tl, bl); tl = ml + (tl - ml) * kl; bl = ml + (bl - ml) * kl; }
            else { var mr = Mid(tr, br); tr = mr + (tr - mr) / kl; br = mr + (br - mr) / kl; }
            Quad = new[] { tl, tr, br, bl }; Kind = TransformKind.Perspective;
        }
        static Point Mid(Point a, Point b) { return new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2); }
        // the keystone numbers shown for corners dragged by hand
        public void UpdateKeystone()
        {
            if (Kind != TransformKind.Perspective || Quad == null) { KeyTop = 100; KeyLeft = 100; return; }
            double top = (Quad[1] - Quad[0]).Length, bottom = (Quad[2] - Quad[3]).Length, left = (Quad[3] - Quad[0]).Length, right = (Quad[2] - Quad[1]).Length;
            KeyTop = bottom < 1e-9 ? 100 : top / bottom * 100; KeyLeft = right < 1e-9 ? 100 : left / right * 100;
        }
        // warp as an arc: the top and bottom edges (and everything between) bow up (+) or down (-) by bend % of half the height
        public void SetBend(double pct)
        {
            Bend = Math.Max(-100, Math.Min(100, pct));
            var m = new Point[16]; double k = Bend / 100 * Src.H * Sy / 2 * 4 / 3.0;
            double c = Math.Cos(Angle), sn = Math.Sin(Angle); var up = new Vector(sn, -c);   // the box's "up", turned with it
            for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) { var p = AffineAt(i / 1.5 - 1, j / 1.5 - 1); if (i == 1 || i == 2) p += up * k; m[j * 4 + i] = p; }
            Mesh = m; Kind = TransformKind.Warp;
        }
        public void Offset(double dx, double dy)
        {
            Cx += dx; Cy += dy;
            if (Quad != null) for (int i = 0; i < Quad.Length; i++) Quad[i] = new Point(Quad[i].X + dx, Quad[i].Y + dy);
            if (Mesh != null) for (int i = 0; i < Mesh.Length; i++) Mesh[i] = new Point(Mesh[i].X + dx, Mesh[i].Y + dy);
        }

        // the projective map of the unit square onto a quad (p0 = (0,0), p1 = (1,0), p2 = (1,1), p3 = (0,1)); null = a degenerate quad.
        // x = (m0 u + m1 v + m2) / (m6 u + m7 v + 1), y = (m3 u + m4 v + m5) / (...)
        public static double[] SquareToQuad(Point p0, Point p1, Point p2, Point p3)
        {
            double dx1 = p1.X - p2.X, dx2 = p3.X - p2.X, dx3 = p0.X - p1.X + p2.X - p3.X;
            double dy1 = p1.Y - p2.Y, dy2 = p3.Y - p2.Y, dy3 = p0.Y - p1.Y + p2.Y - p3.Y;
            double g = 0, h = 0;
            if (Math.Abs(dx3) > 1e-12 || Math.Abs(dy3) > 1e-12)
            {
                double den = dx1 * dy2 - dx2 * dy1; if (Math.Abs(den) < 1e-12) return null;
                g = (dx3 * dy2 - dx2 * dy3) / den; h = (dx1 * dy3 - dx3 * dy1) / den;
            }
            return new[] { p1.X - p0.X + g * p1.X, p3.X - p0.X + h * p3.X, p0.X, p1.Y - p0.Y + g * p1.Y, p3.Y - p0.Y + h * p3.Y, p0.Y, g, h };
        }
        // the inverse (image point to unit square) as a 3 x 3 matrix, row by row; null = not invertible
        public static double[] Invert(double[] m)
        {
            double a = m[0], b = m[1], c = m[2], d = m[3], e = m[4], f = m[5], g = m[6], h = m[7], i = 1;
            double A = e * i - f * h, B = -(d * i - f * g), C = d * h - e * g;
            double det = a * A + b * B + c * C; if (Math.Abs(det) < 1e-12) return null;
            return new[] { A / det, -(b * i - c * h) / det, (b * f - c * e) / det, B / det, (a * i - c * g) / det, -(a * f - c * d) / det, C / det, -(a * h - b * g) / det, (a * e - b * d) / det };
        }
        // every image pixel the shape covers, mapped back into the lifted pixels (W x H): the box split into cells (one for skew /
        // perspective, WarpCells x WarpCells for warp), each with its own projective map. put(index, colour), cell by cell.
        void MeshRender(Surface src, bool bicubic, PxRect clip, Action<int, uint> put)
        {
            int n = Kind == TransformKind.Warp ? WarpCells : 1, W = src.W, H = src.H, IW = Doc.W;
            var G = new Point[(n + 1) * (n + 1)];
            for (int j = 0; j <= n; j++) for (int i = 0; i <= n; i++) G[j * (n + 1) + i] = Map(i / (double)n, j / (double)n);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    Point p0 = G[j * (n + 1) + i], p1 = G[j * (n + 1) + i + 1], p2 = G[(j + 1) * (n + 1) + i + 1], p3 = G[(j + 1) * (n + 1) + i];
                    var fwd = SquareToQuad(p0, p1, p2, p3); if (fwd == null) continue;
                    var inv = Invert(fwd); if (inv == null) continue;
                    double l = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)), t = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
                    double r = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)), b = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
                    var box = PxRect.LTRB((int)Math.Floor(Math.Max(l, -1)), (int)Math.Floor(Math.Max(t, -1)), (int)Math.Ceiling(Math.Min(r, IW + 1)) + 1, (int)Math.Ceiling(Math.Min(b, Doc.H + 1)) + 1).Intersect(clip);
                    if (box.IsEmpty) continue;
                    bool lastI = i == n - 1, lastJ = j == n - 1; int ci = i, cj = j;
                    Action<int> row = y =>
                    {
                        double py = y + 0.5;
                        for (int x = box.X; x < box.Right; x++)
                        {
                            double px = x + 0.5, w = inv[6] * px + inv[7] * py + inv[8]; if (w <= 1e-12) continue;
                            double su = (inv[0] * px + inv[1] * py + inv[2]) / w, sv = (inv[3] * px + inv[4] * py + inv[5]) / w;
                            // each pixel belongs to one cell (half-open, the last row / column closed)
                            if (su < 0 || sv < 0 || su > 1 || sv > 1 || (su >= 1 && !lastI) || (sv >= 1 && !lastJ)) continue;
                            double u = (ci + su) / n * W, v = (cj + sv) / n * H;
                            uint c;
                            if (bicubic) c = Bicubic(src, u, v);
                            else { int iu = Math.Min(W - 1, (int)u), iv = Math.Min(H - 1, (int)v); c = src.P[iv * W + iu]; }
                            if ((c >> 24) == 0) continue;
                            put(y * IW + x, c);
                        }
                    };
                    if (box.Area > 40000) Parallel.For(box.Y, box.Bottom, row); else for (int y = box.Y; y < box.Bottom; y++) row(y);
                }
        }

        // ---- the quick preview (nearest pixel); returns what to redraw
        public PxRect Preview()
        {
            if (finished) return new PxRect();
            var dest = DestBounds(); var changed = lastDest.Union(dest).Union(Src);
            if (OutlineOnly) { lastDest = dest; return changed; }
            bk.Ensure(dest); bk.RestoreAll(); Hole();
            Quick(lifted, dest, (i, p) => { s.P[i] = Px.Over(s.P[i], p, 255, BlendMode.Normal); });
            if (link != null) { linkBk.Ensure(dest); linkBk.RestoreAll(); LinkHole(); Quick(linkLifted, dest, SetLink); }
            lastDest = dest; return changed;
        }
        void SetLink(int i, uint p) { link.P[i] = p | 0xFF000000; }   // the shade as it is, also where the shape's edge covers half a pixel
        void LinkHole() { for (int y = Src.Y; y < Src.Bottom; y++) for (int x = Src.X; x < Src.Right; x++) link.P[y * link.W + x] = outside; }
        void Quick(uint[] px, PxRect dest, Action<int, uint> put)
        {
            if (!Plain) { MeshRender(new Surface(Src.W, Src.H, px), false, dest, put); return; }
            double c = Math.Cos(Angle), sn = Math.Sin(Angle), isx = 1 / Sx, isy = 1 / Sy; int W = Src.W, H = Src.H;
            Action<int> row = y =>
            {
                for (int x = dest.X; x < dest.Right; x++)
                {
                    double dx = x + 0.5 - Cx, dy = y + 0.5 - Cy;
                    double u = (dx * c + dy * sn) * isx + W / 2.0, v = (-dx * sn + dy * c) * isy + H / 2.0;
                    if (u < 0 || v < 0 || u >= W || v >= H) continue;
                    uint p = px[(int)v * W + (int)u]; if ((p >> 24) == 0) continue;
                    put(y * s.W + x, p);
                }
            };
            if (dest.Area > 40000) Parallel.For(dest.Y, dest.Bottom, row); else for (int y = dest.Y; y < dest.Bottom; y++) row(y);
        }
        void Hole()
        {
            for (int y = 0; y < Src.H; y++)
                for (int x = 0; x < Src.W; x++)
                {
                    int i = (Src.Y + y) * s.W + Src.X + x, m = mask == null ? 255 : mask[y * Src.W + x];
                    s.P[i] = onMask ? Px.Lerp(s.P[i], outside, m) : Ops.MoveOp.Leave(s.P[i], m);
                }
        }

        // ---- Apply: the proper render, one undo step. null = nothing changed.
        public UndoEntry Apply()
        {
            if (finished) return null; finished = true;
            if (IsIdentity) { PutBack(); Doc.Sel = sel0; Doc.Touch(lastDest.Union(Src)); Doc.FireStructure(); return null; }
            var dest = DestBounds();
            Selection selAfter = null;
            if (mask != null)
            {
                var m = new uint[mask.Length]; for (int i = 0; i < m.Length; i++) m[i] = (uint)mask[i] << 24 | 0xFFFFFF;
                selAfter = new Selection(Doc.W, Doc.H);
                Render(m, dest, (i, p) => { selAfter.M[i] = (byte)(p >> 24); });
                selAfter.ComputeBounds(); selAfter.IsRect = selAfter.AllFull();
                if (selAfter.IsEmpty) selAfter = null;
            }
            List<RectPatch> patches = new List<RectPatch>();
            if (!OutlineOnly)
            {
                bk.Ensure(dest); bk.RestoreAll(); Hole();
                Render(lifted, dest, (i, p) => { if ((p >> 24) != 0) s.P[i] = Px.Over(s.P[i], p, 255, BlendMode.Normal); });
                patches = bk.ChangedPatches();
                if (link != null) { linkBk.Ensure(dest); linkBk.RestoreAll(); LinkHole(); Render(linkLifted, dest, (i, p) => { if ((p >> 24) != 0) SetLink(i, p); }); patches.AddRange(linkBk.ChangedPatches()); }
            }
            var e = new UndoEntry { Name = OutlineOnly ? "Transform selection" : Masks.Step(StepName, onMask), Patches = patches, Dirty = Src.Union(dest) };
            if (sel0 != null) { e.HasSel = true; e.SelBefore = sel0; e.SelAfter = selAfter; }
            Doc.Sel = selAfter;
            if (patches.Count > 0 || e.HasSel) Doc.History.Push(e); else e = null;
            Doc.Touch(Src.Union(dest).Union(lastDest)); Doc.FireStructure();
            return e;
        }
        void PutBack() { if (!OutlineOnly) bk.RestoreAll(); if (link != null) linkBk.RestoreAll(); }
        public void Cancel()
        {
            if (finished) return; finished = true;
            PutBack();
            Doc.Sel = sel0; Doc.Touch(lastDest.Union(Src)); Doc.FireStructure();
        }

        // the lifted pixels (W x H) through the transform: resized to the new size first (bicubic, exact when the size is the same),
        // then turned and placed. put(index in the image, straight-alpha colour) for every pixel the result covers.
        void Render(uint[] px, PxRect dest, Action<int, uint> put)
        {
            if (!Plain) { MeshRender(new Surface(Src.W, Src.H, px), true, dest, put); return; }   // v1.5: skew / perspective / warp
            int W = Src.W, H = Src.H;
            int nw = Math.Max(1, (int)Math.Round(W * Sx)), nh = Math.Max(1, (int)Math.Round(H * Sy));
            var src = new Surface(W, H, px);
            var rs = nw == W && nh == H ? src : Adjust.Resize(src, nw, nh, Adjust.Resampling.Bicubic);
            double ox = Cx - nw / 2.0, oy = Cy - nh / 2.0;
            if (Math.Abs(Angle) < 1e-9 && Math.Abs(ox - Math.Round(ox)) < 1e-6 && Math.Abs(oy - Math.Round(oy)) < 1e-6)
            {
                int ix = (int)Math.Round(ox), iy = (int)Math.Round(oy);
                for (int y = 0; y < nh; y++)
                {
                    int ty = iy + y; if (ty < 0 || ty >= Doc.H) continue;
                    for (int x = 0; x < nw; x++) { int tx = ix + x; if (tx < 0 || tx >= Doc.W) continue; put(ty * Doc.W + tx, rs.P[y * nw + x]); }
                }
                return;
            }
            double c = Math.Cos(Angle), sn = Math.Sin(Angle);
            Action<int> row = y =>
            {
                for (int x = dest.X; x < dest.Right; x++)
                {
                    double dx = x + 0.5 - Cx, dy = y + 0.5 - Cy;
                    double u = dx * c + dy * sn + nw / 2.0, v = -dx * sn + dy * c + nh / 2.0;
                    if (u < -2 || v < -2 || u > nw + 2 || v > nh + 2) continue;
                    uint p = Bicubic(rs, u, v); if (p == 0) continue;
                    put(y * Doc.W + x, p);
                }
            };
            if (dest.Area > 40000) Parallel.For(dest.Y, dest.Bottom, row); else for (int y = dest.Y; y < dest.Bottom; y++) row(y);
        }
        // a Catmull-Rom sample at (u, v) (pixel i's centre is i + 0.5), premultiplied, transparent outside the surface
        public static uint Bicubic(Surface s, double u, double v)
        {
            double x = u - 0.5, y = v - 0.5; int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double fx = x - ix, fy = y - iy;
            double wx0 = Adjust.Cubic(fx + 1), wx1 = Adjust.Cubic(fx), wx2 = Adjust.Cubic(1 - fx), wx3 = Adjust.Cubic(2 - fx);
            double wy0 = Adjust.Cubic(fy + 1), wy1 = Adjust.Cubic(fy), wy2 = Adjust.Cubic(1 - fy), wy3 = Adjust.Cubic(2 - fy);
            double sa = 0, sr = 0, sg = 0, sb = 0;
            for (int j = 0; j < 4; j++)
            {
                int yy = iy - 1 + j; if (yy < 0 || yy >= s.H) continue;
                double wy = j == 0 ? wy0 : j == 1 ? wy1 : j == 2 ? wy2 : wy3; int row = yy * s.W;
                for (int i = 0; i < 4; i++)
                {
                    int xx = ix - 1 + i; if (xx < 0 || xx >= s.W) continue;
                    uint p = s.P[row + xx]; uint pa = p >> 24; if (pa == 0) continue;
                    double w = wy * (i == 0 ? wx0 : i == 1 ? wx1 : i == 2 ? wx2 : wx3), a = pa * w;
                    sa += a; sr += ((p >> 16) & 255) * a; sg += ((p >> 8) & 255) * a; sb += (p & 255) * a;
                }
            }
            int ai = (int)Math.Round(sa); if (ai <= 0) return 0; if (ai > 255) ai = 255;
            Func<double, int> ch = c => { int v2 = (int)Math.Round(c / sa); return v2 < 0 ? 0 : v2 > 255 ? 255 : v2; };
            return Px.Argb(ai, ch(sr), ch(sg), ch(sb));
        }
    }
}
