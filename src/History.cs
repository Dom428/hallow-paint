// Hallow Paint - undo / redo. Every step keeps only what it changed: pixel patches (the tiles or rectangle a tool touched, swapped
// back and forth, so one copy serves both undo and redo), layer-structure snapshots (which layers, their settings, the size) and the
// selection before / after. There is no step limit - only a memory cap (Settings: undo memory); past it the oldest steps go first.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowPaint
{
    // pixels of one surface in one rectangle; Swap() exchanges them with what's on the surface now
    public class RectPatch
    {
        public Surface S; public PxRect R; public uint[] D;
        public RectPatch(Surface s, PxRect r, uint[] d) { S = s; R = r; D = d; }
        public static RectPatch Save(Surface s, PxRect r) { r = r.Intersect(s.Bounds); return new RectPatch(s, r, s.CopyRect(r)); }
        public void Swap()
        {
            var now = S.CopyRect(R); S.PutRect(R, D); D = now;
        }
        public long Bytes { get { return (long)D.Length * 4 + 48; } }
    }

    public class UndoEntry
    {
        public string Name;
        public List<RectPatch> Patches = new List<RectPatch>();
        public DocState Before, After;
        public bool HasSel; public Selection SelBefore, SelAfter;
        public PxRect Dirty;   // what to redraw (empty = everything)
        public long Bytes
        {
            get
            {
                long b = 200;
                foreach (var p in Patches) b += p.Bytes;
                if (Before != null && After != null)
                {
                    // surfaces only one side holds (a resize keeps the old full-size layers alive)
                    var a = new HashSet<Surface>(After.Layers.Select(l => l.S));
                    foreach (var l in Before.Layers) if (!a.Contains(l.S)) b += l.S.Bytes;
                    var bs = new HashSet<Surface>(Before.Layers.Select(l => l.S));
                    foreach (var l in After.Layers) if (!bs.Contains(l.S)) b += l.S.Bytes;
                }
                if (HasSel) { if (SelBefore != null) b += SelBefore.Bytes; if (SelAfter != null && SelAfter != SelBefore) b += SelAfter.Bytes; }
                return b;
            }
        }
    }

    public class History
    {
        readonly Document doc;
        readonly List<UndoEntry> done = new List<UndoEntry>();     // oldest first
        readonly List<UndoEntry> undone = new List<UndoEntry>();   // the next redo last
        UndoEntry savedAt; bool savedKnown = true;                  // the step the file on disk matches (null = the start)
        public static long DefaultCap = 2L * 1024 * 1024 * 1024;
        public long Cap = DefaultCap;
        long bytes;
        public int Dropped;   // steps forgotten because of the memory cap
        public event Action Changed;
        public History(Document d) { doc = d; }

        public int UndoCount { get { return done.Count; } }
        public int RedoCount { get { return undone.Count; } }
        public long Bytes { get { return bytes; } }
        public string UndoName { get { return done.Count == 0 ? null : done[done.Count - 1].Name; } }
        public string RedoName { get { return undone.Count == 0 ? null : undone[undone.Count - 1].Name; } }
        public bool Dirty { get { return !savedKnown || (done.Count == 0 ? savedAt != null : done[done.Count - 1] != savedAt); } }
        public void MarkSaved() { savedAt = done.Count == 0 ? null : done[done.Count - 1]; savedKnown = true; Fire(); }
        public void MarkDirty() { savedKnown = false; Fire(); }

        public void Push(UndoEntry e)
        {
            if (e == null) return;
            foreach (var u in undone) bytes -= u.Bytes;
            if (undone.Contains(savedAt)) savedKnown = false;
            undone.Clear();
            done.Add(e); bytes += e.Bytes;
            Trim();
            Fire();
        }
        void Trim()
        {
            while (bytes > Cap && done.Count > 1)
            {
                var old = done[0]; done.RemoveAt(0); bytes -= old.Bytes; Dropped++;
                if (old == savedAt || savedAt == null) savedKnown = false;   // the saved state can't be reached by undo any more
            }
        }
        public void SetCap(long cap) { Cap = Math.Max(16L * 1024 * 1024, cap); Trim(); Fire(); }
        void Fire() { var h = Changed; if (h != null) h(); }

        public bool Undo()
        {
            if (done.Count == 0) return false;
            var e = done[done.Count - 1]; done.RemoveAt(done.Count - 1);
            for (int i = e.Patches.Count - 1; i >= 0; i--) e.Patches[i].Swap();
            if (e.Before != null) doc.Restore(e.Before);
            if (e.HasSel) doc.Sel = e.SelBefore;
            undone.Add(e);
            Apply(e); return true;
        }
        public bool Redo()
        {
            if (undone.Count == 0) return false;
            var e = undone[undone.Count - 1]; undone.RemoveAt(undone.Count - 1);
            foreach (var p in e.Patches) p.Swap();
            if (e.After != null) doc.Restore(e.After);
            if (e.HasSel) doc.Sel = e.SelAfter;
            done.Add(e);
            Apply(e); return true;
        }
        void Apply(UndoEntry e)
        {
            if (e.Before != null || e.Patches.Count == 0) doc.TouchAll();
            else { var r = new PxRect(); foreach (var p in e.Patches) r = r.Union(p.R); doc.Touch(r); }
            doc.FireStructure(); Fire();
        }
        public void Clear() { done.Clear(); undone.Clear(); bytes = 0; savedAt = null; savedKnown = true; Fire(); }
    }

    // the tiles of a surface a tool is about to change, copied the first time each is touched (64 x 64 px each). Gives the tool the
    // untouched pixels while it works (so a soft brush doesn't build up within one stroke) and becomes the undo patch afterwards.
    public class TileBackup
    {
        public const int T = 64;
        public readonly Surface S;
        readonly int tw, th;
        readonly uint[][] tiles;
        public PxRect Touched;
        public int Count;
        public TileBackup(Surface s) { S = s; tw = (s.W + T - 1) / T; th = (s.H + T - 1) / T; tiles = new uint[tw * th][]; }
        public void Ensure(PxRect r)
        {
            r = r.Intersect(S.Bounds); if (r.IsEmpty) return;
            Touched = Touched.Union(r);
            for (int ty = r.Y / T; ty <= (r.Bottom - 1) / T; ty++)
                for (int tx = r.X / T; tx <= (r.Right - 1) / T; tx++)
                {
                    int k = ty * tw + tx; if (tiles[k] != null) continue;
                    var t = new uint[T * T]; int x0 = tx * T, y0 = ty * T, w = Math.Min(T, S.W - x0), h = Math.Min(T, S.H - y0);
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(S.P, ((y0 + y) * S.W + x0) * 4, t, y * T * 4, w * 4);
                    tiles[k] = t; Count++;
                }
        }
        public bool Has(int x, int y) { return tiles[(y / T) * tw + x / T] != null; }
        // the pixel before the tool started
        public uint Orig(int x, int y)
        {
            var t = tiles[(y / T) * tw + x / T];
            return t == null ? S.P[y * S.W + x] : t[(y % T) * T + (x % T)];
        }
        // puts every backed-up tile back (a live preview starting over)
        public void RestoreAll()
        {
            for (int k = 0; k < tiles.Length; k++)
            {
                var t = tiles[k]; if (t == null) continue;
                int x0 = (k % tw) * T, y0 = (k / tw) * T, w = Math.Min(T, S.W - x0), h = Math.Min(T, S.H - y0);
                for (int y = 0; y < h; y++) Buffer.BlockCopy(t, y * T * 4, S.P, ((y0 + y) * S.W + x0) * 4, w * 4);
            }
        }
        public void ForEachTile(Action<PxRect> a)
        {
            for (int k = 0; k < tiles.Length; k++) if (tiles[k] != null) { int x0 = (k % tw) * T, y0 = (k / tw) * T; a(new PxRect(x0, y0, Math.Min(T, S.W - x0), Math.Min(T, S.H - y0))); }
        }
        // the undo patches: one per tile, holding the pixels from before
        public List<RectPatch> ToPatches()
        {
            var list = new List<RectPatch>();
            for (int k = 0; k < tiles.Length; k++)
            {
                var t = tiles[k]; if (t == null) continue;
                int x0 = (k % tw) * T, y0 = (k / tw) * T, w = Math.Min(T, S.W - x0), h = Math.Min(T, S.H - y0);
                var d = new uint[w * h];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(t, y * T * 4, d, y * w * 4, w * 4);
                list.Add(new RectPatch(S, new PxRect(x0, y0, w, h), d));
            }
            return list;
        }
        // tiles that didn't actually change are left out of the patch list
        public List<RectPatch> ChangedPatches()
        {
            var list = ToPatches();
            list.RemoveAll(p =>
            {
                for (int y = 0; y < p.R.H; y++) { int row = (p.R.Y + y) * S.W + p.R.X; for (int x = 0; x < p.R.W; x++) if (S.P[row + x] != p.D[y * p.R.W + x]) return false; }
                return true;
            });
            return list;
        }
    }
}
