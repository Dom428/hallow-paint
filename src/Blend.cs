// Hallow Paint 1.6 - the blend modes that work on a whole colour (hue, saturation, colour, luminosity), and every mode's names. The
// formulas are the W3C "Compositing and Blending" ones (Lum, ClipColor, SetLum, Sat, SetSat). The modes that work channel by channel
// are in Px.BlendChannel; Px.Over puts either kind together with the alphas. Pure code - the tests check the numbers.
using System;

namespace HallowPaint
{
    public static class Blend
    {
        // in the order of the enum (the blend lists use the index)
        public static readonly string[] Titles = { "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "Colour dodge", "Colour burn", "Difference", "Hue", "Saturation", "Colour", "Luminosity" };
        // the W3C names - these are what an .hpaint file holds
        static readonly string[] Names = { "normal", "multiply", "screen", "overlay", "darken", "lighten", "color-dodge", "color-burn", "difference", "hue", "saturation", "color", "luminosity" };
        public static string Title(BlendMode m) { return Titles[(int)m]; }
        public static string Name(BlendMode m) { return Names[(int)m]; }
        // a name this version doesn't know (or none) is normal: the picture opens, that layer just isn't blended
        public static BlendMode Parse(string s) { int i = Array.IndexOf(Names, (s ?? "").Trim().ToLowerInvariant()); return i < 0 ? BlendMode.Normal : (BlendMode)i; }

        public static bool WholeColor(BlendMode m) { return m >= BlendMode.Hue; }
        static double Lum(double r, double g, double b) { return 0.3 * r + 0.59 * g + 0.11 * b; }

        // B(backdrop, source) as 0xRRGGBB; the alphas of both are ignored
        public static uint Color(BlendMode m, uint cb, uint cs)
        {
            double br = (cb >> 16) & 255, bg = (cb >> 8) & 255, bb = cb & 255, sr = (cs >> 16) & 255, sg = (cs >> 8) & 255, sb = cs & 255;
            double r, g, b, lum;
            switch (m)
            {
                case BlendMode.Hue: r = sr; g = sg; b = sb; SetSat(ref r, ref g, ref b, Sat(br, bg, bb)); lum = Lum(br, bg, bb); break;
                case BlendMode.Saturation: r = br; g = bg; b = bb; SetSat(ref r, ref g, ref b, Sat(sr, sg, sb)); lum = Lum(br, bg, bb); break;
                case BlendMode.Color: r = sr; g = sg; b = sb; lum = Lum(br, bg, bb); break;
                case BlendMode.Luminosity: r = br; g = bg; b = bb; lum = Lum(sr, sg, sb); break;
                default: return cs & 0xFFFFFF;
            }
            // SetLum + ClipColor
            double d = lum - Lum(r, g, b); r += d; g += d; b += d;
            double n = Math.Min(r, Math.Min(g, b)), x = Math.Max(r, Math.Max(g, b));
            if (n < 0) { double k = lum / (lum - n); r = lum + (r - lum) * k; g = lum + (g - lum) * k; b = lum + (b - lum) * k; }
            if (x > 255) { double k = (255 - lum) / (x - lum); r = lum + (r - lum) * k; g = lum + (g - lum) * k; b = lum + (b - lum) * k; }
            return (uint)((To8(r) << 16) | (To8(g) << 8) | To8(b));
        }
        static int To8(double v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5); }
        static double Sat(double r, double g, double b) { return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)); }
        static void SetSat(ref double r, ref double g, ref double b, double s)
        {
            double n = Math.Min(r, Math.Min(g, b)), x = Math.Max(r, Math.Max(g, b));
            if (x <= n) { r = g = b = 0; return; }
            double k = s / (x - n); r = (r - n) * k; g = (g - n) * k; b = (b - n) * k;
        }
    }
}
