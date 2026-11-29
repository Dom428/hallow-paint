// Hallow Paint 1.2 / 1.3 tests: free transform, soft (feathered / anti-aliased) selections and every tool honouring them, grow /
// shrink / border / feather / colour range, moving the outline only, arrow-key nudges, marching ants, gradient, smudge, recolour,
// brush spacing / scatter / pressure to opacity, the history panel (go to any step), Fade, and the new settings. Generated pictures
// only; nothing outside the test folder is touched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static void New12()
        {
            SoftSelections();
            SelectionModifiers();
            SoftMaskTools();
            OutlineAndNudge();
            MarchingAnts();
            FreeTransform();
            TransformThroughCanvas();
            GradientTool();
            SmudgeRecolorSpacing();
            HistoryPanel();
            FadeLastStep();
            Settings12();
            Ui12();
        }
        static Document Solid(int w, int h, uint c) { return Document.New(w, h, c); }
        static int Near(int a, int b) { return Math.Abs(a - b); }

        // ---------------- soft selections: anti-aliased ellipse / lasso, combining partly selected pixels
        static void SoftSelections()
        {
            var e = Selection.Ellipse(100, 100, new PxRect(10, 10, 60, 40), true);
            int partial = e.M.Count(v => v > 0 && v < 255); double area = e.M.Sum(v => v / 255.0), exact = Math.PI * 30 * 20;
            Ok(e.M[40 * 100 + 30] == 255 && partial > 20 && Math.Abs(area - exact) / exact < 0.01, "smooth ellipse: solid inside, partly selected edge pixels, area within 1% (" + Math.Round(area) + " vs " + Math.Round(exact) + ")");
            Ok(e.Bounds.X >= 10 && e.Bounds.Right <= 70 && e.Bounds.Y >= 10 && e.Bounds.Bottom <= 50 && !e.IsRect, "smooth ellipse stays inside the dragged box");
            var hard = Selection.Ellipse(100, 100, new PxRect(10, 10, 60, 40), false);
            Ok(hard.M.All(v => v == 0 || v == 255), "the ellipse without Smooth is still hard-edged (as in 1.1)");
            var sq = Selection.Polygon(50, 50, new[] { new Point(10, 10), new Point(30, 10), new Point(30, 30), new Point(10, 30) }, true);
            Ok(sq.M.Count(v => v == 255) == 400 && sq.M.Count(v => v > 0 && v < 255) == 0, "smooth lasso along pixel edges: exactly the 20 x 20 square");
            var half = Selection.Polygon(50, 50, new[] { new Point(10.5, 10), new Point(30, 10), new Point(30, 30), new Point(10.5, 30) }, true);
            Ok(Near(half.M[20 * 50 + 10], 128) <= 2 && half.M[20 * 50 + 11] == 255 && half.M[20 * 50 + 9] == 0, "smooth lasso: a pixel half inside is half selected");
            // combining partly selected pixels
            var a = new Selection(4, 1); a.M[0] = 200; a.M[1] = 100; a.M[2] = 0; a.M[3] = 255; a.ComputeBounds();
            var b = new Selection(4, 1); b.M[0] = 100; b.M[1] = 150; b.M[2] = 50; b.M[3] = 255; b.ComputeBounds();
            var add = Selection.Combine(a, b, SelMode.Add); var sub = Selection.Combine(a, b, SelMode.Subtract); var inter = Selection.Combine(a, b, SelMode.Intersect);
            Ok(add.M.SequenceEqual(new byte[] { 200, 150, 50, 255 }) && sub.M.SequenceEqual(new byte[] { 155, 100, 0, 0 }) && inter.M.SequenceEqual(new byte[] { 100, 100, 0, 255 }), "combine partly selected pixels: add = larger, subtract = what's left, intersect = smaller");
            Ok(a.Inverted().M.SequenceEqual(new byte[] { 55, 155, 255, 0 }), "invert a soft selection: 255 - each value");
            Ok(a.Offset(0, 0).M.SequenceEqual(a.M), "moving a soft selection keeps its values");
        }

        // ---------------- grow / shrink / border / feather / colour range
        static void SelectionModifiers()
        {
            var r = Selection.Rect(100, 100, new PxRect(20, 20, 10, 10));
            var g = SelectOps.Grow(r, 3);
            Ok(g.Bounds.X == 17 && g.Bounds.Y == 17 && g.Bounds.W == 16 && g.Bounds.H == 16, "grow by 3: 3 px more on every side (" + g.Bounds + ")");
            Ok(g.M[25 * 100 + 17] == 255 && g.M[25 * 100 + 16] == 0 && g.M[17 * 100 + 17] < 128 && g.M[18 * 100 + 18] == 255, "grow: straight sides exact, corners round");
            Ok(g.M.Any(v => v > 0 && v < 255), "grow: the new rounded edge is anti-aliased");
            var big = Selection.Rect(100, 100, new PxRect(20, 20, 20, 20));
            var s = SelectOps.Shrink(big, 3);
            Ok(s.Bounds.X == 23 && s.Bounds.W == 14 && s.M[30 * 100 + 23] == 255 && s.M[30 * 100 + 22] == 0 && s.IsRect, "shrink by 3: 3 px less on every side, still a rectangle");
            var all = Selection.All(50, 40); var sa = SelectOps.Shrink(all, 5);
            Ok(sa.Bounds.W == 50 && sa.Bounds.H == 40 && sa.M.All(v => v == 255), "shrink: edges along the canvas border stay (select all stays all)");
            Ok(SelectOps.Shrink(Selection.Rect(100, 100, new PxRect(10, 10, 4, 4)), 3) == null, "shrinking a selection away leaves nothing selected");
            var bo = SelectOps.Border(big, 4);
            Ok(bo.M[30 * 100 + 30] == 0 && bo.M[30 * 100 + 20] == 255 && bo.M[30 * 100 + 18] == 255 && bo.M[30 * 100 + 21] == 255 && bo.M[30 * 100 + 24] == 0 && bo.M[30 * 100 + 15] == 0, "border 4: a band 2 px out and 2 px in");
            var f = SelectOps.Feather(big, 8);
            Ok(f.M[30 * 100 + 30] >= 240 && f.M[30 * 100 + 5] == 0 && Near(f.M[30 * 100 + 20], 128) <= 40 && f.M[30 * 100 + 17] > 0 && f.M[30 * 100 + 17] < 128, "feather 8: solid middle, the edge fades through half");
            var fall = SelectOps.Feather(Selection.All(40, 30), 10);
            Ok(fall.M.All(v => v == 255), "feather: the canvas border isn't softened (select all stays all)");
            Ok(SelectOps.Grow(null, 3) == null && SelectOps.Feather(r, 0) == r, "modifiers: no selection / zero amount change nothing");
            // colour range
            var px = new uint[] { 0xFFFF0000, 0xFFF00000, 0xFFC00000, 0xFF0000FF, 0xFFFF0000, 0xFFD00000 };
            var hardSel = SelectOps.ColorRange(px, 3, 2, 0xFFFF0000, 10, false);
            Ok(hardSel.M.SequenceEqual(new byte[] { 255, 255, 0, 0, 255, 0 }), "colour range: everything within the fuzziness, anywhere in the picture");
            var softSel = SelectOps.ColorRange(px, 3, 2, 0xFFFF0000, 10, true);
            Ok(softSel.M[0] == 255 && softSel.M[4] == 255 && softSel.M[1] > 0 && softSel.M[1] < 255 && softSel.M[3] == 0, "colour range with soft edges: near colours partly selected");
            Ok(SelectOps.ColorRange(px, 3, 2, 0xFF00FF00, 5, false) == null, "colour range: nothing matching = no selection");
            // timing on a big selection
            var sw = Stopwatch.StartNew(); var huge = Selection.Ellipse(4000, 3000, new PxRect(200, 200, 3600, 2600), true); double tEll = sw.Elapsed.TotalMilliseconds;
            sw.Restart(); SelectOps.Feather(huge, 20); double tF = sw.Elapsed.TotalMilliseconds;
            sw.Restart(); SelectOps.Grow(huge, 20); double tG = sw.Elapsed.TotalMilliseconds;
            Ok(tF < 4000 && tG < 4000, "12 MP selection: smooth ellipse " + Ms(tEll) + ", feather 20 px " + Ms(tF) + ", grow 20 px " + Ms(tG));
            report.Add("v1.2 selections, 12 MP: smooth ellipse " + Ms(tEll) + ", feather 20 px " + Ms(tF) + ", grow 20 px " + Ms(tG));
        }

        // ---------------- every tool scales its effect by a partly selected pixel
        static void SoftMaskTools()
        {
            Func<Document> half = () => { var d = Solid(40, 30, 0xFFFFFFFF); var s = Selection.Rect(40, 30, new PxRect(0, 0, 40, 30)); for (int i = 0; i < s.M.Length; i++) s.M[i] = (i % 40) < 20 ? (byte)255 : (byte)128; s.IsRect = false; d.Sel = s; return d; };
            var d1 = half(); Ops.FillSelection(d1, 0xFFFF0000, "Fill selection");
            Ok(P(d1, 5, 5) == 0xFFFF0000 && P(d1, 30, 5) == Px.Lerp(0xFFFFFFFF, 0xFFFF0000, 128), "fill selection: a half-selected pixel gets half the colour");
            var d2 = half(); var st = new Stroke(d2, StrokeKind.Brush, new BrushSettings { Size = 60, Hardness = 1, Opacity = 1, Antialias = false }, 0xFF000000); st.Begin(new Point(20, 15), 1); st.End("Brush");
            Ok(P(d2, 5, 15) == 0xFF000000 && Near(Px.R(P(d2, 35, 15)), 127) <= 1, "brush: half-selected pixels get half the paint");
            var d3 = half(); Adjust.Apply(d3, AdjustKind.Invert, new AdjustParams());
            Ok(P(d3, 5, 5) == 0xFF000000 && Near(Px.R(P(d3, 35, 5)), 127) <= 1, "adjustments: half-selected pixels change half way");
            var d4 = half(); Ops.FillSelection(d4, 0, "Erase selection");
            Ok(Px.A(P(d4, 5, 5)) == 0 && Near(Px.A(P(d4, 35, 5)), 127) <= 1, "erase: half-selected pixels half erased");
            var d5 = half(); Ops.Fill(d5, 30, 10, 0xFF00FF00, 10, true, false);
            Ok(P(d5, 2, 2) == 0xFF00FF00 && P(d5, 30, 10) == Px.Lerp(0xFFFFFFFF, 0xFF00FF00, 128), "fill bucket: half-selected pixels half filled");
            var d6 = half(); var mv = new Ops.MoveOp(d6); mv.To(0, 10); mv.End();
            Ok(Near(Px.A(P(d6, 30, 2)), 127) <= 1 && P(d6, 5, 2) == 0, "move: a half-selected pixel leaves half behind (and the fully selected one leaves nothing)");
            var c = new Controller(true); var w = new MainWindow(c, half()); var cs = w.CopySurface(false);
            Ok(Px.A(cs.P[5]) == 255 && Near(Px.A(cs.P[30]), 128) <= 1, "copy: half-selected pixels come out half transparent");
            var d7 = half(); Ops.Shape(d7, false, new PxRect(0, 0, 40, 30), Ops.ShapeStyle.Fill, 1, 0xFF0000FF, 0, false);
            Ok(P(d7, 5, 5) == 0xFF0000FF && Near(Px.B(P(d7, 35, 5)), 255) <= 1 && Near(Px.R(P(d7, 35, 5)), 127) <= 1, "shapes: half-selected pixels half covered");
        }

        // ---------------- moving only the outline; arrow-key nudges (one step for presses in a row)
        static void OutlineAndNudge()
        {
            var c = new Controller(true); var d = Solid(60, 40, 0xFFFFFFFF); var w = c.NewWindow(d); var h = w.Host; var L = MouseButton.Left; var none = ModifierKeys.None;
            for (int y = 10; y < 20; y++) for (int x = 10; x < 20; x++) d.ActiveLayer.S[x, y] = 0xFFFF0000;
            d.SetSelection(Selection.Rect(60, 40, new PxRect(10, 10, 10, 10)), "s");
            var before = d.ActiveLayer.S.Clone(); int steps = d.History.UndoCount;
            w.SelectTool("move"); w.T.MoveOutline = true;
            h.PointerDown(L, new Point(12, 12), 1, none); h.PointerMove(new Point(20, 15), 1, none); h.PointerMove(new Point(27, 17), 1, none); h.PointerUp(L);
            Ok(d.Sel.Bounds.X == 25 && d.Sel.Bounds.Y == 15 && d.ActiveLayer.S.SameAs(before) && d.History.UndoCount == steps + 1 && d.History.UndoName == "Move selection outline", "outline only: the selection moves, the pixels don't (one step)");
            d.History.Undo(); Ok(d.Sel.Bounds.X == 10, "outline move undoes");
            h.Nudge(1, 0); h.Nudge(1, 0); h.Nudge(0, 10);
            Ok(d.Sel.Bounds.X == 12 && d.Sel.Bounds.Y == 20 && d.History.UndoCount == steps + 1 && d.ActiveLayer.S.SameAs(before), "outline only: three nudges = one step, pixels untouched");
            d.History.Undo(); Ok(d.Sel.Bounds.X == 10 && d.Sel.Bounds.Y == 10, "the merged nudge undoes in one go");
            w.T.MoveOutline = false; steps = d.History.UndoCount;
            h.Nudge(1, 0); h.Nudge(1, 0); h.Nudge(1, 0);
            Ok(P(d, 13, 10) == 0xFFFF0000 && Px.A(P(d, 12, 10)) == 0 && P(d, 22, 10) == 0xFFFF0000 && d.Sel.Bounds.X == 13 && d.History.UndoCount == steps + 1 && d.History.UndoName == "Nudge", "arrow keys nudge the selected pixels 1 px each, one undo step");
            h.Nudge(0, 10); Ok(P(d, 13, 20) == 0xFFFF0000 && d.History.UndoCount == steps + 1, "Shift+arrow nudges 10 px (still the same step)");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before) && d.Sel.Bounds.X == 10, "undo puts every nudge back");
            w.SelectTool("brush"); h.Nudge(1, 0); Ok(d.ActiveLayer.S.SameAs(before), "arrows don't nudge with other tools");
            w.SelectTool("move"); h.Nudge(1, 0); int n1 = d.History.UndoCount; Adjust.AddLayer(d); d.History.Undo(); h.Nudge(1, 0);
            Ok(d.History.UndoCount == n1 + 1 || d.History.UndoCount == n1, "a nudge after another step is a new step (or joins the one right before it)");
        }

        // ---------------- marching ants march
        static void MarchingAnts()
        {
            CanvasView.AnimateAnts = false;   // no timer in tests - MarchAnts() is called by hand
            var d = Solid(80, 60, 0xFF808080); d.Sel = Selection.Rect(80, 60, new PxRect(20, 20, 30, 20));
            var view = new CanvasView { Width = 200, Height = 160 };
            var host = new Border { Child = view }; host.Measure(new Size(200, 160)); host.Arrange(new Rect(0, 0, 200, 160)); host.UpdateLayout();
            view.SetDoc(d); view.ZoomAt(1, new Point(100, 80)); view.RenderAll();
            var tl = view.ToDip(new Point(20, 20)); int dx = (int)Math.Round(tl.X) + 6, dy = (int)Math.Round(tl.Y);
            uint a0 = view.ViewPixel(dx, dy); bool edge = a0 == 0xFF000000 || a0 == 0xFFFFFFFF;
            var seen = new HashSet<uint> { a0 }; for (int i = 0; i < 8; i++) { view.MarchAnts(); seen.Add(view.ViewPixel(dx, dy)); }
            Ok(edge && seen.Count == 2 && view.AntPhase == 0, "marching ants: the edge pixels alternate black / white as they march (8 steps a cycle)");
            uint inside = view.ViewPixel(dx, dy + 8); view.MarchAnts();
            Ok(view.ViewPixel(dx, dy + 8) == inside, "marching ants: only the edge is redrawn");
            var soft = SelectOps.Feather(d.Sel, 6); d.Sel = soft; view.RenderAll();
            Ok(view.ViewPixel(dx, dy) == 0xFF000000 || view.ViewPixel(dx, dy) == 0xFFFFFFFF, "a feathered selection's ants run along its middle");
            CanvasView.AnimateAnts = true;
        }

        // ---------------- free transform
        static Document Block(out Surface before)
        {
            var d = Solid(100, 80, 0xFFFFFFFF); Adjust.AddLayer(d);
            for (int y = 20; y < 40; y++) for (int x = 30; x < 50; x++) d.ActiveLayer.S[x, y] = Px.Rgb(200, 40 + x, 60 + y);
            d.History.Clear(); before = d.ActiveLayer.S.Clone(); return d;
        }
        static void FreeTransform()
        {
            Surface before; var d = Block(out before);
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            var t = TransformOp.Start(d, false);
            Ok(t != null && d.Sel == null && t.Src.X == 30 && t.Src.W == 20, "free transform lifts the selection (its outline hides while the box shows)");
            t.Cx += 7; t.Cy -= 5; d.Touch(t.Preview());
            var e = t.Apply();
            bool exact = true; for (int y = 20; y < 40; y++) for (int x = 30; x < 50; x++) if (d.ActiveLayer.S[x + 7, y - 5] != before[x, y]) exact = false;
            Ok(exact && Px.A(d.ActiveLayer.S[30, 39]) == 0 && e != null && e.Name == "Free transform" && d.Sel.Bounds.X == 37 && d.Sel.Bounds.Y == 15, "moved only: exactly the same pixels, the hole is transparent, the selection follows");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before) && d.Sel.Bounds.X == 30, "undo puts the pixels and the selection back");
            d.History.Redo(); Ok(d.ActiveLayer.S[37, 15] == before[30, 20], "redo");
            // scale 200%
            d = Block(out before); d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, false); t.Sx = 2; t.Sy = 2; t.Apply();
            Ok(d.Sel.Bounds.W == 40 && d.Sel.Bounds.H == 40 && d.Sel.Bounds.X == 20 && d.Sel.IsRect, "scale 200% from the centre: the selection is 40 x 40");
            var expect = Adjust.Resize(new Surface(20, 20, before.CopyRect(new PxRect(30, 20, 20, 20))), 40, 40, Adjust.Resampling.Bicubic);
            bool same = true; for (int y = 0; y < 40; y++) for (int x = 0; x < 40; x++) if (d.ActiveLayer.S[20 + x, 10 + y] != expect[x, y]) same = false;
            Ok(same, "scaling uses the bicubic resampler (the same pixels as Image > Resize)");
            // rotate 90 degrees: a 20 x 10 block becomes 10 x 20, the colour inside unchanged
            d = Solid(100, 100, 0xFFFFFFFF); Adjust.AddLayer(d); for (int y = 45; y < 55; y++) for (int x = 40; x < 60; x++) d.ActiveLayer.S[x, y] = 0xFF2060C0;
            d.History.Clear(); d.Sel = null;
            t = TransformOp.Start(d, false);
            Ok(t.Src.X == 40 && t.Src.W == 20 && t.Src.H == 10, "nothing selected: the layer's visible pixels are transformed");
            t.Angle = Math.PI / 2; t.Apply();
            var cb = TransformOp.ContentBounds(d.ActiveLayer.S);
            Ok(cb.W >= 10 && cb.W <= 12 && cb.H >= 20 && cb.H <= 22 && d.ActiveLayer.S[50, 50] == 0xFF2060C0 && d.ActiveLayer.S[47, 42] == 0xFF2060C0 && Px.A(d.ActiveLayer.S[40, 50]) == 0, "rotate 90 degrees: 20 x 10 becomes 10 x 20, the colour inside exact (" + cb + ")");
            // 45 degrees keeps the amount of paint
            d = Solid(100, 100, 0xFFFFFFFF); Adjust.AddLayer(d); for (int y = 40; y < 60; y++) for (int x = 40; x < 60; x++) d.ActiveLayer.S[x, y] = 0xFF2060C0; d.History.Clear();
            double a0 = d.ActiveLayer.S.P.Sum(p => (double)Px.A(p));
            t = TransformOp.Start(d, false); t.Angle = Math.PI / 4; var sw = Stopwatch.StartNew(); t.Apply();
            double a1 = d.ActiveLayer.S.P.Sum(p => (double)Px.A(p));
            Ok(Math.Abs(a1 - a0) / a0 < 0.02 && d.ActiveLayer.S.P.Any(p => Px.A(p) > 0 && Px.A(p) < 255) && d.ActiveLayer.S[50, 50] == 0xFF2060C0, "rotate 45 degrees: smooth (bicubic) edges, the same amount of paint (" + Math.Round(100 * a1 / a0, 1) + "%)");
            // cancel
            d = Block(out before); d.Sel = Selection.Ellipse(100, 80, new PxRect(28, 18, 24, 24), true); var sel0 = d.Sel;
            t = TransformOp.Start(d, false); t.Sx = 0.5; t.Angle = 1; t.Cx += 9; d.Touch(t.Preview());
            Ok(!d.ActiveLayer.S.SameAs(before), "the preview changes the layer while dragging");
            t.Cancel(); Ok(d.ActiveLayer.S.SameAs(before) && d.Sel == sel0 && d.History.UndoCount == 0, "cancel: exactly as before, no step");
            // outline only
            d = Block(out before); d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            t = TransformOp.Start(d, true); t.Sx = 1.5; t.Sy = 0.5; t.Apply();
            Ok(d.ActiveLayer.S.SameAs(before) && d.Sel.Bounds.W == 30 && d.Sel.Bounds.H == 10 && d.History.UndoName == "Transform selection", "transform selection outline: the outline scales, the pixels don't");
            Ok(TransformOp.Start(Solid(10, 10, 0xFFFFFFFF), true) == null, "transforming the outline needs a selection");
            var empty = Solid(10, 10, 0xFFFFFFFF); Adjust.AddLayer(empty); Ok(TransformOp.Start(empty, false) == null, "an empty layer has nothing to transform");
            // a soft selection lifts partly
            d = Block(out before); var sm = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20)); sm.M[25 * 100 + 35] = 128; sm.IsRect = false; d.Sel = sm;
            t = TransformOp.Start(d, false); t.Cx += 30; t.Apply();
            Ok(Near(Px.A(d.ActiveLayer.S[35, 25]), 127) <= 1 && Near(Px.A(d.ActiveLayer.S[65, 25]), 128) <= 1, "a half-selected pixel: half moves, half stays");
            // 8 MP rotation timing
            var bigD = Solid(4000, 2000, 0xFFFFFFFF); Adjust.AddLayer(bigD); System.Threading.Tasks.Parallel.For(0, 2000, y => { for (int x = 0; x < 4000; x++) bigD.ActiveLayer.S.P[y * 4000 + x] = Px.Rgb(x & 255, y & 255, 90); });
            var bt = TransformOp.Start(bigD, false); bt.Angle = 0.3; sw.Restart(); bigD.Touch(bt.Preview()); double prev = sw.Elapsed.TotalMilliseconds; sw.Restart(); bt.Apply(); double app = sw.Elapsed.TotalMilliseconds;
            Ok(prev < 3000 && app < 15000, "8 MP layer turned: preview " + Ms(prev) + ", bicubic apply " + Ms(app));
            report.Add("v1.2 free transform, 8 MP layer turned: preview " + Ms(prev) + ", bicubic apply " + Ms(app));
        }

        // the handles through the canvas's pointer path (no layout: 1 DIP = 1 image px)
        static void TransformThroughCanvas()
        {
            var c = new Controller(true); Surface before; var d = Block(out before); var w = c.NewWindow(d); var h = w.Host; var L = MouseButton.Left; var none = ModifierKeys.None;
            d.Sel = Selection.Rect(100, 80, new PxRect(30, 20, 20, 20));
            w.SelectTool("move"); w.FreeTransform(false);
            Ok(h.Transforming && h.Transform.Src.W == 20, "Ctrl+T (Edit > Free transform) starts a transform");
            h.PointerDown(L, new Point(50, 40), 1, ModifierKeys.Shift); h.PointerMove(new Point(60, 45), 1, ModifierKeys.Shift); h.PointerUp(L);
            Ok(Math.Abs(h.Transform.Width - h.Transform.Height) < 0.01 && h.Transform.Width == 30 && Math.Abs(h.Transform.At(-1, -1).X - 30) < 1e-6, "Shift+drag a corner: keeps the ratio, the opposite corner stays put (" + h.Transform.Width + " x " + h.Transform.Height + ")");
            h.PointerDown(L, new Point(h.Transform.At(1, 0).X, h.Transform.At(1, 0).Y), 1, none); h.PointerMove(new Point(h.Transform.At(1, 0).X + 10, 30), 1, none); h.PointerUp(L);
            Ok(h.Transform.Width == 40 && h.Transform.Height == 30, "drag a side handle: only the width changes");
            var knob = h.Transform.At(0, -1); h.PointerDown(L, new Point(knob.X, knob.Y - 26), 1, ModifierKeys.Shift); var cx = h.Transform.Cx; var cy = h.Transform.Cy;
            h.PointerMove(new Point(cx + 40, cy - 31), 1, ModifierKeys.Shift); h.PointerUp(L);
            double deg = h.Transform.Angle * 180 / Math.PI;
            Ok(deg != 0 && Math.Abs(deg / 15 - Math.Round(deg / 15)) < 1e-6, "the rotate knob above the box turns it; Shift snaps to 15 degrees (" + Math.Round(deg, 2) + ")");
            h.PointerDown(L, new Point(5, 75), 1, none); h.PointerMove(new Point(5, 70), 1, none); h.PointerUp(L);
            Ok(Math.Abs(h.Transform.Angle * 180 / Math.PI - deg) > 0.1, "dragging outside the box turns it too");
            var p0 = h.Transform.Cx; h.PointerDown(L, new Point(h.Transform.Cx, h.Transform.Cy), 1, none); h.PointerMove(new Point(h.Transform.Cx + 3, h.Transform.Cy), 1, none); h.PointerUp(L);
            Ok(h.Transform.Cx == p0 + 3, "dragging inside the box moves it");
            h.Nudge(1, 0); h.Nudge(0, 10); Ok(h.Transform.Cx == p0 + 4, "arrow keys nudge the transform");
            h.SetTransform(100, 100, 0); Ok(h.Transform.Width == 20 && h.Transform.Angle == 0, "typed width / height / angle (the options bar)");
            int steps = d.History.UndoCount;
            w.Undo(); Ok(!h.Transforming && d.ActiveLayer.S.SameAs(before) && d.History.UndoCount == steps, "Ctrl+Z while transforming cancels it");
            w.FreeTransform(false); h.SetTransform(150, 150, 30);
            w.SelectTool("brush");
            Ok(!h.Transforming && d.History.UndoName == "Free transform" && d.History.UndoCount == steps + 1, "picking another tool applies the transform (one step)");
            w.SelectTool("move"); w.FreeTransform(false); h.SetTransform(50, 50, null);
            Adjust.AddLayer(d);
            Ok(!h.Transforming && d.History.Step(d.History.Position - 2).Name == "Free transform" && d.History.UndoName == "Add layer", "a layer command applies the open transform first");
            d.History.Undo(); d.History.Undo(); d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "and everything undoes back to the start");
            w.FreeTransform(false); Ok(h.Transforming && h.ApplyTransform() == null && !h.Transforming, "applying an unchanged transform adds no step");
        }

        // ---------------- gradient
        static void GradientTool()
        {
            var d = Solid(256, 20, 0xFFFFFFFF);
            var e = Ops.Gradient(d, new Point(0, 10), new Point(256, 10), false, 0xFF000000, 0xFFFFFFFF, 1);
            Ok(e != null && e.Name == "Gradient" && P(d, 0, 5) == 0xFF000000 && P(d, 255, 5) == 0xFFFFFFFF && Near(Px.R(P(d, 128, 5)), 128) <= 1, "linear gradient: black at the start, white at the end, half way grey");
            bool mono = true; for (int x = 1; x < 256; x++) if (Px.R(P(d, x, 5)) < Px.R(P(d, x - 1, 5))) mono = false;
            Ok(mono && P(d, 50, 0) == P(d, 50, 19), "linear gradient: smooth and even across the drag");
            d.History.Undo(); Ok(d.ActiveLayer.S.P.All(p => p == 0xFFFFFFFF), "gradient undoes");
            var r = Solid(101, 101, 0xFF000000);
            Ops.Gradient(r, new Point(50.5, 50.5), new Point(100.5, 50.5), true, 0xFFFF0000, 0xFF0000FF, 1);
            Ok(P(r, 50, 50) == 0xFFFF0000 && P(r, 100, 50) == 0xFF0000FF && P(r, 50, 100) == 0xFF0000FF && P(r, 0, 0) == 0xFF0000FF && Near(Px.R(P(r, 75, 50)), 128) <= 2, "radial gradient: colour 1 in the middle, colour 2 at the radius and beyond");
            var t = Document.New(100, 10, 0); Ops.Gradient(t, new Point(0, 5), new Point(100, 5), false, 0xFF20A040, Px.WithAlpha(0xFF20A040, 0), 1);
            Ok(Px.A(P(t, 0, 5)) >= 253 && (P(t, 0, 5) & 0xFFFFFF) == 0x20A040 && Px.A(P(t, 99, 5)) <= 3 && (P(t, 50, 5) & 0xFFFFFF) == 0x20A040 && Near(Px.A(P(t, 50, 5)), 127) <= 2, "to transparent: the colour stays, only the alpha fades");
            var s = Solid(100, 10, 0xFFFFFFFF); s.Sel = Selection.Rect(100, 10, new PxRect(0, 0, 50, 10));
            Ops.Gradient(s, new Point(0, 5), new Point(100, 5), false, 0xFF000000, 0xFF000000, 0.5);
            Ok(Near(Px.R(P(s, 10, 5)), 128) <= 1 && P(s, 70, 5) == 0xFFFFFFFF, "gradient: inside the selection only, with its opacity");
            Ok(Ops.Gradient(Solid(10, 10, 0xFFFFFFFF), new Point(5, 5), new Point(5.2, 5), false, 0xFF000000, 0xFFFFFFFF, 1) == null, "a click without a drag draws nothing");
            // through the canvas
            var c = new Controller(true); var d2 = Solid(200, 50, 0xFFFFFFFF); var w = c.NewWindow(d2); var h = w.Host; var R = MouseButton.Right;
            w.T.Primary = 0xFFFF0000; w.T.Secondary = 0xFF0000FF; w.T.GradientRadial = false; w.T.GradientToTransparent = false; w.T.GradientOpacity = 1;
            w.SelectTool("gradient"); h.PointerDown(MouseButton.Left, new Point(0, 25), 1, ModifierKeys.None); h.PointerMove(new Point(100, 25), 1, ModifierKeys.None); h.PointerMove(new Point(200, 25), 1, ModifierKeys.None); h.PointerUp(MouseButton.Left);
            Ok(Px.R(P(d2, 0, 10)) >= 250 && Px.B(P(d2, 199, 10)) >= 250 && d2.History.UndoCount == 1, "canvas: dragging the gradient tool, one step");
            h.PointerDown(R, new Point(0, 25), 1, ModifierKeys.None); h.PointerMove(new Point(200, 25), 1, ModifierKeys.None); h.PointerUp(R);
            Ok(Px.B(P(d2, 0, 10)) >= 250 && Px.R(P(d2, 199, 10)) >= 250, "canvas: a right-drag swaps the colours");
            h.PointerDown(MouseButton.Left, new Point(0, 0), 1, ModifierKeys.Shift); h.PointerMove(new Point(200, 12), 1, ModifierKeys.Shift); h.PointerUp(MouseButton.Left);
            Ok(P(d2, 100, 0) == P(d2, 100, 49), "canvas: Shift snaps the gradient to 45 degrees (here: level)");
        }

        // ---------------- smudge, recolour, spacing, scatter, pressure to opacity
        static void SmudgeRecolorSpacing()
        {
            var d = Solid(120, 40, 0xFF0000FF); for (int y = 0; y < 40; y++) for (int x = 0; x < 60; x++) d.ActiveLayer.S[x, y] = 0xFFFF0000;
            var before = d.ActiveLayer.S.Clone();
            var st = new Stroke(d, StrokeKind.Smudge, new BrushSettings { Size = 16, Hardness = 0.8, Smudge = 0.7 }, 0);
            st.Begin(new Point(40, 20), 1); for (int x = 42; x <= 90; x += 2) st.MoveTo(new Point(x, 20), 1); var e = st.End("Smudge");
            Ok(e != null && Px.R(P(d, 66, 20)) > 60 && Px.R(P(d, 66, 2)) == 0, "smudge drags the red into the blue (and only under the brush)");
            Ok(Px.R(P(d, 64, 20)) > Px.R(P(d, 84, 20)), "smudge: the colour runs out along the stroke");
            d.History.Undo(); Ok(d.ActiveLayer.S.SameAs(before), "smudge undoes");
            // recolour: keeps the shading
            var r = Solid(30, 10, 0xFF0000FF);
            r.ActiveLayer.S[5, 5] = Px.Rgb(200, 50, 50); r.ActiveLayer.S[6, 5] = Px.Rgb(180, 40, 40); r.ActiveLayer.S[7, 5] = Px.Argb(128, 200, 50, 50);
            var rs = new Stroke(r, StrokeKind.Recolor, new BrushSettings { Size = 20, Hardness = 1, Tolerance = Ops.TolFromPercent(30) }, Px.Rgb(50, 50, 200)) { Target = Px.Rgb(200, 50, 50) };
            rs.Begin(new Point(6, 5), 1); rs.End("Recolour");
            Ok(P(r, 5, 5) == Px.Rgb(50, 50, 200) && P(r, 6, 5) == Px.Rgb(30, 40, 190) && P(r, 7, 5) == Px.Argb(128, 50, 50, 200) && P(r, 10, 5) == 0xFF0000FF, "recolour: matching colours change, keeping their shading and alpha; others don't");
            Ok(Stroke.Recolor(Px.Rgb(200, 50, 50), Px.Rgb(200, 50, 50), Px.Rgb(0, 0, 0), 0, 255) == 0xFF000000 && Stroke.Recolor(Px.Rgb(201, 50, 50), Px.Rgb(200, 50, 50), Px.Rgb(0, 0, 0), 0, 255) == Px.Rgb(201, 50, 50), "recolour with zero tolerance: only the exact colour");
            // canvas: recolour samples the colour under the start
            var c = new Controller(true); var rd = Solid(40, 20, Px.Rgb(10, 200, 30)); var w = c.NewWindow(rd); w.T.Primary = Px.Rgb(200, 10, 30); w.T.Brush.Size = 10; w.T.RecolorFromSecondary = false;
            w.SelectTool("recolor"); w.Host.PointerDown(MouseButton.Left, new Point(10, 10), 1, ModifierKeys.None); w.Host.PointerMove(new Point(20, 10), 1, ModifierKeys.None); w.Host.PointerUp(MouseButton.Left);
            Ok(P(rd, 15, 10) == Px.Rgb(200, 10, 30) && rd.History.UndoName == "Recolour", "canvas: recolour samples the colour where the stroke starts");
            // spacing
            Func<double, Document> line = sp => { var ld = Solid(200, 20, 0xFFFFFFFF); var ls = new Stroke(ld, StrokeKind.Brush, new BrushSettings { Size = 6, Hardness = 1, Antialias = false, Spacing = sp }, 0xFF000000); ls.Begin(new Point(10, 10), 1); ls.MoveTo(new Point(190, 10), 1); ls.End("Brush"); return ld; };
            var dense = line(0.15); var sparse = line(2.0);
            int gapsDense = Enumerable.Range(10, 180).Count(x => P(dense, x, 10) == 0xFFFFFFFF), gapsSparse = Enumerable.Range(10, 180).Count(x => P(sparse, x, 10) == 0xFFFFFFFF);
            Ok(gapsDense == 0 && gapsSparse > 60, "brush spacing: 15% is a solid line, 200% leaves gaps between dabs (" + gapsSparse + " px of gaps)");
            // scatter: off the line, and the same every time
            Func<Document> scat = () => { var sd = Solid(200, 60, 0xFFFFFFFF); var ss = new Stroke(sd, StrokeKind.Brush, new BrushSettings { Size = 6, Hardness = 1, Scatter = 2 }, 0xFF000000); ss.Begin(new Point(10, 30), 1); ss.MoveTo(new Point(190, 30), 1); ss.End("Brush"); return sd; };
            var s1 = scat(); var s2 = scat();
            Ok(s1.ActiveLayer.S.SameAs(s2.ActiveLayer.S) && Enumerable.Range(0, 200).Any(x => P(s1, x, 18) != 0xFFFFFFFF || P(s1, x, 42) != 0xFFFFFFFF), "scatter: dabs land off the line (the same way each time)");
            // pressure to opacity
            var pd = Solid(40, 20, 0xFFFFFFFF); var ps = new Stroke(pd, StrokeKind.Brush, new BrushSettings { Size = 10, Hardness = 1, Antialias = false, PressureSize = false, PressureOpacity = true }, 0xFF000000);
            ps.Begin(new Point(20, 10), 0.5); ps.End("Brush");
            Ok(Near(Px.R(P(pd, 20, 10)), 127) <= 2, "pressure to opacity: half pressure, half the paint");
        }

        // ---------------- history: go to any step and back; merge
        static void HistoryPanel()
        {
            var d = Solid(50, 50, 0xFFFFFFFF); var states = new List<Surface> { d.ActiveLayer.S.Clone() };
            for (int i = 0; i < 5; i++) { Ops.FillSelection(d, Px.Rgb(i * 40, 0, 0), "Fill " + i); d.SetSelection(Selection.Rect(50, 50, new PxRect(i, i, 10, 10)), "Select " + i); states.Add(d.ActiveLayer.S.Clone()); }
            var h = d.History; int total = h.Total;
            h.GoTo(2); Ok(h.Position == 2 && h.Total == total && d.ActiveLayer.S.SameAs(states[1]) && d.Sel.Bounds.X == 0, "history: going back several steps at once");
            h.GoTo(7); Ok(h.Position == 7 && d.ActiveLayer.S.SameAs(states[4]) && d.Sel.Bounds.X == 2, "history: and forward again");
            h.GoTo(0); Ok(h.Position == 0 && d.ActiveLayer.S.SameAs(states[0]) && d.Sel == null, "history: back to the start");
            h.GoTo(total); Ok(d.ActiveLayer.S.SameAs(states[5]) && h.RedoCount == 0, "history: back to the newest");
            Ok(h.Step(0).Name == "Fill 0" && h.Step(total - 1).Name == "Select 4", "history: the steps by name, oldest first");
            // the panel
            var c = new Controller(true); var w = c.NewWindow(d);
            w.ShowSideTab(true); Ok(w.HistoryShown && w.HistoryRowCount == total + 1, "history panel: a row for the start and each step");
            w.HistoryGo(3); Ok(h.Position == 3 && w.HistoryRowCount == total + 1, "history panel: clicking a step goes there (later steps stay, to redo)");
            Ops.FillSelection(d, 0xFF00FF00, "Fill"); Ok(w.HistoryRowCount == 5 && h.RedoCount == 0, "history panel: a new step drops the undone ones");
            w.ShowSideTab(false); Ok(!w.HistoryShown, "back to the layers tab");
            // a free transform open when a step is clicked is dropped
            var d2 = Solid(30, 30, 0xFFFFFFFF); var w2 = c.NewWindow(d2); Ops.FillSelection(d2, 0xFF000000, "Fill"); var black = d2.ActiveLayer.S.Clone();
            d2.Sel = Selection.Rect(30, 30, new PxRect(5, 5, 10, 10)); w2.FreeTransform(false); w2.Host.SetTransform(200, 200, 45);
            w2.HistoryGo(1); Ok(!w2.Host.Transforming && d2.ActiveLayer.S.SameAs(black), "history: clicking a step drops an open transform");
        }

        // ---------------- Fade
        static void FadeLastStep()
        {
            var d = Solid(40, 40, 0xFFFFFFFF);
            var st = new Stroke(d, StrokeKind.Brush, new BrushSettings { Size = 20, Hardness = 1, Antialias = false }, 0xFFFF0000); st.Begin(new Point(20, 20), 1); st.End("Brush");
            Ok(FadeOp.CanFade(d), "a brush step can be faded");
            var f = new FadeOp(d); f.Preview(0.25); Ok(P(d, 20, 20) == Px.Lerp(0xFFFFFFFF, 0xFFFF0000, 64), "fade preview");
            f.Cancel(); Ok(P(d, 20, 20) == 0xFFFF0000 && d.History.UndoCount == 1, "fade cancel puts the step back");
            f = new FadeOp(d); var e = f.Commit(0.5);
            Ok(e != null && e.Name == "Fade brush" && P(d, 20, 20) == Px.Lerp(0xFFFFFFFF, 0xFFFF0000, 128) && P(d, 0, 0) == 0xFFFFFFFF && d.History.UndoCount == 2, "fade 50%: half way back, as a step of its own");
            d.History.Undo(); Ok(P(d, 20, 20) == 0xFFFF0000, "undo the fade: the full stroke");
            d.History.Undo(); Ok(P(d, 20, 20) == 0xFFFFFFFF, "undo again: before the stroke");
            d.History.Redo(); d.History.Redo(); Ok(P(d, 20, 20) == Px.Lerp(0xFFFFFFFF, 0xFFFF0000, 128), "redo both");
            Ok(new FadeOp(d).Commit(1) == null && P(d, 20, 20) == Px.Lerp(0xFFFFFFFF, 0xFFFF0000, 128), "fade at 100% changes nothing");
            d.SetSelection(Selection.All(40, 40), "Select all"); Ok(!FadeOp.CanFade(d), "a selection step can't be faded");
            Adjust.AddLayer(d); Ok(!FadeOp.CanFade(d), "a layer step can't be faded");
            // an adjustment, and a merged nudge (patches overlap)
            var a = Solid(20, 20, 0xFF204060); Adjust.Apply(a, AdjustKind.Invert, new AdjustParams()); new FadeOp(a).Commit(0);
            Ok(P(a, 5, 5) == 0xFF204060, "fade 0% takes an adjustment away");
            var c = new Controller(true); var nd = Solid(200, 100, 0xFFFFFFFF); for (int y = 10; y < 30; y++) for (int x = 10; x < 30; x++) nd.ActiveLayer.S[x, y] = 0xFF000000;
            var w = c.NewWindow(nd); w.SelectTool("move"); nd.SetSelection(Selection.Rect(200, 100, new PxRect(10, 10, 20, 20)), "s"); var pre = nd.ActiveLayer.S.Clone();
            w.Host.Nudge(1, 0); w.Host.Nudge(1, 0); new FadeOp(nd).Commit(0);
            Ok(nd.ActiveLayer.S.SameAs(pre), "fade 0% of a merged nudge: exactly the picture before");
        }

        // ---------------- settings: new fields, older files, round trip
        static void Settings12()
        {
            var old = Path.Combine(Dir, "settings.json");
            File.WriteAllText(old, "{\"Look\":\"dark\",\"BrushSize\":33,\"Tool\":\"gradient\"}");
            var s = PaintSettings.Load();
            Ok(s.BrushSize == 33 && s.Tool == "gradient" && s.BrushSpacing == 15 && s.BrushScatter == 0 && s.SelSmooth && s.SelFeather == 0 && s.GradientType == "linear" && s.GradientColors == "secondary" && s.SmudgeStrength == 50 && s.RecolorTolerance == 30 && s.RecolorSample == "start" && s.SideTab == "layers" && s.GradientOpacity == 100, "a 1.1 settings file loads with the new settings' defaults");
            File.WriteAllText(old, "{\"BrushSpacing\":0,\"BrushScatter\":900,\"SelFeather\":-3,\"GradientType\":\"spiral\",\"SmudgeStrength\":0,\"SideTab\":\"x\"}");
            s = PaintSettings.Load();
            Ok(s.BrushSpacing == 1 && s.BrushScatter == 200 && s.SelFeather == 0 && s.GradientType == "linear" && s.SmudgeStrength == 1 && s.SideTab == "layers", "out-of-range values are fixed");
            File.Delete(old);
            var c = new Controller(true); var t = c.MakeToolState();
            t.Brush.Spacing = 0.4; t.Brush.Scatter = 0.25; t.Feather = 6; t.SelSmooth = false; t.GradientRadial = true; t.GradientToTransparent = true; t.GradientOpacity = 0.6; t.SmudgeStrength = 70; t.RecolorTolerance = 12; t.RecolorFromSecondary = true;
            c.SaveToolState(t); var t2 = c.MakeToolState();
            Ok(Math.Abs(t2.Brush.Spacing - 0.4) < 1e-9 && Math.Abs(t2.Brush.Scatter - 0.25) < 1e-9 && t2.Feather == 6 && !t2.SelSmooth && t2.GradientRadial && t2.GradientToTransparent && Math.Abs(t2.GradientOpacity - 0.6) < 1e-9 && t2.SmudgeStrength == 70 && t2.RecolorTolerance == 12 && t2.RecolorFromSecondary, "the new tool settings round-trip");
        }

        // ---------------- UI: menus, options bars, dialogs build; feather on new selections
        static void Ui12()
        {
            var c = new Controller(true); var d = Snaps.Demo(); var w = c.NewWindow(d);
            Ok(MainWindow.MenuNames.Contains("Select") && w.Menu("Select").Items.Count >= 9, "the Select menu builds");
            int errors = 0;
            foreach (var t in new[] { "gradient", "smudge", "recolor" }) { try { w.SelectTool(t); if (w.T.Tool != t) errors++; } catch { errors++; } }
            Ok(errors == 0 && ToolInfo.Get("smudge").IsBrushLike && ToolInfo.Get("recolor").IsBrushLike && Icons.Has("tool-gradient") && Icons.Has("tool-smudge") && Icons.Has("tool-recolor"), "gradient, smudge and recolour tools with their icons and options");
            Ok(ToolInfo.Get("nonsense").Id == "brush", "an unknown tool falls back to the brush");
            w.SelectTool("brush"); Ok(w.BrushMorePanel() != null, "the brush's ... panel builds");
            w.SelectTool("move"); w.FreeTransform(false); Ok(w.Host.Transforming, "free transform from the move tool's bar");
            w.BuildUi(); Ok(w.Host.Transforming, "the window rebuilds (light / dark) while transforming"); w.Host.CancelTransform();
            var sel0 = d.Sel;
            var dlg = new SelectAmountDialog(w, "Grow"); dlg.Amount.Text = "10"; dlg.Preview();
            Ok(d.Sel != sel0 && d.Sel.Bounds.W == sel0.Bounds.W + 20, "Select > Grow shows the result live");
            dlg.Close(); Ok(d.Sel == sel0, "closing it without OK puts the selection back");
            var cr = new ColorRangeDialog(w); cr.Color = d.Comp[0]; cr.SampleImage = true; cr.Fuzz = 5; cr.Preview();
            Ok(d.Sel != null && d.Sel.M[0] == 255, "Select > Colour range previews on the canvas");
            cr.Close(); Ok(d.Sel == sel0, "colour range cancelled: the selection is back");
            Ops.FillSelection(d, 0xFF000000, "Fill selection"); var fd = new FadeDialog(w); fd.Close();
            Ok(d.History.UndoName == "Fill selection", "the Fade dialog cancelled: no step added");
            // feather and smooth from the selection tools' options
            var d2 = Solid(100, 100, 0xFFFFFFFF); var w2 = c.NewWindow(d2); w2.T.Feather = 5; w2.T.SelSmooth = true;
            w2.SelectTool("rect-select"); w2.Host.PointerDown(MouseButton.Left, new Point(20, 20), 1, ModifierKeys.None); w2.Host.PointerMove(new Point(60, 60), 1, ModifierKeys.None); w2.Host.PointerUp(MouseButton.Left);
            Ok(d2.Sel != null && d2.Sel.M[40 * 100 + 40] == 255 && d2.Sel.M[40 * 100 + 20] > 0 && d2.Sel.M[40 * 100 + 20] < 255 && d2.Sel.Bounds.X < 20, "the selection tools' Feather softens a new selection");
            var st = c.StatusJson(); Ok(st.Contains("\"selections\"") && st.Contains("\"version\":\"" + Program.Version + "\""), "status.json keeps its fields");
        }
    }
}
