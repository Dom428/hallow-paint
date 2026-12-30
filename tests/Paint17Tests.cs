// Hallow Paint 1.7 tests: layer masks (values worked out by hand, painting on them with every tool, each command as one undo step,
// every change of the whole picture, exports, recovery, .hpaint files old, new and broken, the undo memory cap, the window) and
// levels / curves for one channel.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        const uint Rd = 0xFFC80000, Bl = 0xFF0000C8;
        static void New17()
        {
            Directory.CreateDirectory(Path.Combine(Dir, "v17"));
            MaskValues17();
            MaskCommands17();
            MaskPainting17();
            MaskMoves17();
            MaskGeometry17();
            MaskMerging17();
            MaskHistory17();
            MaskFiles17();
            MaskWindow17();
            Channels17();
            if (!quick) Performance17();
        }
        static string F17(string name) { return Path.Combine(Dir, "v17", name); }
        // a blue background with a red layer over it; its mask: columns 0-3 shown, 4-7 hidden
        static Document Masked17()
        {
            var d = Document.FromSurface(Masks.All(8, 6, Bl), "Background"); Adjust.AddLayer(d, Masks.All(8, 6, Rd), "Red");
            var m = Masks.All(8, 6, Masks.Show); for (int y = 0; y < 6; y++) for (int x = 4; x < 8; x++) m[x, y] = Masks.Hide;
            d.ActiveLayer.Mask = m; d.RecomposeAll(); d.History.Clear(); return d;
        }
        static uint At17(Document d, int x, int y) { return d.Comp[y * d.W + x]; }
        static bool AllGrey17(Surface s) { return s.P.All(c => (c >> 24) == 255 && (c & 255) == ((c >> 8) & 255) && (c & 255) == ((c >> 16) & 255)); }

        static void MaskValues17()
        {
            Ok(Masks.Through(0xFF123456, Masks.Show) == 0xFF123456 && Masks.Through(0xFF123456, Masks.Hide) == 0 && Masks.Through(0x80123456, Masks.Grey(128)) == 0x40123456, "a mask pixel: white shows, black hides, half of half is a quarter (0x40)");
            Ok(Masks.Solid(0xFFFFFFFF) == Masks.Show && Masks.Solid(0) == Masks.Hide && Masks.Solid(0x00FFFFFF) == Masks.Show && Px.A(Masks.Ink(0x80FF0000)) == 128, "a colour becomes its brightness; ink keeps its opacity");
            var d = Masked17();
            Ok(At17(d, 0, 0) == Rd && At17(d, 7, 0) == Bl && d.Flatten()[7, 5] == Bl && d.Flatten()[3, 5] == Rd, "the hidden half shows the layer below, in the composite and flattened");
            d.ActiveLayer.Mask[0, 0] = Masks.Grey(128); d.RecomposeAll(); Ok(At17(d, 0, 0) == Px.Over(Bl, Px.WithAlpha(Rd, 128), 255, BlendMode.Normal), "grey 128 lets the layer half through");
            // every mode and opacity: the same as a layer whose own pixels were cut by hand
            bool same = true; var rnd = new Random(17);
            foreach (BlendMode m in Enum.GetValues(typeof(BlendMode))) foreach (var op in new[] { 255, 100 }) foreach (var under in new[] { true, false })
            {
                var a = new Surface(31, 9); var b = new Surface(31, 9); var mk = new Surface(31, 9); var cut = new Surface(31, 9);
                for (int i = 0; i < a.P.Length; i++) { a.P[i] = (uint)rnd.Next() * 2; b.P[i] = (uint)rnd.Next() * 2; mk.P[i] = Masks.Grey(rnd.Next(4) == 0 ? 0 : rnd.Next(256)); cut.P[i] = Masks.Through(b.P[i], mk.P[i]); }
                var x = under ? Document.FromSurface(a.Clone(), "a") : null; var y = under ? Document.FromSurface(a.Clone(), "a") : null;
                if (under) { Adjust.AddLayer(x, b, "b"); Adjust.AddLayer(y, cut, "b"); } else { x = Document.FromSurface(b, "b"); y = Document.FromSurface(cut, "b"); }
                x.ActiveLayer.Mask = mk; foreach (var q in new[] { x, y }) { q.ActiveLayer.Mode = m; q.ActiveLayer.Opacity = op; q.RecomposeAll(); }
                same &= x.Comp.SequenceEqual(y.Comp);
            }
            Ok(same, "all 13 blend modes, two opacities, on top and as the only layer: a mask is the same as cutting the pixels");
            d = Masked17(); d.ActiveLayer.MaskOff = true; d.RecomposeAll(); Ok(At17(d, 7, 0) == Rd, "a mask that's turned off hides nothing");
            d = Masked17(); d.ActiveLayer.Visible = false; d.RecomposeAll(); Ok(At17(d, 0, 0) == Bl, "a hidden layer stays hidden, mask or not");
        }

        static void MaskCommands17()
        {
            var d = Masked17(); var l = d.ActiveLayer; var half = l.Mask; l.Mask = null; d.RecomposeAll();
            Ok(!Masks.Delete(d) && !Masks.Apply(d) && !Masks.Invert(d) && !Masks.SetOff(d, l, true) && !Masks.Add(d, true) && d.History.UndoCount == 0, "without a mask (or a selection to make one from) the commands do nothing and leave no step");
            Ok(Masks.Add(d, false) && l.Mask.P.All(c => c == Masks.Show) && At17(d, 7, 0) == Rd && !Masks.Add(d, false) && d.History.UndoCount == 1, "add, showing everything: a white mask, one step, the picture unchanged; a second one isn't added");
            d.History.Undo(); Ok(l.Mask == null, "undo takes it away"); d.History.Redo(); Ok(l.Mask != null, "redo brings it back"); d.History.Undo();
            d.Sel = Selection.Rect(8, 6, new PxRect(0, 0, 4, 6)); d.Sel.M[0] = 128; var sel = d.Sel;
            Ok(Masks.Add(d, true) && l.Mask[0, 0] == Masks.Grey(128) && l.Mask[1, 0] == Masks.Show && l.Mask[4, 0] == Masks.Hide && d.Sel == null, "from the selection: selected = shown, a soft edge = grey, the selection is let go");
            d.History.Undo(); Ok(l.Mask == null && d.Sel == sel, "undo: no mask, the selection is back"); d.Sel = null; l.Mask = half; d.RecomposeAll(); d.History.Clear();
            Ok(Masks.SetOff(d, l, true) && At17(d, 7, 0) == Rd && !Masks.Apply(d) && l.Mask != null, "off shows the whole layer, and can't be applied then"); d.History.Undo(); Ok(!l.MaskOff && At17(d, 7, 0) == Bl, "undo turns it on again");
            Masks.Invert(d); Ok(At17(d, 0, 0) == Bl && At17(d, 7, 0) == Rd && AllGrey17(l.Mask), "invert swaps shown and hidden"); d.History.Undo(); Ok(At17(d, 7, 0) == Bl, "undo swaps them back");
            var s0 = l.S; var look = (uint[])d.Comp.Clone(); d.EditMask(true);
            Ok(Masks.Apply(d) && l.Mask == null && l.S[7, 0] == 0 && l.S[0, 0] == Rd && d.Comp.SequenceEqual(look) && !d.OnMask, "apply erases what was hidden: the same look without a mask, and painting is back on the layer");
            d.History.Undo(); Ok(l.S == s0 && l.S[7, 0] == Rd && l.Mask == half, "undo: every pixel and the mask are back");
            Masks.Delete(d); Ok(l.Mask == null && At17(d, 7, 0) == Rd && l.S[7, 0] == Rd, "delete: the whole layer shows again"); d.History.Undo(); Ok(l.Mask == half, "undo brings the mask back");
        }

        static void MaskPainting17()
        {
            var d = Document.FromSurface(Masks.All(60, 40, Rd), "Layer"); var l = d.ActiveLayer; Masks.Add(d, false); d.EditMask(true); d.History.Clear(); var own = l.S.Clone();
            Ok(d.OnMask && d.Target == l.Mask, "painting goes to the mask");
            var b = new BrushSettings { Size = 11, Hardness = 1, Opacity = 1 };
            Action<StrokeKind, uint, string> stroke = (k, c, n) => { var s = new Stroke(d, k, b, c); s.Begin(new Point(20.5, 20.5), 1); s.MoveTo(new Point(40.5, 20.5), 1); s.End(n); d.TouchAll(); };
            stroke(StrokeKind.Brush, 0xFF000000, "Brush");
            Ok(l.Mask[30, 20] == Masks.Hide && At17(d, 30, 20) == 0 && l.Mask[30, 5] == Masks.Show && l.S.SameAs(own), "a black brush hides; the layer's pixels aren't touched");
            Ok(d.History.UndoCount == 1 && d.History.UndoName == "Brush (mask)", "one step, named for the mask");
            stroke(StrokeKind.Brush, 0xFFFFFFFF, "Brush"); Ok(l.Mask[30, 20] == Masks.Show && At17(d, 30, 20) == Rd, "a white brush shows it again");
            stroke(StrokeKind.Eraser, 0xFFFFFFFF, "Eraser"); Ok(l.Mask[30, 20] == Masks.Hide && AllGrey17(l.Mask), "the eraser hides, whatever the colour"); d.History.Undo(); d.History.Undo(); d.History.Undo();
            Ok(l.Mask.P.All(c => c == Masks.Show), "undone: white again");
            stroke(StrokeKind.Brush, 0xFFFF0000, "Brush"); Ok(l.Mask[30, 20] == Masks.Solid(0xFFFF0000) && AllGrey17(l.Mask), "a colour paints its brightness, never a colour"); d.History.Undo();
            // every painting tool keeps the mask solid grey
            Ops.Shape(d, false, new PxRect(5, 5, 20, 20), Ops.ShapeStyle.Both, 3, 0x80FF0000, 0xFF00FF00, true); bool grey = AllGrey17(l.Mask) && l.Mask[15, 15] != Masks.Show;
            foreach (var k in new[] { StrokeKind.Blur, StrokeKind.Pixelate, StrokeKind.Smudge, StrokeKind.Recolor, StrokeKind.Clone }) { stroke(k, 0xFF3366CC, k.ToString()); grey &= AllGrey17(l.Mask); }
            var pen = new Ops.PencilStroke(d, 0x80FF0000); pen.To(50, 30); pen.End(); grey &= AllGrey17(l.Mask) && l.Mask[50, 30] == Masks.Solid(0xFFFF0000);
            Ops.Fill(d, 55, 35, 0xFF00FF00, 0, true, false); grey &= AllGrey17(l.Mask) && l.Mask[55, 35] == Masks.Solid(0xFF00FF00);
            Ok(grey && l.S.SameAs(own), "shapes, blur, pixelate, smudge, recolour, clone, pencil and fill keep the mask solid grey and the layer as it was");
            Ok(Ops.Pick(d, 55, 35, false) == Masks.Solid(0xFF00FF00) && Ops.Pick(d, 55, 35, true) == At17(d, 55, 35), "the picker reads the mask, or the picture with Sample: Image");
            d.Sel = Selection.Rect(60, 40, new PxRect(0, 0, 10, 40)); Ops.FillSelection(d, 0, "Erase selection"); Ok(l.Mask[5, 20] == Masks.Hide && l.S.SameAs(own), "Delete with a selection hides it"); d.Sel = null;
            foreach (var k in new[] { AdjustKind.Invert, AdjustKind.GaussianBlur, AdjustKind.Noise, AdjustKind.HueSaturation }) { Adjust.Apply(d, k, new AdjustParams { Hue = 40, Saturation = 50, Amount = 40 }); grey &= AllGrey17(l.Mask); }
            Ok(grey && l.S.SameAs(own) && d.History.UndoName.EndsWith("(mask)"), "adjustments work on the mask and leave it grey (coloured noise too)");
            while (d.History.UndoCount > 0) d.History.Undo(); Ok(l.Mask.P.All(c => c == Masks.Show) && l.S.SameAs(own), "all of it undone exactly");
            // back on the layer
            d.EditMask(false); stroke(StrokeKind.Brush, 0xFF00FF00, "Brush"); Ok(!d.OnMask && l.S[30, 20] == 0xFF00FF00 && l.Mask[30, 20] == Masks.Show && d.History.UndoName == "Brush", "back on the layer the brush paints pixels again"); d.History.Undo();
            d.EditMask(true); Adjust.AddLayer(d); Ok(!d.OnMask && d.Target == d.ActiveLayer.S, "a new layer is painted on its pixels"); d.EditMask(true); Ok(!d.OnMask, "a layer without a mask can't be in mask mode");
            d.Active = 0; Ok(!d.OnMask, "coming back to the masked layer starts on its pixels");
            d.EditMask(true); d.History.Undo(); Ok(d.Target == l.Mask || d.Target == l.S, "undoing the new layer keeps a valid target"); d.EditMask(true); Masks.Delete(d); Ok(!d.OnMask && d.Target == l.S, "a deleted mask can't be painted on");
            // a text layer: its mask is painted, the words stay editable
            var t = White(120, 60); TextLayers.Add(t, new TextInfo { X = 5, Y = 5, Text = "Hi", Font = "Segoe UI", Size = 30, Color = 0xFF000000 }); Masks.Add(t, false); t.EditMask(true); Ops.FillSelection(t, 0, "Erase selection");
            Ok(t.ActiveLayer.Text != null && t.Comp.All(c => c == 0xFFFFFFFF), "a text layer hidden by its mask is still text");
            Masks.Apply(t); Ok(t.ActiveLayer.Text == null, "applying a mask turns text into pixels"); t.History.Undo(); Ok(t.ActiveLayer.Text != null && t.ActiveLayer.Mask != null, "undo brings the text and the mask back");
        }

        static void MaskMoves17()
        {
            var d = Masked17(); var l = d.ActiveLayer; var m0 = l.Mask.Clone(); var s0 = l.S.Clone();
            var mv = new Ops.MoveOp(d); mv.To(3, 0); mv.To(1, 0); mv.End(); d.TouchAll();
            Ok(l.Mask[4, 0] == Masks.Show && l.Mask[5, 0] == Masks.Hide && l.S[0, 0] == 0 && At17(d, 4, 0) == Rd && At17(d, 5, 0) == Bl, "moving a whole layer takes its mask along");
            d.History.Undo(); Ok(l.Mask.SameAs(m0) && l.S.SameAs(s0), "one undo puts both back"); d.History.Redo(); Ok(l.Mask[4, 0] == Masks.Show && l.S[0, 0] == 0, "redo moves both again"); d.History.Undo();
            mv = new Ops.MoveOp(d); mv.To(2, 2); mv.Cancel(); Ok(l.Mask.SameAs(m0) && l.S.SameAs(s0), "a cancelled move leaves both");
            d.Sel = Selection.Rect(8, 6, new PxRect(0, 0, 2, 2)); mv = new Ops.MoveOp(d); mv.To(4, 0); mv.End(); Ok(l.Mask.SameAs(m0) && !l.S.SameAs(s0), "moving selected pixels leaves the mask where it is"); d.History.Undo();
            d.EditMask(true); mv = new Ops.MoveOp(d); mv.To(4, 0); mv.End(); Ok(l.Mask[4, 0] == Masks.Show && AllGrey17(l.Mask) && l.S.SameAs(s0), "on the mask, only the selected part of the mask moves"); d.History.Undo(); d.Sel = null;
            // free transform
            d = Document.FromSurface(new Surface(40, 40), "Layer"); l = d.ActiveLayer; for (int y = 10; y < 20; y++) for (int x = 10; x < 20; x++) l.S[x, y] = Rd;
            l.Mask = Masks.All(40, 40, Masks.Show); for (int y = 10; y < 20; y++) for (int x = 15; x < 20; x++) l.Mask[x, y] = Masks.Hide; d.RecomposeAll(); m0 = l.Mask.Clone(); s0 = l.S.Clone();
            var xf = TransformOp.Start(d, false); xf.Offset(12, 3); xf.Preview(); Ok(l.Mask[26, 15] == Masks.Show && l.Mask[23, 15] == Masks.Show && l.Mask[27, 15] == Masks.Hide, "free transform: the mask follows in the preview");
            xf.Cancel(); Ok(l.Mask.SameAs(m0) && l.S.SameAs(s0), "cancel puts both back");
            xf = TransformOp.Start(d, false); xf.Offset(12, 3); xf.Preview(); xf.Apply(); d.TouchAll();
            Ok(At17(d, 23, 15) == Rd && At17(d, 28, 15) == 0 && l.S[28, 15] == Rd && AllGrey17(l.Mask), "applied: the same part of the layer is hidden at its new place"); d.History.Undo(); Ok(l.Mask.SameAs(m0) && l.S.SameAs(s0), "undone in one step");
            // text moves as text, with its mask
            var t = White(120, 60); TextLayers.Add(t, new TextInfo { X = 5, Y = 5, Text = "Hi", Font = "Segoe UI", Size = 30, Color = 0xFF000000 }); Masks.Add(t, false); t.ActiveLayer.Mask[10, 10] = Masks.Hide;
            TextLayers.Move(t, t.ActiveLayer, 7, 4, "Move text"); Ok(t.ActiveLayer.Text.X == 12 && t.ActiveLayer.Mask[17, 14] == Masks.Hide && t.ActiveLayer.Mask[10, 10] == Masks.Show, "a text layer's mask moves with the words"); t.History.Undo(); Ok(t.ActiveLayer.Mask[10, 10] == Masks.Hide && t.ActiveLayer.Text.X == 5, "and back");
        }

        static void MaskGeometry17()
        {
            Action<string, Action<Document>, Func<Document, bool>> go = (name, act, good) =>
            {
                var d = Masked17(); var l = d.ActiveLayer; var m = l.Mask; var look = (uint[])d.Comp.Clone(); act(d);
                bool ok = good(d) && l.Mask.W == d.W && l.Mask.H == d.H && AllGrey17(l.Mask) && d.History.UndoCount == 1; d.History.Undo();
                Ok(ok && l.Mask == m && d.W == 8 && d.Comp.SequenceEqual(look), name);
            };
            go("resize: the mask is resized with the picture; one undo", d => Adjust.ResizeImage(d, 16, 12, Adjust.Resampling.Nearest), d => At17(d, 7, 0) == Rd && At17(d, 8, 0) == Bl);
            go("smooth resize keeps the mask solid grey", d => Adjust.ResizeImage(d, 24, 18, Adjust.Resampling.Bicubic), d => At17(d, 2, 9) == Rd && At17(d, 21, 9) == Bl);
            go("rotate right: the shown left half is on top", d => Adjust.RotateImage(d, 1), d => d.W == 6 && At17(d, 0, 3) == Rd && At17(d, 0, 4) == Bl);
            go("rotate left: the shown half is at the bottom", d => Adjust.RotateImage(d, 3), d => At17(d, 0, 3) == Bl && At17(d, 0, 4) == Rd);
            go("flip the picture", d => Adjust.FlipImage(d, true), d => At17(d, 0, 0) == Bl && At17(d, 7, 0) == Rd);
            go("flip one layer: its mask flips with it", d => Adjust.FlipLayer(d, true), d => At17(d, 0, 0) == Bl && At17(d, 7, 0) == Rd);
            go("crop keeps the matching part of the mask", d => { d.Sel = Selection.Rect(8, 6, new PxRect(3, 1, 3, 4)); Adjust.CropToSelection(d); }, d => d.W == 3 && At17(d, 0, 0) == Rd && At17(d, 1, 0) == Bl);
            go("a bigger canvas: the mask keeps its place", d => Adjust.CanvasSize(d, 12, 10, 0), d => At17(d, 3, 0) == Rd && At17(d, 4, 0) == Bl && d.Layers[1].Mask[0, 0] == Masks.Show);
            var b = Masks.All(10, 10, Masks.Hide); b[5, 5] = Masks.Show; var big = Masks.Place(b, 14, 14, 2, 2);
            Ok(big[0, 0] == Masks.Hide && big[7, 7] == Masks.Show && Masks.Place(Masks.All(4, 4, Masks.Show), 6, 6, 1, 1)[0, 0] == Masks.Show, "added canvas is hidden when the mask hides its edges, else shown");
        }

        static void MaskMerging17()
        {
            var d = Masked17(); var look = (uint[])d.Comp.Clone(); Adjust.DuplicateLayer(d);
            Ok(d.Layers[2].Mask != null && d.Layers[2].Mask != d.Layers[1].Mask && d.Layers[2].Mask.SameAs(d.Layers[1].Mask) && d.Comp.SequenceEqual(look), "a duplicate has its own copy of the mask");
            Adjust.MergeDown(d); Ok(d.Layers.Count == 2 && d.Layers[1].Mask == null && d.Layers[1].S[7, 0] == 0 && d.Comp.SequenceEqual(look), "merging two masked layers: both masks become pixels, the same look"); d.History.Undo(); Ok(d.Layers[1].Mask != null && d.Layers[2].Mask != null, "undo brings both masks back"); d.History.Undo();
            Adjust.MergeDown(d); Ok(d.Layers.Count == 1 && d.Layers[0].S[7, 0] == Bl && d.Layers[0].S[0, 0] == Rd, "merging down onto the background"); d.History.Undo();
            d.ActiveLayer.MaskOff = true; d.RecomposeAll(); Adjust.MergeDown(d); Ok(d.Layers[0].S[7, 0] == Rd, "a turned-off mask doesn't cut what is merged"); d.History.Undo(); d.ActiveLayer.MaskOff = false; d.RecomposeAll();
            Adjust.Flatten(d); Ok(d.Layers.Count == 1 && d.Layers[0].Mask == null && d.Layers[0].S.P.SequenceEqual(look), "flatten looks the same and has no mask left");
            var one = Document.FromSurface(Masks.All(4, 4, Rd), "One"); one.ActiveLayer.Mask = Masks.All(4, 4, Masks.Hide); one.RecomposeAll(); Ok(one.HasLayers, "a single masked layer counts as more than a flat picture");
            Adjust.Flatten(one); Ok(one.ActiveLayer.Mask == null && one.ActiveLayer.S[0, 0] == 0 && one.History.UndoCount == 1, "flattening a single masked layer applies the mask");
            // files: hidden pixels must not leak out of any of them
            d = Masked17(); var png = F17("flat.png"); ImageIO.Save(d, png, 90, false); var back = ImageIO.Open(png); Ok(back.ActiveLayer.S[7, 0] == Bl && back.ActiveLayer.S[0, 0] == Rd, "a saved PNG looks like the picture");
            var solo = Document.FromSurface(Masks.All(8, 6, Rd), "Solo"); solo.ActiveLayer.Mask = d.ActiveLayer.Mask.Clone(); solo.RecomposeAll(); png = F17("solo.png"); ImageIO.Save(solo, png, 90, false); Ok(ImageIO.Open(png).ActiveLayer.S[7, 0] == 0, "what a mask hides isn't in the exported file, not even as see-through colour");
            solo.Animated = true; Adjust.AddLayer(solo, Masks.All(8, 6, Bl), "Two"); var gif = F17("a.gif"); ImageIO.Save(solo, gif, 90, false); var g = ImageIO.Open(gif); Ok(g.Layers.Count == 2 && Px.A(g.Layers[0].S[7, 0]) == 0 && Px.A(g.Layers[0].S[0, 0]) == 255, "animated GIF frames are cut by their masks");
        }

        static void MaskHistory17()
        {
            var d = White(100, 100); long m = 100 * 100 * 4;
            long px0 = d.PixelBytes; Masks.Add(d, false); Ok(d.PixelBytes - px0 == m && d.History.Bytes >= m && d.History.Bytes < m * 2, "a mask counts in the picture's and the undo list's memory (" + d.History.Bytes + ")");
            // the cap still holds when only masks come and go
            var h = White(1000, 1000); h.History.SetCap(16L << 20); for (int i = 0; i < 20; i++) { Masks.Add(h, false); Masks.Delete(h); }
            Ok(h.History.Bytes <= 16L << 20 && h.History.UndoCount < 40 && h.History.UndoCount > 0, "the undo memory cap drops old mask steps (" + h.History.UndoCount + " kept)");
            while (h.History.UndoCount > 0) h.History.Undo(); while (h.History.RedoCount > 0) h.History.Redo(); Ok(h.ActiveLayer.Mask == null, "what's kept still undoes and redoes");
            // fade a mask step
            var f = Masked17(); f.EditMask(true); f.ActiveLayer.Mask.Fill(Masks.Show); Ops.FillSelection(f, 0, "Erase selection"); var fo = new FadeOp(f); fo.Commit(0.5); int v = (int)(f.ActiveLayer.Mask[0, 0] & 255); Ok(Math.Abs(v - 128) <= 1 && AllGrey17(f.ActiveLayer.Mask), "Fade works on a mask step (" + v + ")");
            // a long random mix, undone and redone exactly
            var r = new Random(5); var q = Masked17(); var looks = new List<uint[]> { (uint[])q.Comp.Clone() }; int steps = 0;
            for (int i = 0; i < 60; i++)
            {
                int n = q.History.UndoCount; q.EditMask(r.Next(2) == 0);
                switch (r.Next(9))
                {
                    case 0: Masks.Add(q, false); break; case 1: Masks.Invert(q); break; case 2: Masks.SetOff(q, q.ActiveLayer, !q.ActiveLayer.MaskOff); break; case 3: if (r.Next(3) == 0) Masks.Apply(q); break;
                    case 4: Ops.Shape(q, false, new PxRect(r.Next(6), r.Next(4), 3, 3), Ops.ShapeStyle.Fill, 1, 0xFF000000 | (uint)r.Next(0xFFFFFF), 0, false); break;
                    case 5: Adjust.FlipImage(q, r.Next(2) == 0); break; case 6: Adjust.DuplicateLayer(q); break; case 7: if (q.Layers.Count > 2) Adjust.MergeDown(q); break; case 8: q.Active = r.Next(q.Layers.Count); break;
                }
                if (q.History.UndoCount > n) { steps++; looks.Add((uint[])q.Comp.Clone()); }
            }
            bool exact = steps == q.History.UndoCount; for (int i = steps - 1; i >= 0 && exact; i--) { q.History.Undo(); exact &= q.Comp.SequenceEqual(looks[i]); }
            for (int i = 1; i <= steps && exact; i++) { q.History.Redo(); exact &= q.Comp.SequenceEqual(looks[i]); }
            Ok(exact && steps > 25, "a random mix of " + steps + " mask and layer steps undoes and redoes to the exact pixels");
        }

        // a .hpaint with one entry replaced (null = taken out) and the JSON changed
        static string Rezip17(string from, string to, string entry, byte[] data, Func<string, string> json)
        {
            using (var i = ZipFile.OpenRead(from)) using (var fs = File.Create(to)) using (var o = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var e in i.Entries)
                {
                    byte[] b; using (var s = e.Open()) using (var ms = new MemoryStream()) { s.CopyTo(ms); b = ms.ToArray(); }
                    if (e.FullName == entry) { if (data == null) continue; b = data; }
                    if (json != null && e.FullName == "hpaint.json") b = System.Text.Encoding.UTF8.GetBytes(json(System.Text.Encoding.UTF8.GetString(b)));
                    using (var s = o.CreateEntry(e.FullName).Open()) s.Write(b, 0, b.Length);
                }
            return to;
        }
        static void MaskFiles17()
        {
            var d = Masked17(); d.ActiveLayer.Mask[0, 0] = Masks.Grey(77); d.RecomposeAll(); var p = F17("m.hpaint"); ImageIO.Save(d, p, 90, false); var b = ImageIO.Open(p);
            Ok(b.Layers[1].Mask.SameAs(d.Layers[1].Mask) && !b.Layers[1].MaskOff && b.Layers[0].Mask == null && b.Layers[1].S.SameAs(d.Layers[1].S) && b.Comp.SequenceEqual(d.Comp) && b.OpenNote == null, ".hpaint keeps the mask and the hidden pixels exactly");
            d.ActiveLayer.MaskOff = true; var p2 = F17("off.hpaint"); ImageIO.Save(d, p2, 90, false); b = ImageIO.Open(p2); Ok(b.Layers[1].MaskOff && b.Layers[1].Mask != null && At17(b, 7, 0) == Rd, "and that it's turned off");
            // no mask = the file 1.6 wrote: the same entries, no new words
            var plain = Document.FromSurface(Masks.All(8, 6, Bl), "Background"); var p3 = F17("plain.hpaint"); ImageIO.Save(plain, p3, 90, false);
            using (var z = ZipFile.OpenRead(p3)) using (var sr = new StreamReader(z.GetEntry("hpaint.json").Open())) Ok(z.Entries.Count == 3 && !sr.ReadToEnd().Contains("mask"), "a picture without masks is saved just as before");
            // what an older version sees: it reads "file" and skips what it doesn't know, so the format number has to stay 1
            using (var z = ZipFile.OpenRead(p)) using (var sr = new StreamReader(z.GetEntry("hpaint.json").Open())) { var j = sr.ReadToEnd(); Ok(System.Text.RegularExpressions.Regex.IsMatch(j, "\"version\"\\s*:\\s*1\\b") && z.GetEntry("layers/1.png") != null && z.GetEntry("layers/1-mask.png") != null, "the format number stays 1 and the layer's own file is whole, so older versions open it (without the mask)"); }
            // broken masks: the picture opens anyway, whole, with a note
            Action<string, string> bad = (f, how) => { Document x = null; try { x = ImageIO.Open(f); } catch { } Ok(x != null && x.Layers[1].Mask == null && x.Layers[1].S[7, 0] == Rd && x.OpenNote != null, "a file " + how + " still opens, says so and shows the layer whole"); };
            bad(Rezip17(p, F17("gone.hpaint"), "layers/1-mask.png", null, null), "whose mask is missing");
            bad(Rezip17(p, F17("junk.hpaint"), "layers/1-mask.png", new byte[] { 1, 2, 3 }, null), "whose mask is damaged");
            byte[] small; using (var ms = new MemoryStream()) { var t = F17("small.png"); ImageIO.Save(White(3, 3), t, 90, false); small = File.ReadAllBytes(t); }
            bad(Rezip17(p, F17("small.hpaint"), "layers/1-mask.png", small, null), "whose mask has the wrong size");
            bad(Rezip17(p, F17("type.hpaint"), "", null, j => j.Replace("\"layers/1-mask.png\"", "5")), "whose mask name isn't a name");
            // a coloured or see-through mask file is turned grey
            var odd = Masks.All(8, 6, 0xFFFF0000); var op = F17("odd.png"); ImageIO.Save(Document.FromSurface(odd, "x"), op, 90, false); b = ImageIO.Open(Rezip17(p, F17("odd.hpaint"), "layers/1-mask.png", File.ReadAllBytes(op), null)); Ok(AllGrey17(b.Layers[1].Mask) && b.Layers[1].Mask[0, 0] == Masks.Solid(0xFFFF0000), "a coloured mask file is read as its brightness");
            // recovery
            var c = new Controller(true); d = Masked17(); d.Untitled = "masked"; var w = new MainWindow(c, d); c.Windows.Add(w); d.EditMask(true); Ops.Shape(d, false, new PxRect(0, 0, 2, 2), Ops.ShapeStyle.Fill, 1, 0xFF000000, 0, false); var want = d.ActiveLayer.Mask.Clone();
            int saved = c.SaveRecovery(); var c2 = new Controller(true); int back = c2.LoadRecovery(); var rd = c2.Windows.SelectMany(x => x.Docs).FirstOrDefault(x => x.Layers.Count == 2);
            Ok(saved == 1 && back == 1 && rd != null && rd.Layers[1].Mask != null && rd.Layers[1].Mask.SameAs(want), "recovery brings an unsaved mask back");
        }

        static List<T> Find17<T>(DependencyObject o, List<T> into = null) where T : class
        {
            into = into ?? new List<T>(); if (o is T) into.Add(o as T);
            foreach (var k in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) Find17(k, into); return into;
        }
        static MenuItem Pick17(ContextMenu m, string text) { return m.Items.OfType<MenuItem>().FirstOrDefault(i => Find17<TextBlock>(i.Header as DependencyObject).Any(t => t.Text.StartsWith(text))); }
        static void MaskWindow17()
        {
            var c = new Controller(true); var d = Document.FromSurface(Masks.All(60, 40, Bl), "Background"); Adjust.AddLayer(d, Masks.All(60, 40, Rd), "Red"); d.History.Clear(); var w = new MainWindow(c, d); var l = d.ActiveLayer;
            Action<MenuItem> hit = i => i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Func<string, bool> says = s => Find17<TextBlock>(w).Any(t => t.Text.StartsWith(s));
            Ok(Pick17(w.Menu("Layers"), "Add mask: show") != null && !Pick17(w.Menu("Layers"), "Add mask from").IsEnabled && !says("On the mask"), "the Layers menu offers a mask; from the selection only with a selection");
            hit(Pick17(w.Menu("Layers"), "Add mask: show")); Ok(l.Mask != null && d.OnMask && says("On the mask: black hides"), "adding one starts painting on it, and the options bar says so");
            w.T.Primary = 0xFF000000; w.SelectTool("pencil"); w.Host.PointerDown(MouseButton.Left, new Point(5, 5), 1, ModifierKeys.None); w.Host.PointerUp(MouseButton.Left);
            Ok(l.Mask[5, 5] == Masks.Hide && l.S[5, 5] == Rd && At17(d, 5, 5) == Bl, "the pencil on the canvas paints the mask");
            w.T.Brush.Size = 9; w.SelectTool("brush"); w.Host.PointerDown(MouseButton.Left, new Point(20, 20), 1, ModifierKeys.None); w.Host.PointerMove(new Point(30, 20), 1, ModifierKeys.None); w.Host.PointerUp(MouseButton.Left);
            Ok(l.Mask[25, 20] == Masks.Hide && l.S[25, 20] == Rd, "and so does the brush");
            w.SelectTool("move"); w.Host.Nudge(2, 0); Ok(l.Mask[7, 5] == Masks.Hide && l.S.P.All(x => x == Rd), "on the mask the move tool moves the mask"); w.Undo();
            Ok(w.CopySurface(false)[5, 5] == Masks.Hide, "copy takes the mask while painting on it");
            Find17<Button>(w).First(b => (b.Content as string) == "Back to the layer").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Ok(!d.OnMask && !says("On the mask"), "Back to the layer: the note goes away");
            Ok(w.CopySurface(false)[5, 5] == 0 && w.CopySurface(false)[0, 0] == Rd, "copy takes the layer as its mask shows it");
            w.ClickMask(l, false); Ok(d.OnMask, "a click on the mask's thumbnail goes to it"); w.ClickMask(l, true); Ok(l.MaskOff && says("100% - mask off") && says("On the mask, which is turned off"), "Shift+click turns it off, and the row and the options bar say so"); w.ClickMask(l, true);
            d.Active = 0; w.RefreshLayers(); w.ClickMask(l, false); Ok(d.ActiveLayer == l && d.OnMask, "clicking the mask of another layer picks that layer too");
            foreach (var kv in new[] { "Paint on the layer", "Turn mask off", "Invert mask", "Apply mask", "Delete mask" }) Ok(Pick17(w.MaskMenu(), kv) != null, "the mask menu has: " + kv);
            hit(Pick17(w.MaskMenu(), "Turn mask off")); Ok(!Pick17(w.MaskMenu(), "Apply mask").IsEnabled, "Apply is greyed out while the mask is off"); hit(Pick17(w.MaskMenu(), "Turn mask on"));
            // an adjustment window on the mask
            var dlg = new AdjustDialog(w, AdjustKind.Levels); Ok(dlg.ChannelBox == null && Find17<TextBlock>(dlg).Any(t => t.Text.Contains("the mask of \"Red\"")), "Levels on a mask says so, and has no colour channels");
            dlg.P.OutBlack = 100; var bm = l.Mask.Clone(); dlg.Preview.Synchronous = true; dlg.Preview.Update(dlg.P); Ok(l.Mask[5, 5] == Masks.Grey(100) && l.S[5, 5] == Rd, "its live preview changes the mask"); dlg.Preview.Cancel(); Ok(l.Mask.SameAs(bm), "cancel puts the mask back");
            hit(Pick17(w.MaskMenu(), "Delete mask")); Ok(l.Mask == null && !d.OnMask && !says("On the mask"), "deleting it goes back to the layer"); w.Undo(); w.BuildUi(); Ok(l.Mask != null, "the window rebuilds (light / dark) with a mask");
        }

        static void Channels17()
        {
            var s = new Surface(2, 1); s[0, 0] = Px.Argb(200, 100, 100, 100); s[1, 0] = Px.Rgb(10, 128, 240);
            var p = new AdjustParams(); p.For(1).OutBlack = 255; Ok(Fx(AdjustKind.Levels, p, s)[0] == Px.Argb(200, 255, 100, 100), "levels on red only: green, blue and alpha stay");
            p = new AdjustParams(); p.For(2).InBlack = 50; p.For(2).InWhite = 150; Ok(Fx(AdjustKind.Levels, p, s)[0] == Px.Argb(200, 100, 128, 100), "green 50-150: 100 becomes 128");
            p = new AdjustParams(); p.For(3).Curve = new List<int[]> { new[] { 0, 255 }, new[] { 255, 0 } }; Ok(Fx(AdjustKind.Curves, p, s)[1] == Px.Rgb(10, 128, 15), "a turned-round blue curve inverts blue only");
            p.Curve = new List<int[]> { new[] { 0, 0 }, new[] { 255, 127 } }; var half = Adjust.CurveLut(p.Curve); Ok(Fx(AdjustKind.Curves, p, s)[1] == Px.Rgb(half[10], half[128], half[15]), "the channel's curve comes first, then the RGB one");
            var a = new AdjustParams { InBlack = 20, Gamma = 1.4 }; var b = a.Clone(); b.For(1); b.For(3); Ok(Fx(AdjustKind.Levels, a, s).SequenceEqual(Fx(AdjustKind.Levels, b, s)), "untouched channels change nothing");
            var cl = p.Clone(); cl.For(3).Curve[0][1] = 3; cl.For(1).InBlack = 9; Ok(p.For(3).Curve[0][1] == 255 && p.For(1).InBlack == 0, "a copy of the settings has its own channels (the preview runs on a copy)");
            var inv = new AdjustParams(); inv.For(1).OutBlack = 255; Ok(Fx(AdjustKind.Invert, inv, s)[1] == Px.Rgb(245, 127, 15), "other adjustments don't look at the channels");
            // the windows
            var c = new Controller(true); var d = White(40, 30); d.ActiveLayer.S.Fill(Px.Rgb(100, 120, 140)); d.RecomposeAll(); d.History.Clear(); var w = new MainWindow(c, d); var before = d.ActiveLayer.S.Clone(); Action<Button> click = x => x.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var lv = new AdjustDialog(w, AdjustKind.Levels); lv.Preview.Synchronous = true; Ok(lv.ChannelBox.Items.Count == 4 && lv.Channel == 0, "Levels opens on RGB");
            Func<Slider> firstSlider = () => Find17<Slider>(lv).First();
            lv.ChannelBox.SelectedIndex = 1; firstSlider().Value = 90; Ok(lv.P.For(1).InBlack == 90 && lv.P.InBlack == 0, "with Red picked the sliders set red");
            lv.ChannelBox.SelectedIndex = 0; Ok(firstSlider().Value == 0 && lv.P.For(1).InBlack == 90, "back on RGB they show the RGB values; red keeps its own"); lv.ChannelBox.SelectedIndex = 1; Ok(firstSlider().Value == 90, "and red's are there again");
            lv.Preview.Update(lv.P); uint live = d.ActiveLayer.S[3, 3]; Ok(Px.R(live) != 100 && Px.G(live) == 120 && Px.B(live) == 140, "the live preview shows it");
            click(lv.AutoButton); Ok(lv.Channel == 0 && lv.P.InBlack > 0 && lv.P.For(1).InBlack == 90, "Auto goes to RGB and leaves the channels");
            click(Find17<Button>(lv).First(x => (x.Content as string) == "Reset")); Ok(lv.P.InBlack == 0 && lv.P.For(1).InBlack == 0, "Reset clears every channel"); lv.Preview.Cancel(); Ok(d.ActiveLayer.S.SameAs(before), "Cancel: the picture as it was");
            var cu = new AdjustDialog(w, AdjustKind.Curves); cu.ChannelBox.SelectedIndex = 3; cu.P.For(3).Curve[0][1] = 200; click(cu.OkButton); uint got = d.ActiveLayer.S[3, 3]; Ok(Px.R(got) == 100 && Px.B(got) > 200 && d.History.UndoCount == 1 && d.History.UndoName == "Curves", "Curves on blue: OK is one step"); d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "undone exactly");
        }

        static void Performance17()
        {
            const int W = 7680, H = 4320; var sw = new Stopwatch();
            var bg = Masks.All(W, H, 0xFF336699); var d = Document.FromSurface(bg, "Background"); Adjust.AddLayer(d); var top = d.ActiveLayer; System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) top.S.P[y * W + x] = Px.Argb(180, y & 255, x & 255, 90); });
            Func<double> full = () => { var t = new List<double>(); for (int i = 0; i < 5; i++) { sw.Restart(); d.RecomposeAll(); t.Add(sw.Elapsed.TotalMilliseconds); } return Median(t); };
            double none = full(); Masks.Add(d, false); System.Threading.Tasks.Parallel.For(0, H, y => { for (int x = 0; x < W; x++) top.Mask.P[y * W + x] = Masks.Grey(x & 255); }); double masked = full(); top.MaskOff = true; double off = full(); top.MaskOff = false;
            d.EditMask(true); var b = new BrushSettings { Size = 300, Hardness = 0.5, Opacity = 1 }; var st = new Stroke(d, StrokeKind.Brush, b, 0xFF000000); d.Touch(st.Begin(new Point(1000, 2000), 1)); var mv = new List<double>();
            for (int i = 1; i <= 60; i++) { sw.Restart(); d.Touch(st.MoveTo(new Point(1000 + i * 12, 2000), 1)); mv.Add(sw.Elapsed.TotalMilliseconds); } st.End("Brush");
            report.Add("v1.7 8K, full composite ms: no mask " + none.ToString("0") + ", masked " + masked.ToString("0") + ", mask off " + off.ToString("0") + "; brush 300 px on the mask per move median " + Ms(Median(mv)) + " / p95 " + Ms(P95(mv)));
            Ok(masked < 1000 && P95(mv) < 33, "8K: painting on a mask stays under 33 ms a move (p95 " + Ms(P95(mv)) + ")");
        }
    }
}
