using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

class Info
{
    public int W, H; public long FpsNum, FpsDen; public double Duration; public bool Full, HasAudio; public string Hdr; public string Matrix; public string VideoMap, AudioMap;
    public string Resume() { return W + "×" + H + " · " + (FpsNum / (double)FpsDen).ToString("0.##") + " images/s · " + (Duration >= 60 ? (int)(Duration / 60) + " min " : "") + (int)Math.Round(Duration % 60) + " s"; }
}

class Moteur
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    public const string Tag = "optimiseur.tiktok - structure double piste audio";
    public static string Ffmpeg;
    static readonly object encLock = new object();
    volatile bool cancelled; readonly List<Process> running = new List<Process>();

    public static bool FindFfmpeg()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        var c = new List<string> { Path.Combine(dir, "outils", "ffmpeg.exe"), Path.Combine(dir, "ffmpeg.exe") };
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) try { if (p.Trim() != "") c.Add(Path.Combine(p.Trim(), "ffmpeg.exe")); } catch (ArgumentException) { }
        c.Add(@"C:\Program Files\BlueStacks_nxt\ffmpeg.exe");
        Ffmpeg = c.FirstOrDefault(File.Exists); return Ffmpeg != null;
    }

    public void Cancel() { cancelled = true; lock (running) foreach (var p in running) try { p.Kill(); } catch (Exception) { } }

    int Run(string args, string cwd, Action<string> onOut, out string err)
    {
        var sb = new StringBuilder();
        var si = new ProcessStartInfo(Ffmpeg, "-hide_banner -nostdin " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8 };
        if (cwd != null) si.WorkingDirectory = cwd;
        using (var p = new Process { StartInfo = si })
        {
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) if (sb.Length < 200000) sb.AppendLine(e.Data); };
            p.OutputDataReceived += (s, e) => { if (e.Data != null && onOut != null) onOut(e.Data); };
            p.Start(); lock (running) running.Add(p);
            if (cancelled) try { p.Kill(); } catch (Exception) { }
            p.BeginErrorReadLine(); p.BeginOutputReadLine(); p.WaitForExit();
            lock (running) running.Remove(p);
            err = sb.ToString(); if (cancelled) throw new OperationCanceledException();
            return p.ExitCode;
        }
    }
    static string Q(string p) { return "\"" + p + "\""; }

    // ---------- Analyse ----------
    static void Snap(double f, double tbr, out long n, out long d)
    {
        long[][] std = { new[] { 24000L, 1001L }, new[] { 24L, 1L }, new[] { 25L, 1L }, new[] { 30000L, 1001L }, new[] { 30L, 1L }, new[] { 48L, 1L }, new[] { 50L, 1L }, new[] { 60000L, 1001L }, new[] { 60L, 1L }, new[] { 90L, 1L }, new[] { 100L, 1L }, new[] { 120000L, 1001L }, new[] { 120L, 1L }, new[] { 240L, 1L } };
        var best = std.OrderBy(s => Math.Abs(s[0] / (double)s[1] - f)).First();
        if (Math.Abs(best[0] / (double)best[1] - f) / f > 0.015)
        {
            // Cadence variable (capture d'écran, téléphone) : cadence standard juste au-dessus.
            best = std.FirstOrDefault(s => s[0] / (double)s[1] >= f) ?? new[] { (long)Math.Round(f), 1L };
            if (f < 20) best = new[] { Math.Max(1L, (long)Math.Round(f)), 1L };
        }
        n = best[0]; d = best[1];
    }

    public Info Probe(string file)
    {
        string t; Run("-i " + Q(file), null, null, out t);
        var r = new Info(); double rot = 0;
        var m = Regex.Match(t, @"Duration: (\d+):(\d+):([\d.]+)");
        if (m.Success) r.Duration = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CI);
        string vl = null;
        foreach (var l in t.Split('\n'))
        {
            var s = Regex.Match(l, @"Stream #0:(\d+).*?: (Video|Audio): ");
            if (!s.Success) { var q = Regex.Match(l, @"rotation of (-?[\d.]+) degrees"); if (q.Success && vl != null && rot == 0) rot = double.Parse(q.Groups[1].Value, CI); continue; }
            if (s.Groups[2].Value == "Video" && vl == null && !l.Contains("attached pic")) { vl = l; r.VideoMap = "0:" + s.Groups[1].Value; }
            if (s.Groups[2].Value == "Audio" && !r.HasAudio && !l.Contains(" 0 channels")) { r.HasAudio = true; r.AudioMap = "0:" + s.Groups[1].Value; }
        }
        if (vl == null) throw new Exception("Aucune vidéo lisible dans ce fichier.");
        var dim = Regex.Match(vl, @"[ ,](\d{2,5})x(\d{2,5})[ ,\r]"); if (!dim.Success) throw new Exception("Format vidéo non pris en charge.");
        r.W = int.Parse(dim.Groups[1].Value); r.H = int.Parse(dim.Groups[2].Value);
        var sar = Regex.Match(vl, @"SAR (\d+):(\d+)"); if (sar.Success && sar.Groups[1].Value != "0") r.W = (int)Math.Round(r.W * double.Parse(sar.Groups[1].Value, CI) / double.Parse(sar.Groups[2].Value, CI));
        bool side = Math.Abs(Math.Abs(rot) - 90) < 1 || Math.Abs(Math.Abs(rot) - 270) < 1; if (side) { int x = r.W; r.W = r.H; r.H = x; }
        int big = Math.Max(r.W, r.H); if (big > 4096) { r.W = (int)(r.W * 3840L / big); r.H = (int)(r.H * 3840L / big); }
        r.W &= ~1; r.H &= ~1;
        var f = Regex.Match(vl, @"([\d.]+)(k?) fps"); var tb = Regex.Match(vl, @"([\d.]+)(k?) tbr");
        double tv = tb.Success ? double.Parse(tb.Groups[1].Value, CI) * (tb.Groups[2].Value == "k" ? 1000 : 1) : 30;
        double fv = f.Success ? double.Parse(f.Groups[1].Value, CI) * (f.Groups[2].Value == "k" ? 1000 : 1) : tv; if (fv <= 0) fv = 30;
        Snap(fv, tv, out r.FpsNum, out r.FpsDen);
        r.Full = vl.Contains("yuvj") || vl.Contains("(pc");
        r.Hdr = vl.Contains("smpte2084") ? "pq" : vl.Contains("arib-std-b67") ? "hlg" : null;
        r.Matrix = r.Hdr != null || vl.Contains("bt2020") ? "bt2020" : vl.Contains("smpte170m") || vl.Contains("bt470bg") || (!vl.Contains("bt709") && r.W < 1280 && r.H < 720) ? "smpte170m" : "bt709";
        return r;
    }

    public byte[] Apercu(string file, Info i)
    {
        string png = Path.Combine(Path.GetTempPath(), "apercu_" + Guid.NewGuid().ToString("N") + ".png"), e;
        try
        {
            Run("-y -v error -ss " + Math.Min(1, i.Duration / 3).ToString("0.##", CI) + " -i " + Q(file) + " -map " + i.VideoMap + " -frames:v 1 -vf scale=" + (i.W >= i.H ? "1280:-2" : "-2:900") + " " + Q(png), null, null, out e);
            return File.Exists(png) ? File.ReadAllBytes(png) : null;
        }
        finally { try { File.Delete(png); } catch (Exception) { } }
    }

    // ---------- Encodeurs : on teste ce que la machine sait faire, une seule fois ----------
    static readonly string[][] Candidates = {
        new[] { "Puce NVIDIA", "-c:v h264_nvenc -preset slow -rc vbr -profile:v high -b:v {b} -maxrate {m} -bufsize {s}" },
        new[] { "Puce Intel", "-c:v h264_qsv -preset veryslow -look_ahead 1 -look_ahead_depth 40 -profile:v high -b:v {b}" },
        new[] { "Puce Intel", "-c:v h264_qsv -preset slow -profile:v high -b:v {b} -maxrate {m} -bufsize {s}" },
        new[] { "Puce AMD", "-c:v h264_amf -quality quality -rc vbr_peak -profile:v high -b:v {b} -maxrate {m} -bufsize {s}" },
        new[] { "Processeur (x264)", "-c:v libx264 -preset medium -profile:v high -b:v {b} -maxrate {m} -bufsize {s}" },
        new[] { "Windows", "-c:v h264_mf -rate_control u_vbr -b:v {b}" },
        new[] { "Processeur (openh264)", "-c:v libopenh264 -profile:v high -b:v {b} -maxrate {m}" } };

    // Renvoie les encodeurs un par un ; chacun n'est testé que si on en a besoin.
    static readonly Dictionary<string, bool> tested = new Dictionary<string, bool>();
    IEnumerable<string[]> Encoders()
    {
        foreach (var c in Candidates)
        {
            bool ok; string e;
            lock (encLock)
                if (!tested.TryGetValue(c[1], out ok))
                    tested[c[1]] = ok = Run("-v error -f lavfi -i color=c=gray:s=1280x720:r=30:d=0.3 -vf format=" + Pix(c[1]) + " " + Rate(c[1], 20) + " -bf 0 -f null -", null, null, out e) == 0;
            if (ok) yield return c;
        }
    }
    static string Pix(string a) { return a.Contains("libx264") || a.Contains("openh264") ? "yuv420p" : "nv12"; }
    static string Rate(string a, int mb) { return a.Replace("{b}", mb + "M").Replace("{m}", mb * 3 / 2 + "M").Replace("{s}", mb * 2 + "M"); }

    // ---------- Traitement complet ----------
    public string EncoderUsed, LastArgs;
    public void Process_(string input, string output, int mbps, Action<double, string> progress)
    {
        string work = Path.Combine(Path.GetTempPath(), "optimiseur_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
        string part = output + ".partiel";
        try
        {
            progress(0, "Analyse…"); var info = Probe(input); var list = Encoders();
            string af = Path.Combine(work, "a.mp4"), vf = Path.Combine(work, "v.mp4");
            var audio = Task.Factory.StartNew(() => Audio(input, info, work, af), TaskCreationOptions.LongRunning);
            string last = "Aucun encodeur H.264 utilisable sur ce PC."; bool done = false; double fps = info.FpsNum / (double)info.FpsDen;
            try
            {
                foreach (var enc in list)
                {
                    if (Encode(input, info, enc, mbps, fps, work, vf, progress, out last)) { EncoderUsed = enc[0]; done = true; break; }
                }
            }
            finally { try { audio.Wait(); } catch (AggregateException) { if (done && !cancelled) throw; } }
            if (cancelled) throw new OperationCanceledException();
            if (!done) throw new Exception("Encodage impossible. " + LastLine(last));
            progress(0.97, "Assemblage…");
            var v = Mp4Reader.Read(vf).First(t => t.Handler == "vide"); var a = Mp4Reader.Read(af).First(t => t.Handler == "soun");
            uint ts, delta; Clock(info, out ts, out delta);
            Mp4Writer.Write(part, vf, v, af, a, ts, delta, Tag, () => cancelled);
            if (File.Exists(output)) File.Delete(output); File.Move(part, output);
            progress(1, "Terminé");
        }
        catch (AggregateException x) { var i = x.Flatten().InnerException; if (cancelled || i is OperationCanceledException) throw new OperationCanceledException(); throw new Exception(i.Message, i); }
        finally { try { File.Delete(part); } catch (Exception) { } try { Directory.Delete(work, true); } catch (Exception) { } }
    }
    static void Clock(Info i, out uint ts, out uint delta)
    {
        if (i.FpsDen == 1001) { ts = 120000; delta = (uint)(120000L * 1001 / i.FpsNum); return; }
        if (100000 % i.FpsNum == 0) { ts = 100000; delta = (uint)(100000 / i.FpsNum); return; }
        if (120000 % i.FpsNum == 0) { ts = 120000; delta = (uint)(120000 / i.FpsNum); return; }
        ts = (uint)i.FpsNum * 1000; delta = 1000;
    }
    static string LastLine(string e) { return (e ?? "").Trim().Split('\n').Last().Trim(); }

    bool Encode(string input, Info i, string[] enc, int mbps, double fps, string work, string vf, Action<double, string> progress, out string err)
    {
        string range = i.Full ? "full" : "limited", pix = Pix(enc[1]), f;
        if (i.Hdr != null)
        {
            Lut.Write(Path.Combine(work, "hdr.cube"), i.Hdr == "pq");
            f = "scale=" + i.W + ":" + i.H + ":in_color_matrix=bt2020:flags=bicubic,format=gbrp10le,lut3d=file=hdr.cube:interp=tetrahedral,scale=out_color_matrix=bt709:out_range=limited"; range = "limited";
        }
        else f = "scale=" + i.W + ":" + i.H + ":in_color_matrix=" + i.Matrix + ":out_color_matrix=bt709:in_range=" + range + ":out_range=" + range + ":flags=bicubic";
        f = "fps=" + i.FpsNum + "/" + i.FpsDen + "," + f + ",setsar=1,format=" + pix;
        int gop = Math.Max(1, (int)Math.Round(fps * 2));
        string args = "-y -v error -progress pipe:1 -i " + Q(input) + " -map " + i.VideoMap + " -an -sn -dn -vf \"" + f + "\" " + Rate(enc[1], mbps)
            + " -g " + gop + " -bf 0 -color_range " + (range == "full" ? "pc" : "tv") + " -color_primaries bt709 -color_trc bt709 -colorspace bt709 -bsf:v h264_metadata=video_full_range_flag=" + (range == "full" ? 1 : 0) + ":colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1 -map_metadata -1 " + Q(vf);
        LastArgs = args; double total = Math.Max(1, i.Duration * fps); var sw = Stopwatch.StartNew();
        int code = Run(args, work, l =>
        {
            if (!l.StartsWith("frame=")) return; double n; if (!double.TryParse(l.Substring(6).Trim(), NumberStyles.Any, CI, out n)) return;
            double p = Math.Min(1, n / total); string left = "";
            if (p > 0.03 && sw.Elapsed.TotalSeconds > 3) { double s = sw.Elapsed.TotalSeconds * (1 - p) / p; left = s >= 60 ? " · encore " + Math.Ceiling(s / 60) + " min" : " · encore " + Math.Ceiling(s) + " s"; }
            progress(p * 0.96, "Compression " + (int)(p * 100) + " %" + left);
        }, out err);
        return code == 0 && File.Exists(vf) && new FileInfo(vf).Length > 1000;
    }

    void Audio(string input, Info i, string work, string af)
    {
        string e, enc = " -ac 2 -ar 48000 -c:a aac -profile:a aac_low -b:a 128k -map_metadata -1 " + Q(af);
        if (!i.HasAudio)
        {
            // Pas de son : piste silencieuse, car la structure repose sur les deux pistes audio.
            if (Run("-y -v error -f lavfi -i anullsrc=r=48000:cl=stereo,aformat=sample_fmts=s16 -t " + Math.Max(0.1, i.Duration).ToString("0.###", CI) + enc, null, null, out e) != 0) throw new Exception("Son : " + LastLine(e));
            return;
        }
        if (Run("-y -v error -i " + Q(input) + " -map " + i.AudioMap + " -vn -af aresample=async=1:first_pts=0" + enc, null, null, out e) == 0) return;
        // FFmpeg ne sait pas lire ce son : on passe par le décodeur intégré à Windows.
        string wav = Path.Combine(work, "son.wav");
        try { WindowsAudio.ToWav(input, wav); } catch (Exception x) { throw new Exception("Le son de cette vidéo n'est pas lisible (" + x.GetBaseException().Message.Trim() + ").", x); }
        double amorce = 0; try { var ta = Mp4Reader.Read(input).FirstOrDefault(t => t.Handler == "soun"); if (ta != null) amorce = ta.Start; } catch (Exception) { }
        string coupe = amorce > 0 && amorce < 1 ? " -af atrim=start=" + amorce.ToString("0.######", CI) + ",asetpts=PTS-STARTPTS" : "";
        if (Run("-y -v error -i " + Q(wav) + coupe + enc, null, null, out e) != 0) throw new Exception("Son : " + LastLine(e));
    }
}

