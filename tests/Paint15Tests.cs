// Hallow Paint 1.5 tests: editable text layers (add, edit again, undo, .hpaint round trip, flattened on export, turned into pixels
// by a pixel step and back with undo), multi-stop gradients (pure stop maths, drawing, the setting), skew / perspective / warp in
// the free transform (maths, handles through the canvas, typed values, apply / undo), animated GIFs (the byte rewrite, frames
// opened as layers, layers saved as frames with their delays) and dragging tabs. Made-up pictures only, in the test folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static void New15()
        {
            Directory.CreateDirectory(Path.Combine(Dir, "v15"));
            TextLayers15();
            TextThroughCanvas15();
            GradientStops15();
            Transform15();
            TransformCanvas15();
            Gif15();
            TabDrag15();
            Settings15();
        }
        static string F15(string name) { return Path.Combine(Dir, "v15", name); }
        static int Inked(Surface s, PxRect r) { int n = 0; r = r.Intersect(s.Bounds); for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x++) if (Px.A(s[x, y]) > 128) n++; return n; }
        static TextInfo Words(string t, double x, double y) { return new TextInfo { Text = t, Font = "Segoe UI", Size = 24, Color = 0xFFCC2222, Antialias = true, X = x, Y = y }; }

        // ---------------- text layers
        static void TextLayers15()
        {
            var d = White(200, 120); d.History.Clear();
            var l = TextLayers.Add(d, Words("Hello", 10, 10));
            Ok(l != null && l.Text != null && d.Layers.Count == 2 && d.ActiveLayer == l && l.Name == "Hello" && d.History.UndoName == "Text", "new text goes on a text layer of its own (named after its words, picked, one step)");
            Ok(Inked(l.S, new PxRect(10, 10, 80, 40)) > 30 && Inked(l.S, new PxRect(120, 70, 80, 50)) == 0, "the words are drawn on that layer where they were typed");
            var t2 = l.Text.Copy(); t2.Text = "Bye now"; t2.Bold = true; t2.Size = 30;
            Ok(TextLayers.Edit(d, l, t2, "Edit text") && l.Text.Text == "Bye now" && l.Text.Bold && l.Name == "Bye now" && d.History.UndoName == "Edit text", "editing again: new words and style, the name follows");
            Ok(!TextLayers.Edit(d, l, l.Text.Copy(), "Edit text") && d.History.UndoName == "Edit text" && d.History.UndoCount == 2, "an edit that changes nothing is no step");
            d.History.Undo(); Ok(d.Layers[1].Text != null && d.Layers[1].Text.Text == "Hello" && !d.Layers[1].Text.Bold, "undo puts the old words back (still editable)");
            d.History.Redo(); Ok(d.Layers[1].Text.Text == "Bye now", "redo");
            l = d.Layers[1];
            // move / nudge stay text
            var t3 = l.Text.Copy(); t3.X += 15; TextLayers.Edit(d, l, t3, "Move text");
            Ok(d.Layers[1].Text != null && Math.Abs(d.Layers[1].Text.X - 25) < 1e-9, "moving a text layer keeps it text");
            // canvas size shifts it, still text
            Adjust.CanvasSize(d, 240, 140, 4);
            Ok(d.Layers[1].Text != null && Math.Abs(d.Layers[1].Text.X - 45) < 1e-9 && Math.Abs(d.Layers[1].Text.Y - 20) < 1e-9, "canvas size: the words move with the picture and stay editable");
            d.History.Undo();
            // .hpaint round trip
            var hp = F15("text.hpaint"); using (var f = File.Create(hp)) Hpaint.Write(d, f);
            Document r; using (var f = File.OpenRead(hp)) r = Hpaint.Read(f);
            var rt = r.Layers[1].Text;
            Ok(rt != null && rt.Text == "Bye now" && rt.Bold && Math.Abs(rt.Size - 30) < 1e-9 && rt.Color == 0xFFCC2222 && rt.Font == "Segoe UI" && Math.Abs(rt.X - 25) < 1e-9, "a .hpaint keeps text layers editable (words, font, size, colour, place)");
            Ok(r.Layers[1].S.SameAs(d.Layers[1].S), "and their pixels");
            // flattened on export
            var png = F15("text.png"); ImageIO.Save(d, png, 90);
            var back = ImageIO.Open(png);
            Ok(back.Layers.Count == 1 && back.Layers[0].Text == null && back.Layers[0].S.SameAs(d.Flatten()), "a PNG gets the text flattened into the picture");
            // a pixel step turns it into pixels (one extra step, undone together with the brush in two undos)
            int n0 = d.History.UndoCount; d.Active = 1;
            var p = new Ops.PencilStroke(d, 0xFF000000); p.To(5, 5); p.End();
            Ok(d.Layers[1].Text == null && d.History.UndoCount == n0 + 2 && d.History.Step(n0).Name == "Text to pixels", "painting on a text layer turns it into pixels first (its own step)");
            d.History.Undo(); d.History.Undo();
            Ok(d.Layers[1].Text != null && d.Layers[1].Text.Text == "Bye now" && Px.A(d.Layers[1].S[5, 5]) == 0, "undo brings the paint off and the text back");
            // to pixels by hand, hit test, auto names, empty text deletes
            Ok(TextLayers.HitTest(d, new Point(35, 30)) == d.Layers[1] && TextLayers.HitTest(d, new Point(190, 110)) == null, "clicking the words finds their layer");
            Ok(TextLayers.AutoName("") == "Text" && TextLayers.AutoName("first line\nsecond") == "first line" && TextLayers.AutoName(new string('x', 40)).Length <= 30, "text layer names: the first line, kept short");
            Ok(TextLayers.ToPixels(d, d.Layers[1]) && d.Layers[1].Text == null && d.History.UndoName == "Text to pixels", "Layers > Convert text to pixels");
            d.History.Undo();
            var t4 = d.Layers[1].Text.Copy(); t4.Text = ""; TextLayers.Edit(d, d.Layers[1], t4, "Edit text");
            Ok(d.Layers.Count == 1 && d.History.UndoName == "Delete text", "clearing all the words deletes the text layer (undoable)");
            d.History.Undo(); Ok(d.Layers.Count == 2 && d.Layers[1].Text != null, "undo brings it back");
            // alignment: centre and right put lines differently
            var a0 = TextLayers.Render(new TextInfo { Text = "Wide line\nab", Font = "Segoe UI", Size = 20, Color = 0xFF000000, Antialias = true, X = 0, Y = 0, Align = 0 }, 200, 80);
            var a2 = TextLayers.Render(new TextInfo { Text = "Wide line\nab", Font = "Segoe UI", Size = 20, Color = 0xFF000000, Antialias = true, X = 0, Y = 0, Align = 2 }, 200, 80);
            Ok(!a0.SameAs(a2) && Inked(a0, new PxRect(0, 30, 20, 30)) > 0 && Inked(a2, new PxRect(0, 30, 20, 30)) == 0, "right-aligned text: the short line moves to the right");
            // flip / resize turn text into pixels (no stretched words that would jump back)
            Adjust.FlipImage(d, true); Ok(d.Layers[1].Text == null, "flipping the picture makes the text plain pixels"); d.History.Undo();
            Ok(d.Layers[1].Text != null, "and undo makes it text again");
        }
        static void TextThroughCanvas15()
        {
            var c = new Controller(true); var d = White(200, 120); var w = c.NewWindow(d); var h = w.Host; var L = MouseButton.Left; var none = ModifierKeys.None;
            Snap.Save(w, F15("layout.png"), 1000, 700);
            w.SelectTool("text"); h.PointerDown(L, new Point(20, 20), 1, none); h.PointerUp(L);
            Ok(h.EditingText, "the text tool opens a box");
            h.TextBoxForTests.Text = "Canvas words"; h.CommitText();
            Ok(d.Layers.Count == 2 && d.ActiveLayer.Text != null && d.ActiveLayer.Text.Text == "Canvas words", "typing and finishing makes a text layer");
            h.PointerDown(L, new Point(30, 30), 1, none); h.PointerUp(L);
            Ok(h.EditingText && h.EditingTextLayer == d.ActiveLayer && h.TextBoxForTests.Text == "Canvas words" && !d.ActiveLayer.Visible, "clicking the words opens them for editing (the layer hides while you type)");
            h.TextBoxForTests.Text = "Edited"; h.CommitText();
            Ok(d.ActiveLayer.Text.Text == "Edited" && d.ActiveLayer.Visible && d.Layers.Count == 2 && d.History.UndoName == "Edit text", "finishing an edit updates the same layer");
            h.PointerDown(L, new Point(30, 30), 1, none); h.PointerUp(L); h.CancelText();
            Ok(d.ActiveLayer.Visible && d.ActiveLayer.Text.Text == "Edited" && d.History.UndoName == "Edit text", "Esc while editing leaves the layer as it was");
            h.PointerDown(L, new Point(30, 30), 1, ModifierKeys.Shift); h.PointerUp(L);
            Ok(h.EditingText && h.EditingTextLayer == null, "Shift+click over words starts new text"); h.CancelText();
            // restyle from the bar
            T15(w).Text.Bold = true; w.RestyleActiveText();
            Ok(d.ActiveLayer.Text.Bold && d.History.UndoName == "Text style", "the bar restyles the picked text layer");
            int n = d.History.UndoCount; T15(w).Text.Size = 40; w.RestyleActiveText(); T15(w).Text.Size = 44; w.RestyleActiveText();
            Ok(d.History.UndoCount == n && Math.Abs(d.ActiveLayer.Text.Size - 44) < 1e-9, "restyling in a row is one undo step");
            // move tool on a text layer
            w.SelectTool("move"); double x0 = d.ActiveLayer.Text.X;
            h.PointerDown(L, new Point(30, 30), 1, none); h.PointerMove(new Point(40, 35), 1, none); h.PointerUp(L);
            Ok(d.ActiveLayer.Text != null && Math.Abs(d.ActiveLayer.Text.X - (x0 + 10)) < 1e-9 && d.History.UndoName == "Move text", "the move tool moves a text layer and keeps it editable");
            n = d.History.UndoCount; h.Nudge(1, 0); h.Nudge(1, 0);
            Ok(d.ActiveLayer.Text != null && Math.Abs(d.ActiveLayer.Text.X - (x0 + 12)) < 1e-9 && d.History.UndoCount == n + 1, "arrow nudges on a text layer: still text, one step");
            Ok(w.Menu("Layers") != null, "the Layers menu builds with a text layer picked");
            w.ToggleAnimation(); Ok(d.Animated, "Layers > Animation turns on"); w.ToggleAnimation(); Ok(!d.Animated, "and off");
        }
        static ToolState T15(MainWindow w) { return w.T; }

        // ---------------- gradients
        static void GradientStops15()
        {
            var s = new List<GradientStop> { new GradientStop(0, 0xFFFF0000), new GradientStop(1, 0xFF0000FF) };
            Ok(Gradients.At(s, 0) == 0xFFFF0000 && Gradients.At(s, 1) == 0xFF0000FF && Near(Px.R(Gradients.At(s, 0.5)), 128) <= 1 && Near(Px.B(Gradients.At(s, 0.5)), 128) <= 1, "two stops blend evenly");
            int i = Gradients.Add(s, 0.25);
            Ok(i == 2 && s.Count == 3 && Near(Px.R(s[i].Color), 191) <= 1, "adding a stop takes the colour already there");
            s[i].Color = 0x8000FF00;
            Ok(Px.A(Gradients.At(s, 0.25)) == 128 && Px.G(Gradients.At(s, 0.25)) == 255, "a stop has its own opacity");
            Gradients.Move(s, i, 0.75); Ok(Math.Abs(s.OrderBy(x => x.Pos).ElementAt(1).Pos - 0.75) < 1e-9 && Px.A(Gradients.At(s, 0.75)) == 128, "stops move");
            Ok(Gradients.Remove(s, i) && !Gradients.Remove(s, 0) && s.Count == 2, "stops can be removed, but a gradient keeps two");
            Gradients.Reverse(s); Ok(Gradients.At(s, 0) == 0xFF0000FF, "reverse");
            var many = Gradients.Default(0xFF000000, 0xFFFFFFFF); for (int k = 0; k < 30; k++) Gradients.Add(many, (k + 0.5) / 31);
            Ok(many.Count == Gradients.MaxStops, "at most " + Gradients.MaxStops + " stops");
            var txt = Gradients.Format(new List<GradientStop> { new GradientStop(0, 0xFF112233), new GradientStop(0.5, 0x80445566), new GradientStop(1, 0xFFFFFFFF) });
            var back = Gradients.Parse(txt);
            Ok(back != null && back.Count == 3 && back[1].Color == 0x80445566 && Math.Abs(back[1].Pos - 0.5) < 1e-9, "stops round trip as text (" + txt + ")");
            Ok(Gradients.Parse("junk") == null && Gradients.Parse("0:#FF000000") == null && Gradients.Parse("") == null, "broken stop text is refused");
            // drawing
            var d = White(256, 20); d.History.Clear();
            var three = new List<GradientStop> { new GradientStop(0, 0xFFFF0000), new GradientStop(0.5, 0xFF00FF00), new GradientStop(1, 0xFF0000FF) };
            var e = Ops.Gradient(d, new Point(0, 10), new Point(256, 10), false, three, 1);
            var S0 = d.ActiveLayer.S;
            Ok(e != null && Px.R(S0[1, 10]) > 240 && Px.G(S0[128, 10]) > 240 && Px.B(S0[254, 10]) > 240, "a three-stop gradient: red, green, blue across");
            d.History.Undo(); Ok(d.ActiveLayer.S[128, 10] == 0xFFFFFFFF, "undo");
            var clear = new List<GradientStop> { new GradientStop(0, 0xFF000000), new GradientStop(1, 0x00000000) };
            Ops.Gradient(d, new Point(0, 10), new Point(256, 10), false, clear, 1);
            Ok(Px.R(d.ActiveLayer.S[2, 10]) < 10 && Px.R(d.ActiveLayer.S[253, 10]) > 245, "a stop's opacity fades into what's under it");
            // the tool with custom stops through the canvas
            var c = new Controller(true); var d2 = White(100, 40); var w = c.NewWindow(d2); var h = w.Host;
            w.SelectTool("gradient"); w.T.GradientCustom = true; w.T.GradientStops = new List<GradientStop> { new GradientStop(0, 0xFF00FF00), new GradientStop(1, 0xFFFF00FF) };
            h.PointerDown(MouseButton.Left, new Point(0, 20), 1, ModifierKeys.None); h.PointerMove(new Point(100, 20), 1, ModifierKeys.None); h.PointerUp(MouseButton.Left);
            Ok(Px.G(d2.ActiveLayer.S[1, 20]) > 240 && Px.R(d2.ActiveLayer.S[98, 20]) > 240 && d2.History.UndoCount == 1, "the gradient tool draws the custom stops (one step)");
            h.PointerDown(MouseButton.Right, new Point(0, 20), 1, ModifierKeys.None); h.PointerMove(new Point(100, 20), 1, ModifierKeys.None); h.PointerUp(MouseButton.Right);
            Ok(Px.R(d2.ActiveLayer.S[1, 20]) > 240 && Px.G(d2.ActiveLayer.S[98, 20]) > 240, "right-drag runs the stops backwards");
            // the stop editor control
            var ed = new GradientStopsEditor(new List<GradientStop> { new GradientStop(0, 0xFF000000), new GradientStop(1, 0xFFFFFFFF) });
            ed.Measure(new Size(300, 50)); ed.Arrange(new Rect(0, 0, 224, 36));
            Ok(ed.DesiredSize.Width > 100 && ed.Stops.Count == 2, "the stop strip lays out");
        }

        // ---------------- skew / perspective / warp
        static void Transform15()
        {
            Surface before; var d = Block(out before); d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            var t = TransformOp.Start(d, false);
            foreach (var k in new[] { TransformKind.Skew, TransformKind.Perspective, TransformKind.Warp, TransformKind.Free })
            { t.SetKind(k); Ok(t.IsIdentity && t.Kind == k, "switching to " + k + " changes nothing by itself"); }
            t.SetKind(TransformKind.Skew); t.SetSkew(20, null);
            var tl = t.At(-1, -1); var bl = t.At(-1, 1);
            Ok(!t.IsIdentity && Math.Abs((tl.X - bl.X) - 20 * Math.Tan(20 * Math.PI / 180)) < 1e-6 && Math.Abs(tl.Y - 20) < 1e-6, "skew across: the top leans right of the bottom by tan(angle)");
            t.Apply();
            Ok(d.History.UndoName == "Skew" && !d.ActiveLayer.S.SameAs(before), "applying a skew is one step named Skew");
            Ok(Px.A(d.ActiveLayer.S[40 - 4, 21]) == 0 || Px.A(d.ActiveLayer.S[40 + 4, 21]) > 0, "the top row moved sideways");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "undo puts the pixels back");
            // perspective: corners on their own, keystone numbers
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, false); t.SetKind(TransformKind.Perspective);
            t.Quad[1] = new Point(t.Quad[1].X + 10, t.Quad[1].Y - 5); t.UpdateKeystone();
            var m = t.Map(1, 0); Ok(Math.Abs(m.X - 60) < 1e-6 && Math.Abs(m.Y - 15) < 1e-6 && Math.Abs(t.Map(0, 1).X - 30) < 1e-6, "perspective: the dragged corner moves, the others stay");
            Ok(t.KeyTop > 100, "the top edge number follows (" + Math.Round(t.KeyTop) + "%)");
            t.SetKeystone(50, 100);
            Ok(Math.Abs((t.Quad[1] - t.Quad[0]).Length - 10) < 1e-6 && Math.Abs((t.Quad[2] - t.Quad[3]).Length - 20) < 1e-6, "typing Top edge 50%: the top is half the bottom");
            d.Touch(t.Preview()); t.Apply();
            Ok(d.History.UndoName == "Perspective" && Px.A(d.ActiveLayer.S[31, 21]) == 0 && Px.A(d.ActiveLayer.S[40, 21]) > 0 && Px.A(d.ActiveLayer.S[31, 38]) > 0, "a keystone: the top corners pulled in, the bottom kept");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "undo");
            // warp: identity grid, bend, a handle
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, false); t.SetKind(TransformKind.Warp);
            Ok(t.Mesh.Length == 16 && Math.Abs(t.Map(0.5, 0.5).X - 40) < 1e-6 && Math.Abs(t.Map(0.5, 0.5).Y - 30) < 1e-6, "warp starts as a flat 4 x 4 grid");
            t.SetBend(50);
            Ok(t.Map(0.5, 0).Y < 20 - 1 && Math.Abs(t.Map(0, 0).Y - 20) < 1e-6, "bend arcs the top edge up, the corners stay");
            t.Mesh[5] = new Point(t.Mesh[5].X + 6, t.Mesh[5].Y);
            d.Touch(t.Preview()); t.Apply();
            Ok(d.History.UndoName == "Warp" && Px.A(d.ActiveLayer.S[40, 17]) > 0, "applying a warp bends the pixels (the top bulges above where it was)");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "undo");
            // cancel puts it back for every kind; outline-only works with skew
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, false); t.SetKind(TransformKind.Warp); t.SetBend(-80); d.Touch(t.Preview()); t.Cancel();
            Ok(d.ActiveLayer.S.SameAs(before) && d.History.UndoCount == 0, "cancelling a warp: as before, no step");
            t = TransformOp.Start(d, true); t.SetKind(TransformKind.Skew); t.SetSkew(null, 30); t.Apply();
            Ok(d.ActiveLayer.S.SameAs(before) && d.Sel.Bounds.H > 25 && d.History.UndoName == "Transform selection", "skewing the outline only: the selection slants, the pixels don't");
            // a far-pulled corner can't make a huge box
            d.History.Undo(); d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, false); t.SetKind(TransformKind.Perspective); t.Quad[2] = new Point(1e6, 1e6); d.Touch(t.Preview()); t.Apply();
            Ok(d.ActiveLayer.S.W == 100 && d.History.UndoName == "Perspective", "a corner pulled far off the picture still applies (clipped to the picture)");
            d.History.Undo();
            // the projective maths
            var q = TransformOp.SquareToQuad(new Point(0, 0), new Point(10, 0), new Point(12, 9), new Point(-1, 7)); var inv = TransformOp.Invert(q);
            double px = 5, py = 4, w = inv[6] * px + inv[7] * py + inv[8], u = (inv[0] * px + inv[1] * py + inv[2]) / w, v = (inv[3] * px + inv[4] * py + inv[5]) / w;
            double ww = q[6] * u + q[7] * v + 1, bx = (q[0] * u + q[1] * v + q[2]) / ww, by = (q[3] * u + q[4] * v + q[5]) / ww;
            Ok(Math.Abs(bx - 5) < 1e-9 && Math.Abs(by - 4) < 1e-9, "square to quad and back lands on the same point");
            Ok(TransformOp.SquareToQuad(new Point(0, 0), new Point(0, 0), new Point(0, 0), new Point(0, 0)) == null || TransformOp.Invert(TransformOp.SquareToQuad(new Point(0, 0), new Point(0, 0), new Point(0, 0), new Point(0, 0))) == null, "a squashed-flat quad is refused (nothing drawn rather than a crash)");
        }
        static void TransformCanvas15()
        {
            var c = new Controller(true); Surface before; var d = Block(out before); var w = c.NewWindow(d); var h = w.Host; var L = MouseButton.Left; var none = ModifierKeys.None;
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            w.SelectTool("move"); w.FreeTransform(false);
            h.SetTransformKind(TransformKind.Skew);
            var mid = h.Transform.At(0, -1);
            h.PointerDown(L, mid, 1, none); h.PointerMove(new Point(mid.X + 10, mid.Y), 1, none); h.PointerUp(L);
            var tl = h.Transform.At(-1, -1); var bl = h.Transform.At(-1, 1);
            Ok(Math.Abs(tl.X - bl.X - 10) < 1e-6 && Math.Abs(bl.X - 30) < 1e-6 && Math.Abs(bl.Y - 40) < 1e-6, "Skew: dragging the top edge's handle slides the top; the bottom stays put");
            h.SetTransformKind(TransformKind.Perspective);
            var c1 = h.Transform.Quad[1];
            h.PointerDown(L, c1, 1, none); h.PointerMove(new Point(c1.X + 8, c1.Y + 3), 1, none); h.PointerUp(L);
            Ok(Math.Abs(h.Transform.Quad[1].X - c1.X - 8) < 1e-6 && Math.Abs(h.Transform.Quad[1].Y - c1.Y - 3) < 1e-6, "Perspective: a corner drags on its own");
            h.SetTransformKind(TransformKind.Warp);
            var m5 = h.Transform.Mesh[5];
            h.PointerDown(L, m5, 1, none); h.PointerMove(new Point(m5.X - 4, m5.Y + 2), 1, none); h.PointerUp(L);
            Ok(Math.Abs(h.Transform.Mesh[5].X - m5.X + 4) < 1e-6, "Warp: an inner grid handle drags");
            var cx = h.Transform.Map(0.5, 0.5); h.Nudge(2, 0);
            Ok(Math.Abs(h.Transform.Map(0.5, 0.5).X - cx.X - 2) < 1e-6, "arrows nudge a warp too");
            h.PointerDown(L, new Point(95, 75), 1, none); h.PointerMove(new Point(90, 70), 1, none); h.PointerUp(L);
            Ok(Math.Abs(h.Transform.Map(0.5, 0.5).X - cx.X - 2) < 1e-6, "outside a warp nothing turns it");
            Ok(MainWindow.TransformHintFor(TransformKind.Warp) != MainWindow.TransformHint, "the status hint follows the kind");
            h.ApplyTransform();
            Ok(d.History.UndoName == "Warp" && d.History.UndoCount == 1, "Enter applies it as one step");
            w.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "undo puts it back");
            w.FreeTransform(false); h.SetTransformKind(TransformKind.Skew); h.SetTransformSkew(15, null); h.SetTransformKind(TransformKind.Free);
            Ok(!h.Transform.IsIdentity && Math.Abs(h.Transform.SkewX * 180 / Math.PI - 15) < 1e-6, "back to Scale keeps the slant");
            h.CancelTransform(); Ok(d.ActiveLayer.S.SameAs(before) && !h.Transforming, "Esc cancels");
        }

        // ---------------- animated GIF
        static byte[] MadeUpGif(int frames, int w, int h, int[] delaysMs)
        {
            var enc = new GifBitmapEncoder();
            for (int k = 0; k < frames; k++)
            {
                var s = new Surface(w, h);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) s[x, y] = x / 4 == k ? 0xFFFF0000 : (x + y) % 2 == 0 ? 0xFF2040A0 : 0x00000000;
                enc.Frames.Add(BitmapFrame.Create(ImageIO.ToBitmap(s)));
            }
            byte[] raw; using (var ms = new MemoryStream()) { enc.Save(ms); raw = ms.ToArray(); }
            return GifAnim.Rewrite(raw, delaysMs, 0);
        }
        static void Gif15()
        {
            var bytes = MadeUpGif(3, 16, 12, new[] { 100, 250, 40 });
            var info = GifAnim.Read(bytes);
            Ok(info.Frames == 3 && info.Delays.SequenceEqual(new[] { 100, 250, 40 }) && info.Loops == 0, "the GIF rewrite writes each frame's delay and loops forever");
            Ok(info.Disposals.All(x => x == 2), "each frame clears before the next (no smearing)");
            var path = F15("anim.gif"); File.WriteAllBytes(path, bytes);
            var d = ImageIO.Open(path);
            Ok(d.Animated && d.Layers.Count == 3 && d.Layers[1].Delay == 250 && d.Layers[2].Delay == 40 && d.Layers[0].Name == "Frame 1", "opening an animated GIF: one layer per frame, with its delay");
            Ok(d.Layers[1].S[5, 0] == 0xFFFF0000 && d.Layers[1].S[1, 0] != 0xFFFF0000 && Px.A(d.Layers[0].S[9, 0]) == 0 && d.Layers[0].S[1, 0] == 0xFFFF0000, "each frame's pixels (transparency kept)");
            Adjust.SetLayerDelay(d, d.Layers[0], 500);
            Ok(d.Layers[0].Delay == 500 && d.History.UndoName == "Frame delay", "frame delay is set per layer (undoable)");
            d.History.Undo(); Ok(d.Layers[0].Delay == 100, "undo"); d.History.Redo();
            Adjust.SetLayerProps(d, d.Layers[2], "Last", 255, BlendMode.Normal, true, 70, "Layer properties");
            Ok(d.Layers[2].Delay == 70 && d.Layers[2].Name == "Last", "Layer properties sets the delay too");
            var o = F15("out.gif"); ImageIO.Save(d, o, 90);
            var oi = GifAnim.Read(File.ReadAllBytes(o));
            Ok(oi.Frames == 3 && oi.Delays.SequenceEqual(new[] { 500, 250, 70 }) && oi.Loops == 0, "saving: each layer becomes a frame with its delay (" + string.Join(",", oi.Delays) + ")");
            var re = ImageIO.Open(o);
            Ok(re.Layers.Count == 3 && re.Layers[1].S.SameAs(d.Layers[1].S), "saved frames open back the same");
            d.Layers[1].Visible = false; ImageIO.Save(d, o, 90);
            Ok(GifAnim.Read(File.ReadAllBytes(o)).Frames == 2, "hidden layers aren't frames");
            d.Animated = false; ImageIO.Save(d, o, 90);
            Ok(GifAnim.Read(File.ReadAllBytes(o)).Frames == 1, "Animation off: a GIF saves flattened, as before");
            // .hpaint keeps the delays and the animation switch
            d.Animated = true; var hp = F15("anim.hpaint"); using (var f = File.Create(hp)) Hpaint.Write(d, f);
            Document r; using (var f = File.OpenRead(hp)) r = Hpaint.Read(f);
            Ok(r.Animated && r.Layers[0].Delay == 500 && r.Layers[2].Delay == 70, ".hpaint keeps the frame delays and the animation switch");
            // a single-frame GIF opens as before; junk is refused
            var one = F15("one.gif"); File.WriteAllBytes(one, MadeUpGif(1, 8, 8, new[] { 100 }));
            var od = ImageIO.Open(one); Ok(!od.Animated && od.Layers.Count == 1, "a still GIF opens as one plain layer");
            var junk = F15("junk.gif"); File.WriteAllBytes(junk, new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 2, 3 });
            bool threw = false; try { ImageIO.Open(junk); } catch { threw = true; }
            Ok(threw, "a broken GIF is refused with an error (not a crash)");
            bool refused = false; try { GifAnim.Rewrite(new byte[] { 1, 2, 3 }, new[] { 100 }, 0); } catch (InvalidDataException) { refused = true; }
            Ok(refused, "the rewrite refuses something that isn't a GIF");
        }

        // ---------------- tabs: drag to reorder
        static void TabDrag15()
        {
            var lefts = new List<double> { 0, 100, 200 }; var widths = new List<double> { 100, 100, 100 };
            Ok(TabMath.DropIndex(160, lefts, widths, 0) == 1 && TabMath.DropIndex(40, lefts, widths, 0) == 0 && TabMath.DropIndex(290, lefts, widths, 0) == 2, "a tab dragged right lands past the middles it crosses");
            Ok(TabMath.DropIndex(40, lefts, widths, 2) == 0 && TabMath.DropIndex(140, lefts, widths, 2) == 1 && TabMath.DropIndex(160, lefts, widths, 2) == 2 && TabMath.DropIndex(260, lefts, widths, 2) == 2, "and dragged left");
            var li = new List<int> { 1, 2, 3, 4 }; TabMath.Move(li, 0, 2); Ok(li.SequenceEqual(new[] { 2, 3, 1, 4 }), "moving an item in a list"); TabMath.Move(li, 3, 99); Ok(li.SequenceEqual(new[] { 2, 3, 1, 4 }), "moving past the end is clamped");
            var c = new Controller(true); var w = c.NewWindow(null);
            var a = White(40, 30); a.Path = F15("A.png"); c.OpenDoc(a, w);
            var b = White(40, 30); b.Path = F15("B.png"); c.OpenDoc(b, w);
            var e = White(40, 30); e.Path = F15("C.png"); c.OpenDoc(e, w);
            Snap.Save(w, F15("tabs.png"), 1000, 600);
            w.MoveTab(0, 2);
            Ok(w.TabDoc(0) == b && w.TabDoc(2) == a && w.Doc == e, "MoveTab reorders the strip (the picked picture stays picked)");
            w.MoveTab(2, 0); Ok(w.TabDoc(0) == a, "and back");
            Snap.Save(w, F15("tabs.png"), 1000, 600);
            w.TabPress(0, 10); w.TabDragTo(12); Ok(!w.TabDragging, "a tiny wiggle isn't a drag");
            w.TabDragTo(10000); Ok(w.TabDragging && w.TabDoc(w.TabCount - 1) == a, "dragging a tab along the strip moves it");
            w.TabDragEnd(); Ok(!w.TabDragging && w.Doc == a, "letting go picks the dragged tab");
            Ok(a.History.UndoCount == 0 && !b.Dirty, "moving tabs changes no picture");
        }

        // ---------------- settings
        static void Settings15()
        {
            var s = new PaintSettings(); s.Fix();
            Ok(s.GradientStops == PaintSettings.DefaultStops && s.TextAlign == "left", "new settings: a default stop list, left-aligned text");
            s.GradientStops = "rubbish"; s.TextAlign = "sideways"; s.GradientColors = "custom"; s.Fix();
            Ok(s.GradientStops == PaintSettings.DefaultStops && s.TextAlign == "left" && s.GradientColors == "custom", "broken values fall back; custom stops are kept as a choice");
            s.TextAlign = "Centre"; s.Fix(); Ok(s.TextAlign == "center", "alignment names are tidied");
        }
    }
}
