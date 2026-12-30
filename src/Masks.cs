// Hallow Paint 1.7 - layer masks. A mask is a grey picture the size of the layer: white shows the layer there, black hides it, grey is in
// between; the layer's own pixels are never changed. It is kept as a Surface whose pixels are always solid greys (0xFFvvvvvv), so the
// brushes, fills, moves, adjustments and undo work on it as they do on a layer: Document.Target is whichever of the two is being
// painted. Whatever goes into a mask is turned grey here first. Pure code - the tests check the numbers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HallowPaint
{
    public static class Masks
    {
        public const uint Show = 0xFFFFFFFF, Hide = 0xFF000000;
        public static uint Grey(int v) { return 0xFF000000 | (uint)(v * 0x010101); }
        // a colour as mask paint: its brightness, solid; Ink keeps the colour's own opacity (for tools that blend it in)
        public static uint Solid(uint c) { return Grey(Px.Luma(c)); }
        public static uint Ink(uint c) { return Px.WithAlpha(Solid(c), Px.A(c)); }
        public static void ToGrey(uint[] px) { for (int i = 0; i < px.Length; i++) px[i] = Solid(px[i]); }

        // a layer's pixel as the mask lets it through. Fully hidden = really nothing, so a hidden colour never ends up in an exported file.
        public static uint Through(uint c, uint m)
        {
            int k = (int)(m & 255); if (k == 255) return c;
            int a = Px.Div255((int)(c >> 24) * k); return a == 0 ? 0 : ((uint)a << 24) | (c & 0xFFFFFF);
        }
        public static Surface Through(Surface s, Surface mask)
        {
            var o = new Surface(s.W, s.H); int w = s.W;
            Parallel.For(0, s.H, y => { int e = (y + 1) * w; for (int i = y * w; i < e; i++) o.P[i] = Through(s.P[i], mask.P[i]); });
            return o;
        }
        // the layer as it shows, before its opacity and blend mode (the layer's own surface when no mask is at work)
        public static Surface Seen(Layer l) { return l.Masking == null ? l.S : Through(l.S, l.Masking); }

        // one row of the composite for a masked layer (Document.Recompose does the others itself)
        public static void Row(uint[] comp, int start, int end, uint[] p, uint[] m, int op, BlendMode mode, bool first)
        {
            for (int i = start; i < end; i++)
            {
                uint c = Through(p[i], m[i]);
                if (first) { comp[i] = op == 255 ? c : Px.WithAlpha(c, Px.Div255((int)(c >> 24) * op)); continue; }
                if ((c >> 24) != 0) comp[i] = Px.Over(comp[i], c, op, mode);
            }
        }

        // what a mask is like "outside": the shade most of its border has. It fills what a bigger canvas adds and what a move leaves behind.
        public static uint Outside(Surface m)
        {
            long hide = 0, n = 0; Action<int, int> at = (x, y) => { if ((m.P[y * m.W + x] & 255) < 128) hide++; n++; };
            for (int x = 0; x < m.W; x++) { at(x, 0); at(x, m.H - 1); }
            for (int y = 0; y < m.H; y++) { at(0, y); at(m.W - 1, y); }
            return hide * 2 > n ? Hide : Show;
        }
        public static Surface All(int w, int h, uint shade) { var s = new Surface(w, h); s.Fill(shade); return s; }
        public static Surface FromSelection(Selection sel) { var s = new Surface(sel.W, sel.H); for (int i = 0; i < s.P.Length; i++) s.P[i] = Grey(sel.M[i]); return s; }
        // the mask on a canvas of nw x nh with its corner at ox, oy
        public static Surface Place(Surface m, int nw, int nh, int ox, int oy)
        {
            var o = All(nw, nh, Outside(m)); var dst = new PxRect(ox, oy, m.W, m.H).Intersect(o.Bounds);
            for (int y = dst.Y; y < dst.Bottom; y++) Array.Copy(m.P, (y - oy) * m.W + (dst.X - ox), o.P, y * nw + dst.X, dst.W);
            return o;
        }
        public static Surface Shifted(Surface m, int dx, int dy) { return Place(m, m.W, m.H, dx, dy); }

        // ---- the commands (each one undo step). false = nothing to do.
        // showing everything, or only what's selected (the selection is let go, so painting on the mask isn't held inside it)
        public static bool Add(Document d, bool fromSelection)
        {
            d.Settle();
            var l = d.ActiveLayer; if (l.Mask != null || (fromSelection && d.Sel == null)) return false;
            var m = fromSelection ? FromSelection(d.Sel) : All(d.W, d.H, Show);
            d.Structural(fromSelection ? "Add layer mask from the selection" : "Add layer mask", () => { l.Mask = m; l.MaskOff = false; if (fromSelection) d.Sel = null; });
            return true;
        }
        public static bool Delete(Document d)
        {
            d.Settle(); var l = d.ActiveLayer; if (l.Mask == null) return false;
            d.Structural("Delete layer mask", () => { l.Mask = null; l.MaskOff = false; });
            return true;
        }
        // the mask becomes part of the pixels. Not while it's turned off: that would change the look of the picture.
        public static bool Apply(Document d)
        {
            d.Settle(); var l = d.ActiveLayer; if (l.Masking == null) return false;
            var s = Seen(l);
            d.Structural("Apply layer mask", () => { l.S = s; l.Mask = null; l.Text = null; });
            return true;
        }
        public static bool SetOff(Document d, Layer l, bool off)
        {
            if (l.Mask == null || l.MaskOff == off) return false;
            d.Structural(off ? "Turn layer mask off" : "Turn layer mask on", () => l.MaskOff = off);
            return true;
        }
        public static bool Invert(Document d)
        {
            d.Settle(); var m = d.ActiveLayer.Mask; if (m == null) return false;
            var e = new UndoEntry { Name = "Invert layer mask", Patches = { RectPatch.Save(m, m.Bounds) }, Dirty = m.Bounds };
            for (int i = 0; i < m.P.Length; i++) m.P[i] ^= 0xFFFFFF;
            d.History.Push(e); d.Touch(m.Bounds); return true;
        }
        // the History list's name for a step on the mask
        public static string Step(string name, bool onMask) { return onMask ? name + " (mask)" : name; }
    }
}
