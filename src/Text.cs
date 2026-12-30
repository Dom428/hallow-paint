// Hallow Paint 1.5 - editable text layers. The text tool makes a layer of its own that remembers the words, font, size, colour, bold /
// italic and alignment, so clicking the text again (or Layers > Edit text) opens it for editing. The layer's pixels are always the
// text drawn (WPF draws it, the same way as the 1.0 text tool), so the composite, flat saves and thumbnails need nothing special; a
// .hpaint keeps the text settings beside the layer's picture (older versions just see the picture). Painting, filters or a transform
// on a text layer turn it into plain pixels first - as its own undo step, so Ctrl+Z gives the editable text back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    public class TextInfo
    {
        public string Text = "", Font = "Segoe UI";
        public double Size = 36;
        public bool Bold, Italic, Antialias = true;
        public uint Color = 0xFF000000;
        public int Align;            // 0 = left, 1 = centre, 2 = right (lines inside the block; the block starts at X, Y)
        public double X, Y;          // the block's top-left in image px
        public TextInfo Copy() { return (TextInfo)MemberwiseClone(); }
        public bool SameAs(TextInfo o)
        {
            return o != null && o.Text == Text && o.Font == Font && Math.Abs(o.Size - Size) < 1e-9 && o.Bold == Bold && o.Italic == Italic && o.Antialias == Antialias
                && o.Color == Color && o.Align == Align && Math.Abs(o.X - X) < 1e-9 && Math.Abs(o.Y - Y) < 1e-9;
        }
        public static string AlignName(int a) { return a == 1 ? "center" : a == 2 ? "right" : "left"; }
        public static int ParseAlign(string s) { s = (s ?? "").Trim().ToLowerInvariant(); return s == "center" || s == "centre" ? 1 : s == "right" ? 2 : 0; }
        public static TextAlignment Wpf(int a) { return a == 1 ? TextAlignment.Center : a == 2 ? TextAlignment.Right : TextAlignment.Left; }
        public FormattedText Format()
        {
            var tf = new Typeface(new FontFamily(string.IsNullOrWhiteSpace(Font) ? "Segoe UI" : Font), Italic ? FontStyles.Italic : FontStyles.Normal, Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
#pragma warning disable 618
            var ft = new FormattedText(Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Math.Max(1, Size), Ops.Solid(Color));
#pragma warning restore 618
            // the lines line up inside a block as wide as the widest line (so the block's left edge stays put)
            double w = ft.WidthIncludingTrailingWhitespace;
            if (Align != 0 && w > 0) { ft.MaxTextWidth = w + 0.5; ft.TextAlignment = Wpf(Align); }
            return ft;
        }
        // the area the text covers (with room for italic overhang), in image px
        public Rect Cover()
        {
            var ft = Format();
            return new Rect(X - 2, Y - 2, ft.WidthIncludingTrailingWhitespace + Size * 0.5 + 4, ft.Height + 4);
        }
    }

    public static class TextLayers
    {
        // the text drawn on a transparent layer the size of the picture
        public static Surface Render(TextInfo t, int w, int h)
        {
            var s = new Surface(w, h);
            if (string.IsNullOrEmpty(t.Text)) return s;
            var r = PxRect.Around(t.Cover()).Inflate(1).Intersect(s.Bounds);
            if (r.IsEmpty) return s;
            var ft = t.Format();
            var dg = new DrawingGroup();
            RenderOptions.SetEdgeMode(dg, t.Antialias ? EdgeMode.Unspecified : EdgeMode.Aliased);
            using (var dc = dg.Open())
            {
                dc.PushTransform(new TranslateTransform(-r.X, -r.Y));
                if (t.Antialias) dc.DrawText(ft, new Point(t.X, t.Y));
                else { var g = ft.BuildGeometry(new Point(t.X, t.Y)); dc.DrawGeometry(Ops.Solid(t.Color), null, g); }   // hard edges
                dc.Pop();
            }
            var dv = new DrawingVisual();
            TextOptions.SetTextFormattingMode(dv, TextFormattingMode.Ideal);
            using (var dc = dv.RenderOpen()) dc.DrawDrawing(dg);
            var rtb = new RenderTargetBitmap(r.W, r.H, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            var buf = new uint[r.W * r.H]; rtb.CopyPixels(buf, r.W * 4, 0);
            for (int y = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++)
                {
                    uint p = buf[y * r.W + x]; int a = (int)(p >> 24); if (a == 0) continue;
                    s.P[(r.Y + y) * w + r.X + x] = a == 255 ? p : Px.Argb(a, Math.Min(255, (Px.R(p) * 255 + a / 2) / a), Math.Min(255, (Px.G(p) * 255 + a / 2) / a), Math.Min(255, (Px.B(p) * 255 + a / 2) / a));
                }
            return s;
        }
        // a layer name from the words ("Text" when there are none)
        public static string AutoName(string text)
        {
            var line = (text ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
            if (line == null) return "Text";
            return line.Length > 28 ? line.Substring(0, 27).TrimEnd() + "..." : line;
        }
        // a new text layer above the active one (one undo step "Text"); null when there's nothing to write
        public static Layer Add(Document d, TextInfo t)
        {
            if (t == null || string.IsNullOrEmpty(t.Text) || t.Text.Trim().Length == 0) return null;
            var info = t.Copy();
            var l = new Layer(AutoName(info.Text), Render(info, d.W, d.H)) { Text = info };
            d.Structural("Text", () => { d.Layers.Insert(d.Active + 1, l); d.Active = d.Active + 1; });
            return l;
        }
        // new words / settings for a text layer (one undo step); an emptied text layer is deleted. false = nothing changed
        public static bool Edit(Document d, Layer l, TextInfo t, string stepName) { return Edit(d, l, t, stepName, l == null ? null : l.Mask); }
        // v1.7: moved as a whole (still editable), its mask along with it
        public static bool Move(Document d, Layer l, int dx, int dy, string stepName)
        {
            var t = l.Text.Copy(); t.X += dx; t.Y += dy;
            return Edit(d, l, t, stepName, l.Mask == null || (dx == 0 && dy == 0) ? l.Mask : Masks.Shifted(l.Mask, dx, dy));
        }
        static bool Edit(Document d, Layer l, TextInfo t, string stepName, Surface mask)
        {
            if (l == null || l.Text == null || t == null) return false;
            int i = d.Layers.IndexOf(l); if (i < 0) return false;
            if (string.IsNullOrEmpty(t.Text) || t.Text.Trim().Length == 0)
            {
                if (d.Layers.Count <= 1) return false;
                d.Structural("Delete text", () => { d.Layers.RemoveAt(i); d.Active = Math.Min(d.Active, d.Layers.Count - 1); });
                return true;
            }
            if (t.SameAs(l.Text)) return false;
            var info = t.Copy(); var s = Render(info, d.W, d.H);
            // a name that came from the words follows them; one the user typed stays
            var name = l.Name == AutoName(l.Text.Text) ? AutoName(info.Text) : l.Name;
            d.Structural(stepName ?? "Edit text", () => { l.Text = info; l.S = s; l.Name = name; l.Mask = mask; });
            return true;
        }
        // Layers > Convert to pixels
        public static bool ToPixels(Document d, Layer l)
        {
            if (l == null || l.Text == null) return false;
            d.Structural("Text to pixels", () => l.Text = null);
            return true;
        }
        // the topmost visible text layer whose text covers this point (null = none)
        public static Layer HitTest(Document d, Point p)
        {
            for (int i = d.Layers.Count - 1; i >= 0; i--)
            {
                var l = d.Layers[i]; if (l.Text == null || !l.Visible) continue;
                var r = l.Text.Cover(); if (r.Contains(p)) return l;
            }
            return null;
        }

        // ---- .hpaint
        public static Dictionary<string, object> ToJson(TextInfo t)
        {
            return new Dictionary<string, object> { { "text", t.Text ?? "" }, { "font", t.Font ?? "Segoe UI" }, { "size", t.Size }, { "bold", t.Bold }, { "italic", t.Italic },
                { "color", "#" + t.Color.ToString("X8") }, { "align", TextInfo.AlignName(t.Align) }, { "x", t.X }, { "y", t.Y }, { "smooth", t.Antialias } };
        }
        public static TextInfo FromJson(object o)
        {
            var j = o as Dictionary<string, object>; if (j == null) return null;
            var t = new TextInfo();
            t.Text = Str(j, "text") ?? ""; t.Font = Str(j, "font") ?? "Segoe UI";
            t.Size = Math.Max(1, Math.Min(4000, Dbl(j, "size", 36))); t.Bold = Bool(j, "bold", false); t.Italic = Bool(j, "italic", false); t.Antialias = Bool(j, "smooth", true);
            uint c; t.Color = Px.TryHex(Str(j, "color"), out c) ? c : 0xFF000000;
            t.Align = TextInfo.ParseAlign(Str(j, "align"));
            t.X = Dbl(j, "x", 0); t.Y = Dbl(j, "y", 0);
            if (double.IsNaN(t.X) || double.IsInfinity(t.X)) t.X = 0; if (double.IsNaN(t.Y) || double.IsInfinity(t.Y)) t.Y = 0;
            return t;
        }
        static string Str(Dictionary<string, object> j, string k) { object v; return j.TryGetValue(k, out v) ? v as string : null; }
        static bool Bool(Dictionary<string, object> j, string k, bool def) { object v; return j.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
        public static double Dbl(Dictionary<string, object> j, string k, double def)
        {
            object v; if (!j.TryGetValue(k, out v) || v == null) return def;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return def; }
        }
    }
}
