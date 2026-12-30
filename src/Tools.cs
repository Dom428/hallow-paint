// Hallow Paint - the tools on the canvas: mouse / pen input to the operations in Ops.cs, live previews (selection outlines, shapes
// while dragging, the brush outline), the text box (editable until committed), space-drag panning and Ctrl+wheel zoom.
// v1.2: the free transform's handles, the gradient drag, moving just the selection outline, arrow-key nudges.
// A pen's pressure comes from WPF's stylus points (only when the pen reports it; a mouse always draws at full pressure).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowPaint
{
    public class ToolInfo
    {
        public string Id, Name, Icon, Key, Hint;
        public ToolInfo(string id, string name, string icon, string key, string hint) { Id = id; Name = name; Icon = icon; Key = key; Hint = hint; }
        public static readonly List<ToolInfo> All = new List<ToolInfo> {
            new ToolInfo("rect-select", "Rectangle select", "tool-sel-rect", "S", "Drag to select. Ctrl adds, Alt subtracts, Shift makes a square."),
            new ToolInfo("ellipse-select", "Ellipse select", "tool-sel-ellipse", "S", "Drag to select an ellipse. Ctrl adds, Alt subtracts, Shift makes a circle."),
            new ToolInfo("lasso", "Lasso select", "tool-lasso", "S", "Draw around what you want. Ctrl adds, Alt subtracts."),
            new ToolInfo("wand", "Magic wand", "wand-magic-sparkles", "W", "Click to select similar colours. Ctrl adds, Alt subtracts."),
            new ToolInfo("move", "Move selection", "tool-move", "M", "Drag to move the selected pixels (the whole layer when nothing is selected). Arrow keys nudge 1 px (Shift = 10); Ctrl+T transforms."),
            new ToolInfo("brush", "Brush", "tool-brush", "B", "Left = primary colour, right = secondary. [ and ] change the size."),
            new ToolInfo("pencil", "Pencil", "tool-pencil", "P", "One pixel, exactly the colour, no smoothing."),
            new ToolInfo("eraser", "Eraser", "eraser", "E", "Erases to transparent. [ and ] change the size."),
            new ToolInfo("fill", "Fill", "tool-bucket", "F", "Click to fill similar colours (left = primary, right = secondary)."),
            new ToolInfo("gradient", "Gradient", "tool-gradient", "G", "Drag from where the gradient starts to where it ends. Shift snaps to 45 degrees; right-drag swaps the colours. Custom stops: any colours, each with its own opacity."),
            new ToolInfo("recolor", "Recolour", "tool-recolor", "C", "Paint over a colour to change it to the primary colour, keeping its shading."),
            new ToolInfo("line", "Line", "tool-line", "O", "Drag to draw a line. Shift snaps to 45 degrees."),
            new ToolInfo("arrow", "Arrow", "tool-arrow", "O", "Drag from the tail to the tip."),
            new ToolInfo("rect", "Rectangle", "tool-rect", "U", "Drag to draw. Shift makes a square."),
            new ToolInfo("ellipse", "Ellipse", "tool-ellipse", "U", "Drag to draw. Shift makes a circle."),
            new ToolInfo("text", "Text", "font", "T", "Click to type a new text layer; click its words later to edit them. Ctrl+Enter or clicking elsewhere finishes, Esc cancels."),
            new ToolInfo("picker", "Colour picker", "tool-picker", "K", "Left click = primary colour, right click = secondary."),
            new ToolInfo("clone", "Clone stamp", "tool-stamp", "L", "Alt+click to pick the source, then paint."),
            new ToolInfo("blur", "Blur brush", "droplet", "R", "Paint to blur."),
            new ToolInfo("smudge", "Smudge", "tool-smudge", "R", "Drag to push colours along, like a finger in wet paint."),
            new ToolInfo("pixelate", "Pixelate brush", "tool-pixelate", "R", "Paint to pixelate (blocks line up across strokes)."),
        };
        public static ToolInfo Get(string id) { return All.FirstOrDefault(t => t.Id == id) ?? All.First(t => t.Id == "brush"); }
        public bool IsBrushLike { get { return Id == "brush" || Id == "eraser" || Id == "clone" || Id == "blur" || Id == "pixelate" || Id == "smudge" || Id == "recolor"; } }
    }

    public class ToolState
    {
        public string Tool = "brush";
        public uint Primary = 0xFF000000, Secondary = 0xFFFFFFFF;
        public BrushSettings Brush = new BrushSettings();
        public double Tolerance = 30; public bool Contiguous = true, SampleImage;
        public SelMode SelMode = SelMode.Replace;
        public double ShapeWidth = 4; public Ops.ShapeStyle ShapeStyle = Ops.ShapeStyle.Outline; public bool Antialias = true;
        public Ops.TextStyle Text = new Ops.TextStyle();
        public int BlurStrength = 6, PixelBlock = 12;
        // v1.2
        public double Feather; public bool SelSmooth = true;          // new selections: soft edges (px), anti-aliased ellipse / lasso
        public bool MoveOutline;                                       // the move tool moves the selection outline, not the pixels
        public bool GradientRadial, GradientToTransparent; public double GradientOpacity = 1;
        public double SmudgeStrength = 50, RecolorTolerance = 30; public bool RecolorFromSecondary;
        // v1.5: custom multi-stop gradients; the text tool's alignment
        public bool GradientCustom; public List<GradientStop> GradientStops = Gradients.Default(0xFF000000, 0xFFFFFFFF);
    }

    public class CanvasHost : Grid
    {
        public readonly CanvasView View = new CanvasView();
        readonly Canvas textLayer = new Canvas { IsHitTestVisible = true, ClipToBounds = true };
        public readonly ToolState T;
        public Document Doc { get { return View.Doc; } }
        public event Action<uint, bool> ColorPicked;     // colour, secondary
        public event Action<uint> ColorUsed;             // for recent colours
        public event Action<Point?> Hover;               // image position under the mouse (null = left)
        public event Action Committed;                   // something changed the picture (thumbnails, title)

        // drag state
        string drag; MouseButton button; Point start, cur; bool shift, ctrl, alt;
        Stroke stroke; Ops.PencilStroke pencil; Ops.MoveOp move; List<Point> lasso; Layer moveText;
        Point? cloneSrc; Point? mouseImg; Point mouseDip;
        bool spaceDown, panning; Point panFrom; double panX, panY;
        TextBox textBox; Point textAt;
        // v1.2
        Ops.GradientOp grad; Selection outlineFrom; UndoEntry lastNudge;
        TransformOp xf; string xfMode; int xfUx, xfUy; double xfCx0, xfCy0, xfSx0, xfSy0, xfA0;
        double xfKx0, xfKy0; Point[] xfQuad0, xfMesh0; int xfHandle;   // v1.5: skew / perspective / warp drags
        public event Action TransformChanged;          // the free transform started, moved or ended (the options bar follows)
        public const long LivePreviewPixels = 8L * 1000 * 1000;   // bigger gradients draw when the drag ends

        public CanvasHost(ToolState t)
        {
            T = t; Background = Brushes.Transparent; ClipToBounds = true; Focusable = true; FocusVisualStyle = null;
            Children.Add(View); Children.Add(textLayer);
            View.Overlay = DrawOverlay;
            View.ViewChanged += PlaceTextBox;
            MouseDown += Down; MouseMove += Moved; MouseUp += Up; MouseLeave += (s, e) => { mouseImg = null; if (Hover != null) Hover(null); View.InvalidateVisual(); };
            MouseWheel += Wheel; LostMouseCapture += (s, e) => { if (drag != null && Mouse.LeftButton == MouseButtonState.Released && Mouse.RightButton == MouseButtonState.Released) Finish(); };
            Stylus.SetIsPressAndHoldEnabled(this, false); Stylus.SetIsFlicksEnabled(this, false);
            UpdateCursor();
        }
        public void SetDoc(Document d)
        {
            CommitText(); CancelTransform();
            if (Doc != null) Doc.BeforeEdit = null;
            View.SetDoc(d);
            // a menu command, layer button or anything else that changes the picture finishes the free transform first
            d.BeforeEdit = () => ApplyTransform();
            lastNudge = null;
        }

        public void ToolChanged()
        {
            CommitText(); ApplyTransform(); UpdateCursor(); View.InvalidateVisual();
        }
        // finish what's open on the canvas (typed text, a free transform) before another command
        public void Settle() { CommitText(); ApplyTransform(); }
        public void UpdateCursor()
        {
            if (spaceDown || panning) { Cursor = Cursors.Hand; return; }
            if (xf != null) { Cursor = Cursors.SizeAll; return; }
            var ti = ToolInfo.Get(T.Tool);
            Cursor = ti.IsBrushLike ? Cursors.None : T.Tool == "move" ? Cursors.SizeAll : T.Tool == "text" ? Cursors.IBeam : Cursors.Cross;
        }
        public bool Busy { get { return drag != null; } }

        // ---- keyboard (the window forwards space)
        public void SpaceDown(bool down) { if (spaceDown == down) return; spaceDown = down; if (!down && panning && drag == null) panning = false; UpdateCursor(); }

        // ---- input
        Point Img(MouseEventArgs e) { return View.ToImage(e.GetPosition(View)); }
        double Pressure(MouseEventArgs e)
        {
            if (e.StylusDevice == null) return 1;
            try
            {
                var pts = e.StylusDevice.GetStylusPoints(View);
                if (pts.Count == 0 || !pts.Description.HasProperty(StylusPointProperties.NormalPressure)) return 1;
                return pts[pts.Count - 1].PressureFactor;
            }
            catch { return 1; }
        }
        // all the pen points since the last event (smoother than one per mouse move)
        List<KeyValuePair<Point, double>> Points(MouseEventArgs e)
        {
            var list = new List<KeyValuePair<Point, double>>();
            if (e.StylusDevice != null)
            {
                try
                {
                    var pts = e.StylusDevice.GetStylusPoints(View); bool pr = pts.Description.HasProperty(StylusPointProperties.NormalPressure);
                    foreach (var p in pts) list.Add(new KeyValuePair<Point, double>(View.ToImage(new Point(p.X, p.Y)), pr ? p.PressureFactor : 1));
                }
                catch { list.Clear(); }
            }
            if (list.Count == 0) list.Add(new KeyValuePair<Point, double>(Img(e), 1));
            return list;
        }

        void Down(object sender, MouseButtonEventArgs e)
        {
            if (Doc == null) return;
            Focus();
            if (e.ChangedButton == MouseButton.Middle || (spaceDown && e.ChangedButton == MouseButton.Left))
            {
                panning = true; panFrom = e.GetPosition(this); panX = View.OffX; panY = View.OffY; drag = "pan"; button = e.ChangedButton; CaptureMouse(); UpdateCursor(); e.Handled = true; return;
            }
            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right) return;
            var pts = Points(e);
            if (PointerDown(e.ChangedButton, pts[0].Key, pts[0].Value, Keyboard.Modifiers)) { CaptureMouse(); for (int i = 1; i < pts.Count; i++) PointerMove(pts[i].Key, pts[i].Value, Keyboard.Modifiers); }
            e.Handled = true;
        }
        // a press on the canvas at an image position (the mouse, a pen, or a test). true = a drag started.
        public bool PointerDown(MouseButton b, Point img, double pressure, ModifierKeys mods)
        {
            if (Doc == null || drag != null) return false;
            shift = (mods & ModifierKeys.Shift) != 0; ctrl = (mods & ModifierKeys.Control) != 0; alt = (mods & ModifierKeys.Alt) != 0;
            if (textBox != null && T.Tool == "text") { CommitText(); return false; }
            button = b; start = cur = img; lastNudge = null;
            if (xf != null)
            {
                // free transform: a handle scales, the knob above (or anywhere outside the box) turns, inside moves
                if (b != MouseButton.Left) return false;
                xfMode = HitTransform(img, out xfUx, out xfUy);
                xfCx0 = xf.Cx; xfCy0 = xf.Cy; xfSx0 = xf.Sx; xfSy0 = xf.Sy; xfA0 = xf.Angle; xfKx0 = xf.SkewX; xfKy0 = xf.SkewY;
                xfQuad0 = xf.Quad == null ? null : (Point[])xf.Quad.Clone(); xfMesh0 = xf.Mesh == null ? null : (Point[])xf.Mesh.Clone();
                if (xfMode == "none") return false;
                drag = "xform"; return true;
            }
            uint color = button == MouseButton.Right ? T.Secondary : T.Primary;
            var tool = T.Tool;
            switch (tool)
            {
                case "brush": case "eraser": case "blur": case "pixelate": case "clone": case "smudge": case "recolor":
                    {
                        if (tool == "clone" && alt) { cloneSrc = start; View.InvalidateVisual(); return false; }
                        if (tool == "clone" && cloneSrc == null) { Flash("Alt+click first to pick where to clone from."); return false; }
                        var kind = tool == "brush" ? StrokeKind.Brush : tool == "eraser" ? StrokeKind.Eraser : tool == "blur" ? StrokeKind.Blur : tool == "pixelate" ? StrokeKind.Pixelate
                            : tool == "smudge" ? StrokeKind.Smudge : tool == "recolor" ? StrokeKind.Recolor : StrokeKind.Clone;
                        var bs = Clone(T.Brush); bs.Strength = kind == StrokeKind.Pixelate ? T.PixelBlock : T.BlurStrength;
                        if (kind == StrokeKind.Smudge) { bs.Smudge = T.SmudgeStrength / 100; bs.Opacity = 1; }
                        if (kind == StrokeKind.Recolor) bs.Tolerance = Ops.TolFromPercent(T.RecolorTolerance);
                        stroke = new Stroke(Doc, kind, bs, color);
                        if (kind == StrokeKind.Clone) { stroke.CloneDx = (int)Math.Round(cloneSrc.Value.X - start.X); stroke.CloneDy = (int)Math.Round(cloneSrc.Value.Y - start.Y); }
                        if (kind == StrokeKind.Recolor)
                            stroke.Target = T.RecolorFromSecondary ? (button == MouseButton.Right ? T.Primary : T.Secondary) : Ops.Pick(Doc, Ops.Fl(start.X), Ops.Fl(start.Y), false);
                        Doc.Touch(stroke.Begin(img, pressure)); drag = "stroke"; break;
                    }
                case "gradient":
                    grad = new Ops.GradientOp(Doc); drag = "gradient"; break;
                case "pencil":
                    pencil = new Ops.PencilStroke(Doc, color); Doc.Touch(pencil.To(Ops.Fl(start.X), Ops.Fl(start.Y))); drag = "pencil"; break;
                case "fill":
                    if (Ops.Fill(Doc, Ops.Fl(start.X), Ops.Fl(start.Y), color, T.Tolerance, T.Contiguous, T.SampleImage) != null) { Used(color); Done(); }
                    return false;
                case "picker":
                    {
                        var c = Ops.Pick(Doc, Ops.Fl(start.X), Ops.Fl(start.Y), T.SampleImage);
                        if (ColorPicked != null) ColorPicked(c, button == MouseButton.Right);
                        drag = "pick"; break;
                    }
                case "wand":
                    {
                        var s = Ops.Wand(Doc, Ops.Fl(start.X), Ops.Fl(start.Y), T.Tolerance, T.Contiguous, T.SampleImage);
                        if (s != null) Doc.SetSelection(Selection.Combine(Doc.Sel, s, ModeNow()), "Magic wand");
                        return false;
                    }
                case "move":
                    if (T.MoveOutline)
                    {
                        if (Doc.Sel == null) { Flash("Nothing is selected - \"outline only\" moves the selection's outline."); return false; }
                        outlineFrom = Doc.Sel; drag = "outline"; break;
                    }
                    move = new Ops.MoveOp(Doc); moveText = Doc.Sel == null && !Doc.OnMask && Doc.ActiveLayer.Text != null ? Doc.ActiveLayer : null; drag = "move"; break;
                case "text":
                    StartText(start); return false;
                case "lasso":
                    lasso = new List<Point> { start }; drag = "lasso"; break;
                default:
                    drag = "shape"; break;
            }
            View.InvalidateVisual();
            return true;
        }
        static BrushSettings Clone(BrushSettings b) { return b.Copy(); }
        SelMode ModeNow() { if (ctrl && alt) return SelMode.Intersect; if (ctrl) return SelMode.Add; if (alt) return SelMode.Subtract; return T.SelMode; }

        void Moved(object sender, MouseEventArgs e)
        {
            if (Doc == null) return;
            mouseDip = e.GetPosition(View); mouseImg = View.ToImage(mouseDip);
            if (Hover != null) Hover(mouseImg);
            if (drag == "pan") { var p = e.GetPosition(this); View.PanTo(panX + (p.X - panFrom.X) * View.Scale, panY + (p.Y - panFrom.Y) * View.Scale); return; }
            if (drag == null && xf != null && !spaceDown) { Cursor = TransformCursor(mouseImg.Value); return; }
            if (drag == null) { if (ToolInfo.Get(T.Tool).IsBrushLike) View.InvalidateVisual(); return; }
            if (drag == "stroke") { foreach (var p in Points(e)) PointerMove(p.Key, p.Value, Keyboard.Modifiers); return; }
            PointerMove(mouseImg.Value, 1, Keyboard.Modifiers);
        }
        public void PointerMove(Point img, double pressure, ModifierKeys mods)
        {
            if (Doc == null || drag == null || drag == "pan") return;
            shift = (mods & ModifierKeys.Shift) != 0; alt = (mods & ModifierKeys.Alt) != 0;
            cur = img;
            switch (drag)
            {
                case "xform": TransformDrag(); Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform(); break;
                case "gradient":
                    if (grad.Area.Area <= LivePreviewPixels) Doc.Touch(GradientDraw());
                    View.InvalidateVisual(); break;
                case "outline":
                    Doc.Sel = outlineFrom.Offset((int)Math.Round(cur.X - start.X), (int)Math.Round(cur.Y - start.Y));
                    if (Doc.Sel.IsEmpty) Doc.Sel = null;
                    View.RenderAll(); View.InvalidateVisual(); break;
                case "stroke": Doc.Touch(stroke.MoveTo(img, pressure)); View.InvalidateVisual(); break;
                case "pencil": Doc.Touch(pencil.To(Ops.Fl(cur.X), Ops.Fl(cur.Y))); break;
                case "pick": { var c = Ops.Pick(Doc, Ops.Fl(cur.X), Ops.Fl(cur.Y), T.SampleImage); if (ColorPicked != null) ColorPicked(c, button == MouseButton.Right); break; }
                case "move": Doc.Touch(move.To((int)Math.Round(cur.X - start.X), (int)Math.Round(cur.Y - start.Y))); View.InvalidateVisual(); break;
                case "lasso": if ((cur - lasso[lasso.Count - 1]).Length * View.Zoom >= 2 || View.ViewW == 0) lasso.Add(cur); View.InvalidateVisual(); break;
                default: View.InvalidateVisual(); break;
            }
        }
        void Up(object sender, MouseButtonEventArgs e)
        {
            if (drag == null || e.ChangedButton != button) return;
            Finish(); e.Handled = true;
        }
        public void PointerUp(MouseButton b) { if (drag != null && b == button) Finish(); }
        public TextBox TextEditor { get { return textBox; } }        void Finish()
        {
            var d = drag; drag = null; if (IsMouseCaptured) ReleaseMouseCapture();
            if (d == "pan") { panning = false; UpdateCursor(); return; }
            uint color = button == MouseButton.Right ? T.Secondary : T.Primary;
            switch (d)
            {
                case "stroke": { var en = stroke.End(Ops.StrokeName(stroke.Kind)); if (en != null && (stroke.Kind == StrokeKind.Brush)) Used(color); stroke = null; Done(); break; }
                case "pencil": if (pencil.End() != null) Used(color); pencil = null; Done(); break;
                case "move":
                    if (moveText != null)
                    {
                        // v1.5: a text layer moved as a whole stays editable (its words are drawn again in the new place)
                        int mdx = move.Dx, mdy = move.Dy; var tl = moveText; moveText = null; move.Cancel(); move = null;
                        if (mdx != 0 || mdy != 0) TextLayers.Move(Doc, tl, mdx, mdy, "Move text"); else Doc.TouchAll();
                        Doc.FireStructure(); Done(); break;
                    }
                    move.End(); move = null; Doc.FireStructure(); Done(); break;
                case "xform": FireTransform(); break;
                case "gradient":
                    {
                        var r = GradientDraw(); var en = grad.End(); grad = null; Doc.Touch(r);
                        if (en != null) { Used(color); Done(); }
                        break;
                    }
                case "outline":
                    {
                        var moved = Doc.Sel; Doc.Sel = outlineFrom; outlineFrom = null;
                        int odx = (int)Math.Round(cur.X - start.X), ody = (int)Math.Round(cur.Y - start.Y);
                        if (odx != 0 || ody != 0) Doc.SetSelection(moved, "Move selection outline");
                        Doc.FireStructure(); break;
                    }
                case "lasso":
                    if (lasso.Count >= 3) Doc.SetSelection(Selection.Combine(Doc.Sel, Feathered(Selection.Polygon(Doc.W, Doc.H, lasso, T.SelSmooth)), ModeNow()), "Lasso select");
                    else if (ModeNow() == SelMode.Replace) Doc.SetSelection(null, "Deselect");
                    lasso = null; break;
                case "shape": CommitShape(color); break;
            }
            View.InvalidateVisual();
        }
        void Done() { if (Committed != null) Committed(); }

        // ---- v1.2: gradient
        Point GradientEnd()
        {
            if (!shift) return cur;
            var v = cur - start; double ang = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4); double len = v.Length;
            return new Point(start.X + Math.Cos(ang) * len, start.Y + Math.Sin(ang) * len);
        }
        PxRect GradientDraw()
        {
            if (T.GradientCustom && T.GradientStops != null && T.GradientStops.Count >= 2)
            {
                // v1.5: the custom stops (a right-drag runs them backwards)
                var lut = Gradients.Lut(T.GradientStops); if (button == MouseButton.Right) lut = Gradients.Reversed(lut);
                return grad.Draw(start, GradientEnd(), T.GradientRadial, lut, T.GradientOpacity);
            }
            uint a = button == MouseButton.Right ? T.Secondary : T.Primary, b = button == MouseButton.Right ? T.Primary : T.Secondary;
            if (T.GradientToTransparent) b = Px.WithAlpha(a, 0);
            return grad.Draw(start, GradientEnd(), T.GradientRadial, a, b, T.GradientOpacity);
        }

        // ---- v1.2: free transform
        public bool Transforming { get { return xf != null; } }
        public TransformOp Transform { get { return xf; } }
        void FireTransform() { var h = TransformChanged; if (h != null) h(); }
        // starts a free transform of the selected pixels / the layer (or of the selection outline only); false = nothing to transform
        public bool StartTransform(bool outlineOnly)
        {
            if (Doc == null || drag != null) return false;
            if (xf != null) return true;
            CommitText();
            var t = TransformOp.Start(Doc, outlineOnly);
            if (t == null) { Flash(outlineOnly ? "Select something first - this turns and scales the selection's outline." : "Nothing to transform - this layer is empty."); return false; }
            xf = t; Doc.FireStructure(); UpdateCursor(); View.InvalidateVisual(); FireTransform();
            return true;
        }
        public UndoEntry ApplyTransform()
        {
            if (xf == null || drag == "xform") return null;
            var t = xf; xf = null;
            var e = t.Apply();
            UpdateCursor(); View.InvalidateVisual(); FireTransform();
            if (e != null) Done();
            return e;
        }
        public void CancelTransform()
        {
            if (xf == null) return;
            var t = xf; xf = null; if (drag == "xform") { drag = null; if (IsMouseCaptured) ReleaseMouseCapture(); }
            t.Cancel(); UpdateCursor(); View.InvalidateVisual(); FireTransform();
        }
        // typed values from the options bar (null = leave as it is): width / height in % of the original, angle in degrees
        public void SetTransform(double? widthPct, double? heightPct, double? angleDeg)
        {
            if (xf == null) return;
            if (widthPct.HasValue) xf.Sx = Math.Max(1.0 / xf.Src.W, widthPct.Value / 100);
            if (heightPct.HasValue) xf.Sy = Math.Max(1.0 / xf.Src.H, heightPct.Value / 100);
            if (angleDeg.HasValue) xf.Angle = angleDeg.Value * Math.PI / 180;
            Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform();
        }
        const double RotateKnob = 26;   // DIP from the top edge's middle to the rotate knob
        Point RotateKnobDip()
        {
            var top = View.ToDip(xf.At(0, -1)); var c = View.ToDip(new Point(xf.Cx, xf.Cy)); var dir = top - c;
            if (dir.Length < 1e-6) dir = new Vector(0, -1); dir.Normalize(); return top + dir * RotateKnob;
        }
        static readonly int[][] Handles = { new[] { -1, -1 }, new[] { 0, -1 }, new[] { 1, -1 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { 0, 1 }, new[] { -1, 1 }, new[] { -1, 0 } };
        bool BoxKind { get { return xf.Kind == TransformKind.Free || xf.Kind == TransformKind.Skew; } }
        // what a press at img does: scale / rotate / move (the box), skew (an edge's middle, Skew), corner / mesh (a point of its own,
        // Perspective / Warp); "none" = outside a perspective / warp shape (nothing to turn there)
        string HitTransform(Point img, out int ux, out int uy)
        {
            ux = uy = 0; xfHandle = -1; var dip = View.ToDip(img);
            if (xf.Kind == TransformKind.Perspective && xf.Quad != null)
            {
                for (int k = 0; k < 4; k++) if ((dip - View.ToDip(xf.Quad[k])).Length <= 8) { xfHandle = k; return "corner"; }
                return xf.Inside(img) ? "move" : "none";
            }
            if (xf.Kind == TransformKind.Warp && xf.Mesh != null)
            {
                int best = -1; double bd = 8;
                for (int k = 0; k < 16; k++) { double dd = (dip - View.ToDip(xf.Mesh[k])).Length; if (dd <= bd) { bd = dd; best = k; } }
                if (best >= 0) { xfHandle = best; return "mesh"; }
                return xf.Inside(img) ? "move" : "none";
            }
            if ((dip - RotateKnobDip()).Length <= 9) return "rotate";
            foreach (var h in Handles)
                if ((dip - View.ToDip(xf.At(h[0], h[1]))).Length <= 7)
                {
                    ux = h[0]; uy = h[1];
                    return xf.Kind == TransformKind.Skew && (ux == 0 || uy == 0) ? "skew" : "scale";
                }
            return xf.Inside(img) ? "move" : "rotate";
        }
        Cursor TransformCursor(Point img)
        {
            int ux, uy; var m = HitTransform(img, out ux, out uy);
            if (m == "move") return Cursors.SizeAll;
            if (m == "rotate") return Cursors.Cross;
            if (m == "none") return Cursors.Arrow;
            if (m == "corner" || m == "mesh") return Cursors.Hand;
            if (m == "skew") return uy != 0 ? Cursors.SizeWE : Cursors.SizeNS;
            // the handle's direction on screen, turned with the box
            double a = Math.Atan2(uy, ux) + xf.Angle; int o = ((int)Math.Round(a / (Math.PI / 4)) % 4 + 4) % 4;
            return o == 0 ? Cursors.SizeWE : o == 1 ? Cursors.SizeNWSE : o == 2 ? Cursors.SizeNS : Cursors.SizeNESW;
        }
        void TransformDrag()
        {
            switch (xfMode)
            {
                case "move":
                    {
                        // every kind: the whole shape follows (whole pixels)
                        double ddx = xfCx0 + Math.Round(cur.X - start.X) - xf.Cx, ddy = xfCy0 + Math.Round(cur.Y - start.Y) - xf.Cy;
                        xf.Offset(ddx, ddy); break;
                    }
                case "corner":
                    xf.Quad[xfHandle] = new Point(xfQuad0[xfHandle].X + (cur.X - start.X), xfQuad0[xfHandle].Y + (cur.Y - start.Y)); xf.UpdateKeystone(); break;
                case "mesh":
                    xf.Mesh[xfHandle] = new Point(xfMesh0[xfHandle].X + (cur.X - start.X), xfMesh0[xfHandle].Y + (cur.Y - start.Y)); break;
                case "skew":
                    {
                        // an edge's middle slides along the edge; the opposite edge stays put (the centre moves half way)
                        double c = Math.Cos(xfA0), s = Math.Sin(xfA0), px = cur.X - xfCx0, py = cur.Y - xfCy0;
                        double lx = px * c + py * s, ly = -px * s + py * c;
                        double hw = xf.Src.W * xf.Sx / 2, hh = xf.Src.H * xf.Sy / 2;
                        if (xfUy != 0)
                        {
                            double b0 = xfUy * hh * Math.Tan(xfKx0);                // the opposite edge's middle, along x
                            double t = (b0 - lx) / (2 * xfUy * hh); t = Math.Max(-5.6, Math.Min(5.6, t));   // up to 80 degrees
                            double cxl = (lx + b0) / 2;                             // the centre's new x, in the box's frame
                            xf.SkewX = Math.Atan(t);
                            xf.Cx = xfCx0 + cxl * c; xf.Cy = xfCy0 + cxl * s;
                        }
                        else
                        {
                            double b0 = -xfUx * hw * Math.Tan(xfKy0);
                            double t = (ly - b0) / (2 * xfUx * hw); t = Math.Max(-5.6, Math.Min(5.6, t));
                            double cyl = (ly + b0) / 2;
                            xf.SkewY = Math.Atan(t);
                            xf.Cx = xfCx0 - cyl * s; xf.Cy = xfCy0 + cyl * c;
                        }
                        if (shift) { xf.SkewX = Math.Round(xf.SkewX / (Math.PI / 36)) * (Math.PI / 36); xf.SkewY = Math.Round(xf.SkewY / (Math.PI / 36)) * (Math.PI / 36); }   // 5 degree steps
                        break;
                    }
                case "rotate":
                    {
                        double a1 = Math.Atan2(start.Y - xfCy0, start.X - xfCx0), a2 = Math.Atan2(cur.Y - xfCy0, cur.X - xfCx0);
                        double a = xfA0 + (a2 - a1);
                        if (shift) a = Math.Round(a / (Math.PI / 12)) * (Math.PI / 12);   // Shift: 15 degree steps
                        a = Math.IEEERemainder(a, Math.PI * 2); if (Math.Abs(a) < 1e-9) a = 0;
                        xf.Angle = a; break;
                    }
                case "scale":
                    {
                        // in the box's own frame (as it was when the drag started); the opposite side stays put (Alt: the centre does)
                        double c = Math.Cos(xfA0), s = Math.Sin(xfA0), px = cur.X - xfCx0, py = cur.Y - xfCy0;
                        double lx = px * c + py * s, ly = -px * s + py * c;
                        double hw = xf.Src.W * xfSx0 / 2, hh = xf.Src.H * xfSy0 / 2, nw = hw * 2, nh = hh * 2;
                        if (xfUx != 0) nw = alt ? 2 * lx * xfUx : lx * xfUx + hw;
                        if (xfUy != 0) nh = alt ? 2 * ly * xfUy : ly * xfUy + hh;
                        nw = Math.Max(1, nw); nh = Math.Max(1, nh);
                        if (shift)   // Shift keeps the width : height ratio
                        {
                            if (xfUx != 0 && xfUy != 0) { double k = Math.Max(nw / (2 * hw), nh / (2 * hh)); nw = 2 * hw * k; nh = 2 * hh * k; }
                            else if (xfUx != 0) nh = 2 * hh * nw / (2 * hw);
                            else nw = 2 * hw * nh / (2 * hh);
                        }
                        nw = Math.Max(1, Math.Round(nw)); nh = Math.Max(1, Math.Round(nh));
                        double lcx = 0, lcy = 0;
                        if (!alt) { if (xfUx != 0) lcx = xfUx * (nw / 2 - hw); if (xfUy != 0) lcy = xfUy * (nh / 2 - hh); }
                        xf.Cx = xfCx0 + lcx * c - lcy * s; xf.Cy = xfCy0 + lcx * s + lcy * c;
                        xf.Sx = nw / xf.Src.W; xf.Sy = nh / xf.Src.H; break;
                    }
            }
        }
        // ---- v1.5: the transform's kind and typed values (the options bar)
        public void SetTransformKind(TransformKind k)
        {
            if (xf == null || drag != null) return;
            xf.SetKind(k); Doc.Touch(xf.Preview()); UpdateCursor(); View.InvalidateVisual(); FireTransform();
        }
        public void SetTransformSkew(double? xDeg, double? yDeg) { if (xf == null) return; xf.SetSkew(xDeg, yDeg); Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform(); }
        public void SetTransformKeystone(double? top, double? left) { if (xf == null) return; xf.SetKeystone(top, left); Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform(); }
        public void SetTransformBend(double pct) { if (xf == null) return; xf.SetBend(pct); Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform(); }
        // arrow keys: the free transform moves; otherwise the move tool nudges the selected pixels (or the outline). Presses in a
        // row become one undo step.
        public void Nudge(int dx, int dy)
        {
            if (Doc == null || drag != null) return;
            if (xf != null) { xf.Offset(dx, dy); Doc.Touch(xf.Preview()); View.InvalidateVisual(); FireTransform(); return; }
            if (T.Tool != "move") return;
            UndoEntry e = null; var h = Doc.History;
            if (T.MoveOutline)
            {
                if (Doc.Sel == null) return;
                var was = h.LastDone; Doc.SetSelection(Doc.Sel.Offset(dx, dy), "Nudge selection outline");
                if (h.LastDone != was) e = h.LastDone;
            }
            else
            {
                if (Doc.Sel == null && !Doc.OnMask && Doc.ActiveLayer.Text != null)
                {
                    // v1.5: a text layer nudges as text (still editable)
                    var was = h.LastDone;
                    TextLayers.Move(Doc, Doc.ActiveLayer, dx, dy, "Nudge text"); if (h.LastDone != was) e = h.LastDone;
                }
                else
                {
                    var m = new Ops.MoveOp(Doc) { Name = "Nudge" }; var r = m.To(dx, dy); e = m.End();
                    Doc.Touch(r); Doc.FireStructure();
                }
            }
            if (e == null) return;
            if (lastNudge != null && h.Position >= 2 && h.Position == h.Total && h.Step(h.Position - 2) == lastNudge && lastNudge.Name == e.Name) e = h.MergeLastTwo(e.Name) ?? e;
            lastNudge = e; Done();
        }
        void Used(uint c) { if (ColorUsed != null) ColorUsed(c); }
        void Flash(string msg) { var c = Controller.Current; if (c != null) c.Flash("circle-info", msg, 3); }

        // the dragged box in whole pixels (Shift = square)
        PxRect Box()
        {
            double x0 = start.X, y0 = start.Y, x1 = cur.X, y1 = cur.Y;
            if (shift) { double s = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)); x1 = x0 + Math.Sign(x1 - x0 == 0 ? 1 : x1 - x0) * s; y1 = y0 + Math.Sign(y1 - y0 == 0 ? 1 : y1 - y0) * s; }
            int l = (int)Math.Round(Math.Min(x0, x1)), t = (int)Math.Round(Math.Min(y0, y1)), r = (int)Math.Round(Math.Max(x0, x1)), b = (int)Math.Round(Math.Max(y0, y1));
            return PxRect.LTRB(l, t, r, b);
        }
        // v1.2: the selection tools' Feather setting softens a new selection's edge
        Selection Feathered(Selection s) { if (T.Feather <= 0 || s == null || s.IsEmpty) return s; return SelectOps.Feather(s, T.Feather) ?? s; }
        Point LineEnd()
        {
            if (!shift) return cur;
            var v = cur - start; double ang = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4); double len = v.Length;
            return new Point(start.X + Math.Cos(ang) * len, start.Y + Math.Sin(ang) * len);
        }
        static Point Center(Point p) { return new Point(Math.Floor(p.X) + 0.5, Math.Floor(p.Y) + 0.5); }
        void CommitShape(uint color)
        {
            var tool = T.Tool; UndoEntry en = null;
            uint other = button == MouseButton.Right ? T.Primary : T.Secondary;
            if (tool == "rect-select" || tool == "ellipse-select")
            {
                var b = Box();
                if (b.W < 1 || b.H < 1) { if (ModeNow() == SelMode.Replace) Doc.SetSelection(null, "Deselect"); return; }
                var s = tool == "rect-select" ? Selection.Rect(Doc.W, Doc.H, b) : Selection.Ellipse(Doc.W, Doc.H, b, T.SelSmooth);
                Doc.SetSelection(Selection.Combine(Doc.Sel, Feathered(s), ModeNow()), tool == "rect-select" ? "Rectangle select" : "Ellipse select");
                return;
            }
            if (tool == "line" || tool == "arrow")
            {
                var a = Center(start); var b = Center(LineEnd()); if ((b - a).Length < 1 && tool == "arrow") return;
                en = tool == "line" ? Ops.Line(Doc, a, b, T.ShapeWidth, color, T.Antialias) : Ops.Arrow(Doc, a, b, T.ShapeWidth, color, T.Antialias);
            }
            else if (tool == "rect" || tool == "ellipse")
            {
                var b = Box(); if (b.W < 1 || b.H < 1) return;
                en = Ops.Shape(Doc, tool == "ellipse", b, T.ShapeStyle, T.ShapeWidth, color, other, T.Antialias);
            }
            if (en != null) { Used(color); Done(); }
        }

        void Wheel(object sender, MouseWheelEventArgs e)
        {
            if (Doc == null) return;
            var m = Keyboard.Modifiers;
            if ((m & ModifierKeys.Control) != 0)
            {
                double f = Math.Pow(1.0015, e.Delta);   // smooth: one notch = about 20%
                View.ZoomAt(View.Zoom * f, e.GetPosition(View));
            }
            else if ((m & ModifierKeys.Shift) != 0) View.PanBy(e.Delta * 0.6, 0);
            else View.PanBy(0, e.Delta * 0.6);
            e.Handled = true;
        }

        // ---- the overlay: previews drawn over the canvas (in screen units)
        static readonly Pen Ant1 = MakePen(Colors.Black, null), Ant2 = MakePen(Colors.White, new DashStyle(new double[] { 4, 4 }, 0));
        static Pen MakePen(Color c, DashStyle d) { var p = new Pen(new SolidColorBrush(c), 1); if (d != null) p.DashStyle = d; p.Freeze(); return p; }
        void DrawOverlay(DrawingContext dc)
        {
            if (Doc == null) return;
            var tool = T.Tool;
            // v1.7: an accent frame around the picture while its layer mask is being painted
            if (Doc.OnMask)
            {
                var fr = new Rect(View.ToDip(new Point(0, 0)), View.ToDip(new Point(Doc.W, Doc.H))); fr.Inflate(2.5, 2.5);
                var fp = new Pen(Accent.Brush, 3); fp.Freeze(); dc.DrawRectangle(null, fp, fr);
            }
            if (drag == "shape" || drag == "lasso" || drag == "move")
            {
                if (tool == "rect-select" || tool == "ellipse-select" || (drag == "move" && Doc.Sel != null))
                {
                    var b = drag == "move" ? new PxRect(Doc.Sel.Bounds.X + move.Dx, Doc.Sel.Bounds.Y + move.Dy, Doc.Sel.Bounds.W, Doc.Sel.Bounds.H) : Box();
                    var r = new Rect(View.ToDip(new Point(b.X, b.Y)), View.ToDip(new Point(b.Right, b.Bottom)));
                    if (tool == "ellipse-select" && drag != "move") { var g = new EllipseGeometry(r); dc.DrawGeometry(null, Ant1, g); dc.DrawGeometry(null, Ant2, g); }
                    else { r = new Rect(Math.Round(r.X) + 0.5, Math.Round(r.Y) + 0.5, Math.Round(r.Width), Math.Round(r.Height)); dc.DrawRectangle(null, Ant1, r); dc.DrawRectangle(null, Ant2, r); }
                }
                else if (drag == "lasso" && lasso != null && lasso.Count > 1)
                {
                    var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(View.ToDip(lasso[0]), false, false); c.PolyLineTo(lasso.Skip(1).Select(View.ToDip).ToList(), true, false); }
                    dc.DrawGeometry(null, Ant1, g); dc.DrawGeometry(null, Ant2, g);
                }
                else if (drag == "shape") DrawShapePreview(dc, tool);
            }
            if (drag == "gradient")
            {
                var a = View.ToDip(start); var b = View.ToDip(GradientEnd());
                dc.DrawLine(Ant1, a, b); dc.DrawLine(Ant2, a, b);
                var wp = MakePen(Colors.White, null);
                foreach (var p in new[] { a, b }) { dc.DrawEllipse(null, Ant1, p, 5, 5); dc.DrawEllipse(null, wp, p, 4, 4); }
            }
            if (xf != null) DrawTransform(dc);
            if (tool == "clone" && cloneSrc.HasValue)
            {
                var p = View.ToDip(stroke != null ? new Point(cur.X + stroke.CloneDx, cur.Y + stroke.CloneDy) : cloneSrc.Value);
                var pen = MakePen(Colors.White, null); dc.DrawEllipse(null, Ant1, p, 7, 7); dc.DrawEllipse(null, pen, p, 6, 6);
                dc.DrawLine(Ant1, new Point(p.X - 11, p.Y), new Point(p.X + 11, p.Y)); dc.DrawLine(Ant1, new Point(p.X, p.Y - 11), new Point(p.X, p.Y + 11));
            }
            if (mouseImg.HasValue && ToolInfo.Get(tool).IsBrushLike && !spaceDown && drag != "pan" && xf == null)
            {
                double r = Math.Max(1.5, View.ImageToDip(T.Brush.Size / 2));
                var c = View.ToDip(mouseImg.Value);
                dc.DrawEllipse(null, Ant1, c, r + 0.5, r + 0.5); dc.DrawEllipse(null, MakePen(Colors.White, null), c, r - 0.5 < 0.5 ? 0.5 : r - 0.5, r - 0.5 < 0.5 ? 0.5 : r - 0.5);
                if (r < 4) { dc.DrawLine(Ant1, new Point(c.X - 6, c.Y), new Point(c.X + 6, c.Y)); dc.DrawLine(Ant1, new Point(c.X, c.Y - 6), new Point(c.X, c.Y + 6)); }
            }
        }
        // the free transform's box: the outline, eight square handles and the rotate knob above the top edge
        static readonly Brush HandleFill = MakeBrush(Colors.White), HandleLine = MakeBrush(Color.FromRgb(0x22, 0x22, 0x22));
        static Brush MakeBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        void DrawTransform(DrawingContext dc)
        {
            var pts = xf.Outline().Select(View.ToDip).ToList();
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(pts[0], false, true); c.PolyLineTo(pts.Skip(1).ToList(), true, false); }
            g.Freeze(); dc.DrawGeometry(null, Ant1, g); dc.DrawGeometry(null, Ant2, g);
            var pen = new Pen(HandleLine, 1); pen.Freeze();
            if (xf.Kind == TransformKind.Perspective && xf.Quad != null)
            {
                foreach (var q in xf.Quad) { var p = View.ToDip(q); dc.DrawRectangle(HandleFill, pen, new Rect(Math.Round(p.X) - 4.5, Math.Round(p.Y) - 4.5, 10, 10)); }
                return;
            }
            if (xf.Kind == TransformKind.Warp && xf.Mesh != null)
            {
                // the grid's inner lines (a third and two thirds across and down), then the 16 handles
                var thin = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1); thin.Freeze();
                foreach (var f in new[] { 1 / 3.0, 2 / 3.0 })
                {
                    var a = new List<Point>(); var b = new List<Point>();
                    for (int i = 0; i <= 24; i++) { a.Add(View.ToDip(xf.Map(i / 24.0, f))); b.Add(View.ToDip(xf.Map(f, i / 24.0))); }
                    foreach (var line in new[] { a, b }) { var lg = new StreamGeometry(); using (var c = lg.Open()) { c.BeginFigure(line[0], false, false); c.PolyLineTo(line.Skip(1).ToList(), true, false); } lg.Freeze(); dc.DrawGeometry(null, Ant1, lg); dc.DrawGeometry(null, thin, lg); }
                }
                for (int k = 0; k < 16; k++)
                {
                    var p = View.ToDip(xf.Mesh[k]); bool corner = k == 0 || k == 3 || k == 12 || k == 15;
                    if (corner) dc.DrawRectangle(HandleFill, pen, new Rect(Math.Round(p.X) - 3.5, Math.Round(p.Y) - 3.5, 8, 8));
                    else dc.DrawEllipse(HandleFill, pen, p, 4, 4);
                }
                return;
            }
            var top = View.ToDip(xf.At(0, -1)); var knob = RotateKnobDip();
            dc.DrawLine(pen, top, knob);
            dc.DrawEllipse(HandleFill, pen, knob, 5, 5);
            foreach (var h in Handles)
            {
                var p = View.ToDip(xf.At(h[0], h[1]));
                // Skew: the edge middles are round (they slide the edge); corners still scale
                if (xf.Kind == TransformKind.Skew && (h[0] == 0 || h[1] == 0)) dc.DrawEllipse(HandleFill, pen, p, 4.5, 4.5);
                else dc.DrawRectangle(HandleFill, pen, new Rect(Math.Round(p.X) - 3.5, Math.Round(p.Y) - 3.5, 8, 8));
            }
        }
        void DrawShapePreview(DrawingContext dc, string tool)
        {
            uint color = button == MouseButton.Right ? T.Secondary : T.Primary, other = button == MouseButton.Right ? T.Primary : T.Secondary;
            double w = Math.Max(1, View.ImageToDip(T.ShapeWidth));
            if (tool == "line" || tool == "arrow")
            {
                var a = View.ToDip(Center(start)); var b = View.ToDip(Center(LineEnd()));
                var pen = new Pen(Ops.Solid(color), w) { StartLineCap = PenLineCap.Round, EndLineCap = tool == "arrow" ? PenLineCap.Flat : PenLineCap.Round };
                if (tool == "arrow")
                {
                    var g = Ops.ArrowHead(a, b, w); var v = b - a; double head = Math.Max(View.ImageToDip(10), w * 4);
                    var end = b; if (v.Length > 0.5) { v.Normalize(); end = b - v * head * 0.8; }
                    dc.DrawLine(pen, a, end); dc.DrawGeometry(Ops.Solid(color), null, Ops.ArrowHead(a, b, Math.Max(w, View.ImageToDip(10) / 4)));
                }
                else dc.DrawLine(pen, a, b);
                return;
            }
            if (tool == "rect" || tool == "ellipse")
            {
                var bx = Box(); var outer = new Rect(View.ToDip(new Point(bx.X, bx.Y)), View.ToDip(new Point(bx.Right, bx.Bottom)));
                var inner = outer; if (T.ShapeStyle != Ops.ShapeStyle.Fill && inner.Width > w && inner.Height > w) inner.Inflate(-w / 2, -w / 2);
                Brush fb = T.ShapeStyle == Ops.ShapeStyle.Outline ? null : Ops.Solid(T.ShapeStyle == Ops.ShapeStyle.Fill ? color : other);
                Pen pen = T.ShapeStyle == Ops.ShapeStyle.Fill ? null : new Pen(Ops.Solid(color), w);
                var g = T.ShapeStyle == Ops.ShapeStyle.Fill ? outer : inner;
                if (tool == "ellipse") dc.DrawEllipse(fb, pen, new Point(g.X + g.Width / 2, g.Y + g.Height / 2), g.Width / 2, g.Height / 2); else dc.DrawRectangle(fb, pen, g);
            }
        }

        // ---- text: a live text box over the canvas until it's committed. v1.5: committing makes an editable text layer; clicking on
        // a text layer's words (or Layers > Edit text) opens them again with their own font, size, colour and alignment.
        Layer textEdit; bool textEditWasVisible;   // the text layer being edited (null = new text)
        public event Action TextEditChanged;       // typing started / ended: the window shows the settings in the bar and the colour as primary
        public bool EditingText { get { return textBox != null; } }
        public TextBox TextBoxForTests { get { return textBox; } }
        public Layer EditingTextLayer { get { return textBox == null ? null : textEdit; } }
        void StartText(Point at)
        {
            // Shift+click always starts new text, even over a text layer
            var hit = shift ? null : TextLayers.HitTest(Doc, at);
            if (hit != null) { EditTextLayer(hit); return; }
            textEdit = null;
            OpenTextBox(new Point(Math.Round(at.X), Math.Round(at.Y)), "");
        }
        // opens a text layer for editing (false = it isn't one)
        public bool EditTextLayer(Layer l)
        {
            if (Doc == null || l == null || l.Text == null || drag != null) return false;
            CommitText(); ApplyTransform();
            int i = Doc.Layers.IndexOf(l); if (i < 0) return false;
            if (Doc.Active != i) { Doc.Active = i; Doc.FireStructure(); }
            var t = l.Text;
            T.Text.Font = t.Font; T.Text.Size = t.Size; T.Text.Bold = t.Bold; T.Text.Italic = t.Italic; T.Text.Align = t.Align; T.Antialias = t.Antialias; T.Primary = t.Color;
            textEdit = l; textEditWasVisible = l.Visible;
            l.Visible = false; Doc.TouchAll();   // the words show in the box while they're edited (not twice)
            OpenTextBox(new Point(t.X, t.Y), t.Text);
            return true;
        }
        void OpenTextBox(Point at, string text)
        {
            textAt = at;
            textBox = new TextBox
            {
                AcceptsReturn = true, Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Accent.Brush, Padding = new Thickness(0),
                MinWidth = 24, CaretBrush = Accent.Brush, FocusVisualStyle = null, Text = text ?? ""
            };
            textBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { CancelText(); e.Handled = true; }
                else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { CommitText(); e.Handled = true; }
                else if ((e.Key == Key.B || e.Key == Key.I) && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    if (e.Key == Key.B) T.Text.Bold = !T.Text.Bold; else T.Text.Italic = !T.Text.Italic;   // v1.5
                    StyleText(); if (TextEditChanged != null) TextEditChanged(); e.Handled = true;
                }
            };
            textLayer.Children.Add(textBox); StyleText(); PlaceTextBox();
            textBox.CaretIndex = textBox.Text.Length;
            Dispatcher.BeginInvoke(new Action(() => { if (textBox != null) { textBox.Focus(); Keyboard.Focus(textBox); } }), System.Windows.Threading.DispatcherPriority.Input);
            if (TextEditChanged != null) TextEditChanged();
        }
        // the font, size or colour changed in the tool bar: the open text box follows
        public void StyleText()
        {
            if (textBox == null) return;
            var st = T.Text;
            textBox.FontFamily = new FontFamily(st.Font); textBox.FontSize = Math.Max(1, View.ImageToDip(st.Size));
            textBox.FontWeight = st.Bold ? FontWeights.Bold : FontWeights.Normal; textBox.FontStyle = st.Italic ? FontStyles.Italic : FontStyles.Normal;
            textBox.TextAlignment = TextInfo.Wpf(st.Align);
            textBox.Foreground = Ops.Solid(T.Primary);
            TextOptions.SetTextFormattingMode(textBox, TextFormattingMode.Ideal);
        }
        void PlaceTextBox()
        {
            if (textBox == null) return;
            var p = View.ToDip(textAt);
            Canvas.SetLeft(textBox, p.X - 3); Canvas.SetTop(textBox, p.Y - 1);   // the box's own padding (about 2 px) and border
            textBox.FontSize = Math.Max(1, View.ImageToDip(T.Text.Size));
        }
        // the settings in the bar (and the primary colour) as a text layer's
        public TextInfo TextFromTools(string text, Point at)
        {
            return new TextInfo { Text = text ?? "", Font = T.Text.Font, Size = T.Text.Size, Bold = T.Text.Bold, Italic = T.Text.Italic, Align = T.Text.Align, Color = T.Primary, Antialias = T.Antialias, X = at.X, Y = at.Y };
        }
        public void CommitText()
        {
            if (textBox == null) return;
            var tb = textBox; textBox = null; textLayer.Children.Remove(tb);
            var l = textEdit; textEdit = null;
            if (Doc != null)
            {
                var info = TextFromTools(tb.Text, textAt);
                if (l != null)
                {
                    l.Visible = textEditWasVisible;
                    if (TextLayers.Edit(Doc, l, info, "Edit text")) { Used(T.Primary); Done(); } else Doc.TouchAll();
                }
                else if (TextLayers.Add(Doc, info) != null) { Used(T.Primary); Done(); }
            }
            Focus(); if (TextEditChanged != null) TextEditChanged();
        }
        public void CancelText()
        {
            if (textBox == null) return;
            textLayer.Children.Remove(textBox); textBox = null;
            if (textEdit != null) { textEdit.Visible = textEditWasVisible; textEdit = null; if (Doc != null) Doc.TouchAll(); }
            Focus(); if (TextEditChanged != null) TextEditChanged();
        }
        public void ClearCloneSource() { cloneSrc = null; }
        public Point? CloneSource { get { return cloneSrc; } set { cloneSrc = value; } }
    }
}
