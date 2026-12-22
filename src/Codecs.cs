// Hallow Paint 1.4 - picture formats from the codecs installed in Windows (WIC). PNG, JPEG, BMP, GIF, TIFF and ICO are part of
// Windows; WebP, HEIC / HEIF and AVIF come from Microsoft's free Store extensions (WebP Image Extensions, HEIF Image Extensions +
// HEVC Video Extensions, AV1 Video Extension). Which ones this PC has is found at run time by asking WIC for its decoders and
// encoders (nothing is installed or downloaded); when one is missing, Hallow Paint says so in plain words. Photo details (EXIF,
// GPS, XMP) are kept on save where the new format can hold them (same format, or JPEG <-> TIFF).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    // one WIC codec: a decoder or an encoder, its container format and the file extensions it claims
    public class CodecInfo
    {
        public string Name; public Guid Container; public string[] Exts = new string[0]; public bool Encoder;
        public bool Handles(string ext) { var e = Codecs.NormExt(ext); return Exts.Any(x => x == e); }
    }

    // the optional formats Hallow Paint knows by name (the built-in ones need no codec check)
    public class PicFormat
    {
        public string Kind, Name, Store; public string[] Exts;
        public PicFormat(string kind, string name, string store, params string[] exts) { Kind = kind; Name = name; Store = store; Exts = exts; }
    }

    public static class Codecs
    {
        public static readonly Guid HeifContainer = new Guid("e1e62521-6787-405b-a339-500715b5763f");
        public static readonly Guid WebpContainer = new Guid("e094b0e2-67f2-45b3-b0ea-115337ca7cf3");
        public static readonly PicFormat[] Optional = {
            new PicFormat("webp", "WebP", "WebP Image Extensions", ".webp"),
            new PicFormat("heic", "HEIC", "HEIF Image Extensions (and HEVC Video Extensions for phone photos)", ".heic", ".heif", ".hif"),
            new PicFormat("avif", "AVIF", "AV1 Video Extension", ".avif"),
        };
        public static string NormExt(string ext) { var e = (ext ?? "").Trim().ToLowerInvariant(); if (e.Length > 0 && e[0] != '.') e = "." + e; return e; }
        public static PicFormat FormatFor(string ext) { var e = NormExt(ext); return Optional.FirstOrDefault(f => f.Exts.Contains(e)); }
        public static PicFormat FormatByKind(string kind) { return Optional.FirstOrDefault(f => f.Kind == kind); }

        // ---- the live list (asked once; tests can put a made-up list in its place)
        static List<CodecInfo> live; public static bool Probed; public static string ProbeError;
        public static List<CodecInfo> Live
        {
            get { if (live == null) { live = Probe(); Probed = true; } return live; }
            set { live = value; }
        }
        public static void Refresh() { live = null; }

        // ---- decisions (pure: they take the codec list)
        public static bool CanDecode(List<CodecInfo> list, string ext) { return list.Any(c => !c.Encoder && c.Handles(ext)); }
        // an encoder Hallow Paint can drive for this extension: WebP / HEIC by their container; AVIF only from an encoder that isn't
        // the HEIF one (that one writes HEVC unless told otherwise, and WPF can't pass it that option - a .avif full of HEVC would be wrong)
        public static CodecInfo EncoderFor(List<CodecInfo> list, string ext)
        {
            var f = FormatFor(ext); if (f == null) return null;
            var enc = list.Where(c => c.Encoder && c.Handles(ext)).ToList();
            if (f.Kind == "avif") return enc.FirstOrDefault(c => c.Container != HeifContainer);
            if (f.Kind == "heic") return enc.FirstOrDefault(c => c.Container == HeifContainer) ?? enc.FirstOrDefault();
            return enc.FirstOrDefault(c => c.Container == WebpContainer) ?? enc.FirstOrDefault();
        }
        public static bool CanOpen(List<CodecInfo> list, string ext) { var f = FormatFor(ext); return f == null || CanDecode(list, ext); }
        public static bool CanSave(List<CodecInfo> list, string ext) { var f = FormatFor(ext); return f == null || EncoderFor(list, ext) != null; }

        // what to tell the person (plain words, no codec jargon)
        public static string MissingDecoder(string ext)
        {
            var f = FormatFor(ext); if (f == null) return "Windows can't open this kind of picture.";
            return "Opening " + f.Name + " pictures needs Microsoft's free \"" + f.Store + "\" from the Microsoft Store. It isn't installed on this PC.";
        }
        public static string MissingEncoder(string ext)
        {
            var f = FormatFor(ext); if (f == null) return "Windows can't save this kind of picture.";
            if (f.Kind == "heic") return "Saving HEIC needs Microsoft's free \"" + f.Store + "\" from the Microsoft Store. It isn't installed on this PC - save as PNG or JPEG instead.";
            return "Windows on this PC has no " + f.Name + " encoder (the Store extension only opens " + f.Name + " pictures). Save as PNG or JPEG instead.";
        }
        // a decoder exists but the picture still didn't open: usually the second extension is missing (HEVC for HEIC, AV1 for AVIF)
        public static string DecodeFailed(string ext)
        {
            var f = FormatFor(ext); if (f == null) return null;
            if (f.Kind == "heic") return "Windows found the HEIF codec but couldn't read this picture. Phone photos (HEIC) also need Microsoft's \"HEVC Video Extensions\" from the Microsoft Store.";
            if (f.Kind == "avif") return "Windows couldn't read this AVIF picture. It needs Microsoft's free \"AV1 Video Extension\" from the Microsoft Store.";
            return "Windows' " + f.Name + " codec couldn't read this picture (it may be damaged, or animated - only still pictures open).";
        }
        // one line per optional format for Settings > About
        public static List<string> Summary(List<CodecInfo> list)
        {
            var o = new List<string>();
            foreach (var f in Optional)
            {
                var ext = f.Exts[0]; bool dec = CanDecode(list, ext), enc = EncoderFor(list, ext) != null;
                o.Add(f.Name + ": " + (dec && enc ? "opens and saves" : dec ? "opens (saving isn't available on this PC)" : "not installed - Microsoft's free \"" + f.Store + "\" adds it"));
            }
            return o;
        }

        // ---- asking WIC (IWICImagingFactory::CreateComponentEnumerator over decoders and encoders)
        const uint WICDecoder = 0x1, WICEncoder = 0x2;
        public static List<CodecInfo> Probe()
        {
            var list = new List<CodecInfo>();
            object factoryObj = null;
            try
            {
                factoryObj = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")));
                var factory = (IWICImagingFactory)factoryObj;
                foreach (var type in new[] { WICDecoder, WICEncoder })
                {
                    IEnumUnknown en;
                    if (factory.CreateComponentEnumerator(type, 0, out en) != 0 || en == null) continue;
                    try
                    {
                        while (true)
                        {
                            IntPtr p; uint got;
                            if (en.Next(1, out p, out got) != 0 || got == 0 || p == IntPtr.Zero) break;
                            try
                            {
                                var info = Marshal.GetObjectForIUnknown(p) as IWICBitmapCodecInfo;
                                if (info == null) continue;
                                var c = new CodecInfo { Encoder = type == WICEncoder };
                                Guid g; if (info.GetContainerFormat(out g) == 0) c.Container = g;
                                c.Name = Str((cch, sb) => { uint n; int hr = info.GetFriendlyName(cch, sb, out n); return hr == 0 || sb == null ? (int)n : -1; });
                                var exts = Str((cch, sb) => { uint n; int hr = info.GetFileExtensions(cch, sb, out n); return hr == 0 || sb == null ? (int)n : -1; });
                                c.Exts = (exts ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(NormExt).Distinct().ToArray();
                                list.Add(c);
                                Marshal.ReleaseComObject(info);
                            }
                            catch { }
                            finally { Marshal.Release(p); }
                        }
                    }
                    finally { try { Marshal.ReleaseComObject(en); } catch { } }
                }
                ProbeError = null;
            }
            catch (Exception e) { ProbeError = e.GetType().Name; }
            finally { if (factoryObj != null) try { Marshal.ReleaseComObject(factoryObj); } catch { } }
            return list;
        }
        // WIC's "ask for the length, then fill" string pattern
        static string Str(Func<uint, StringBuilder, int> get)
        {
            try
            {
                int n = get(0, null); if (n <= 0) n = 512; if (n > 8192) n = 8192;
                var sb = new StringBuilder(n + 1);
                if (get((uint)(n + 1), sb) < 0) return null;
                return sb.ToString();
            }
            catch { return null; }
        }

        // ---- encoding through WIC directly (WPF's own encoder wrapper fails with the Store codecs: the HEIF encoder writes its file in
        // Commit through a stream wrapper WPF has already let go). The picture goes in as 32-bit BGRA; WIC converts it to whatever the
        // codec takes. Photo details aren't written this way.
        public static readonly Guid Bgra32 = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
        [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr hGlobal, bool deleteOnRelease, out System.Runtime.InteropServices.ComTypes.IStream stream);
        public static byte[] EncodeNative(Guid container, uint[] bgra, int w, int h, double dpiX, double dpiY)
        {
            object factoryObj = null; IWICBitmapEncoder enc = null; IWICBitmapFrameEncode frame = null; IntPtr bag = IntPtr.Zero, bmp = IntPtr.Zero;
            System.Runtime.InteropServices.ComTypes.IStream stream = null;
            var pin = GCHandle.Alloc(bgra, GCHandleType.Pinned);
            try
            {
                factoryObj = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")));
                var factory = (IWICImagingFactory)factoryObj;
                Check(CreateStreamOnHGlobal(IntPtr.Zero, true, out stream));
                var g = container; Check(factory.CreateEncoder(ref g, IntPtr.Zero, out enc));
                Check(enc.Initialize(stream, 2));   // WICBitmapEncoderNoCache
                Check(enc.CreateNewFrame(out frame, out bag));
                Check(frame.Initialize(bag));
                Check(frame.SetSize((uint)w, (uint)h));
                if (dpiX > 1 && dpiY > 1) frame.SetResolution(dpiX, dpiY);
                var fmt = Bgra32; Check(frame.SetPixelFormat(ref fmt));
                var pf = Bgra32; Check(factory.CreateBitmapFromMemory((uint)w, (uint)h, ref pf, (uint)(w * 4), (uint)(w * h * 4), pin.AddrOfPinnedObject(), out bmp));
                Check(frame.WriteSource(bmp, IntPtr.Zero));
                Check(frame.Commit());
                Check(enc.Commit());
                System.Runtime.InteropServices.ComTypes.STATSTG st; stream.Stat(out st, 1);
                stream.Seek(0, 0, IntPtr.Zero);
                var bytes = new byte[st.cbSize]; stream.Read(bytes, bytes.Length, IntPtr.Zero);
                if (bytes.Length == 0) throw new System.IO.IOException("The codec wrote nothing.");
                return bytes;
            }
            finally
            {
                pin.Free();
                if (bmp != IntPtr.Zero) Marshal.Release(bmp);
                if (bag != IntPtr.Zero) Marshal.Release(bag);
                foreach (var o in new object[] { frame, enc, stream, factoryObj }) if (o != null) try { Marshal.ReleaseComObject(o); } catch { }
            }
        }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        [ComImport, Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICBitmapEncoder
        {
            [PreserveSig] int Initialize(System.Runtime.InteropServices.ComTypes.IStream stream, uint cacheOption);
            void GetContainerFormat(); void GetEncoderInfo(); void SetColorContexts(); void SetPalette(); void SetThumbnail(); void SetPreview();
            [PreserveSig] int CreateNewFrame(out IWICBitmapFrameEncode frame, out IntPtr options);
            [PreserveSig] int Commit();
        }
        [ComImport, Guid("00000105-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICBitmapFrameEncode
        {
            [PreserveSig] int Initialize(IntPtr options);
            [PreserveSig] int SetSize(uint w, uint h);
            [PreserveSig] int SetResolution(double dpiX, double dpiY);
            [PreserveSig] int SetPixelFormat(ref Guid format);
            void SetColorContexts(); void SetPalette(); void SetThumbnail();
            void WritePixels();
            [PreserveSig] int WriteSource(IntPtr source, IntPtr rect);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICImagingFactory
        {
            // the methods Hallow Paint doesn't call are only there to keep the vtable in order
            void CreateDecoderFromFilename(); void CreateDecoderFromStream(); void CreateDecoderFromFileHandle(); void CreateComponentInfo();
            void CreateDecoder();
            [PreserveSig] int CreateEncoder(ref Guid container, IntPtr vendor, out IWICBitmapEncoder encoder);
            void CreatePalette(); void CreateFormatConverter(); void CreateBitmapScaler();
            void CreateBitmapClipper(); void CreateBitmapFlipRotator(); void CreateStream(); void CreateColorContext(); void CreateColorTransformer();
            void CreateBitmap(); void CreateBitmapFromSource(); void CreateBitmapFromSourceRect();
            [PreserveSig] int CreateBitmapFromMemory(uint w, uint h, ref Guid format, uint stride, uint size, IntPtr pixels, out IntPtr bitmap);
            void CreateBitmapFromHBITMAP(); void CreateBitmapFromHICON();
            [PreserveSig] int CreateComponentEnumerator(uint componentTypes, uint options, out IEnumUnknown enumerator);
        }
        [ComImport, Guid("00000100-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumUnknown
        {
            [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint fetched);
            [PreserveSig] int Skip(uint celt);
            [PreserveSig] int Reset();
            void Clone();
        }
        [ComImport, Guid("E87A44C4-B76E-4c47-8B09-298EB12A2714"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICBitmapCodecInfo
        {
            // IWICComponentInfo
            [PreserveSig] int GetComponentType(out uint type);
            [PreserveSig] int GetCLSID(out Guid clsid);
            void GetSigningStatus(); void GetAuthor(); void GetVendorGUID(); void GetVersion(); void GetSpecVersion();
            [PreserveSig] int GetFriendlyName(uint cch, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, out uint actual);
            // IWICBitmapCodecInfo
            [PreserveSig] int GetContainerFormat(out Guid format);
            void GetPixelFormats(); void GetColorManagementVersion(); void GetDeviceManufacturer(); void GetDeviceModels(); void GetMimeTypes();
            [PreserveSig] int GetFileExtensions(uint cch, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder exts, out uint actual);
        }
    }

    // ---- photo details (EXIF / GPS / XMP) carried from the opened file to the saved one, where the format allows
    public static class PhotoMeta
    {
        // the metadata family of a kind of file ("jpg", "tiff", "png"; the others keep nothing)
        public static string Family(string kind)
        {
            // (WebP / HEIC / AVIF are written straight through WIC, without photo details)
            switch (kind) { case "jpg": case "tiff": case "png": return kind; default: return null; }
        }
        // how the details get from a file of one kind into another: "clone" (same format), "jpg-tiff" / "tiff-jpg" (EXIF moved between
        // the two layouts), or null (the new format can't hold them, or there are none)
        public static string Plan(string fromKind, string toKind)
        {
            var a = Family(fromKind); var b = Family(toKind);
            if (a == null || b == null) return null;
            if (a == b) return "clone";
            if (a == "jpg" && b == "tiff") return "jpg-tiff";
            if (a == "tiff" && b == "jpg") return "tiff-jpg";
            return null;
        }
        // TIFF layout tags (strips, sizes, compression...) describe the old file's pixels, not the photo - never copied across
        // (700 = XMP inside a TIFF, copied on its own)
        public static readonly HashSet<int> LayoutTags = new HashSet<int> { 254, 255, 256, 257, 258, 259, 262, 266, 273, 277, 278, 279, 280, 281, 284, 317, 320, 322, 323, 324, 325, 338, 339, 513, 514, 530, 531, 532, 700 };
        // sub-blocks are listed by their pointer tag; written by name
        public static string BlockName(int tag) { return tag == 34665 ? "/exif" : tag == 34853 ? "/gps" : tag == 40965 ? "/interop" : null; }
        public static int TagOf(string query)
        {
            // "/{ushort=271}" -> 271
            var i = query.IndexOf("{ushort=", StringComparison.Ordinal); if (i < 0) return -1;
            var j = query.IndexOf('}', i); int v; return j > i && int.TryParse(query.Substring(i + 8, j - i - 8), out v) ? v : -1;
        }

        // what the open keeps: a frozen copy of the frame's metadata and the kind it came from
        public static BitmapMetadata Read(BitmapFrame f)
        {
            try { var m = f.Metadata as BitmapMetadata; if (m == null) return null; var c = m.Clone(); c.Freeze(); return c; } catch { return null; }
        }

        // the metadata to write for a save into toKind, or null
        public static BitmapMetadata For(BitmapMetadata src, string fromKind, string toKind, int w, int h)
        {
            if (src == null) return null;
            var plan = Plan(fromKind, toKind); if (plan == null) return null;
            try
            {
                BitmapMetadata m;
                if (plan == "clone") m = src.Clone();
                else
                {
                    m = new BitmapMetadata(toKind == "jpg" ? "jpg" : "tiff");
                    if (plan == "jpg-tiff") { Copy(src, "/app1/ifd", m, "/ifd", "/xmp"); Copy(src, "/xmp", m, "/ifd/xmp", null); }
                    else { Copy(src, "/ifd", m, "/app1/ifd", "/xmp"); Copy(src, "/ifd/xmp", m, "/xmp", null); }
                }
                Tidy(m, toKind, w, h);
                return m;
            }
            catch { return null; }
        }
        // copies one block (and everything under it) from one place to another; tags the new file can't take are skipped
        static void Copy(BitmapMetadata src, string from, BitmapMetadata dst, string to, string skipChild)
        {
            object o; try { o = src.GetQuery(from); } catch { return; }
            if (o == null) return;
            var block = o as BitmapMetadata;
            if (block == null) { try { dst.SetQuery(to, o); } catch { } return; }
            List<string> names; try { names = block.ToList(); } catch { return; }
            foreach (var q in names)
            {
                if (skipChild != null && q == skipChild) continue;
                int tag = TagOf(q);
                if (tag >= 0 && LayoutTags.Contains(tag) && (from.EndsWith("/ifd", StringComparison.Ordinal) || from.EndsWith("/{ushort=0}", StringComparison.Ordinal))) continue;
                Copy(src, from + q, dst, to + (BlockName(tag) ?? q), null);
            }
        }
        // what Hallow Paint shows is what gets saved: orientation back to "as stored", the old thumbnail out, sizes updated
        static void Tidy(BitmapMetadata m, string kind, int w, int h)
        {
            string ifd = kind == "jpg" ? "/app1/ifd" : kind == "tiff" ? "/ifd" : null;
            if (ifd == null) return;
            Set(m, ifd + "/{ushort=274}", (ushort)1, true);
            Set(m, ifd + "/exif/{ushort=40962}", (uint)w, true); Set(m, ifd + "/exif/{ushort=40963}", (uint)h, true);
            if (kind == "jpg") try { if (m.ContainsQuery("/app1/thumb")) m.RemoveQuery("/app1/thumb"); } catch { }
        }
        static void Set(BitmapMetadata m, string q, object v, bool onlyIfThere)
        {
            try { if (onlyIfThere && !m.ContainsQuery(q)) return; m.SetQuery(q, v); } catch { }
        }
        // a few readable details (tests, and to check a file kept them)
        public static string Camera(BitmapMetadata m) { try { return m == null ? null : m.CameraModel; } catch { return null; } }
    }
}
