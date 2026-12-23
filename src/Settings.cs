// Hallow Paint settings: %APPDATA%\HallowPaint\settings.json (look, tool sizes, colours, recent files), status.json (counts only),
// crashes\, recovery\ (unsaved pictures kept when Hallow Paint is asked to quit). Nothing here is ever sent anywhere.
// Developer tests: HALLOW_PAINT_TESTDIR = the data folder; then no update check, its own pipe and mutex, a fake clipboard, and file
// reads / writes refuse any path outside the test folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowPaint
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_PAINT_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowPaint"); } }
        public static string Recovery { get { return Path.Combine(Dir, "recovery"); } }
        public static bool InTestDir(string path)
        {
            if (!TestMode || string.IsNullOrEmpty(path)) return false;
            try
            {
                var t = Path.GetFullPath(TestDir).TrimEnd('\\') + "\\"; var p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
                return p.StartsWith(t, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        [StructLayout(LayoutKind.Sequential)] class MemStatus { public uint Length = 64; public uint Load; public ulong Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, Ext; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemStatus m);
        public static long PhysicalMemory { get { try { var m = new MemStatus(); if (GlobalMemoryStatusEx(m)) return (long)m.Total; } catch { } return 8L << 30; } }
    }

    [DataContract]
    public class PaintSettings
    {
        [DataMember] public string Look = "follow";
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public List<string> Recent = new List<string>();
        [DataMember] public List<string> RecentColors = new List<string>();
        [DataMember] public string Primary = "#000000", Secondary = "#FFFFFF";
        [DataMember] public double BrushSize = 20, Hardness = 75, Opacity = 100, ShapeWidth = 4;
        [DataMember] public bool Antialias = true, PressureSize = true, PressureOpacity;
        [DataMember] public double Tolerance = 30;
        [DataMember] public bool Contiguous = true, SampleImage;
        [DataMember] public int BlurStrength = 6, PixelBlock = 12;
        [DataMember] public string ShapeStyle = "outline";
        [DataMember] public string Font = "Segoe UI";
        [DataMember] public double FontSize = 36;
        [DataMember] public bool Bold, Italic;
        [DataMember] public bool Rulers, PixelGrid = true;
        [DataMember] public int UndoMemoryMB;   // 0 = automatic (a quarter of the PC's memory, 512 MB to 4 GB)
        [DataMember] public int JpegQuality = 92;
        [DataMember] public string LastUpdateCheck;
        [DataMember] public double WinW = 1360, WinH = 860;
        [DataMember] public bool WinMax;
        [DataMember] public string Tool = "brush";
        // v1.2 (older settings files don't have these - the defaults below apply)
        [DataMember] public double BrushSpacing = 15, BrushScatter;          // % of the brush diameter
        [DataMember] public double SelFeather; [DataMember] public bool SelSmooth = true;
        [DataMember] public string GradientType = "linear", GradientColors = "secondary";
        [DataMember] public double GradientOpacity = 100;
        [DataMember] public double SmudgeStrength = 50, RecolorTolerance = 30;
        [DataMember] public string RecolorSample = "start";
        [DataMember] public string SideTab = "layers";
        // v1.4
        [DataMember] public bool KeepMetadata = true;          // photo details (EXIF / GPS / XMP) go into saved files where the format allows
        [DataMember] public string PrintSize = "fit";           // fit (to the page) / actual (the picture's own size)
        // v1.5
        public const string DefaultStops = "0:#FF1E3A8A;0.5:#FFF590B8;1:#FFFFE45C";
        [DataMember] public string GradientStops = DefaultStops;   // the custom gradient's stops (position:#AARRGGBB;...)
        [DataMember] public string TextAlign = "left";

        [OnDeserializing] void Defaults(StreamingContext c)
        {
            Look = "follow"; UseHallowAccent = true; Recent = new List<string>(); RecentColors = new List<string>(); Primary = "#000000"; Secondary = "#FFFFFF";
            BrushSize = 20; Hardness = 75; Opacity = 100; ShapeWidth = 4; Antialias = true; PressureSize = true; Tolerance = 30; Contiguous = true;
            BlurStrength = 6; PixelBlock = 12; ShapeStyle = "outline"; Font = "Segoe UI"; FontSize = 36; PixelGrid = true; JpegQuality = 92; WinW = 1360; WinH = 860; Tool = "brush";
            BrushSpacing = 15; BrushScatter = 0; SelFeather = 0; SelSmooth = true; GradientType = "linear"; GradientColors = "secondary"; GradientOpacity = 100;
            SmudgeStrength = 50; RecolorTolerance = 30; RecolorSample = "start"; SideTab = "layers";
            KeepMetadata = true; PrintSize = "fit"; GradientStops = DefaultStops; TextAlign = "left";
        }
        public static bool Frozen;   // --snap: never written
        public static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static PaintSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath)) { var s = (PaintSettings)new DataContractJsonSerializer(typeof(PaintSettings)).ReadObject(f); s.Fix(); return s; }
            }
            catch { }
            var d = new PaintSettings(); d.Fix(); return d;
        }
        public void Fix()
        {
            if (Recent == null) Recent = new List<string>(); if (RecentColors == null) RecentColors = new List<string>();
            Recent = Recent.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();
            uint c; RecentColors = RecentColors.Where(r => Px.TryHex(r, out c)).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();
            if (!Px.TryHex(Primary, out c)) Primary = "#000000"; if (!Px.TryHex(Secondary, out c)) Secondary = "#FFFFFF";
            BrushSize = Math.Max(1, Math.Min(1000, BrushSize)); Hardness = Math.Max(0, Math.Min(100, Hardness)); Opacity = Math.Max(1, Math.Min(100, Opacity));
            ShapeWidth = Math.Max(1, Math.Min(200, ShapeWidth)); Tolerance = Math.Max(0, Math.Min(100, Tolerance));
            BlurStrength = Math.Max(1, Math.Min(50, BlurStrength)); PixelBlock = Math.Max(2, Math.Min(200, PixelBlock));
            FontSize = Math.Max(4, Math.Min(1000, FontSize)); if (string.IsNullOrWhiteSpace(Font)) Font = "Segoe UI";
            JpegQuality = Math.Max(10, Math.Min(100, JpegQuality)); UndoMemoryMB = Math.Max(0, Math.Min(64 * 1024, UndoMemoryMB));
            Look = HallowPaint.Look.Normalize(Look);
            BrushSpacing = Math.Max(1, Math.Min(200, BrushSpacing)); BrushScatter = Math.Max(0, Math.Min(200, BrushScatter)); SelFeather = Math.Max(0, Math.Min(250, SelFeather));
            if (GradientType != "radial") GradientType = "linear"; if (GradientColors != "transparent" && GradientColors != "custom") GradientColors = "secondary";
            if (Gradients.Parse(GradientStops) == null) GradientStops = DefaultStops; TextAlign = TextInfo.AlignName(TextInfo.ParseAlign(TextAlign));
            GradientOpacity = Math.Max(1, Math.Min(100, GradientOpacity)); SmudgeStrength = Math.Max(1, Math.Min(100, SmudgeStrength)); RecolorTolerance = Math.Max(0, Math.Min(100, RecolorTolerance));
            if (RecolorSample != "secondary") RecolorSample = "start"; if (SideTab != "history") SideTab = "layers";
            if (PrintSize != "actual") PrintSize = "fit";
            if (WinW < 600 || WinW > 10000) WinW = 1360; if (WinH < 400 || WinH > 10000) WinH = 860;
        }
        public long UndoCapBytes
        {
            get
            {
                if (UndoMemoryMB > 0) return UndoMemoryMB * 1024L * 1024;
                return Math.Max(512L << 20, Math.Min(4L << 30, Paths.PhysicalMemory / 4));
            }
        }
        public void AddRecent(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            Recent.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase)); Recent.Insert(0, path);
            if (Recent.Count > 12) Recent.RemoveRange(12, Recent.Count - 12);
        }
        public void AddRecentColor(uint c)
        {
            var h = Px.Hex(c); RecentColors.RemoveAll(r => string.Equals(r, h, StringComparison.OrdinalIgnoreCase)); RecentColors.Insert(0, h);
            if (RecentColors.Count > 12) RecentColors.RemoveRange(12, RecentColors.Count - 12);
        }
        public void Save()
        {
            if (Frozen) return;
            try
            {
                Directory.CreateDirectory(Paths.Dir);
                var tmp = FilePath + ".tmp";
                using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(PaintSettings)).WriteObject(f, this);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch { }
        }
    }
}
