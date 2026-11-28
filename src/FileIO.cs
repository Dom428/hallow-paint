// Hallow Paint - files and the clipboard. Pictures open and save through Windows' own codecs (WIC: PNG, JPEG, BMP, GIF, TIFF; the
// first frame of an animated GIF or a multi-page TIFF), icons export as multi-size .ico (PNG inside each size), and layered work saves
// as .hpaint: a zip with one PNG per layer and a small JSON file (names, opacity, blend mode, visibility). Saving writes a temp file
// next to the target first, then swaps it in, so a failed save never leaves half a file. Developer tests: nothing is written outside
// HALLOW_PAINT_TESTDIR, and the clipboard is a fake one.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    public static class ImageIO
    {
        public static readonly string[] OpenExts = { ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".ico", ".hpaint" };
        public const string OpenFilter = "Pictures|*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.ico;*.hpaint|Hallow Paint (layers)|*.hpaint|All files|*.*";
        public const string SaveFilter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp|GIF|*.gif|TIFF|*.tif|Hallow Paint with layers|*.hpaint|Icon (16 to 256 px)|*.ico";
        public static bool CanOpen(string path) { var e = (Path.GetExtension(path) ?? "").ToLowerInvariant(); return OpenExts.Contains(e); }

        // test mode: refuse any path outside the test folder (reading and writing)
        public static void Guard(string path)
        {
            if (!Paths.TestMode) return;
            if (!Paths.InTestDir(path)) throw new UnauthorizedAccessException("Test mode: files outside the test folder are off limits.");
        }

        public static Document Open(string path)
        {
            Guard(path);
            if (string.Equals(Path.GetExtension(path), ".hpaint", StringComparison.OrdinalIgnoreCase)) { var d = Hpaint.Load(path); d.Path = path; return d; }
            Surface s; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) s = Decode(f);
            var doc = Document.FromSurface(s, "Background"); doc.Path = path; return doc;
        }
        public static Surface Decode(Stream f)
        {
            var dec = BitmapDecoder.Create(f, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            BitmapSource fr = dec.Frames[0];
            if (dec is IconBitmapDecoder) fr = dec.Frames.OrderByDescending(x => x.PixelWidth).First();
            return FromBitmap(fr);
        }
        public static Surface FromBitmap(BitmapSource b)
        {
            if (b.Format != PixelFormats.Bgra32) b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            var s = new Surface(b.PixelWidth, b.PixelHeight); b.CopyPixels(s.P, s.W * 4, 0); return s;
        }
        public static BitmapSource ToBitmap(Surface s)
        {
            var b = BitmapSource.Create(s.W, s.H, 96, 96, PixelFormats.Bgra32, null, s.P, s.W * 4); b.Freeze(); return b;
        }
        public static string Kind(string path)
        {
            switch ((Path.GetExtension(path) ?? "").ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".jpe": case ".jfif": return "jpg";
                case ".bmp": case ".dib": return "bmp"; case ".gif": return "gif"; case ".tif": case ".tiff": return "tiff";
                case ".hpaint": return "hpaint"; case ".ico": return "ico"; default: return "png";
            }
        }
        // JPEG / BMP have no transparency: the picture is put on white first
        public static Surface OnWhite(Surface s)
        {
            var o = new Surface(s.W, s.H);
            for (int i = 0; i < s.P.Length; i++) o.P[i] = Px.Over(0xFFFFFFFF, s.P[i], 255, BlendMode.Normal);
            return o;
        }
        public static void Save(Document doc, string path, int jpegQuality)
        {
            Guard(path);
            var kind = Kind(path);
            WriteAtomically(path, f =>
            {
                if (kind == "hpaint") { Hpaint.Write(doc, f); return; }
                var flat = doc.Flatten();
                if (kind == "ico") { WriteIco(flat, f, IcoSizes); return; }
                Encode(flat, kind, f, jpegQuality);
            });
        }
        public static void Encode(Surface flat, string kind, Stream f, int jpegQuality)
        {
            BitmapEncoder enc;
            switch (kind)
            {
                case "jpg": enc = new JpegBitmapEncoder { QualityLevel = Math.Max(1, Math.Min(100, jpegQuality)) }; flat = OnWhite(flat); break;
                case "bmp": enc = new BmpBitmapEncoder(); flat = OnWhite(flat); break;
                case "gif": enc = new GifBitmapEncoder(); break;
                case "tiff": enc = new TiffBitmapEncoder { Compression = TiffCompressOption.Zip }; break;
                default: enc = new PngBitmapEncoder(); break;
            }
            BitmapSource b = ToBitmap(flat);
            if (kind == "jpg" || kind == "bmp") b = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            enc.Frames.Add(BitmapFrame.Create(b)); enc.Save(f);
        }
        public static void WriteAtomically(string path, Action<Stream> write)
        {
            var full = Path.GetFullPath(path); var dir = Path.GetDirectoryName(full);
            var tmp = Path.Combine(dir, "." + Path.GetFileName(full) + ".hallow-tmp");
            try
            {
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) write(f);
                if (File.Exists(full)) File.Replace(tmp, full, null, true); else File.Move(tmp, full);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // ---- .ico: one PNG per size (Windows Vista and newer read these), the picture fitted into a square, transparent around it
        public static readonly int[] IcoSizes = { 16, 24, 32, 48, 64, 128, 256 };
        public static void WriteIco(Surface flat, Stream f, int[] sizes)
        {
            var pngs = new List<byte[]>();
            foreach (var sz in sizes)
            {
                double k = Math.Min((double)sz / flat.W, (double)sz / flat.H);
                int w = Math.Max(1, (int)Math.Round(flat.W * k)), h = Math.Max(1, (int)Math.Round(flat.H * k));
                var scaled = Adjust.Resize(flat, w, h, Adjust.Resampling.Bicubic);
                var sq = new Surface(sz, sz);
                int ox = (sz - w) / 2, oy = (sz - h) / 2;
                for (int y = 0; y < h; y++) Array.Copy(scaled.P, y * w, sq.P, (oy + y) * sz + ox, w);
                using (var ms = new MemoryStream()) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(ToBitmap(sq))); enc.Save(ms); pngs.Add(ms.ToArray()); }
            }
            var bw = new BinaryWriter(f);
            bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)sizes.Length);
            int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write((byte)(sizes[i] % 256)); bw.Write((byte)(sizes[i] % 256)); bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((ushort)1); bw.Write((ushort)32); bw.Write((uint)pngs[i].Length); bw.Write((uint)off); off += pngs[i].Length;
            }
            foreach (var p in pngs) bw.Write(p);
            bw.Flush();
        }
    }

    // ---- .hpaint: hpaint.json + layers\<n>.png + preview.png (a small flattened picture for file managers that look inside)
    public static class Hpaint
    {
        public const int Version = 1, MaxLayers = 500;
        public static void Write(Document d, Stream f)
        {
            using (var z = new ZipArchive(f, ZipArchiveMode.Create, true))
            {
                var layers = new List<object>();
                for (int i = 0; i < d.Layers.Count; i++)
                {
                    var l = d.Layers[i]; var name = "layers/" + i + ".png";
                    layers.Add(new Dictionary<string, object> { { "name", l.Name }, { "file", name }, { "opacity", l.Opacity }, { "blend", Layer.ModeName(l.Mode) }, { "visible", l.Visible } });
                    var e = z.CreateEntry(name, CompressionLevel.NoCompression);   // PNG is compressed already
                    using (var s = e.Open()) WritePng(l.S, s);
                }
                var json = new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
                    { "format", "hpaint" }, { "version", Version }, { "app", "Hallow Paint " + Program.Version }, { "width", d.W }, { "height", d.H }, { "active", d.Active }, { "layers", layers } });
                using (var w = new StreamWriter(z.CreateEntry("hpaint.json").Open())) w.Write(json);
                double k = Math.Min(1.0, 256.0 / Math.Max(d.W, d.H));
                var flat = d.Flatten(); var prev = k < 1 ? Adjust.Resize(flat, Math.Max(1, (int)(d.W * k)), Math.Max(1, (int)(d.H * k)), Adjust.Resampling.Bicubic) : flat;
                using (var s = z.CreateEntry("preview.png", CompressionLevel.NoCompression).Open()) WritePng(prev, s);
            }
        }
        // WIC encoders need a stream they can seek in (a zip entry isn't one): encode in memory, then copy
        static void WritePng(Surface s, Stream to)
        {
            using (var ms = new MemoryStream())
            {
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(ImageIO.ToBitmap(s))); enc.Save(ms);
                ms.Position = 0; ms.CopyTo(to);
            }
        }
        public static Document Load(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Read(f);
        }
        public static Document Read(Stream f)
        {
            using (var z = new ZipArchive(f, ZipArchiveMode.Read, true))
            {
                var je = z.GetEntry("hpaint.json"); if (je == null) throw new InvalidDataException("This isn't a Hallow Paint file (no hpaint.json).");
                if (je.Length > 4 * 1024 * 1024) throw new InvalidDataException("The file's description is too big.");
                Dictionary<string, object> j; using (var r = new StreamReader(je.Open())) j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.ReadToEnd());
                if (j == null || (j.ContainsKey("format") && (j["format"] as string) != "hpaint")) throw new InvalidDataException("This isn't a Hallow Paint file.");
                int ver = Num(j, "version", 1); if (ver > Version) throw new InvalidDataException("This file was saved by a newer Hallow Paint.");
                int w = Num(j, "width", 0), h = Num(j, "height", 0);
                if (w < 1 || h < 1 || w > Surface.MaxSide || h > Surface.MaxSide || (long)w * h > Surface.MaxPixels) throw new InvalidDataException("The picture size in the file isn't valid.");
                var list = j.ContainsKey("layers") ? j["layers"] as System.Collections.ArrayList : null;
                if (list == null || list.Count == 0 || list.Count > MaxLayers) throw new InvalidDataException("The file has no layers.");
                var d = new Document(w, h);
                foreach (var o in list)
                {
                    var lj = o as Dictionary<string, object>; if (lj == null) throw new InvalidDataException("A layer entry isn't valid.");
                    var file = lj.ContainsKey("file") ? lj["file"] as string : null;
                    var e = file == null ? null : z.GetEntry(file); if (e == null) throw new InvalidDataException("A layer picture is missing.");
                    if (e.Length > (long)w * h * 4 + 64 * 1024 * 1024) throw new InvalidDataException("A layer picture is too big.");
                    Surface s;
                    using (var es = e.Open()) using (var ms = new MemoryStream()) { es.CopyTo(ms); ms.Position = 0; s = ImageIO.Decode(ms); }
                    if (s.W != w || s.H != h) throw new InvalidDataException("A layer picture has the wrong size.");
                    var l = new Layer(lj.ContainsKey("name") ? (lj["name"] as string ?? "Layer") : "Layer", s);
                    l.Opacity = Math.Max(0, Math.Min(255, Num(lj, "opacity", 255)));
                    l.Mode = Layer.ParseMode(lj.ContainsKey("blend") ? lj["blend"] as string : null);
                    l.Visible = !lj.ContainsKey("visible") || !(lj["visible"] is bool) || (bool)lj["visible"];
                    d.Layers.Add(l);
                }
                d.Active = Num(j, "active", d.Layers.Count - 1);
                d.RecomposeAll();
                return d;
            }
        }
        static int Num(Dictionary<string, object> j, string k, int def)
        {
            object v; if (!j.TryGetValue(k, out v) || v == null) return def;
            try { return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); } catch { return def; }
        }
    }

    // ---- the clipboard: the real one, or a fake (tests and --snap never touch the user's clipboard)
    public interface IClip { bool HasImage(); BitmapSource GetImage(); void SetImage(BitmapSource b); }
    public class FakeClip : IClip
    {
        public BitmapSource Image; public int Reads, Writes;
        public bool HasImage() { return Image != null; }
        public BitmapSource GetImage() { Reads++; return Image; }
        public void SetImage(BitmapSource b) { Writes++; Image = b; }
    }
    public class WinClip : IClip
    {
        public bool HasImage()
        {
            try { return Clipboard.ContainsData("PNG") || Clipboard.ContainsImage() || Clipboard.ContainsFileDropList(); } catch { return false; }
        }
        // PNG first (keeps transparency), then a copied image file, then the plain bitmap
        public BitmapSource GetImage()
        {
            for (int tries = 0; tries < 4; tries++)
            {
                try
                {
                    if (Clipboard.ContainsData("PNG"))
                    {
                        var o = Clipboard.GetData("PNG") as Stream;
                        if (o != null) { var ms = new MemoryStream(); o.CopyTo(ms); ms.Position = 0; var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); var f = dec.Frames[0]; f.Freeze(); return f; }
                    }
                    if (Clipboard.ContainsFileDropList())
                    {
                        foreach (string p in Clipboard.GetFileDropList())
                            if (ImageIO.CanOpen(p) && !p.EndsWith(".hpaint", StringComparison.OrdinalIgnoreCase))
                                using (var f = File.OpenRead(p)) return ImageIO.ToBitmap(ImageIO.Decode(f));
                    }
                    if (Clipboard.ContainsImage()) { var b = Clipboard.GetImage(); if (b != null) { var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); c.Freeze(); return c; } }
                    return null;
                }
                catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(60); }
            }
            return null;
        }
        public void SetImage(BitmapSource b)
        {
            var data = new DataObject();
            var ms = new MemoryStream(); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); enc.Save(ms); ms.Position = 0;
            data.SetData("PNG", ms, false);
            data.SetImage(b);
            for (int tries = 0; tries < 4; tries++)
            {
                try { Clipboard.SetDataObject(data, true); return; } catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(60); }
            }
        }
    }
    public static class Clip
    {
        static IClip current;
        // test mode and --snap always get a fake
        public static IClip Current
        {
            get { if (current == null) current = Paths.TestMode || Snap.On ? (IClip)new FakeClip() : new WinClip(); return current; }
            set { current = value; }
        }
    }
}
