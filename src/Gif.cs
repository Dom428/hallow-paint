// Hallow Paint 1.5 - animated GIFs. Opening one with several frames gives one layer per frame (bottom = the first frame), each the
// whole picture as it looks at that frame (the GIF's own offsets and "dispose" rules are followed), with the frame's delay kept on the
// layer. Saving a picture with Layers > Animation on writes every visible layer as a frame (bottom first) with its delay, looping
// forever. Windows' GIF encoder makes the frames (palette, transparency); it doesn't write delays or the loop, so the finished bytes
// are walked block by block and each frame's timing block is filled in (Rewrite - pure, tested on made-up files).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPaint
{
    public static class GifAnim
    {
        public const int MaxFrames = 500;
        public const long MaxBytes = 1536L * 1024 * 1024;   // frames are whole pictures: past this an animation opens as its first frame

        // the frames of an animated GIF as layers; null when it has one frame (or is too big - the caller opens the first frame)
        public static Document Open(Stream f)
        {
            var dec = new GifBitmapDecoder(f, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            int n = dec.Frames.Count; if (n < 2) return null;
            int W = 0, H = 0;
            try { var m = dec.Metadata; W = Convert.ToInt32(m.GetQuery("/logscrdesc/Width")); H = Convert.ToInt32(m.GetQuery("/logscrdesc/Height")); } catch { }
            var info = new List<int[]>();   // left, top, delay ms, disposal
            foreach (var fr in dec.Frames)
            {
                int left = 0, top = 0, delay = 0, disp = 0;
                var md = fr.Metadata as BitmapMetadata;
                if (md != null)
                {
                    left = Q(md, "/imgdesc/Left"); top = Q(md, "/imgdesc/Top"); delay = Q(md, "/grctlext/Delay") * 10; disp = Q(md, "/grctlext/Disposal");
                }
                info.Add(new[] { left, top, delay, disp });
                W = Math.Max(W, left + fr.PixelWidth); H = Math.Max(H, top + fr.PixelHeight);
            }
            if (W < 1 || H < 1 || W > Surface.MaxSide || H > Surface.MaxSide) return null;
            n = Math.Min(n, MaxFrames);
            if ((long)W * H * 4 * n > MaxBytes) return null;
            var d = new Document(W, H);
            var canvas = new uint[W * H];
            for (int k = 0; k < n; k++)
            {
                var fr = dec.Frames[k]; var px = ImageIO.FromBitmap(fr); int left = info[k][0], top = info[k][1], disp = info[k][3];
                var saved = disp == 3 ? (uint[])canvas.Clone() : null;
                for (int y = 0; y < px.H; y++)
                {
                    int ty = top + y; if (ty < 0 || ty >= H) continue;
                    for (int x = 0; x < px.W; x++)
                    {
                        int tx = left + x; if (tx < 0 || tx >= W) continue;
                        uint c = px.P[y * px.W + x]; if ((c >> 24) == 0) continue;
                        canvas[ty * W + tx] = (c >> 24) == 255 ? c : Px.Over(canvas[ty * W + tx], c, 255, BlendMode.Normal);
                    }
                }
                var s = new Surface(W, H); Buffer.BlockCopy(canvas, 0, s.P, 0, canvas.Length * 4);
                int delay = info[k][2] <= 10 ? Layer.DefaultDelay : info[k][2];   // 0 / 1 means "as fast as you like": browsers show 100 ms
                d.Layers.Add(new Layer("Frame " + (k + 1), s) { Delay = delay });
                // what's left for the next frame
                if (disp == 2) { for (int y = Math.Max(0, top); y < Math.Min(H, top + px.H); y++) for (int x = Math.Max(0, left); x < Math.Min(W, left + px.W); x++) canvas[y * W + x] = 0; }
                else if (disp == 3) canvas = saved;
            }
            d.Animated = true; d.Active = 0;
            d.RecomposeAll();
            return d;
        }
        static int Q(BitmapMetadata m, string q) { try { var v = m.GetQuery(q); return v == null ? 0 : Convert.ToInt32(v); } catch { return 0; } }

        // the frames a picture saves as: every visible layer, bottom first, with its opacity (blend modes don't apply between frames)
        public static List<Layer> FrameLayers(Document d) { return d.Layers.Where(l => l.Visible && l.Opacity > 0).ToList(); }
        public static void Write(Document d, Stream f)
        {
            var frames = FrameLayers(d);
            if (frames.Count == 0) throw new InvalidOperationException("Every layer is hidden - show the layers that should be frames.");
            var enc = new GifBitmapEncoder();
            foreach (var l in frames)
            {
                var s = Masks.Seen(l);   // v1.7: with its mask
                if (l.Opacity < 255) { if (s == l.S) s = s.Clone(); for (int i = 0; i < s.P.Length; i++) s.P[i] = Px.WithAlpha(s.P[i], Px.Div255(Px.A(s.P[i]) * l.Opacity)); }
                enc.Frames.Add(BitmapFrame.Create(ImageIO.ToBitmap(s)));
            }
            byte[] bytes; using (var ms = new MemoryStream()) { enc.Save(ms); bytes = ms.ToArray(); }
            bytes = Rewrite(bytes, frames.Select(l => l.Delay).ToList(), 0);
            f.Write(bytes, 0, bytes.Length);
        }

        // ---- the GIF's blocks: header, screen, colours, then extensions / images until the trailer
        // each frame gets a timing block (delay in ms, rounded to GIF's 1/100 s; "restore to background" so frames don't pile up) and
        // the file gets the loop block (loops: 0 = forever). Transparency already set by the encoder is kept.
        public static byte[] Rewrite(byte[] gif, IList<int> delaysMs, int loops)
        {
            if (gif == null || gif.Length < 13 || gif[0] != 'G' || gif[1] != 'I' || gif[2] != 'F') throw new InvalidDataException("Not a GIF.");
            var o = new MemoryStream();
            int p = 13; byte packed = gif[10];
            if ((packed & 0x80) != 0) p += 3 * (1 << ((packed & 7) + 1));
            o.Write(gif, 0, p);
            // NETSCAPE2.0 loop block
            o.Write(new byte[] { 0x21, 0xFF, 0x0B }, 0, 3); var app = System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"); o.Write(app, 0, app.Length);
            o.Write(new byte[] { 0x03, 0x01, (byte)(loops & 255), (byte)((loops >> 8) & 255), 0x00 }, 0, 5);
            int frame = 0; byte[] gce = null;
            while (p < gif.Length)
            {
                byte b = gif[p];
                if (b == 0x3B) { o.WriteByte(0x3B); break; }
                if (b == 0x21)
                {
                    byte label = gif[p + 1]; int start = p; p += 2; p = SkipSubBlocks(gif, p);
                    if (label == 0xF9) { gce = new byte[p - start]; Array.Copy(gif, start, gce, 0, gce.Length); continue; }   // written with its image
                    if (label == 0xFF && start + 14 <= gif.Length && System.Text.Encoding.ASCII.GetString(gif, start + 3, 11) == "NETSCAPE2.0") continue;   // ours replaces it
                    o.Write(gif, start, p - start); continue;
                }
                if (b == 0x2C)
                {
                    int start = p; byte ip = gif[p + 9]; p += 10;
                    if ((ip & 0x80) != 0) p += 3 * (1 << ((ip & 7) + 1));
                    p += 1; p = SkipSubBlocks(gif, p);   // the LZW code size, then the data
                    int ms = frame < delaysMs.Count ? delaysMs[frame] : Layer.DefaultDelay;
                    int cs = Math.Max(1, Math.Min(65535, (int)Math.Round(ms / 10.0)));
                    bool transp = gce != null && gce.Length >= 8 && (gce[3] & 1) != 0; byte tIndex = transp ? gce[6] : (byte)0;
                    o.Write(new byte[] { 0x21, 0xF9, 0x04, (byte)((2 << 2) | (transp ? 1 : 0)), (byte)(cs & 255), (byte)(cs >> 8), tIndex, 0x00 }, 0, 8);
                    o.Write(gif, start, p - start);
                    gce = null; frame++; continue;
                }
                throw new InvalidDataException("The GIF has a block Hallow Paint doesn't know.");
            }
            if (o.Length == 0 || o.GetBuffer()[o.Length - 1] != 0x3B) o.WriteByte(0x3B);
            return o.ToArray();
        }
        static int SkipSubBlocks(byte[] g, int p)
        {
            while (p < g.Length) { int n = g[p]; p += 1; if (n == 0) return p; p += n; }
            throw new InvalidDataException("The GIF ends early.");
        }

        // what a GIF file holds (tests): frame count, each frame's delay (ms) and disposal, and the loop count (-1 = none)
        public class Info { public int Frames, Loops = -1; public List<int> Delays = new List<int>(), Disposals = new List<int>(); }
        public static Info Read(byte[] gif)
        {
            var r = new Info(); int p = 13; byte packed = gif[10];
            if ((packed & 0x80) != 0) p += 3 * (1 << ((packed & 7) + 1));
            int pendingDelay = -1, pendingDisp = 0;
            while (p < gif.Length)
            {
                byte b = gif[p];
                if (b == 0x3B) break;
                if (b == 0x21)
                {
                    byte label = gif[p + 1];
                    if (label == 0xF9) { pendingDisp = (gif[p + 3] >> 2) & 7; pendingDelay = (gif[p + 4] | (gif[p + 5] << 8)) * 10; }
                    if (label == 0xFF && System.Text.Encoding.ASCII.GetString(gif, p + 3, 11) == "NETSCAPE2.0") r.Loops = gif[p + 16] | (gif[p + 17] << 8);
                    p = SkipSubBlocks(gif, p + 2); continue;
                }
                if (b == 0x2C)
                {
                    byte ip = gif[p + 9]; p += 10; if ((ip & 0x80) != 0) p += 3 * (1 << ((ip & 7) + 1));
                    p = SkipSubBlocks(gif, p + 1);
                    r.Frames++; r.Delays.Add(pendingDelay); r.Disposals.Add(pendingDisp); pendingDelay = -1; pendingDisp = 0; continue;
                }
                break;
            }
            return r;
        }
    }
}
