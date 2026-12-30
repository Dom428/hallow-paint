// Hallow Paint - undo / redo. Every step keeps only what it changed: pixel patches (the tiles or rectangle a tool touched, swapped
// back and forth, so one copy serves both undo and redo), layer-structure snapshots (which layers, their settings, the size) and the
// selection before / after. There is no step limit - only a memory cap (Settings: undo memory); past it the oldest steps go first.
// v1.2: the history panel can jump to any step (GoTo), nudges in a row merge into one step, and Edit > Fade (FadeOp) mixes the
// last pixel step back towards the picture before it.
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
                    var a = Surfaces(After); var bs = Surfaces(Before);
                    foreach (var s in bs) if (!a.Contains(s)) b += s.Bytes;
                    foreach (var s in a) if (!bs.Contains(s)) b += s.Bytes;
                }
                if (HasSel) { if (SelBefore != null) b += SelBefore.Bytes; if (SelAfter != null && SelAfter != SelBefore) b += SelAfter.Bytes; }
                return b;
            }
        }
        static HashSet<Surface> Surfaces(DocState d) { var h = new HashSet<Surface>(); foreach (var l in d.Layers) { h.Add(l.S); if (l.Mask != null) h.Add(l.Mask); } return h; }   // v1.7: masks too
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
            // v1.5: a pixel step on a text layer turns it into plain pixels first (its own step, so undo gives the editable text back)
            if (e.Before == null && e.Patches.Count > 0)
            {
                var hit = doc.Layers.Where(l => l.Text != null && e.Patches.Any(p => p.S == l.S)).ToList();
                if (hit.Count > 0)
                {
                    var before = doc.Capture(); foreach (var l in hit) l.Text = null;
                    PushOne(new UndoEntry { Name = "Text to pixels", Before = before, After = doc.Capture() });
                    doc.FireStructure();
                }
            }
            PushOne(e);
        }
        void PushOne(UndoEntry e)
        {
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
            var e = UndoOne(); Apply(e); return true;
        }
        public bool Redo()
        {
            if (undone.Count == 0) return false;
            var e = RedoOne(); Apply(e); return true;
        }
        UndoEntry UndoOne()
        {
            var e = done[done.Count - 1]; done.RemoveAt(done.Count - 1);
            for (int i = e.Patches.Count - 1; i >= 0; i--) e.Patches[i].Swap();
            if (e.Before != null) doc.Restore(e.Before);
            if (e.HasSel) doc.Sel = e.SelBefore;
            undone.Add(e); return e;
        }
        UndoEntry RedoOne()
        {
            var e = undone[undone.Count - 1]; undone.RemoveAt(undone.Count - 1);
            foreach (var p in e.Patches) p.Swap();
            if (e.After != null) doc.Restore(e.After);
            if (e.HasSel) doc.Sel = e.SelAfter;
            done.Add(e); return e;
        }
        void Apply(UndoEntry e)
        {
            if (e.Before != null || e.Patches.Count == 0) doc.TouchAll();
            else doc.Touch(PatchArea(e));
            doc.FireStructure(); Fire();
        }
        static PxRect PatchArea(UndoEntry e) { var r = new PxRect(); foreach (var p in e.Patches) r = r.Union(p.R); return r; }

        // ---- v1.2: the history panel. Steps in order: the ones done (oldest first), then the ones undone (the next redo first).
        public int Position { get { return done.Count; } }
        public int Total { get { return done.Count + undone.Count; } }
        public UndoEntry Step(int i) { return i < done.Count ? done[i] : undone[undone.Count - 1 - (i - done.Count)]; }
        public UndoEntry LastDone { get { return done.Count == 0 ? null : done[done.Count - 1]; } }
        // undo / redo until `position` steps are done (0 = the picture as it started); one redraw at the end
        public void GoTo(int position)
        {
            position = Math.Max(0, Math.Min(Total, position));
            if (position == done.Count) return;
            bool all = false; var r = new PxRect();
            while (done.Count > position) { var e = UndoOne(); if (e.Before != null || e.Patches.Count == 0) all = true; else r = r.Union(PatchArea(e)); }
            while (done.Count < position) { var e = RedoOne(); if (e.Before != null || e.Patches.Count == 0) all = true; else r = r.Union(PatchArea(e)); }
            if (all) doc.TouchAll(); else doc.Touch(r);
            doc.FireStructure(); Fire();
        }
        // the last two steps become one (arrow-key nudges in a row are one step); only pixel / selection steps
        public UndoEntry MergeLastTwo(string name)
        {
            if (done.Count < 2) return null;
            var a = done[done.Count - 2]; var b = done[done.Count - 1];
            if (a == savedAt) return null;
            // v1.5: two layer-structure steps (text nudges) become one: the first one's before, the last one's after
            if (a.Before != null && b.Before != null && a.Patches.Count == 0 && b.Patches.Count == 0 && !a.HasSel && !b.HasSel)
            {
                var sm = new UndoEntry { Name = name ?? b.Name, Before = a.Before, After = b.After };
                bytes -= a.Bytes + b.Bytes; done.RemoveRange(done.Count - 2, 2); done.Add(sm); bytes += sm.Bytes;
                if (savedAt == b) savedAt = sm;
                Fire(); return sm;
            }
            if (a.Before != null || b.Before != null) return null;
            var m = new UndoEntry { Name = name ?? b.Name, Dirty = a.Dirty.Union(b.Dirty) };
            m.Patches.AddRange(a.Patches); m.Patches.AddRange(b.Patches);
            m.HasSel = a.HasSel || b.HasSel; m.SelBefore = a.HasSel ? a.SelBefore : b.SelBefore; m.SelAfter = b.HasSel ? b.SelAfter : a.SelAfter;
            bytes -= a.Bytes + b.Bytes;
            done.RemoveRange(done.Count - 2, 2); done.Add(m); bytes += m.Bytes;
            if (savedAt == b) savedAt = m;
            Fire(); return m;
        }
        public void Clear() { done.Clear(); undone.Clear(); bytes = 0; savedAt = null; savedKnown = true; Fire(); }
    }

    // v1.2: Edit > Fade - the last pixel step mixed back towards the picture before it (opacity 0..1), as a step of its own.
    // Preview() can run many times (the dialog's live preview); Cancel() puts the step's result back.
    public class FadeOp
    {
        readonly Document doc; readonly UndoEntry last;
        readonly List<RectPatch> rects = new List<RectPatch>();   // one per area the step changed
        readonly List<uint[]> before = new List<uint[]>(), after = new List<uint[]>();
        PxRect area; bool finished;
        public static bool CanFade(Document d) { var e = d.History.LastDone; return e != null && e.Before == null && e.Patches.Count > 0; }
        public string StepName { get { return last.Name; } }
        public FadeOp(Document d)
        {
            doc = d; last = d.History.LastDone;
            if (!CanFade(d)) throw new InvalidOperationException("The last step can't be faded.");
            var seen = new HashSet<string>();
            foreach (var p in last.Patches)
            {
                var key = p.S.GetHashCode() + ":" + p.R; if (!seen.Add(key)) continue;
                rects.Add(new RectPatch(p.S, p.R, null)); area = area.Union(p.R);
            }
            foreach (var r in rects) after.Add(r.S.CopyRect(r.R));
            // the "before" pixels: swap the step out, copy, swap it back (exact even when its patches overlap)
            for (int i = last.Patches.Count - 1; i >= 0; i--) last.Patches[i].Swap();
            foreach (var r in rects) before.Add(r.S.CopyRect(r.R));
            foreach (var p in last.Patches) p.Swap();
        }
        public void Preview(double opacity)
        {
            int t = (int)Math.Round(Math.Max(0, Math.Min(1, opacity)) * 255);
            for (int k = 0; k < rects.Count; k++)
            {
                var r = rects[k]; var b = before[k]; var a = after[k]; var o = new uint[a.Length];
                for (int i = 0; i < o.Length; i++) o[i] = Px.Lerp(b[i], a[i], t);
                r.S.PutRect(r.R, o);
            }
            doc.Touch(area);
        }
        public UndoEntry Commit(double opacity)
        {
            if (finished) return null;
            if (opacity >= 0.999) { Cancel(); return null; }
            finished = true;
            Preview(opacity);
            var e = new UndoEntry { Name = "Fade " + last.Name.ToLowerInvariant(), Dirty = area };
            for (int k = 0; k < rects.Count; k++) e.Patches.Add(new RectPatch(rects[k].S, rects[k].R, (uint[])after[k].Clone()));
            doc.History.Push(e); doc.Touch(area); return e;
        }
        public void Cancel()
        {
            if (finished) return; finished = true;
            for (int k = 0; k < rects.Count; k++) rects[k].S.PutRect(rects[k].R, after[k]);
            doc.Touch(area);
        }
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
