// Hallow Paint 1.6 tests: the nine new blend modes (values worked out by hand from the W3C formulas, a double-precision reference,
// see-through layers, .hpaint round trip, unknown and old files), the effects (vignette, noise, outline, drop shadow, auto levels:
// hand-worked pixels, selections, live preview, cancel, one undo step each), the dialogs, and all of it on an 8K picture.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static void New16()
        {
            Directory.CreateDirectory(Path.Combine(Dir, "v16"));
            BlendModes16();
            BlendFiles16();
            Vignette16();
            Noise16();
            Outline16();
            Shadow16();
            AutoLevels16();
            EffectSteps16();
            EffectDialogs16();
            if (!quick) Performance16();
        }
        static string F16(string name) { return Path.Combine(Dir, "v16", name); }
        static uint[] Fx(AdjustKind k, AdjustParams p, Surface s) { return Adjust.Run(k, p, s, s.Bounds, CancellationToken.None); }
        static Surface Dot(int w, int h, int x, int y, uint c) { var s = new Surface(w, h); s[x, y] = c; return s; }

        // ---------------- blend modes
        static void BlendModes16()
        {
            uint cb = Px.Rgb(200, 100, 60), cs = Px.Rgb(100, 150, 250);
            Action<BlendMode, uint, string> eq = (m, want, how) => { var got = Px.Over(cb, cs, 255, m); Ok(got == want, Blend.Title(m).ToLowerInvariant() + ": " + how + " (" + Hex(got) + ")"); };
            eq(BlendMode.Darken, Px.Rgb(100, 100, 60), "the smaller of each channel");
            eq(BlendMode.Lighten, Px.Rgb(200, 150, 250), "the larger of each channel");
            eq(BlendMode.ColorDodge, Px.Rgb(255, 243, 255), "backdrop / (1 - source): 100 x 255 / 105 = 243, the others full");
            eq(BlendMode.ColorBurn, Px.Rgb(115, 0, 56), "1 - (1 - backdrop) / source: 255 - 55 x 255 / 100 = 115, 0, 255 - 195 x 255 / 250 = 56");
            eq(BlendMode.Difference, Px.Rgb(100, 50, 190), "the difference of each channel");
            eq(BlendMode.Hue, Px.Rgb(83, 129, 223), "the source's hue, the backdrop's saturation 140 and luminosity 125.6");
            eq(BlendMode.Saturation, Px.Rgb(205, 98, 55), "the source's saturation 150, the backdrop's hue and luminosity");
            eq(BlendMode.Color, Px.Rgb(80, 130, 230), "the source's hue and saturation at luminosity 125.6 (- 20.4 each)");
            eq(BlendMode.Luminosity, Px.Rgb(220, 120, 80), "the backdrop's colour at the source's luminosity 146 (+ 20.4 each)");
            Ok(Px.Over(Px.Rgb(200, 200, 200), Px.Rgb(0, 0, 255), 255, BlendMode.Color) == Px.Rgb(193, 193, 255), "colour: a value past 255 is pulled back without changing the luminosity (ClipColor)");
            // the edges of the formulas
            Func<BlendMode, int, int, int> ch = Px.BlendChannel;
            Ok(ch(BlendMode.ColorDodge, 0, 255) == 0 && ch(BlendMode.ColorDodge, 1, 255) == 255 && ch(BlendMode.ColorDodge, 90, 0) == 90, "dodge: black stays black even under white, black on top changes nothing");
            Ok(ch(BlendMode.ColorBurn, 255, 0) == 255 && ch(BlendMode.ColorBurn, 254, 0) == 0 && ch(BlendMode.ColorBurn, 90, 255) == 90, "burn: white stays white even under black, white on top changes nothing");
            Ok(Px.Over(Px.Rgb(90, 90, 90), cs, 255, BlendMode.Hue) == Px.Rgb(90, 90, 90) && Px.Over(Px.Rgb(90, 90, 90), cs, 255, BlendMode.Saturation) == Px.Rgb(90, 90, 90), "hue and saturation leave a grey backdrop grey");
            // see-through on both sides: 128 over 128 (worked out by hand from Cs' = (1 - ab) Cs + ab B and the usual compositing)
            uint hb = Px.WithAlpha(cb, 128), hs = Px.WithAlpha(cs, 128);
            Ok(Px.Over(hb, hs, 255, BlendMode.Difference) == Px.Argb(192, 133, 100, 167), "difference, half over half: C0 85 64 A7 (" + Hex(Px.Over(hb, hs, 255, BlendMode.Difference)) + ")");
            Ok(Px.Over(hb, hs, 255, BlendMode.Luminosity) == Px.Argb(192, 173, 123, 130), "luminosity, half over half: C0 AD 7B 82 (" + Hex(Px.Over(hb, hs, 255, BlendMode.Luminosity)) + ")");
            bool clear = true; foreach (BlendMode m in Enum.GetValues(typeof(BlendMode))) clear &= Px.Over(0, hs, 255, m) == hs && Px.Over(hb, 0x00FFFFFF, 255, m) == hb && Px.Over(hb, cs, 0, m) == hb;
            Ok(clear, "every mode: over nothing the layer is itself, and a see-through or 0% layer changes nothing");
            // whole layers through the composite, merge down and flatten
            var d = Document.New(300, 200, cb); Adjust.AddLayer(d); d.ActiveLayer.S.Fill(cs); d.ActiveLayer.Mode = BlendMode.Luminosity; d.RecomposeAll();
            Ok(d.Comp.All(c => c == Px.Rgb(220, 120, 80)), "a luminosity layer in a picture"); Adjust.MergeDown(d);
            Ok(d.Layers.Count == 1 && P(d, 299, 199) == Px.Rgb(220, 120, 80), "merge down keeps what it looked like");
        }
        static void BlendFiles16()
        {
            var modes = (BlendMode[])Enum.GetValues(typeof(BlendMode));
            Ok(modes.Length == 13 && Blend.Titles.Length == 13 && Blend.Titles.Distinct().Count() == 13 && modes.All(m => Layer.ParseMode(Layer.ModeName(m)) == m), "13 modes, each with its own name that reads back");
            Ok(Layer.ModeName(BlendMode.ColorDodge) == "color-dodge" && Layer.ModeName(BlendMode.ColorBurn) == "color-burn" && Layer.ModeName(BlendMode.Color) == "color", "files hold the W3C names");
            var d = Document.New(20, 10, 0xFF336699);
            foreach (var m in modes) { Adjust.AddLayer(d); d.ActiveLayer.S.Fill(Px.Argb(200, 20 * (int)m, 130, 250 - 15 * (int)m)); d.ActiveLayer.Mode = m; d.ActiveLayer.Opacity = 180; }
            d.RecomposeAll(); var hp = F16("modes.hpaint"); ImageIO.Save(d, hp, 90); var r = ImageIO.Open(hp);
            Ok(r.Layers.Skip(1).Select(l => l.Mode).SequenceEqual(modes) && r.Comp.SequenceEqual(d.Comp), ".hpaint round trip: every mode, and the picture looks the same");
            Ok(Hpaint.Version == 1, "the file version stays 1, so 1.0 to 1.5 still open these files");
            // a file from 1.0 (only the four old modes) and one with a mode from the future
            Func<string, Document> load = blends =>
            {
                var bs = blends.Split(','); var path = F16("made.hpaint"); byte[] png; { var tmp = F16("one.png"); ImageIO.Save(Document.New(4, 4, 0xFF808080), tmp, 90); png = File.ReadAllBytes(tmp); }
                using (var fs = File.Create(path)) using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
                {
                    for (int i = 0; i < bs.Length; i++) using (var e = z.CreateEntry("layers/" + i + ".png").Open()) e.Write(png, 0, png.Length);
                    using (var w = new StreamWriter(z.CreateEntry("hpaint.json").Open()))
                        w.Write("{\"format\":\"hpaint\",\"version\":1,\"app\":\"Hallow Paint 1.0\",\"width\":4,\"height\":4,\"active\":0,\"layers\":[" + string.Join(",", bs.Select((b, i) => "{\"name\":\"L" + i + "\",\"file\":\"layers/" + i + ".png\",\"opacity\":255,\"blend\":" + b + ",\"visible\":true}")) + "]}");
                }
                return Hpaint.Load(path);
            };
            var old = load("\"normal\",\"multiply\",\"screen\",\"overlay\"");
            Ok(old.Layers.Select(l => l.Mode).SequenceEqual(new[] { BlendMode.Normal, BlendMode.Multiply, BlendMode.Screen, BlendMode.Overlay }), "a 1.0 file loads with its modes unchanged");
            uint g = 0xFF808080, x = Px.Over(Px.Over(Px.Over(g, g, 255, BlendMode.Multiply), g, 255, BlendMode.Screen), g, 255, BlendMode.Overlay);
            Ok(old.Comp.All(c => c == x), "and looks the same");
            var odd = load("\"normal\",\"soft-light-2030\",null,7");
            Ok(odd.Layers.Count == 4 && odd.Layers.All(l => l.Mode == BlendMode.Normal), "a mode this version doesn't know, none, or a number: the layer opens as normal");
        }

        // ---------------- vignette
        static void Vignette16()
        {
            var s = new Surface(4, 4); s.Fill(Px.Argb(200, 200, 200, 200));
            var o = Fx(AdjustKind.Vignette, new AdjustParams { Strength = 100, Size = 0, Softness = 100 }, s);
            var want = new[] { 31, 82, 82, 31, 82, 169, 169, 82, 82, 169, 169, 82, 31, 82, 82, 31 };
            Ok(o.Select(Px.R).SequenceEqual(want) && o.All(c => Px.A(c) == 200 && Px.G(c) == Px.R(c)), "vignette 4 x 4 by hand: corners 31, edges 82, middle 169; alpha kept (" + string.Join(" ", o.Take(8).Select(Px.R)) + ")");
            o = Fx(AdjustKind.Vignette, new AdjustParams { Strength = 50, Size = 60, Softness = 0 }, s);
            Ok(o[0] == Px.Argb(200, 100, 100, 100) && o[1] == s.P[1] && o[5] == s.P[5], "a hard edge at 60%: only the corners go, to half");
            Ok(Fx(AdjustKind.Vignette, new AdjustParams { Strength = 0 }, s).SequenceEqual(s.P) && Fx(AdjustKind.Vignette, new AdjustParams { Size = 100 }, s).SequenceEqual(s.P), "darkness 0 or an all-clear middle changes nothing");
            var d = White(12, 12); d.Sel = Selection.Rect(12, 12, new PxRect(4, 4, 4, 4)); Adjust.Apply(d, AdjustKind.Vignette, new AdjustParams { Strength = 100, Size = 0 });
            Ok(P(d, 3, 3) == 0xFFFFFFFF && P(d, 4, 4) == P(d, 7, 7) && Px.R(P(d, 4, 4)) == 40 && Px.R(P(d, 5, 5)) == 215, "inside a selection it fits the selection's box (corner 255 x 0.156 = 40, middle 215)");
        }

        // ---------------- noise
        static void Noise16()
        {
            Ok(Effects.Hash(1, 0, 0) == 0xE220A8397B1DCDAFUL && Effects.Hash(7, 3, 2) == 0x85488AFA3B18E024UL, "the noise source is SplitMix64 (its published first value)");
            var s = new Surface(4, 3); s.Fill(Px.Rgb(100, 100, 100)); var p = new AdjustParams { Amount = 20, Seed = 1 };
            var o = Fx(AdjustKind.Noise, p, s);
            Ok(o[0] == Px.Rgb(115, 99, 108) && o[1] == Px.Rgb(93, 102, 84) && o[4] == Px.Rgb(75, 107, 92), "noise 20% (up to 25), seed 1: the first pixels are exactly as worked out outside the app");
            p.Seed = 7; Ok(Fx(AdjustKind.Noise, p, s)[2 * 4 + 3] == Px.Rgb(119, 86, 102), "seed 7, pixel 3, 2");
            p.Mono = true; p.Seed = 1; Ok(Fx(AdjustKind.Noise, p, s)[0] == Px.Rgb(115, 115, 115), "grey grain: one amount for all three channels");
            var big = new Surface(300, 200); big.Fill(Px.Argb(77, 128, 128, 128)); p = new AdjustParams { Amount = 100, Seed = 5 };
            var a = Fx(AdjustKind.Noise, p, big); var b = Fx(AdjustKind.Noise, p, big); p.Seed = 6; var c = Fx(AdjustKind.Noise, p, big); p.Seed = 5;
            Ok(a.SequenceEqual(b) && !a.SequenceEqual(c), "the same seed repeats, another seed differs");
            Ok(a.All(x => Px.A(x) == 77) && a.Min(x => Px.R(x)) == 1 && a.Max(x => Px.R(x)) == 255 && Math.Abs(a.Average(x => Px.G(x)) - 128) < 1.5, "100%: an even spread over 1..255 around 128, alpha kept");
            var part = Adjust.Run(AdjustKind.Noise, p, big, new PxRect(50, 40, 30, 20), CancellationToken.None);
            Ok(part.SequenceEqual(new Surface(300, 200, a).CopyRect(new PxRect(50, 40, 30, 20))), "a selection gets the same grain the whole picture would");
            Ok(Fx(AdjustKind.Noise, new AdjustParams { Amount = 0 }, big).SequenceEqual(big.P) && Fx(AdjustKind.Noise, p, Dot(2, 1, 0, 0, 0x00123456))[0] == 0x00123456, "0% and see-through pixels: unchanged");
        }

        // ---------------- outline
        static void Outline16()
        {
            uint red = 0xFFFF0000, black = 0xFF000000; var p = new AdjustParams { Width = 1, Color = black };
            var o = new Surface(5, 5, Fx(AdjustKind.Outline, p, Dot(5, 5, 2, 2, red)));
            Ok(o[2, 2] == red && o[1, 2] == black && o[2, 1] == black && o[3, 2] == black && o[2, 3] == black && o[1, 1] == 0x95000000 && o[3, 3] == 0x95000000 && Px.A(o[0, 2]) == 0 && Px.A(o[0, 0]) == 0,
                "outline 1 px round one dot: the sides full, the corners 2 - sqrt 2 = 149 / 255, nothing further out (" + Hex(o[1, 1]) + ")");
            var sq = new Surface(40, 40); for (int y = 15; y < 25; y++) for (int x = 15; x < 25; x++) sq[x, y] = red;
            p = new AdjustParams { Width = 4, Color = 0xFF00FF00, Opacity = 50 }; o = new Surface(40, 40, Fx(AdjustKind.Outline, p, sq));
            Ok(Enumerable.Range(11, 4).All(x => o[x, 20] == 0x8000FF00) && Px.A(o[10, 20]) == 0 && o[15, 15] == red && Px.A(o[11, 11]) == 0, "4 px at 50%: exactly 4 px of 128 / 255, round corners, the shape untouched");
            // soft edges and see-through shapes
            var soft = Dot(6, 3, 2, 1, red); soft[3, 1] = 0x64FF0000; o = new Surface(6, 3, Fx(AdjustKind.Outline, new AdjustParams { Width = 1, Color = black }, soft));
            Ok(o[3, 1] == Px.Rgb(100, 0, 0), "a soft edge pixel (100 / 255) is filled up by the line: 100, 0, 0, solid - no gap (" + Hex(o[3, 1]) + ")");
            o = new Surface(5, 5, Fx(AdjustKind.Outline, new AdjustParams { Width = 1, Color = black }, Dot(5, 5, 2, 2, 0x64FF0000)));
            Ok(o[2, 2] == 0x64FF0000 && o[1, 2] == black, "a faint shape gets a full line, which doesn't show through the shape");
            var full = White(20, 20).ActiveLayer.S; Ok(Fx(AdjustKind.Outline, p, full).SequenceEqual(full.P) && Fx(AdjustKind.Outline, p, new Surface(20, 20)).All(c => c == 0), "a full layer and an empty one: unchanged");
            var part = Adjust.Run(AdjustKind.Outline, p, sq, new PxRect(8, 18, 6, 5), CancellationToken.None);
            Ok(part.SequenceEqual(new Surface(40, 40, Fx(AdjustKind.Outline, p, sq)).CopyRect(new PxRect(8, 18, 6, 5))), "part of the picture gets the same line (the shape is outside that part)");
        }

        // ---------------- drop shadow
        static void Shadow16()
        {
            uint red = 0xFFFF0000; var p = new AdjustParams { Dx = 1, Dy = 2, Radius = 0, Opacity = 50 };
            var o = new Surface(7, 7, Fx(AdjustKind.DropShadow, p, Dot(7, 7, 2, 2, red)));
            Ok(o[2, 2] == red && o[3, 4] == 0x80000000 && o.P.Count(c => Px.A(c) != 0) == 2, "a hard shadow: the dot again, 1 right and 2 down, black at 128 / 255");
            var bl = new Surface(24, 13, Fx(AdjustKind.DropShadow, new AdjustParams { Dx = 10, Dy = 0, Radius = 2, Color = 0xFF0000FF }, Dot(24, 13, 5, 6, red)));
            Ok(bl[15, 6] == 0x290000FF && bl[14, 6] == 0x190000FF && bl[15, 7] == 0x190000FF && bl[16, 5] == 0x0F0000FF && Px.A(bl[19, 6]) == 0 && bl[5, 6] == red, "blurred (sigma 1): 255 x 0.39905 squared = 41, beside it 25, diagonal 15, nothing past 3 px (" + Hex(bl[15, 6]) + " " + Hex(bl[14, 6]) + " " + Hex(bl[16, 5]) + ")");
            // under a see-through pixel: ordinary compositing
            var two = Dot(4, 1, 0, 0, red); two[1, 0] = 0x80FF0000; o = new Surface(4, 1, Fx(AdjustKind.DropShadow, new AdjustParams { Dx = 1, Dy = 0, Radius = 0 }, two));
            Ok(o[1, 0] == Px.Rgb(128, 0, 0) && o[2, 0] == 0x80000000, "a shadow shows through a half see-through pixel: 128, 0, 0");
            o = new Surface(7, 7, Fx(AdjustKind.DropShadow, new AdjustParams { Dx = -3, Dy = -3, Radius = 0 }, Dot(7, 7, 2, 2, red))); Ok(o.P.Count(c => c != 0) == 1, "a shadow that lands off the picture is just cut off");
            var hid = new Surface(6, 6); hid.Fill(0x00FFFFFF); hid[1, 1] = red; o = new Surface(6, 6, Fx(AdjustKind.DropShadow, p, hid)); Ok(o[0, 0] == 0x00FFFFFF && o[2, 3] == 0x80000000, "pixels without shadow aren't touched at all");
            // a part of the picture = the same part of the whole
            var rnd = new Random(3); var s = new Surface(90, 70); for (int i = 0; i < s.P.Length; i++) if (rnd.Next(4) == 0) s.P[i] = (uint)rnd.Next() | 0x40000000u;
            var q = new AdjustParams { Dx = -7, Dy = 11, Radius = 9, Opacity = 80 }; var r = new PxRect(20, 15, 33, 28);
            Ok(Adjust.Run(AdjustKind.DropShadow, q, s, r, CancellationToken.None).SequenceEqual(new Surface(90, 70, Fx(AdjustKind.DropShadow, q, s)).CopyRect(r)), "part of the picture gets the same shadow");
        }

        // ---------------- auto levels
        static void AutoLevels16()
        {
            var s = new Surface(4, 1, new uint[] { Px.Rgb(50, 50, 50), Px.Rgb(100, 100, 100), Px.Argb(90, 200, 200, 200), 0x00FFFFFF });
            var d = Document.FromSurface(s.Clone(), "x"); d.History.Clear();
            var e = Effects.AutoLevels(d);
            Ok(e != null && P(d, 0, 0) == Px.Rgb(0, 0, 0) && P(d, 1, 0) == Px.Rgb(85, 85, 85) && P(d, 2, 0) == Px.Argb(90, 255, 255, 255), "auto levels: 50..200 becomes 0..255, 100 lands on 85; see-through pixels don't count");
            Ok(d.History.UndoCount == 1 && d.History.UndoName == "Auto levels", "one undo step"); d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(s), "undone exactly");
            var c = new Surface(2, 1, new uint[] { Px.Rgb(40, 90, 100), Px.Rgb(60, 140, 100) }); var a = Effects.AutoRange(c, c.Bounds, null); Ok(a[0] == 40 && a[1] == 140, "the three channels are measured together (40..140), so the colour balance stays");
            // the odd stray pixel doesn't hold it back: 0.1% at each end
            var g = new Surface(1000, 1); g.Fill(Px.Rgb(120, 120, 120)); for (int i = 0; i < 400; i++) g.P[i] = Px.Rgb(80, 80, 80); g.P[999] = 0xFFFFFFFF; g.P[998] = 0xFF000000;
            a = Effects.AutoRange(g, g.Bounds, null); Ok(a[0] == 80 && a[1] == 120, "1 stray pixel in 1000 is left out"); g.P[997] = 0xFF000000; a = Effects.AutoRange(g, g.Bounds, null); Ok(a[0] == 0 && a[1] == 120, "2 in 1000 count");
            var sel = Selection.Rect(4, 1, new PxRect(0, 0, 2, 1)); a = Effects.AutoRange(s, sel.Bounds, sel); Ok(a[0] == 50 && a[1] == 100, "only the selection is measured");
            var flat = White(5, 5); Ok(Effects.AutoLevels(flat) == null && flat.History.UndoCount == 0 && Effects.AutoRange(new Surface(3, 3), new PxRect(0, 0, 3, 3), null) == null, "one flat colour or an empty layer: nothing happens, no step");
        }

        // ---------------- all of them: selection, preview, cancel, one step
        static void EffectSteps16()
        {
            foreach (var k in new[] { AdjustKind.Vignette, AdjustKind.Noise, AdjustKind.Outline, AdjustKind.DropShadow })
            {
                var name = Adjust.Title(k).ToLowerInvariant(); var p = new AdjustParams { Radius = 3, Dx = 4, Dy = 3, Amount = 60 };
                var d = White(60, 40); Adjust.AddLayer(d); for (int y = 10; y < 30; y++) for (int x = 15; x < 45; x++) d.ActiveLayer.S[x, y] = Px.Rgb(200, 90, 40); d.RecomposeAll(); d.History.Clear();
                var before = d.ActiveLayer.S.Clone(); var whole = Fx(k, p, before);
                // a soft selection: out = nothing, in = all, partly = part
                var sel = Selection.Rect(60, 40, new PxRect(30, 5, 28, 30)); for (int y = 5; y < 35; y++) sel.M[y * 60 + 30] = 100; sel.IsRect = false; d.Sel = sel;
                var part = Adjust.Run(k, p, before, sel.Bounds, CancellationToken.None);
                var pv = new AdjustPreview(d, k) { Synchronous = true }; pv.Update(new AdjustParams { Radius = 9, Dx = -5, Amount = 20, Width = 2, Strength = 90 }); pv.Update(p);
                bool ok = true, changed = false;
                for (int y = 0; y < 40; y++) for (int x = 0; x < 60; x++)
                    {
                        int m = sel.M[y * 60 + x]; uint was = before[x, y], now = d.ActiveLayer.S[x, y]; uint full = m == 0 ? was : part[(y - 5) * 28 + x - 30];
                        ok &= now == (m == 0 ? was : m == 255 ? full : Px.Lerp(was, full, m)); changed |= now != was;
                    }
                Ok(ok && changed, name + ": the live preview shows it inside the selection only, soft edges get part of it");
                pv.Cancel(); Ok(d.ActiveLayer.S.SameAs(before) && d.History.UndoCount == 0, name + ": cancel puts every pixel back");
                pv = new AdjustPreview(d, k) { Synchronous = true }; pv.Update(p); var seen = d.ActiveLayer.S.Clone(); pv.Commit(p);
                Ok(d.ActiveLayer.S.SameAs(seen) && d.History.UndoCount == 1 && d.History.UndoName == Adjust.Title(k), name + ": OK keeps what the preview showed, as one step");
                d.History.Undo(); bool back = d.ActiveLayer.S.SameAs(before); d.History.Redo(); Ok(back && d.ActiveLayer.S.SameAs(seen), name + ": undo and redo are exact");
                d.Sel = null; d.History.Undo(); Adjust.Apply(d, k, p); Ok(d.ActiveLayer.S.P.SequenceEqual(whole), name + ": with nothing selected, the whole layer");
                var stop = new CancellationTokenSource(); stop.Cancel(); Ok(Adjust.Run(k, p, before, before.Bounds, stop.Token) == null, name + ": a cancelled preview stops");
            }
            // values no slider gives don't break anything
            var s = Dot(9, 9, 4, 4, 0xFFFF0000); var wild = new AdjustParams { Width = -5, Radius = -1, Dx = 100000, Dy = -100000, Opacity = 900, Strength = -50, Size = 400, Softness = -9, Amount = -10, Seed = -3 };
            Ok(new[] { AdjustKind.Vignette, AdjustKind.Noise, AdjustKind.Outline, AdjustKind.DropShadow }.All(k => Fx(k, wild, s).SequenceEqual(s.P)), "out-of-range values are held to the range (here: no change)");
            // on a text layer: turned into pixels first, both steps undo
            var t = White(120, 60); var tl = TextLayers.Add(t, Words("Hi", 20, 10)); int n = t.History.UndoCount;
            Adjust.Apply(t, AdjustKind.DropShadow, new AdjustParams()); bool px = t.Layers[1].Text == null && t.History.UndoCount == n + 2; t.History.Undo(); t.History.Undo();
            Ok(px && t.Layers[1].Text != null, "a shadow on a text layer makes it pixels first; undo brings the text back");
        }

        static void EffectDialogs16()
        {
            var c = new Controller(true); var d = White(80, 60); Adjust.AddLayer(d); for (int y = 6; y < 54; y++) for (int x = 6; x < 74; x++) d.ActiveLayer.S[x, y] = Px.Rgb(120, 90, 60); d.RecomposeAll(); d.History.Clear();
            var w = new MainWindow(c, d); w.T.Primary = 0x8000FF00; var before = d.ActiveLayer.S.Clone();
            Action<Button> click = b => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var names = w.Menu("Adjustments").Items.OfType<MenuItem>().Count(); Ok(names == 13, "the Adjustments menu has the 8 adjustments, auto levels and the 4 effects (" + names + ")");
            foreach (var k in new[] { AdjustKind.Vignette, AdjustKind.Noise, AdjustKind.Outline, AdjustKind.DropShadow })
            {
                var dlg = new AdjustDialog(w, k); WaitFor(() => dlg.Preview.Runs > 0, 3000);
                Ok(dlg.Preview.Runs == 1 && !d.ActiveLayer.S.SameAs(before), Adjust.Title(k) + " window: shows its starting effect right away");
                if (k == AdjustKind.Outline) Ok(dlg.P.Color == 0xFF00FF00 && d.ActiveLayer.S[4, 30] == 0xFF00FF00, "outline starts in the primary colour, solid");
                click(dlg.OkButton); Ok(d.History.UndoCount == 1 && d.History.UndoName == Adjust.Title(k), Adjust.Title(k) + " window: OK is one step"); d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), Adjust.Title(k) + " window: undone exactly");
            }
            var lv = new AdjustDialog(w, AdjustKind.Levels); click(lv.AutoButton); Ok(lv.P.InBlack == 60 && lv.P.InWhite == 120, "Levels > Auto sets the sliders to the range in use (60, 120)"); lv.Preview.Update(lv.P); var shown = d.ActiveLayer.S.Clone(); lv.Preview.Cancel();
            w.AutoLevels(); Ok(d.ActiveLayer.S.SameAs(shown) && d.History.UndoName == "Auto levels", "and gives the same picture as Adjustments > Auto levels"); d.History.Undo();
            var ld = new LayerDialog(w, d.Layers[1]); d.Layers[1].Mode = BlendMode.Luminosity; ld = new LayerDialog(w, d.Layers[1]); click(ld.OkButton); Ok(ld.Result.Mode == BlendMode.Luminosity, "layer properties keeps a new blend mode");
        }

        // ---------------- 8K (the same picture as the main 8K section, with a layer of shapes on top)
        static void Performance16()
        {
            const int W = 7680, H = 4320; var sw = new Stopwatch();
            var bg = new Surface(W, H); System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) bg.P[y * W + x] = Px.Rgb(x * 255 / W, y * 255 / H, 128); });
            var d = Document.FromSurface(bg, "Background"); Adjust.AddLayer(d); var top = d.ActiveLayer; System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) top.S.P[y * W + x] = Px.Argb(180, y & 255, x & 255, 90); });
            var line = new List<string>(); double worst = 0;
            foreach (BlendMode m in Enum.GetValues(typeof(BlendMode)))
            {
                top.Mode = m; var t = new List<double>(); for (int i = 0; i < 3; i++) { sw.Restart(); d.RecomposeAll(); t.Add(sw.Elapsed.TotalMilliseconds); }
                line.Add(Blend.Title(m).ToLowerInvariant() + " " + Median(t).ToString("0")); worst = Math.Max(worst, Median(t));
            }
            report.Add("v1.6 8K, full composite with a see-through layer over all 33 MP, ms: " + string.Join(", ", line));
            Ok(worst < 1000, "8K: the slowest blend mode redraws the whole picture in " + Ms(worst));
            // a brush dab on a luminosity layer: only its rectangle is blended again
            top.Mode = BlendMode.Luminosity; var dab = new List<double>(); for (int i = 0; i < 50; i++) { sw.Restart(); d.Touch(new PxRect(1000 + i * 9, 2000, 300, 300)); dab.Add(sw.Elapsed.TotalMilliseconds); }
            Ok(P95(dab) < 33, "8K: a 300 px brush move on a luminosity layer blends in " + Ms(Median(dab)) + " / p95 " + Ms(P95(dab)));
            // effects: shapes over the whole picture, so outline and shadow have the most to do
            top.Mode = BlendMode.Normal; System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) top.S.P[y * W + x] = ((x / 160 + y / 160) & 1) == 0 ? Px.Rgb(200, 90, 40) : 0; });
            var fx = new List<string>(); double slow = 0;
            Action<string, AdjustKind, AdjustParams> run = (name, k, p) => { sw.Restart(); var o = Fx(k, p, top.S); double ms = sw.Elapsed.TotalMilliseconds; fx.Add(name + " " + ms.ToString("0")); slow = Math.Max(slow, o == null ? 1e9 : ms); };
            run("vignette", AdjustKind.Vignette, new AdjustParams()); run("noise", AdjustKind.Noise, new AdjustParams { Amount = 15 }); run("outline 4 px", AdjustKind.Outline, new AdjustParams()); run("outline 100 px", AdjustKind.Outline, new AdjustParams { Width = 100 });
            run("drop shadow blur 10", AdjustKind.DropShadow, new AdjustParams { Radius = 10 }); run("drop shadow blur 100", AdjustKind.DropShadow, new AdjustParams { Radius = 100 }); run("(Gaussian blur r8 for comparison)", AdjustKind.GaussianBlur, new AdjustParams { Radius = 8 });
            sw.Restart(); Effects.AutoRange(top.S, d.Bounds, null); fx.Add("auto levels measuring " + sw.Elapsed.TotalMilliseconds.ToString("0"));
            report.Add("v1.6 8K effects, one preview, ms: " + string.Join(", ", fx));
            Ok(slow < 5000, "8K: every effect finishes (slowest " + Ms(slow) + ")");
        }
    }
}
