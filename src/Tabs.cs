// Hallow Paint 1.4 - several pictures in one window (tabs) and the start page (new / open / paste, recent pictures with thumbnails).
// Each tab keeps its own picture, undo and zoom / scroll; the tools, colours and panels are the window's. The start page shows when a
// window has no picture (a fresh start, or the last tab closed) or from the "+" / File > Start page. Thumbnails are made once, small,
// and kept in %APPDATA%\HallowPaint\thumbs\ under a hash (no names or paths in the file names); a recent picture that's gone just
// drops off the list. The pure parts (tab order after a close, the recent list, "2 days ago", the thumbnail cache) are tested.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace HallowPaint
{
    // one tab: its picture and where its view was (zoom / scroll) when another tab was picked
    public class PaintTab
    {
        public Document Doc; public bool HasView, Fitted; public double Zoom = 1, OffX, OffY;
    }

    // which tab is picked after a close (pure)
    public static class TabMath
    {
        // active / closed: indexes before the close; countAfter: tabs left. -1 = none left (the start page)
        public static int AfterClose(int active, int closed, int countAfter)
        {
            if (countAfter <= 0) return -1;
            if (active < 0) return -1;
            if (closed == active) return Math.Min(closed, countAfter - 1);   // the tab to the right takes its place (or the one to the left)
            return closed < active ? active - 1 : active;
        }
        public static int Cycle(int index, int count, int dir) { if (count <= 0) return -1; return ((index + dir) % count + count) % count; }
        // v1.5: where a tab dragged to x lands - the slot whose middle it has passed (lefts: each tab's left edge, widths: its width)
        public static int DropIndex(double x, IList<double> lefts, IList<double> widths, int from)
        {
            int n = lefts.Count; if (n == 0) return -1;
            int to = from;
            for (int i = 0; i < n; i++)
            {
                double mid = lefts[i] + widths[i] / 2;
                if (i < from && x < mid) { to = i; break; }
                if (i > from && x > mid) to = i;
            }
            return Math.Max(0, Math.Min(n - 1, to));
        }
        // a list with one item moved from one place to another (both clamped)
        public static void Move<T>(List<T> list, int from, int to)
        {
            if (from < 0 || from >= list.Count) return;
            to = Math.Max(0, Math.Min(list.Count - 1, to)); if (to == from) return;
            var x = list[from]; list.RemoveAt(from); list.Insert(to, x);
        }
    }

    // a tile on the start page
    public class StartEntry { public string Path, Name, Info; public BitmapSource Thumb; }

    public static class StartList
    {
        // the recent pictures that are still there (in order); the gone ones go into dropped
        public static List<string> Existing(IEnumerable<string> recent, Func<string, bool> exists, List<string> dropped)
        {
            var keep = new List<string>();
            foreach (var r in recent ?? new string[0])
            {
                bool ok; try { ok = !string.IsNullOrWhiteSpace(r) && exists(r); } catch { ok = false; }
                if (ok) keep.Add(r); else if (dropped != null) dropped.Add(r);
            }
            return keep;
        }
        public static string Ago(DateTime then, DateTime now)
        {
            var d = now - then;
            if (d.TotalSeconds < 0) return "Just now";
            if (d.TotalMinutes < 1) return "Just now";
            if (d.TotalMinutes < 60) { int m = (int)d.TotalMinutes; return m == 1 ? "1 minute ago" : m + " minutes ago"; }
            if (d.TotalHours < 24 && then.Date == now.Date) { int h = (int)d.TotalHours; return h == 1 ? "1 hour ago" : h + " hours ago"; }
            int days = (int)(now.Date - then.Date).TotalDays;
            if (days <= 1) return "Yesterday";
            if (days < 7) return days + " days ago";
            return then.Year == now.Year ? then.ToString("d MMM") : then.ToString("d MMM yyyy");
        }
        public static string KindLabel(string path)
        {
            var k = ImageIO.Kind(path);
            switch (k) { case "jpg": return "JPEG"; case "hpaint": return "Layers"; case "ico": return "Icon"; default: return k.ToUpperInvariant(); }
        }
        public static List<StartEntry> Entries(List<string> recent, DateTime now)
        {
            var o = new List<StartEntry>();
            foreach (var p in recent)
            {
                string when = ""; try { when = Ago(File.GetLastWriteTime(p), now); } catch { }
                o.Add(new StartEntry { Path = p, Name = System.IO.Path.GetFileName(p), Info = KindLabel(p) + (when.Length > 0 ? "  -  changed " + when.ToLowerInvariant() : "") });
            }
            return o;
        }
    }

    // small thumbnails of recent pictures, made once and kept (PNG, at most MaxW x MaxH) until the picture changes or leaves the list
    public static class ThumbCache
    {
        public const int MaxW = 280, MaxH = 180;
        public static string Dir { get { return System.IO.Path.Combine(Paths.Dir, "thumbs"); } }
        // the file name: a hash of the path, size and change time (a changed picture gets a new thumbnail; no names on disk)
        public static string Key(string path, long length, DateTime changedUtc)
        {
            var s = (path ?? "").ToLowerInvariant() + "|" + length + "|" + changedUtc.Ticks;
            using (var sha = SHA1.Create()) return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(s)).Take(16).Select(b => b.ToString("x2")));
        }
        public static string KeyFor(string path) { var fi = new FileInfo(path); return Key(fi.FullName, fi.Length, fi.LastWriteTimeUtc); }
        public static string FileFor(string path) { return System.IO.Path.Combine(Dir, KeyFor(path) + ".png"); }
        // the thumbnail (from the cache, or made now and cached); null when the picture is gone or can't be read
        public static BitmapSource Get(string path)
        {
            try
            {
                ImageIO.Guard(path);
                if (!File.Exists(path)) return null;
                var cached = FileFor(path);
                if (File.Exists(cached)) { var b = Load(cached); if (b != null) return b; }
                var s = Make(path, MaxW, MaxH); if (s == null) return null;
                var bmp = ImageIO.ToBitmap(s);
                try
                {
                    Directory.CreateDirectory(Dir);
                    ImageIO.WriteAtomically(cached, f => { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); enc.Save(f); });
                }
                catch { }
                return bmp;
            }
            catch { return null; }
        }
        static BitmapSource Load(string file)
        {
            try { using (var f = File.OpenRead(file)) { var d = BitmapDecoder.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); var fr = d.Frames[0]; fr.Freeze(); return fr; } } catch { return null; }
        }
        // a small picture of the file: .hpaint's own preview, else the picture decoded small (WIC scales while decoding)
        public static Surface Make(string path, int maxW, int maxH)
        {
            ImageIO.Guard(path);
            Surface s;
            if (ImageIO.Kind(path) == "hpaint") s = HpaintPreview(path);
            else
            {
                int w, h;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var dec = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    var fr0 = dec is IconBitmapDecoder ? dec.Frames.OrderByDescending(x => x.PixelWidth).First() : dec.Frames[0];
                    w = fr0.PixelWidth; h = fr0.PixelHeight;
                    if ((w > maxW * 2 || h > maxH * 2) && !(dec is IconBitmapDecoder))
                    {
                        // decode at about twice the thumbnail size (fast for big JPEGs), then fit exactly
                        var bi = new BitmapImage(); f.Position = 0;
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.StreamSource = f;
                        if ((long)w * maxH >= (long)h * maxW) bi.DecodePixelWidth = Math.Min(w, maxW * 2); else bi.DecodePixelHeight = Math.Min(h, maxH * 2);
                        bi.EndInit(); bi.Freeze();
                        s = ImageIO.FromBitmap(bi);
                    }
                    else s = ImageIO.FromBitmap(fr0);
                }
            }
            if (s == null) return null;
            return Fit(s, maxW, maxH);
        }
        public static Surface Fit(Surface s, int maxW, int maxH)
        {
            double k = Math.Min(1.0, Math.Min((double)maxW / s.W, (double)maxH / s.H));
            if (k >= 1) return s;
            return Adjust.Resize(s, Math.Max(1, (int)Math.Round(s.W * k)), Math.Max(1, (int)Math.Round(s.H * k)), Adjust.Resampling.Bicubic);
        }
        static Surface HpaintPreview(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var z = new System.IO.Compression.ZipArchive(f, System.IO.Compression.ZipArchiveMode.Read))
            {
                var e = z.GetEntry("preview.png"); if (e == null || e.Length > 16 * 1024 * 1024) return null;
                using (var es = e.Open()) using (var ms = new MemoryStream()) { es.CopyTo(ms); ms.Position = 0; return ImageIO.Decode(ms); }
            }
        }
        // removes the thumbnails of pictures no longer in the list; returns how many went
        public static int Prune(IEnumerable<string> keepPaths)
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(Dir)) return 0;
                var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in keepPaths) { try { if (File.Exists(p)) keep.Add(KeyFor(p) + ".png"); } catch { } }
                foreach (var f in Directory.GetFiles(Dir, "*.png")) if (!keep.Contains(System.IO.Path.GetFileName(f))) { try { File.Delete(f); n++; } catch { } }
            }
            catch { }
            return n;
        }
    }

    public partial class MainWindow
    {
        readonly List<PaintTab> tabs = new List<PaintTab>();
        PaintTab cur, lastTab;           // cur = null: the start page is showing
        Document placeholder;            // what the (hidden) canvas holds on the start page - never saved, never counted
        readonly Dictionary<string, Button> menuButtons = new Dictionary<string, Button>();
        FrameworkElement menuEditIcons, editor; Border startHost; StackPanel tabPanel; ScrollViewer tabScroll;
        public List<StartEntry> StartEntries;   // --snap: made-up recent pictures (nothing is read from disk)
        int startGen;

        public bool StartShown { get { return cur == null; } }
        public List<Document> Docs { get { return tabs.Select(t => t.Doc).ToList(); } }
        public int TabCount { get { return tabs.Count; } }
        public int ActiveTab { get { return cur == null ? -1 : tabs.IndexOf(cur); } }
        int LastTabIndex { get { int i = lastTab == null ? -1 : tabs.IndexOf(lastTab); return i >= 0 ? i : tabs.Count - 1; } }
        public Document TabDoc(int i) { return tabs[i].Doc; }
        Document Placeholder() { if (placeholder == null) { placeholder = Document.New(640, 400, 0xFFFFFFFF); placeholder.Untitled = "Start"; } return placeholder; }

        void SaveView()
        {
            if (cur == null) return;
            var v = Host.View; cur.HasView = true; cur.Zoom = v.Zoom; cur.OffX = v.OffX; cur.OffY = v.OffY; cur.Fitted = v.Fitted;
        }
        // a picture into this window: into the active tab when that one is an untouched blank, else a new tab after the active one
        public void AddTab(Document d)
        {
            if (d == null) return;
            Host.Settle();
            if (cur != null && Untouched) { cur.Doc = d; cur.HasView = false; Attach(cur); return; }
            SaveView();
            var t = new PaintTab { Doc = d };
            int at = cur == null ? tabs.Count : tabs.IndexOf(cur) + 1;
            tabs.Insert(at, t); cur = t; lastTab = t;
            Attach(t);
        }
        public void SelectTab(int i)
        {
            if (i < 0 || i >= tabs.Count || Host.Busy) return;
            if (tabs[i] == cur) return;
            Host.Settle(); SaveView();
            cur = tabs[i]; lastTab = cur;
            Attach(cur);
        }
        public void CycleTab(int dir)
        {
            if (tabs.Count == 0) return;
            int i = cur == null ? LastTabIndex : tabs.IndexOf(cur);
            SelectTab(TabMath.Cycle(i, tabs.Count, dir));
        }
        // closes a tab (asking to save first when ask is set); false = it stays (cancelled)
        public bool CloseTab(int i, bool ask)
        {
            if (i < 0 || i >= tabs.Count) return false;
            var t = tabs[i];
            if (t == cur) Host.Settle();
            if (ask && t.Doc.Dirty && !C.SnapMode)
            {
                SelectTab(i);
                var r = MessageBox.Show(this, "Save changes to " + t.Doc.Name + " before closing it?", "Hallow Paint", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (r == MessageBoxResult.Cancel || (r == MessageBoxResult.Yes && !Save(false))) return false;
            }
            int active = cur == null ? -1 : tabs.IndexOf(cur);
            tabs.RemoveAt(i);
            if (lastTab == t) lastTab = null;
            if (t == cur)
            {
                int next = TabMath.AfterClose(active, i, tabs.Count);
                if (next < 0) { cur = null; Attach(null); }
                else { cur = tabs[next]; lastTab = cur; Attach(cur); }
            }
            else RefreshTabs();
            C.WriteStatus(false);
            return true;
        }
        // Ctrl+W: the picture's tab; on the start page: back to the last tab, or the window when there's none
        public void CloseActive()
        {
            if (cur != null) { CloseTab(tabs.IndexOf(cur), true); return; }
            if (tabs.Count > 0) SelectTab(LastTabIndex); else Close();
        }
        public void ShowStart()
        {
            if (Host.Busy) return;
            Host.Settle(); SaveView();
            if (cur != null) lastTab = cur;
            cur = null; Attach(null);
        }
        // v1.5: a tab moved to another place in the strip (drag it, or Ctrl+Shift+PageUp / PageDown)
        public void MoveTab(int from, int to)
        {
            if (from < 0 || from >= tabs.Count) return;
            to = Math.Max(0, Math.Min(tabs.Count - 1, to)); if (to == from) return;
            TabMath.Move(tabs, from, to); RefreshTabs();
        }
        // ---- v1.5: dragging a tab along the strip
        PaintTab dragTab; Point dragFrom; bool tabDragging;
        public bool TabDragging { get { return tabDragging; } }
        void TabPressed(PaintTab t, MouseButtonEventArgs e) { dragTab = t; dragFrom = e.GetPosition(tabPanel); tabDragging = false; }
        // also called by the tests with a position along the strip
        public void TabDragTo(double x)
        {
            if (dragTab == null) return;
            int from = tabs.IndexOf(dragTab); if (from < 0) { dragTab = null; return; }
            if (!tabDragging) { if (Math.Abs(x - dragFrom.X) < 6) return; tabDragging = true; tabPanel.CaptureMouse(); }
            var lefts = new List<double>(); var widths = new List<double>();
            for (int i = 0; i < tabs.Count && i < tabPanel.Children.Count; i++)
            {
                var el = tabPanel.Children[i] as FrameworkElement; if (el == null) return;
                lefts.Add(el.TranslatePoint(new Point(0, 0), tabPanel).X); widths.Add(el.ActualWidth + 4);
            }
            int to = TabMath.DropIndex(x, lefts, widths, from);
            if (to != from) MoveTab(from, to);
        }
        public void TabDragEnd()
        {
            bool was = tabDragging; var t = dragTab; tabDragging = false; dragTab = null;
            if (tabPanel != null && tabPanel.IsMouseCaptured) tabPanel.ReleaseMouseCapture();
            if (was) { if (t != null && t != cur && tabs.Contains(t)) SelectTab(tabs.IndexOf(t)); else RefreshTabs(); }   // the dragged tab ends up picked
        }
        // tests: a press on a tab, as if the mouse went down on it at x along the strip
        public void TabPress(int index, double x) { if (index >= 0 && index < tabs.Count) { dragTab = tabs[index]; dragFrom = new Point(x, 0); tabDragging = false; } }
        // a tab into a window of its own
        public void MoveTabToNewWindow(int i)
        {
            if (i < 0 || i >= tabs.Count || tabs.Count < 2) return;
            var d = tabs[i].Doc;
            if (tabs[i] == cur) Host.Settle();
            CloseTab(i, false);
            C.NewWindow(d);
        }

        // ---- what shows: the editor, or the start page (and only the menus that make sense there)
        void ApplyMode()
        {
            if (editor == null) return;
            bool s = StartShown;
            editor.Visibility = s ? Visibility.Collapsed : Visibility.Visible;
            startHost.Visibility = s ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in menuButtons) kv.Value.Visibility = s && kv.Key != "File" && kv.Key != "Help" ? Visibility.Collapsed : Visibility.Visible;
            if (menuEditIcons != null) menuEditIcons.Visibility = s ? Visibility.Collapsed : Visibility.Visible;
            if (s) BuildStart(); else startHost.Child = null;
            RefreshTabs();
            Title = s ? "Hallow Paint" : Doc.Name + (Doc.Dirty ? " *" : "") + " - Hallow Paint";
        }

        // ---- the tab strip
        UIElement TabStrip()
        {
            tabPanel = new StackPanel { Orientation = Orientation.Horizontal };
            tabScroll = new ScrollViewer { Content = tabPanel, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            tabScroll.PreviewMouseWheel += (s, e) => { tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
            // v1.5: drag a tab to move it along the strip
            tabPanel.PreviewMouseMove += (s, e) => { if (dragTab == null) return; if (e.LeftButton != MouseButtonState.Pressed) { TabDragEnd(); return; } TabDragTo(e.GetPosition(tabPanel).X); };
            tabPanel.PreviewMouseLeftButtonUp += (s, e) => { if (tabDragging) { TabDragEnd(); e.Handled = true; } else dragTab = null; };
            tabPanel.LostMouseCapture += (s, e) => { if (tabDragging) TabDragEnd(); };
            RefreshTabs();
            return new Border { Margin = new Thickness(8, 0, 8, 6), Child = tabScroll };
        }
        public int TabStripItems { get { return tabPanel == null ? 0 : tabPanel.Children.Count; } }
        void RefreshTabMarks() { RefreshTabs(); }
        public void RefreshTabs()
        {
            if (tabPanel == null) return;
            tabPanel.Children.Clear();
            for (int i = 0; i < tabs.Count; i++) tabPanel.Children.Add(TabButton(tabs[i], i));
            if (StartShown) tabPanel.Children.Add(StartTab());
            else
            {
                var plus = Ui.IconBtn("plus", "Start page: new picture, open, recent pictures", () => ShowStart());
                plus.Margin = new Thickness(2, 0, 0, 0); plus.VerticalAlignment = VerticalAlignment.Center; tabPanel.Children.Add(plus);
            }
            if (cur != null) { var el = tabPanel.Children[tabs.IndexOf(cur)] as FrameworkElement; if (el != null) Dispatcher.BeginInvoke(new Action(() => { try { el.BringIntoView(); } catch { } }), System.Windows.Threading.DispatcherPriority.Loaded); }
        }
        FrameworkElement TabShell(bool active, UIElement content, string tip)
        {
            var b = new Border { Child = content, CornerRadius = new CornerRadius(12), Height = 32, Padding = new Thickness(12, 0, 4, 0), Margin = new Thickness(0, 0, 4, 0), MinWidth = 96, MaxWidth = 240,
                Background = active ? Ui.Res("Panel") : Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
            if (!active) { b.MouseEnter += (s, e) => b.Background = Ui.Res("HoverBg"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent; }
            return b;
        }
        FrameworkElement TabButton(PaintTab t, int index)
        {
            bool active = t == cur;
            var dp = new DockPanel { LastChildFill = true };
            var close = new Button { Content = Icons.Make("xmark", 9, Ui.Res("Muted")), Style = Ui.St("Flat"), Padding = new Thickness(6), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Close (Ctrl+W)", Focusable = false };
            close.Click += (s, e) => CloseTab(tabs.IndexOf(t), true);
            DockPanel.SetDock(close, Dock.Right); dp.Children.Add(close);
            if (t.Doc.Dirty)
            {
                var dot = new Ellipse { Width = 7, Height = 7, Fill = Accent.Brush, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Not saved" };
                DockPanel.SetDock(dot, Dock.Right); dp.Children.Add(dot);
            }
            dp.Children.Add(new TextBlock { Text = t.Doc.Name, Foreground = active ? Ui.Res("Text") : Ui.Res("Muted"), FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var b = TabShell(active, dp, t.Doc.Path ?? t.Doc.Name);
            b.PreviewMouseLeftButtonDown += (s, e) => TabPressed(t, e);
            b.MouseLeftButtonUp += (s, e) => { if (!e.Handled) SelectTab(tabs.IndexOf(t)); };
            b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { CloseTab(tabs.IndexOf(t), true); e.Handled = true; } };
            b.MouseRightButtonUp += (s, e) =>
            {
                var cm = new ContextMenu();
                cm.Items.Add(Item("Close", "Ctrl+W", "xmark", () => CloseTab(tabs.IndexOf(t), true)));
                var others = Item("Close the others", null, null, () => { foreach (var o in tabs.Where(x => x != t).ToList()) if (!CloseTab(tabs.IndexOf(o), true)) break; }); others.IsEnabled = tabs.Count > 1; cm.Items.Add(others);
                var mv = Item("Move to a new window", null, "square-plus", () => MoveTabToNewWindow(tabs.IndexOf(t))); mv.IsEnabled = tabs.Count > 1; cm.Items.Add(mv);
                cm.PlacementTarget = b; cm.IsOpen = true; e.Handled = true;
            };
            return b;
        }
        FrameworkElement StartTab()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
            var ic = Icons.Make("image", 12, Ui.Res("Text")); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 8, 0); sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = "Start", Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            return TabShell(true, sp, tabs.Count > 0 ? "Esc goes back to your picture" : null);
        }

        // ---- the start page
        public int StartTiles { get; private set; }
        public List<Image> StartImages = new List<Image>();
        public void BuildStart()
        {
            if (startHost == null) return;
            int gen = ++startGen;
            var page = new StackPanel { Margin = new Thickness(28, 18, 28, 24), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left };
            // heading
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(new Image { Source = Program.AppIcon(), Width = 40, Height = 40, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
            var hs = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hs.Children.Add(new TextBlock { Text = "Hallow Paint", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") });
            hs.Children.Add(Ui.Small("Start a new picture, open one, or pick up a recent one."));
            head.Children.Add(hs); page.Children.Add(head);
            // actions
            var acts = new WrapPanel { Margin = new Thickness(0, 18, 0, 26) };
            var nb = Ui.AccentBtn("New picture...", () => C.NewImage(this)); nb.ToolTip = "Ctrl+N"; nb.MinWidth = 130;
            var ob = Ui.Btn("Open...", "Ctrl+O", () => C.OpenDialog(this)); ob.MinWidth = 100;
            var pb = Ui.Btn("Paste into new picture", "Ctrl+V (a screenshot or a copied picture)", () => C.PasteNew(this));
            foreach (var b in new[] { nb, ob, pb }) { b.Margin = new Thickness(0, 0, 8, 6); acts.Children.Add(b); }
            page.Children.Add(acts);
            // recent pictures
            List<StartEntry> entries;
            if (StartEntries != null) entries = StartEntries;
            else
            {
                var dropped = new List<string>();
                var keep = StartList.Existing(C.S.Recent, File.Exists, dropped);
                if (dropped.Count > 0) { C.S.Recent = keep; if (!C.SnapMode) C.S.Save(); }
                entries = StartList.Entries(keep, DateTime.Now);
            }
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 2), LastChildFill = false };
            hdr.Children.Add(Ui.Label("Recent pictures"));
            if (entries.Count > 0 && StartEntries == null)
            {
                var clear = Ui.GhostBtn("Clear the list", "Forget the recent pictures (the pictures themselves stay)", () => { C.S.Recent.Clear(); if (!C.SnapMode) C.S.Save(); BuildStart(); });
                clear.Padding = new Thickness(8, 3, 8, 3); clear.Margin = new Thickness(0, -6, 0, 0); DockPanel.SetDock(clear, Dock.Right); hdr.Children.Add(clear);
            }
            page.Children.Add(hdr);
            StartImages = new List<Image>(); StartTiles = entries.Count;
            if (entries.Count == 0)
            {
                var none = Ui.Card(Ui.Small("Pictures you open or save show up here, with a small preview. You can also drop pictures anywhere on this window."));
                none.HorizontalAlignment = HorizontalAlignment.Left; none.MaxWidth = 520; page.Children.Add(none);
            }
            var wrap = new WrapPanel();
            var jobs = new List<KeyValuePair<string, Image>>();
            foreach (var en in entries)
            {
                var img = StartTile(wrap, en);
                StartImages.Add(img);
                if (en.Thumb == null && en.Path != null) jobs.Add(new KeyValuePair<string, Image>(en.Path, img));
            }
            page.Children.Add(wrap);
            startHost.Child = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            LoadThumbs(jobs, gen, entries.Where(x => x.Path != null).Select(x => x.Path).ToList());
        }
        Image StartTile(Panel into, StartEntry en)
        {
            var img = new Image { Stretch = Stretch.Uniform, MaxWidth = 200, MaxHeight = 128, Source = en.Thumb, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var ph = Icons.Make("image", 26, Ui.Res("Muted")); ph.Opacity = 0.5; ph.HorizontalAlignment = HorizontalAlignment.Center; ph.VerticalAlignment = VerticalAlignment.Center;
            if (en.Thumb != null) ph.Visibility = Visibility.Collapsed;
            img.Tag = ph;
            var well = new Grid { Height = 132 }; well.Children.Add(ph); well.Children.Add(img);
            var wellB = new Border { Child = well, Background = Ui.Res("Bg"), CornerRadius = new CornerRadius(9), Padding = new Thickness(2) };
            var sp = new StackPanel();
            sp.Children.Add(wellB);
            sp.Children.Add(new TextBlock { Text = en.Name, Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 9, 2, 0) });
            sp.Children.Add(new TextBlock { Text = en.Info ?? "", Foreground = Ui.Res("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 2, 2, 1) });
            var tile = new Border { Child = sp, Width = 220, Padding = new Thickness(8), Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(16), Background = Ui.Res("Panel"), Cursor = Cursors.Hand, ToolTip = en.Path };
            tile.MouseEnter += (s, e) => tile.Background = Ui.Res("PanelHi"); tile.MouseLeave += (s, e) => tile.Background = Ui.Res("Panel");
            var path = en.Path;
            if (path != null)
            {
                tile.MouseLeftButtonUp += (s, e) => C.OpenFile(path, this);
                tile.MouseRightButtonUp += (s, e) =>
                {
                    var cm = new ContextMenu();
                    cm.Items.Add(Item("Open", null, "folder-open", () => C.OpenFile(path, this)));
                    cm.Items.Add(Item("Remove from the list", null, "xmark", () => { C.S.Recent.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase)); if (!C.SnapMode) C.S.Save(); BuildStart(); }));
                    cm.PlacementTarget = tile; cm.IsOpen = true; e.Handled = true;
                };
            }
            into.Children.Add(tile);
            return img;
        }
        static void ShowThumb(Image img, BitmapSource b)
        {
            img.Source = b; var ph = img.Tag as UIElement; if (ph != null) ph.Visibility = b == null ? Visibility.Visible : Visibility.Collapsed;
        }
        // thumbnails come in the background (a big picture's first thumbnail takes a moment); tests and --snap do it at once
        void LoadThumbs(List<KeyValuePair<string, Image>> jobs, int gen, List<string> keep)
        {
            if (jobs.Count == 0 && keep.Count == 0) return;
            if (C.SnapMode)
            {
                foreach (var j in jobs) ShowThumb(j.Value, ThumbCache.Get(j.Key));
                return;
            }
            var ui = Dispatcher;
            var th = new Thread(() =>
            {
                foreach (var j in jobs)
                {
                    if (gen != startGen) return;
                    var b = ThumbCache.Get(j.Key); var img = j.Value;
                    if (b != null) ui.BeginInvoke(new Action(() => { if (gen == startGen) ShowThumb(img, b); }));
                }
                ThumbCache.Prune(keep);
            }) { IsBackground = true, Name = "Hallow Paint thumbnails" };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        // ---- File > Print (Ctrl+P)
        public void Print()
        {
            if (StartShown) return;
            Host.Settle();
            if (C.SnapMode || Paths.TestMode) { C.Flash("circle-info", "Printing is off in test mode.", 2); return; }
            var setup = new PrintSetupDialog(this);
            if (setup.ShowDialog() != true) return;
            var pd = new PrintDialog { UserPageRangeEnabled = false };
            if (pd.ShowDialog() != true) return;
            try
            {
                var bmp = ImageIO.ToBitmap(ImageIO.OnWhite(Doc.Flatten()));
                var plan = PrintLayout.Compute(Doc.W, Doc.H, Doc.DpiX, Doc.DpiY, pd.PrintableAreaWidth, pd.PrintableAreaHeight, PrintLayout.Margin, setup.Fit, true);
                pd.PrintVisual(PrintLayout.Visual(bmp, plan), "Hallow Paint - " + Doc.Name);
                C.Flash("tool-print", "Sent to the printer.", 2);
            }
            catch (Exception ex) { MessageBox.Show(this, "Couldn't print: " + ex.Message, "Hallow Paint"); }
        }
    }
}
