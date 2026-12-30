// Hallow Paint - the main window: menus, the tool palette, tool options, the canvas (with optional rulers), colours and layers on
// the right, the status bar. v1.4: several pictures per window in tabs, and a start page (recent pictures with thumbnails) - see
// Tabs.cs; File > New window adds windows (all in one process).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowPaint
{
    public partial class MainWindow : Window
    {
        public readonly Controller C;
        public Document Doc { get; private set; }
        public readonly ToolState T;
        public readonly CanvasHost Host;
        readonly Dictionary<string, ToggleButton> toolButtons = new Dictionary<string, ToggleButton>();
        readonly WrapPanel options = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };   // v1.2: wraps in narrow windows
        readonly StackPanel layerList = new StackPanel(); Layer shownLayer;
        Slider layerOpacity; ComboBox layerBlend; TextBlock layerOpacityText;
        Border primarySw, secondarySw; TextBox hexBox; WrapPanel recentPanel;
        TextBlock stTool, stPos, stSel, stSize, stZoom, stMem, zoomText;
        Ruler rulerH, rulerV; Border rulerCorner;
        readonly DispatcherTimer thumbSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        public bool ClosingForQuit;
        public bool Untouched { get { return Doc.Path == null && !Doc.Dirty && Doc.History.UndoCount == 0; } }

        public MainWindow(Controller c, Document d)
        {
            C = c; T = c.MakeToolState();
            Host = new CanvasHost(T);
            Host.ColorPicked += (col, sec) => { if (sec) T.Secondary = col; else T.Primary = col; RefreshColors(); };
            Host.ColorUsed += col => { C.S.AddRecentColor(col); C.SaveSettingsSoon(); RefreshRecent(); };
            Host.Hover += p => { if (stPos != null) stPos.Text = p.HasValue && Doc != null && p.Value.X >= 0 && p.Value.Y >= 0 && p.Value.X < Doc.W && p.Value.Y < Doc.H ? Ops.Fl(p.Value.X) + ", " + Ops.Fl(p.Value.Y) : ""; if (rulerH != null) { rulerH.Mouse = p; rulerV.Mouse = p; rulerH.InvalidateVisual(); rulerV.InvalidateVisual(); } };
            Host.Committed += () => { thumbSoon.Stop(); thumbSoon.Start(); };
            Host.View.ViewChanged += RefreshZoom;
            Host.TransformChanged += OnTransformChanged;
            Host.TextEditChanged += () => { RefreshColors(); if (T.Tool == "text") BuildOptions(); };   // v1.5
            thumbSoon.Tick += (s, e) => { thumbSoon.Stop(); RefreshThumbs(); };
            Title = "Hallow Paint"; Width = c.S.WinW; Height = c.S.WinH; MinWidth = 820; MinHeight = 560;
            if (c.S.WinMax && !c.SnapMode) WindowState = System.Windows.WindowState.Maximized;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            AllowDrop = true; Drop += OnDrop; DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            PreviewKeyDown += OnKey; PreviewKeyUp += (s, e) => { if (e.Key == Key.Space) Host.SpaceDown(false); };
            Deactivated += (s, e) => Host.SpaceDown(false);
            Closing += OnClosing; Closed += (s, e) => C.WindowClosed(this);
            Activated += (s, e) => C.LastActive = this;
            BuildUi();
            if (d != null) AddTab(d); else ShowStart();   // v1.4: no picture = the start page
        }

        // the active tab's picture becomes d (a window on the start page gets a new tab)
        public void SetDoc(Document d)
        {
            if (cur == null) { AddTab(d); return; }
            Host.Settle(); cur.Doc = d; cur.HasView = false; Attach(cur);
        }
        // shows a tab's picture (t = null: the start page's placeholder)
        void Attach(PaintTab t)
        {
            var d = t != null ? t.Doc : Placeholder();
            if (Doc != null) { Doc.Structure -= OnStructure; Doc.History.Changed -= OnHistory; }
            Doc = d; d.History.SetCap(C.S.UndoCapBytes);
            d.Structure += OnStructure; d.History.Changed += OnHistory;
            Host.SetDoc(d);
            if (t != null) Host.View.Restore(t.HasView, t.Zoom, t.OffX, t.OffY, t.Fitted);
            RefreshAll(); ApplyMode();
            if (t != null && d.OpenNote != null) { C.Flash("triangle-exclamation", d.OpenNote, 6); d.OpenNote = null; }   // v1.7
            C.WriteStatus(false);
        }
        void OnStructure()
        {
            RefreshLayers(); RefreshStatus();
            // v1.5: the text bar follows the picked layer (only when a different layer is picked - not while a slider restyles it)
            if (T.Tool == "text" && !Host.EditingText && Doc != null && Doc.ActiveLayer != textBarLayer) BuildOptions();
            if (MaskState != maskBar) BuildOptions();   // v1.7
        }
        int maskBar; int MaskState { get { return Doc == null || !Doc.OnMask ? 0 : Doc.ActiveLayer.MaskOff ? 2 : 1; } }   // v1.7: on the layer / on its mask / on a mask that is off
        Layer textBarLayer;
        void OnHistory() { RefreshTitle(); RefreshStatus(); thumbSoon.Stop(); thumbSoon.Start(); C.WriteStatus(false); RefreshHistory(); }
        public void RefreshAll() { RefreshTitle(); RefreshLayers(); RefreshColors(); RefreshRecent(); RefreshStatus(); RefreshZoom(); RefreshHistory(); SelectTool(T.Tool); }

        // ================================================================ layout
        public void BuildUi()
        {
            Ui.Prepare(this);
            var old = Host.Parent as Panel; if (old != null) old.Children.Remove(Host);
            var oldBar = options.Parent as Border; if (oldBar != null) oldBar.Child = null;
            Host.View.BackColor = Look.IsLight ? 0xFFE0E3E7 : 0xFF0B0C0E;
            // v1.1: borderless panels - the options bar, tool palette, colours and layers are cards on the window's background
            var outer = new DockPanel { LastChildFill = true };
            outer.Children.Add(Docked(MenuBar(), System.Windows.Controls.Dock.Top));
            outer.Children.Add(Docked(TabStrip(), System.Windows.Controls.Dock.Top));   // v1.4
            var work = new Grid(); outer.Children.Add(work);
            var root = new DockPanel { LastChildFill = true }; editor = root; work.Children.Add(root);
            startHost = new Border(); work.Children.Add(startHost);
            root.Children.Add(Docked(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Margin = new Thickness(8, 0, 8, 8), Padding = new Thickness(14, 6, 14, 6), MinHeight = 44, Child = options }, System.Windows.Controls.Dock.Top));
            root.Children.Add(Docked(StatusBar(), System.Windows.Controls.Dock.Bottom));
            root.Children.Add(Docked(ToolPalette(), System.Windows.Controls.Dock.Left));
            root.Children.Add(Docked(SidePanel(), System.Windows.Controls.Dock.Right));
            // canvas + rulers (rounded like the cards around it)
            var g = new Grid { Margin = new Thickness(8, 0, 8, 8) };
            g.SizeChanged += (s, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 16, 16);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition());
            rulerH = new Ruler(Host.View, true); rulerV = new Ruler(Host.View, false); rulerCorner = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 1, 1) };
            Grid.SetColumn(rulerH, 1); Grid.SetRow(rulerV, 1); Grid.SetColumn(Host, 1); Grid.SetRow(Host, 1);
            g.Children.Add(rulerCorner); g.Children.Add(rulerH); g.Children.Add(rulerV); g.Children.Add(Host);
            root.Children.Add(g);
            Content = outer;
            ApplyRulers();
            if (Doc != null) { RefreshAll(); ApplyMode(); }
        }
        static UIElement Docked(UIElement e, System.Windows.Controls.Dock d) { DockPanel.SetDock(e, d); return e; }
        void ApplyRulers() { var v = C.S.Rulers ? Visibility.Visible : Visibility.Collapsed; rulerH.Visibility = v; rulerV.Visibility = v; rulerCorner.Visibility = v; }

        // ---- menus (flat buttons that open a menu, like the other Hallow apps)
        UIElement MenuBar()
        {
            var bar = new DockPanel { Margin = new Thickness(8, 6, 10, 6), LastChildFill = false };
            var logo = new Image { Source = Program.AppIcon(), Width = 20, Height = 20, Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            bar.Children.Add(logo);
            foreach (var m in MenuNames)
            {
                var name = m; var b = new Button { Content = m, Style = Ui.St("MenuBtn") }; menuButtons[m] = b;
                b.Click += (s, e) => { Host.Settle(); var cm = Menu(name); cm.PlacementTarget = b; cm.Placement = PlacementMode.Bottom; cm.IsOpen = true; };
                bar.Children.Add(b);
            }
            // v1.1: three quiet icon buttons and the zoom (its menu has zoom in / out, fit, actual pixels and the presets)
            var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
            var editIcons = new StackPanel { Orientation = Orientation.Horizontal }; right.Children.Add(editIcons); menuEditIcons = editIcons;   // v1.4: hidden on the start page
            editIcons.Children.Add(Ui.IconBtn("rotate-left", "Undo (Ctrl+Z)", () => Undo()));
            editIcons.Children.Add(Ui.IconBtn("arrow-rotate-right", "Redo (Ctrl+Y)", () => Redo()));
            zoomText = new TextBlock { MinWidth = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var zoomRow = new StackPanel { Orientation = Orientation.Horizontal };
            zoomRow.Children.Add(zoomText);
            zoomRow.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L4,4 L8,0"), Stroke = Ui.Res("Muted"), StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 1, 0, 0) });
            var zb = new Button { Content = zoomRow, Style = Ui.St("Flat"), ToolTip = "Zoom", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(4, 0, 4, 0) };
            zoomText.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = zb });
            zb.Click += (s, e) =>
            {
                var cm = new ContextMenu();
                cm.Items.Add(Item("Zoom in", "Ctrl+=", "magnifying-glass-plus", () => Host.View.ZoomStep(1)));
                cm.Items.Add(Item("Zoom out", "Ctrl+-", "magnifying-glass-minus", () => Host.View.ZoomStep(-1)));
                cm.Items.Add(Item("Fit in window", "Ctrl+0", "expand", () => Host.View.Fit(true)));
                cm.Items.Add(Item("Actual pixels", "Ctrl+1", "image", () => Host.View.ActualSize()));
                cm.Items.Add(new Separator());
                foreach (var z in new[] { 12.5, 25, 50, 100, 200, 400, 800, 1600, 3200 }) { var zz = z; cm.Items.Add(Item(zz + "%", null, null, () => Host.View.ZoomAt(zz / 100, Center()))); }
                cm.PlacementTarget = zb; cm.Placement = PlacementMode.Bottom; cm.IsOpen = true;
            };
            editIcons.Children.Add(zb);
            right.Children.Add(Ui.IconBtn("gear", "Settings", () => C.OpenSettings(this)));
            bar.Children.Add(right);
            return new Border { Background = Ui.Res("Bg"), Child = bar };
        }
        Point Center() { return new Point(Host.ActualWidth / 2, Host.ActualHeight / 2); }

        public static MenuItem Item(string text, string keys, string icon, Action click)
        {
            var g = new Grid { MinWidth = 210 };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            if (keys != null) { var k = new TextBlock { Text = keys, Foreground = Ui.Res("Muted"), Margin = new Thickness(24, 0, 0, 0), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(k, 1); g.Children.Add(k); }
            var mi = new MenuItem { Header = g };
            if (icon != null && Icons.Has(icon)) mi.Icon = Icons.Make(icon, 13, Ui.Res("Text"));
            if (click != null) mi.Click += (s, e) => click();
            return mi;
        }
        public static readonly string[] MenuNames = { "File", "Edit", "Select", "View", "Image", "Layers", "Adjustments", "Help" };
        public ContextMenu Menu(string name)
        {
            var cm = new ContextMenu(); Action<MenuItem> add = mi => cm.Items.Add(mi); Action sep = () => cm.Items.Add(new Separator());
            switch (name)
            {
                case "File":
                    add(Item("New...", "Ctrl+N", "file-circle-plus", () => C.NewImage(this)));
                    add(Item("Open...", "Ctrl+O", "folder-open", () => C.OpenDialog(this)));
                    var recent = C.S.Recent.Take(8).ToList();
                    if (recent.Count > 0)
                    {
                        sep();
                        foreach (var r in recent) { var p = r; var mi = Item(System.IO.Path.GetFileName(p), null, "clock-rotate-left", () => C.OpenFile(p, this)); mi.ToolTip = p; add(mi); }
                        add(Item("Clear recent files", null, null, () => { C.S.Recent.Clear(); C.S.Save(); if (StartShown) BuildStart(); }));
                    }
                    sep();
                    {
                        // v1.4: nothing to save or print on the start page
                        var on = !StartShown;
                        var items = new[] { Item("Save", "Ctrl+S", "floppy-disk", () => Save(false)), Item("Save as...", "Ctrl+Shift+S", "floppy-disk", () => Save(true)),
                            Item("Export icon (.ico)...", null, "file-export", () => ExportIco()), Item("Print...", "Ctrl+P", "tool-print", () => Print()) };
                        foreach (var it in items) { it.IsEnabled = on; add(it); }
                    }
                    sep();
                    add(Item("Paste into new image", "Ctrl+Alt+V", "clipboard", () => C.PasteNew(this)));
                    sep();
                    add(Item("Start page", null, "image", () => ShowStart()));
                    add(Item("New window", null, "square-plus", () => C.NewWindow(null)));
                    add(Item(StartShown ? "Close window" : "Close", "Ctrl+W", "xmark", () => CloseActive()));
                    break;
                case "Edit":
                    add(Item(Doc.History.UndoName == null ? "Undo" : "Undo " + Doc.History.UndoName.ToLowerInvariant(), "Ctrl+Z", "rotate-left", () => Undo()));
                    add(Item(Doc.History.RedoName == null ? "Redo" : "Redo " + Doc.History.RedoName.ToLowerInvariant(), "Ctrl+Y", "arrow-rotate-right", () => Redo()));
                    {
                        var fade = Item(FadeOp.CanFade(Doc) ? "Fade " + Doc.History.UndoName.ToLowerInvariant() + "..." : "Fade last step...", null, "circle-half-stroke", () => FadeLast());
                        fade.IsEnabled = FadeOp.CanFade(Doc); add(fade);
                    }
                    sep();
                    add(Item("Cut", "Ctrl+X", "scissors", () => Cut()));
                    add(Item("Copy", "Ctrl+C", "copy", () => Copy(false)));
                    add(Item("Copy merged", "Ctrl+Shift+C", "copy", () => Copy(true)));
                    add(Item("Paste as new layer", "Ctrl+V", "clipboard", () => Paste()));
                    sep();
                    add(Item("Free transform", "Ctrl+T", "expand", () => FreeTransform(false)));
                    add(Item("Erase selection", "Delete", "eraser", () => EraseSelection()));
                    add(Item("Fill selection with primary", "Backspace", "tool-bucket", () => FillSelection()));
                    break;
                case "Select":
                    add(Item("Select all", "Ctrl+A", "tool-sel-rect", () => Doc.SetSelection(Selection.All(Doc.W, Doc.H), "Select all")));
                    add(Item("Deselect", "Ctrl+D", "xmark", () => Doc.SetSelection(null, "Deselect")));
                    add(Item("Invert selection", "Ctrl+I", "circle-half-stroke", () => InvertSelection()));
                    sep();
                    add(Item("Colour range...", null, "wand-magic-sparkles", () => ColorRangeDialog.Show(this)));
                    sep();
                    foreach (var k in new[] { "Grow", "Shrink", "Border", "Feather" })
                    {
                        var kind = k; var mi = Item(k + "...", k == "Feather" ? "Ctrl+Alt+D" : null, k == "Grow" ? "expand" : k == "Shrink" ? "compress" : k == "Border" ? "tool-sel-rect" : "droplet", () => SelectAmountDialog.Show(this, kind));
                        mi.IsEnabled = Doc.Sel != null; add(mi);
                    }
                    sep();
                    {
                        var ts = Item("Transform selection outline", "Ctrl+Alt+T", "tool-move", () => FreeTransform(true)); ts.IsEnabled = Doc.Sel != null; add(ts);
                    }
                    break;
                case "View":
                    add(Item("Zoom in", "Ctrl+=", "magnifying-glass-plus", () => Host.View.ZoomStep(1)));
                    add(Item("Zoom out", "Ctrl+-", "magnifying-glass-minus", () => Host.View.ZoomStep(-1)));
                    add(Item("Fit in window", "Ctrl+0", "expand", () => Host.View.Fit(true)));
                    add(Item("Actual pixels", "Ctrl+1", "image", () => Host.View.ActualSize()));
                    sep();
                    add(Item((C.S.Rulers ? "Hide" : "Show") + " rulers", "Ctrl+Alt+R", "table-cells-large", () => ToggleRulers()));
                    add(Item((C.S.PixelGrid ? "Hide" : "Show") + " pixel grid (800% and up)", "Ctrl+'", "table-cells", () => TogglePixelGrid()));
                    break;
                case "Image":
                    add(Item("Crop to selection", "Ctrl+Shift+X", "crop-simple", () => { if (Doc.Sel != null) Adjust.CropToSelection(Doc); }));
                    add(Item("Resize image...", "Ctrl+R", "compress", () => ResizeDialog.Show(this)));
                    add(Item("Canvas size...", "Ctrl+Shift+R", "expand", () => CanvasSizeDialog.Show(this)));
                    sep();
                    add(Item("Rotate 90 right", "Ctrl+H", "arrow-rotate-right", () => Adjust.RotateImage(Doc, 1)));
                    add(Item("Rotate 90 left", "Ctrl+G", "rotate-left", () => Adjust.RotateImage(Doc, 3)));
                    add(Item("Rotate 180", "Ctrl+J", "arrows-rotate", () => Adjust.RotateImage(Doc, 2)));
                    add(Item("Flip horizontal", null, "right-left", () => Adjust.FlipImage(Doc, true)));
                    add(Item("Flip vertical", null, "arrows-up-down", () => Adjust.FlipImage(Doc, false)));
                    sep();
                    add(Item("Flatten", "Ctrl+Shift+F", "layer-group", () => Adjust.Flatten(Doc)));
                    break;
                case "Layers":
                    add(Item("Add new layer", "Ctrl+Shift+N", "plus", () => Adjust.AddLayer(Doc)));
                    add(Item("Duplicate layer", "Ctrl+Shift+D", "clone", () => Adjust.DuplicateLayer(Doc)));
                    add(Item("Delete layer", "Ctrl+Shift+Del", "trash-can", () => Adjust.DeleteLayer(Doc)));
                    add(Item("Merge layer down", "Ctrl+M", "layer-group", () => Adjust.MergeDown(Doc)));
                    sep();
                    add(Item("Move layer up", "Ctrl+]", "arrow-up", () => Adjust.MoveLayer(Doc, 1)));
                    add(Item("Move layer down", "Ctrl+[", "arrow-down", () => Adjust.MoveLayer(Doc, -1)));
                    add(Item("Flip layer horizontal", null, "right-left", () => Adjust.FlipLayer(Doc, true)));
                    add(Item("Flip layer vertical", null, "arrows-up-down", () => Adjust.FlipLayer(Doc, false)));
                    add(Item("Layer properties...", "F4", "sliders", () => RenameLayer(Doc.ActiveLayer)));
                    sep(); MaskItems(cm);   // v1.7
                    // v1.5: text layers, animation frames
                    sep();
                    {
                        var et = Item("Edit text", "Enter", "font", () => { SelectTool("text"); Host.EditTextLayer(Doc.ActiveLayer); }); et.IsEnabled = Doc.ActiveLayer.Text != null; add(et);
                        var tp = Item("Convert text to pixels", null, "image", () => TextLayers.ToPixels(Doc, Doc.ActiveLayer)); tp.IsEnabled = Doc.ActiveLayer.Text != null; add(tp);
                    }
                    sep();
                    add(Item(Doc.Animated ? "Animation: on (layers are GIF frames)" : "Animation: save layers as GIF frames", null, Doc.Animated ? "check" : "image", () => ToggleAnimation()));
                    break;
                case "Adjustments":
                    add(Item("Brightness / contrast...", null, "sun", () => AdjustDialog.Show(this, AdjustKind.BrightnessContrast)));
                    add(Item("Hue / saturation...", "Ctrl+Shift+U", "droplet", () => AdjustDialog.Show(this, AdjustKind.HueSaturation)));
                    add(Item("Levels...", "Ctrl+L", "sliders", () => AdjustDialog.Show(this, AdjustKind.Levels)));
                    add(Item("Auto levels", null, "sliders", () => AutoLevels()));   // v1.6
                    add(Item("Curves...", "Ctrl+Shift+M", "sliders", () => AdjustDialog.Show(this, AdjustKind.Curves)));
                    sep();
                    add(Item("Invert colours", "Ctrl+Shift+I", "circle-half-stroke", () => Adjust.Apply(Doc, AdjustKind.Invert, new AdjustParams())));
                    add(Item("Black and white", "Ctrl+Shift+G", "circle-half-stroke", () => Adjust.Apply(Doc, AdjustKind.Grayscale, new AdjustParams())));
                    sep();
                    add(Item("Sharpen...", null, "wand-magic-sparkles", () => AdjustDialog.Show(this, AdjustKind.Sharpen)));
                    add(Item("Gaussian blur...", null, "droplet", () => AdjustDialog.Show(this, AdjustKind.GaussianBlur)));
                    // v1.6: effects
                    sep();
                    add(Item("Vignette...", null, "circle-half-stroke", () => AdjustDialog.Show(this, AdjustKind.Vignette)));
                    add(Item("Noise...", null, "table-cells", () => AdjustDialog.Show(this, AdjustKind.Noise)));
                    add(Item("Outline...", null, "tool-rect", () => AdjustDialog.Show(this, AdjustKind.Outline)));
                    add(Item("Drop shadow...", null, "clone", () => AdjustDialog.Show(this, AdjustKind.DropShadow)));
                    break;
                default:
                    add(Item("Keyboard shortcuts", "F1", "keyboard", () => C.OpenSettings(this, "keys")));
                    add(Item("Settings", null, "gear", () => C.OpenSettings(this)));
                    add(Item("About Hallow Paint", null, "circle-info", () => C.OpenSettings(this, "about")));
                    break;
            }
            return cm;
        }

        // v1.6: one click, one undo step (Levels > Auto shows the same range on its sliders)
        public void AutoLevels()
        {
            Host.CommitText();
            if (Effects.AutoLevels(Doc) == null) C.Flash("circle-info", "Nothing to stretch: this layer already uses the full range, or is one flat colour or empty.", 4);
        }

        // ---- tool palette (two columns)
        UIElement ToolPalette()
        {
            var wp = new WrapPanel { Width = 84, Margin = new Thickness(4, 6, 4, 6) };
            toolButtons.Clear();
            string[] groups = { "rect-select ellipse-select lasso wand move", "brush pencil eraser fill gradient recolor", "line arrow rect ellipse text", "picker clone blur smudge pixelate" };
            foreach (var grp in groups)
            {
                foreach (var id in grp.Split(' '))
                {
                    var ti = ToolInfo.Get(id); var tb = new SwitchToggle { Style = Ui.St("Tool"), ToolTip = ti.Name + " (" + ti.Key + ")\n" + ti.Hint };
                    var icon = new System.Windows.Shapes.Path { Data = Icons.Get(ti.Icon), Stretch = Stretch.Uniform, Width = 17, Height = 17 };
                    icon.SetBinding(Shape.FillProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ToggleButton), 1) });
                    tb.Content = icon; var tid = id; tb.Click += (s, e) => SelectTool(tid);
                    toolButtons[id] = tb; wp.Children.Add(tb);
                }
                wp.Children.Add(new Border { Width = 80, Height = 10 });   // groups are set apart by space, not lines
            }
            wp.Children.RemoveAt(wp.Children.Count - 1);
            return new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Margin = new Thickness(8, 0, 0, 8), Child = new ScrollViewer { Content = wp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        }
        public void SelectTool(string id)
        {
            if (Host.Busy) return;
            bool same = ToolInfo.Get(id).Id == T.Tool;
            T.Tool = ToolInfo.Get(id).Id;
            foreach (var kv in toolButtons) kv.Value.IsChecked = kv.Key == T.Tool;
            if (!(same && Host.Transforming)) Host.ToolChanged();   // the same tool again (a rebuilt window) keeps an open transform
            BuildOptions();
            RefreshStatus();
            C.S.Tool = T.Tool; C.SaveSettingsSoon();
        }
        // a key cycles through the tools that share it (S: rectangle / ellipse / lasso)
        void ToolKey(string key)
        {
            var list = ToolInfo.All.Where(t => t.Key == key).ToList(); if (list.Count == 0) return;
            int i = list.FindIndex(t => t.Id == T.Tool);
            SelectTool(list[(i + 1) % list.Count].Id);
        }

        // ---- tool options
        bool transformBar; TextBox xfW, xfH, xfA;
        public void BuildOptions()
        {
            options.Children.Clear();
            transformBar = Host.Transforming;
            if (transformBar) { TransformOptions(); return; }
            var ti = ToolInfo.Get(T.Tool);
            var title = new TextBlock { Text = ti.Name, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), MinWidth = 96 };
            options.Children.Add(title);
            // v1.7: impossible to miss which of the two is being painted
            maskBar = MaskState;
            if (maskBar > 0)
            {
                var back = Ui.GhostBtn("Back to the layer", "Paint on the layer's own pixels again", () => Doc.EditMask(false)); back.Margin = new Thickness(2, 0, 12, 0);
                options.Children.Add(new Border
                {
                    Background = Accent.FillBrush, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = Doc.ActiveLayer.MaskOff ? "On the mask, which is turned off" : "On the mask: black hides, white shows", FontWeight = FontWeights.SemiBold, Foreground = Accent.FillTextBrush }
                });
                options.Children.Add(back);
            }
            var b = T.Brush;
            Action save = () => C.SaveToolState(T);
            switch (T.Tool)
            {
                case "brush": case "eraser": case "clone": case "blur": case "pixelate": case "smudge": case "recolor":
                    options.Children.Add(SliderRow("Size", 1, 500, b.Size, v => { b.Size = v; save(); Host.View.InvalidateVisual(); }, true));
                    if (T.Tool != "pixelate" && T.Tool != "recolor") options.Children.Add(SliderRow("Hardness", 0, 100, b.Hardness * 100, v => { b.Hardness = v / 100; save(); }, false));
                    if (T.Tool == "blur") options.Children.Add(SliderRow("Strength", 1, 30, T.BlurStrength, v => { T.BlurStrength = (int)v; save(); }, false));
                    else if (T.Tool == "pixelate") options.Children.Add(SliderRow("Block", 2, 100, T.PixelBlock, v => { T.PixelBlock = (int)v; save(); }, false));
                    else if (T.Tool == "smudge") options.Children.Add(SliderRow("Strength", 1, 100, T.SmudgeStrength, v => { T.SmudgeStrength = v; save(); }, false));
                    else if (T.Tool == "recolor")
                    {
                        options.Children.Add(SliderRow("Tolerance", 0, 100, T.RecolorTolerance, v => { T.RecolorTolerance = v; save(); }, false));
                        options.Children.Add(Combo("Replace", new[] { "Start colour", "Secondary" }, T.RecolorFromSecondary ? 1 : 0, i => { T.RecolorFromSecondary = i == 1; save(); }));
                    }
                    else options.Children.Add(SliderRow("Opacity", 1, 100, b.Opacity * 100, v => { b.Opacity = v / 100; save(); }, false));
                    options.Children.Add(Toggle("Smooth", b.Antialias, v => { b.Antialias = v; save(); }, "Smooth (anti-aliased) edges"));
                    options.Children.Add(Toggle("Pressure", b.PressureSize, v => { b.PressureSize = v; save(); }, "A pen's pressure changes the size (a mouse always draws full size)"));
                    options.Children.Add(MoreButton());
                    if (T.Tool == "clone") options.Children.Add(Hint("Alt+click = source"));
                    break;
                case "gradient":
                    options.Children.Add(Combo("Type", new[] { "Linear", "Radial" }, T.GradientRadial ? 1 : 0, i => { T.GradientRadial = i == 1; save(); }));
                    options.Children.Add(Combo("Colours", new[] { "Primary to secondary", "Primary to transparent", "Custom stops" }, T.GradientCustom ? 2 : T.GradientToTransparent ? 1 : 0,
                        i => { T.GradientCustom = i == 2; if (i < 2) T.GradientToTransparent = i == 1; save(); BuildOptions(); }));
                    if (T.GradientCustom) GradientStopOptions(save);
                    options.Children.Add(SliderRow("Opacity", 1, 100, T.GradientOpacity * 100, v => { T.GradientOpacity = v / 100; save(); }, false));
                    options.Children.Add(Hint(T.GradientCustom ? "Shift snaps; right-drag runs it backwards" : "Shift snaps to 45 degrees"));
                    break;
                case "pencil": options.Children.Add(Hint("1 px, exactly the colour (left = primary, right = secondary)")); break;
                case "fill": case "wand":
                    options.Children.Add(SliderRow("Tolerance", 0, 100, T.Tolerance, v => { T.Tolerance = v; save(); }, false));
                    options.Children.Add(Toggle("Contiguous", T.Contiguous, v => { T.Contiguous = v; save(); }, "Only connected pixels (off = every similar pixel in the picture)"));
                    options.Children.Add(Combo("Sample", new[] { "Layer", "Image" }, T.SampleImage ? 1 : 0, i => { T.SampleImage = i == 1; save(); }));
                    if (T.Tool == "wand") options.Children.Add(ModeCombo());
                    break;
                case "rect-select": case "ellipse-select": case "lasso":
                    options.Children.Add(ModeCombo());
                    options.Children.Add(SliderRow("Feather", 0, 100, T.Feather, v => { T.Feather = v; save(); }, false));
                    if (T.Tool != "rect-select") options.Children.Add(Toggle("Smooth", T.SelSmooth, v => { T.SelSmooth = v; save(); }, "Smooth (anti-aliased) edges on the selection"));
                    options.Children.Add(Hint("Ctrl adds, Alt subtracts"));
                    break;
                case "move":
                    options.Children.Add(Toggle("Outline only", T.MoveOutline, v => { T.MoveOutline = v; BuildOptions(); }, "Move the selection's outline, not the pixels"));
                    {
                        var ft = Ui.GhostBtn("Free transform", "Scale and turn with handles on the canvas (Ctrl+T)", () => FreeTransform(T.MoveOutline)); ft.Margin = new Thickness(4, 0, 10, 0);
                        options.Children.Add(ft);
                    }
                    options.Children.Add(Hint(T.MoveOutline ? "Drag to move the outline; arrows nudge it" : Doc != null && Doc.Sel != null ? "Drag to move the selected pixels; arrows nudge" : "Nothing selected - dragging moves the whole layer"));
                    break;
                case "line": case "arrow":
                    options.Children.Add(SliderRow("Width", 1, 100, T.ShapeWidth, v => { T.ShapeWidth = v; save(); }, false));
                    options.Children.Add(Toggle("Smooth", T.Antialias, v => { T.Antialias = v; save(); }, "Smooth (anti-aliased) edges"));
                    break;
                case "rect": case "ellipse":
                    options.Children.Add(Combo("Style", new[] { "Outline", "Fill", "Fill + outline" }, (int)T.ShapeStyle, i => { T.ShapeStyle = (Ops.ShapeStyle)i; save(); }));
                    options.Children.Add(SliderRow("Width", 1, 100, T.ShapeWidth, v => { T.ShapeWidth = v; save(); }, false));
                    options.Children.Add(Toggle("Smooth", T.Antialias, v => { T.Antialias = v; save(); }, "Smooth (anti-aliased) edges"));
                    break;
                case "text":
                    {
                        var fonts = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToList();
                        if (C.SnapMode) fonts = new List<string> { "Segoe UI", "Consolas", "Georgia", "Impact" };
                        if (!fonts.Contains(T.Text.Font)) fonts.Insert(0, T.Text.Font);
                        // v1.5: with a text layer picked (and nothing being typed), changes here restyle that layer
                        if (!Host.EditingText && Doc != null && Doc.ActiveLayer.Text != null)
                        {
                            // the bar shows the picked text layer's style
                            var lt = Doc.ActiveLayer.Text; T.Text.Font = lt.Font; T.Text.Size = lt.Size; T.Text.Bold = lt.Bold; T.Text.Italic = lt.Italic; T.Text.Align = lt.Align; T.Antialias = lt.Antialias;
                        }
                        Action restyle = () => { save(); Host.StyleText(); RestyleActiveText(); };
                        var cb = new ComboBox { Style = Ui.St("Combo"), Width = 170, ItemsSource = fonts, SelectedItem = T.Text.Font, Margin = new Thickness(0, 0, 10, 0) };
                        cb.SelectionChanged += (s, e) => { if (cb.SelectedItem != null) { T.Text.Font = (string)cb.SelectedItem; restyle(); } };
                        options.Children.Add(cb);
                        options.Children.Add(SliderRow("Size", 6, 400, T.Text.Size, v => { T.Text.Size = v; restyle(); }, true));
                        options.Children.Add(Toggle("Bold", T.Text.Bold, v => { T.Text.Bold = v; restyle(); }, "Bold (Ctrl+B while typing)"));
                        options.Children.Add(Toggle("Italic", T.Text.Italic, v => { T.Text.Italic = v; restyle(); }, "Italic (Ctrl+I while typing)"));
                        options.Children.Add(Combo("Align", new[] { "Left", "Centre", "Right" }, T.Text.Align, i => { T.Text.Align = i; restyle(); }));
                        options.Children.Add(Toggle("Smooth", T.Antialias, v => { T.Antialias = v; save(); RestyleActiveText(); }, "Smooth (anti-aliased) edges"));
                        var tl = Doc == null ? null : Doc.ActiveLayer.Text != null ? Doc.ActiveLayer : null;
                        textBarLayer = Doc == null ? null : Doc.ActiveLayer;
                        if (Host.EditingText)
                        {
                            var commit = Ui.Btn("Done", "Finish typing (Ctrl+Enter); Esc cancels", () => Host.CommitText()); commit.Margin = new Thickness(6, 0, 0, 0);
                            options.Children.Add(commit);
                        }
                        else if (tl != null)
                        {
                            var ed = Ui.GhostBtn("Edit text", "Type into this text layer again (or click its words)", () => Host.EditTextLayer(Doc.ActiveLayer)); ed.Margin = new Thickness(2, 0, 4, 0);
                            var px = Ui.GhostBtn("To pixels", "Turn this text layer into plain pixels (it can't be edited as text after)", () => TextLayers.ToPixels(Doc, Doc.ActiveLayer)); px.Margin = new Thickness(0, 0, 6, 0);
                            options.Children.Add(ed); options.Children.Add(px);
                        }
                        else options.Children.Add(Hint("Click to type a new text layer; click words to edit them (Shift+click: new text)"));
                        break;
                    }
                case "picker":
                    options.Children.Add(Combo("Sample", new[] { "Layer", "Image" }, T.SampleImage ? 1 : 0, i => { T.SampleImage = i == 1; save(); }));
                    options.Children.Add(Hint("Left click = primary, right click = secondary"));
                    break;
            }
            SpaceRows();
        }
        // a little room above and below each option, for when the bar wraps onto a second row
        void SpaceRows() { foreach (var o in options.Children.OfType<FrameworkElement>()) o.Margin = new Thickness(o.Margin.Left, 2, o.Margin.Right, 2); }
        UIElement ModeCombo() { return Combo("Mode", new[] { "Replace", "Add", "Subtract", "Intersect" }, (int)T.SelMode, i => T.SelMode = (SelMode)i); }

        // ---- v1.5: the text bar restyles a picked text layer (slider drags in a row are one undo step)
        UndoEntry lastRestyle;
        public void RestyleActiveText()
        {
            if (Doc == null || Host.EditingText || T.Tool != "text") return;
            var l = Doc.ActiveLayer; if (l.Text == null) return;
            var t = l.Text.Copy(); t.Font = T.Text.Font; t.Size = T.Text.Size; t.Bold = T.Text.Bold; t.Italic = T.Text.Italic; t.Align = T.Text.Align; t.Antialias = T.Antialias;
            var h = Doc.History; var prev = h.LastDone;
            if (!TextLayers.Edit(Doc, l, t, "Text style")) return;
            if (prev != null && prev == lastRestyle && h.Position == h.Total) { var m = h.MergeLastTwo("Text style"); if (m != null) { lastRestyle = m; return; } }
            lastRestyle = h.LastDone;
        }

        // ---- v1.5: the custom gradient's stops - the strip, the picked stop's colour and opacity, remove, reverse
        GradientStopsEditor stopsEditor;
        void GradientStopOptions(Action save)
        {
            var stops = T.GradientStops;
            stopsEditor = new GradientStopsEditor(stops) { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var sw = new Button { Style = Ui.St("Swatch"), Width = 24, Height = 24, ToolTip = "The picked stop's colour (click to change; double-click a stop works too)", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var opRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
            opRow.Children.Add(new TextBlock { Text = "Stop", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
            var op = new Slider { Style = Ui.St("HFader"), Width = 80, Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Focusable = false, ToolTip = "The picked stop's opacity" };
            var opText = new TextBlock { Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), MinWidth = 30 };
            opRow.Children.Add(op); opRow.Children.Add(opText);
            bool inner = false;
            Action show = () =>
            {
                stopsEditor.Refresh(); var s = stops[stopsEditor.Selected];
                sw.Background = CheckeredColor(s.Color);
                inner = true; op.Value = Math.Round(Px.A(s.Color) / 2.55); opText.Text = Math.Round(Px.A(s.Color) / 2.55) + "%"; inner = false;
            };
            Action<int> pick = i =>
            {
                var s = stops[i]; var c = ColorDialog.Ask(this, s.Color, "Gradient stop colour");
                if (c.HasValue) { s.Color = c.Value; save(); show(); }
            };
            stopsEditor.Changed += () => { save(); show(); };
            stopsEditor.SelectionChanged += () => show();
            stopsEditor.EditColor += pick;
            sw.Click += (s, e) => pick(stopsEditor.Selected);
            op.ValueChanged += (s, e) => { if (inner) return; var st = stops[stopsEditor.Selected]; st.Color = Px.WithAlpha(st.Color, (int)Math.Round(op.Value * 2.55)); opText.Text = Math.Round(op.Value) + "%"; save(); stopsEditor.InvalidateVisual(); sw.Background = CheckeredColor(st.Color); };
            var rm = Ui.IconBtn("trash-can", "Remove the picked stop (a gradient keeps two)", () => { if (Gradients.Remove(stops, stopsEditor.Selected)) { save(); show(); } });
            var rev = Ui.IconBtn("right-left", "Reverse the stops", () => { Gradients.Reverse(stops); save(); show(); });
            var reset = Ui.IconBtn("rotate-left", "Start again from the primary and secondary colours", () => { stops.Clear(); stops.AddRange(Gradients.Default(T.Primary, T.Secondary)); stopsEditor.Selected = 0; save(); show(); });
            foreach (var b in new[] { rm, rev, reset }) b.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
            row.Children.Add(stopsEditor); row.Children.Add(sw); row.Children.Add(opRow); row.Children.Add(rm); row.Children.Add(rev); row.Children.Add(reset);
            options.Children.Add(row);
            show();
        }
        public GradientStopsEditor StopsEditor { get { return stopsEditor; } }

        // ---- v1.2: the free transform's bar - its size and angle as numbers, Apply (the one accent action) and Cancel
        void TransformOptions()
        {
            var x = Host.Transform; barKind = x.Kind;
            options.Children.Add(new TextBlock { Text = x.OutlineOnly ? "Transform selection" : "Free transform", FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), MinWidth = 96 });
            // v1.5: the kind - quiet pills, the picked one lit
            var kinds = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
            foreach (var k in new[] { TransformKind.Free, TransformKind.Skew, TransformKind.Perspective, TransformKind.Warp })
            {
                var kk = k;
                var tips = new Dictionary<TransformKind, string> { { TransformKind.Free, "Scale and turn" }, { TransformKind.Skew, "Slant: drag an edge's middle" }, { TransformKind.Perspective, "Move each corner on its own" }, { TransformKind.Warp, "Bend with a grid of handles" } };
                var pill = new SwitchToggle { Content = k == TransformKind.Free ? "Scale" : k.ToString(), Style = Ui.St("Pill"), IsChecked = x.Kind == k, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(10, 4, 10, 4), Focusable = false, ToolTip = tips[k] };
                pill.Click += (s, e) => { Host.SetTransformKind(kk); BuildOptions(); };
                kinds.Children.Add(pill);
            }
            options.Children.Add(kinds);
            xfW = xfH = xfA = null;
            switch (x.Kind)
            {
                case TransformKind.Skew:
                    xfW = NumEntry("Skew across", "\u00B0", v => Host.SetTransformSkew(v, null));
                    xfH = NumEntry("Skew down", "\u00B0", v => Host.SetTransformSkew(null, v));
                    xfA = NumEntry("Angle", "\u00B0", v => Host.SetTransform(null, null, v));
                    break;
                case TransformKind.Perspective:
                    xfW = NumEntry("Top edge", "%", v => Host.SetTransformKeystone(v, null));
                    xfH = NumEntry("Left edge", "%", v => Host.SetTransformKeystone(null, v));
                    break;
                case TransformKind.Warp:
                    xfW = NumEntry("Bend", "%", v => Host.SetTransformBend(v));
                    break;
                default:
                    xfW = NumEntry("Width", "%", v => Host.SetTransform(v, null, null));
                    xfH = NumEntry("Height", "%", v => Host.SetTransform(null, v, null));
                    xfA = NumEntry("Angle", "\u00B0", v => Host.SetTransform(null, null, v));
                    break;
            }
            UpdateTransformFields();
            var apply = Ui.AccentBtn("Apply", () => Host.ApplyTransform()); apply.ToolTip = "Apply (Enter)"; apply.Margin = new Thickness(6, 0, 0, 0); apply.MinWidth = 80;
            var cancel = Ui.GhostBtn("Cancel", "Put it back (Esc)", () => Host.CancelTransform()); cancel.Margin = new Thickness(6, 0, 0, 0);
            options.Children.Add(apply); options.Children.Add(cancel);
            SpaceRows();
        }
        TransformKind barKind;
        TextBox NumEntry(string label, string unit, Action<double> set)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            sp.Children.Add(new TextBlock { Text = label, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
            var box = new TextBox { Style = Ui.St("NumBox"), Width = 58 };
            Action apply = () => { double v; if (double.TryParse(box.Text.Replace("%", "").Replace("\u00B0", "").Trim(), out v) && !double.IsNaN(v) && !double.IsInfinity(v)) set(v); else UpdateTransformFields(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { apply(); Host.Focus(); e.Handled = true; } else if (e.Key == Key.Escape) { UpdateTransformFields(); Host.Focus(); e.Handled = true; } };
            box.LostKeyboardFocus += (s, e) => apply();
            sp.Children.Add(box);
            sp.Children.Add(new TextBlock { Text = unit, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) });
            options.Children.Add(sp); return box;
        }
        void UpdateTransformFields()
        {
            var x = Host.Transform; if (x == null || xfW == null) return;
            Action<TextBox, double, int> put = (t, v, dec) => { if (t != null && !t.IsKeyboardFocused) t.Text = Math.Round(v, dec).ToString(); };
            switch (x.Kind)
            {
                case TransformKind.Skew: put(xfW, x.SkewX * 180 / Math.PI, 1); put(xfH, x.SkewY * 180 / Math.PI, 1); put(xfA, x.Angle * 180 / Math.PI, 1); break;
                case TransformKind.Perspective: put(xfW, x.KeyTop, 1); put(xfH, x.KeyLeft, 1); break;
                case TransformKind.Warp: put(xfW, x.Bend, 0); break;
                default: put(xfW, x.Sx * 100, 1); put(xfH, x.Sy * 100, 1); put(xfA, x.Angle * 180 / Math.PI, 1); break;
            }
        }
        void OnTransformChanged()
        {
            if (Host.Transforming != transformBar || (Host.Transforming && Host.Transform.Kind != barKind)) { BuildOptions(); RefreshStatus(); RefreshHistory(); return; }
            UpdateTransformFields();
        }
        public const string TransformHint = "Drag a handle to scale (Shift keeps the ratio, Alt from the centre), outside the box to turn (Shift: 15 degree steps), inside to move. Arrows nudge. Enter applies, Esc cancels.";
        public static string TransformHintFor(TransformKind k)
        {
            switch (k)
            {
                case TransformKind.Skew: return "Drag an edge's round handle to slant it (Shift: 5 degree steps); corners scale, outside the box turns. Enter applies, Esc cancels.";
                case TransformKind.Perspective: return "Drag a corner to pull it on its own; inside the shape moves it. Arrows nudge. Enter applies, Esc cancels.";
                case TransformKind.Warp: return "Drag any of the 16 handles to bend the picture; inside moves it, Bend arcs it. Enter applies, Esc cancels.";
                default: return TransformHint;
            }
        }
        public void FreeTransform(bool outlineOnly) { if (Host.Transforming) return; Host.StartTransform(outlineOnly); }

        // ---- v1.2: the "..." beside a brush's options: spacing, scatter, pressure to opacity (and recolour's hardness)
        UIElement MoreButton()
        {
            var b = new Button { Content = Icons.Make("ellipsis", 14, Pal.B("#C8CCD3")), Style = Ui.St("Flat"), ToolTip = "More brush settings (spacing, scatter, pen pressure)", Padding = new Thickness(7, 6, 7, 6), Margin = new Thickness(2, 0, 6, 0) };
            b.Click += (s, e) => { var pop = new Popup { Child = BrushMorePanel(), PlacementTarget = b, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 6 }; pop.IsOpen = true; };
            return b;
        }
        public FrameworkElement BrushMorePanel()
        {
            var b = T.Brush; Action save = () => C.SaveToolState(T);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Brush"));
            Func<UIElement, UIElement> row = e => { var p = (StackPanel)e; ((TextBlock)p.Children[0]).MinWidth = 66; p.Margin = new Thickness(0, 0, 0, 8); return p; };
            sp.Children.Add(row(SliderRow("Spacing", 1, 200, b.Spacing * 100, v => { b.Spacing = v / 100; save(); }, false)));
            sp.Children.Add(row(SliderRow("Scatter", 0, 200, b.Scatter * 100, v => { b.Scatter = v / 100; save(); }, false)));
            if (T.Tool == "recolor") sp.Children.Add(row(SliderRow("Hardness", 0, 100, b.Hardness * 100, v => { b.Hardness = v / 100; save(); }, false)));
            var pr = new WrapPanel { Margin = new Thickness(-2, 2, 0, 0) };
            pr.Children.Add(Toggle("Pressure: size", b.PressureSize, v => { b.PressureSize = v; save(); BuildOptions(); }, "A pen's pressure changes the size"));
            pr.Children.Add(Toggle("Pressure: opacity", b.PressureOpacity, v => { b.PressureOpacity = v; save(); }, "A pen's pressure changes the opacity (the strength, for smudge)"));
            sp.Children.Add(pr);
            var note = Ui.Small("Spacing is the gap between dabs (% of the size); scatter spreads them out. Pressure only comes from a pen - a mouse always paints at full size and strength.");
            note.MaxWidth = 280; note.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(note);
            return new Border { Background = Ui.Res("PanelHi"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 14, 16, 14), Child = sp };
        }
        static TextBlock Hint(string s) { var t = Ui.Muted(s); t.Margin = new Thickness(4, 0, 0, 0); return t; }
        UIElement Toggle(string text, bool on, Action<bool> changed, string tip)
        {
            var t = new SwitchToggle { Content = text, Style = Ui.St("Pill"), IsChecked = on, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(10, 4, 10, 4), Focusable = false, ToolTip = tip };
            t.Click += (s, e) => changed(t.IsChecked == true); return t;
        }
        UIElement Combo(string label, string[] items, int sel, Action<int> changed)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            sp.Children.Add(new TextBlock { Text = label, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
            var cb = new ComboBox { Style = Ui.St("Combo"), MinWidth = 104, ItemsSource = items, SelectedIndex = sel, Focusable = false };
            cb.SelectionChanged += (s, e) => { if (cb.SelectedIndex >= 0) changed(cb.SelectedIndex); };
            sp.Children.Add(cb); return sp;
        }
        // label, slider, number box; log = a size slider (fine control at small sizes)
        public static UIElement SliderRow(string label, double min, double max, double value, Action<double> changed, bool log)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            sp.Children.Add(new TextBlock { Text = label, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
            Func<double, double> toS = v => log ? Math.Log(Math.Max(min, v)) : v; Func<double, double> fromS = s => log ? Math.Exp(s) : s;
            var sl = new Slider { Style = Ui.St("HFader"), Width = 104, Minimum = toS(min), Maximum = toS(max), Value = toS(value), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            var box = new TextBox { Style = Ui.St("NumBox"), Text = Math.Round(value).ToString(), Margin = new Thickness(7, 0, 0, 0) };
            bool inner = false;
            sl.ValueChanged += (s, e) => { if (inner) return; var v = Math.Round(fromS(sl.Value)); inner = true; box.Text = v.ToString(); inner = false; changed(v); };
            Action apply = () => { double v; if (double.TryParse(box.Text, out v)) { v = Math.Max(min, Math.Min(max, v)); inner = true; sl.Value = toS(v); box.Text = Math.Round(v).ToString(); inner = false; changed(v); } };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { apply(); e.Handled = true; } };
            box.LostKeyboardFocus += (s, e) => apply();
            sp.Children.Add(sl); sp.Children.Add(box); return sp;
        }

        // ---- right side: colours + layers
        UIElement SidePanel()
        {
            var side = new DockPanel { Width = 272, LastChildFill = true };
            // colours
            var col = new StackPanel();
            col.Children.Add(Ui.Label("COLOURS"));
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            var swatches = new Grid { Width = 58, Height = 50 };
            secondarySw = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Hand, ToolTip = "Secondary colour (click to change)" };
            primarySw = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), BorderBrush = Ui.Res("Text"), BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, ToolTip = "Primary colour (click to change)" };
            secondarySw.MouseLeftButtonUp += (s, e) => PickColor(true); primarySw.MouseLeftButtonUp += (s, e) => PickColor(false);
            swatches.Children.Add(secondarySw); swatches.Children.Add(primarySw);
            top.Children.Add(swatches);
            var tools = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            var hexRow = new StackPanel { Orientation = Orientation.Horizontal };
            hexBox = new TextBox { Style = Ui.St("NumBox"), Width = 92, TextAlignment = TextAlignment.Left, ToolTip = "Primary colour as hex (#RRGGBB or #AARRGGBB) - Enter applies" };
            hexBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { uint c; if (Px.TryHex(hexBox.Text, out c)) { T.Primary = c; RefreshColors(); C.SaveToolState(T); Host.Focus(); } e.Handled = true; } };
            hexRow.Children.Add(hexBox);
            hexRow.Children.Add(Ui.IconBtn("arrow-right-arrow-left", "Swap colours (X)", SwapColors));
            hexRow.Children.Add(Ui.IconBtn("rotate-left", "Black and white (D)", ResetColors));
            tools.Children.Add(hexRow);
            tools.Children.Add(new TextBlock { Text = "Left = primary, right = secondary", FontSize = 10.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 5, 0, 0) });
            top.Children.Add(tools);
            col.Children.Add(top);
            var pal = new WrapPanel { Margin = new Thickness(-1, 10, 0, 0) };
            foreach (var h in Palette) pal.Children.Add(Swatch(h));
            col.Children.Add(pal);
            col.Children.Add(new TextBlock { Text = "Recent", FontSize = 10.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 6, 0, 2) });
            recentPanel = new WrapPanel { Margin = new Thickness(-1, 0, 0, 0), MinHeight = 20 };
            col.Children.Add(recentPanel);
            var colCard = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = col };
            DockPanel.SetDock(colCard, System.Windows.Controls.Dock.Top); side.Children.Add(colCard);

            // layers / history (v1.2: two text tabs share the card)
            var lay = new DockPanel();
            var btns = new WrapPanel { Margin = new Thickness(-4, 6, 0, 0) };
            btns.Children.Add(Ui.IconBtn("plus", "Add new layer (Ctrl+Shift+N)", () => Adjust.AddLayer(Doc)));
            btns.Children.Add(Ui.IconBtn("clone", "Duplicate layer (Ctrl+Shift+D)", () => Adjust.DuplicateLayer(Doc)));
            btns.Children.Add(Ui.IconBtn("trash-can", "Delete layer", () => Adjust.DeleteLayer(Doc)));
            btns.Children.Add(Ui.IconBtn("arrow-up", "Move layer up (Ctrl+])", () => Adjust.MoveLayer(Doc, 1)));
            btns.Children.Add(Ui.IconBtn("arrow-down", "Move layer down (Ctrl+[)", () => Adjust.MoveLayer(Doc, -1)));
            btns.Children.Add(Ui.IconBtn("layer-group", "Merge layer down (Ctrl+M)", () => Adjust.MergeDown(Doc)));
            Button mb = null; mb = Ui.IconBtn("circle-half-stroke", "Layer mask: hide parts of a layer without erasing them", () => { var cm = MaskMenu(); cm.PlacementTarget = mb; cm.Placement = PlacementMode.Top; cm.IsOpen = true; });   // v1.7
            btns.Children.Add(mb);
            btns.Children.Add(Ui.IconBtn("sliders", "Layer properties (F4)", () => RenameLayer(Doc.ActiveLayer)));
            DockPanel.SetDock(btns, System.Windows.Controls.Dock.Bottom); lay.Children.Add(btns);
            // the active layer's opacity and blend mode
            var props = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            props.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); props.ColumnDefinitions.Add(new ColumnDefinition()); props.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            props.RowDefinitions.Add(new RowDefinition()); props.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) }); props.RowDefinitions.Add(new RowDefinition());
            var ol = new TextBlock { Text = "Opacity", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Width = 56 };
            layerOpacity = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            layerOpacityText = new TextBlock { Width = 38, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Res("Text") };
            Grid.SetColumn(layerOpacity, 1); Grid.SetColumn(layerOpacityText, 2);
            props.Children.Add(ol); props.Children.Add(layerOpacity); props.Children.Add(layerOpacityText);
            var bl = new TextBlock { Text = "Blend", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center }; Grid.SetRow(bl, 2);
            layerBlend = new ComboBox { Style = Ui.St("Combo"), ItemsSource = Blend.Titles, Focusable = false }; Grid.SetRow(layerBlend, 2); Grid.SetColumn(layerBlend, 1); Grid.SetColumnSpan(layerBlend, 2);
            props.Children.Add(bl); props.Children.Add(layerBlend);
            int opStart = -1; Layer opLayer = null;
            layerOpacity.ValueChanged += (s, e) =>
            {
                if (refreshing || Doc == null) return;
                var l = Doc.ActiveLayer; if (opLayer != l) { opLayer = l; opStart = l.Opacity; }
                l.Opacity = (int)Math.Round(layerOpacity.Value * 2.55); layerOpacityText.Text = Math.Round(layerOpacity.Value) + "%";
                Doc.TouchAll();
                if (!layerOpacity.IsMouseCaptureWithin) CommitOpacity(ref opLayer, ref opStart);
            };
            layerOpacity.PreviewMouseUp += (s, e) => CommitOpacity(ref opLayer, ref opStart);
            layerOpacity.LostMouseCapture += (s, e) => CommitOpacity(ref opLayer, ref opStart);
            layerBlend.SelectionChanged += (s, e) => { if (refreshing || Doc == null || layerBlend.SelectedIndex < 0) return; var l = Doc.ActiveLayer; Adjust.SetLayerProps(Doc, l, l.Name, l.Opacity, (BlendMode)layerBlend.SelectedIndex, l.Visible, "Blend mode"); };
            DockPanel.SetDock(props, System.Windows.Controls.Dock.Bottom); lay.Children.Add(props);
            var sv = new ScrollViewer { Content = layerList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var listBorder = new Border { Background = Brushes.Transparent, Margin = new Thickness(-6, 0, -6, 0), Child = sv, AllowDrop = true };
            listBorder.Drop += (s, e) => { DropAsLayers(e); e.Handled = true; };
            lay.Children.Add(listBorder);
            var card = new DockPanel { Margin = new Thickness(14, 4, 14, 10) };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-12, 0, 0, 6) };
            tabLayers = SideTab("Layers"); tabHistory = SideTab("History");
            tabs.Children.Add(tabLayers); tabs.Children.Add(tabHistory);
            DockPanel.SetDock(tabs, System.Windows.Controls.Dock.Top); card.Children.Add(tabs);
            layersPane = lay; historyPane = HistoryPane();
            var panes = new Grid(); panes.Children.Add(layersPane); panes.Children.Add(historyPane); card.Children.Add(panes);
            tabLayers.Click += (s, e) => ShowSideTab(false); tabHistory.Click += (s, e) => ShowSideTab(true);
            ShowSideTab(C.S.SideTab == "history");
            side.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Child = card });
            return new Border { Margin = new Thickness(0, 0, 8, 8), Child = side };
        }
        ToggleButton tabLayers, tabHistory; FrameworkElement layersPane, historyPane; StackPanel historyList; Button fadeBtn;
        static ToggleButton SideTab(string text) { return new SwitchToggle { Content = text, Style = Ui.St("Tab"), Height = 36, Padding = new Thickness(12, 0, 12, 0) }; }
        public bool HistoryShown { get { return historyPane != null && historyPane.Visibility == Visibility.Visible; } }
        public void ShowSideTab(bool history)
        {
            if (tabLayers == null) return;
            tabLayers.IsChecked = !history; tabHistory.IsChecked = history;
            layersPane.Visibility = history ? Visibility.Collapsed : Visibility.Visible; historyPane.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
            var v = history ? "history" : "layers"; if (C.S.SideTab != v) { C.S.SideTab = v; C.SaveSettingsSoon(); }
            if (history) RefreshHistory();
        }

        // ---- v1.2: the history panel - every step (oldest at the top); click one to go back to it, or forward again
        FrameworkElement HistoryPane()
        {
            var dp = new DockPanel();
            var btns = new WrapPanel { Margin = new Thickness(-4, 6, 0, 0) };
            btns.Children.Add(Ui.IconBtn("rotate-left", "Undo (Ctrl+Z)", () => Undo()));
            btns.Children.Add(Ui.IconBtn("arrow-rotate-right", "Redo (Ctrl+Y)", () => Redo()));
            fadeBtn = Ui.GhostBtn("Fade last step...", "Mix the last step back towards the picture before it", () => FadeLast()); fadeBtn.Margin = new Thickness(4, 0, 0, 0);
            btns.Children.Add(fadeBtn);
            DockPanel.SetDock(btns, System.Windows.Controls.Dock.Bottom); dp.Children.Add(btns);
            historyList = new StackPanel();
            dp.Children.Add(new Border { Margin = new Thickness(-6, 0, -6, 0), Child = new ScrollViewer { Content = historyList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            return dp;
        }
        public const int HistoryRowsShown = 300;
        public void RefreshHistory()
        {
            if (historyList == null || Doc == null) return;
            fadeBtn.IsEnabled = FadeOp.CanFade(Doc) && !Host.Transforming;
            if (!HistoryShown) return;
            historyList.Children.Clear();
            var h = Doc.History; int total = h.Total, pos = h.Position, first = Math.Max(0, total - HistoryRowsShown);
            string startName = first > 0 || h.Dropped > 0 ? "Earlier steps" : Doc.Path != null ? "Opened" : "New picture";
            FrameworkElement current = null;
            var top = HistoryRow(startName, "image", first, pos == first, pos < first); historyList.Children.Add(top); if (pos == first) current = top;
            for (int i = first; i < total; i++)
            {
                var name = h.Step(i).Name; var row = HistoryRow(name, StepIcon(name), i + 1, pos == i + 1, i >= pos);
                historyList.Children.Add(row); if (pos == i + 1) current = row;
            }
            if (current != null) { var c = current; Dispatcher.BeginInvoke(new Action(() => c.BringIntoView()), DispatcherPriority.Loaded); }
        }
        public int HistoryRowCount { get { return historyList == null ? 0 : historyList.Children.Count; } }
        FrameworkElement HistoryRow(string text, string icon, int position, bool current, bool undone)
        {
            var fg = undone ? Ui.Res("Muted") : Ui.Res("Text");
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = Icons.Make(Icons.Has(icon) ? icon : "sliders", 13, fg); ic.Margin = new Thickness(8, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; if (undone) ic.Opacity = 0.7;
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = text, Foreground = fg, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal, FontStyle = undone ? FontStyles.Italic : FontStyles.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var row = new Border { Child = sp, Height = 30, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 1, 0, 1), Background = current ? Ui.Res("SelBg") : Brushes.Transparent, Cursor = Cursors.Hand,
                ToolTip = current ? "The picture is at this step" : undone ? "Click to redo up to here" : "Click to go back to here" };
            if (!current) { row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent; }
            row.MouseLeftButtonUp += (s, e) => HistoryGo(position);
            return row;
        }
        // going to a step: an open free transform or typed text is dropped (it isn't a step yet)
        public void HistoryGo(int position)
        {
            if (Host.Busy) return;
            Host.CancelTransform(); Host.CancelText();
            Doc.History.GoTo(position);
        }
        static string StepIcon(string name)
        {
            var n = (name ?? "").ToLowerInvariant();
            string[][] map = {
                new[] { "layer mask", "circle-half-stroke" },
                new[] { "fade", "circle-half-stroke" }, new[] { "transform", "expand" }, new[] { "skew", "expand" }, new[] { "perspective", "expand" }, new[] { "warp", "expand" }, new[] { "text", "font" }, new[] { "frame", "image" }, new[] { "animation", "image" }, new[] { "move layer", "layer-group" }, new[] { "move", "tool-move" }, new[] { "nudge", "tool-move" }, new[] { "brush", "tool-brush" }, new[] { "pencil", "tool-pencil" }, new[] { "eraser", "eraser" }, new[] { "erase", "eraser" },
                new[] { "gradient", "tool-gradient" }, new[] { "fill", "tool-bucket" }, new[] { "line", "tool-line" }, new[] { "arrow", "tool-arrow" }, new[] { "rectangle select", "tool-sel-rect" },
                new[] { "ellipse select", "tool-sel-ellipse" }, new[] { "rectangle", "tool-rect" }, new[] { "ellipse", "tool-ellipse" }, new[] { "text", "font" }, new[] { "lasso", "tool-lasso" },
                new[] { "wand", "wand-magic-sparkles" }, new[] { "colour range", "wand-magic-sparkles" },
                new[] { "grow", "expand" }, new[] { "shrink", "compress" }, new[] { "border", "tool-sel-rect" }, new[] { "feather", "droplet" }, new[] { "select", "tool-sel-rect" },
                new[] { "clone", "tool-stamp" }, new[] { "blur", "droplet" }, new[] { "pixelate", "tool-pixelate" }, new[] { "smudge", "tool-smudge" }, new[] { "recolour", "tool-recolor" },
                new[] { "layer", "layer-group" }, new[] { "merge", "layer-group" }, new[] { "flatten", "layer-group" }, new[] { "paste", "clipboard" }, new[] { "cut", "scissors" },
                new[] { "resize", "compress" }, new[] { "canvas", "expand" }, new[] { "rotate", "arrows-rotate" }, new[] { "flip", "right-left" }, new[] { "crop", "crop-simple" },
                new[] { "invert", "circle-half-stroke" }, new[] { "black and white", "circle-half-stroke" },
            };
            foreach (var m in map) if (n.Contains(m[0])) return m[1];
            return "sliders";
        }
        void FadeLast()
        {
            Host.Settle();
            if (!FadeOp.CanFade(Doc)) { C.Flash("circle-info", "Only a painting or adjustment step can be faded.", 3); return; }
            FadeDialog.Show(this);
        }
        void CommitOpacity(ref Layer opLayer, ref int opStart)
        {
            if (opLayer == null || Doc == null) return;
            var l = opLayer; int final = l.Opacity, startV = opStart; opLayer = null;
            if (final == startV) return;
            l.Opacity = startV; Adjust.SetLayerProps(Doc, l, l.Name, final, l.Mode, l.Visible, "Layer opacity");
        }
        public static readonly string[] Palette = {
            "#000000", "#404040", "#808080", "#C0C0C0", "#FFFFFF", "#7F0000", "#E0303A", "#FF8A3D", "#FFB45E", "#FFE45C", "#9BE15D", "#2FB86B",
            "#1E8E8E", "#4FD1E0", "#3B82F6", "#1E3A8A", "#7C4DFF", "#A98BE0", "#F590B8", "#C2185B", "#8D5524", "#C68642", "#F1C27D", "#FFDBAC" };
        Button Swatch(string hex)
        {
            uint c; Px.TryHex(hex, out c);
            var b = new Button { Style = Ui.St("Swatch"), Background = Ops.Solid(c), ToolTip = hex + "  (left = primary, right = secondary)" };
            b.Click += (s, e) => { T.Primary = c; RefreshColors(); C.SaveToolState(T); };
            b.MouseRightButtonUp += (s, e) => { T.Secondary = c; RefreshColors(); C.SaveToolState(T); e.Handled = true; };
            return b;
        }
        void PickColor(bool secondary)
        {
            var c = ColorDialog.Ask(this, secondary ? T.Secondary : T.Primary, secondary ? "Secondary colour" : "Primary colour");
            if (!c.HasValue) return;
            if (secondary) T.Secondary = c.Value; else T.Primary = c.Value;
            C.S.AddRecentColor(c.Value); RefreshColors(); RefreshRecent(); C.SaveToolState(T);
        }
        public void SwapColors() { var t = T.Primary; T.Primary = T.Secondary; T.Secondary = t; RefreshColors(); C.SaveToolState(T); }
        public void ResetColors() { T.Primary = 0xFF000000; T.Secondary = 0xFFFFFFFF; RefreshColors(); C.SaveToolState(T); }
        public void RefreshColors()
        {
            if (primarySw == null) return;
            primarySw.Background = CheckeredColor(T.Primary); secondarySw.Background = CheckeredColor(T.Secondary);
            if (!hexBox.IsKeyboardFocused) hexBox.Text = Px.Hex(T.Primary);
            Host.StyleText();
        }
        // a colour over a small checkerboard (so transparency shows)
        public static Brush CheckeredColor(uint c)
        {
            if (Px.A(c) == 255) return Ops.Solid(c);
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            dg.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)), null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 4, 4)), new RectangleGeometry(new Rect(4, 4, 4, 4)) } }));
            dg.Children.Add(new GeometryDrawing(Ops.Solid(c), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            var b = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute }; b.Freeze(); return b;
        }
        void RefreshRecent()
        {
            if (recentPanel == null) return;
            recentPanel.Children.Clear();
            foreach (var h in C.S.RecentColors.Take(12)) recentPanel.Children.Add(Swatch(h));
        }

        // ---- v1.7: layer masks (Layers menu, the half-circle button under the layers, right-click on a mask's thumbnail)
        public ContextMenu MaskMenu() { var cm = new ContextMenu(); MaskItems(cm); return cm; }
        void MaskItems(ContextMenu cm)
        {
            var l = Doc.ActiveLayer; bool has = l.Mask != null;
            if (!has)
            {
                cm.Items.Add(Item("Add mask: show everything", null, "circle-half-stroke", () => AddMask(false)));
                var fs = Item("Add mask from the selection", null, "circle-half-stroke", () => AddMask(true)); fs.IsEnabled = Doc.Sel != null; cm.Items.Add(fs);
                return;
            }
            cm.Items.Add(Item(Doc.OnMask ? "Paint on the layer" : "Paint on the mask", null, Doc.OnMask ? "image" : "circle-half-stroke", () => Doc.EditMask(!Doc.OnMask)));
            cm.Items.Add(Item(l.MaskOff ? "Turn mask on" : "Turn mask off", null, l.MaskOff ? "eye" : "eye-slash", () => Masks.SetOff(Doc, l, !l.MaskOff)));
            cm.Items.Add(Item("Invert mask", null, "circle-half-stroke", () => { Masks.Invert(Doc); Committed(); }));
            var ap = Item("Apply mask (hidden parts are erased)", null, "check", () => Masks.Apply(Doc)); ap.IsEnabled = !l.MaskOff; cm.Items.Add(ap);
            cm.Items.Add(Item("Delete mask", null, "trash-can", () => Masks.Delete(Doc)));
        }
        public void AddMask(bool fromSelection)
        {
            if (!Masks.Add(Doc, fromSelection)) return;
            Doc.EditMask(true);
        }

        // ---- layers list (top layer first)
        bool refreshing;
        readonly Dictionary<Layer, Image> thumbs = new Dictionary<Layer, Image>(), maskThumbs = new Dictionary<Layer, Image>();
        public void RefreshLayers()
        {
            if (Doc == null || layerOpacity == null) return;
            refreshing = true;
            layerList.Children.Clear(); thumbs.Clear(); maskThumbs.Clear();
            for (int i = Doc.Layers.Count - 1; i >= 0; i--) layerList.Children.Add(LayerRow(Doc.Layers[i], i));
            // v1.7: another layer was picked: scroll to it (not on every refresh, the list may be scrolled on purpose)
            if (shownLayer != Doc.ActiveLayer) { shownLayer = Doc.ActiveLayer; var row = layerList.Children[Doc.Layers.Count - 1 - Doc.Active] as FrameworkElement; if (row != null) Dispatcher.BeginInvoke(new Action(row.BringIntoView), DispatcherPriority.Loaded); }
            var a = Doc.ActiveLayer;
            layerOpacity.Value = Math.Round(a.Opacity / 2.55); layerOpacityText.Text = Math.Round(a.Opacity / 2.55) + "%";
            layerBlend.SelectedIndex = (int)a.Mode;
            refreshing = false;
            if (T.Tool == "move" || T.Tool == "text") BuildOptions();
        }
        UIElement LayerRow(Layer l, int index)
        {
            bool active = index == Doc.Active;
            var g = new Grid { Height = 46 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var eye = new Button { Content = Icons.Make(l.Visible ? "eye" : "eye-slash", 13, l.Visible ? Ui.Res("Text") : Ui.Res("Muted")), Style = Ui.St("Flat"), Padding = new Thickness(5), ToolTip = l.Visible ? "Hide layer" : "Show layer", VerticalAlignment = VerticalAlignment.Center };
            eye.Click += (s, e) => Adjust.SetLayerProps(Doc, l, l.Name, l.Opacity, l.Mode, !l.Visible, l.Visible ? "Hide layer" : "Show layer");
            var img = new Image { Width = 50, Height = 36, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Source = Thumb(l.S, 100, 72); thumbs[l] = img;
            var thumbBorder = new Border { Child = img, BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(2, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.White };
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(new TextBlock { Text = l.Name, Foreground = Ui.Res("Text"), FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis });
            var info = (l.Text != null ? "Text - " : "") + Math.Round(l.Opacity / 2.55) + "%" + (l.Mode != BlendMode.Normal ? " - " + Blend.Title(l.Mode) : "") + (Doc.Animated ? " - " + l.Delay + " ms" : "") + (l.Visible ? "" : " - hidden") + (l.Mask != null && l.MaskOff ? " - mask off" : "");   // v1.5: text, frame delay
            names.Children.Add(new TextBlock { Text = info, Foreground = Ui.Res("Muted"), FontSize = 11 });
            Grid.SetColumn(thumbBorder, 1); Grid.SetColumn(names, 3);
            g.Children.Add(eye); g.Children.Add(thumbBorder); g.Children.Add(names);
            // v1.7: the mask beside the layer; the one being painted has the accent line around it
            if (l.Mask != null)
            {
                bool onMask = active && Doc.OnMask;
                var mi = new Image { Width = 40, Height = 36, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Opacity = l.MaskOff ? 0.35 : 1 };
                RenderOptions.SetBitmapScalingMode(mi, BitmapScalingMode.HighQuality); mi.Source = Thumb(l.Mask, 80, 72); maskThumbs[l] = mi;
                var mg = new Grid(); mg.Children.Add(mi);
                if (l.MaskOff) mg.Children.Add(new System.Windows.Shapes.Line { X1 = 0, Y1 = 1, X2 = 1, Y2 = 0, Stretch = Stretch.Fill, Stroke = Ops.Solid(0xFFE5484D), StrokeThickness = 2 });
                Action<Border, bool> mark = (bd, on) => { bd.BorderThickness = new Thickness(on ? 2 : 1); bd.BorderBrush = on ? (Brush)Accent.Brush : Ui.Res("Line"); };
                var maskBorder = new Border { Child = mg, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Background = Ui.Res("Panel"), ToolTip = "The layer's mask: click to paint on it, Shift+click turns it off or on, right-click for more" };
                mark(thumbBorder, active && !onMask); mark(maskBorder, onMask);
                thumbBorder.ToolTip = "The layer's own pixels: click to paint on them";
                Action pick = () => { if (Doc.Active != index) { Doc.Active = index; RefreshLayers(); RefreshStatus(); } };
                thumbBorder.MouseLeftButtonDown += (s, e) => { if (e.ClickCount > 1) return; e.Handled = true; pick(); Doc.EditMask(false); };
                maskBorder.MouseLeftButtonDown += (s, e) => { e.Handled = true; ClickMask(l, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); };
                maskBorder.MouseRightButtonUp += (s, e) => { e.Handled = true; pick(); var cm = MaskMenu(); cm.Placement = PlacementMode.MousePoint; cm.IsOpen = true; };
                Grid.SetColumn(maskBorder, 2); g.Children.Add(maskBorder);
            }
            // v1.1: no outlines - the picked layer is tinted, the others light up under the mouse
            var row = new Border { Child = g, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 1, 0, 1), Padding = new Thickness(2, 0, 4, 0), Background = active ? Ui.Res("SelBg") : Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Double-click for properties" };
            if (!active) { row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent; }
            row.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { RenameLayer(l); return; }
                if (Doc.Active != index) { Doc.Active = index; RefreshLayers(); RefreshStatus(); }
            };
            return row;
        }
        public void ClickMask(Layer l, bool toggle)
        {
            if (toggle) { Masks.SetOff(Doc, l, !l.MaskOff); return; }
            int i = Doc.Layers.IndexOf(l); if (i < 0) return;
            if (Doc.Active != i) { Doc.Active = i; RefreshLayers(); RefreshStatus(); }
            Doc.EditMask(true);
        }
        // a small picture of a layer over a checkerboard (nearest samples - cheap even for 8K)
        public static BitmapSource Thumb(Surface s, int maxW, int maxH)
        {
            double k = Math.Min((double)maxW / s.W, (double)maxH / s.H);
            int w = Math.Max(1, (int)Math.Round(s.W * k)), h = Math.Max(1, (int)Math.Round(s.H * k));
            var px = new uint[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = Math.Min(s.H - 1, (int)((y + 0.5) / k));
                for (int x = 0; x < w; x++)
                {
                    int sx = Math.Min(s.W - 1, (int)((x + 0.5) / k)); uint ck = (((x >> 3) + (y >> 3)) & 1) == 0 ? 0xFFFFFFFF : 0xFFD6D6D6;
                    px[y * w + x] = Px.Over(ck, s.P[sy * s.W + sx], 255, BlendMode.Normal);
                }
            }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b;
        }
        void RefreshThumbs() { if (Doc == null) return; foreach (var kv in thumbs) kv.Value.Source = Thumb(kv.Key.S, 100, 72); foreach (var kv in maskThumbs) if (kv.Key.Mask != null) kv.Value.Source = Thumb(kv.Key.Mask, 80, 72); }
        // v1.5: Layers > Animation - saving as .gif writes each visible layer as a frame (bottom first), with its delay
        public void ToggleAnimation()
        {
            Host.Settle();
            Doc.Animated = !Doc.Animated; Doc.History.MarkDirty(); RefreshLayers();
            C.Flash("image", Doc.Animated ? "Animation on: save as .gif and each visible layer becomes a frame (bottom first). Layer properties sets a frame's delay." : "Animation off: a .gif saves the picture flattened.", 5);
        }
        void RenameLayer(Layer l)
        {
            var r = LayerDialog.Ask(this, l);
            if (r == null) return;
            Adjust.SetLayerProps(Doc, l, r.Name, r.Opacity, r.Mode, r.Visible, r.Delay, "Layer properties");
        }

        // ---- status bar
        UIElement StatusBar()
        {
            var dp = new DockPanel { Margin = new Thickness(16, 0, 16, 6), LastChildFill = true };
            Func<string, TextBlock> cell = tip => new TextBlock { Foreground = Ui.Res("Muted"), FontSize = 11, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
            stMem = cell("Undo steps and the memory they use"); stZoom = cell("Zoom"); stSize = cell("Picture size"); stSel = cell("Selection size"); stPos = cell("Pointer position (pixels)");
            foreach (var t in new[] { stMem, stZoom, stSize, stSel, stPos }) { DockPanel.SetDock(t, System.Windows.Controls.Dock.Right); dp.Children.Add(t); }
            stTool = new TextBlock { Foreground = Ui.Res("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(stTool);
            return new Border { Background = Ui.Res("Bg"), Child = dp };   // a slim status line, no border
        }
        public void RefreshStatus()
        {
            if (stSize == null || Doc == null) return;
            stSize.Text = Doc.W + " x " + Doc.H + " px  -  " + Doc.Layers.Count + (Doc.Layers.Count == 1 ? " layer" : " layers");
            stSel.Text = Doc.Sel == null ? "" : "Selection " + Doc.Sel.Bounds.W + " x " + Doc.Sel.Bounds.H;
            stMem.Text = "Undo " + Doc.History.UndoCount + "  -  " + Sizes.Mb(Doc.History.Bytes);
            stTool.Text = Host.Transforming ? TransformHintFor(Host.Transform.Kind) : (Doc.OnMask ? "On the mask of \"" + Doc.ActiveLayer.Name + "\" - " : "") + ToolInfo.Get(T.Tool).Hint;
        }
        void RefreshZoom()
        {
            var z = Host.View.Zoom * 100; var s = z >= 10 ? Math.Round(z).ToString() : Math.Round(z, 1).ToString();
            if (zoomText != null) zoomText.Text = s + "%";
            if (stZoom != null) stZoom.Text = s + "%";
        }
        public void RefreshTitle() { if (Doc == null) return; Title = StartShown ? "Hallow Paint" : Doc.Name + (Doc.Dirty ? " *" : "") + " - Hallow Paint"; RefreshTabMarks(); }

        // ================================================================ commands
        public void Undo() { if (Host.EditingText) { Host.CancelText(); return; } if (Host.Transforming) { Host.CancelTransform(); return; } if (Host.Busy) return; Doc.History.Undo(); }
        public void Redo() { if (Host.Busy || Host.Transforming) return; Doc.History.Redo(); }
        public void ToggleRulers() { C.S.Rulers = !C.S.Rulers; C.S.Save(); ApplyRulers(); }
        public void TogglePixelGrid() { C.S.PixelGrid = !C.S.PixelGrid; C.S.Save(); Host.View.PixelGrid = C.S.PixelGrid; Host.View.Refresh(); }
        void InvertSelection() { Doc.SetSelection(Doc.Sel == null ? null : Doc.Sel.Inverted(), "Invert selection"); }
        public void EraseSelection() { Ops.FillSelection(Doc, 0, "Erase selection"); Committed(); }
        public void FillSelection() { if (Ops.FillSelection(Doc, T.Primary, "Fill selection") != null) { C.S.AddRecentColor(T.Primary); RefreshRecent(); } Committed(); }
        void Committed() { thumbSoon.Stop(); thumbSoon.Start(); }

        // copy: the selection's pixels of the active layer (or the whole picture with merged), cropped to the selection's bounds
        public Surface CopySurface(bool merged)
        {
            var src = merged ? new Surface(Doc.W, Doc.H, Doc.Comp) : Doc.OnMask ? Doc.Target : Masks.Seen(Doc.ActiveLayer);   // v1.7: as its mask shows it
            var r = Doc.Sel == null ? Doc.Bounds : Doc.Sel.Bounds;
            var o = new Surface(r.W, r.H, src.CopyRect(r));
            if (Doc.Sel != null && !Doc.Sel.IsRect) for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++) o.P[y * r.W + x] = Ops.MoveOp.Lift(o.P[y * r.W + x], Doc.Sel.M[(r.Y + y) * Doc.W + r.X + x]);
            return o;
        }
        public void Copy(bool merged) { HallowPaint.Clip.Current.SetImage(ImageIO.ToBitmap(CopySurface(merged))); C.Flash("copy", merged ? "Copied the picture (all visible layers)." : "Copied.", 1.5); }
        public void Cut() { HallowPaint.Clip.Current.SetImage(ImageIO.ToBitmap(CopySurface(false))); Ops.FillSelection(Doc, 0, "Cut"); Committed(); }
        public void Paste()
        {
            var b = HallowPaint.Clip.Current.GetImage();
            if (b == null) { C.Flash("clipboard", "There's no picture on the clipboard.", 2.5); return; }
            var s = ImageIO.FromBitmap(b);
            bool expand = false;
            if ((s.W > Doc.W || s.H > Doc.H) && !C.SnapMode)
                expand = MessageBox.Show(this, "The pasted picture (" + s.W + " x " + s.H + ") is bigger than the canvas (" + Doc.W + " x " + Doc.H + ").\n\nMake the canvas bigger to fit it?", "Paste", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
            PasteAsLayer(Doc, s, expand);
            SelectTool("move"); Committed();
        }
        // a pasted picture as a new layer at the top-left of the view's picture, selected (so the move tool can place it)
        public static void PasteAsLayer(Document d, Surface s, bool expandCanvas)
        {
            if (expandCanvas && (s.W > d.W || s.H > d.H)) Adjust.CanvasSize(d, Math.Max(d.W, s.W), Math.Max(d.H, s.H), 0);
            var l = new Surface(d.W, d.H); var r = new PxRect(0, 0, Math.Min(s.W, d.W), Math.Min(s.H, d.H));
            for (int y = 0; y < r.H; y++) Array.Copy(s.P, y * s.W, l.P, y * d.W, r.W);
            Adjust.AddLayer(d, l, "Pasted");
            d.SetSelection(Selection.Rect(d.W, d.H, r), "Select pasted");
        }
        void DropAsLayers(DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files == null) return;
            foreach (var f in files.Where(ImageIO.CanOpen))
            {
                try { var nd = ImageIO.Open(f); PasteAsLayer(Doc, nd.Flatten(), false); Doc.ActiveLayer.Name = System.IO.Path.GetFileNameWithoutExtension(f); RefreshLayers(); }
                catch (Exception ex) { C.Flash("triangle-exclamation", "Couldn't add that picture: " + Crash.NoPaths(ex.Message), 4); }
            }
        }
        void OnDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files == null) return;
            foreach (var f in files) C.OpenFile(f, this);
            e.Handled = true;
        }

        public bool Save(bool saveAs)
        {
            Host.Settle();
            if (StartShown) return false;
            string path = Doc.Path;
            // v1.4: a picture opened from a format this PC can't write (WebP, AVIF without an encoder) goes through Save as
            bool cantWrite = path != null && !Codecs.CanSave(Codecs.Live, System.IO.Path.GetExtension(path));
            if (saveAs || path == null || ImageIO.Kind(path) == "ico" || cantWrite)
            {
                var formats = ImageIO.SaveFormats(Codecs.Live);
                var kind = Doc.Animated && Doc.Layers.Count > 1 ? "gif" : Doc.HasLayers ? "hpaint" : path == null ? "png" : ImageIO.Kind(path);
                if (formats.All(f => f.Kind != kind)) kind = "png";
                var ext = formats.First(f => f.Kind == kind).Ext;
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = ImageIO.SaveFilterFor(formats), FileName = System.IO.Path.GetFileNameWithoutExtension(Doc.Name) + ext, AddExtension = true, OverwritePrompt = true };
                if (path != null) { try { dlg.InitialDirectory = System.IO.Path.GetDirectoryName(path); } catch { } }
                dlg.FilterIndex = ImageIO.FilterIndex(formats, kind);
                if (cantWrite && !saveAs) C.Flash("circle-info", Codecs.MissingEncoder(System.IO.Path.GetExtension(path)), 6);
                if (dlg.ShowDialog(this) != true) return false;
                path = dlg.FileName;
            }
            return SaveTo(path);
        }
        public bool SaveTo(string path)
        {
            try
            {
                ImageIO.Save(Doc, path, C.S.JpegQuality, C.S.KeepMetadata);
                if (ImageIO.Kind(path) == "ico") { C.Flash("file-export", "Saved the icon (7 sizes, 16 to 256 px).", 3); return true; }
                Doc.Path = path; Doc.History.MarkSaved(); C.AddRecent(path); RefreshTitle(); RefreshTabs();
                var kind = ImageIO.Kind(path);
                if (kind == "gif" && Doc.Animated && Doc.Layers.Count > 1) { int nf = GifAnim.FrameLayers(Doc).Count; C.Flash("image", "Saved an animated GIF (" + nf + (nf == 1 ? " frame" : " frames") + "). Save as .hpaint to keep the layers' own settings too.", 4); }
                else if (kind == "gif" && Doc.Layers.Count > 1) C.Flash("layer-group", "Saved flattened. Turn on Layers > Animation to save each layer as a frame.", 5);
                else if (Doc.HasLayers && kind != "hpaint") C.Flash("layer-group", "Saved flattened. Save as .hpaint to keep the layers" + (Doc.Layers.Exists(l => l.Mask != null) ? " and masks." : "."), 4);
                else if (Doc.Meta != null && C.S.KeepMetadata && kind != "hpaint" && !ImageIO.LastSaveKeptMeta) C.Flash("floppy-disk", "Saved. Hallow Paint can't put the photo details (camera, date, location) into a " + StartList.KindLabel(path) + " file, so they were left out.", 4);
                else C.Flash("floppy-disk", "Saved.", 1.5);
                return true;
            }
            catch (NotSupportedException ex) { MessageBox.Show(this, ex.Message, "Hallow Paint"); return false; }
            catch (Exception ex) { MessageBox.Show(this, "Couldn't save: " + ex.Message, "Hallow Paint"); return false; }
        }
        void ExportIco()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Icon|*.ico", FileName = System.IO.Path.GetFileNameWithoutExtension(Doc.Name) + ".ico", AddExtension = true };
            if (dlg.ShowDialog(this) != true) return;
            SaveTo(dlg.FileName);
        }

        void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Host.Settle();
            // v1.4: every unsaved tab is asked about (shown first, so the question is about the picture on screen)
            if (!ClosingForQuit && !C.SnapMode)
                foreach (var t in tabs.Where(x => x.Doc.Dirty).ToList())
                {
                    SelectTab(tabs.IndexOf(t));
                    var r = MessageBox.Show(this, "Save changes to " + Doc.Name + " before closing?", "Hallow Paint", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (r == MessageBoxResult.Cancel || (r == MessageBoxResult.Yes && !Save(false))) { e.Cancel = true; return; }
                }
            if (!C.SnapMode)
            {
                C.S.WinMax = WindowState == System.Windows.WindowState.Maximized;
                if (WindowState == System.Windows.WindowState.Normal) { C.S.WinW = Width; C.S.WinH = Height; }
                C.S.Save();
            }
        }

        // ================================================================ keys
        void OnKey(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var m = Keyboard.Modifiers; bool ctrl = (m & ModifierKeys.Control) != 0, shift = (m & ModifierKeys.Shift) != 0, alt = (m & ModifierKeys.Alt) != 0;
            bool inText = Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox;
            if (inText && !(ctrl && (key == Key.S || key == Key.O || key == Key.N))) return;   // typing in a box: the box gets the keys
            // v1.4: tabs - Ctrl+Tab / Ctrl+Shift+Tab (or Ctrl+PageDown / PageUp) cycle, Ctrl+W closes the picture
            // v1.5: Ctrl+Shift+PageUp / PageDown move the picture's tab left / right
            if (ctrl && shift && (key == Key.PageDown || key == Key.PageUp)) { e.Handled = true; if (!Host.Busy && cur != null) MoveTab(tabs.IndexOf(cur), tabs.IndexOf(cur) + (key == Key.PageUp ? -1 : 1)); return; }
            if (ctrl && (key == Key.Tab || key == Key.PageDown || key == Key.PageUp)) { e.Handled = true; if (!Host.Busy) CycleTab(key == Key.PageUp || (key == Key.Tab && shift) ? -1 : 1); return; }
            if (StartShown)
            {
                // the start page: only the file keys
                e.Handled = true;
                if (ctrl && key == Key.N) C.NewImage(this);
                else if (ctrl && key == Key.O) C.OpenDialog(this);
                else if (ctrl && key == Key.V) C.PasteNew(this);
                else if (ctrl && key == Key.W) CloseActive();
                else if (key == Key.Escape && tabs.Count > 0) SelectTab(LastTabIndex);
                else if (key == Key.F1) C.OpenSettings(this, "keys");
                else e.Handled = false;
                return;
            }
            if (key == Key.Space && !ctrl) { Host.SpaceDown(true); e.Handled = true; return; }
            e.Handled = true;
            bool arrow = key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down;
            int step = shift ? 10 : 1;
            int ndx = key == Key.Left ? -step : key == Key.Right ? step : 0, ndy = key == Key.Up ? -step : key == Key.Down ? step : 0;
            // v1.2: while a free transform is open: Enter applies, Esc (or Ctrl+Z) cancels, arrows nudge; anything else applies it first
            if (Host.Transforming)
            {
                if (!ctrl && key == Key.Enter) { Host.ApplyTransform(); return; }
                if (!ctrl && key == Key.Escape) { Host.CancelTransform(); return; }
                if (ctrl && key == Key.Z && !shift) { Host.CancelTransform(); return; }
                if (arrow && !ctrl && !alt) { Host.Nudge(ndx, ndy); return; }
                if (ctrl && key == Key.T) return;
                if (key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt) { e.Handled = false; return; }
                Host.Settle();
            }
            if (arrow && !ctrl && !alt) { if (T.Tool == "move") Host.Nudge(ndx, ndy); else e.Handled = false; return; }
            if (ctrl)
            {
                switch (key)
                {
                    case Key.T: FreeTransform(alt); return;
                    case Key.N: if (shift) Adjust.AddLayer(Doc); else C.NewImage(this); return;
                    case Key.O: C.OpenDialog(this); return;
                    case Key.S: Save(shift); return;
                    case Key.W: CloseActive(); return;
                    case Key.P: Print(); return;
                    case Key.Z: if (shift) Redo(); else Undo(); return;
                    case Key.Y: Redo(); return;
                    case Key.X: if (shift) { if (Doc.Sel != null) Adjust.CropToSelection(Doc); } else Cut(); return;
                    case Key.C: Copy(shift); return;
                    case Key.V: if (alt) C.PasteNew(this); else Paste(); return;
                    case Key.A: Doc.SetSelection(Selection.All(Doc.W, Doc.H), "Select all"); return;
                    case Key.D: if (alt) { if (Doc.Sel != null) SelectAmountDialog.Show(this, "Feather"); } else if (shift) Adjust.DuplicateLayer(Doc); else Doc.SetSelection(null, "Deselect"); return;
                    case Key.I: if (shift) Adjust.Apply(Doc, AdjustKind.Invert, new AdjustParams()); else InvertSelection(); return;
                    case Key.G: if (shift) Adjust.Apply(Doc, AdjustKind.Grayscale, new AdjustParams()); else Adjust.RotateImage(Doc, 3); return;
                    case Key.H: Adjust.RotateImage(Doc, 1); return;
                    case Key.J: Adjust.RotateImage(Doc, 2); return;
                    case Key.R: if (alt) ToggleRulers(); else if (shift) CanvasSizeDialog.Show(this); else ResizeDialog.Show(this); return;
                    case Key.L: AdjustDialog.Show(this, AdjustKind.Levels); return;
                    case Key.U: if (shift) AdjustDialog.Show(this, AdjustKind.HueSaturation); return;
                    case Key.M: if (shift) AdjustDialog.Show(this, AdjustKind.Curves); else Adjust.MergeDown(Doc); return;
                    case Key.F: if (shift) Adjust.Flatten(Doc); return;
                    case Key.OemPlus: case Key.Add: Host.View.ZoomStep(1); return;
                    case Key.OemMinus: case Key.Subtract: Host.View.ZoomStep(-1); return;
                    case Key.D0: case Key.NumPad0: case Key.B: Host.View.Fit(true); return;
                    case Key.D1: case Key.NumPad1: Host.View.ActualSize(); return;
                    case Key.OemCloseBrackets: Adjust.MoveLayer(Doc, 1); return;
                    case Key.OemOpenBrackets: Adjust.MoveLayer(Doc, -1); return;
                    case Key.OemQuotes: TogglePixelGrid(); return;
                    case Key.Delete: if (shift) Adjust.DeleteLayer(Doc); return;
                }
                e.Handled = false; return;
            }
            switch (key)
            {
                case Key.Delete: EraseSelection(); return;
                case Key.Back: FillSelection(); return;
                case Key.Escape: if (Host.EditingText) Host.CancelText(); else if (Doc.Sel != null) Doc.SetSelection(null, "Deselect"); return;
                case Key.Enter: if (Host.EditingText) Host.CommitText(); else if (Doc.ActiveLayer.Text != null) { SelectTool("text"); Host.EditTextLayer(Doc.ActiveLayer); } return;   // v1.5: Enter edits a text layer
                case Key.X: SwapColors(); return;
                case Key.D: ResetColors(); return;
                case Key.OemOpenBrackets: T.Brush.Size = Math.Max(1, Math.Round(T.Brush.Size / 1.2)); BuildOptions(); C.SaveToolState(T); Host.View.InvalidateVisual(); return;
                case Key.OemCloseBrackets: T.Brush.Size = Math.Min(500, Math.Max(T.Brush.Size + 1, Math.Round(T.Brush.Size * 1.2))); BuildOptions(); C.SaveToolState(T); Host.View.InvalidateVisual(); return;
                case Key.F1: C.OpenSettings(this, "keys"); return;
                case Key.F4: RenameLayer(Doc.ActiveLayer); return;
            }
            if (!alt && !shift && key >= Key.A && key <= Key.Z) { var k = key.ToString(); if (ToolInfo.All.Any(t => t.Key == k)) { ToolKey(k); return; } }
            e.Handled = false;
        }
    }

    public static class Sizes
    {
        public static string Mb(long bytes)
        {
            if (bytes < 1024 * 1024) return Math.Max(0, bytes / 1024) + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
        }
    }
}
