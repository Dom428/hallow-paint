// Hallow Paint - "--snap <folder>": the windows drawn to PNGs in dark and light without showing them, from a generated picture only
// (no file is opened or saved, no pipe, no settings written, a fake clipboard). Main window with layers, every tool's options, the
// adjustment dialogs, resize / canvas size / new image / colour / layer dialogs, settings pages and a zoomed-in pixel grid.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace HallowPaint
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = new Controller(true);
                var doc = Demo();
                var w = new MainWindow(c, doc);
                // main window: layers, a selection, brush
                w.SelectTool("brush");
                Snap.Save(w, Path.Combine(dir, "main-" + look + ".png"), 1360, 860);
                Snap.Save(w, Path.Combine(dir, "main-narrow-" + look + ".png"), 1024, 700);
                // every tool's options bar (narrow window, where clipping would show first)
                foreach (var t in ToolInfo.All)
                {
                    w.SelectTool(t.Id);
                    Snap.Save(w, Path.Combine(dir, "tool-" + t.Id + "-" + look + ".png"), 1100, 640);
                }
                w.SelectTool("brush");
                // rulers + pixel grid at 1600%
                c.S.Rulers = true; w.BuildUi(); w.SetDoc(doc);
                Snap.Save(w, Path.Combine(dir, "rulers-" + look + ".png"), 1360, 860);
                w.Host.View.ZoomAt(16, w.Host.View.ToDip(new Point(160, 150)));
                Snap.Save(w, Path.Combine(dir, "pixelgrid-" + look + ".png"), 1360, 860);
                c.S.Rulers = false; w.BuildUi(); w.SetDoc(doc);
                // dialogs
                foreach (var k in new[] { AdjustKind.BrightnessContrast, AdjustKind.HueSaturation, AdjustKind.Levels, AdjustKind.Curves, AdjustKind.Sharpen, AdjustKind.GaussianBlur })
                {
                    var dlg = new AdjustDialog(w, k);
                    if (k == AdjustKind.Curves) { dlg.P.Curve.Insert(1, new[] { 70, 50 }); dlg.P.Curve.Insert(2, new[] { 180, 205 }); dlg.Body.Children.OfType<CurveEditor>().First().Redraw(); }
                    Snap.Save(dlg, Path.Combine(dir, "adjust-" + k.ToString().ToLowerInvariant() + "-" + look + ".png"), dlg.Width, 0);
                    dlg.Preview.Cancel();
                }
                var rd = new ResizeDialog(w); Snap.Save(rd, Path.Combine(dir, "resize-" + look + ".png"), rd.Width, 0);
                var cd = new CanvasSizeDialog(w); Snap.Save(cd, Path.Combine(dir, "canvas-size-" + look + ".png"), cd.Width, 0);
                var nd = new NewImageDialog(w, 1920, 1080, 0xFFFFFFFF); Snap.Save(nd, Path.Combine(dir, "new-image-" + look + ".png"), nd.Width, 0);
                var col = new ColorDialog(w, 0xC0FFB45E, "Primary colour"); Snap.Save(col, Path.Combine(dir, "colour-" + look + ".png"), col.Width, 0);
                var ld = new LayerDialog(w, doc.Layers[2]); Snap.Save(ld, Path.Combine(dir, "layer-props-" + look + ".png"), ld.Width, 0);
                foreach (var sec in new[] { "general", "keys", "about" })
                {
                    var sw = new SettingsWindow(c, sec); Snap.Save(sw, Path.Combine(dir, "settings-" + sec + "-" + look + ".png"), 760, sec == "keys" ? 0 : 600);
                }
            }
        }

        // a made-up picture with four layers: a sky gradient, hills, shapes (multiply), a glow (screen, 70%), text; an ellipse selected
        public static Document Demo()
        {
            int W = 1280, H = 800;
            var bg = new Surface(W, H);
            for (int y = 0; y < H; y++)
            {
                double t = y / (double)H;
                uint c = Px.Rgb((int)(40 + 150 * t), (int)(30 + 80 * t), (int)(90 + 40 * (1 - t)));
                for (int x = 0; x < W; x++) bg.P[y * W + x] = c;
            }
            for (int x = 0; x < W; x++)
            {
                int top = (int)(H * 0.62 + Math.Sin(x / 140.0) * 40 + Math.Sin(x / 47.0) * 12);
                for (int y = Math.Max(0, top); y < H; y++) bg.P[y * W + x] = Px.Rgb(28, 22 + (y - top) / 8, 44);
            }
            var d = Document.FromSurface(bg, "Background");
            Adjust.AddLayer(d); d.ActiveLayer.Name = "Shapes";
            Ops.Shape(d, true, new PxRect(860, 120, 220, 220), Ops.ShapeStyle.Fill, 1, 0xFFFFD27A, 0, true);
            Ops.Shape(d, false, new PxRect(140, 420, 300, 180), Ops.ShapeStyle.Both, 10, 0xFFF590B8, 0xFF7CC8F8, true);
            Ops.Arrow(d, new Point(520, 560), new Point(760, 430), 12, 0xFFFFFFFF, true);
            Adjust.AddLayer(d); d.ActiveLayer.Name = "Glow";
            var b = new BrushSettings { Size = 260, Hardness = 0, Opacity = 0.8 };
            var st = new Stroke(d, StrokeKind.Brush, b, 0xFFFFB45E); st.Begin(new Point(970, 230), 1); st.End("Brush");
            d.ActiveLayer.Mode = BlendMode.Screen; d.ActiveLayer.Opacity = 178;
            Adjust.AddLayer(d); d.ActiveLayer.Name = "Title";
            Ops.Text(d, new Point(140, 120), "Hallow Paint", new Ops.TextStyle { Font = "Segoe UI", Size = 96, Bold = true, Color = 0xFFFFFFFF });
            d.Active = 1;
            d.Sel = Selection.Ellipse(W, H, new PxRect(820, 80, 300, 300));
            d.RecomposeAll(); d.History.Clear();
            return d;
        }
    }
}
