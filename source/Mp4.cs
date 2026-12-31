using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Lecture minimale d'un MP4 et écriture d'un MP4 avec la structure observée :
//   ftyp | free (ancien index) | free vide | mdat | moov
//   pistes : video (id1), audio normale (id3), audio "PCE" (id2) partageant les mêmes données.
class Track
{
    public string Handler;
    public uint Id, Timescale;
    public long[] Offsets; public int[] Sizes;
    public List<int> Sync = new List<int>();
    public byte[] AvcC, Asc;
    public int Width, Height;
    public uint FrameDelta;
    public double Start;   // amorce à ignorer au début de la piste (secondes)
}

static class Mp4Reader
{
    static uint U32(byte[] b, long p) { return (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]); }
    static ulong U64(byte[] b, long p) { return ((ulong)U32(b, p) << 32) | U32(b, p + 4); }
    static string Name(byte[] b, long p) { return Encoding.ASCII.GetString(b, (int)p, 4); }

    static byte[] LoadMoov(string path)
    {
        using (var f = File.OpenRead(path))
        {
            var h = new byte[16]; long pos = 0;
            while (pos + 8 <= f.Length)
            {
                f.Position = pos; f.Read(h, 0, 16);
                long size = U32(h, 0); int head = 8;
                if (size == 1) { size = (long)U64(h, 8); head = 16; }
                if (size == 0) size = f.Length - pos;
                if (size < head) break;
                if (Name(h, 4) == "moov")
                {
                    var m = new byte[size - head]; f.Position = pos + head;
                    int n = 0; while (n < m.Length) { int k = f.Read(m, n, m.Length - n); if (k <= 0) break; n += k; }
                    return m;
                }
                pos += size;
            }
        }
        throw new Exception("Index vidéo introuvable dans le fichier intermédiaire.");
    }

    // Retourne [début du contenu, fin] ou null
    static int[] Find(byte[] b, int a, int e, params string[] path)
    {
        foreach (var name in path)
        {
            bool ok = false;
            while (a + 8 <= e)
            {
                int s = (int)U32(b, a); if (s < 8) return null;
                if (Name(b, a + 4) == name) { e = a + s; a += 8; ok = true; break; }
                a += s;
            }
            if (!ok) return null;
        }
        return new[] { a, e };
    }

    public static List<Track> Read(string path)
    {
        var m = LoadMoov(path); var list = new List<Track>();
        int p = 0;
        while (p + 8 <= m.Length)
        {
            int s = (int)U32(m, p); if (s < 8) break;
            if (Name(m, p + 4) == "trak") { var t = ReadTrack(m, p + 8, p + s); if (t != null) list.Add(t); }
            p += s;
        }
        return list;
    }

    static Track ReadTrack(byte[] m, int a, int e)
    {
        var t = new Track();
        var tk = Find(m, a, e, "tkhd"); t.Id = U32(m, tk[0] + (m[tk[0]] == 1 ? 20 : 12));
        var md = Find(m, a, e, "mdia", "mdhd"); t.Timescale = U32(m, md[0] + (m[md[0]] == 1 ? 20 : 12));
        var el = Find(m, a, e, "edts", "elst");
        if (el != null && U32(m, el[0] + 4) > 0) { long st0 = m[el[0]] == 1 ? (long)U64(m, el[0] + 16) : (int)U32(m, el[0] + 12); if (st0 > 0) t.Start = st0 / (double)t.Timescale; }
        var hd = Find(m, a, e, "mdia", "hdlr"); t.Handler = Name(m, hd[0] + 8);
        var st = Find(m, a, e, "mdia", "minf", "stbl"); if (st == null) return null;
        var z = Find(m, st[0], st[1], "stsz"); int n = (int)U32(m, z[0] + 8); uint uni = U32(m, z[0] + 4);
        t.Sizes = new int[n]; for (int i = 0; i < n; i++) t.Sizes[i] = uni != 0 ? (int)uni : (int)U32(m, z[0] + 12 + 4 * i);
        var c = Find(m, st[0], st[1], "stco"); bool big = c == null; if (big) c = Find(m, st[0], st[1], "co64");
        int nc = (int)U32(m, c[0] + 4);
        var sc = Find(m, st[0], st[1], "stsc"); int ns = (int)U32(m, sc[0] + 4);
        t.Offsets = new long[n]; int k = 0, j = 0;
        for (int ch = 1; ch <= nc; ch++)
        {
            while (j + 1 < ns && U32(m, sc[0] + 8 + 12 * (j + 1)) <= ch) j++;
            long o = big ? (long)U64(m, c[0] + 8 + 8 * (ch - 1)) : U32(m, c[0] + 8 + 4 * (ch - 1));
            int per = (int)U32(m, sc[0] + 12 + 12 * j);
            for (int q = 0; q < per && k < n; q++) { t.Offsets[k] = o; o += t.Sizes[k]; k++; }
        }
        var ss = Find(m, st[0], st[1], "stss");
        if (ss != null) { int q = (int)U32(m, ss[0] + 4); for (int i = 0; i < q; i++) t.Sync.Add((int)U32(m, ss[0] + 8 + 4 * i)); }
        var tt = Find(m, st[0], st[1], "stts"); if (U32(m, tt[0] + 4) > 0) t.FrameDelta = U32(m, tt[0] + 12);
        var sd = Find(m, st[0], st[1], "stsd"); int entry = sd[0] + 8; int eend = entry + (int)U32(m, entry); string fmt = Name(m, entry + 4);
        if (fmt == "avc1")
        {
            t.Width = m[entry + 32] << 8 | m[entry + 33]; t.Height = m[entry + 34] << 8 | m[entry + 35];
            var av = Find(m, entry + 86, eend, "avcC"); t.AvcC = Sub(m, av[0], av[1]);
        }
        else if (fmt == "mp4a")
        {
            var es = Find(m, entry + 36, eend, "esds"); int q = es[0] + 4;
            while (q < es[1])
            {
                int tag = m[q++], len = 0, b; do { b = m[q++]; len = len << 7 | (b & 127); } while ((b & 128) != 0);
                if (tag == 3) q += 3; else if (tag == 4) q += 13; else if (tag == 5) { t.Asc = Sub(m, q, q + len); break; } else q += len;
            }
        }
        return t;
    }
    static byte[] Sub(byte[] b, int a, int e) { var r = new byte[e - a]; Array.Copy(b, a, r, 0, r.Length); return r; }
}

