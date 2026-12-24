// Hallow Paint - a better MS Paint for Windows 11. Part of the Hallow family: one process (the first HallowPaint.exe) owns every
// window and answers the family pipe; starting it again (or "HallowPaint.exe <picture>") hands the picture to that process.
// status.json (counts only), theme.json light / dark + accent, crash reports on this PC, updates from GitHub that ask first,
// --snap for developer screenshots.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Paint")]
[assembly: AssemblyProduct("Hallow Paint")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("A better MS Paint: layers, brushes, selections, adjustments, big pictures that stay smooth")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace HallowPaint
{
    public static class Program
    {
        public const string Version = "1.6";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; PaintSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var files = Files(args);
            var startS = PaintSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowPaint" + leaf, out created);
            if (!created)
            {
                // the running copy opens the pictures (or a new window)
                var lines = files.Count == 0 ? new List<string> { "new" } : files.Select(f => "open " + f).ToList();
                int code = 0;
                foreach (var line in lines)
                {
                    string r = null;
                    for (int i = 0; i < 12 && r == null; i++) { r = Family.Send("Paint", line, 8000); if (r == null) Thread.Sleep(250); }
                    if (r == null) return 2; if (!r.StartsWith("ok")) code = 1;
                }
                return code;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(false);
            c.Start(files);
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        // picture paths on the command line ("HallowPaint.exe a.png b.jpg", or "--edit a.png" from Hallow Capture)
        public static List<string> Files(string[] args)
        {
            var list = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                var a = args[i]; if (a == "--edit") continue; if (a.StartsWith("--")) continue;
                var p = a.Trim().Trim('"'); if (p.Length == 0) continue;
                try { p = Path.GetFullPath(p); } catch { }
                list.Add(p);
            }
            return list;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowPaint.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowPaint\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowPaint.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    public class Controller
    {
        public static Controller Current;
        public readonly PaintSettings S;
        public readonly bool SnapMode;
        public readonly List<MainWindow> Windows = new List<MainWindow>();
        public MainWindow LastActive;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Notice notice = new Notice();
        DispatcherTimer statusSoon, settingsSoon; string lastStatus; bool exiting; int untitled;
        public Controller(bool snap)
        {
            Current = this; SnapMode = snap;
            S = snap ? new PaintSettings() : PaintSettings.Load(); S.Fix();
        }

        bool started;   // Start() ran (the real app; unit tests build controllers without it)
        public void Start(List<string> files)
        {
            started = true;
            if (Paths.TestMode) Notice.Log = msg => { try { File.AppendAllText(Path.Combine(Paths.Dir, "notice.log"), DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); } catch { } };
            Family.Serve("Paint", Command);
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            int recovered = LoadRecovery();
            foreach (var f in files) OpenFile(f, null);
            if (Windows.Count == 0) NewWindow(null);   // v1.4: the start page
            if (recovered > 0) Flash("clock-rotate-left", recovered == 1 ? "Your unsaved picture from last time is back." : recovered + " unsaved pictures from last time are back.", 5);
            WriteStatus(true);
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            ShowCrashNotice();
        }
        void ShowCrashNotice()
        {
            var last = Crash.Last();
            if (last.HasValue && (DateTime.Now - last.Value).TotalMinutes < 10) Flash("triangle-exclamation", "Hallow Paint closed unexpectedly last time. A report is in Settings > About (it stays on this PC).", 6);
        }
        public void Flash(string icon, string msg, double seconds) { if (!SnapMode) notice.Flash(icon, msg, seconds); }

        // ---- tool state <-> settings
        public ToolState MakeToolState()
        {
            var t = new ToolState(); uint c;
            if (Px.TryHex(S.Primary, out c)) t.Primary = c; if (Px.TryHex(S.Secondary, out c)) t.Secondary = c;
            t.Tool = ToolInfo.Get(S.Tool).Id;
            t.Brush = new BrushSettings { Size = S.BrushSize, Hardness = S.Hardness / 100, Opacity = S.Opacity / 100, Antialias = S.Antialias, PressureSize = S.PressureSize, PressureOpacity = S.PressureOpacity };
            t.Tolerance = S.Tolerance; t.Contiguous = S.Contiguous; t.SampleImage = S.SampleImage; t.ShapeWidth = S.ShapeWidth; t.Antialias = S.Antialias;
            t.ShapeStyle = S.ShapeStyle == "fill" ? Ops.ShapeStyle.Fill : S.ShapeStyle == "both" ? Ops.ShapeStyle.Both : Ops.ShapeStyle.Outline;
            t.Text = new Ops.TextStyle { Font = S.Font, Size = S.FontSize, Bold = S.Bold, Italic = S.Italic, Align = TextInfo.ParseAlign(S.TextAlign) };
            t.BlurStrength = S.BlurStrength; t.PixelBlock = S.PixelBlock;
            t.Brush.Spacing = S.BrushSpacing / 100; t.Brush.Scatter = S.BrushScatter / 100;
            t.Feather = S.SelFeather; t.SelSmooth = S.SelSmooth;
            t.GradientRadial = S.GradientType == "radial"; t.GradientToTransparent = S.GradientColors == "transparent"; t.GradientOpacity = S.GradientOpacity / 100;
            t.SmudgeStrength = S.SmudgeStrength; t.RecolorTolerance = S.RecolorTolerance; t.RecolorFromSecondary = S.RecolorSample == "secondary";
            t.GradientCustom = S.GradientColors == "custom"; t.GradientStops = Gradients.Parse(S.GradientStops) ?? Gradients.Parse(PaintSettings.DefaultStops);
            return t;
        }
        public void SaveToolState(ToolState t)
        {
            S.Primary = Px.Hex(t.Primary); S.Secondary = Px.Hex(t.Secondary); S.Tool = t.Tool;
            S.BrushSize = t.Brush.Size; S.Hardness = t.Brush.Hardness * 100; S.Opacity = t.Brush.Opacity * 100; S.PressureSize = t.Brush.PressureSize; S.PressureOpacity = t.Brush.PressureOpacity;
            S.Antialias = t.Antialias; S.Tolerance = t.Tolerance; S.Contiguous = t.Contiguous; S.SampleImage = t.SampleImage; S.ShapeWidth = t.ShapeWidth;
            S.ShapeStyle = t.ShapeStyle == Ops.ShapeStyle.Fill ? "fill" : t.ShapeStyle == Ops.ShapeStyle.Both ? "both" : "outline";
            S.Font = t.Text.Font; S.FontSize = t.Text.Size; S.Bold = t.Text.Bold; S.Italic = t.Text.Italic; S.BlurStrength = t.BlurStrength; S.PixelBlock = t.PixelBlock;
            S.BrushSpacing = t.Brush.Spacing * 100; S.BrushScatter = t.Brush.Scatter * 100; S.SelFeather = t.Feather; S.SelSmooth = t.SelSmooth;
            S.GradientType = t.GradientRadial ? "radial" : "linear"; S.GradientColors = t.GradientCustom ? "custom" : t.GradientToTransparent ? "transparent" : "secondary"; S.GradientOpacity = t.GradientOpacity * 100;
            S.GradientStops = Gradients.Format(t.GradientStops); S.TextAlign = TextInfo.AlignName(t.Text.Align);
            S.SmudgeStrength = t.SmudgeStrength; S.RecolorTolerance = t.RecolorTolerance; S.RecolorSample = t.RecolorFromSecondary ? "secondary" : "start";
            SaveSettingsSoon();
        }
        public void SaveSettingsSoon()
        {
            if (SnapMode) return;
            if (settingsSoon == null) { settingsSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; settingsSoon.Tick += (s, e) => { settingsSoon.Stop(); S.Save(); }; }
            settingsSoon.Stop(); settingsSoon.Start();
        }
        public void AddRecent(string path) { if (SnapMode) return; S.AddRecent(path); S.Save(); }

        // ---- windows and documents (v1.4: pictures open as tabs in the last window used; null = a window on the start page)
        public MainWindow NewWindow(Document d)
        {
            if (d != null && d.Path == null && d.Untitled == null) d.Untitled = "Untitled" + (++untitled > 1 ? " " + untitled : "");
            var w = new MainWindow(this, d);
            if (LastActive != null && LastActive.IsLoaded && LastActive.WindowState == System.Windows.WindowState.Normal) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = LastActive.Left + 30; w.Top = LastActive.Top + 30; }
            Windows.Add(w); LastActive = w;
            if (!SnapMode) { w.Show(); w.Activate(); }
            WriteStatus(false);
            return w;
        }
        // a picture as a tab of target (or of the last window used); a new window only when there's none
        public MainWindow OpenDoc(Document d, MainWindow target)
        {
            if (d.Path == null && d.Untitled == null) d.Untitled = "Untitled" + (++untitled > 1 ? " " + untitled : "");
            var w = target != null && Windows.Contains(target) ? target : LastActive != null && Windows.Contains(LastActive) ? LastActive : null;
            if (w == null) return NewWindow(d);
            w.AddTab(d); if (!SnapMode) Bring(w);
            WriteStatus(false);
            return w;
        }
        public IEnumerable<Document> AllDocs { get { return Windows.SelectMany(w => w.Docs); } }
        public void WindowClosed(MainWindow w)
        {
            Windows.Remove(w); if (LastActive == w) LastActive = Windows.LastOrDefault();
            WriteStatus(false);
            if (Windows.Count == 0 && !SnapMode && !exiting) Quit(false);
        }
        // opens a picture (a tab in the window it came from, or the last one used); returns an error or null
        public string OpenFile(string path, MainWindow from)
        {
            var p = (path ?? "").Trim().Trim('"');
            if (p.Length == 0) return "no file";
            try { p = Path.GetFullPath(p); } catch { return "not a valid path"; }
            if (!File.Exists(p)) { Flash("triangle-exclamation", "That file isn't there any more.", 3); S.Recent.RemoveAll(r => string.Equals(r, p, StringComparison.OrdinalIgnoreCase)); foreach (var sw in Windows.Where(x => x.StartShown)) sw.BuildStart(); return "no such file"; }
            // already open: that tab comes to the front
            foreach (var w in Windows)
                for (int i = 0; i < w.TabCount; i++)
                    if (string.Equals(w.TabDoc(i).Path, p, StringComparison.OrdinalIgnoreCase)) { w.SelectTab(i); if (!SnapMode) Bring(w); return null; }
            Document d;
            try { d = ImageIO.Open(p); }
            catch (Exception e) { Flash("triangle-exclamation", "Couldn't open that picture: " + Crash.NoPaths(e.Message), 6); return e is NotSupportedException ? "no codec for this kind of picture on this PC" : "not a picture Hallow Paint can open"; }
            AddRecent(p);
            OpenDoc(d, from);
            return null;
        }
        static void Bring(Window w) { if (w.WindowState == System.Windows.WindowState.Minimized) w.WindowState = System.Windows.WindowState.Normal; w.Activate(); }
        public void OpenDialog(MainWindow owner)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = ImageIO.OpenFilter, Multiselect = true };
            if (dlg.ShowDialog(owner) != true) return;
            foreach (var f in dlg.FileNames) OpenFile(f, owner);
        }
        public void NewImage(MainWindow owner)
        {
            int w = 1920, h = 1080;
            var d = new NewImageDialog(owner, w, h, owner != null ? owner.T.Secondary : 0xFFFFFFFF);
            if (d.ShowDialog() != true) return;
            OpenDoc(Document.New(d.ResultW, d.ResultH, d.ResultBg), owner);
        }
        public Document PasteNewDocument()
        {
            var b = Clip.Current.GetImage(); if (b == null) return null;
            return Document.FromSurface(ImageIO.FromBitmap(b), "Pasted");
        }
        public void PasteNew(MainWindow owner)
        {
            var d = PasteNewDocument();
            if (d == null) { Flash("clipboard", "There's no picture on the clipboard.", 2.5); return; }
            d.History.MarkDirty();
            OpenDoc(d, owner);
        }

        // ---- settings / look
        SettingsWindow settings;
        public void OpenSettings(Window owner) { OpenSettings(owner, null); }
        public void OpenSettings(Window owner, string section)
        {
            if (settings != null && settings.IsLoaded) { settings.Go(section ?? "general"); settings.Activate(); return; }
            settings = new SettingsWindow(this, section); if (owner != null && owner.IsLoaded) settings.Owner = owner; settings.Show();
        }
        string lastLookKey;
        public void ApplyLook(bool force)
        {
            var accent = Accent.Pick(S.UseHallowAccent); var light = Look.Resolve(S.Look, Accent.FilePath);
            var key = accent + light;
            if (!force && key == lastLookKey) return;
            if (lastLookKey == null && !force) { lastLookKey = key; if (accent == Accent.Hex && light == Look.IsLight) return; }
            lastLookKey = key;
            if (!force && accent == Accent.Hex && light == Look.IsLight) return;
            Accent.Hex = accent; Look.IsLight = light;
            Program.LoadTheme(Application.Current);
            foreach (var w in Windows) w.BuildUi();
            if (settings != null && settings.IsLoaded) { settings.Build(); settings.Go("general"); }
            Look.TitleBars(); WriteStatus(false);
        }

        // ================================================================ the family pipe
        // ping / status (counts only) / open <file> / new / menu / invoke <id> / quit
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(15)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Paint" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open" || cmd == "edit") { string err = null; if (!OnUi(() => err = OpenFile(arg, null))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "new") { if (!OnUi(() => OpenDoc(Document.New(1280, 720, 0xFFFFFFFF), null))) return "error busy"; return "ok"; }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Paint" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUi(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(() => Quit(true))), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            return new List<object> { it("new", "New image"), it("paste-new", "Paste into new image"), it("open", "Open..."), new Dictionary<string, object> { { "id", "-" } }, it("settings", "Settings") };
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "new": OpenDoc(Document.New(1280, 720, 0xFFFFFFFF), null); return null;
                case "paste-new": { var d = PasteNewDocument(); if (d == null) return "no picture on the clipboard"; d.History.MarkDirty(); OpenDoc(d, null); return null; }
                case "open": if (LastActive != null) { Bring(LastActive); OpenDialog(LastActive); } return null;
                case "settings": OpenSettings(LastActive); return null;
            }
            return "unknown item";
        }

        // ---- status.json: counts and states only - never a file name, folder or path
        public string StatusJson()
        {
            var docs = AllDocs.ToList();
            return Family.Json(new Dictionary<string, object> {
                { "app", "Paint" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "windows", Windows.Count }, { "images", docs.Count }, { "layers", docs.Sum(d => d.Layers.Count) }, { "unsaved", docs.Count(d => d.Dirty) },
                { "selections", docs.Count(d => d.Sel != null) }, { "undoSteps", docs.Sum(d => d.History.UndoCount) },
                { "largestMegapixels", docs.Count == 0 ? 0 : Math.Round(docs.Max(d => (double)d.W * d.H) / 1e6, 1) },
                { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        public void WriteStatusNow() { Family.WriteStatus(StatusJson()); }

        // ---- quitting: unsaved pictures go to recovery\ (opened again next time) when the family asks Hallow Paint to quit
        public int SaveRecovery()
        {
            int n = 0;
            foreach (var w in Windows.ToList())
            {
                try { w.Host.Settle(); } catch { }   // an open free transform / text is kept, finished
                foreach (var doc in w.Docs)           // v1.4: every tab
                {
                    if (!doc.Dirty) continue;
                    try
                    {
                        Directory.CreateDirectory(Paths.Recovery);
                        var f = Path.Combine(Paths.Recovery, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + (++n) + ".hpaint");
                        using (var fs = File.Create(f)) Hpaint.Write(doc, fs);
                        File.WriteAllText(f + ".name", doc.Name);
                    }
                    catch { }
                }
            }
            return n;
        }
        public int LoadRecovery()
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(Paths.Recovery)) return 0;
                foreach (var f in Directory.GetFiles(Paths.Recovery, "*.hpaint").OrderBy(x => x))
                {
                    try
                    {
                        Document d; using (var fs = File.OpenRead(f)) d = Hpaint.Read(fs);
                        var nameFile = f + ".name"; var name = File.Exists(nameFile) ? File.ReadAllText(nameFile).Trim() : "picture";
                        d.Untitled = "Recovered - " + name; d.History.MarkDirty();
                        OpenDoc(d, null); n++;
                        File.Delete(f); if (File.Exists(nameFile)) File.Delete(nameFile);
                    }
                    catch { }
                }
            }
            catch { }
            return n;
        }
        public void Quit(bool keepUnsaved)
        {
            if (exiting) return; exiting = true;
            if (keepUnsaved) SaveRecovery();
            foreach (var w in Windows.ToList()) { w.ClosingForQuit = true; try { w.Close(); } catch { } }
            S.Save();
            Family.Stopping = true;
            try { WriteStatusNow(); } catch { }
            if (started) Application.Current.Shutdown();
        }

        // ================================================================ updates
        GhRelease pending;
        public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking for a newer Hallow Paint...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach the update server - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Paint v" + Updater.Ver(r.Version) + " is available."; if (!manual) Flash("arrows-rotate", UpdateText + " Settings > About installs it.", 6); }
                    if (settings != null && settings.IsLoaded) settings.Go("about");
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (AllDocs.Any(d => d.Dirty) && MessageBox.Show(owner, "Some pictures aren't saved. They'll be kept and reopened after the update.\n\nInstall Hallow Paint v" + Updater.Ver(pending.Version) + " now?", "Update Hallow Paint", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (!AllDocs.Any(d => d.Dirty) && MessageBox.Show(owner, "Install Hallow Paint v" + Updater.Ver(pending.Version) + " now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself.", "Update Hallow Paint", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var r = pending; UpdateText = "Updating...";
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Paint reopens by itself."; if (settings != null && settings.IsLoaded) settings.Go("about"); })); }) { IsBackground = true }.Start();
        }
    }
}
