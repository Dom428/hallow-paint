// Hallow Paint - the canvas. Only what's on screen is drawn: a bitmap the size of the view (in device pixels) is filled from the
// composite for the visible part of the image, so an 8K picture costs no more to show than a small one. A stroke redraws just the
// screen rectangle it changed (the "dirty rectangle"). Zoom is device pixels per image pixel (100% = one image pixel on one screen
// pixel, also at 150% display scaling); at 800% and more a pixel grid is drawn. Pan with space-drag, the middle button or the wheel.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowPaint
{
    public class CanvasView : FrameworkElement
    {
        public Document Doc { get; private set; }
        public double Zoom = 1;          // device px per image px
        public double OffX, OffY;        // where the image's corner is, in device px
        public bool PixelGrid = true;
        public double Scale = 1;         // device px per DIP
        WriteableBitmap wb; int vw, vh; int[] buf;
        bool fitPending = true;
        public bool Fitted;              // the view is "fit in window" (a resize of the window fits again)
        public Action<DrawingContext> Overlay;
        public event Action ViewChanged;
        public double LastRenderMs;      // the last full redraw (status / tests)
        public static readonly double[] Steps = { 1 / 32.0, 1 / 24.0, 1 / 16.0, 1 / 12.0, 1 / 8.0, 1 / 6.0, 1 / 4.0, 1 / 3.0, 1 / 2.0, 2 / 3.0, 1, 1.5, 2, 3, 4, 6, 8, 12, 16, 24, 32, 48, 64 };
        public const double MinZoom = 1 / 32.0, MaxZoom = 64;
        public uint BackColor = 0xFF110E16;
        const uint CheckA = 0xFFFFFFFF, CheckB = 0xFFD6D6D6;

        public CanvasView() { ClipToBounds = true; SnapsToDevicePixels = true; }

        public void SetDoc(Document d)
        {
            if (Doc != null) { Doc.Changed -= OnChanged; Doc.Structure -= OnStructure; }
            Doc = d; d.Changed += OnChanged; d.Structure += OnStructure;
            fitPending = true; Refresh();
        }
        void OnChanged(PxRect r) { RenderImageRect(r); }
        int lastW, lastH;
        void OnStructure()
        {
            if (Doc.W != lastW || Doc.H != lastH) { if (lastW > 0) FitIfLost(); lastW = Doc.W; lastH = Doc.H; }
            RenderAll(); InvalidateVisual();
        }
        void FitIfLost() { Clamp(); }

        // ---- coordinates
        public Point ToImage(Point dip) { return new Point((dip.X * Scale - OffX) / Zoom, (dip.Y * Scale - OffY) / Zoom); }
        public Point ToDip(Point img) { return new Point((img.X * Zoom + OffX) / Scale, (img.Y * Zoom + OffY) / Scale); }
        public double ImageToDip(double len) { return len * Zoom / Scale; }

        // ---- zoom / pan
        public void Fit() { Fit(false); }
        public void Fit(bool allowEnlarge)
        {
            if (Doc == null || vw <= 0 || vh <= 0) { fitPending = true; return; }
            double m = 24 * Scale;
            double z = Math.Min((vw - 2 * m) / Doc.W, (vh - 2 * m) / Doc.H);
            if (!allowEnlarge) z = Math.Min(1, z);
            Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, z));
            OffX = (vw - Doc.W * Zoom) / 2; OffY = (vh - Doc.H * Zoom) / 2; Snap();
            fitPending = false; Fitted = true; Refresh();
        }
        // v1.4 tabs: back to a tab's own zoom and scroll (or fit, for a tab not seen yet / one that was fitted)
        public void Restore(bool has, double zoom, double offX, double offY, bool fitted)
        {
            if (Doc == null) return;
            if (!has || fitted || vw <= 0) { if (vw > 0) Fit(has && fitted && zoom > 1); else fitPending = true; return; }
            Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, zoom)); OffX = offX; OffY = offY; Fitted = false; fitPending = false;
            Clamp(); Refresh();
        }
        public void ActualSize() { ZoomAt(1, new Point(vw / 2.0 / Scale, vh / 2.0 / Scale)); }
        public void ZoomAt(double z, Point dipAnchor)
        {
            if (Doc == null) return;
            z = Math.Max(MinZoom, Math.Min(MaxZoom, z));
            var img = ToImage(dipAnchor);
            Zoom = z; Fitted = false; OffX = dipAnchor.X * Scale - img.X * z; OffY = dipAnchor.Y * Scale - img.Y * z;
            Clamp(); Refresh();
        }
        public void ZoomStep(int dir, Point dipAnchor)
        {
            double z = Zoom;
            if (dir > 0) { foreach (var s in Steps) if (s > z * 1.001) { z = s; break; } }
            else { for (int i = Steps.Length - 1; i >= 0; i--) if (Steps[i] < z * 0.999) { z = Steps[i]; break; } }
            ZoomAt(z, dipAnchor);
        }
        public void ZoomStep(int dir) { ZoomStep(dir, new Point(vw / 2.0 / Scale, vh / 2.0 / Scale)); }
        public void PanBy(double dxDip, double dyDip) { Fitted = false; OffX += dxDip * Scale; OffY += dyDip * Scale; Clamp(); Refresh(); }
        public void PanTo(double offX, double offY) { Fitted = false; OffX = offX; OffY = offY; Clamp(); Refresh(); }
        // a small image stays centred; a big one can't be pushed off screen
        void Clamp()
        {
            if (Doc == null) return;
            double iw = Doc.W * Zoom, ih = Doc.H * Zoom, m = 48 * Scale;
            if (iw <= vw) OffX = (vw - iw) / 2; else OffX = Math.Min(m, Math.Max(vw - iw - m, OffX));
            if (ih <= vh) OffY = (vh - ih) / 2; else OffY = Math.Min(m, Math.Max(vh - ih - m, OffY));
            Snap();
        }
        // whole device pixels when zoomed in, so pixels stay square and the grid stays even
        void Snap() { OffX = Math.Round(OffX); OffY = Math.Round(OffY); }
        public void Refresh() { RenderAll(); InvalidateVisual(); var h = ViewChanged; if (h != null) h(); }
        public int ViewW { get { return vw; } }
        public int ViewH { get { return vh; } }

        // ---- the bitmap
        bool EnsureBitmap()
        {
            var dpi = VisualTreeHelper.GetDpi(this); Scale = dpi.DpiScaleX <= 0 ? 1 : dpi.DpiScaleX;
            int w = (int)Math.Ceiling(ActualWidth * Scale), h = (int)Math.Ceiling(ActualHeight * Scale);
            if (w <= 0 || h <= 0) return false;
            if (wb != null && w == vw && h == vh) return true;
            double cx = vw > 0 ? (vw / 2.0 - OffX) / Zoom : 0, cy = vh > 0 ? (vh / 2.0 - OffY) / Zoom : 0; bool had = vw > 0;
            vw = w; vh = h; wb = new WriteableBitmap(w, h, 96 * Scale, 96 * Scale, PixelFormats.Bgra32, null); buf = new int[w * h]; ant = new byte[w * h];
            if (Doc != null)
            {
                if (fitPending || !had || Fitted) Fit(Fitted && had && Zoom > 1);
                else { OffX = vw / 2.0 - cx * Zoom; OffY = vh / 2.0 - cy * Zoom; Clamp(); }
            }
            RenderAll(); return true;
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); if (EnsureBitmap()) { InvalidateVisual(); var h = ViewChanged; if (h != null) h(); } }
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); wb = null; EnsureBitmap(); InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            EnsureBitmap();
            if (wb != null) dc.DrawImage(wb, new Rect(0, 0, vw / Scale, vh / Scale));
            if (Overlay != null) Overlay(dc);
        }

        public void RenderAll()
        {
            if (wb == null) return;
            var t = System.Diagnostics.Stopwatch.StartNew();
            RenderDev(new PxRect(0, 0, vw, vh));
            LastRenderMs = t.Elapsed.TotalMilliseconds;
        }
        public void RenderImageRect(PxRect r)
        {
            if (wb == null || r.IsEmpty) return;
            int x0 = (int)Math.Floor(r.X * Zoom + OffX) - 1, y0 = (int)Math.Floor(r.Y * Zoom + OffY) - 1;
            int x1 = (int)Math.Ceiling(r.Right * Zoom + OffX) + 2, y1 = (int)Math.Ceiling(r.Bottom * Zoom + OffY) + 2;
            RenderDev(PxRect.LTRB(x0, y0, x1, y1));
        }
        // fill device rectangle dr of the view bitmap
        public void RenderDev(PxRect dr)
        {
            if (wb == null) return;
            dr = dr.Intersect(new PxRect(0, 0, vw, vh)); if (dr.IsEmpty) return;
            var d = Doc; uint bg = BackColor;
            if (d == null) { for (int y = dr.Y; y < dr.Bottom; y++) for (int x = dr.X; x < dr.Right; x++) buf[y * vw + x] = (int)bg; Push(dr); return; }
            double z = Zoom; int W = d.W, H = d.H; var comp = d.Comp; var sel = d.Sel;
            int k = z >= 1 ? 1 : Math.Min(3, (int)Math.Ceiling(1 / z - 0.01));
            int cw = dr.W + 1, ch = dr.H + 1;   // one extra column / row before the rectangle (for edges)
            var colS = new int[cw * k]; var rowS = new int[ch * k]; var colC = new int[cw]; var rowC = new int[ch];
            var colG = new bool[cw]; var rowG = new bool[ch]; var colK = new int[cw]; var rowK = new int[ch];
            for (int i = 0; i < cw; i++)
            {
                int dx = dr.X - 1 + i;
                for (int s = 0; s < k; s++) { int ix = (int)Math.Floor((dx + (s + 0.5) / k - OffX) / z); colS[i * k + s] = ix < 0 || ix >= W ? -1 : ix; }
                int c = (int)Math.Floor((dx + 0.5 - OffX) / z); colC[i] = c < 0 || c >= W ? -1 : c;
                colG[i] = Math.Floor((dx - OffX) / z) != Math.Floor((dx - 1 - OffX) / z);
                colK[i] = ((int)Math.Floor((dx - OffX) / 8)) & 1;
            }
            for (int i = 0; i < ch; i++)
            {
                int dy = dr.Y - 1 + i;
                for (int s = 0; s < k; s++) { int iy = (int)Math.Floor((dy + (s + 0.5) / k - OffY) / z); rowS[i * k + s] = iy < 0 || iy >= H ? -1 : iy; }
                int c = (int)Math.Floor((dy + 0.5 - OffY) / z); rowC[i] = c < 0 || c >= H ? -1 : c;
                rowG[i] = Math.Floor((dy - OffY) / z) != Math.Floor((dy - 1 - OffY) / z);
                rowK[i] = ((int)Math.Floor((dy - OffY) / 8)) & 1;
            }
            bool grid = PixelGrid && z >= 8; int phase = antPhase;
            int[] b = buf; int stride = vw;
            Action<int> row = j =>
            {
                int i = j + 1, dy = dr.Y + j, iyC = rowC[i], iyP = rowC[i - 1]; int line = dy * stride;
                for (int ii = 1; ii < cw; ii++)
                {
                    int dx = dr.X + ii - 1, ixC = colC[ii];
                    uint o;
                    if (ixC < 0 || iyC < 0) o = bg;
                    else
                    {
                        uint ck = ((colK[ii] ^ rowK[i]) == 0) ? CheckA : CheckB;
                        if (k == 1) o = OverChecker(comp[iyC * W + ixC], ck);
                        else
                        {
                            int n = 0, sr = 0, sg = 0, sb = 0;
                            for (int sy = 0; sy < k; sy++)
                            {
                                int iy = rowS[i * k + sy]; if (iy < 0) continue; int rbase = iy * W;
                                for (int sx = 0; sx < k; sx++)
                                {
                                    int ix = colS[ii * k + sx]; if (ix < 0) continue;
                                    uint c = OverChecker(comp[rbase + ix], ck); sr += (int)((c >> 16) & 255); sg += (int)((c >> 8) & 255); sb += (int)(c & 255); n++;
                                }
                            }
                            o = n == 0 ? bg : 0xFF000000 | (uint)((sr / n) << 16) | (uint)((sg / n) << 8) | (uint)(sb / n);
                        }
                        if (grid && (colG[ii] || rowG[i])) o = 0xFF000000 | ((o & 0xFEFEFE) >> 1) | 0x404040;
                    }
                    byte isAnt = 0;
                    if (sel != null)
                    {
                        // the edge is where the selection crosses half (feathered edges show their middle)
                        bool m = ixC >= 0 && iyC >= 0 && sel.M[iyC * W + ixC] >= 128;
                        int ixP = colC[ii - 1];
                        bool mx = ixP >= 0 && iyC >= 0 && sel.M[iyC * W + ixP] >= 128, my = ixC >= 0 && iyP >= 0 && sel.M[iyP * W + ixC] >= 128;
                        if (m != mx || m != my) { o = AntColor(dx, dy, phase); isAnt = 1; }
                    }
                    ant[line + dx] = isAnt;
                    b[line + dx] = (int)o;
                }
            };
            if (dr.Area > 60000) Parallel.For(0, dr.H, row); else for (int j = 0; j < dr.H; j++) row(j);
            Push(dr);
            if (sel != null) StartAnts();
        }

        // ---- v1.2: marching ants. The edge pixels are remembered while drawing; a timer only recolours those (cheap at any size).
        // Windows' "animation effects" off = they stand still.
        byte[] ant; int antPhase; DispatcherTimer antTimer;
        static uint AntColor(int dx, int dy, int phase) { return (((dx + dy + 8 - phase) >> 2) & 1) == 0 ? 0xFF000000 : 0xFFFFFFFF; }
        public static bool AnimateAnts = true;
        void StartAnts()
        {
            if (antTimer != null || !AnimateAnts || HallowPaint.Snap.On) return;
            bool motion = true; try { motion = SystemParameters.ClientAreaAnimation; } catch { }
            if (!motion) return;
            antTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(110) };
            antTimer.Tick += (s, e) => MarchAnts();
            antTimer.Start();
        }
        public int AntPhase { get { return antPhase; } }
        // one step of the ants (the timer calls it; tests can too)
        public void MarchAnts()
        {
            if (Doc == null || Doc.Sel == null || wb == null) { if (antTimer != null) { antTimer.Stop(); antTimer = null; } return; }
            if (!IsVisible && !HallowPaint.Snap.On && antTimer != null) return;
            antPhase = (antPhase + 1) & 7;
            // the screen box the selection covers (plus a pixel for the edge)
            var sb = Doc.Sel.Bounds; int ph = antPhase;
            var dr = PxRect.LTRB((int)Math.Floor(sb.X * Zoom + OffX) - 2, (int)Math.Floor(sb.Y * Zoom + OffY) - 2, (int)Math.Ceiling(sb.Right * Zoom + OffX) + 2, (int)Math.Ceiling(sb.Bottom * Zoom + OffY) + 2).Intersect(new PxRect(0, 0, vw, vh));
            if (dr.IsEmpty) return;
            int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
            for (int y = dr.Y; y < dr.Bottom; y++)
            {
                int line = y * vw;
                for (int x = dr.X; x < dr.Right; x++)
                    if (ant[line + x] != 0) { buf[line + x] = (int)AntColor(x, y, ph); if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; b = y; }
            }
            if (r >= 0) Push(PxRect.LTRB(l, t, r + 1, b + 1));
        }
        static uint OverChecker(uint c, uint ck)
        {
            uint a = c >> 24; if (a == 255) return c; if (a == 0) return ck;
            uint na = 255 - a;
            uint r = (((c >> 16) & 255) * a + ((ck >> 16) & 255) * na + 127) / 255, g = (((c >> 8) & 255) * a + ((ck >> 8) & 255) * na + 127) / 255, bb = ((c & 255) * a + (ck & 255) * na + 127) / 255;
            return 0xFF000000 | (r << 16) | (g << 8) | bb;
        }
        void Push(PxRect dr)
        {
            wb.Lock();
            try
            {
                var p = wb.BackBuffer; int bs = wb.BackBufferStride;
                for (int y = dr.Y; y < dr.Bottom; y++) Marshal.Copy(buf, y * vw + dr.X, p + y * bs + dr.X * 4, dr.W);
                wb.AddDirtyRect(new Int32Rect(dr.X, dr.Y, dr.W, dr.H));
            }
            finally { wb.Unlock(); }
        }
        // what the view shows (tests and --snap read it)
        public uint ViewPixel(int dx, int dy) { return (uint)buf[dy * vw + dx]; }
    }

    // ---- rulers (image pixels), top and left
    public class Ruler : FrameworkElement
    {
        readonly CanvasView v; readonly bool horizontal;
        public Ruler(CanvasView view, bool h) { v = view; ClipToBounds = true; horizontal = h; if (h) Height = 20; else Width = 20; v.ViewChanged += InvalidateVisual; }
        public Point? Mouse;   // image coordinates (a marker)
        protected override void OnRender(DrawingContext dc)
        {
            var bg = Ui.Res("Panel"); var line = Ui.Res("Line"); var fg = Ui.Res("Muted");
            dc.DrawRectangle(bg, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var pen = new Pen(fg, 1); pen.Freeze();
            dc.DrawLine(new Pen(line, 1), horizontal ? new Point(0, ActualHeight - 0.5) : new Point(ActualWidth - 0.5, 0), horizontal ? new Point(ActualWidth, ActualHeight - 0.5) : new Point(ActualWidth - 0.5, ActualHeight));
            if (v.Doc == null) return;
            double perPx = v.ImageToDip(1); if (perPx <= 0) return;
            double step = 1; foreach (var s in new double[] { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000 }) { step = s; if (s * perPx >= 60) break; }
            double len = horizontal ? ActualWidth : ActualHeight;
            var a = v.ToImage(new Point(0, 0)); var b = v.ToImage(new Point(len, len));
            double from = Math.Floor((horizontal ? a.X : a.Y) / step) * step, to = horizontal ? b.X : b.Y;
            var tf = new Typeface("Segoe UI");
            for (double i = from; i <= to; i += step / 5)
            {
                var p = v.ToDip(new Point(i, i)); double pos = Math.Round(horizontal ? p.X : p.Y) + 0.5;
                bool major = Math.Abs(i / step - Math.Round(i / step)) < 1e-6;
                double tick = major ? 10 : 4;
                if (horizontal) dc.DrawLine(pen, new Point(pos, ActualHeight - tick), new Point(pos, ActualHeight));
                else dc.DrawLine(pen, new Point(ActualWidth - tick, pos), new Point(ActualWidth, pos));
                if (major)
                {
#pragma warning disable 618
                    var ft = new FormattedText(((long)Math.Round(i)).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 9.5, fg);
#pragma warning restore 618
                    if (horizontal) dc.DrawText(ft, new Point(pos + 3, 1));
                    else { dc.PushTransform(new RotateTransform(-90, 2, pos - 3)); dc.DrawText(ft, new Point(2, pos - 3)); dc.Pop(); }
                }
            }
            if (Mouse.HasValue)
            {
                var p = v.ToDip(Mouse.Value); var ab = Accent.Brush; var ap = new Pen(ab, 1);
                if (horizontal) dc.DrawLine(ap, new Point(Math.Round(p.X) + 0.5, 0), new Point(Math.Round(p.X) + 0.5, ActualHeight));
                else dc.DrawLine(ap, new Point(0, Math.Round(p.Y) + 0.5), new Point(ActualWidth, Math.Round(p.Y) + 0.5));
            }
        }
    }
}
