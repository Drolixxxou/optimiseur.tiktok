"""Essais automatiques lancés par GitHub (machine jetable) : ils installent puis désinstallent vraiment l'application.
Usage : python essais.py <installateur.exe> <dossier contenant ffmpeg.exe et ffprobe.exe>"""
import json, os, re, struct, subprocess, sys, tempfile, time, winreg
from concurrent.futures import ThreadPoolExecutor

SETUP, OUTILS = map(os.path.abspath, sys.argv[1:3])
if not os.environ.get("GITHUB_ACTIONS"): sys.exit("Refusé : cet essai désinstalle l'application. Il est réservé à GitHub Actions.")
FF, FP = (os.path.join(OUTILS, n) for n in ("ffmpeg.exe", "ffprobe.exe"))
D = os.path.join(os.environ["LOCALAPPDATA"], "Programs", "optimiseur.tiktok"); APP = os.path.join(D, "optimiseur.tiktok.exe"); DES = os.path.join(D, "desinstaller.exe")
CLE = r"Software\Microsoft\Windows\CurrentVersion\Uninstall\optimiseur.tiktok"
rates = []

def dit(ok, quoi, detail=""):
    print(("OK     " if ok else "ERREUR ") + quoi, detail, flush=True)
    if not ok: rates.append(quoi); print("::error::" + quoi + " " + str(detail).replace("\n", " ")[:600], flush=True)
def special(n): return subprocess.check_output(["powershell", "-NoProfile", "-Command", "[Environment]::GetFolderPath('%s')" % n], text=True).strip()
def cle():
    try: return winreg.QueryValueEx(winreg.OpenKey(winreg.HKEY_CURRENT_USER, CLE), "UninstallString")[0]
    except OSError: return None
LIENS = [os.path.join(special(n), "optimiseur.tiktok.lnk") for n in ("Desktop", "Programs")]; VIDEOS = os.path.join(special("MyVideos"), "optimizer.tiktok")

def essai_exe(exe):
    p = subprocess.run([exe, "/test"], timeout=120); j = os.path.join(tempfile.gettempdir(), "optimiseur-test.txt")
    return p.returncode == 0, open(j, encoding="utf-8").read() if p.returncode and os.path.exists(j) else ""

# 1. Installation, puis mise à jour par-dessus
for quoi in ("installation", "mise à jour par-dessus"):
    dit(*((lambda r: (r[0], quoi, r[1]))(essai_exe(SETUP))))
for f in (APP, DES, os.path.join(D, "outils", "ffmpeg.exe"), os.path.join(D, "outils", "LICENCE-FFMPEG.txt"), *LIENS, VIDEOS): dit(os.path.exists(f), "présent : " + os.path.basename(f))
dit(not [f for _, _, fs in os.walk(D) for f in fs if f.endswith(".nouveau")], "aucun fichier temporaire")
dit(cle() == '"%s"' % DES, "inscrit dans Applications installées", cle())
for l in LIENS:
    c = subprocess.check_output(["powershell", "-NoProfile", "-Command", "(New-Object -ComObject WScript.Shell).CreateShortcut('%s').TargetPath" % l], text=True).strip(); dit(c.lower() == APP.lower(), "raccourci correct", c)
dit(open(FF, "rb").read() == open(os.path.join(D, "outils", "ffmpeg.exe"), "rb").read(), "FFmpeg installé identique à l'officiel")

