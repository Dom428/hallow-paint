// Hallow Paint - "--snap <folder>": the windows drawn to PNGs in dark and light without showing them, from a generated picture only
// (no file is opened or saved, no pipe, no settings written, a fake clipboard). Main window with layers, every tool's options, the
// adjustment dialogs, resize / canvas size / new image / colour / layer dialogs, settings pages and a zoomed-in pixel grid; v1.2:
// free transform, the history panel, the selection / colour range / fade dialogs, the brush's "..." panel, the narrowest window.
// v1.6: a sheet of all blend modes, the effects on a picture and their windows. v1.7: a layer mask being painted, levels / curves for one channel.
// v1.4: tabs, the start page (with made-up recent pictures, and empty), the print dialog.
using System;
using System.Collections.Generic;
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
                // 1.3.1: the whole About page (with "What powers Hallow Paint"), normal and narrow
                var sa = new SettingsWindow(c, "about"); Snap.Save(sa, Path.Combine(dir, "settings-about-full-" + look + ".png"), 760, 0);
                var sn = new SettingsWindow(c, "about"); Snap.Save(sn, Path.Combine(dir, "settings-about-narrow-" + look + ".png"), 560, 0);
                New12(c, dir, look);
                New14(c, dir, look);
                New15(c, dir, look);
                New16(c, dir, look);
                New17(c, dir, look);
            }
        }

        // v1.2 / 1.3 screens: free transform, the history panel (with a feathered selection and a gradient), the selection dialogs,
        // Fade, the brush's "..." panel
        static void New12(Controller c, string dir, string look)
        {
            // free transform: the ellipse selection on "Shapes", scaled, turned and moved, handles showing
            var w = new MainWindow(c, Demo()); w.SelectTool("move");
            w.Host.StartTransform(false);
            var x = w.Host.Transform; x.Sx = 1.25; x.Sy = 1.1; x.Angle = 15 * Math.PI / 180; x.Cx -= 120; x.Cy += 60; w.Host.SetTransform(null, null, 15);
            Snap.Save(w, Path.Combine(dir, "transform-" + look + ".png"), 1360, 860);
            Snap.Save(w, Path.Combine(dir, "transform-narrow-" + look + ".png"), 900, 640);
            w.Host.CancelTransform();
            // history: a few steps (the last one undone), a feathered ellipse selected
            var d = Demo(); d.Sel = null; var h = new MainWindow(c, d);
            Adjust.AddLayer(d); d.ActiveLayer.Name = "Sky glow";
            Ops.Gradient(d, new Point(0, 0), new Point(0, 520), false, 0xC0FFB45E, 0x00FFB45E, 1);
            var st = new Stroke(d, StrokeKind.Brush, new BrushSettings { Size = 40, Hardness = 0.5, Spacing = 0.3, Scatter = 0.4 }, 0xFF7CC8F8);
            st.Begin(new Point(200, 300), 1); for (int i = 1; i <= 30; i++) st.MoveTo(new Point(200 + i * 12, 300 + Math.Sin(i / 3.0) * 40), 1); st.End("Brush"); d.TouchAll();
            d.SetSelection(Selection.Ellipse(d.W, d.H, new PxRect(700, 360, 320, 260), true), "Ellipse select");
            d.SetSelection(SelectOps.Feather(d.Sel, 24), "Feather selection");
            Adjust.Apply(d, AdjustKind.Invert, new AdjustParams());
            d.History.Undo();
            h.ShowSideTab(true);
            Snap.Save(h, Path.Combine(dir, "history-" + look + ".png"), 1360, 860);
            Snap.Save(h, Path.Combine(dir, "history-narrow-" + look + ".png"), 900, 640);
            // dialogs (fixed widths)
            var fa = new SelectAmountDialog(h, "Feather"); Snap.Save(fa, Path.Combine(dir, "select-feather-" + look + ".png"), fa.Width, 0); fa.Close();
            var gr = new SelectAmountDialog(h, "Grow"); Snap.Save(gr, Path.Combine(dir, "select-grow-" + look + ".png"), gr.Width, 0); gr.Close();
            var cr = new ColorRangeDialog(h); cr.Color = 0xFF7CC8F8; cr.Preview(); Snap.Save(cr,Path.Combine(dir, "colour-range-" + look + ".png"), cr.Width, 0); cr.Close();
            d.History.Redo();
            var fd = new FadeDialog(h); Snap.Save(fd, Path.Combine(dir, "fade-" + look + ".png"), fd.Width, 0); fd.Close();
            h.ShowSideTab(false);
            // the brush's "..." panel, on its own
            h.SelectTool("brush");
            var pw = new Window(); Ui.Prepare(pw); pw.Content = new System.Windows.Controls.Border { Padding = new Thickness(16), Child = h.BrushMorePanel() };
            Snap.Save(pw, Path.Combine(dir, "brush-more-" + look + ".png"), 360, 0);
            // the new tools' option bars at the smallest window width
            foreach (var t in new[] { "gradient", "recolor", "smudge", "lasso", "move" })
            {
                h.SelectTool(t); Snap.Save(h, Path.Combine(dir, "narrowest-" + t + "-" + look + ".png"), 820, 560);
            }
        }


        // v1.4: tabs (three pictures, one unsaved), the start page (made-up recent pictures - nothing is read from disk), its empty
        // state, the print dialog (fit and actual size)
        static void New14(Controller c, string dir, string look)
        {
            var w = new MainWindow(c, null);
            var d1 = Demo(); d1.Path = @"C:\Pictures\Sunset hills.hpaint";
            var d2 = Document.FromSurface(Gradient(1600, 1000, 0xFF3B82F6, 0xFF9BE15D), "Background"); d2.Path = @"C:\Pictures\Screenshot 2026-12-20 213455.png";
            var d3 = Document.FromSurface(Gradient(900, 900, 0xFFF590B8, 0xFFFFB45E), "Background"); d3.Untitled = "Untitled 2";
            w.AddTab(d1); w.AddTab(d2); w.AddTab(d3);
            var p = new Ops.PencilStroke(d3, 0xFF000000); p.To(3, 3); p.End();
            w.SelectTab(0); w.SelectTool("brush");
            Snap.Save(w, Path.Combine(dir, "tabs-" + look + ".png"), 1360, 860);
            Snap.Save(w, Path.Combine(dir, "tabs-narrow-" + look + ".png"), 900, 640);
            // the start page with recent pictures
            var thumbs = new[] { ThumbCache.Fit(d1.Flatten(), ThumbCache.MaxW, ThumbCache.MaxH), ThumbCache.Fit(d2.Flatten(), ThumbCache.MaxW, ThumbCache.MaxH), ThumbCache.Fit(d3.Flatten(), ThumbCache.MaxW, ThumbCache.MaxH),
                ThumbCache.Fit(Gradient(600, 1100, 0xFF1E3A8A, 0xFF4FD1E0), ThumbCache.MaxW, ThumbCache.MaxH), ThumbCache.Fit(Gradient(2000, 600, 0xFF7C4DFF, 0xFFF1C27D), ThumbCache.MaxW, ThumbCache.MaxH) };
            var names = new[] { "Sunset hills.hpaint|Layers  -  changed just now", "Screenshot 2026-12-20 213455.png|PNG  -  changed 2 days ago", "Avatar round.png|PNG  -  changed yesterday",
                "Phone wallpaper.heic|HEIC  -  changed 5 days ago", "Banner with a very long file name for the channel header.webp|WEBP  -  changed 14 Dec" };
            w.StartEntries = new System.Collections.Generic.List<StartEntry>();
            for (int i = 0; i < names.Length; i++) { var nm = names[i].Split('|'); w.StartEntries.Add(new StartEntry { Name = nm[0], Info = nm[1], Thumb = ImageIO.ToBitmap(thumbs[i]) }); }
            w.ShowStart();
            Snap.Save(w, Path.Combine(dir, "start-" + look + ".png"), 1360, 860);
            Snap.Save(w, Path.Combine(dir, "start-narrow-" + look + ".png"), 900, 640);
            // a first start: no pictures open, nothing recent
            var e = new MainWindow(c, null); e.StartEntries = new System.Collections.Generic.List<StartEntry>(); e.BuildStart();
            Snap.Save(e, Path.Combine(dir, "start-empty-" + look + ".png"), 1360, 860);
            // print
            w.SelectTab(1);
            var pd = new PrintSetupDialog(w); Snap.Save(pd, Path.Combine(dir, "print-fit-" + look + ".png"), pd.Width, 0);
            var big = Document.FromSurface(Gradient(4000, 1500, 0xFF2FB86B, 0xFF1E8E8E), "Background"); w.AddTab(big);
            var pa = new PrintSetupDialog(w); pa.Fit = false; pa.RefreshPreview(); Snap.Save(pa, Path.Combine(dir, "print-actual-" + look + ".png"), pa.Width, 0);
        }
        // ---- v1.5: text layers, custom gradient stops, skew / perspective / warp, an animated GIF's frames, layer delay
        static void New15(Controller c, string dir, string look)
        {
            Func<string, string> P = n => Path.Combine(dir, "v15-" + n + "-" + look + ".png");
            // a text layer being edited again (the bar shows its style)
            var d = Demo(); var w = new MainWindow(c, d);
            var tl = TextLayers.Add(d, new TextInfo { Text = "Hallow hills\nsummer trip", Font = "Georgia", Size = 64, Bold = true, Color = 0xFFFFFFFF, Antialias = true, Align = 1, X = 520, Y = 120 });
            w.SelectTool("text"); w.RefreshLayers(); w.BuildOptions();
            Snap.Save(w, P("text-picked"), 1360, 860);
            Snap.Save(w, P("text-picked-narrow"), 1024, 700);
            w.Host.EditTextLayer(tl);
            Snap.Save(w, P("text-editing"), 1360, 860);
            Snap.Save(w, P("text-editing-narrow"), 1024, 700);
            w.Host.CancelText();
            // the gradient bar with custom stops
            w.T.GradientCustom = true; w.T.GradientStops = new List<GradientStop> { new GradientStop(0, 0xFF1E3A8A), new GradientStop(0.45, 0xC0F590B8), new GradientStop(1, 0xFFFFE45C) };
            w.SelectTool("gradient");
            Snap.Save(w, P("gradient-stops"), 1360, 860);
            Snap.Save(w, P("gradient-stops-narrow"), 1024, 700);
            // the transform kinds
            d.Active = 1; d.Sel = Selection.Rect(d.W, d.H, new PxRect(d.W / 6, d.H / 2, d.W / 2, d.H / 3));   // the shapes
            w.SelectTool("move"); w.FreeTransform(false);
            w.Host.SetTransformKind(TransformKind.Skew); w.Host.SetTransformSkew(18, -6);
            Snap.Save(w, P("transform-skew"), 1360, 860);
            Snap.Save(w, P("transform-skew-narrow"), 1024, 700);
            w.Host.SetTransformKind(TransformKind.Free); w.Host.SetTransformKind(TransformKind.Perspective); w.Host.SetTransformKeystone(60, 100);
            Snap.Save(w, P("transform-perspective"), 1360, 860);
            Snap.Save(w, P("transform-perspective-narrow"), 1024, 700);
            w.Host.SetTransformKind(TransformKind.Warp); w.Host.SetTransformBend(40);
            Snap.Save(w, P("transform-warp"), 1360, 860);
            Snap.Save(w, P("transform-warp-narrow"), 1024, 700);
            w.Host.CancelTransform(); d.Sel = null;
            // an animated GIF's frames as layers (made up here: eight frames of a bouncing dot)
            var a = new Document(320, 240);
            for (int k = 0; k < 8; k++)
            {
                var s = Gradient(320, 240, 0xFF1E3A8A, 0xFF4FD1E0);
                int cx = 40 + k * 34, cy = 190 - (int)(Math.Abs(Math.Sin(k / 7.0 * Math.PI)) * 140);
                for (int y = cy - 18; y < cy + 18; y++) for (int x = cx - 18; x < cx + 18; x++) if (x >= 0 && y >= 0 && x < 320 && y < 240 && (x - cx) * (x - cx) + (y - cy) * (y - cy) < 324) s.P[y * 320 + x] = 0xFFFFE45C;
                a.Layers.Add(new Layer("Frame " + (k + 1), s) { Delay = k == 7 ? 400 : 80 });
            }
            a.Animated = true; a.Active = 7; a.Path = @"C:\Pictures\Bouncing dot.gif"; a.RecomposeAll(); a.History.Clear();
            var w2 = new MainWindow(c, a); w2.SelectTool("brush");
            Snap.Save(w2, P("gif-frames"), 1360, 860);
            Snap.Save(w2, P("gif-frames-narrow"), 1024, 700);
            var ld = new LayerDialog(w2, a.Layers[7]); Snap.Save(ld, P("layer-delay"), ld.Width, 0);
        }
        // ---- v1.6: every blend mode side by side, the effects on a picture, their windows
        static void New16(Controller c, string dir, string look)
        {
            Func<string, string> P = n => Path.Combine(dir, "v16-" + n + "-" + look + ".png");
            // the glow's layer in every mode, over the same picture
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Margin = new Thickness(12) };
            foreach (BlendMode m in Enum.GetValues(typeof(BlendMode)))
            {
                var d = Document.FromSurface(Gradient(280, 180, 0xFF1E3A8A, 0xFFF1C27D), "Background"); Adjust.AddLayer(d);
                for (int y = 0; y < 180; y++) for (int x = 0; x < 280; x++) if (x >= 40 && x < 240 && y >= 25 && y < 155) d.ActiveLayer.S[x, y] = Px.WithAlpha(ColorDialog.FromHsv((x - 40) * 1.79, 0.8, 0.9), Math.Min(255, (y - 25) * 4));
                d.ActiveLayer.Mode = m; var cell = new System.Windows.Controls.StackPanel { Margin = new Thickness(6) };
                cell.Children.Add(new System.Windows.Controls.Image { Source = ImageIO.ToBitmap(d.Flatten()), Width = 280, Height = 180 }); cell.Children.Add(Ui.Muted(Blend.Title(m))); grid.Children.Add(cell);
            }
            var sheet = new Window(); Ui.Prepare(sheet); sheet.Content = grid; Snap.Save(sheet, P("blend-modes"), 1500, 0);
            // outline and shadow on the title and the shapes, noise and a vignette on the background
            var e = Demo(); e.Sel = null; var w = new MainWindow(c, e);
            e.Active = 3; Adjust.Apply(e, AdjustKind.Outline, new AdjustParams { Width = 5, Color = 0xFF3B1E5A }); Adjust.Apply(e, AdjustKind.DropShadow, new AdjustParams { Dx = 10, Dy = 12, Radius = 14, Opacity = 70 });
            e.Active = 1; Adjust.Apply(e, AdjustKind.DropShadow, new AdjustParams { Dx = 14, Dy = 14, Radius = 20, Opacity = 60 });
            e.Active = 0; Adjust.Apply(e, AdjustKind.Noise, new AdjustParams { Amount = 10 }); Adjust.Apply(e, AdjustKind.Vignette, new AdjustParams { Strength = 90, Size = 30 });
            e.Active = 2; e.ActiveLayer.Mode = BlendMode.ColorDodge; e.TouchAll(); w.RefreshLayers();
            Snap.Save(w, P("effects"), 1360, 860);
            Snap.Save(w, P("effects-narrow"), 820, 640);
            // the windows, with their live preview in the picture behind the last one
            e = Demo(); e.Sel = null; e.Active = 1; w = new MainWindow(c, e);
            foreach (var k in new[] { AdjustKind.Vignette, AdjustKind.Noise, AdjustKind.Outline, AdjustKind.DropShadow })
            {
                var dlg = new AdjustDialog(w, k); Snap.Save(dlg, P(k.ToString().ToLowerInvariant()), dlg.Width, 0); dlg.Preview.Cancel();
            }
            e.Active = 0; var none = new AdjustDialog(w, AdjustKind.Outline); Snap.Save(none, P("outline-no-room"), none.Width, 0); none.Preview.Cancel();
        }
        static Surface Gradient(int W, int H, uint a, uint b)
        {
            var s = new Surface(W, H);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double t = (x / (double)W + y / (double)H) / 2;
                    s.P[y * W + x] = Px.Rgb((int)(Px.R(a) + (Px.R(b) - Px.R(a)) * t), (int)(Px.G(a) + (Px.G(b) - Px.G(a)) * t), (int)(Px.B(a) + (Px.B(b) - Px.B(a)) * t));
                }
            for (int i = 0; i < 6; i++)
            {
                int cx = W * (i + 1) / 7, cy = H / 2 + (int)(Math.Sin(i) * H / 5), r = Math.Min(W, H) / 10;
                for (int y = Math.Max(0, cy - r); y < Math.Min(H, cy + r); y++) for (int x = Math.Max(0, cx - r); x < Math.Min(W, cx + r); x++) if ((x - cx) * (x - cx) + (y - cy) * (y - cy) < r * r) s.P[y * W + x] = 0xFFFFFFFF;
            }
            return s;
        }
        // a made-up picture with four layers: a sky gradient, hills, shapes (multiply), a glow (screen, 70%), text; an ellipse selected
        static void New17(Controller c, string dir, string look)
        {
            Func<string, string> P = n => Path.Combine(dir, "v17-" + n + "-" + look + ".png");
            // the shapes hidden towards the left by a gradient on their mask, being painted
            var d = Demo(); d.Sel = null; d.Active = 1; var w = new MainWindow(c, d); w.SelectTool("brush"); w.AddMask(false);
            var g = new Ops.GradientOp(d); g.Draw(new Point(150, 0), new Point(720, 0), false, 0xFF000000, 0xFFFFFFFF, 1); g.End();
            var st = new Stroke(d, StrokeKind.Brush, new BrushSettings { Size = 60, Hardness = 0.6, Opacity = 1 }, 0xFF000000); st.Begin(new Point(880, 330), 1); st.MoveTo(new Point(1070, 140), 1); st.End("Brush");
            d.TouchAll(); w.RefreshAll();
            Snap.Save(w, P("mask"), 1360, 860); Snap.Save(w, P("mask-narrow"), 820, 640);
            var sheet = new Window(); Ui.Prepare(sheet); Action<string> menu = n => { var sp = new System.Windows.Controls.StackPanel { Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left }; var m = w.MaskMenu(); foreach (var i in m.Items.Cast<object>().ToList()) { m.Items.Remove(i); sp.Children.Add((UIElement)i); } sheet.Content = sp; Snap.Save(sheet, P(n), 420, 0); };
            menu("mask-menu");
            Masks.SetOff(d, d.ActiveLayer, true); d.EditMask(false); w.RefreshAll(); Snap.Save(w, P("mask-off"), 1360, 860);
            Masks.Delete(d); menu("mask-menu-add");
            // levels and curves for one channel
            var lv = new AdjustDialog(w, AdjustKind.Levels); lv.ChannelBox.SelectedIndex = 1; Snap.Save(lv, P("levels-red"), lv.Width, 0); lv.Preview.Cancel();
            var cu = new AdjustDialog(w, AdjustKind.Curves); cu.P.For(3).Curve.Insert(1, new[] { 110, 160 }); cu.ChannelBox.SelectedIndex = 3; cu.Preview.Update(cu.P); Snap.Save(cu, P("curves-blue"), cu.Width, 0); cu.Preview.Cancel();
        }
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
