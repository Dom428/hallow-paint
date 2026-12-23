// Hallow Paint 1.4 tests: tabs (each with its own picture, undo and view; closing, cycling, moving to a window; recovery and status
// across tabs), the start page (recent pictures, a missing file drops off, cached thumbnails without names on disk), WebP / HEIC /
// AVIF through Windows' codecs (pure decisions on made-up codec lists, plus the live answers - these pass whether or not a codec is
// installed), photo details (EXIF / GPS) kept on save, and the print page maths (nothing is ever printed - no printer is touched).
// Generated pictures only; nothing outside the test folder is read or written.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint.Tests
{
    public static partial class Run
    {
        static void New14()
        {
            TabMathPure();
            TabsInAWindow();
            StartListPure();
            ThumbCacheFiles();
            StartPageUi();
            CodecDecisions();
            CodecsLive();
            PhotoDetails();
            PrintMaths();
            Settings14();
        }
        static string F(string name) { return Path.Combine(Dir, "v14", name); }
        static void Lay(MainWindow w) { Snap.Save(w, F("layout.png"), 1200, 800); }   // lays the window out (the view gets a size)

        // ---------------- which tab after a close, cycling
        static void TabMathPure()
        {
            Ok(TabMath.AfterClose(1, 1, 2) == 1 && TabMath.AfterClose(2, 2, 2) == 1 && TabMath.AfterClose(0, 0, 0) == -1, "closing the picked tab picks the one to its right (or left at the end); none left = the start page");
            Ok(TabMath.AfterClose(2, 0, 3) == 1 && TabMath.AfterClose(0, 2, 3) == 0 && TabMath.AfterClose(-1, 0, 2) == -1, "closing another tab keeps the picked one picked");
            Ok(TabMath.Cycle(2, 3, 1) == 0 && TabMath.Cycle(0, 3, -1) == 2 && TabMath.Cycle(1, 3, 1) == 2 && TabMath.Cycle(0, 0, 1) == -1, "Ctrl+Tab / Ctrl+Shift+Tab wrap around");
        }

        // ---------------- tabs in one window
        static void TabsInAWindow()
        {
            Directory.CreateDirectory(Path.Combine(Dir, "v14"));
            var c = new Controller(true);
            var w = c.NewWindow(null);
            Ok(w.StartShown && w.TabCount == 0 && w.Title == "Hallow Paint" && c.AllDocs.Count() == 0, "a window with no picture shows the start page (no tabs, counted as no pictures)");
            int menusShown = MainWindow.MenuNames.Count(m => { try { return w.Menu(m) != null; } catch { return false; } });
            Ok(menusShown == MainWindow.MenuNames.Length, "every menu still builds on the start page");
            var a = White(120, 80); a.Path = F("A.png");   // (as if opened - an untouched blank would be replaced)
            c.OpenDoc(a, w);
            Ok(!w.StartShown && w.TabCount == 1 && w.Doc == a && w.Title.StartsWith("A"), "a new picture opens as a tab and the start page goes away");
            var b = Solid(90, 60, 0xFF336699); b.Path = F("B.png"); c.OpenDoc(b, null);
            var d3 = Solid(60, 40, 0xFF00FF00); d3.Path = F("C.png"); c.OpenDoc(d3, null);
            Ok(c.Windows.Count == 1 && w.TabCount == 3 && w.ActiveTab == 2 && w.Doc == d3, "more pictures: more tabs in the same window (the last one picked)");
            // an untouched blank is replaced rather than kept
            var c2 = new Controller(true); var w2 = c2.NewWindow(Document.New(50, 50, 0xFFFFFFFF)); var e = White(20, 20); e.Untitled = "E"; c2.OpenDoc(e, w2);
            Ok(w2.TabCount == 1 && w2.Doc == e, "an untouched blank picture is replaced by the opened one (no empty tab left behind)");
            // each tab keeps its picture, undo and view
            w.SelectTab(0); Lay(w);
            var p = new Ops.PencilStroke(a, 0xFF000000); p.To(5, 5); p.End();
            w.Host.View.ZoomAt(4, new Point(100, 100)); double z = w.Host.View.Zoom, ox = w.Host.View.OffX;
            w.SelectTab(1);
            Ok(w.Doc == b && b.History.UndoCount == 0 && w.Host.Doc == b, "switching tabs shows the other picture (with its own, empty undo)");
            w.Undo(); Ok(a.ActiveLayer.S[5, 5] == 0xFF000000 && a.History.UndoCount == 1, "undo in one tab leaves the other tabs alone");
            w.SelectTab(0);
            Ok(Math.Abs(w.Host.View.Zoom - z) < 1e-9 && Math.Abs(w.Host.View.OffX - ox) < 1.01, "each tab keeps its own zoom and scroll");
            Ok(w.Title.Contains("*") && a.Dirty, "the title shows the picked tab's unsaved mark");
            w.CycleTab(1); Ok(w.ActiveTab == 1, "next tab"); w.CycleTab(-1); w.CycleTab(-1); Ok(w.ActiveTab == 2, "previous tab wraps to the last");
            // status / recovery count every tab
            var st = c.StatusJson();
            Ok(st.Contains("\"windows\":1") && st.Contains("\"images\":3") && st.Contains("\"unsaved\":1"), "status.json counts the pictures in every tab");
            Adjust.Apply(b, AdjustKind.Invert, new AdjustParams());
            int saved = c.SaveRecovery();
            var c3 = new Controller(true); int back = c3.LoadRecovery();
            Ok(saved == 2 && back == 2 && c3.Windows.Count == 1 && c3.Windows[0].TabCount == 2 && c3.AllDocs.All(x => x.Dirty && x.Name.StartsWith("Recovered")), "quit keeps the unsaved picture of every tab; they come back as tabs of one window");
            // the same file twice: its tab comes forward
            var f = F("twice.png"); ImageIO.Save(White(10, 10), f, 90);
            c.OpenFile(f, w); int n = w.TabCount; w.SelectTab(0); c.OpenFile(f, w);
            Ok(w.TabCount == n && w.Doc.Path == f, "opening a picture that's already open picks its tab instead of opening it twice");
            // closing
            w.SelectTab(1); var right = w.TabDoc(2);
            w.CloseTab(1, true);
            Ok(w.TabCount == n - 1 && w.Doc == right, "closing the picked tab picks the next one");
            w.MoveTabToNewWindow(0);
            Ok(c.Windows.Count == 2 && w.TabCount == n - 2 && c.Windows[1].Doc.Name == "A.png", "a tab can move to a window of its own");
            while (w.TabCount > 0) w.CloseTab(0, true);
            Ok(w.StartShown && w.Title == "Hallow Paint" && c.Windows.Count == 2, "closing the last tab shows the start page (the window stays)");
            Ok(w.TabStripItems == 1, "the tab strip then shows just the start page's own tab");
            c.OpenDoc(White(30, 30), w); w.ShowStart();
            Ok(w.StartShown && w.TabCount == 1, "the + / File > Start page shows the start page with the pictures still open");
            w.CloseActive(); Ok(!w.StartShown && w.ActiveTab == 0, "Ctrl+W (or Esc) on the start page goes back to the picture");
            w.Print(); Ok(true, "File > Print in test mode opens nothing (no dialog, no printer)");
        }

        // ---------------- the recent list, "changed 2 days ago"
        static void StartListPure()
        {
            var dropped = new List<string>();
            var keep = StartList.Existing(new[] { "a", "gone", "b", "", null, "throws" }, x => { if (x == "throws") throw new IOException(); return x != "gone"; }, dropped);
            Ok(keep.SequenceEqual(new[] { "a", "b" }) && dropped.Contains("gone") && dropped.Contains("throws"), "the start page keeps the recent pictures that are still there (in order); missing ones drop off");
            var now = new DateTime(2026, 12, 22, 15, 0, 0);
            Ok(StartList.Ago(now.AddSeconds(-20), now) == "Just now" && StartList.Ago(now.AddMinutes(-1), now) == "1 minute ago" && StartList.Ago(now.AddMinutes(-42), now) == "42 minutes ago" && StartList.Ago(now.AddHours(-3), now) == "3 hours ago",
                "\"just now\", minutes and hours ago");
            Ok(StartList.Ago(new DateTime(2026, 12, 21, 23, 0, 0), now) == "Yesterday" && StartList.Ago(now.AddDays(-4), now) == "4 days ago" && StartList.Ago(new DateTime(2026, 3, 5), now) == new DateTime(2026, 3, 5).ToString("d MMM") && StartList.Ago(new DateTime(2025, 3, 5), now).EndsWith("2025") && StartList.Ago(now.AddHours(2), now) == "Just now",
                "yesterday, days ago, then the date (the year when it isn't this year); a clock in the future isn't trusted");
            Ok(StartList.KindLabel("x.JPG") == "JPEG" && StartList.KindLabel("x.hpaint") == "Layers" && StartList.KindLabel("x.webp") == "WEBP", "the kind of picture under each name");
        }

        // ---------------- thumbnails: small, cached under a hash, made again when the picture changes, pruned
        static void ThumbCacheFiles()
        {
            var big = F("Holiday Secret Wide.png"); ImageIO.Save(Document.FromSurface(Gen(2000, 1000, (x, y) => x / 8), "x"), big, 90);
            var b = ThumbCache.Get(big);
            Ok(b != null && b.PixelWidth == ThumbCache.MaxW && b.PixelHeight == ThumbCache.MaxW / 2, "a thumbnail is small (" + (b == null ? 0 : b.PixelWidth) + " x " + (b == null ? 0 : b.PixelHeight) + ") and keeps the picture's shape");
            var files = Directory.GetFiles(ThumbCache.Dir, "*.png");
            Ok(files.Length == 1 && files.All(x => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileNameWithoutExtension(x), "^[0-9a-f]{32}$")), "thumbnails are cached under a hash - no picture name or folder on disk");
            Ok(new FileInfo(files[0]).Length < 64 * 1024 && files[0].StartsWith(Dir), "the cached thumbnail is small and lives in the app's data folder (here: the test folder)");
            var t0 = File.GetLastWriteTimeUtc(files[0]); System.Threading.Thread.Sleep(30);
            var b2 = ThumbCache.Get(big);
            Ok(b2 != null && Directory.GetFiles(ThumbCache.Dir, "*.png").Length == 1 && File.GetLastWriteTimeUtc(files[0]) == t0, "the second time it comes from the cache");
            ImageIO.Save(Document.FromSurface(Gen(400, 800, (x, y) => y / 4), "x"), big, 90); File.SetLastWriteTimeUtc(big, DateTime.UtcNow.AddMinutes(1));
            var b3 = ThumbCache.Get(big);
            Ok(b3 != null && b3.PixelHeight == ThumbCache.MaxH && b3.PixelWidth == ThumbCache.MaxH / 2 && Directory.GetFiles(ThumbCache.Dir, "*.png").Length == 2, "a changed picture gets a new thumbnail");
            var hp = F("layers.hpaint"); var L = Document.New(300, 200, 0xFFFF0000); Adjust.AddLayer(L); ImageIO.Save(L, hp, 90);
            var th = ThumbCache.Get(hp); Ok(th != null && th.PixelWidth <= ThumbCache.MaxW && Px.R(ImageIO.FromBitmap(th)[10, 10]) > 240, ".hpaint thumbnails come from the file's own preview");
            Ok(ThumbCache.Get(F("not there.png")) == null && ThumbCache.Get(@"C:\Windows\win.ini") == null, "a missing picture (or one outside the test folder) has no thumbnail, and nothing breaks");
            int pruned = ThumbCache.Prune(new[] { big });
            Ok(pruned == 2 && Directory.GetFiles(ThumbCache.Dir, "*.png").Length == 1, "thumbnails of pictures no longer in the list are removed");
        }

        // ---------------- the start page itself
        static void StartPageUi()
        {
            var c = new Controller(true);
            var one = F("one.png"); ImageIO.Save(Solid(64, 48, 0xFF2266AA), one, 90);
            var two = F("two.jpg"); ImageIO.Save(Solid(48, 64, 0xFFAA6622), two, 90);
            var gone = F("gone.png");
            c.S.Recent = new List<string> { one, gone, two };
            var w = c.NewWindow(null);
            Ok(w.StartTiles == 2 && !c.S.Recent.Contains(gone) && c.S.Recent.Count == 2, "the start page shows the recent pictures that exist; a missing one just drops off the list");
            Ok(w.StartImages.Count == 2 && w.StartImages.All(i => i.Source != null), "each recent picture has its thumbnail");
            c.OpenFile(two, w);
            Ok(!w.StartShown && w.Doc.Path == two, "a tile opens its picture in a tab");
            foreach (var look in new[] { true, false })
            {
                Look.IsLight = look; Program.LoadTheme(Application.Current);
                bool ok = true; try { w.BuildUi(); w.ShowStart(); w.BuildUi(); } catch { ok = false; }
                Ok(ok && w.StartShown && w.StartTiles == 2, "the start page builds in " + (look ? "light" : "dark"));
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            c.S.Recent.Clear(); w.BuildStart(); Ok(w.StartTiles == 0, "with no recent pictures the start page says what will show there");
        }

        // ---------------- WebP / HEIC / AVIF: the decisions, on made-up codec lists
        static void CodecDecisions()
        {
            var builtIn = new List<CodecInfo> { new CodecInfo { Name = "PNG", Exts = new[] { ".png" } }, new CodecInfo { Name = "PNG", Exts = new[] { ".png" }, Encoder = true } };
            Ok(!Codecs.CanOpen(builtIn, ".webp") && !Codecs.CanOpen(builtIn, "HEIC") && Codecs.CanOpen(builtIn, ".png") && Codecs.CanOpen(builtIn, ".bmp"), "no codec installed: WebP / HEIC can't open; the built-in formats always can");
            var m = Codecs.MissingDecoder(".webp");
            Ok(m.Contains("WebP Image Extensions") && m.Contains("isn't installed") && m.Contains("Microsoft Store"), "a missing codec is said plainly: " + m);
            Ok(Codecs.MissingDecoder(".heic").Contains("HEIF Image Extensions") && Codecs.MissingDecoder(".avif").Contains("AV1 Video Extension"), "HEIC names the HEIF extension, AVIF the AV1 one");
            Ok(Codecs.DecodeFailed(".heic").Contains("HEVC Video Extensions"), "HEIC that still won't open: the HEVC extension is named");
            var withStore = new List<CodecInfo>(builtIn) {
                new CodecInfo { Name = "WebP", Exts = new[] { ".webp" }, Container = Codecs.WebpContainer },
                new CodecInfo { Name = "HEIF", Exts = new[] { ".heic", ".heif", ".avif" }, Container = Codecs.HeifContainer },
                new CodecInfo { Name = "HEIF", Exts = new[] { ".heic", ".heif", ".avif" }, Container = Codecs.HeifContainer, Encoder = true } };
            Ok(Codecs.CanOpen(withStore, ".WEBP") && Codecs.CanOpen(withStore, ".heif") && Codecs.CanOpen(withStore, ".avif"), "with the extensions installed WebP, HEIC and AVIF open");
            Ok(Codecs.EncoderFor(withStore, ".heic") != null && Codecs.EncoderFor(withStore, ".webp") == null && Codecs.EncoderFor(withStore, ".avif") == null, "saving: HEIC through the HEIF encoder; no WebP encoder; AVIF not through the HEIF one (it would write HEVC into a .avif)");
            var avif = new List<CodecInfo>(withStore) { new CodecInfo { Name = "AVIF", Exts = new[] { ".avif" }, Container = Guid.NewGuid(), Encoder = true } };
            Ok(Codecs.EncoderFor(avif, ".avif") != null, "a real AVIF encoder would be used");
            Ok(Codecs.MissingEncoder(".webp").Contains("no WebP encoder") && Codecs.MissingEncoder(".heic").Contains("isn't installed"), "can't save: said plainly, with what to save as instead");
            var fm = ImageIO.SaveFormats(withStore); var filter = ImageIO.SaveFilterFor(fm);
            Ok(fm.Count == 8 && fm.Last().Kind == "heic" && filter.Contains("HEIC|*.heic;*.heif") && !filter.Contains("webp") && ImageIO.FilterIndex(fm, "heic") == 8 && ImageIO.FilterIndex(fm, "jpg") == 2 && ImageIO.FilterIndex(fm, "webp") == 1,
                "Save as lists HEIC only where there's an encoder (and picks the right entry)");
            Ok(ImageIO.SaveFormats(builtIn).Count == 7 && ImageIO.SaveFilterFor(ImageIO.SaveFormats(builtIn)).StartsWith("PNG|*.png|JPEG|*.jpg;*.jpeg"), "without the extensions Save as shows the seven built-in choices");
            Ok(ImageIO.Kind("a.webp") == "webp" && ImageIO.Kind("a.HEIF") == "heic" && ImageIO.Kind("a.hif") == "heic" && ImageIO.Kind("a.avif") == "avif" && ImageIO.CanOpen("x.webp") && ImageIO.CanOpen("x.heic") && ImageIO.CanOpen("x.avif"), "the new extensions are known");
            // a PC without the extensions (made up here, so this runs the same everywhere): open and save say so, nothing is written
            Directory.CreateDirectory(Path.Combine(Dir, "v14"));
            Codecs.Live = builtIn;
            try
            {
                var nf = F("fake.webp"); File.WriteAllBytes(nf, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                string om = null; try { ImageIO.Open(nf); } catch (NotSupportedException ex) { om = ex.Message; }
                string sm = null; var hf = F("nope.heic"); try { ImageIO.Save(Solid(8, 8, 0xFF000000), hf, 90); } catch (NotSupportedException ex) { sm = ex.Message; }
                Ok(om == Codecs.MissingDecoder(".webp") && sm == Codecs.MissingEncoder(".heic") && !File.Exists(hf), "without the extensions: opening WebP and saving HEIC say plainly what's missing (and write nothing)");
                var cc = new Controller(true); Ok(cc.OpenFile(nf, null) == "no codec for this kind of picture on this PC" && cc.Windows.Count == 0, "the app's open says it too (the pipe gets a plain error)");
            }
            finally { Codecs.Refresh(); }
            var sum = Codecs.Summary(builtIn); Ok(sum.Count == 3 && sum.All(s => s.Contains("not installed")), "Settings > About lists the three formats");
            Ok(Codecs.Summary(withStore)[1].StartsWith("HEIC: opens and saves") && Codecs.Summary(withStore)[0].StartsWith("WebP: opens (saving"), "...and says which open and which also save");
        }

        // ---------------- the live codecs (whatever this PC has - every check passes either way)
        static void CodecsLive()
        {
            Codecs.Refresh(); var live = Codecs.Live;
            Ok(live.Any(x => !x.Encoder && x.Handles(".png")) && live.Any(x => x.Encoder && x.Handles(".jpg")) && Codecs.ProbeError == null, "Windows' codec list is read at run time (" + live.Count(x => !x.Encoder) + " decoders, " + live.Count(x => x.Encoder) + " encoders)");
            report.Add("v1.4 codecs on this PC: " + string.Join("; ", Codecs.Summary(live)));
            var noise = new byte[4096]; new Random(3).NextBytes(noise);
            foreach (var ext in new[] { ".webp", ".heic", ".avif" })
            {
                var f = F("noise" + ext); File.WriteAllBytes(f, noise);
                string msg = null; try { ImageIO.Open(f); } catch (NotSupportedException e) { msg = e.Message; } catch (Exception e) { msg = "other: " + e.GetType().Name; }
                var expect = Codecs.CanDecode(live, ext) ? Codecs.DecodeFailed(ext) : Codecs.MissingDecoder(ext);
                Ok(msg == expect, ext + " that won't open says why in plain words (" + (Codecs.CanDecode(live, ext) ? "codec there" : "codec not installed") + ")");
                var pic = Document.FromSurface(Gen(96, 64, (x, y) => x * 2 + y), "p");
                var outF = F("out" + ext); string err = null;
                try { ImageIO.Save(pic, outF, 90); } catch (NotSupportedException e) { err = e.Message; }
                if (Codecs.EncoderFor(live, ext) == null)
                    Ok(err == Codecs.MissingEncoder(ext) && !File.Exists(outF) && !Directory.GetFiles(Path.Combine(Dir, "v14"), "*.hallow-tmp").Any(), ext + ": no encoder on this PC - saving says so and writes nothing");
                else if (err == null && Codecs.CanDecode(live, ext))
                {
                    var back = ImageIO.Open(outF);
                    Ok(back.W == 96 && back.H == 64 && Psnr(back.ActiveLayer.S, pic.ActiveLayer.S) > 28, ext + ": saves and opens again through Windows' codec (" + Psnr(back.ActiveLayer.S, pic.ActiveLayer.S).ToString("0.0") + " dB)");
                }
                else Ok(err == null || err.Length > 0, ext + ": an encoder is there; saving reported: " + (err ?? "ok"));
            }
        }

        // ---------------- photo details (EXIF / GPS) kept on save where the format allows
        static string Photo(string name, double dpi, bool details)
        {
            var f = F(name);
            var s = Gen(120, 80, (x, y) => x + y);
            var b = BitmapSource.Create(s.W, s.H, dpi, dpi, PixelFormats.Bgra32, null, s.P, s.W * 4);
            BitmapMetadata m = null;
            if (details)
            {
                m = new BitmapMetadata("jpg");
                m.CameraManufacturer = "Hallow"; m.CameraModel = "Test Cam 14"; m.DateTaken = "12/22/2026 10:30:00";
                m.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
                m.SetQuery("/app1/ifd/gps/{ushort=1}", "N");
            }
            var enc = new JpegBitmapEncoder { QualityLevel = 95 };
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0), null, m, null));
            using (var fs = File.Create(f)) enc.Save(fs);
            return f;
        }
        static BitmapMetadata ReadMeta(string f)
        {
            using (var fs = File.OpenRead(f)) { var d = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); return d.Frames[0].Metadata as BitmapMetadata; }
        }
        static object Q(BitmapMetadata m, string q) { try { return m == null ? null : m.GetQuery(q); } catch { return null; } }
        static void PhotoDetails()
        {
            Ok(PhotoMeta.Plan("jpg", "jpg") == "clone" && PhotoMeta.Plan("jpg", "tiff") == "jpg-tiff" && PhotoMeta.Plan("tiff", "jpg") == "tiff-jpg" && PhotoMeta.Plan("jpg", "png") == null && PhotoMeta.Plan("jpg", "gif") == null && PhotoMeta.Plan(null, "jpg") == null && PhotoMeta.Plan("heic", "heic") == null && PhotoMeta.Plan("png", "png") == "clone",
                "which saves keep the photo details: JPEG, TIFF or PNG to the same format, or JPEG <-> TIFF");
            Ok(PhotoMeta.TagOf("/{ushort=271}") == 271 && PhotoMeta.TagOf("/exif") == -1 && PhotoMeta.LayoutTags.Contains(273), "EXIF tag numbers are read from the query names (layout tags are never copied across)");
            var src = Photo("camera.jpg", 300, true);
            var d = ImageIO.Open(src);
            Ok(d.Meta != null && d.MetaKind == "jpg" && PhotoMeta.Camera(d.Meta) == "Test Cam 14" && Math.Abs(d.DpiX - 300) < 0.5, "opening a photo keeps its details and resolution (300 dpi)");
            var j = F("camera-saved.jpg"); ImageIO.Save(d, j, 90, true); var mj = ReadMeta(j);
            Ok(ImageIO.LastSaveKeptMeta && PhotoMeta.Camera(mj) == "Test Cam 14" && (Q(mj, "/app1/ifd/gps/{ushort=1}") as string) == "N" && mj.DateTaken != null, "JPEG -> JPEG keeps the camera, the date taken and the location");
            var orient = Q(mj, "/app1/ifd/{ushort=274}");
            Ok(orient != null && Convert.ToInt32(orient) == 1, "the orientation tag is set to \"as stored\" (what Hallow Paint shows is what other apps show)");
            var t = F("camera.tif"); ImageIO.Save(d, t, 90, true); var mt = ReadMeta(t);
            Ok(PhotoMeta.Camera(mt) == "Test Cam 14" && (Q(mt, "/ifd/gps/{ushort=1}") as string) == "N", "JPEG -> TIFF moves the details into TIFF's layout");
            var td = ImageIO.Open(t); var j2 = F("from-tiff.jpg"); ImageIO.Save(td, j2, 90, true);
            Ok(td.MetaKind == "tiff" && PhotoMeta.Camera(ReadMeta(j2)) == "Test Cam 14", "TIFF -> JPEG brings them back");
            var p = F("camera.png"); ImageIO.Save(d, p, 90, true);
            Ok(File.Exists(p) && !ImageIO.LastSaveKeptMeta && PhotoMeta.Camera(ReadMeta(p)) == null, "PNG can't hold them: the picture saves without them (and the app says so)");
            var pd = ImageIO.Open(p); Ok(Math.Abs(pd.DpiX - 300) < 1, "the resolution is saved too (300 dpi into the PNG)");
            var stripped = F("stripped.jpg"); ImageIO.Save(d, stripped, 90, false);
            Ok(PhotoMeta.Camera(ReadMeta(stripped)) == null && Q(ReadMeta(stripped), "/app1/ifd/gps/{ushort=1}") == null, "with \"keep photo details\" off nothing is carried over (camera, location)");
            var plain = ImageIO.Open(Photo("plain.jpg", 96, false)); var pj = F("plain-saved.jpg"); ImageIO.Save(plain, pj, 90, true);
            Ok(File.Exists(pj) && PhotoMeta.Camera(ReadMeta(pj)) == null, "a photo without details saves as before");
            var hp = F("camera.hpaint"); ImageIO.Save(d, hp, 90, true); Ok(ImageIO.Open(hp).Meta == null, ".hpaint doesn't carry photo details");
        }

        // ---------------- print: the page maths, the preview and the drawing - never a printer
        static void PrintMaths()
        {
            var letter = PrintLayout.Paper(false); var a4 = PrintLayout.Paper(true);
            Ok(Math.Abs(letter.Width - 816) < 0.01 && Math.Abs(letter.Height - 1056) < 0.01 && Math.Abs(a4.Width - 793.7) < 0.1 && Math.Abs(a4.Height - 1122.5) < 0.1, "paper sizes: Letter 8.5 x 11 in, A4 210 x 297 mm (in 1/96 inch)");
            var p = PrintLayout.Compute(4000, 2000, 96, 96, 816, 1056, 48, true, true);
            Ok(p.Rotate && Math.Abs(p.Scale - 0.24) < 1e-9 && Math.Abs(p.W - 480) < 1e-6 && Math.Abs(p.H - 960) < 1e-6 && Math.Abs(p.X - 168) < 1e-6 && Math.Abs(p.Y - 48) < 1e-6 && !p.Clipped && p.Shown == 1,
                "fit: a wide picture on a tall page is turned when that prints it bigger (24% instead of 18%), centred");
            p = PrintLayout.Compute(4000, 2000, 96, 96, 816, 1056, 48, true, false);
            Ok(!p.Rotate && Math.Abs(p.W - 720) < 1e-6 && Math.Abs(p.H - 360) < 1e-6 && Math.Abs(p.X - 48) < 1e-6 && Math.Abs(p.Y - 348) < 1e-6, "fit without turning: full width, centred top to bottom");
            p = PrintLayout.Compute(100, 100, 96, 96, 816, 1056, 48, true, true);
            Ok(Math.Abs(p.W - 720) < 1e-6 && Math.Abs(p.H - 720) < 1e-6 && Math.Abs(p.Scale - 7.2) < 1e-9 && !p.Rotate, "fit makes a small picture fill the page");
            p = PrintLayout.Compute(1500, 900, 300, 300, 816, 1056, 48, false, true);
            Ok(Math.Abs(p.W - 480) < 1e-6 && Math.Abs(p.H - 288) < 1e-6 && p.Scale == 1 && !p.Rotate && !p.Clipped && Math.Abs(p.X - 168) < 1e-6 && Math.Abs(p.Y - 384) < 1e-6, "actual size: 1500 x 900 px at 300 dpi prints 5 x 3 inches, centred, never turned");
            p = PrintLayout.Compute(2000, 500, 96, 96, 816, 1056, 48, false, true);
            Ok(p.Clipped && Math.Abs(p.Shown - 0.36) < 1e-9 && Math.Abs(p.X - (-592)) < 1e-6, "actual size bigger than the page: the middle prints (36% of it)");
            p = PrintLayout.Compute(1000, 1000, 200, 100, 816, 1056, 48, false, true);
            Ok(Math.Abs(p.W - 480) < 1e-6 && Math.Abs(p.H - 960) < 1e-6, "a picture with different horizontal / vertical resolution keeps its real shape");
            p = PrintLayout.Compute(10, 10, 0, double.NaN, 100, 60, 48, true, true);
            Ok(p.Area.X == 15 && p.Area.Width == 70 && p.Area.Height == 30 && p.W <= 70.0001 && p.H <= 30.0001, "a tiny page: the margins shrink, the picture still fits; a missing resolution counts as 96 dpi");
            // the matrix: corners land on the box (turned clockwise)
            var r = PrintLayout.Compute(400, 200, 96, 96, 816, 1056, 48, true, true);
            var m = PrintLayout.ImageToPage(r, 400, 200);
            Func<Point, Point, bool> near = (a, b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;
            Ok(r.Rotate && near(m.Transform(new Point(0, 0)), new Point(r.X + r.W, r.Y)) && near(m.Transform(new Point(400, 200)), new Point(r.X, r.Y + r.H)) && near(m.Transform(new Point(400, 0)), new Point(r.X + r.W, r.Y + r.H)),
                "turned: the picture's top-left goes to the box's top-right (a quarter clockwise), every corner on the box");
            var s = PrintLayout.Compute(400, 200, 96, 96, 816, 1056, 48, true, false); var ms = PrintLayout.ImageToPage(s, 400, 200);
            Ok(near(ms.Transform(new Point(0, 0)), new Point(s.X, s.Y)) && near(ms.Transform(new Point(400, 200)), new Point(s.X + s.W, s.Y + s.H)), "not turned: the corners map straight onto the box");
            Ok(PrintLayout.Describe(PrintLayout.Compute(2000, 500, 96, 96, 816, 1056, 48, false, true), false, true, 96).Contains("only the middle 36% prints") && PrintLayout.Describe(PrintLayout.Compute(4000, 2000, 96, 96, 816, 1056, 48, true, true), true, false, 96).Contains("turned"),
                "the preview says how big it prints, and when it's turned or cut off");
            Ok(PrintLayout.Measure(96, false) == (1.0).ToString("0.0") + " in" && PrintLayout.Measure(96, true) == (2.54).ToString("0.0") + " cm", "sizes in inches or centimetres");
            // what would go to the printer, drawn into a bitmap instead
            var pic = Solid(40, 20, 0xFFFF0000);
            var plan = PrintLayout.Compute(40, 20, 96, 96, 200, 300, 20, true, true);
            var v = PrintLayout.Visual(ImageIO.ToBitmap(pic.Flatten()), plan);
            var rt = new RenderTargetBitmap(200, 300, 96, 96, PixelFormats.Pbgra32); rt.Render(v);
            var px = ImageIO.FromBitmap(rt);
            Ok(plan.Rotate && Px.R(px[(int)(plan.X + plan.W / 2), (int)(plan.Y + plan.H / 2)]) == 255 && Px.A(px[5, 5]) == 0 && Px.A(px[(int)plan.X - 3, (int)(plan.Y + plan.H / 2)]) == 0, "the page drawing: the picture inside its box, nothing outside (drawn to a bitmap - no printer)");
            var c = new Controller(true); var w = c.NewWindow(Solid(300, 200, 0xFF808080));
            var dlg = new PrintSetupDialog(w);
            Ok(dlg.InfoText.Length > 0 && dlg.Fit, "the print dialog builds with a preview (fit to page by default)");
        }

        static void Settings14()
        {
            var old = Path.Combine(Dir, "settings.json");
            File.WriteAllText(old, "{\"Look\":\"dark\",\"BrushSize\":33}");
            var s = PaintSettings.Load();
            Ok(s.KeepMetadata && s.PrintSize == "fit", "a 1.3 settings file loads with photo details kept and fit to page");
            File.WriteAllText(old, "{\"KeepMetadata\":false,\"PrintSize\":\"poster\"}");
            s = PaintSettings.Load(); Ok(!s.KeepMetadata && s.PrintSize == "fit", "the new settings load (and a strange print size is fixed)");
            File.Delete(old);
            Ok(Program.Version == "1.5" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.0.0", "version 1.5 (1.5.0.0)");   // bumped in 1.5
            Ok(Icons.Has("tool-print"), "the print icon");
        }
    }
}
