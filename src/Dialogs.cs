// Hallow Paint - dialogs: new image, resize (bicubic, keep aspect), canvas size (anchor), adjustments with a live preview, the colour
// picker (hue / saturation / value + alpha + hex), layer properties. All built in code with the family theme.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowPaint
{
    public class Dlg : Window
    {
        public readonly StackPanel Body = new StackPanel();
        public readonly StackPanel Buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        public Button OkButton;
        public Dlg(Window owner, string title, double width)
        {
            Ui.Prepare(this); Title = title; Width = width; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var dp = new DockPanel { Margin = new Thickness(22, 18, 22, 18) };
            DockPanel.SetDock(Buttons, Dock.Bottom); dp.Children.Add(Buttons); dp.Children.Add(Body);
            Content = dp;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; } };
        }
        public void AddOkCancel(string ok, Func<bool> onOk)
        {
            OkButton = Ui.AccentBtn(ok, () => { if (onOk == null || onOk()) { if (IsVisible) DialogResult = true; } });
            OkButton.IsDefault = true; OkButton.MinWidth = 88;
            var cancel = Ui.GhostBtn("Cancel", null, () => { if (IsVisible) DialogResult = false; }); cancel.Margin = new Thickness(8, 0, 0, 0); cancel.MinWidth = 88;
            Buttons.Children.Add(OkButton); Buttons.Children.Add(cancel);
        }
        public static TextBox NumField(double v) { return new TextBox { Style = Ui.St("Field"), Text = v.ToString(CultureInfo.CurrentCulture), Width = 96 }; }
        public static int Int(TextBox t, int def) { int v; return int.TryParse(t.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out v) ? v : def; }
        public static double Dbl(TextBox t, double def) { double v; return double.TryParse(t.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v) ? v : def; }
        public static UIElement Row(string label, UIElement field, string after)
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text") });
            Grid.SetColumn(field, 1); g.Children.Add(field);
            if (after != null) { var a = new TextBlock { Text = after, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(a, 2); g.Children.Add(a); }
            return g;
        }
        public static ComboBox Combo(string[] items, int sel, double width) { return new ComboBox { Style = Ui.St("Combo"), ItemsSource = items, SelectedIndex = sel, Width = width }; }
    }

    // ---- File > New
    public class NewImageDialog : Dlg
    {
        public readonly TextBox W, H; public readonly ComboBox Bg;
        public int ResultW, ResultH; public uint ResultBg;
        static readonly int[][] Presets = { new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 3840, 2160 }, new[] { 7680, 4320 }, new[] { 1080, 1080 }, new[] { 1280, 720 }, new[] { 800, 600 }, new[] { 256, 256 } };
        public NewImageDialog(Window owner, int w, int h, uint secondary) : base(owner, "New image", 420)
        {
            Body.Children.Add(Ui.Heading("New image"));
            var pre = Combo(new[] { "Custom" }.Concat(Presets.Select(p => p[0] + " x " + p[1] + (p[0] == 7680 ? " (8K)" : p[0] == 3840 ? " (4K)" : ""))).ToArray(), 0, 200);
            W = NumField(w); H = NumField(h);
            pre.SelectionChanged += (s, e) => { if (pre.SelectedIndex > 0) { W.Text = Presets[pre.SelectedIndex - 1][0].ToString(); H.Text = Presets[pre.SelectedIndex - 1][1].ToString(); } };
            Body.Children.Add(Row("Preset", pre, null));
            Body.Children.Add(Row("Width", W, "px")); Body.Children.Add(Row("Height", H, "px"));
            Bg = Combo(new[] { "White", "Transparent", "Secondary colour" }, 0, 200);
            Body.Children.Add(Row("Background", Bg, null));
            AddOkCancel("New", () =>
            {
                ResultW = Int(W, 0); ResultH = Int(H, 0);
                if (ResultW < 1 || ResultH < 1 || ResultW > Surface.MaxSide || ResultH > Surface.MaxSide || (long)ResultW * ResultH > Surface.MaxPixels) { MessageBox.Show(this, "Width and height can be 1 to " + Surface.MaxSide + " px (up to 268 megapixels).", "New image"); return false; }
                ResultBg = Bg.SelectedIndex == 1 ? 0 : Bg.SelectedIndex == 2 ? secondary : 0xFFFFFFFF; return true;
            });
        }
    }

    // ---- Image > Resize
    public class ResizeDialog : Dlg
    {
        readonly MainWindow win; public readonly TextBox Pct, W, H; public readonly CheckBox Keep; public readonly ComboBox Mode; readonly TextBlock info;
        bool inner;
        public ResizeDialog(MainWindow w) : base(w, "Resize image", 440)
        {
            win = w; var d = w.Doc;
            Body.Children.Add(Ui.Heading("Resize image"));
            Body.Children.Add(Ui.Small("Every layer is resampled. Now " + d.W + " x " + d.H + " px."));
            Pct = NumField(100); W = NumField(d.W); H = NumField(d.H);
            Keep = Ui.Switch("Keep the aspect ratio", true, null);
            Mode = Combo(new[] { "Bicubic (best)", "Bilinear", "Nearest neighbour (pixel art)" }, 0, 220);
            info = Ui.Small("");
            Body.Children.Add(new Border { Height = 8 });
            Body.Children.Add(Row("Percentage", Pct, "%")); Body.Children.Add(Row("Width", W, "px")); Body.Children.Add(Row("Height", H, "px"));
            Body.Children.Add(Keep); Body.Children.Add(Row("Resampling", Mode, null)); Body.Children.Add(info);
            Pct.TextChanged += (s, e) => { if (inner) return; double p = Dbl(Pct, 100); inner = true; W.Text = Math.Max(1, (int)Math.Round(d.W * p / 100)).ToString(); H.Text = Math.Max(1, (int)Math.Round(d.H * p / 100)).ToString(); inner = false; Info(); };
            W.TextChanged += (s, e) => { if (inner) return; inner = true; if (Keep.IsChecked == true) H.Text = Math.Max(1, (int)Math.Round(Int(W, d.W) * (double)d.H / d.W)).ToString(); Pct.Text = Math.Round(Int(W, d.W) * 100.0 / d.W, 1).ToString(CultureInfo.CurrentCulture); inner = false; Info(); };
            H.TextChanged += (s, e) => { if (inner) return; inner = true; if (Keep.IsChecked == true) W.Text = Math.Max(1, (int)Math.Round(Int(H, d.H) * (double)d.W / d.H)).ToString(); inner = false; Info(); };
            Info();
            AddOkCancel("Resize", () =>
            {
                int nw = Int(W, 0), nh = Int(H, 0);
                if (nw < 1 || nh < 1 || nw > Surface.MaxSide || nh > Surface.MaxSide || (long)nw * nh > Surface.MaxPixels) { MessageBox.Show(this, "That size isn't possible (1 to " + Surface.MaxSide + " px a side).", "Resize image"); return false; }
                Adjust.ResizeImage(d, nw, nh, (Adjust.Resampling)Mode.SelectedIndex); return true;
            });
        }
        void Info() { long px = (long)Int(W, 0) * Int(H, 0); info.Text = "New size: " + Int(W, 0) + " x " + Int(H, 0) + " px (" + Sizes.Mb(px * 4 * win.Doc.Layers.Count) + " in memory)"; }
        public static void Show(MainWindow w) { w.Host.CommitText(); new ResizeDialog(w).ShowDialog(); }
    }

    // ---- Image > Canvas size
    public class CanvasSizeDialog : Dlg
    {
        public readonly TextBox W, H; public int Anchor = 4; readonly ToggleButton[] anchors = new ToggleButton[9];
        public CanvasSizeDialog(MainWindow w) : base(w, "Canvas size", 440)
        {
            var d = w.Doc;
            Body.Children.Add(Ui.Heading("Canvas size"));
            Body.Children.Add(Ui.Small("Adds transparent space (or cuts the edges off) without resampling. Now " + d.W + " x " + d.H + " px."));
            W = NumField(d.W); H = NumField(d.H);
            Body.Children.Add(new Border { Height = 8 });
            Body.Children.Add(Row("Width", W, "px")); Body.Children.Add(Row("Height", H, "px"));
            var grid = new UniformGrid { Rows = 3, Columns = 3, Width = 114, Height = 114, HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < 9; i++)
            {
                var k = i; var t = new SwitchToggle { Style = Ui.St("Chip"), Margin = new Thickness(2), Padding = new Thickness(0), IsChecked = i == Anchor, ToolTip = "Keep the picture here" };
                t.Content = new Ellipse { Width = 8, Height = 8, Fill = Ui.Res("Muted") };
                t.Click += (s, e) => { Anchor = k; for (int j = 0; j < 9; j++) anchors[j].IsChecked = j == k; };
                anchors[i] = t; grid.Children.Add(t);
            }
            Body.Children.Add(Row("Anchor", grid, null));
            AddOkCancel("Apply", () =>
            {
                int nw = Int(W, 0), nh = Int(H, 0);
                if (nw < 1 || nh < 1 || nw > Surface.MaxSide || nh > Surface.MaxSide || (long)nw * nh > Surface.MaxPixels) { MessageBox.Show(this, "That size isn't possible.", "Canvas size"); return false; }
                Adjust.CanvasSize(d, nw, nh, Anchor); return true;
            });
        }
        public static void Show(MainWindow w) { w.Host.CommitText(); new CanvasSizeDialog(w).ShowDialog(); }
    }

    // ---- the live preview of an adjustment: recomputed (off the UI thread) from a frozen copy whenever a value changes;
    // Cancel puts the original pixels back, OK keeps them as one undo step.
    public class AdjustPreview
    {
        readonly Document d; readonly Surface s, frozen; readonly PxRect r; readonly uint[] original; readonly Selection sel; public readonly bool OnMask;   // v1.7
        public readonly AdjustKind Kind;
        CancellationTokenSource cts; int gen; public bool Synchronous; public int Runs; public double LastMs;
        public bool Pending { get; private set; }
        public AdjustPreview(Document doc, AdjustKind k)
        {
            d = doc; Kind = k; s = doc.Target; OnMask = doc.OnMask; sel = doc.Sel; r = sel == null ? doc.Bounds : sel.Bounds;
            frozen = s.Clone(); original = s.CopyRect(r);
        }
        public PxRect Rect { get { return r; } }
        public int[] AutoRange() { return Effects.AutoRange(frozen, r, sel); }   // v1.6
        public Effects.Shape Shape() { return Effects.Measure(frozen); }
        public void Update(AdjustParams p)
        {
            if (cts != null) cts.Cancel();
            var my = ++gen; var c = new CancellationTokenSource(); cts = c; var pp = p.Clone();
            Pending = true;
            if (Synchronous) { var o = Compute(pp, c.Token); Apply(o, my); return; }
            var ui = Dispatcher.CurrentDispatcher;
            Task.Factory.StartNew(() => Compute(pp, c.Token), c.Token, TaskCreationOptions.None, TaskScheduler.Default)
                .ContinueWith(t => { if (!t.IsCanceled && !t.IsFaulted) ui.BeginInvoke(new Action(() => Apply(t.Result, my))); }, TaskScheduler.Default);
        }
        uint[] Compute(AdjustParams p, CancellationToken tok)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var o = Adjust.Run(Kind, p, frozen, r, tok);
            if (o != null && OnMask) Masks.ToGrey(o);
            if (o != null) Adjust.Mask(o, original, r, sel);
            LastMs = sw.Elapsed.TotalMilliseconds; return o;
        }
        void Apply(uint[] o, int my)
        {
            if (o == null || my != gen || done) return;
            s.PutRect(r, o); d.Touch(r); Runs++; Pending = false;
        }
        bool done;
        public void Commit(AdjustParams p)
        {
            if (cts != null) cts.Cancel();
            var o = Compute(p.Clone(), CancellationToken.None); done = true;
            s.PutRect(r, o);
            d.History.Push(new UndoEntry { Name = Masks.Step(Adjust.Title(Kind), OnMask), Patches = { new RectPatch(s, r, (uint[])original.Clone()) }, Dirty = r });
            d.Touch(r);
        }
        public void Cancel()
        {
            if (cts != null) cts.Cancel(); done = true;
            s.PutRect(r, original); d.Touch(r);
        }
    }

    public class AdjustDialog : Dlg
    {
        public readonly AdjustParams P = new AdjustParams();
        public readonly AdjustPreview Preview; readonly AdjustKind kind;
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        readonly List<Action> resets = new List<Action>();
        public AdjustDialog(MainWindow w, AdjustKind k) : base(w, Adjust.Title(k), k == AdjustKind.Curves || k == AdjustKind.Levels ? 440 : 420)
        {
            kind = k; Preview = new AdjustPreview(w.Doc, k);
            if (w.C.SnapMode) Preview.Synchronous = true;
            soon.Tick += (s, e) => { soon.Stop(); Preview.Update(P); };
            Body.Children.Add(Ui.Heading(Adjust.Title(k)));
            Body.Children.Add(Ui.Small((w.Doc.Sel != null ? "Inside the selection on " : "On ") + (Preview.OnMask ? "the mask of " : "") + "\"" + w.Doc.ActiveLayer.Name + "\" - the picture shows a live preview."));
            Body.Children.Add(new Border { Height = 10 });
            switch (k)
            {
                case AdjustKind.BrightnessContrast:
                    Add("Brightness", -100, 100, 0, v => P.Brightness = v); Add("Contrast", -100, 100, 0, v => P.Contrast = v); break;
                case AdjustKind.HueSaturation:
                    Add("Hue", -180, 180, 0, v => P.Hue = v); Add("Saturation", -100, 100, 0, v => P.Saturation = v); Add("Lightness", -100, 100, 0, v => P.Lightness = v); break;
                case AdjustKind.Levels:
                    {
                        var hist = new Border(); Action draw = () => hist.Child = Histogram(w.Doc.Target, Preview.Rect, 380, 90, Channel);
                        ChannelRow(draw); draw(); Body.Children.Add(hist);
                    }
                    var ib = Add("Input black", 0, 254, 0, v => Cur.InBlack = (int)v); var iw = Add("Input white", 1, 255, 255, v => Cur.InWhite = (int)v);
                    var gm = Add("Gamma x100", 10, 500, 100, v => Cur.Gamma = v / 100); var ob = Add("Output black", 0, 255, 0, v => Cur.OutBlack = (int)v); var ow = Add("Output white", 0, 255, 255, v => Cur.OutWhite = (int)v);
                    channelPicked += () => { var c = Cur; ib(c.InBlack); iw(c.InWhite); gm(Math.Round(c.Gamma * 100)); ob(c.OutBlack); ow(c.OutWhite); };
                    // v1.6: the same range Adjustments > Auto levels uses, to look at and fine-tune
                    AutoButton = Ui.GhostBtn("Auto", "Set input black and white to the darkest and brightest values in use", () => { if (ChannelBox != null) ChannelBox.SelectedIndex = 0; var a = Preview.AutoRange() ?? new[] { 0, 255 }; ib(a[0]); iw(a[1]); Changed(); });
                    AutoButton.Margin = new Thickness(0, 0, 8, 0); Buttons.Children.Add(AutoButton); break;
                case AdjustKind.Curves:
                    {
                        var ce = new CurveEditor(P.Curve, 380, () => Changed()); ChannelRow(() => ce.Use(Cur.Curve, ChannelBrush(Channel))); Body.Children.Add(ce);
                        Body.Children.Add(Ui.Small("Drag the line to bend it. Click adds a point; right-click removes one." + (Preview.OnMask ? "" : " A channel's own curve comes first, then the RGB one.")));
                        resets.Add(() => { P.Curve.Clear(); P.Curve.Add(new[] { 0, 0 }); P.Curve.Add(new[] { 255, 255 }); ce.Use(Cur.Curve, ChannelBrush(Channel)); });
                        break;
                    }
                case AdjustKind.Sharpen:
                    Add("Amount", 0, 300, 100, v => P.Amount = v); Add("Radius", 1, 20, 2, v => P.Radius = v); break;
                case AdjustKind.GaussianBlur:
                    Add("Radius", 0, 100, 4, v => P.Radius = v); P.Radius = 4; break;
                // ---- v1.6 effects
                case AdjustKind.Vignette:
                    Add("Darkness", 0, 100, 60, v => P.Strength = v); Add("Clear middle", 0, 100, 40, v => P.Size = v); Add("Softness", 0, 100, 100, v => P.Softness = v); break;
                case AdjustKind.Noise:
                    {
                        P.Amount = 15; Add("Amount", 0, 100, 15, v => P.Amount = v);
                        var seed = Add("Seed", 1, 9999, 1, v => P.Seed = (int)v);
                        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0), LastChildFill = false };
                        var mono = Ui.Switch("Grey grain (no colour specks)", false, v => { P.Mono = v; Changed(); }); mono.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(mono);
                        var other = Ui.GhostBtn("Another seed", "A different grain (the same seed always gives the same one)", () => { seed(new Random().Next(1, 10000)); Changed(); });
                        DockPanel.SetDock(other, Dock.Right); line.Children.Add(other); Body.Children.Add(line);
                        resets.Add(() => { mono.IsChecked = false; P.Mono = false; });
                        break;
                    }
                case AdjustKind.Outline:
                    P.Color = Px.WithAlpha(w.T.Primary, 255);
                    ShapeNote("an outline"); Add("Width", 1, 100, 4, v => P.Width = v); ColorRow("Outline colour", Add("Opacity", 0, 100, 100, v => P.Opacity = v)); break;
                case AdjustKind.DropShadow:
                    P.Radius = 10; P.Opacity = 50;
                    ShapeNote("a shadow"); Add("Right", -200, 200, 8, v => P.Dx = (int)v); Add("Down", -200, 200, 8, v => P.Dy = (int)v); Add("Blur", 0, 100, 10, v => P.Radius = v);
                    ColorRow("Shadow colour", Add("Opacity", 0, 100, 50, v => P.Opacity = v)); break;
            }
            var reset = Ui.GhostBtn("Reset", "Back to no change", () => { P.Channels = null; foreach (var a in resets) a(); Changed(); }); reset.Margin = new Thickness(0, 0, 8, 0);
            Buttons.Children.Add(reset);
            AddOkCancel("OK", () => { soon.Stop(); Preview.Commit(P); committed = true; return true; });
            Closed += (s, e) => { soon.Stop(); if (!committed) Preview.Cancel(); };
            if (k == AdjustKind.GaussianBlur || k == AdjustKind.Sharpen || k >= AdjustKind.Vignette) Changed();
        }
        public Button AutoButton;
        // ---- v1.7: levels and curves for all three channels together (0) or for red, green or blue alone. Not on a mask, which is only grey.
        public int Channel; public ComboBox ChannelBox; Action channelPicked;
        AdjustParams Cur { get { return P.For(Channel); } }
        static Brush ChannelBrush(int c) { return c == 0 ? (Brush)Accent.Brush : Ops.Solid(c == 1 ? 0xFFE5484D : c == 2 ? 0xFF2FA866 : 0xFF4C8DF6); }
        void ChannelRow(Action show)
        {
            if (Preview.OnMask) return;
            ChannelBox = Combo(new[] { "RGB (all three)", "Red", "Green", "Blue" }, 0, 170);
            ChannelBox.SelectionChanged += (s, e) => { Channel = Math.Max(0, ChannelBox.SelectedIndex); show(); if (channelPicked != null) channelPicked(); };
            Body.Children.Add(Row("Channel", ChannelBox, null));
        }
        // v1.6: outline and shadow need something see-through to land on - say so when the layer has nothing of the kind
        void ShapeNote(string what)
        {
            var m = Preview.Shape(); if (m.MaxAlpha != 0 && m.SeeThrough) return;
            Body.Children.Add(Ui.Small(m.MaxAlpha == 0 ? "This layer is empty, so " + what + " has nothing to follow." : "This layer has no see-through parts, so there is no room for " + what + ". Put the shape on a layer of its own."));
            Body.Children.Add(new Border { Height = 6 });
        }
        // a colour swatch; a see-through colour picked in the colour window goes to the opacity slider
        void ColorRow(string label, Action<double> opacity)
        {
            uint def = P.Color; var sw = new Button { Style = Ui.St("Swatch"), Width = 28, Height = 28, ToolTip = label + " (click to change)", Margin = new Thickness(-14, 0, 0, 0) };   // in line with the sliders
            System.Windows.Automation.AutomationProperties.SetName(sw, label);
            Action show = () => sw.Background = MainWindow.CheckeredColor(P.Color); show();
            sw.Click += (s, e) =>
            {
                var c = ColorDialog.Ask(this, P.Color, label); if (c == null) return;
                P.Color = Px.WithAlpha(c.Value, 255); if (Px.A(c.Value) < 255) opacity(Math.Round(Px.A(c.Value) / 2.55)); show(); Changed();
            };
            resets.Add(() => { P.Color = def; show(); });
            Body.Children.Add(Row(label, sw, null));
        }
        bool committed;
        void Changed() { soon.Stop(); soon.Start(); }
        // gives back a way to move the slider from code (v1.6)
        Action<double> Add(string label, double min, double max, double def, Action<double> set)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text") });
            var sl = new Slider { Style = Ui.St("HFader"), Minimum = min, Maximum = max, Value = def, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            var box = new TextBox { Style = Ui.St("NumBox"), Text = def.ToString(), Margin = new Thickness(10, 0, 0, 0) };
            bool inner = false;
            sl.ValueChanged += (s, e) => { if (inner) return; var v = Math.Round(sl.Value); inner = true; box.Text = v.ToString(); inner = false; set(v); Changed(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { double v; if (double.TryParse(box.Text, out v)) { v = Math.Max(min, Math.Min(max, v)); inner = true; sl.Value = v; box.Text = v.ToString(); inner = false; set(v); Changed(); } e.Handled = true; } };
            Action<double> put = v => { inner = true; sl.Value = v; box.Text = v.ToString(); inner = false; set(v); };
            resets.Add(() => put(def));
            Grid.SetColumn(sl, 1); Grid.SetColumn(box, 2); g.Children.Add(sl); g.Children.Add(box);
            Body.Children.Add(g); return put;
        }
        // the brightness histogram of the area being adjusted (sampled, so it's quick on big pictures)
        static UIElement Histogram(Surface s, PxRect r, double w, double h, int channel)
        {
            var bins = new long[256]; long step = Math.Max(1, r.Area / 400000);
            long n = 0;
            for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x++) { if (n++ % step != 0) continue; uint c = s.P[y * s.W + x]; if (Px.A(c) == 0) continue; bins[channel == 0 ? Px.Luma(c) : (int)(c >> (24 - 8 * channel)) & 255]++; }
            long max = Math.Max(1, bins.Max());
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, h), true, true);
                for (int i = 0; i < 256; i++) c.LineTo(new Point(i * w / 255, h - Math.Sqrt(bins[i] / (double)max) * (h - 4)), true, false);
                c.LineTo(new Point(w, h), true, false);
            }
            g.Freeze();
            var p = new Path { Data = g, Fill = channel == 0 ? Ui.Res("Muted") : ChannelBrush(channel), Opacity = 0.75 };
            return new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(5), Margin = new Thickness(0, 0, 0, 8), Child = new Canvas { Width = w - 10, Height = h, Children = { p }, ClipToBounds = true } };
        }
        public static void Show(MainWindow w, AdjustKind k)
        {
            w.Host.CommitText();
            new AdjustDialog(w, k).ShowDialog();
        }
    }

    // a small curves editor: points in 0..255 both ways
    public class CurveEditor : Border
    {
        List<int[]> pts; Brush line = Accent.Brush; readonly Canvas canvas; readonly double size; readonly Action changed; int dragging = -1;
        public CurveEditor(List<int[]> points, double sz, Action onChange)
        {
            pts = points; size = sz - 10; changed = onChange;
            Background = Ui.Res("Panel"); BorderThickness = new Thickness(1); BorderBrush = Brushes.Transparent; CornerRadius = new CornerRadius(12); Padding = new Thickness(9); Margin = new Thickness(0, 0, 0, 8);
            canvas = new Canvas { Width = size - 10, Height = size * 0.72, Background = Brushes.Transparent, ClipToBounds = false, Cursor = Cursors.Cross };
            Child = canvas;
            canvas.MouseLeftButtonDown += (s, e) =>
            {
                var p = ToCurve(e.GetPosition(canvas)); dragging = Nearest(p);
                if (dragging < 0) { pts.Add(new[] { p[0], p[1] }); pts.Sort((a, b) => a[0].CompareTo(b[0])); dragging = pts.FindIndex(q => q[0] == p[0] && q[1] == p[1]); }
                canvas.CaptureMouse(); Redraw(); changed();
            };
            canvas.MouseMove += (s, e) =>
            {
                if (dragging < 0 || !canvas.IsMouseCaptured) return;
                var p = ToCurve(e.GetPosition(canvas));
                int lo = dragging > 0 ? pts[dragging - 1][0] + 1 : 0, hi = dragging < pts.Count - 1 ? pts[dragging + 1][0] - 1 : 255;
                pts[dragging][0] = Math.Max(lo, Math.Min(hi, p[0])); pts[dragging][1] = p[1]; Redraw(); changed();
            };
            canvas.MouseLeftButtonUp += (s, e) => { dragging = -1; canvas.ReleaseMouseCapture(); };
            canvas.MouseRightButtonDown += (s, e) => { var i = Nearest(ToCurve(e.GetPosition(canvas))); if (i > 0 && i < pts.Count - 1) { pts.RemoveAt(i); Redraw(); changed(); } };
            Redraw();
        }
        public void Use(List<int[]> points, Brush colour) { pts = points; line = colour; dragging = -1; Redraw(); }   // v1.7: another channel
        int[] ToCurve(Point p) { return new[] { (int)Math.Round(Math.Max(0, Math.Min(255, p.X / canvas.Width * 255))), (int)Math.Round(Math.Max(0, Math.Min(255, (1 - p.Y / canvas.Height) * 255))) }; }
        Point ToPoint(double x, double y) { return new Point(x / 255 * canvas.Width, (1 - y / 255) * canvas.Height); }
        int Nearest(int[] p) { for (int i = 0; i < pts.Count; i++) if (Math.Abs(pts[i][0] - p[0]) <= 8 && Math.Abs(pts[i][1] - p[1]) <= 12) return i; return -1; }
        public void Redraw()
        {
            canvas.Children.Clear();
            var grid = Ui.Res("Line");
            for (int i = 1; i < 4; i++) { canvas.Children.Add(new Line { X1 = canvas.Width * i / 4, X2 = canvas.Width * i / 4, Y1 = 0, Y2 = canvas.Height, Stroke = grid }); canvas.Children.Add(new Line { Y1 = canvas.Height * i / 4, Y2 = canvas.Height * i / 4, X1 = 0, X2 = canvas.Width, Stroke = grid }); }
            canvas.Children.Add(new Line { X1 = 0, Y1 = canvas.Height, X2 = canvas.Width, Y2 = 0, Stroke = grid, StrokeDashArray = new DoubleCollection { 3, 3 } });
            var lut = Adjust.CurveLut(pts); var pl = new Polyline { Stroke = line, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
            for (int i = 0; i < 256; i += 5) pl.Points.Add(ToPoint(i, lut[i])); pl.Points.Add(ToPoint(255, lut[255]));
            canvas.Children.Add(pl);
            foreach (var p in pts) { var pt = ToPoint(p[0], p[1]); var e = new Ellipse { Width = 10, Height = 10, Fill = Ui.Res("Text"), Stroke = Ui.Res("Bg"), StrokeThickness = 2 }; Canvas.SetLeft(e, pt.X - 5); Canvas.SetTop(e, pt.Y - 5); canvas.Children.Add(e); }
        }
    }

    // ---- the colour picker: saturation / value square, hue strip, alpha, hex, old / new
    public class ColorDialog : Dlg
    {
        double h, s, v; int a; public uint Result; readonly uint old;
        readonly Image svImg = new Image { Width = 220, Height = 180, Stretch = Stretch.Fill };
        readonly Canvas svCanvas = new Canvas { Width = 220, Height = 180, Cursor = Cursors.Cross };
        readonly Ellipse svMark = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2 };
        readonly Canvas hueCanvas = new Canvas { Width = 22, Height = 180, Cursor = Cursors.Hand };
        readonly Rectangle hueMark = new Rectangle { Width = 26, Height = 4, Stroke = Brushes.White, StrokeThickness = 1.5, Fill = Brushes.Black };
        readonly Slider alpha; readonly TextBox hex; readonly Border newSw, oldSw; bool inner;
        public ColorDialog(Window owner, uint initial, string title) : base(owner, title, 420)
        {
            old = initial; Result = initial; a = Px.A(initial); ToHsv(initial, out h, out s, out v);
            Body.Children.Add(Ui.Heading(title));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            svCanvas.Children.Add(svImg); svCanvas.Children.Add(svMark);
            var svBorder = new Border { Child = svCanvas, BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1) };
            row.Children.Add(svBorder);
            var hueImg = new Image { Width = 22, Height = 180, Stretch = Stretch.Fill, Source = HueStrip() };
            hueCanvas.Children.Add(hueImg); hueCanvas.Children.Add(hueMark); Canvas.SetLeft(hueMark, -2);
            row.Children.Add(new Border { Child = hueCanvas, BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(10, 0, 0, 0) });
            var right = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
            newSw = new Border { Width = 92, Height = 40, CornerRadius = new CornerRadius(6, 6, 0, 0), ToolTip = "New" }; oldSw = new Border { Width = 92, Height = 40, CornerRadius = new CornerRadius(0, 0, 6, 6), ToolTip = "Before (click to go back)", Cursor = Cursors.Hand };
            oldSw.MouseLeftButtonUp += (s2, e) => { a = Px.A(old); ToHsv(old, out h, out s, out v); Sync(true); };
            right.Children.Add(newSw); right.Children.Add(oldSw);
            right.Children.Add(new TextBlock { Text = "Hex", Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 12, 0, 4) });
            hex = new TextBox { Style = Ui.St("Field"), Width = 92 };
            hex.TextChanged += (s2, e) => { if (inner) return; uint c; if (Px.TryHex(hex.Text, out c)) { a = Px.A(c); ToHsv(c, out h, out s, out v); Sync(false); } };
            right.Children.Add(hex);
            row.Children.Add(right);
            Body.Children.Add(row);
            alpha = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 255, Value = a, Width = 220, Focusable = false };
            alpha.ValueChanged += (s2, e) => { if (inner) return; a = (int)Math.Round(alpha.Value); Sync(true); };
            Body.Children.Add(Row("Opacity (alpha)", alpha, null));
            svCanvas.MouseLeftButtonDown += (s2, e) => { svCanvas.CaptureMouse(); SvAt(e.GetPosition(svCanvas)); };
            svCanvas.MouseMove += (s2, e) => { if (svCanvas.IsMouseCaptured) SvAt(e.GetPosition(svCanvas)); };
            svCanvas.MouseLeftButtonUp += (s2, e) => svCanvas.ReleaseMouseCapture();
            hueCanvas.MouseLeftButtonDown += (s2, e) => { hueCanvas.CaptureMouse(); HueAt(e.GetPosition(hueCanvas)); };
            hueCanvas.MouseMove += (s2, e) => { if (hueCanvas.IsMouseCaptured) HueAt(e.GetPosition(hueCanvas)); };
            hueCanvas.MouseLeftButtonUp += (s2, e) => hueCanvas.ReleaseMouseCapture();
            oldSw.Background = MainWindow.CheckeredColor(old);
            AddOkCancel("OK", null);
            Sync(true);
        }
        void SvAt(Point p) { s = Math.Max(0, Math.Min(1, p.X / svCanvas.Width)); v = Math.Max(0, Math.Min(1, 1 - p.Y / svCanvas.Height)); Sync(true); }
        void HueAt(Point p) { h = Math.Max(0, Math.Min(359.9, p.Y / hueCanvas.Height * 360)); Sync(true); }
        void Sync(bool updateHex)
        {
            inner = true;
            Result = Px.WithAlpha(FromHsv(h, s, v), a);
            svImg.Source = SvSquare(h);
            Canvas.SetLeft(svMark, s * svCanvas.Width - 6); Canvas.SetTop(svMark, (1 - v) * svCanvas.Height - 6);
            svMark.Stroke = v > 0.6 && s < 0.4 ? Brushes.Black : Brushes.White;
            Canvas.SetTop(hueMark, h / 360 * hueCanvas.Height - 2);
            newSw.Background = MainWindow.CheckeredColor(Result);
            alpha.Value = a;
            if (updateHex) hex.Text = Px.Hex(Result);
            inner = false;
        }
        static BitmapSource SvSquare(double hue)
        {
            const int W = 110, H = 90; var px = new uint[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) px[y * W + x] = FromHsv(hue, x / (W - 1.0), 1 - y / (H - 1.0));
            var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4); b.Freeze(); return b;
        }
        static BitmapSource HueStrip()
        {
            const int H = 180; var px = new uint[H];
            for (int y = 0; y < H; y++) px[y] = FromHsv(y * 360.0 / H, 1, 1);
            var b = BitmapSource.Create(1, H, 96, 96, PixelFormats.Bgra32, null, px, 4); b.Freeze(); return b;
        }
        public static uint FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; } else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Px.Rgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }
        public static void ToHsv(uint c, out double h, out double s, out double v)
        {
            double r = Px.R(c) / 255.0, g = Px.G(c) / 255.0, b = Px.B(c) / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
            v = mx; s = mx == 0 ? 0 : d / mx; h = 0;
            if (d > 0) { if (mx == r) h = 60 * (((g - b) / d) % 6); else if (mx == g) h = 60 * ((b - r) / d + 2); else h = 60 * ((r - g) / d + 4); }
            if (h < 0) h += 360;
        }
        public static uint? Ask(Window owner, uint initial, string title)
        {
            var d = new ColorDialog(owner, initial, title);
            return d.ShowDialog() == true ? d.Result : (uint?)null;
        }
    }

    // ---- layer properties: name, visible, opacity, blend mode
    public class LayerDialog : Dlg
    {
        public class Props { public string Name; public int Opacity; public BlendMode Mode; public bool Visible; public int Delay = Layer.DefaultDelay; }
        public readonly TextBox NameBox, DelayBox; public Props Result;
        public LayerDialog(Window owner, Layer l) : base(owner, "Layer properties", 420)
        {
            Body.Children.Add(Ui.Heading("Layer properties"));
            NameBox = new TextBox { Style = Ui.St("Field"), Text = l.Name, Width = 240 };
            Body.Children.Add(Row("Name", NameBox, null));
            var vis = Ui.Switch("Visible", l.Visible, null);
            var op = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = Math.Round(l.Opacity / 2.55), Width = 190, Focusable = false };
            var opText = new TextBlock { Text = op.Value + "%", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            op.ValueChanged += (s, e) => opText.Text = Math.Round(op.Value) + "%";
            var opRow = new StackPanel { Orientation = Orientation.Horizontal }; opRow.Children.Add(op); opRow.Children.Add(opText);
            Body.Children.Add(Row("Opacity", opRow, null));
            var mode = Combo(Blend.Titles, (int)l.Mode, 190);
            Body.Children.Add(Row("Blend mode", mode, null));
            // v1.5: how long this layer shows as a frame of an animated GIF
            DelayBox = NumField(l.Delay); DelayBox.ToolTip = "Used when the layers are saved as the frames of an animated GIF (Layers > Animation)";
            Body.Children.Add(Row("Frame delay", DelayBox, "ms"));
            Body.Children.Add(vis);
            AddOkCancel("OK", () =>
            {
                double dl; int delay = double.TryParse(DelayBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out dl) && !double.IsNaN(dl) ? (int)Math.Round(Math.Max(10, Math.Min(60000, dl))) : l.Delay;
                Result = new Props { Name = string.IsNullOrWhiteSpace(NameBox.Text) ? l.Name : NameBox.Text.Trim(), Opacity = (int)Math.Round(op.Value * 2.55), Mode = (BlendMode)mode.SelectedIndex, Visible = vis.IsChecked == true, Delay = delay };
                return true;
            });
            Loaded += (s, e) => { NameBox.Focus(); NameBox.SelectAll(); };
        }
        public static Props Ask(Window owner, Layer l) { var d = new LayerDialog(owner, l); return d.ShowDialog() == true ? d.Result : null; }
    }

    // a label, slider and number box in one row (the v1.2 dialogs)
    public static class SliderField
    {
        public static UIElement Make(string label, double min, double max, double value, Action<double> changed, out Slider slider)
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text") });
            var sl = new Slider { Style = Ui.St("HFader"), Minimum = min, Maximum = max, Value = value, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            var box = new TextBox { Style = Ui.St("NumBox"), Text = value.ToString(), Margin = new Thickness(10, 0, 0, 0) };
            bool inner = false;
            sl.ValueChanged += (s, e) => { if (inner) return; var v = Math.Round(sl.Value); inner = true; box.Text = v.ToString(); inner = false; changed(v); };
            box.KeyDown += (s, e) => { if (e.Key != Key.Enter) return; double v; if (double.TryParse(box.Text, out v)) { v = Math.Max(min, Math.Min(max, v)); inner = true; sl.Value = v; box.Text = v.ToString(); inner = false; changed(v); } e.Handled = true; };
            Grid.SetColumn(sl, 1); Grid.SetColumn(box, 2); g.Children.Add(sl); g.Children.Add(box);
            slider = sl; return g;
        }
    }

    // ---- v1.2: Select > Grow / Shrink / Border / Feather - one amount in px, shown live on the canvas
    public class SelectAmountDialog : Dlg
    {
        readonly Document doc; readonly Selection orig; public readonly string Kind; public readonly TextBox Amount;
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        bool committed;
        public SelectAmountDialog(MainWindow w, string kind) : base(w, kind + " selection", 420)
        {
            doc = w.Doc; orig = doc.Sel; Kind = kind;
            Body.Children.Add(Ui.Heading(kind + " selection"));
            Body.Children.Add(Ui.Small(kind == "Grow" ? "Makes the selection bigger on every side. Corners come out round and the new edge is smooth."
                : kind == "Shrink" ? "Makes the selection smaller on every side. Edges along the canvas border stay where they are."
                : kind == "Border" ? "Selects a band along the selection's edge - half outside it, half inside."
                : "Softens the edge, so changes fade out instead of stopping at a hard line."));
            Body.Children.Add(new Border { Height = 8 });
            Amount = NumField(kind == "Border" ? 8 : 4);
            Body.Children.Add(Row(kind == "Border" ? "Width" : kind == "Feather" ? "Radius" : kind + " by", Amount, "px"));
            Amount.TextChanged += (s, e) => { soon.Stop(); soon.Start(); };
            soon.Tick += (s, e) => { soon.Stop(); Preview(); };
            AddOkCancel("OK", () =>
            {
                soon.Stop(); var r = Result(); doc.Sel = orig; committed = true;
                if (r != orig) doc.SetSelection(r, kind + " selection"); else doc.FireStructure();
                return true;
            });
            Closed += (s, e) => { soon.Stop(); if (!committed) { doc.Sel = orig; doc.FireStructure(); } };
            Loaded += (s, e) => { Amount.Focus(); Amount.SelectAll(); };
            Preview();
        }
        public double Value { get { return Math.Max(0, Math.Min(500, Dbl(Amount, 0))); } }
        public Selection Result()
        {
            double v = Value;
            switch (Kind)
            {
                case "Grow": return SelectOps.Grow(orig, v);
                case "Shrink": return SelectOps.Shrink(orig, v);
                case "Border": return SelectOps.Border(orig, v);
                default: return SelectOps.Feather(orig, v);
            }
        }
        public void Preview() { doc.Sel = Result(); doc.FireStructure(); }
        public static void Show(MainWindow w, string kind)
        {
            w.Host.Settle();
            if (w.Doc.Sel == null) { w.C.Flash("circle-info", "Select something first.", 2.5); return; }
            new SelectAmountDialog(w, kind).ShowDialog();
        }
    }

    // ---- v1.2: Select > Colour range - every pixel near a colour, anywhere in the picture (soft edges optional), shown live
    public class ColorRangeDialog : Dlg
    {
        readonly MainWindow win; readonly Document doc; readonly Selection orig;
        public uint Color; public double Fuzz = 20; public bool Soft = true, SampleImage; public SelMode Mode = SelMode.Replace;
        readonly Border swatch; readonly TextBlock info;
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        bool committed;
        public ColorRangeDialog(MainWindow w) : base(w, "Colour range", 440)
        {
            win = w; doc = w.Doc; orig = doc.Sel; Color = w.T.Primary; SampleImage = w.T.SampleImage;
            Body.Children.Add(Ui.Heading("Select by colour range"));
            Body.Children.Add(Ui.Small("Selects every pixel close to the colour, wherever it is in the picture. The canvas shows the selection as you go."));
            Body.Children.Add(new Border { Height = 8 });
            swatch = new Border { Width = 40, Height = 26, CornerRadius = new CornerRadius(9), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            var colRow = new StackPanel { Orientation = Orientation.Horizontal };
            colRow.Children.Add(swatch);
            var prim = Ui.GhostBtn("Primary", "Use the primary colour", () => { Color = win.T.Primary; Changed(); }); prim.Margin = new Thickness(8, 0, 0, 0);
            var sec = Ui.GhostBtn("Secondary", "Use the secondary colour", () => { Color = win.T.Secondary; Changed(); });
            var pick = Ui.GhostBtn("Choose...", "Pick any colour", () => { var c = ColorDialog.Ask(this, Color, "Colour range"); if (c.HasValue) { Color = c.Value; Changed(); } });
            colRow.Children.Add(prim); colRow.Children.Add(sec); colRow.Children.Add(pick);
            Body.Children.Add(Row("Colour", colRow, null));
            Slider sl; Body.Children.Add(SliderField.Make("Fuzziness", 0, 100, Fuzz, v => { Fuzz = v; Changed(); }, out sl));
            var sample = Combo(new[] { "Layer", "Image (all layers)" }, SampleImage ? 1 : 0, 190); sample.SelectionChanged += (s, e) => { SampleImage = sample.SelectedIndex == 1; Changed(); };
            Body.Children.Add(Row("Sample", sample, null));
            var mode = Combo(new[] { "Replace", "Add", "Subtract", "Intersect" }, 0, 190); mode.SelectionChanged += (s, e) => { Mode = (SelMode)Math.Max(0, mode.SelectedIndex); Changed(); };
            Body.Children.Add(Row("Selection", mode, null));
            Body.Children.Add(Ui.Switch("Soft edges (nearly matching colours are partly selected)", Soft, v => { Soft = v; Changed(); }));
            info = Ui.Small(""); Body.Children.Add(info);
            soon.Tick += (s, e) => { soon.Stop(); Preview(); };
            AddOkCancel("Select", () =>
            {
                soon.Stop(); var r = Result(); doc.Sel = orig; committed = true;
                doc.SetSelection(r, "Colour range"); doc.FireStructure(); return true;
            });
            Closed += (s, e) => { soon.Stop(); if (!committed) { doc.Sel = orig; doc.FireStructure(); } };
            Preview();
        }
        void Changed() { soon.Stop(); soon.Start(); }
        public Selection Result()
        {
            var px = SampleImage ? doc.Comp : doc.Target.P;
            var s = SelectOps.ColorRange(px, doc.W, doc.H, Color, Fuzz, Soft);
            if (s == null) return Mode == SelMode.Replace || Mode == SelMode.Intersect ? null : orig;
            return Selection.Combine(orig, s, Mode);
        }
        public void Preview()
        {
            swatch.Background = MainWindow.CheckeredColor(Color);
            var r = Result(); doc.Sel = r; doc.FireStructure();
            long n = 0; if (r != null) foreach (var b in r.M) if (b >= 128) n++;
            info.Text = r == null ? "Nothing matches - try more fuzziness." : "Selects " + n.ToString("N0") + " pixels (" + Math.Round(100.0 * n / ((long)doc.W * doc.H), 1) + "% of the picture).";
        }
        public static void Show(MainWindow w) { w.Host.Settle(); new ColorRangeDialog(w).ShowDialog(); }
    }

    // ---- v1.2: Edit > Fade - the last painting / adjustment step mixed back towards the picture before it, shown live
    public class FadeDialog : Dlg
    {
        public readonly FadeOp Op; public double Amount = 50;
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        bool committed;
        public FadeDialog(MainWindow w) : base(w, "Fade", 420)
        {
            Op = new FadeOp(w.Doc);
            Body.Children.Add(Ui.Heading("Fade " + Op.StepName.ToLowerInvariant()));
            Body.Children.Add(Ui.Small("Mixes the last step back towards the picture before it. 100% keeps the step as it is, 0% takes it away."));
            Body.Children.Add(new Border { Height = 8 });
            Slider sl; Body.Children.Add(SliderField.Make("Opacity", 0, 100, Amount, v => { Amount = v; soon.Stop(); soon.Start(); }, out sl));
            soon.Tick += (s, e) => { soon.Stop(); Op.Preview(Amount / 100); };
            AddOkCancel("Fade", () => { soon.Stop(); Op.Commit(Amount / 100); committed = true; return true; });
            Closed += (s, e) => { soon.Stop(); if (!committed) Op.Cancel(); };
            Op.Preview(Amount / 100);
        }
        public static void Show(MainWindow w) { new FadeDialog(w).ShowDialog(); }
    }
}
