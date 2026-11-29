// Hallow Paint 1.2 - free transform of the selected pixels (or the whole layer's content when nothing is selected), or of the
// selection outline alone. The pixels are lifted once; while you drag the handles the layer shows a quick nearest-pixel preview, and
// Apply renders the result properly: scaling with the same bicubic resampler as Image > Resize (an exact copy when only moved), then
// rotation by bicubic (Catmull-Rom) sampling, premultiplied so edges don't darken. One undo step; Cancel puts everything back.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace HallowPaint
{
    public class TransformOp
    {
        public readonly Document Doc; readonly Surface s; readonly TileBackup bk; readonly Selection sel0;
        public readonly PxRect Src;            // the lifted box (image px)
        public readonly bool OutlineOnly;      // move / scale / rotate the selection, not the pixels
        readonly uint[] lifted;                // Src.W x Src.H, straight alpha (partly selected pixels lifted partly)
        readonly byte[] mask;                  // the selection inside Src (null = no selection)
        public double Cx, Cy, Sx = 1, Sy = 1, Angle;   // where the box's centre is, its scale, its rotation (radians, clockwise)
        PxRect lastDest; bool finished;

        // null when there's nothing to transform (an empty layer, or "outline only" without a selection)
        public static TransformOp Start(Document d, bool outlineOnly)
        {
            if (outlineOnly && d.Sel == null) return null;
            var src = d.Sel != null ? d.Sel.Bounds : ContentBounds(d.ActiveLayer.S);
            if (src.IsEmpty) return null;
            return new TransformOp(d, src, outlineOnly);
        }
        TransformOp(Document d, PxRect src, bool outlineOnly)
        {
            Doc = d; s = d.ActiveLayer.S; bk = new TileBackup(s); sel0 = d.Sel; Src = src; OutlineOnly = outlineOnly;
            Cx = src.X + src.W / 2.0; Cy = src.Y + src.H / 2.0;
            if (sel0 != null) { mask = new byte[src.W * src.H]; for (int y = 0; y < src.H; y++) Buffer.BlockCopy(sel0.M, (src.Y + y) * d.W + src.X, mask, y * src.W, src.W); }
            if (!outlineOnly)
            {
                lifted = s.CopyRect(src);
                if (mask != null) for (int i = 0; i < lifted.Length; i++) lifted[i] = Ops.MoveOp.Lift(lifted[i], mask[i]);
                bk.Ensure(src);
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

        public bool IsIdentity { get { return Math.Abs(Sx - 1) < 1e-9 && Math.Abs(Sy - 1) < 1e-9 && Math.Abs(Angle) < 1e-9 && Math.Abs(Cx - (Src.X + Src.W / 2.0)) < 1e-9 && Math.Abs(Cy - (Src.Y + Src.H / 2.0)) < 1e-9; } }
        public double Width { get { return Src.W * Sx; } }
        public double Height { get { return Src.H * Sy; } }
        // box corner (ux, uy in -1 / 0 / 1) in image px
        public Point At(double ux, double uy)
        {
            double lx = ux * Src.W * Sx / 2, ly = uy * Src.H * Sy / 2, c = Math.Cos(Angle), sn = Math.Sin(Angle);
            return new Point(Cx + lx * c - ly * sn, Cy + lx * sn + ly * c);
        }
        public Point[] Corners { get { return new[] { At(-1, -1), At(1, -1), At(1, 1), At(-1, 1) }; } }
        // an image point in the box's own (unrotated, unscaled-from-centre) frame
        public Vector Local(Point p) { double c = Math.Cos(Angle), sn = Math.Sin(Angle), dx = p.X - Cx, dy = p.Y - Cy; return new Vector(dx * c + dy * sn, -dx * sn + dy * c); }
        public bool Inside(Point p) { var v = Local(p); return Math.Abs(v.X) <= Math.Abs(Width) / 2 && Math.Abs(v.Y) <= Math.Abs(Height) / 2; }
        PxRect DestBounds()
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            foreach (var p in Corners) { l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y); }
            return PxRect.LTRB((int)Math.Floor(l) - 1, (int)Math.Floor(t) - 1, (int)Math.Ceiling(r) + 1, (int)Math.Ceiling(b) + 1).Intersect(s.Bounds);
        }

        // ---- the quick preview (nearest pixel); returns what to redraw
        public PxRect Preview()
        {
            if (finished) return new PxRect();
            var dest = DestBounds(); var changed = lastDest.Union(dest).Union(Src);
            if (OutlineOnly) { lastDest = dest; return changed; }
            bk.Ensure(dest); bk.RestoreAll(); Hole();
            double c = Math.Cos(Angle), sn = Math.Sin(Angle), isx = 1 / Sx, isy = 1 / Sy; int W = Src.W, H = Src.H;
            Action<int> row = y =>
            {
                for (int x = dest.X; x < dest.Right; x++)
                {
                    double dx = x + 0.5 - Cx, dy = y + 0.5 - Cy;
                    double u = (dx * c + dy * sn) * isx + W / 2.0, v = (-dx * sn + dy * c) * isy + H / 2.0;
                    if (u < 0 || v < 0 || u >= W || v >= H) continue;
                    uint p = lifted[(int)v * W + (int)u]; if ((p >> 24) == 0) continue;
                    int i = y * s.W + x; s.P[i] = Px.Over(s.P[i], p, 255, BlendMode.Normal);
                }
            };
            if (dest.Area > 40000) Parallel.For(dest.Y, dest.Bottom, row); else for (int y = dest.Y; y < dest.Bottom; y++) row(y);
            lastDest = dest; return changed;
        }
        void Hole()
        {
            for (int y = 0; y < Src.H; y++)
                for (int x = 0; x < Src.W; x++)
                {
                    int i = (Src.Y + y) * s.W + Src.X + x; s.P[i] = Ops.MoveOp.Leave(s.P[i], mask == null ? 255 : mask[y * Src.W + x]);
                }
        }

        // ---- Apply: the proper render, one undo step. null = nothing changed.
        public UndoEntry Apply()
        {
            if (finished) return null; finished = true;
            if (IsIdentity) { if (!OutlineOnly) bk.RestoreAll(); Doc.Sel = sel0; Doc.Touch(lastDest.Union(Src)); Doc.FireStructure(); return null; }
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
            }
            var e = new UndoEntry { Name = OutlineOnly ? "Transform selection" : "Free transform", Patches = patches, Dirty = Src.Union(dest) };
            if (sel0 != null) { e.HasSel = true; e.SelBefore = sel0; e.SelAfter = selAfter; }
            Doc.Sel = selAfter;
            if (patches.Count > 0 || e.HasSel) Doc.History.Push(e); else e = null;
            Doc.Touch(Src.Union(dest).Union(lastDest)); Doc.FireStructure();
            return e;
        }
        public void Cancel()
        {
            if (finished) return; finished = true;
            if (!OutlineOnly) bk.RestoreAll();
            Doc.Sel = sel0; Doc.Touch(lastDest.Union(Src)); Doc.FireStructure();
        }

        // the lifted pixels (W x H) through the transform: resized to the new size first (bicubic, exact when the size is the same),
        // then turned and placed. put(index in the image, straight-alpha colour) for every pixel the result covers.
        void Render(uint[] px, PxRect dest, Action<int, uint> put)
        {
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
