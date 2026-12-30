// Hallow Paint tests. Strict rules: every file read or written lives in a generated temp folder (%TEMP%\HallowPaintTest<pid>);
// HALLOW_PAINT_TESTDIR = that folder, so the app refuses paths outside it. The clipboard is a FAKE one (the user's clipboard is never
// read or written), no window is shown, the registry is never written, nothing is downloaded, and the family pipe has a test-only
// name. The test folder is removed file by file at the end (never a recursive delete).
//   tests\PaintTests.exe [--quick]     (--quick: skips the 8K performance section)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;
        static readonly List<string> report = new List<string>();
        static bool quick;
        static FakeClip clip;

        [STAThread]
        public static int Main(string[] args)
        {
            quick = args.Contains("--quick");
            Dir = Path.Combine(Path.GetTempPath(), "HallowPaintTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_PAINT_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            clip = new FakeClip(); Clip.Current = clip;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            try
            {
                Safety();
                BlendMath();
                Compositing();
                PencilTool();
                BrushTool();
                EraserTool();
                FillTool();
                VectorTools();
                TextTool();
                Selections();
                MagicWand();
                MoveSelection();
                CropAndPicker();
                CloneBlurPixelate();
                UndoRedo();
                LayersAndStructure();
                Adjustments();
                Resizing();
                Files();
                ClipboardFake();
                UiSmoke();
                ToolsThroughCanvas();
                if (!quick) Performance8K();
                PipeAndStatus();
                CrashAndManifest();
                New12();
                New14();
                New15();
                New16();
                New17(); New18();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            foreach (var r in report) Console.WriteLine(r);
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.3.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        // ---------------- helpers
        static void DoEvents() { var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); }
        static bool WaitFor(Func<bool> cond, int ms) { var sw = Stopwatch.StartNew(); while (!cond()) { if (sw.ElapsedMilliseconds > ms) return false; DoEvents(); Thread.Sleep(1); } return true; }
        static Document White(int w, int h) { return Document.New(w, h, 0xFFFFFFFF); }
        static uint P(Document d, int x, int y) { return d.ActiveLayer.S.P[y * d.W + x]; }
        static string Hex(uint c) { return c.ToString("X8"); }
        static double Median(List<double> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[s.Count / 2]; }
        static double P95(List<double> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)]; }
        static string Ms(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture) + " ms"; }
        static int Count(Document d, Func<uint, bool> f) { return d.ActiveLayer.S.P.Count(f); }
        static double Psnr(Surface a, Surface b)
        {
            double se = 0; long n = 0;
            for (int i = 0; i < a.P.Length; i++) { uint x = a.P[i], y = b.P[i]; foreach (int sh in new[] { 0, 8, 16 }) { double d = (int)((x >> sh) & 255) - (int)((y >> sh) & 255); se += d * d; n++; } }
            double mse = se / n; return mse <= 1e-9 ? 99 : 10 * Math.Log10(255.0 * 255.0 / mse);
        }
        static Surface Gen(int w, int h, Func<double, double, double> f)
        {
            var s = new Surface(w, h);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int v = (int)Math.Round(Math.Max(0, Math.Min(255, f(x + 0.5, y + 0.5)))); s.P[y * w + x] = Px.Rgb(v, v, v); }
            return s;
        }

        // ---------------- safety
        static void Safety()
        {
            Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)");
            Ok(Clip.Current is FakeClip, "the clipboard is a fake one");
            bool refused = false; try { ImageIO.Guard(Path.Combine(Path.GetTempPath(), "outside.png")); } catch (UnauthorizedAccessException) { refused = true; }
            Ok(refused, "file paths outside the test folder are refused");
            refused = false; try { ImageIO.Save(White(4, 4), @"C:\Windows\Temp\hallow-paint-should-not-exist.png", 90); } catch (UnauthorizedAccessException) { refused = true; }
            Ok(refused && !File.Exists(@"C:\Windows\Temp\hallow-paint-should-not-exist.png"), "saving outside the test folder is refused (nothing written)");
            Ok(Family.PipeName("Paint").Contains(".test"), "the family pipe has a test-only name");
            Ok(Accent.FilePath.StartsWith(Dir), "theme.json is read from the test folder");
        }

        // ---------------- blend math (exact, and against a double-precision reference)
        static double RefBlend(BlendMode m, double cb, double cs)
        {
            switch (m)
            {
                case BlendMode.Multiply: return cb * cs;
                case BlendMode.Screen: return cb + cs - cb * cs;
                case BlendMode.Overlay: return cb <= 0.5 ? 2 * cs * cb : 1 - 2 * (1 - cs) * (1 - cb);
                case BlendMode.Darken: return Math.Min(cb, cs);
                case BlendMode.Lighten: return Math.Max(cb, cs);
                case BlendMode.ColorDodge: return cb == 0 ? 0 : cs == 1 ? 1 : Math.Min(1, cb / (1 - cs));
                case BlendMode.ColorBurn: return cb == 1 ? 1 : cs == 0 ? 0 : 1 - Math.Min(1, (1 - cb) / cs);
                case BlendMode.Difference: return Math.Abs(cb - cs);
                default: return cs;
            }
        }
        // v1.6: hue, saturation, colour, luminosity as the W3C text writes them, on 0..1 colours
        static double[] RefWhole(BlendMode m, double[] cb, double[] cs)
        {
            Func<double[], double> lum = c => 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2], sat = c => c.Max() - c.Min();
            Func<double[], double, double[]> setSat = (c, s) => c.Max() == c.Min() ? new double[3] : c.Select(v => (v - c.Min()) * s / (c.Max() - c.Min())).ToArray();
            Func<double[], double, double[]> setLum = (c, l) =>
            {
                double d = l - lum(c); var o = c.Select(v => v + d).ToArray(); double L = lum(o), n = o.Min(), x = o.Max();
                if (n < 0) o = o.Select(v => L + (v - L) * L / (L - n)).ToArray();
                if (x > 1) o = o.Select(v => L + (v - L) * (1 - L) / (x - L)).ToArray();
                return o;
            };
            switch (m)
            {
                case BlendMode.Hue: return setLum(setSat(cs, sat(cb)), lum(cb));
                case BlendMode.Saturation: return setLum(setSat(cb, sat(cs)), lum(cb));
                case BlendMode.Color: return setLum(cs, lum(cb));
                default: return setLum(cb, lum(cs));
            }
        }
        static uint RefOver(uint dst, uint src, int opacity, BlendMode m)
        {
            double sa = Px.Div255(Px.A(src) * opacity) / 255.0, da = Px.A(dst) / 255.0;   // 8-bit alpha after opacity, like the layer
            double ao = sa + da * (1 - sa); if (ao <= 0) return 0;
            Func<uint, double[]> rgb = c => new[] { Px.R(c) / 255.0, Px.G(c) / 255.0, Px.B(c) / 255.0 };
            var whole = m >= BlendMode.Hue ? RefWhole(m, rgb(dst), rgb(src)) : null;
            Func<int, int, int, int> ch = (i, cbi, csi) =>
            {
                double cb = cbi / 255.0, cs = csi / 255.0, csp = (1 - da) * cs + da * (whole != null ? whole[i] : RefBlend(m, cb, cs));
                return (int)Math.Round((sa * csp + (1 - sa) * da * cb) / ao * 255);
            };
            return Px.Argb((int)Math.Round(ao * 255), ch(0, Px.R(dst), Px.R(src)), ch(1, Px.G(dst), Px.G(src)), ch(2, Px.B(dst), Px.B(src)));
        }
        static void BlendMath()
        {
            bool div = true; for (int v = 0; v <= 255 * 255; v++) if (Px.Div255(v) != (int)Math.Round(v / 255.0, MidpointRounding.AwayFromZero)) { div = false; break; }
            Ok(div, "Div255 rounds exactly for every product of two channels");
            Ok(Px.Over(0xFFFFFFFF, 0xFFFF0000, 255, BlendMode.Normal) == 0xFFFF0000, "normal: opaque red over white = red");
            Ok(Px.Over(0xFFFFFFFF, 0xFFFF0000, 128, BlendMode.Normal) == 0xFFFF7F7F, "normal: red at 128 / 255 over white = FF7F7F (" + Hex(Px.Over(0xFFFFFFFF, 0xFFFF0000, 128, BlendMode.Normal)) + ")");
            Ok(Px.Over(0x00000000, 0x80FF0000, 255, BlendMode.Multiply) == 0x80FF0000, "anything over transparent keeps its own colour and alpha");
            Ok(Px.Over(Px.Rgb(200, 200, 200), Px.Rgb(100, 100, 100), 255, BlendMode.Multiply) == Px.Rgb(78, 78, 78), "multiply: 200 x 100 / 255 = 78");
            Ok(Px.Over(Px.Rgb(200, 200, 200), Px.Rgb(100, 100, 100), 255, BlendMode.Screen) == Px.Rgb(222, 222, 222), "screen: 200 + 100 - 78 = 222");
            Ok(Px.Over(Px.Rgb(100, 100, 100), Px.Rgb(200, 200, 200), 255, BlendMode.Overlay) == Px.Rgb(157, 157, 157), "overlay (dark backdrop): 2 x 100 x 200 / 255 = 157");
            Ok(Px.Over(Px.Rgb(200, 200, 200), Px.Rgb(100, 100, 100), 255, BlendMode.Overlay) == Px.Rgb(188, 188, 188), "overlay (light backdrop): 255 - 2 x 55 x 155 / 255 = 188");
            Ok(Px.Over(Px.Rgb(10, 20, 30), Px.Rgb(200, 100, 50), 0, BlendMode.Screen) == Px.Rgb(10, 20, 30), "opacity 0 changes nothing");
            var rnd = new Random(42); int worst = 0; int n = 0;
            foreach (BlendMode m in Enum.GetValues(typeof(BlendMode)))
                for (int i = 0; i < 4000; i++)
                {
                    uint d = (uint)rnd.Next() | ((uint)rnd.Next(256) << 24), s = (uint)rnd.Next() | ((uint)rnd.Next(256) << 24); int op = rnd.Next(256);
                    if (i % 3 == 0) d |= 0xFF000000; if (i % 5 == 0) s |= 0xFF000000;
                    uint a = Px.Over(d, s, op, m), b = RefOver(d, s, op, m);
                    if (Px.Div255(Px.A(s) * op) == 0) b = d;
                    foreach (int sh in new[] { 0, 8, 16, 24 }) worst = Math.Max(worst, Math.Abs((int)((a >> sh) & 255) - (int)((b >> sh) & 255)));
                    n++;
                }
            Ok(worst <= 1, "all 13 blend modes match the W3C formula within 1/255 on " + n + " random pixel pairs (worst " + worst + ")");
            Ok(Px.Lerp(0xFF000000, 0xFFFFFFFF, 255) == 0xFFFFFFFF && Px.Lerp(0xFF000000, 0xFFFFFFFF, 0) == 0xFF000000 && Px.Lerp(0x00FF0000, 0xFF0000FF, 128) == Px.Argb(128, 0, 0, 255), "lerp is exact at the ends and premultiplied (no colour from a transparent pixel)");
            uint c; Ok(Px.TryHex("#ff8000", out c) && c == 0xFFFF8000 && Px.TryHex("80ff8000", out c) && c == 0x80FF8000 && Px.TryHex("#f80", out c) && c == 0xFFFF8800 && !Px.TryHex("#12345", out c), "hex input: #RRGGBB, AARRGGBB, #RGB; bad lengths refused");
            Ok(Px.Hex(0xFFFF8000) == "#FF8000" && Px.Hex(0x80FF8000) == "#80FF8000", "hex output");
        }
        static void Compositing()
        {
            var d = Document.New(8, 4, Px.Rgb(200, 200, 200));
            Adjust.AddLayer(d); d.ActiveLayer.S.Fill(Px.Rgb(100, 100, 100)); d.ActiveLayer.Mode = BlendMode.Multiply;
            Adjust.AddLayer(d); d.ActiveLayer.S.Fill(Px.Argb(128, 255, 0, 0)); d.ActiveLayer.Opacity = 128; d.ActiveLayer.Mode = BlendMode.Screen;
            Adjust.AddLayer(d); d.ActiveLayer.S.Fill(0xFF00FF00); d.ActiveLayer.Visible = false;
            d.RecomposeAll();
            uint expect = Px.Over(Px.Over(Px.Rgb(200, 200, 200), Px.Rgb(100, 100, 100), 255, BlendMode.Multiply), Px.Argb(128, 255, 0, 0), 128, BlendMode.Screen);
            Ok(d.Comp.All(x => x == expect), "composite = the layers blended bottom to top with opacity and mode, hidden layer ignored (" + Hex(d.Comp[0]) + ")");
            var half = Document.New(4, 4, Px.Rgb(10, 20, 30)); half.Layers[0].Opacity = 128; half.RecomposeAll();
            Ok(half.Comp[0] == Px.Argb(128, 10, 20, 30), "a half-opacity single layer: the composite is half transparent, colour kept");
            var flat = d.Flatten(); Ok(flat.P.SequenceEqual(d.Comp), "flatten = the composite");
        }

        // ---------------- tools (exact pixels)
        static void PencilTool()
        {
            var d = White(40, 30); var p = new Ops.PencilStroke(d, 0xFF102030);
            p.To(5, 10); p.To(15, 10); p.To(15, 20); var e = p.End();
            bool row = Enumerable.Range(5, 11).All(x => P(d, x, 10) == 0xFF102030), col = Enumerable.Range(10, 11).All(y => P(d, 15, y) == 0xFF102030);
            Ok(row && col && P(d, 4, 10) == 0xFFFFFFFF && P(d, 16, 10) == 0xFFFFFFFF && P(d, 15, 21) == 0xFFFFFFFF, "pencil: exactly the colour on every pixel of the path, nothing beside it");
            Ok(Count(d, c => c != 0xFFFFFFFF) == 21, "pencil: 21 pixels for an 11 + 11 px corner (shared corner once)");
            var d2 = White(40, 30); var p2 = new Ops.PencilStroke(d2, 0xFF000000); p2.To(0, 0); p2.To(10, 7); p2.End();
            Ok(Count(d2, c => c == 0xFF000000) == 11, "pencil: a diagonal is one pixel per column (Bresenham)");
            d2.Sel = Selection.Rect(40, 30, new PxRect(0, 0, 5, 30)); var p3 = new Ops.PencilStroke(d2, 0xFFFF0000); p3.To(0, 20); p3.To(20, 20); p3.End();
            Ok(Count(d2, c => c == 0xFFFF0000) == 5, "pencil: stays inside the selection");
            Ok(e != null && e.Patches.Count > 0 && d.History.UndoCount == 1, "pencil: one undo step");
        }
        static void BrushTool()
        {
            var d = White(100, 80);
            var b = new BrushSettings { Size = 10, Hardness = 1, Opacity = 1, Antialias = true };
            var s = new Stroke(d, StrokeKind.Brush, b, 0xFFFF0000); s.Begin(new Point(50.5, 40.5), 1); s.End("Brush");
            Ok(P(d, 50, 40) == 0xFFFF0000 && P(d, 53, 40) == 0xFFFF0000, "brush (hard, 100%): the inside is exactly the colour");
            Ok(P(d, 55, 40) == 0xFFFF7F7F, "brush: the 1 px smooth edge is half covered (FF7F7F, got " + Hex(P(d, 55, 40)) + ")");
            Ok(P(d, 57, 40) == 0xFFFFFFFF && P(d, 50, 47) == 0xFFFFFFFF, "brush: nothing outside the radius changes");
            var d2 = White(100, 80); b.Opacity = 0.5;
            var s2 = new Stroke(d2, StrokeKind.Brush, b, 0xFFFF0000); s2.Begin(new Point(50.5, 40.5), 1);
            for (int i = 0; i < 6; i++) { s2.MoveTo(new Point(60.5, 40.5), 1); s2.MoveTo(new Point(40.5, 40.5), 1); }
            s2.End("Brush");
            Ok(P(d2, 50, 40) == 0xFFFF7F7F && P(d2, 45, 40) == 0xFFFF7F7F, "brush 50%: exactly 50% even where the stroke crosses itself 12 times (" + Hex(P(d2, 50, 40)) + ")");
            var s3 = new Stroke(d2, StrokeKind.Brush, b, 0xFFFF0000); s3.Begin(new Point(50.5, 40.5), 1); s3.End("Brush");
            Ok(P(d2, 50, 40) == Px.Over(0xFFFF7F7F, 0xFFFF0000, 128, BlendMode.Normal), "a second stroke builds on the first (" + Hex(P(d2, 50, 40)) + ")");
            var d3 = White(100, 80); var soft = new BrushSettings { Size = 40, Hardness = 0, Opacity = 1 };
            var s4 = new Stroke(d3, StrokeKind.Brush, soft, 0xFF000000); s4.Begin(new Point(50, 40), 1); s4.End("Brush");
            var row = Enumerable.Range(50, 22).Select(x => Px.R(P(d3, x, 40))).ToList();
            bool mono = true; for (int i = 1; i < row.Count; i++) if (row[i] < row[i - 1]) mono = false;
            Ok(mono && row[0] < 40 && row[row.Count - 1] == 255, "soft brush: dark in the middle, fades out evenly to untouched");
            var d4 = White(100, 80); var pb = new BrushSettings { Size = 20, Hardness = 1, Opacity = 1, PressureSize = true };
            var s5 = new Stroke(d4, StrokeKind.Brush, pb, 0xFF000000); s5.Begin(new Point(30.5, 40.5), 0.25); s5.End("Brush");
            int light = Count(d4, c => c != 0xFFFFFFFF);
            var d5 = White(100, 80); var s6 = new Stroke(d5, StrokeKind.Brush, pb, 0xFF000000); s6.Begin(new Point(30.5, 40.5), 1); s6.End("Brush");
            int full = Count(d5, c => c != 0xFFFFFFFF);
            Ok(light > 0 && light * 8 < full, "pen pressure: a light touch draws a smaller dab (" + light + " px vs " + full + " px)");
            var d6 = White(100, 80); d6.Sel = Selection.Rect(100, 80, new PxRect(0, 0, 50, 80));
            var s7 = new Stroke(d6, StrokeKind.Brush, new BrushSettings { Size = 30, Hardness = 1 }, 0xFF000000); s7.Begin(new Point(50, 40), 1); s7.End("Brush");
            Ok(P(d6, 49, 40) == 0xFF000000 && P(d6, 50, 40) == 0xFFFFFFFF, "brush: clipped exactly at the selection edge");
            Ok(d.Scratch.All(x => x == 0) && d2.Scratch.All(x => x == 0), "the stroke coverage buffer is cleared after each stroke");
        }
        static void EraserTool()
        {
            var d = White(60, 40);
            var s = new Stroke(d, StrokeKind.Eraser, new BrushSettings { Size = 10, Hardness = 1, Opacity = 1 }, 0); s.Begin(new Point(30.5, 20.5), 1); s.End("Eraser");
            Ok(Px.A(P(d, 30, 20)) == 0 && Px.A(P(d, 34, 20)) == 0, "eraser: fully transparent inside");
            Ok(P(d, 37, 20) == 0xFFFFFFFF, "eraser: untouched outside");
            var d2 = White(60, 40); var s2 = new Stroke(d2, StrokeKind.Eraser, new BrushSettings { Size = 10, Hardness = 1, Opacity = 0.5 }, 0); s2.Begin(new Point(30.5, 20.5), 1); s2.End("Eraser");
            Ok(P(d2, 30, 20) == 0x7FFFFFFF, "eraser 50%: half the alpha, colour kept (" + Hex(P(d2, 30, 20)) + ")");
        }
        static void FillTool()
        {
            var d = White(50, 40);
            var p = new Ops.PencilStroke(d, 0xFF000000); p.To(10, 10); p.To(30, 10); p.To(30, 30); p.To(10, 30); p.To(10, 10); p.End();
            d.ActiveLayer.S[20, 20] = Px.Rgb(250, 250, 250);
            Ops.Fill(d, 15, 15, 0xFFFF0000, 0, true, false);
            Ok(P(d, 15, 15) == 0xFFFF0000 && P(d, 29, 29) == 0xFFFF0000, "fill: the closed area gets exactly the colour");
            Ok(P(d, 5, 5) == 0xFFFFFFFF && P(d, 10, 20) == 0xFF000000, "fill: stops at the outline, outside untouched");
            Ok(P(d, 20, 20) == Px.Rgb(250, 250, 250), "fill tolerance 0: a slightly different pixel is left alone");
            d.History.Undo();
            Ops.Fill(d, 15, 15, 0xFFFF0000, 3, true, false);
            Ok(P(d, 20, 20) == 0xFFFF0000, "fill tolerance 3% (8 / 255): the near-white pixel is filled too");
            var d2 = White(50, 40); var p2 = new Ops.PencilStroke(d2, 0xFF000000); for (int y = 0; y < 40; y++) p2.To(25, y); p2.End();
            Ops.Fill(d2, 5, 5, 0xFF0000FF, 0, false, false);
            Ok(P(d2, 45, 5) == 0xFF0000FF && P(d2, 25, 5) == 0xFF000000, "fill, not contiguous: every matching pixel, on both sides of the wall");
            var d3 = White(50, 40); d3.Sel = Selection.Rect(50, 40, new PxRect(0, 0, 20, 40));
            Ops.Fill(d3, 5, 5, 0xFF00FF00, 0, true, false);
            Ok(P(d3, 19, 5) == 0xFF00FF00 && P(d3, 20, 5) == 0xFFFFFFFF, "fill stays inside the selection");
            Ok(Ops.Fill(d3, 30, 5, 0xFF00FF00, 0, true, false) == null, "fill: a click outside the selection does nothing");
            PxRect b; var m = Ops.Region(d2.ActiveLayer.S.P, 50, 40, 0, 0, 0, true, out b);
            Ok(b.X == 0 && b.Y == 0 && b.W == 25 && b.H == 40 && m.Count(x => x != 0) == 25 * 40, "flood region bounds and count are exact");
        }
        static void VectorTools()
        {
            var d = White(40, 30);
            Ops.Line(d, new Point(5.5, 5.5), new Point(15.5, 5.5), 1, 0xFF0000FF, false);
            Ok(Enumerable.Range(5, 11).All(x => P(d, x, 5) == 0xFF0000FF) && P(d, 4, 5) == 0xFFFFFFFF && P(d, 16, 5) == 0xFFFFFFFF, "line (hard edges, 1 px): exactly pixels 5..15 of row 5");
            Ok(Enumerable.Range(0, 40).All(x => P(d, x, 4) == 0xFFFFFFFF && P(d, x, 6) == 0xFFFFFFFF), "line: rows above and below untouched");
            var d2 = White(40, 30);
            Ops.Shape(d2, false, new PxRect(10, 10, 10, 10), Ops.ShapeStyle.Outline, 1, 0xFF000000, 0, false);
            bool corners = P(d2, 10, 10) == 0xFF000000 && P(d2, 19, 10) == 0xFF000000 && P(d2, 10, 19) == 0xFF000000 && P(d2, 19, 19) == 0xFF000000;
            Ok(corners && P(d2, 11, 11) == 0xFFFFFFFF && P(d2, 20, 20) == 0xFFFFFFFF && P(d2, 9, 9) == 0xFFFFFFFF, "rectangle outline (1 px, hard): exactly the dragged box's edge pixels");
            Ok(Count(d2, c => c == 0xFF000000) == 36, "rectangle outline: 36 px for a 10 x 10 box (got " + Count(d2, c => c == 0xFF000000) + ")");
            var d3 = White(40, 30);
            Ops.Shape(d3, false, new PxRect(10, 10, 10, 10), Ops.ShapeStyle.Fill, 1, 0xFFFF0000, 0, false);
            Ok(Count(d3, c => c == 0xFFFF0000) == 100 && P(d3, 10, 10) == 0xFFFF0000 && P(d3, 19, 19) == 0xFFFF0000, "filled rectangle: exactly 100 px");
            var d4 = White(40, 30);
            Ops.Shape(d4, false, new PxRect(5, 5, 20, 16), Ops.ShapeStyle.Both, 2, 0xFF000000, 0xFF00FF00, false);
            Ok(P(d4, 5, 5) == 0xFF000000 && P(d4, 6, 6) == 0xFF000000 && P(d4, 7, 7) == 0xFF00FF00 && P(d4, 15, 12) == 0xFF00FF00, "fill + outline: 2 px outline (primary) around the secondary fill");
            var d5 = White(42, 42);
            Ops.Shape(d5, true, new PxRect(10, 10, 21, 21), Ops.ShapeStyle.Fill, 1, 0xFF000000, 0, false);
            int asym = 0; for (int y = 0; y < 42; y++) for (int x = 0; x < 41; x++) { if (40 - x < 0) continue; if ((P(d5, x, y) == 0xFF000000) != (P(d5, 40 - x, y) == 0xFF000000)) asym++; }
            int filled = Count(d5, c => c == 0xFF000000);
            Ok(P(d5, 20, 20) == 0xFF000000 && P(d5, 10, 10) == 0xFFFFFFFF && P(d5, 10, 20) == 0xFF000000 && P(d5, 30, 20) == 0xFF000000, "ellipse: centre and the ends of the axes in, the box corner out");
            Ok(asym <= 2 && Math.Abs(filled - Math.PI * 10.5 * 10.5) < 25, "ellipse: symmetric (" + asym + " mismatches) with about pi r^2 pixels (" + filled + ")");
            var d6 = White(60, 40);
            Ops.Arrow(d6, new Point(5.5, 20.5), new Point(50.5, 20.5), 3, 0xFF000000, false);
            Ok(P(d6, 49, 20) == 0xFF000000 && P(d6, 40, 24) == 0xFF000000 && P(d6, 53, 20) == 0xFFFFFFFF && P(d6, 6, 20) == 0xFF000000 && P(d6, 2, 20) == 0xFFFFFFFF, "arrow: the head is wide at its base and ends at the tip; the tail starts at the start");
            var d7 = White(40, 30); d7.Sel = Selection.Rect(40, 30, new PxRect(0, 0, 15, 30));
            Ops.Shape(d7, false, new PxRect(5, 5, 20, 10), Ops.ShapeStyle.Fill, 1, 0xFF000000, 0, false);
            Ok(P(d7, 14, 8) == 0xFF000000 && P(d7, 15, 8) == 0xFFFFFFFF, "shapes are clipped to the selection");
            var d8 = White(40, 30);
            Ops.Shape(d8, false, new PxRect(10, 10, 10, 10), Ops.ShapeStyle.Fill, 1, 0x80FF0000, 0, false);
            Ok(P(d8, 15, 15) == Px.Over(0xFFFFFFFF, 0x80FF0000, 255, BlendMode.Normal), "a half-transparent colour blends over the layer (" + Hex(P(d8, 15, 15)) + ")");
        }
        static void TextTool()
        {
            var d = Document.New(200, 80, 0);
            Ops.Text(d, new Point(10, 10), "Hallow", new Ops.TextStyle { Font = "Segoe UI", Size = 30, Color = 0xFF112233 });
            int inside = 0, outside = 0;
            for (int y = 0; y < 80; y++) for (int x = 0; x < 200; x++) { if (Px.A(P(d, x, y)) == 0) continue; if (x >= 8 && x < 140 && y >= 8 && y < 60) inside++; else outside++; }
            Ok(inside > 200 && outside == 0, "text: drawn where it was placed (" + inside + " px), nothing elsewhere");
            Ok(d.ActiveLayer.S.P.Any(c => c == 0xFF112233), "text: solid pixels are exactly the colour");
            var d2 = Document.New(200, 80, 0);
            Ops.Text(d2, new Point(10, 10), "Hallow", new Ops.TextStyle { Font = "Segoe UI", Size = 30, Color = 0xFF112233, Antialias = false });
            Ok(d2.ActiveLayer.S.P.All(c => Px.A(c) == 0 || c == 0xFF112233), "text without smoothing: only exact colour pixels (hard edges)");
            var d3 = Document.New(200, 80, 0); Ops.Text(d3, new Point(10, 10), "Hallow", new Ops.TextStyle { Size = 30, Bold = true });
            Ok(Count(d3, c => Px.A(c) > 0) > inside, "bold text covers more pixels");
            Ok(Ops.Text(d3, new Point(10, 10), "", new Ops.TextStyle()) == null, "empty text adds nothing (no undo step)");
        }

        // ---------------- selections
        static void Selections()
        {
            var r = Selection.Rect(100, 80, new PxRect(10, 10, 20, 15));
            Ok(r.Bounds.W == 20 && r.Bounds.H == 15 && r.M.Count(x => x != 0) == 300 && r.IsRect, "rectangle select: exactly the box");
            var e = Selection.Ellipse(100, 80, new PxRect(10, 10, 20, 20)); int en = e.M.Count(x => x != 0);
            Ok(en >= 300 && en <= 330 && e.Bounds.W == 20 && e.Bounds.H == 20 && e.In(20, 20) && !e.In(10, 10), "ellipse select: a circle of r = 10 has about 314 px (" + en + ")");
            var l = Selection.Polygon(100, 80, new List<Point> { new Point(10, 10), new Point(50, 10), new Point(10, 50) }); int ln = l.M.Count(x => x != 0);
            Ok(Math.Abs(ln - 800) <= 40 && l.In(12, 12) && !l.In(45, 45), "lasso: a right triangle of 40 x 40 has about 800 px (" + ln + ")");
            var add = Selection.Combine(r, Selection.Rect(100, 80, new PxRect(40, 40, 10, 10)), SelMode.Add);
            Ok(add.M.Count(x => x != 0) == 400 && add.Bounds.Right == 50, "selection add");
            var sub = Selection.Combine(r, Selection.Rect(100, 80, new PxRect(10, 10, 10, 15)), SelMode.Subtract);
            Ok(sub.M.Count(x => x != 0) == 150 && sub.Bounds.X == 20, "selection subtract");
            var inter = Selection.Combine(r, Selection.Rect(100, 80, new PxRect(25, 0, 50, 80)), SelMode.Intersect);
            Ok(inter.M.Count(x => x != 0) == 75 && inter.Bounds.X == 25 && inter.Bounds.W == 5, "selection intersect");
            Ok(Selection.Combine(r, Selection.Rect(100, 80, new PxRect(10, 10, 20, 15)), SelMode.Subtract) == null, "subtracting everything leaves no selection");
            var inv = r.Inverted(); Ok(inv.M.Count(x => x != 0) == 8000 - 300, "invert selection");
            var d = White(100, 80); d.SetSelection(r, "Rectangle select"); d.SetSelection(null, "Deselect");
            Ok(d.Sel == null && d.History.Undo() && d.Sel == r && d.History.Undo() && d.Sel == null && d.History.Redo() && d.Sel == r, "selection changes undo and redo");
        }
        static void MagicWand()
        {
            var d = White(100, 80); var s = d.ActiveLayer.S;
            for (int y = 0; y < 80; y++) for (int x = 0; x < 100; x++) s[x, y] = x < 50 ? Px.Rgb(100, 100, 100) : Px.Rgb(110, 100, 100);
            s[90, 70] = Px.Rgb(100, 100, 100);
            var a = Ops.Wand(d, 5, 5, 0, true, false);
            Ok(a.M.Count(x => x != 0) == 50 * 80 && a.Bounds.W == 50, "magic wand, tolerance 0: just the left half");
            var b = Ops.Wand(d, 5, 5, 5, true, false);
            Ok(b.M.Count(x => x != 0) == 8000, "magic wand, tolerance 5% (13 > 10): both halves");
            var c = Ops.Wand(d, 5, 5, 0, false, false);
            Ok(c.M.Count(x => x != 0) == 50 * 80 + 1 && c.In(90, 70), "magic wand, not contiguous: the stray matching pixel too");
            var t = Ops.Wand(d, 5, 5, 3.5, true, false); Ok(t.M.Count(x => x != 0) == 4000, "magic wand, 3.5% (9 / 255) stops at a difference of 10");
            Adjust.AddLayer(d);
            var img = Ops.Wand(d, 5, 5, 0, true, true); var lay = Ops.Wand(d, 5, 5, 0, true, false);
            Ok(img.M.Count(x => x != 0) == 4000 && lay.M.Count(x => x != 0) == 8000, "magic wand: sample the image vs the (empty) layer");
        }
        static void MoveSelection()
        {
            var d = White(60, 40); Adjust.AddLayer(d); var s = d.ActiveLayer.S;
            for (int y = 10; y < 20; y++) for (int x = 10; x < 20; x++) s[x, y] = 0xFFFF0000;
            d.SetSelection(Selection.Rect(60, 40, new PxRect(10, 10, 10, 10)), "select");
            var before = s.Clone();
            var m = new Ops.MoveOp(d); m.To(2, 1); m.To(5, 3); m.End();
            Ok(s[15, 13] == 0xFFFF0000 && s[24, 22] == 0xFFFF0000 && s[10, 10] == 0 && s[14, 12] == 0 && s[25, 23] == 0, "move selection: the pixels land 5 right, 3 down; the old place is transparent");
            Ok(d.Sel.Bounds.X == 15 && d.Sel.Bounds.Y == 13, "move selection: the selection moves with them");
            d.History.Undo();
            Ok(s.SameAs(before) && d.Sel.Bounds.X == 10, "move selection: undo puts pixels and selection back");
            var d2 = White(30, 20); var m2 = new Ops.MoveOp(d2); m2.To(5, 0); m2.End();
            Ok(Px.A(d2.ActiveLayer.S[2, 5]) == 0 && d2.ActiveLayer.S[10, 5] == 0xFFFFFFFF, "move with nothing selected moves the whole layer");
            var d3 = White(30, 20); var m3 = new Ops.MoveOp(d3); m3.To(0, 0); Ok(m3.End() == null && d3.History.UndoCount == 0, "a move of zero adds no undo step");
        }
        static void CropAndPicker()
        {
            var d = White(60, 40); d.ActiveLayer.S[25, 15] = 0xFF123456; Adjust.AddLayer(d);
            d.Sel = Selection.Rect(60, 40, new PxRect(20, 10, 15, 12));
            Adjust.CropToSelection(d);
            Ok(d.W == 15 && d.H == 12 && d.Layers.All(l => l.S.W == 15 && l.S.H == 12) && d.Layers[0].S[5, 5] == 0xFF123456 && d.Sel == null, "crop to selection: every layer, exact pixels, selection cleared");
            d.History.Undo(); Ok(d.W == 60 && d.H == 40 && d.Layers[0].S[25, 15] == 0xFF123456 && d.Sel != null, "crop: undo restores the size, pixels and selection");
            var d2 = White(60, 40); d2.Sel = Selection.Ellipse(60, 40, new PxRect(10, 10, 20, 20)); Adjust.CropToSelection(d2);
            Ok(d2.W == 20 && Px.A(d2.Layers[0].S[0, 0]) == 0 && d2.Layers[0].S[10, 10] == 0xFFFFFFFF, "crop to an ellipse: the corners outside it become transparent");
            var d3 = White(20, 20); d3.ActiveLayer.S[3, 3] = 0xFF00AA00; Adjust.AddLayer(d3); d3.ActiveLayer.S[3, 3] = 0x80FF0000; d3.RecomposeAll();
            Ok(Ops.Pick(d3, 3, 3, false) == 0x80FF0000 && Ops.Pick(d3, 3, 3, true) == d3.Comp[3 * 20 + 3], "colour picker: the layer's pixel or the composite");
        }
        static void CloneBlurPixelate()
        {
            var d = White(100, 60); var s = d.ActiveLayer.S;
            for (int y = 0; y < 60; y++) for (int x = 0; x < 40; x++) s[x, y] = Px.Rgb(x * 6, y * 4, 100);
            var orig = s.Clone();
            var st = new Stroke(d, StrokeKind.Clone, new BrushSettings { Size = 10, Hardness = 1, Opacity = 1 }, 0) { CloneDx = -50, CloneDy = 0 };
            st.Begin(new Point(70.5, 30.5), 1); st.MoveTo(new Point(72.5, 30.5), 1); st.End("Clone stamp");
            Ok(s[70, 30] == orig[20, 30] && s[72, 30] == orig[22, 30] && s[73, 31] == orig[23, 31], "clone stamp: copies the source pixels exactly (hard, 100%)");
            Ok(s[60, 30] == 0xFFFFFFFF, "clone stamp: nothing outside the brush");
            var d2 = White(60, 60); var s2 = d2.ActiveLayer.S;
            for (int y = 0; y < 60; y++) for (int x = 0; x < 60; x++) s2[x, y] = ((x + y) & 1) == 0 ? 0xFF000000 : 0xFFFFFFFF;
            var b = new BrushSettings { Size = 20, Hardness = 1, Opacity = 1, Strength = 2 };
            var bs = new Stroke(d2, StrokeKind.Blur, b, 0); bs.Begin(new Point(30, 30), 1); bs.End("Blur brush");
            int mid = Px.R(s2[30, 30]);
            Ok(mid > 100 && mid < 155 && s2[2, 2] == 0xFF000000 && s2[3, 2] == 0xFFFFFFFF, "blur brush: a 1 px checkerboard turns grey under the brush (" + mid + "), untouched elsewhere");
            var d3 = White(64, 64); var s3 = d3.ActiveLayer.S;
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) s3[x, y] = Px.Rgb(x * 4, y * 4, 0);
            var o3 = s3.Clone();
            var ps = new Stroke(d3, StrokeKind.Pixelate, new BrushSettings { Size = 40, Hardness = 1, Opacity = 1, Strength = 8 }, 0); ps.Begin(new Point(32, 32), 1); ps.End("Pixelate brush");
            bool same = true; for (int y = 24; y < 32; y++) for (int x = 24; x < 32; x++) if (s3[x, y] != s3[24, 24]) same = false;
            long rs = 0, gs = 0; for (int y = 24; y < 32; y++) for (int x = 24; x < 32; x++) { rs += Px.R(o3[x, y]); gs += Px.G(o3[x, y]); }
            Ok(same && Px.R(s3[24, 24]) == (int)((rs * 255 + 64 * 255 / 2) / (64 * 255)) && Px.G(s3[24, 24]) == (int)((gs * 255 + 64 * 255 / 2) / (64 * 255)), "pixelate brush: each 8 x 8 block is its average colour (blocks on a fixed grid)");
            Ok(s3[0, 0] == o3[0, 0], "pixelate brush: untouched outside");
        }

        // ---------------- undo / redo
        static void UndoRedo()
        {
            var d = White(80, 60); var start = d.ActiveLayer.S.Clone();
            Ok(!d.Dirty, "a new picture isn't dirty");
            var p = new Ops.PencilStroke(d, 0xFF000000); p.To(1, 1); p.To(70, 50); p.End();
            var st = new Stroke(d, StrokeKind.Brush, new BrushSettings { Size = 15 }, 0xFF00FF00); st.Begin(new Point(20, 20), 1); st.MoveTo(new Point(60, 30), 1); st.End("Brush");
            Ops.Fill(d, 79, 0, 0xFF0000FF, 10, true, false);
            Ops.Shape(d, true, new PxRect(5, 5, 30, 20), Ops.ShapeStyle.Both, 3, 0xFFFF00FF, 0xFF00FFFF, true);
            Adjust.Apply(d, AdjustKind.Invert, new AdjustParams());
            var end = d.ActiveLayer.S.Clone();
            Ok(d.History.UndoCount == 5 && d.Dirty, "five steps, picture dirty");
            while (d.History.Undo()) { }
            Ok(d.ActiveLayer.S.SameAs(start) && !d.Dirty, "undo all: exactly the original pixels, not dirty");
            while (d.History.Redo()) { }
            Ok(d.ActiveLayer.S.SameAs(end), "redo all: exactly the final pixels");
            d.History.MarkSaved(); Ok(!d.Dirty, "saved: not dirty");
            d.History.Undo(); Ok(d.Dirty, "undo after saving: dirty"); d.History.Redo(); Ok(!d.Dirty, "redo back to the saved step: not dirty");
            d.History.Undo(); var q = new Ops.PencilStroke(d, 0xFF000000); q.To(0, 59); q.End();
            Ok(d.History.RedoCount == 0 && d.Dirty, "a new change after undo drops the redo steps (and stays dirty)");
            // memory cap: 512 x 512 x 4 = 1 MB per full-layer step, cap 16 MB
            var big = White(512, 512); var orig = big.ActiveLayer.S.Clone(); big.History.SetCap(16L << 20);
            for (int i = 0; i < 30; i++) Adjust.Apply(big, AdjustKind.Invert, new AdjustParams());
            Ok(big.History.Bytes <= (16L << 20) + (2L << 20) && big.History.Dropped >= 12 && big.History.UndoCount + big.History.Dropped == 30, "memory cap: oldest steps dropped (" + big.History.Dropped + " dropped, " + big.History.UndoCount + " kept, " + Sizes.Mb(big.History.Bytes) + ")");
            int kept = big.History.UndoCount; while (big.History.Undo()) { }
            Ok(big.ActiveLayer.S.SameAs((30 - kept) % 2 == 0 ? orig : Invert(orig)), "memory cap: undoing everything that's kept lands on the right step");
            Ok(big.Dirty, "memory cap: once the saved step is forgotten the picture counts as changed");
            // tile patches: a small stroke on a big layer keeps only the touched tiles
            var huge = White(2000, 2000); var st2 = new Stroke(huge, StrokeKind.Brush, new BrushSettings { Size = 10 }, 0xFF000000); st2.Begin(new Point(100, 100), 1); var en = st2.End("Brush");
            Ok(en.Bytes < 100 * 1024, "a small stroke on a 4 MP layer keeps " + Sizes.Mb(en.Bytes) + " of undo (tiles, not the layer)");
        }
        static Surface Invert(Surface s) { var o = s.Clone(); for (int i = 0; i < o.P.Length; i++) o.P[i] = (o.P[i] & 0xFF000000) | (~o.P[i] & 0xFFFFFF); return o; }

        static void LayersAndStructure()
        {
            var d = White(40, 30);
            Adjust.AddLayer(d); Adjust.AddLayer(d);
            Ok(d.Layers.Count == 3 && d.Active == 2 && d.Layers[1].Name == "Layer 2" && d.Layers[2].Name == "Layer 3", "add layer: above the active one, named in order");
            d.ActiveLayer.S.Fill(0xFF0000FF); Adjust.MoveLayer(d, -1);
            Ok(d.Active == 1 && d.Layers[1].S.P[0] == 0xFF0000FF, "move layer down");
            Adjust.DuplicateLayer(d); Ok(d.Layers.Count == 4 && d.ActiveLayer.Name == "Layer 3 copy" && d.ActiveLayer.S.P[0] == 0xFF0000FF && d.ActiveLayer.S != d.Layers[1].S, "duplicate layer (its own pixels)");
            d.ActiveLayer.Opacity = 128; d.ActiveLayer.Mode = BlendMode.Multiply;
            var exp = Px.Over(d.Layers[1].S.P[0], 0xFF0000FF, 128, BlendMode.Multiply);
            Adjust.MergeDown(d);
            Ok(d.Layers.Count == 3 && d.Active == 1 && d.ActiveLayer.S.P[0] == exp, "merge down: blended with its opacity and mode");
            Adjust.DeleteLayer(d); Ok(d.Layers.Count == 2, "delete layer");
            Adjust.SetLayerProps(d, d.ActiveLayer, "Renamed", 77, BlendMode.Screen, false, "props");
            Ok(d.ActiveLayer.Name == "Renamed" && d.ActiveLayer.Opacity == 77 && !d.ActiveLayer.Visible, "layer properties");
            int steps = d.History.UndoCount; for (int i = 0; i < steps; i++) d.History.Undo();
            Ok(d.Layers.Count == 1 && d.Layers[0].Name == "Background", "undo every layer change: back to one layer");
            for (int i = 0; i < steps; i++) d.History.Redo();
            Ok(d.Layers.Count == 2 && d.ActiveLayer.Name == "Renamed" && d.ActiveLayer.Opacity == 77, "redo them all");
            var one = White(10, 10); Adjust.DeleteLayer(one); Ok(one.Layers.Count == 1, "the last layer can't be deleted");
            var f = White(20, 10); Adjust.AddLayer(f); f.ActiveLayer.S.Fill(0x80000000); var flatExpect = f.Flatten(); Adjust.Flatten(f);
            Ok(f.Layers.Count == 1 && f.Layers[0].S.SameAs(flatExpect), "flatten = the composite in one layer");
        }

        // ---------------- adjustments
        static void Adjustments()
        {
            Func<uint, AdjustKind, AdjustParams, uint> one = (c, k, p) => { var s = new Surface(1, 1); s.P[0] = c; return Adjust.Run(k, p, s, s.Bounds, CancellationToken.None)[0]; };
            Ok(one(Px.Argb(128, 10, 200, 30), AdjustKind.Invert, new AdjustParams()) == Px.Argb(128, 245, 55, 225), "invert: 255 - v, alpha kept");
            Ok(one(0xFFFF0000, AdjustKind.Grayscale, new AdjustParams()) == Px.Rgb(76, 76, 76) && one(0xFF00FF00, AdjustKind.Grayscale, new AdjustParams()) == Px.Rgb(150, 150, 150), "black and white: Rec. 601 luma (red 76, green 150)");
            var lut = Adjust.Lut(AdjustKind.BrightnessContrast, new AdjustParams());
            Ok(Enumerable.Range(0, 256).All(i => lut[i] == i), "brightness / contrast at 0 / 0 changes nothing");
            var br = Adjust.Lut(AdjustKind.BrightnessContrast, new AdjustParams { Brightness = 50 });
            Ok(br[100] > 150 && br[0] > 50 && br[255] == 255, "brightness +50 lifts every level");
            var ct = Adjust.Lut(AdjustKind.BrightnessContrast, new AdjustParams { Contrast = 50 });
            Ok(ct[64] < 64 && ct[192] > 192 && Math.Abs(ct[128] - 128) <= 1, "contrast +50 spreads the levels around the middle");
            var lv = Adjust.Lut(AdjustKind.Levels, new AdjustParams { InBlack = 50, InWhite = 200 });
            Ok(lv[50] == 0 && lv[200] == 255 && lv[125] == 128 && lv[0] == 0 && lv[255] == 255, "levels 50..200: 50 -> 0, 125 -> 128, 200 -> 255");
            var lg = Adjust.Lut(AdjustKind.Levels, new AdjustParams { Gamma = 2 }); Ok(lg[64] > 64 && lg[0] == 0 && lg[255] == 255, "levels gamma 2 brightens the mids");
            var lo = Adjust.Lut(AdjustKind.Levels, new AdjustParams { OutBlack = 20, OutWhite = 220 }); Ok(lo[0] == 20 && lo[255] == 220, "levels output range");
            var cid = Adjust.CurveLut(new List<int[]> { new[] { 0, 0 }, new[] { 255, 255 } }); Ok(Enumerable.Range(0, 256).All(i => cid[i] == i), "curves: the straight line changes nothing");
            var cs = Adjust.CurveLut(new List<int[]> { new[] { 0, 0 }, new[] { 64, 40 }, new[] { 192, 220 }, new[] { 255, 255 } });
            bool mono = true; for (int i = 1; i < 256; i++) if (cs[i] < cs[i - 1]) mono = false;
            Ok(mono && cs[64] == 40 && cs[192] == 220, "curves: an S passes through its points and never turns back");
            Ok(one(0xFFFF0000, AdjustKind.HueSaturation, new AdjustParams { Hue = 120 }) == 0xFF00FF00, "hue +120: red becomes green");
            Ok(one(0xFFFF0000, AdjustKind.HueSaturation, new AdjustParams { Saturation = -100 }) == Px.Rgb(128, 128, 128), "saturation -100: grey");
            Ok(one(Px.Rgb(10, 20, 30), AdjustKind.HueSaturation, new AdjustParams()) == Px.Rgb(10, 20, 30), "hue / saturation at 0: unchanged");
            var flat = new Surface(40, 40); flat.Fill(Px.Rgb(90, 150, 210));
            var gb = Adjust.Run(AdjustKind.GaussianBlur, new AdjustParams { Radius = 6 }, flat, flat.Bounds, CancellationToken.None);
            Ok(gb.All(c => c == Px.Rgb(90, 150, 210)), "Gaussian blur keeps a flat colour exactly");
            var edge = new Surface(40, 10); for (int y = 0; y < 10; y++) for (int x = 0; x < 40; x++) edge[x, y] = x < 20 ? 0xFF000000 : 0xFFFFFFFF;
            var eb = Adjust.Run(AdjustKind.GaussianBlur, new AdjustParams { Radius = 4 }, edge, edge.Bounds, CancellationToken.None);
            bool emono = true; for (int x = 1; x < 40; x++) if (Px.R(eb[5 * 40 + x]) < Px.R(eb[5 * 40 + x - 1])) emono = false;
            Ok(emono && Px.R(eb[5 * 40 + 19]) > 40 && Px.R(eb[5 * 40 + 19]) < 128 && Px.R(eb[5 * 40]) == 0 && Px.R(eb[5 * 40 + 39]) == 255, "Gaussian blur softens an edge evenly");
            var ht = new Surface(40, 10); for (int y = 0; y < 10; y++) for (int x = 0; x < 40; x++) ht[x, y] = x < 20 ? Px.Argb(255, 255, 0, 0) : 0;
            var hb = Adjust.Run(AdjustKind.GaussianBlur, new AdjustParams { Radius = 4 }, ht, ht.Bounds, CancellationToken.None);
            Ok(hb.All(c => Px.A(c) == 0 || (Px.R(c) == 255 && Px.G(c) == 0)), "Gaussian blur next to transparency: no dark fringe (premultiplied)");
            var sh = Adjust.Run(AdjustKind.Sharpen, new AdjustParams { Amount = 100, Radius = 2 }, edge.Clone().Apply(s => { for (int y = 0; y < 10; y++) for (int x = 0; x < 40; x++) s[x, y] = x < 20 ? Px.Rgb(80, 80, 80) : Px.Rgb(160, 160, 160); }), edge.Bounds, CancellationToken.None);
            Ok(Px.R(sh[5 * 40 + 19]) < 80 && Px.R(sh[5 * 40 + 20]) > 160 && Px.R(sh[5 * 40 + 2]) == 80, "sharpen: more contrast at the edge, flat areas unchanged");
            // selection mask + live preview
            var d = White(50, 40); d.Sel = Selection.Rect(50, 40, new PxRect(10, 10, 10, 10));
            Adjust.Apply(d, AdjustKind.Invert, new AdjustParams());
            Ok(P(d, 15, 15) == 0xFF000000 && P(d, 5, 5) == 0xFFFFFFFF && P(d, 20, 20) == 0xFFFFFFFF, "adjustments stay inside the selection");
            var d2 = White(60, 40); var before = d2.ActiveLayer.S.Clone();
            var pv = new AdjustPreview(d2, AdjustKind.BrightnessContrast) { Synchronous = true };
            pv.Update(new AdjustParams { Brightness = -60 });
            Ok(P(d2, 3, 3) != 0xFFFFFFFF && pv.Runs == 1 && d2.History.UndoCount == 0, "live preview: the picture shows the change before OK (no undo step yet)");
            pv.Update(new AdjustParams { Brightness = -30 }); var at30 = P(d2, 3, 3);
            pv.Cancel(); Ok(d2.ActiveLayer.S.SameAs(before), "live preview: Cancel puts every pixel back");
            var pv2 = new AdjustPreview(d2, AdjustKind.BrightnessContrast) { Synchronous = true }; pv2.Update(new AdjustParams { Brightness = -30 }); pv2.Commit(new AdjustParams { Brightness = -30 });
            Ok(P(d2, 3, 3) == at30 && d2.History.UndoCount == 1, "live preview: OK keeps it as one undo step");
            d2.History.Undo(); Ok(d2.ActiveLayer.S.SameAs(before), "undo an adjustment");
            var big = White(1500, 1000); var pv3 = new AdjustPreview(big, AdjustKind.GaussianBlur);
            pv3.Update(new AdjustParams { Radius = 10 }); var sw = Stopwatch.StartNew(); bool uiFree = sw.ElapsedMilliseconds < 50;
            WaitFor(() => !pv3.Pending, 20000); pv3.Cancel();
            Ok(uiFree && pv3.Runs == 1, "live preview runs off the UI thread (Update returned at once; the blur took " + Ms(pv3.LastMs) + " on 1.5 MP)");
        }

        // ---------------- resize quality
        static void Resizing()
        {
            Func<double, double, double> low = (x, y) => 128 + 90 * Math.Sin(x * 0.021) * Math.Cos(y * 0.017);
            var src = Gen(800, 600, low);
            var refDown = Gen(200, 150, (x, y) => low(x * 4, y * 4));
            var bic = Adjust.Resize(src, 200, 150, Adjust.Resampling.Bicubic); var nn = Adjust.Resize(src, 200, 150, Adjust.Resampling.Nearest);
            double pb = Psnr(bic, refDown), pn = Psnr(nn, refDown);
            Ok(pb > 40, "bicubic downscale (4x) of a smooth picture vs the exact reference: " + pb.ToString("0.0") + " dB (nearest " + pn.ToString("0.0") + " dB)");
            var checker = new Surface(400, 400); for (int y = 0; y < 400; y++) for (int x = 0; x < 400; x++) checker[x, y] = ((x + y) & 1) == 0 ? 0xFF000000 : 0xFFFFFFFF;
            Func<Surface, double> sd = s => { var v = s.P.Select(c => (double)Px.R(c)).ToList(); var m = v.Average(); return Math.Sqrt(v.Sum(q => (q - m) * (q - m)) / v.Count); };
            var cb = Adjust.Resize(checker, 150, 150, Adjust.Resampling.Bicubic); var cn = Adjust.Resize(checker, 150, 150, Adjust.Resampling.Nearest);
            Ok(sd(cb) < 3 && Math.Abs(cb.P.Average(q => (double)Px.R(q)) - 127.5) < 3 && sd(cn) > 100, "no aliasing: a 1 px checkerboard shrinks to even grey (spread " + sd(cb).ToString("0.0") + ", nearest " + sd(cn).ToString("0") + ")");
            Func<double, double, double> mid = (x, y) => 128 + 90 * Math.Sin(x * 0.08) * Math.Cos(y * 0.07);
            var small = Gen(200, 150, (x, y) => mid(x * 4, y * 4)); var refUp = Gen(800, 600, mid);
            var ub = Adjust.Resize(small, 800, 600, Adjust.Resampling.Bicubic); var ul = Adjust.Resize(small, 800, 600, Adjust.Resampling.Bilinear); var un = Adjust.Resize(small, 800, 600, Adjust.Resampling.Nearest);
            double qb = Psnr(ub, refUp), ql = Psnr(ul, refUp), qn = Psnr(un, refUp);
            Ok(qb > 38 && qb > ql && ql > qn, "upscale 4x vs the exact reference: bicubic " + qb.ToString("0.0") + " dB > bilinear " + ql.ToString("0.0") + " > nearest " + qn.ToString("0.0"));
            report.Add("Resize quality (PSNR vs exact reference): down 4x bicubic " + pb.ToString("0.0") + " dB / nearest " + pn.ToString("0.0") + "; up 4x bicubic " + qb.ToString("0.0") + " / bilinear " + ql.ToString("0.0") + " / nearest " + qn.ToString("0.0"));
            Ok(Adjust.Resize(src, 800, 600, Adjust.Resampling.Bicubic).SameAs(src), "resize to the same size is exact");
            var solid = new Surface(37, 23); solid.Fill(0xFF336699); Ok(Adjust.Resize(solid, 101, 7, Adjust.Resampling.Bicubic).P.All(c => c == 0xFF336699), "a flat colour stays exactly that colour at any size");
            var dot = new Surface(40, 40); for (int y = 10; y < 30; y++) for (int x = 10; x < 30; x++) dot[x, y] = 0xFFFF0000;
            var rd = Adjust.Resize(dot, 23, 23, Adjust.Resampling.Bicubic);
            Ok(rd.P.All(c => Px.A(c) == 0 || (Px.R(c) == 255 && Px.G(c) == 0 && Px.B(c) == 0)), "resizing next to transparency: no dark fringe");
            var d = White(100, 60); d.ActiveLayer.S[3, 4] = 0xFF000000; var o = d.ActiveLayer.S.Clone();
            Adjust.ResizeImage(d, 50, 30, Adjust.Resampling.Bicubic); Ok(d.W == 50 && d.H == 30 && d.Comp.Length == 1500, "resize image");
            d.History.Undo(); Ok(d.W == 100 && d.ActiveLayer.S.SameAs(o), "resize image: undo is exact");
            var r = White(30, 20); r.ActiveLayer.S[1, 2] = 0xFF0000FF; var ro = r.ActiveLayer.S.Clone();
            Adjust.RotateImage(r, 1); Ok(r.W == 20 && r.H == 30 && r.ActiveLayer.S[17, 1] == 0xFF0000FF, "rotate 90 right moves (1, 2) to (17, 1)");
            Adjust.RotateImage(r, 1); Adjust.RotateImage(r, 1); Adjust.RotateImage(r, 1); Ok(r.ActiveLayer.S.SameAs(ro), "four quarter turns = the original");
            Adjust.FlipImage(r, true); Ok(r.ActiveLayer.S[28, 2] == 0xFF0000FF, "flip horizontal"); Adjust.FlipImage(r, true); Adjust.FlipImage(r, false); Adjust.FlipImage(r, false); Ok(r.ActiveLayer.S.SameAs(ro), "flips undo themselves");
            var cv = White(10, 10); cv.ActiveLayer.S[0, 0] = 0xFF00FF00;
            Adjust.CanvasSize(cv, 20, 16, 4); Ok(cv.W == 20 && cv.ActiveLayer.S[5, 3] == 0xFF00FF00 && Px.A(cv.ActiveLayer.S[0, 0]) == 0, "canvas size, centred anchor: picture in the middle, new space transparent");
            cv.History.Undo(); Adjust.CanvasSize(cv, 20, 16, 8); Ok(cv.ActiveLayer.S[10, 6] == 0xFF00FF00, "canvas size, bottom-right anchor");
            cv.History.Undo(); Adjust.CanvasSize(cv, 6, 6, 0); Ok(cv.W == 6 && cv.ActiveLayer.S[0, 0] == 0xFF00FF00, "canvas size smaller cuts the edges");
        }

        // ---------------- files
        static void Files()
        {
            var d = Document.New(64, 48, 0); var s = d.ActiveLayer.S; var rnd = new Random(7);
            for (int i = 0; i < s.P.Length; i++) s.P[i] = (uint)rnd.Next() | ((uint)rnd.Next(256) << 24);
            for (int i = 0; i < s.P.Length; i += 3) s.P[i] |= 0xFF000000;
            for (int i = 0; i < s.P.Length; i++) if (Px.A(s.P[i]) == 0) s.P[i] = 0;   // PNG keeps colour under alpha 0, but WIC may not: compare visible pixels
            d.RecomposeAll();
            var png = Path.Combine(Dir, "round trip.png"); ImageIO.Save(d, png, 90);
            var back = ImageIO.Open(png);
            Ok(back.W == 64 && back.ActiveLayer.S.P.SequenceEqual(s.P), "PNG round trip: every pixel exact, transparency included");
            Ok(!Directory.GetFiles(Dir, "*.hallow-tmp").Any(), "saving leaves no temp file behind");
            var opaque = Document.New(64, 48, 0); for (int i = 0; i < opaque.ActiveLayer.S.P.Length; i++) opaque.ActiveLayer.S.P[i] = (uint)rnd.Next() | 0xFF000000; opaque.RecomposeAll();
            foreach (var ext in new[] { ".bmp", ".tif" })
            {
                var f = Path.Combine(Dir, "rt" + ext); ImageIO.Save(opaque, f, 90); var b = ImageIO.Open(f);
                Ok(b.ActiveLayer.S.SameAs(opaque.ActiveLayer.S), ext.ToUpperInvariant().TrimStart('.') + " round trip: exact");
            }
            var tifA = Path.Combine(Dir, "alpha.tif"); ImageIO.Save(d, tifA, 90); var ta = ImageIO.Open(tifA);
            int tdiff = 0; for (int i = 0; i < s.P.Length; i++) if (Px.A(s.P[i]) == 255 && ta.ActiveLayer.S.P[i] != s.P[i]) tdiff++;
            Ok(tdiff == 0 && Enumerable.Range(0, s.P.Length).All(i => Math.Abs(Px.A(ta.ActiveLayer.S.P[i]) - Px.A(s.P[i])) <= 1), "TIFF keeps transparency");
            var grad = Document.FromSurface(Gen(256, 128, (x, y) => x), "g");
            var jpg = Path.Combine(Dir, "photo.jpg"); ImageIO.Save(grad, jpg, 92); var jb = ImageIO.Open(jpg);
            Ok(Psnr(jb.ActiveLayer.S, grad.ActiveLayer.S) > 38, "JPEG at quality 92: " + Psnr(jb.ActiveLayer.S, grad.ActiveLayer.S).ToString("0.0") + " dB");
            var jt = Document.New(8, 8, 0x00000000); var jpt = Path.Combine(Dir, "transparent.jpg"); ImageIO.Save(jt, jpt, 90);
            Ok(ImageIO.Open(jpt).ActiveLayer.S.P.All(c => Px.R(c) > 245 && Px.A(c) == 255), "JPEG / BMP put transparency on white");
            var gif = Path.Combine(Dir, "anim.gif"); ImageIO.Save(opaque, gif, 90); var gb = ImageIO.Open(gif);
            Ok(gb.W == 64 && gb.H == 48, "GIF saves and opens (palette, 256 colours)");
            // .hpaint
            var L = Document.New(40, 30, 0xFFFFFFFF); Adjust.AddLayer(L); L.ActiveLayer.Name = "Ünïcode ☆ layer"; L.ActiveLayer.Opacity = 128; L.ActiveLayer.Mode = BlendMode.Overlay;
            for (int i = 0; i < L.ActiveLayer.S.P.Length; i++) L.ActiveLayer.S.P[i] = (uint)rnd.Next() | 0xFF000000;
            Adjust.AddLayer(L); L.ActiveLayer.Name = "hidden"; L.ActiveLayer.Visible = false; L.ActiveLayer.S.Fill(0x80102030); L.Active = 1;
            var hp = Path.Combine(Dir, "layers.hpaint"); ImageIO.Save(L, hp, 90);
            var H = ImageIO.Open(hp);
            bool same = H.Layers.Count == 3 && H.W == 40 && H.H == 30 && H.Active == 1;
            for (int i = 0; same && i < 3; i++) same = H.Layers[i].Name == L.Layers[i].Name && H.Layers[i].Opacity == L.Layers[i].Opacity && H.Layers[i].Mode == L.Layers[i].Mode && H.Layers[i].Visible == L.Layers[i].Visible && H.Layers[i].S.SameAs(L.Layers[i].S);
            Ok(same, ".hpaint round trip: every layer's pixels, name, opacity, blend mode, visibility and the active layer");
            Ok(H.Comp.SequenceEqual(L.Comp), ".hpaint: the composite is identical after opening");
            using (var z = System.IO.Compression.ZipFile.OpenRead(hp)) Ok(z.GetEntry("hpaint.json") != null && z.GetEntry("preview.png") != null && z.GetEntry("layers/0.png") != null, ".hpaint is a zip: hpaint.json, layers/<n>.png, preview.png");
            var bad = Path.Combine(Dir, "broken.hpaint"); File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4, 5 });
            bool threw = false; try { ImageIO.Open(bad); } catch { threw = true; } Ok(threw, "a broken .hpaint is refused (no crash)");
            var nojson = Path.Combine(Dir, "nojson.hpaint");
            using (var fs = File.Create(nojson)) using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create)) z.CreateEntry("x.txt");
            threw = false; try { ImageIO.Open(nojson); } catch (InvalidDataException) { threw = true; } Ok(threw, "a zip without hpaint.json is refused");
            var huge = Path.Combine(Dir, "huge.hpaint");
            using (var fs = File.Create(huge)) using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create)) using (var w = new StreamWriter(z.CreateEntry("hpaint.json").Open())) w.Write("{\"format\":\"hpaint\",\"version\":1,\"width\":100000,\"height\":100000,\"layers\":[]}");
            threw = false; try { ImageIO.Open(huge); } catch (InvalidDataException) { threw = true; } Ok(threw, "an .hpaint claiming an impossible size is refused before anything is allocated");
            // .ico
            var icoSrc = Document.FromSurface(Gen(300, 200, (x, y) => x * 0.8), "i");
            var ico = Path.Combine(Dir, "app.ico"); ImageIO.Save(icoSrc, ico, 90);
            var bytes = File.ReadAllBytes(ico);
            Ok(bytes[0] == 0 && bytes[2] == 1 && bytes[4] == 7, ".ico header: type 1, 7 images");
            using (var f = File.OpenRead(ico))
            {
                var dec = new IconBitmapDecoder(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var sizes = dec.Frames.Select(x => x.PixelWidth).OrderBy(x => x).ToList();
                Ok(sizes.SequenceEqual(new[] { 16, 24, 32, 48, 64, 128, 256 }) && dec.Frames.All(x => x.PixelWidth == x.PixelHeight), "Windows reads every size: 16, 24, 32, 48, 64, 128, 256");
                var big = ImageIO.FromBitmap(dec.Frames.First(x => x.PixelWidth == 256));
                Ok(Px.A(big[128, 10]) == 0 && Px.A(big[128, 128]) == 255 && Math.Abs(Px.R(big[128, 128]) - 120) < 6, "the icon keeps the picture's shape (transparent bars above and below a wide picture)");
            }
            Ok(ImageIO.Open(ico).W == 256, "an .ico opens at its biggest size");
            Ok(ImageIO.CanOpen("a.PNG") && ImageIO.CanOpen("b.jpeg") && ImageIO.CanOpen("c.hpaint") && !ImageIO.CanOpen("d.txt"), "which files open");
        }
        static void ClipboardFake()
        {
            var c = new Controller(true);
            var d = White(50, 40); d.ActiveLayer.S[12, 12] = 0xFF00FF00;
            var w = new MainWindow(c, d);
            d.Sel = Selection.Rect(50, 40, new PxRect(10, 10, 5, 5));
            w.Copy(false);
            var got = ImageIO.FromBitmap(clip.Image);
            Ok(clip.Writes == 1 && got.W == 5 && got.H == 5 && got[2, 2] == 0xFF00FF00, "copy: the selection's pixels go to the (fake) clipboard, cropped");
            w.Paste();
            Ok(d.Layers.Count == 2 && d.ActiveLayer.Name == "Pasted" && d.ActiveLayer.S[2, 2] == 0xFF00FF00 && d.Sel != null && d.Sel.Bounds.W == 5, "paste: a new layer at the top-left, selected (ready to move)");
            var nd = c.PasteNewDocument(); Ok(nd != null && nd.W == 5 && nd.H == 5, "paste into new image: a picture the size of the clipboard's");
            d.Sel = null; w.Cut(); Ok(d.ActiveLayer.S.P.All(x => x == 0) && ImageIO.FromBitmap(clip.Image).W == 50, "cut with nothing selected: the whole layer");
            clip.Image = null; w.Paste(); Ok(d.Layers.Count == 2, "paste with an empty clipboard does nothing");
            var big = Document.FromSurface(new Surface(80, 60), "x"); MainWindow.PasteAsLayer(d, big.Layers[0].S, true);
            Ok(d.W == 80 && d.H == 60, "pasting something bigger can grow the canvas");
        }
        static void UiSmoke()
        {
            var c = new Controller(true);
            var w = c.NewWindow(Snaps.Demo());
            Ok(!w.IsVisible && c.Windows.Count == 1, "test windows are never shown");
            int errors = 0;
            foreach (var t in ToolInfo.All) { try { w.SelectTool(t.Id); } catch { errors++; } }
            Ok(errors == 0 && w.T.Tool == "pixelate", "every tool selects and builds its options");
            foreach (var m in MainWindow.MenuNames) { try { if (w.Menu(m).Items.Count == 0) errors++; } catch { errors++; } }
            Ok(errors == 0, "every menu builds");
            Ok(Icons.Names.Count() >= 70 && ToolInfo.All.All(t => Icons.Has(t.Icon)), "every tool has an icon");
            Look.IsLight = true; Program.LoadTheme(Application.Current); w.BuildUi(); Look.IsLight = false; Program.LoadTheme(Application.Current); w.BuildUi();
            Ok(true, "the window rebuilds in light and dark");
            var x = ""; using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowPaint.Theme.xaml")) using (var r = new StreamReader(s)) x = r.ReadToEnd();
            var dark = Accent.Themed(x); Ok(!dark.Contains("#F590B8") && !dark.Contains("#F590B9") && dark.Contains(Accent.Own), "Theme.xaml: the family tokens are swapped for Paint's amber");
            var keys = new MainWindow(c, White(10, 10));
            Ok(keys.Title.Contains("Hallow Paint"), "window title");
        }

        // every tool driven through the canvas's own pointer path (what the mouse and pen call)
        static void ToolsThroughCanvas()
        {
            var c = new Controller(true); var d = White(200, 150); var w = c.NewWindow(d); var h = w.Host;
            var L = System.Windows.Input.MouseButton.Left; var R = System.Windows.Input.MouseButton.Right; var none = System.Windows.Input.ModifierKeys.None;
            Action<string, Point, Point> drag = (tool, a, b) => { w.SelectTool(tool); h.PointerDown(L, a, 1, none); h.PointerMove(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), 1, none); h.PointerMove(b, 1, none); h.PointerUp(L); };
            w.T.Primary = 0xFFFF0000; w.T.Secondary = 0xFF0000FF;
            drag("rect-select", new Point(10, 10), new Point(50, 40));
            Ok(d.Sel != null && d.Sel.Bounds.X == 10 && d.Sel.Bounds.W == 40 && d.Sel.Bounds.H == 30, "canvas: rectangle select by dragging");
            w.SelectTool("ellipse-select"); h.PointerDown(L, new Point(100, 100), 1, System.Windows.Input.ModifierKeys.Control); h.PointerMove(new Point(140, 140), 1, System.Windows.Input.ModifierKeys.Control); h.PointerUp(L);
            Ok(d.Sel.Bounds.Right == 140 && d.Sel.Bounds.X == 10 && !d.Sel.IsRect, "canvas: Ctrl+drag adds an ellipse to the selection");
            w.SelectTool("lasso"); h.PointerDown(L, new Point(150, 10), 1, none); foreach (var p in new[] { new Point(190, 10), new Point(190, 50), new Point(150, 50) }) h.PointerMove(p, 1, none); h.PointerUp(L);
            Ok(d.Sel.Bounds.X == 150 && d.Sel.Bounds.W == 40, "canvas: lasso replaces the selection");
            w.SelectTool("wand"); h.PointerDown(L, new Point(5, 5), 1, none);
            Ok(d.Sel != null && d.Sel.Bounds.W == 200, "canvas: magic wand click selects the white");
            d.SetSelection(null, "Deselect");
            int steps = d.History.UndoCount; uint usedColor = 0; h.ColorUsed += x => usedColor = x;
            drag("brush", new Point(20, 80), new Point(80, 80));
            Ok(P(d, 50, 80) == 0xFFFF0000 && d.History.UndoCount == steps + 1 && usedColor == 0xFFFF0000, "canvas: brush drag paints the primary colour, one undo step, recent colour noted");
            w.SelectTool("brush"); h.PointerDown(R, new Point(20, 100), 1, none); h.PointerMove(new Point(60, 100), 1, none); h.PointerUp(R);
            Ok(P(d, 40, 100) == 0xFF0000FF, "canvas: the right button paints the secondary colour");
            drag("pencil", new Point(100.4, 20.7), new Point(110.2, 20.1));
            Ok(P(d, 100, 20) == 0xFFFF0000 && P(d, 110, 20) == 0xFFFF0000 && P(d, 105, 20) == 0xFFFF0000, "canvas: pencil");
            drag("eraser", new Point(30, 80), new Point(40, 80));
            Ok(Px.A(P(d, 35, 80)) == 0, "canvas: eraser");
            w.SelectTool("fill"); h.PointerDown(L, new Point(190, 140), 1, none);
            Ok(P(d, 190, 140) == 0xFFFF0000, "canvas: fill click");
            var d2 = White(200, 150); w.SetDoc(d2); d = d2;
            drag("line", new Point(10.3, 10.6), new Point(60.2, 10.9));
            Ok(P(d, 35, 10) == 0xFFFF0000, "canvas: line (snapped to pixel centres)");
            drag("arrow", new Point(10, 40), new Point(90, 40));
            Ok(P(d, 85, 40) == 0xFFFF0000, "canvas: arrow");
            w.T.ShapeStyle = Ops.ShapeStyle.Fill; drag("rect", new Point(100, 10), new Point(130, 30));
            Ok(P(d, 115, 20) == 0xFFFF0000 && P(d, 131, 20) == 0xFFFFFFFF, "canvas: filled rectangle");
            drag("ellipse", new Point(140, 10), new Point(180, 50));
            Ok(P(d, 160, 30) == 0xFFFF0000 && P(d, 141, 11) == 0xFFFFFFFF, "canvas: ellipse");
            w.SelectTool("text"); h.PointerDown(L, new Point(20, 90), 1, none);
            Ok(h.TextEditor != null, "canvas: text tool opens a text box where you click");
            h.TextEditor.Text = "Hi"; w.T.Text.Size = 40; h.StyleText(); int before = d.History.UndoCount;
            h.PointerDown(L, new Point(150, 140), 1, none);
            Ok(h.TextEditor == null && d.History.UndoCount == before + 1 && Enumerable.Range(20, 40).Any(x => P(d, x, 110) != 0xFFFFFFFF), "canvas: clicking elsewhere commits the text into the layer");
            w.SelectTool("text"); h.PointerDown(L, new Point(20, 20), 1, none); h.TextEditor.Text = "gone"; h.CancelText();
            Ok(h.TextEditor == null && d.History.UndoCount == before + 1, "canvas: Esc cancels the text (nothing added)");
            d.Active = 0;   // v1.5: the text went onto a layer of its own (now picked) - the picker samples the painted layer
            w.SelectTool("picker"); h.PointerDown(R, new Point(115, 20), 1, none); h.PointerUp(R);
            Ok(w.T.Secondary == 0xFFFF0000, "canvas: colour picker (right click = secondary)");
            w.T.Secondary = 0xFF0000FF;
            var d3 = White(200, 150); w.SetDoc(d3); d = d3; for (int y = 0; y < 150; y++) for (int x = 0; x < 50; x++) d.ActiveLayer.S[x, y] = Px.Rgb(x * 5, y, 9);
            w.SelectTool("clone"); h.PointerDown(L, new Point(25, 75), 1, System.Windows.Input.ModifierKeys.Alt);
            Ok(h.CloneSource.HasValue, "canvas: Alt+click picks the clone source");
            w.T.Brush.Hardness = 1; w.T.Brush.Opacity = 1; w.T.Brush.Size = 12;
            drag("clone", new Point(125, 75), new Point(127, 75));
            Ok(P(d, 125, 75) == d.ActiveLayer.S[25, 75], "canvas: clone stamp paints from the source");
            var bl = P(d, 10, 10); drag("blur", new Point(10, 10), new Point(12, 10)); drag("pixelate", new Point(40, 120), new Point(42, 120));
            Ok(d.History.UndoCount >= 3, "canvas: blur and pixelate brushes make undo steps");
            d.SetSelection(Selection.Rect(200, 150, new PxRect(0, 0, 10, 10)), "s");
            drag("move", new Point(5, 5), new Point(25, 15));
            Ok(d.Sel.Bounds.X == 20 && d.Sel.Bounds.Y == 10, "canvas: move tool drags the selection and its pixels");
            Ok(!h.Busy, "canvas: no drag left running");
            w.SelectTool("brush"); h.PointerDown(L, new Point(1, 1), 1, none); w.SelectTool("pencil");
            Ok(w.T.Tool == "brush", "canvas: the tool can't change in the middle of a stroke"); h.PointerUp(L);
        }
        // ---------------- 8K performance
        static void Performance8K()
        {
            const int W = 7680, H = 4320;
            var sw = Stopwatch.StartNew();
            var bg = new Surface(W, H);
            System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) bg.P[y * W + x] = Px.Rgb(x * 255 / W, y * 255 / H, 128); });
            var d = Document.FromSurface(bg, "Background"); Adjust.AddLayer(d); d.History.Clear();
            double create = sw.Elapsed.TotalMilliseconds;
            var times = new List<double>();
            for (int i = 0; i < 5; i++) { sw.Restart(); d.RecomposeAll(); times.Add(sw.Elapsed.TotalMilliseconds); }
            double comp = Median(times);
            var view = new CanvasView { Width = 1600, Height = 900 };
            var host = new Border { Child = view }; host.Measure(new Size(1600, 900)); host.Arrange(new Rect(0, 0, 1600, 900)); host.UpdateLayout();
            view.SetDoc(d); view.Fit();
            var rfit = new List<double>(); for (int i = 0; i < 5; i++) { view.RenderAll(); rfit.Add(view.LastRenderMs); }
            view.ZoomAt(1, new Point(800, 450)); var r100 = new List<double>(); for (int i = 0; i < 5; i++) { view.RenderAll(); r100.Add(view.LastRenderMs); }
            view.ZoomAt(16, new Point(800, 450)); var r1600 = new List<double>(); for (int i = 0; i < 5; i++) { view.RenderAll(); r1600.Add(view.LastRenderMs); }
            view.Fit();
            Ok(view.ViewW == 1600 && Median(rfit) < 60, "8K: one full redraw of a 1600 x 900 view at fit zoom takes " + Ms(Median(rfit)));
            // stroke latency: one mouse move = the dabs + recomposite of the dirty rectangle + redraw of that part of the view
            Func<double, double, List<double>> stroke = (size, step) =>
            {
                var lat = new List<double>();
                var st = new Stroke(d, StrokeKind.Brush, new BrushSettings { Size = size, Hardness = 0.75, Opacity = 0.8 }, 0xFFE0303A);
                var t = Stopwatch.StartNew(); d.Touch(st.Begin(new Point(1000, 2000), 1)); lat.Add(t.Elapsed.TotalMilliseconds);
                for (int i = 1; i <= 240; i++)
                {
                    var p = new Point(1000 + i * step, 2000 + Math.Sin(i / 12.0) * 600);
                    t.Restart(); var r = st.MoveTo(p, 1); d.Touch(r); lat.Add(t.Elapsed.TotalMilliseconds);
                }
                t.Restart(); st.End("Brush"); lat.Add(-t.Elapsed.TotalMilliseconds);
                return lat;
            };
            var small = stroke(40, 6); double endSmall = -small.Last(); small.RemoveAt(small.Count - 1);
            var bigb = stroke(300, 10); double endBig = -bigb.Last(); bigb.RemoveAt(bigb.Count - 1);
            Ok(P95(small) < 16, "8K: brush (40 px) latency per mouse move median " + Ms(Median(small)) + ", p95 " + Ms(P95(small)) + " (under one 60 Hz frame)");
            Ok(P95(bigb) < 33, "8K: big brush (300 px) latency per move median " + Ms(Median(bigb)) + ", p95 " + Ms(P95(bigb)));
            sw.Restart(); d.History.Undo(); double undo = sw.Elapsed.TotalMilliseconds;
            Ok(undo < 200, "8K: undo of a long stroke " + Ms(undo));
            sw.Restart(); Ops.Fill(d, 10, 10, 0xFF00FF00, 0, true, false); double fill = sw.Elapsed.TotalMilliseconds;   // the empty top layer: 33 MP fill
            sw.Restart(); var blurred = Adjust.Run(AdjustKind.GaussianBlur, new AdjustParams { Radius = 8 }, d.Layers[0].S, d.Bounds, CancellationToken.None); double blur = sw.Elapsed.TotalMilliseconds;
            sw.Restart(); var half = Adjust.Resize(d.Layers[0].S, 3840, 2160, Adjust.Resampling.Bicubic); double rs = sw.Elapsed.TotalMilliseconds;
            sw.Restart(); var wand = Ops.Wand(d, 5, 5, 10, true, false); double wt = sw.Elapsed.TotalMilliseconds;
            long ws = Process.GetCurrentProcess().WorkingSet64;
            report.Add("8K (7680 x 4320, 2 layers) on this PC (" + Environment.ProcessorCount + " threads):");
            report.Add("  generate " + Ms(create) + ", full composite " + Ms(comp));
            report.Add("  view redraw 1600 x 900: fit " + Ms(Median(rfit)) + ", 100% " + Ms(Median(r100)) + ", 1600% + grid " + Ms(Median(r1600)));
            report.Add("  brush 40 px per move: median " + Ms(Median(small)) + " / p95 " + Ms(P95(small)) + " / max " + Ms(small.Max()) + "; stroke end (undo patch) " + Ms(endSmall));
            report.Add("  brush 300 px per move: median " + Ms(Median(bigb)) + " / p95 " + Ms(P95(bigb)) + " / max " + Ms(bigb.Max()) + "; stroke end " + Ms(endBig));
            report.Add("  undo stroke " + Ms(undo) + ", fill 33 MP " + Ms(fill) + ", magic wand " + Ms(wt) + ", Gaussian blur r8 " + Ms(blur) + ", bicubic resize to 4K " + Ms(rs));
            report.Add("  working set " + Sizes.Mb(ws));
            Ok(blurred.Length == W * H && half.W == 3840 && wand != null, "8K: blur, resize and wand complete");
        }

        // ---------------- the family pipe and status.json: counts only
        static string Send(string line)
        {
            string r = null; var t = new Thread(() => r = Family.Send("Paint", line, 15000)) { IsBackground = true }; t.Start();
            WaitFor(() => !t.IsAlive, 20000); return r;
        }
        static void PipeAndStatus()
        {
            var c = new Controller(true);
            var secret = Path.Combine(Dir, "Secret Holiday Photo.png"); ImageIO.Save(White(30, 20), secret, 90);
            c.OpenFile(secret, null);
            Family.Serve("Paint", c.Command);
            string ping = null; WaitFor(() => (ping = Send("ping")) != null, 8000);
            Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Paint\"") && ping.Contains("\"version\":\"" + Program.Version + "\""), "pipe: ping");
            var st = Send("status");
            Ok(st != null && st.StartsWith("ok ") && st.Contains("\"windows\":1") && st.Contains("\"layers\":1") && st.Contains("\"unsaved\":0"), "pipe: status counts (" + (st ?? "null").Substring(0, Math.Min(80, (st ?? "null").Length)) + "...)");
            var other = Path.Combine(Dir, "second.png"); ImageIO.Save(White(10, 10), other, 90);
            var op = Send("open " + other);
            Ok(op == "ok" && c.Windows.Count == 1 && c.Windows[0].TabCount == 2 && c.Windows[0].Doc.Path == other, "pipe: open <file> opens it as a new tab in the window (1.4)");
            Ok(Send("open " + Path.Combine(Dir, "missing.png")).StartsWith("error"), "pipe: a missing file is an error");
            Ok(Send("open C:\\Windows\\win.ini").StartsWith("error"), "pipe (test mode): a file outside the test folder is refused");
            var menu = Send("menu"); Ok(menu != null && menu.Contains("\"paste-new\"") && menu.Contains("\"items\""), "pipe: menu");
            Ok(Send("invoke nope").StartsWith("error"), "pipe: unknown menu item");
            Ok(Send("frobnicate") == "error unknown command", "pipe: unknown command");
            var p = new Ops.PencilStroke(c.Windows[0].Doc, 0xFF000000); p.To(1, 1); p.End();
            st = Send("status"); Ok(st.Contains("\"unsaved\":1") && st.Contains("\"undoSteps\":1"), "status: unsaved pictures and undo steps are counted");
            c.WriteStatusNow(); var file = File.ReadAllText(Path.Combine(Dir, "status.json"));
            var all = ping + st + menu + file;
            Ok(!all.Contains("Secret") && !all.Contains("Holiday") && !all.Contains(":\\\\") && !all.Contains(":\\") && !all.Contains(".png") && !all.Contains(Environment.UserName + "\\"), "pipe and status.json carry no file name, folder or path");
            Ok(file.Contains("\"app\":\"Paint\"") && file.Contains("\"images\":2"), "status.json is written to the data folder with counts");
            // recovery: unsaved pictures survive a "quit" from the family
            int saved = c.SaveRecovery();
            var c2 = new Controller(true); int back = c2.LoadRecovery();
            Ok(saved == 1 && back == 1 && c2.Windows[0].Doc.Dirty && c2.Windows[0].Doc.ActiveLayer.S[1, 1] == 0xFF000000 && c2.Windows[0].Doc.Name.StartsWith("Recovered"), "quit keeps unsaved pictures (recovery\\) and the next start opens them again");
            Ok(!Directory.GetFiles(Paths.Recovery).Any(), "recovery files are removed once reopened");
            var args = Program.Files(new[] { "--edit", "\"" + secret + "\"", "--something" });
            Ok(args.Count == 1 && args[0] == secret, "command line: HallowPaint.exe [--edit] <picture> (Hallow Capture's \"Edit in Hallow Paint\")");
            Family.Stopping = true;
        }
        static void CrashAndManifest()
        {
            var e = new FileNotFoundException("Could not find file 'C:\\Users\\someone\\Pictures\\Secret Holiday.png'.", new IOException("\\\\server\\share\\x.hpaint is locked", new IOException("Access to raw.jpg was denied")));
            var r = Crash.Report(e, "test", DateTime.Now);
            Ok(!r.Contains("someone") && !r.Contains("Secret") && !r.Contains("server") && !r.Contains("raw.jpg") && r.Contains("<path>") && r.Contains("<file>"), "crash reports: paths and picture file names are scrubbed");
            var exe = typeof(Program).Assembly.Location; var bytes = File.ReadAllBytes(exe);
            var text = System.Text.Encoding.UTF8.GetString(bytes);
            Ok(text.Contains("PerMonitorV2") && text.Contains("asInvoker"), "the exe embeds the per-monitor DPI v2 manifest (and never asks for admin)");
            var s = new PaintSettings { BrushSize = 99999, Tolerance = -5, Primary = "nope", Look = "weird", UndoMemoryMB = -1 }; s.Fix();
            Ok(s.BrushSize == 1000 && s.Tolerance == 0 && s.Primary == "#000000" && s.Look == "follow" && s.UndoMemoryMB == 0, "settings are clamped to sane values");
            Ok(new PaintSettings().UndoCapBytes >= (512L << 20) && new PaintSettings().UndoCapBytes <= (4L << 30), "automatic undo memory: between 512 MB and 4 GB");
        }

        // ---------------- cleanup: file by file, then the (now empty) folders, deepest first - never a recursive delete
        static void Cleanup()
        {
            try
            {
                var full = Path.GetFullPath(Dir);
                if (!full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(full).StartsWith("HallowPaintTest")) return;
                foreach (var f in Directory.GetFiles(full, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch { }
                foreach (var d in Directory.GetDirectories(full, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length)) try { Directory.Delete(d, false); } catch { }
                Directory.Delete(full, false);
            }
            catch { }
            Ok(!Directory.Exists(Dir), "the test folder is gone");
        }
    }

    static class SurfaceExt
    {
        public static Surface Apply(this Surface s, Action<Surface> a) { a(s); return s; }
    }
}
