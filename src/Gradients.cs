// Hallow Paint 1.5 - multi-stop gradients: any number of colour stops (each with its own opacity) along a linear or radial gradient,
// edited on a small strip in the gradient tool's bar (click the strip to add a stop, drag one to move it, drag it off the strip or
// press the bin to remove it, double-click to change its colour). The pure parts - the 256-colour table the gradient tool draws with,
// adding / moving / removing stops, saving them in settings - are tested.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    public class GradientStop
    {
        public double Pos; public uint Color;   // 0..1 along the gradient; straight-alpha colour (its alpha is the stop's opacity)
        public GradientStop(double pos, uint color) { Pos = pos; Color = color; }
        public GradientStop Copy() { return new GradientStop(Pos, Color); }
    }

    public static class Gradients
    {
        public const int MaxStops = 16;
        public static List<GradientStop> Default(uint a, uint b) { return new List<GradientStop> { new GradientStop(0, a), new GradientStop(1, b) }; }
        public static List<GradientStop> Copy(List<GradientStop> l) { return l.Select(s => s.Copy()).ToList(); }
        static List<GradientStop> Sorted(List<GradientStop> l) { return l.Select((s, i) => new { s, i }).OrderBy(x => x.s.Pos).ThenBy(x => x.i).Select(x => x.s).ToList(); }
        // the colour at t (0..1): mixed premultiplied between the stops either side; before the first / after the last = that stop
        public static uint At(List<GradientStop> stops, double t)
        {
            if (stops == null || stops.Count == 0) return 0;
            var s = Sorted(stops);
            if (t <= s[0].Pos) return s[0].Color;
            for (int i = 1; i < s.Count; i++)
            {
                if (t > s[i].Pos) continue;
                double span = s[i].Pos - s[i - 1].Pos; if (span <= 1e-9) return s[i].Color;
                return Px.Lerp(s[i - 1].Color, s[i].Color, (int)Math.Round((t - s[i - 1].Pos) / span * 255));
            }
            return s[s.Count - 1].Color;
        }
        // the 256 colours the gradient tool draws with
        public static uint[] Lut(List<GradientStop> stops) { var o = new uint[256]; for (int i = 0; i < 256; i++) o[i] = At(stops, i / 255.0); return o; }
        public static uint[] Reversed(uint[] lut) { var o = (uint[])lut.Clone(); Array.Reverse(o); return o; }
        // a new stop at pos with the colour already there; its index (-1 = already the most stops)
        public static int Add(List<GradientStop> stops, double pos)
        {
            if (stops.Count >= MaxStops) return -1;
            pos = Clamp(pos); stops.Add(new GradientStop(pos, At(stops, pos))); return stops.Count - 1;
        }
        public static void Move(List<GradientStop> stops, int i, double pos) { if (i >= 0 && i < stops.Count) stops[i].Pos = Clamp(pos); }
        // a gradient keeps at least two stops
        public static bool Remove(List<GradientStop> stops, int i) { if (stops.Count <= 2 || i < 0 || i >= stops.Count) return false; stops.RemoveAt(i); return true; }
        public static void Reverse(List<GradientStop> stops) { foreach (var s in stops) s.Pos = 1 - s.Pos; }
        static double Clamp(double v) { return double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(1, v)); }

        // settings: "0:#FF000000;0.5:#80FF0000;1:#FFFFFFFF"
        public static string Format(List<GradientStop> stops)
        {
            return string.Join(";", Sorted(stops).Select(s => Math.Round(s.Pos, 4).ToString(CultureInfo.InvariantCulture) + ":#" + s.Color.ToString("X8")));
        }
        // null when the text isn't a valid list (the default two stops apply then)
        public static List<GradientStop> Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var o = new List<GradientStop>();
            foreach (var part in s.Split(';'))
            {
                var kv = part.Split(':'); if (kv.Length != 2) return null;
                double p; uint c;
                if (!double.TryParse(kv[0], NumberStyles.Float, CultureInfo.InvariantCulture, out p) || double.IsNaN(p) || !Px.TryHex(kv[1], out c)) return null;
                o.Add(new GradientStop(Clamp(p), c));
                if (o.Count > MaxStops) return null;
            }
            return o.Count >= 2 ? o : null;
        }
        public static BitmapSource Strip(List<GradientStop> stops)
        {
            var lut = Lut(stops); var b = BitmapSource.Create(256, 1, 96, 96, PixelFormats.Bgra32, null, lut, 256 * 4); b.Freeze(); return b;
        }
    }

    // the stop strip in the gradient tool's bar
    public class GradientStopsEditor : FrameworkElement
    {
        public readonly List<GradientStop> Stops;
        public int Selected;
        public event Action Changed, SelectionChanged;
        public event Action<int> EditColor;     // double-click on a stop
        const double Pad = 7, BarTop = 3, BarH = 15, MarkTop = 20;
        int dragging = -1; bool removing; Point downAt;
        public GradientStopsEditor(List<GradientStop> stops)
        {
            Stops = stops; Width = 224; Height = 36; Cursor = Cursors.Hand; Focusable = false;
            ToolTip = "Click to add a stop, drag to move it, drag it off the strip to remove it, double-click to change its colour";
            Selected = Math.Min(Stops.Count - 1, 0);
        }
        double XOf(double pos) { return Pad + pos * (ActualWidth - 2 * Pad); }
        double PosOf(double x) { return Math.Max(0, Math.Min(1, (x - Pad) / Math.Max(1, ActualWidth - 2 * Pad))); }
        int HitStop(Point p)
        {
            if (p.Y < MarkTop - 4) return -1;
            int best = -1; double bd = 7;
            // the selected stop wins a tie (stops on top of each other)
            for (int i = 0; i < Stops.Count; i++) { double d = Math.Abs(XOf(Stops[i].Pos) - p.X); if (d < bd || (d <= bd && i == Selected)) { bd = d; best = i; } }
            return best;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(this); int i = HitStop(p);
            if (e.ClickCount == 2 && i >= 0) { Selected = i; Fire(SelectionChanged); if (EditColor != null) EditColor(i); e.Handled = true; return; }
            if (i < 0) { i = Gradients.Add(Stops, PosOf(p.X)); if (i < 0) return; Fire(Changed); }
            Selected = i; Fire(SelectionChanged);
            dragging = i; removing = false; downAt = p; CaptureMouse(); InvalidateVisual(); e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging < 0) return;
            var p = e.GetPosition(this);
            removing = Stops.Count > 2 && (p.Y > ActualHeight + 18 || p.Y < -18);
            if (Math.Abs(p.X - downAt.X) >= 1) { Gradients.Move(Stops, dragging, PosOf(p.X)); Fire(Changed); }
            InvalidateVisual();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (dragging < 0) return;
            int i = dragging; dragging = -1; if (IsMouseCaptured) ReleaseMouseCapture();
            if (removing && Gradients.Remove(Stops, i)) { Selected = Math.Max(0, Math.Min(Stops.Count - 1, i - 1)); Fire(Changed); Fire(SelectionChanged); }
            removing = false; InvalidateVisual();
        }
        void Fire(Action a) { if (a != null) a(); }
        public void Refresh() { Selected = Math.Max(0, Math.Min(Stops.Count - 1, Selected)); InvalidateVisual(); }

        static Brush checker;
        static Brush Checker()
        {
            if (checker != null) return checker;
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            dg.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)), null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 4, 4)), new RectangleGeometry(new Rect(4, 4, 4, 4)) } }));
            var b = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute }; b.Freeze(); checker = b; return b;
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth; if (w <= 2 * Pad) return;
            var bar = new Rect(Pad, BarTop, w - 2 * Pad, BarH);
            var line = Ui.Res("Line") as Brush ?? Brushes.Gray; var text = Ui.Res("Text") as Brush ?? Brushes.White;
            dc.PushClip(new RectangleGeometry(bar, 4, 4));
            dc.DrawRectangle(Checker(), null, bar);
            var img = new ImageBrush(Gradients.Strip(Stops)) { Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Linear);
            dc.DrawRectangle(img, null, bar);
            dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen(line, 1), bar, 4, 4);
            for (int i = 0; i < Stops.Count; i++)
            {
                if (i == dragging && removing) continue;
                double x = Math.Round(XOf(Stops[i].Pos)) + 0.5; bool sel = i == Selected;
                var tri = new StreamGeometry();
                using (var c = tri.Open()) { c.BeginFigure(new Point(x, MarkTop - 1), true, true); c.LineTo(new Point(x + 4.5, MarkTop + 4), true, false); c.LineTo(new Point(x - 4.5, MarkTop + 4), true, false); }
                var edge = sel ? Accent.Brush : text;
                dc.DrawGeometry(edge, null, tri);
                var sq = new Rect(x - 5.5, MarkTop + 4, 11, 11);
                dc.DrawRoundedRectangle(Checker(), null, sq, 2, 2);
                dc.DrawRoundedRectangle(Ops.Solid(Stops[i].Color), new Pen(edge, sel ? 2 : 1), sq, 2, 2);
            }
        }
    }
}