# 2. Conversions avec l'application installée
T = tempfile.mkdtemp()
SON = ["-f", "lavfi", "-i", "sine=f=440:r=48000:d=2,volume=0.5"]
def im(s, r, d=2): return ["-f", "lavfi", "-i", "testsrc2=s=%s:r=%s:d=%s" % (s, r, d)]
HDR = ["-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le", "-color_primaries", "bt2020", "-color_trc", "arib-std-b67", "-colorspace", "bt2020nc", "-x265-params", "colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc:log-level=error"]
X = ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"]
CAS = {
    "1080p60 AAC.mp4": (im("1920x1080", 60) + SON + X + ["-c:a", "aac"], 1920, 1080, 60),
    "1080p120 HEVC.mov": (im("1920x1080", 120, 1) + SON + ["-c:v", "libx265", "-preset", "ultrafast", "-x265-params", "log-level=error", "-c:a", "aac"], 1920, 1080, 120),
    "4K 120.mp4": (im("3840x2160", 120, 0.5) + X, 3840, 2160, 120),
    "ProRes et son PCM.mov": (im("1280x720", 25) + SON + ["-c:v", "prores_ks", "-pix_fmt", "yuv422p10le", "-c:a", "pcm_s24be"], 1280, 720, 25),
    "HDR téléphone.mov": (im("1080x1920", 30, 1) + SON + HDR + ["-c:a", "aac"], 1080, 1920, 30),
    "sans son.webm": (im("1280x720", 30) + ["-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "8"], 1280, 720, 30),
}
def boites(f):
    r, p, t = [], 0, os.path.getsize(f)
    with open(f, "rb") as h:
        while p < t:
            h.seek(p); s, n = struct.unpack(">I4s", h.read(8))
            if s == 1: s, = struct.unpack(">Q", h.read(8))
            if s < 8: return r + ["?"]
            r.append(n.decode("latin1")); p += s
    return r
def convertir(nom):
    args, w, h, fps = CAS[nom]; e = os.path.join(T, nom); s = e + " optimisée.mp4"; t = time.time()
    g = subprocess.run([FF, "-v", "error", "-y", *args, e], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if g.returncode: return nom, False, "vidéo d'essai : " + g.stderr
    subprocess.run([APP, "--cli", e, s, "20"], timeout=400); j = open(s + ".log", encoding="utf-8").read()
    if not j.startswith("OK"): return nom, False, j
    i = json.loads(subprocess.check_output([FP, "-v", "quiet", "-of", "json", "-show_streams", s])); st = i["streams"]; v = st[0]; a, b = v["avg_frame_rate"].split("/")
    d = subprocess.run([FF, "-v", "error", "-i", s, "-map", "0:v", "-map", "0:a:0", "-f", "null", "-"], capture_output=True, text=True, encoding="utf-8", errors="replace").stderr
    vu = [x["codec_name"] for x in st], v["width"], v["height"], round(int(a) / int(b)), boites(s), v.get("color_transfer"), v["has_b_frames"], d[:300]
    return nom, vu == (["h264", "aac", "aac"], w, h, fps, ["ftyp", "free", "free", "mdat", "moov"], "bt709", 0, ""), "%s, %.0f s, %s" % (j.split("\n")[0], time.time() - t, vu)
with ThreadPoolExecutor(3) as p:
    for nom, ok, detail in p.map(convertir, CAS): dit(ok, "conversion " + nom, detail)
faux = os.path.join(T, "abime.mp4"); open(faux, "wb").write(b"rien" * 500); c = subprocess.run([APP, "--cli", faux, faux + ".out.mp4"], timeout=60).returncode
dit(c == 1 and not os.path.exists(faux + ".out.mp4"), "fichier abîmé refusé proprement")

# 3. Désinstallation : l'application part, les vidéos restent
temoin = os.path.join(VIDEOS, "temoin.txt"); open(temoin, "w").write("x"); r = essai_exe(DES); dit(r[0], "désinstallation", r[1])
for _ in range(30):
    if not os.path.exists(D): break
    time.sleep(.5)
dit(not os.path.exists(D), "dossier de l'application supprimé"); dit(not any(map(os.path.exists, LIENS)), "raccourcis supprimés"); dit(cle() is None, "retiré des Applications installées"); dit(os.path.exists(temoin), "vidéos conservées")
print("%d erreur(s)" % len(rates)); sys.exit(bool(rates))