class Buf
{
    readonly MemoryStream s = new MemoryStream();
    public Buf U8(params int[] v) { foreach (var x in v) s.WriteByte((byte)x); return this; }
    public Buf U16(int v) { return U8(v >> 8, v); }
    public Buf U32(long v) { return U8((int)(v >> 24), (int)(v >> 16), (int)(v >> 8), (int)v); }
    public Buf U64(long v) { return U32(v >> 32).U32(v & 0xffffffffL); }
    public Buf Zero(int n) { for (int i = 0; i < n; i++) s.WriteByte(0); return this; }
    public Buf Str(string v) { return Raw(Encoding.ASCII.GetBytes(v)); }
    public Buf Raw(byte[] b) { s.Write(b, 0, b.Length); return this; }
    public byte[] Done() { return s.ToArray(); }
}

class Chunk { public long Offset; public int First, Count; public Chunk(int f, int c) { First = f; Count = c; } }

static class Mp4Writer
{
    // Description AAC de la 2e piste : "0 canal" + table PCE déclarant une seule paire latérale.
    static readonly byte[] PceAsc = { 0x11, 0x80, 0x04, 0xC0, 0x40, 0x00, 0x20, 0x00 };
    const int AacFrame = 1024;

    static byte[] Box(string type, params byte[][] parts)
    {
        int n = 8; foreach (var p in parts) n += p.Length;
        var b = new Buf().U32(n).Str(type); foreach (var p in parts) b.Raw(p); return b.Done();
    }