static class WindowsAudio
{
    public static void ToWav(string input, string wav)
    {
        File.WriteAllBytes(wav, new byte[0]);
        var src = Windows.Storage.StorageFile.GetFileFromPathAsync(Path.GetFullPath(input));
        var dst = Windows.Storage.StorageFile.GetFileFromPathAsync(wav);
        Attendre(src); Attendre(dst);
        var prof = Windows.Media.MediaProperties.MediaEncodingProfile.CreateWav(Windows.Media.MediaProperties.AudioEncodingQuality.High);
        prof.Audio = Windows.Media.MediaProperties.AudioEncodingProperties.CreatePcm(48000, 2, 16); prof.Video = null;
        var prep = new Windows.Media.Transcoding.MediaTranscoder().PrepareFileTranscodeAsync(src.GetResults(), dst.GetResults(), prof); Attendre(prep); var p = prep.GetResults();
        if (!p.CanTranscode) throw new Exception(p.FailureReason.ToString());
        var run = p.TranscodeAsync(); Attendre(run); run.GetResults();
    }
    static void Attendre(Windows.Foundation.IAsyncInfo a) { while (a.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(20); if (a.ErrorCode != null) throw a.ErrorCode; }
}

// Conversion HDR (iPhone, Samsung…) vers couleurs standard, pour éviter une image délavée.
static class Lut
{
    public static void Write(string path, bool pq)
    {
        const int N = 33; var C = CultureInfo.InvariantCulture; var sb = new StringBuilder("LUT_3D_SIZE " + N + "\n");
        for (int b = 0; b < N; b++) for (int g = 0; g < N; g++) for (int r = 0; r < N; r++)
                {
                    double R = r / (N - 1.0), G = g / (N - 1.0), B = b / (N - 1.0);
                    if (pq) { R = Pq(R); G = Pq(G); B = Pq(B); }
                    else { R = Hlg(R); G = Hlg(G); B = Hlg(B); double y = .2627 * R + .678 * G + .0593 * B, k = y > 0 ? 1000 * Math.Pow(y, .2) : 0; R *= k; G *= k; B *= k; }
                    R /= 203; G /= 203; B /= 203;
                    double x = 1.6605 * R - .5876 * G - .0728 * B, yy = -.1246 * R + 1.1329 * G - .0083 * B, z = -.0182 * R - .1006 * G + 1.1187 * B;
                    double max = Math.Max(x, Math.Max(yy, z)); if (max > .7) { double t = .7 + .3 * (1 - Math.Exp(-(max - .7) / .3)); x *= t / max; yy *= t / max; z *= t / max; }
                    foreach (var q in new[] { x, yy, z }) sb.Append(Math.Pow(Math.Min(1, Math.Max(0, q)), 1 / 2.4).ToString("0.000000", C)).Append(' ');
                    sb.Append('\n');
                }
        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
    }
    static double Hlg(double e) { return e <= .5 ? e * e / 3 : (Math.Exp((e - .55991073) / .17883277) + .28466892) / 12; }
    static double Pq(double e) { double p = Math.Pow(e, 1 / 78.84375); return 10000 * Math.Pow(Math.Max(p - .8359375, 0) / (18.8515625 - 18.6875 * p), 1 / .1593017578125); }
}