    // Écrit le fichier final. num/den = images par seconde.
    public static void Write(string output, string videoFile, Track v, string audioFile, Track a, uint timescale, uint delta, string tag, Func<bool> cancelled)
    {
        int nv = v.Sizes.Length, na = a.Sizes.Length;
        if (nv == 0 || na == 0) throw new Exception("Vidéo ou audio vide après l'encodage.");
        int lead = Math.Min(na, (int)(a.Timescale / AacFrame) + 1);   // première seconde de son

        // Plan d'entrelacement : son dû avant chaque image, puis l'image.
        var vCh = new Chunk[nv]; var a2 = new List<Chunk>(); Chunk leadChunk = null;
        var order = new List<KeyValuePair<char, Chunk>>(); int ai = 0;
        for (int i = 0; i < nv; i++)
        {
            double tv = (double)i * delta / timescale; int start = ai;
            while (ai < na && (ai - 1) * (double)AacFrame / a.Timescale < tv - 1e-9) ai++;
            if (ai > start) { var c = new Chunk(start, ai - start); a2.Add(c); order.Add(new KeyValuePair<char, Chunk>('a', c)); }
            if (leadChunk == null && tv > 1.0 + 1e-9) { leadChunk = new Chunk(0, lead); order.Add(new KeyValuePair<char, Chunk>('l', leadChunk)); }
            vCh[i] = new Chunk(i, 1); order.Add(new KeyValuePair<char, Chunk>('v', vCh[i]));
        }
        if (ai < na) { var c = new Chunk(ai, na - ai); a2.Add(c); order.Add(new KeyValuePair<char, Chunk>('a', c)); }
        if (leadChunk == null) { leadChunk = new Chunk(0, lead); order.Add(new KeyValuePair<char, Chunk>('l', leadChunk)); }

        long payload = 0; foreach (var s in v.Sizes) payload += s; foreach (var s in a.Sizes) payload += s; for (int i = 0; i < lead; i++) payload += a.Sizes[i];
        bool big = payload > 0xF0000000L;
        int hidden = Moov(v, a, vCh, a2, leadChunk, lead, timescale, delta, big, tag, true).Length;
        long mdat = 32 + hidden + 8, pos = mdat + (big ? 16 : 8);
        foreach (var o in order)
        {
            o.Value.Offset = pos; var sz = o.Key == 'v' ? v.Sizes : a.Sizes;
            for (int i = 0; i < o.Value.Count; i++) pos += sz[o.Value.First + i];
        }
        var old = Moov(v, a, vCh, a2, leadChunk, lead, timescale, delta, big, tag, true);
        old[4] = (byte)'f'; old[5] = (byte)'r'; old[6] = (byte)'e'; old[7] = (byte)'e';

        using (var w = new BufferedStream(File.Create(output), 1 << 20))
        using (var fv = File.OpenRead(videoFile))
        using (var fa = File.OpenRead(audioFile))
        {
            Put(w, new Buf().U32(32).Str("ftypisom").U32(512).Str("isomiso2avc1mp41").Done());
            Put(w, old); Put(w, Box("free"));
            Put(w, big ? new Buf().U32(1).Str("mdat").U64(payload + 16).Done() : new Buf().U32(payload + 8).Str("mdat").Done());
            byte[] tmp = new byte[1 << 16];
            foreach (var o in order)
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                var t = o.Key == 'v' ? v : a; var f = o.Key == 'v' ? fv : fa;
                for (int i = 0; i < o.Value.Count; i++)
                {
                    int k = o.Value.First + i, left = t.Sizes[k]; if (tmp.Length < left) tmp = new byte[left];
                    f.Position = t.Offsets[k]; int n = 0;
                    while (n < left) { int r = f.Read(tmp, n, left - n); if (r <= 0) throw new EndOfStreamException(); n += r; }
                    w.Write(tmp, 0, left);
                }
            }
            Put(w, Moov(v, a, vCh, a2, leadChunk, lead, timescale, delta, big, tag, false));
        }
    }
    static void Put(Stream s, byte[] b) { s.Write(b, 0, b.Length); }

    static byte[] Udta(string text, bool hidden)
    {
        var data = Box("data", new Buf().U32(1).U32(0).Str(text).Done());
        var too = new Buf().U32(data.Length + 8).U8(0xA9).Str("too").Raw(data).Done();
        var hdlr = Box("hdlr", new Buf().Zero(8).Str("mdir").Str(hidden ? "appl" : "\0\0\0\0").Zero(9).Done());
        return Box("udta", Box("meta", new byte[4], hdlr, Box("ilst", too)));
    }

    static byte[] Moov(Track v, Track a, Chunk[] vc, List<Chunk> a2, Chunk leadC, int lead, uint ts, uint delta, bool big, string tag, bool hidden)
    {
        long vdur = (long)v.Sizes.Length * delta, adur = (long)a.Sizes.Length * AacFrame;
        long vms = (vdur * 1000 + ts / 2) / ts, ams = ((adur - AacFrame) * 1000 + a.Timescale / 2) / a.Timescale;
        var mvhd = Box("mvhd", new Buf().Zero(12).U32(1000).U32(Math.Max(vms, ams)).U32(0x10000).U16(0x100).Zero(10).Raw(Matrix()).Zero(24).U32(4).Done());
        long vsum = 0, asum = 0; foreach (var s in v.Sizes) vsum += s; foreach (var s in a.Sizes) asum += s;
        long vbr = (long)(vsum * 8.0 * ts / vdur), abr = (long)(asum * 8.0 * a.Timescale / adur);

        // --- vidéo ---
        var name = new byte[32];
        var avc1 = Box("avc1", new Buf().Zero(6).U16(1).Zero(16).U16(v.Width).U16(v.Height).U32(0x480000).U32(0x480000).U32(0).U16(1).Raw(name).U16(24).U16(0xFFFF).Done(),
            Box("avcC", v.AvcC), Box("colr", new Buf().Str("nclx").U16(1).U16(1).U16(1).U8(0).Done()), Btrt(vbr));
        var stss = new Buf().U32(0).U32(v.Sync.Count); foreach (var s in v.Sync) stss.U32(s);
        var vstbl = Box("stbl", Stsd(avc1), Stts(v.Sizes.Length, delta), Box("stss", stss.Done()), Stsc(vc, 1), Stsz(v.Sizes), Stco(vc, big));
        var video = Trak(1, vms, 0, v.Width, v.Height, ts, vdur, "vide", "VideoHandler", Box("vmhd", new Buf().U32(1).Zero(8).Done()), vstbl, hidden ? new byte[0] : Udta(tag, false));

        // --- audio : piste normale (id3) : 1re seconde dans son propre bloc, le reste pointe sur les données de la piste id2 ---
        var a3 = new List<Chunk>(); a3.Add(leadC);
        foreach (var c in a2)
        {
            int end = c.First + c.Count; if (end <= lead) continue;
            int skip = Math.Max(0, lead - c.First); long o = c.Offset; for (int i = 0; i < skip; i++) o += a.Sizes[c.First + i];
            var n = new Chunk(c.First + skip, c.Count - skip); n.Offset = o; a3.Add(n);
        }
        var normal = Mp4a(a.Asc, abr); var pce = Mp4a(PceAsc, abr);
        var t3 = Trak(3, ams, AacFrame, 0, 0, a.Timescale, adur, "soun", "SoundHandler", Box("smhd", new byte[8]), AStbl(a, Stsd(normal), a3, 1, big), new byte[0]);
        var t2 = Trak(2, ams, AacFrame, 0, 0, a.Timescale, adur, "soun", "SoundHandler", Box("smhd", new byte[8]), AStbl(a, Stsd(normal, pce), a2, 2, big), new byte[0]);
        return hidden ? Box("moov", mvhd, Udta("Lavf62.12.102", true), video, t3, t2) : Box("moov", mvhd, video, t3, t2);
    }

    static byte[] AStbl(Track a, byte[] stsd, IList<Chunk> ch, int sdi, bool big)
    {
        return Box("stbl", stsd, Stts(a.Sizes.Length, AacFrame), Stsc(ch, sdi), Stsz(a.Sizes), Stco(ch, big),
            Box("sgpd", new Buf().U32(0x1000000).Str("roll").U32(2).U32(1).U16(0xFFFF).Done()),
            Box("sbgp", new Buf().U32(0).Str("roll").U32(1).U32(a.Sizes.Length).U32(1).Done()));
    }
    static byte[] Matrix() { return new Buf().U32(0x10000).Zero(12).U32(0x10000).Zero(12).U32(0x40000000).Done(); }
    static byte[] Btrt(long r) { return Box("btrt", new Buf().U32(0).U32(r).U32(r).Done()); }
    static byte[] Stsd(params byte[][] e) { var b = new Buf().U32(0).U32(e.Length); foreach (var x in e) b.Raw(x); return Box("stsd", b.Done()); }
    static byte[] Stts(int n, uint d) { return Box("stts", new Buf().U32(0).U32(1).U32(n).U32(d).Done()); }
    static byte[] Stsz(int[] s) { var b = new Buf().U32(0).U32(0).U32(s.Length); foreach (var x in s) b.U32(x); return Box("stsz", b.Done()); }
    static byte[] Stco(IList<Chunk> c, bool big) { var b = new Buf().U32(0).U32(c.Count); foreach (var x in c) { if (big) b.U64(x.Offset); else b.U32(x.Offset); } return Box(big ? "co64" : "stco", b.Done()); }
    static byte[] Stsc(IList<Chunk> c, int sdi)
    {
        // Les morceaux vidéo sont groupés, ceux du son sont listés un par un (comme l'original).
        var b = new Buf(); int n = 0; bool video = c is Chunk[];
        for (int i = 0; i < c.Count; i++) if (!video || i == 0) { b.U32(i + 1).U32(c[i].Count).U32(sdi); n++; }
        return Box("stsc", new Buf().U32(0).U32(n).Raw(b.Done()).Done());
    }
    static byte[] Mp4a(byte[] asc, long br)
    {
        Func<int, byte[], byte[]> desc = (t, d) => new Buf().U8(t, 0x80, 0x80, 0x80, d.Length).Raw(d).Done();
        var dec = desc(4, new Buf().U8(0x40, 0x15).Zero(3).U32(br).U32(br).Raw(desc(5, asc)).Done());
        var es = desc(3, new Buf().U16(2).U8(0).Raw(dec).Raw(desc(6, new byte[] { 2 })).Done());
        return Box("mp4a", new Buf().Zero(6).U16(1).Zero(8).U16(2).U16(16).U32(0).U32(48000L << 16).Done(), Box("esds", new byte[4], es), Btrt(br));
    }
    static byte[] Trak(int id, long ms, int mediaStart, int w, int h, uint ts, long dur, string type, string name, byte[] xmhd, byte[] stbl, byte[] extra)
    {
        bool au = type == "soun";
        var tkhd = Box("tkhd", new Buf().U32(3).Zero(8).U32(id).U32(0).U32(ms).Zero(8).U16(0).U16(au ? 1 : 0).U16(au ? 0x100 : 0).U16(0).Raw(Matrix()).U32((long)w << 16).U32((long)h << 16).Done());
        var edts = Box("edts", Box("elst", new Buf().U32(0).U32(1).U32(ms).U32(mediaStart).U32(0x10000).Done()));
        var mdhd = Box("mdhd", new Buf().Zero(12).U32(ts).U32(dur).U16(0x55C4).U16(0).Done());
        var hdlr = Box("hdlr", new Buf().Zero(8).Str(type).Zero(12).Str(name).U8(0).Done());
        var dinf = Box("dinf", Box("dref", new Buf().U32(0).U32(1).U32(12).Str("url ").U32(1).Done()));
        return Box("trak", tkhd, edts, Box("mdia", mdhd, hdlr, Box("minf", xmhd, dinf, stbl)), extra);
    }
}
