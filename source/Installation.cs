// Installateur et désinstalleur d'optimiseur.tiktok (un seul code, deux programmes).
// Avec les fichiers de l'application en ressources : installateur. Sans : désinstalleur.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("optimiseur.tiktok - Installation")]
[assembly: AssemblyProduct("optimiseur.tiktok")]
[assembly: AssemblyCompany("Drolixxxou")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

class Etape { public string Bulle; public Action Faire; public Etape(string b, Action f) { Bulle = b; Faire = f; } }

static class Travaux
{
    public const string Nom = "optimiseur.tiktok", Version = "1.0";
    const string Cle = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\optimiseur.tiktok";
    public static readonly string Dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Nom);
    public static readonly string App = Path.Combine(Dossier, Nom + ".exe"), Desinst = Path.Combine(Dossier, "desinstaller.exe");
    public static readonly string Videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "optimizer.tiktok");
    static readonly string Bureau = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Nom + ".lnk");
    static readonly string Menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Nom + ".lnk");
    static readonly Assembly Moi = Assembly.GetExecutingAssembly();
    static IEnumerable<string> Ressources { get { return Moi.GetManifestResourceNames().Where(n => n.StartsWith("app/")); } }
    public static bool ModeInstallation { get { return Ressources.Any(); } }
    public static bool DejaInstalle { get { return File.Exists(App); } }

    public static List<Etape> Installer(bool bureau)
    {
        return new List<Etape> {
            new Etape("Je prépare la place…", () => Directory.CreateDirectory(Path.Combine(Dossier, "outils"))),
            new Etape("J’apporte l’application…", Copier),
            new Etape("Je crée ton dossier dans Vidéos…", () => Directory.CreateDirectory(Videos)),
            new Etape(bureau ? "Je pose l’icône sur le bureau…" : "Je l’ajoute au menu Démarrer…", () => { Raccourci(Menu); if (bureau) Raccourci(Bureau); }),
            new Etape("Presque fini !", Inscrire) };
    }
    public static List<Etape> Desinstaller()
    {
        return new List<Etape> {
            new Etape("J’enlève les icônes…", () => { File.Delete(Menu); File.Delete(Bureau); }),
            new Etape("Je remporte l’application…", Retirer),
            new Etape("Tes vidéos, je les laisse !", () => Registry.CurrentUser.DeleteSubKeyTree(Cle, false)) };
    }

    static Exception Ouverte(Exception x) { return x is UnauthorizedAccessException || x is IOException ? new Exception("L’application est ouverte. Ferme-la, puis clique sur Réessayer.") : x; }
    static void Retirer()
    {
        string outils = Path.Combine(Dossier, "outils");
        try { File.Delete(App); if (Directory.Exists(outils)) foreach (var f in new[] { "ffmpeg.exe", "LICENCE-FFMPEG.txt" }) File.Delete(Path.Combine(outils, f)); }
        catch (Exception x) { throw Ouverte(x); }
        try { Directory.Delete(outils); } catch (IOException) { }   // absent, ou contient un fichier qui n'est pas à nous
    }
    static void Copier()
    {
        foreach (var n in Ressources)
        {
            string cible = Path.Combine(Dossier, n.Substring(4, n.Length - 7).Replace('/', '\\')), neuf = cible + ".nouveau";
            using (var s = new GZipStream(Moi.GetManifestResourceStream(n), CompressionMode.Decompress)) using (var d = File.Create(neuf)) s.CopyTo(d, 1 << 20);
            try { File.Delete(cible); File.Move(neuf, cible); }
            catch (Exception x) { File.Delete(neuf); throw Ouverte(x); }
        }
    }
    static void Raccourci(string lnk)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t), l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
        Action<string, string> set = (p, v) => l.GetType().InvokeMember(p, BindingFlags.SetProperty, null, l, new object[] { v });
        set("TargetPath", App); set("WorkingDirectory", Dossier); set("Description", "Prépare tes vidéos pour TikTok");
        l.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null); Marshal.FinalReleaseComObject(l); Marshal.FinalReleaseComObject(sh);
    }
    static void Inscrire()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Cle))
        {
            k.SetValue("DisplayName", Nom); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Drolixxxou"); k.SetValue("DisplayIcon", App); k.SetValue("InstallLocation", Dossier);
            k.SetValue("UninstallString", "\"" + Desinst + "\""); k.SetValue("URLInfoAbout", "https://github.com/Drolixxxou/optimiseur.tiktok");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new DirectoryInfo(Dossier).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024), RegistryValueKind.DWord);
        }
    }
    // Un programme ne peut pas s'effacer pendant qu'il tourne : cmd supprime le désinstalleur juste après, puis le dossier s'il est vide.
    public static void EffacerApres()
    {
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & del /q \"" + Desinst + "\" & rmdir \"" + Dossier + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }
}

class Pose
{
    public double Bg1 = 14, Bg2 = 10, Bd1 = -14, Bd2 = -10, Jg1 = 8, Jg2, Jd1 = -8, Jd2, Penche; public int Bouche;
    static double L(double a, double b, double t) { return a + (b - a) * t; }
    public static Pose Mix(Pose a, Pose b, double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return new Pose { Bg1 = L(a.Bg1, b.Bg1, t), Bg2 = L(a.Bg2, b.Bg2, t), Bd1 = L(a.Bd1, b.Bd1, t), Bd2 = L(a.Bd2, b.Bd2, t), Jg1 = L(a.Jg1, b.Jg1, t), Jg2 = L(a.Jg2, b.Jg2, t), Jd1 = L(a.Jd1, b.Jd1, t), Jd2 = L(a.Jd2, b.Jd2, t), Penche = L(a.Penche, b.Penche, t), Bouche = t < .5 ? a.Bouche : b.Bouche };
    }
    public static Pose Repos(double t) { double s = Math.Sin(t * 2.2) * 3; return new Pose { Bg1 = 14 + s, Bd1 = -14 - s }; }
    public static Pose Coucou(double t) { return new Pose { Bg1 = 112, Bg2 = 46 + Math.Sin(t * 13) * 24, Bouche = 1 }; }
    public static Pose Porte(double ph) { double s = Math.Sin(ph); return new Pose { Jg1 = s * 30, Jg2 = Math.Max(0, -s) * -26, Jd1 = -s * 30, Jd2 = Math.Max(0, s) * -26, Bg1 = 132, Bg2 = 44, Bd1 = -132, Bd2 = -44, Penche = 3 }; }
    public static Pose Victoire(double t) { double s = Math.Sin(t * 7); return new Pose { Bg1 = 150 + s * 20, Bg2 = 0, Bd1 = -150 + s * 20, Bd2 = 0, Jg1 = 16 * s, Jd1 = -16 * s, Bouche = 1 }; }
}

// La scène : une ligne qui sert de barre de progression, et le bonhomme qui porte l'icône.
class Scene : FrameworkElement
{
    public double T, Prog; public int Mode; public bool Retrait; public string Bulle = "";   // Mode : 0 accueil, 1 travail, 2 fini, 3 erreur
    static readonly Brush Noir = new SolidColorBrush(Color.FromRgb(11, 11, 12)), Gris = new SolidColorBrush(Color.FromRgb(226, 226, 230));
    static readonly Brush[] Fete = { Noir, new SolidColorBrush(Color.FromRgb(37, 208, 204)), new SolidColorBrush(Color.FromRgb(254, 44, 85)), new SolidColorBrush(Color.FromRgb(190, 190, 196)) };
    const double Sol = 196, G = 24;
    double D { get { return ActualWidth - 24; } }
    static double Borne(double v) { return Math.Max(0, Math.Min(1, v)); }

    protected override void OnRender(DrawingContext g)
    {
        double x0 = G + 34, x1 = D - 34, p = Retrait ? 1 - Prog : Prog, x = x0 + (x1 - x0) * p, saut = 0; Pose pose; bool porte = false; int face = Retrait ? -1 : 1;
        g.DrawRoundedRectangle(Gris, null, new Rect(G, Sol, D - G, 6), 3, 3);
        double plein = Mode == 1 ? x - G : (Mode == 2 && !Retrait ? D - G : (Retrait && Mode == 0 ? D - G : 0)); if (plein > 1) g.DrawRoundedRectangle(Noir, null, new Rect(G, Sol, plein, 6), 3, 3);
        if (Mode == 1) { pose = Pose.Porte(x * .09); porte = true; pose.Bouche = ((int)(T * 6)) % 2 == 0 ? 2 : 0; }
        else if (Mode == 2) { x = Retrait ? x0 : x1; face = -1; if (Retrait) pose = Pose.Coucou(T); else { pose = Pose.Mix(Pose.Victoire(T), Pose.Repos(T), (T - 3) * 3); saut = Math.Abs(Math.Sin(T * 7)) * 20 * Borne((3.2 - T) * 3); } }
        else if (Mode == 3) { pose = Pose.Repos(T); pose.Bouche = 3; pose.Bd1 = -40; pose.Bd2 = -105; }
        else { x = Retrait ? x1 : x0 + 10; pose = Pose.Mix(Pose.Repos(T), Pose.Coucou(T), Math.Min((T - .3) * 4, (3.2 - T % 7) * 4)); if (Retrait) pose.Bouche = 3; }

        if (!porte && !(Retrait && Mode == 2)) Icone(g, Mode == 2 || x > ActualWidth / 2 ? x - 62 : x + 62, Sol - 21, 0);
        Point tete = Bonhomme(g, x, Sol - saut, face, pose);
        if (porte) Icone(g, x + 2 * face, Sol - 157 + Math.Abs(Math.Sin(x * .09)) * 3, Math.Sin(x * .09) * 3);
        if (Mode == 2 && !Retrait) for (int i = 0; i < 46; i++)
            {
                double v = (i * 37 % 100) / 100.0, a = (i * 61 % 100) / 100.0 * Math.PI, t = T - v * .35; if (t < 0 || t > 3) continue;
                double cx = x - 20 + Math.Cos(a) * (120 + 190 * v) * t * .9 - 60 * t, cy = Sol - 90 - Math.Sin(a) * 210 * t + 190 * t * t; if (cy > Sol) continue;
                g.PushTransform(new RotateTransform(t * 300 + i * 40, cx, cy)); g.DrawRoundedRectangle(Fete[i % 4], null, new Rect(cx - 4, cy - 2.5, 8, 5), 1.5, 1.5); g.Pop();
            }
        if (Bulle != "") Parole(g, x, porte ? Sol - 190 : tete.Y - 30, Bulle);
    }

    static void Icone(DrawingContext g, double x, double y, double angle)
    {
        g.PushTransform(new RotateTransform(angle, x, y)); g.DrawRoundedRectangle(Noir, null, new Rect(x - 21, y - 21, 42, 42), 11, 11);
        var f = new StreamGeometry(); using (var c = f.Open()) { c.BeginFigure(new Point(x - 6, y - 9.5), true, true); c.LineTo(new Point(x + 10, y), true, true); c.LineTo(new Point(x - 6, y + 9.5), true, true); }
        g.DrawGeometry(Brushes.White, new Pen(Brushes.White, 2) { LineJoin = PenLineJoin.Round }, f); g.Pop();
    }
    static void Trait(DrawingContext g, params Point[] p)
    {
        var f = new StreamGeometry(); using (var c = f.Open()) { c.BeginFigure(p[0], false, false); c.PolyLineTo(p.Skip(1).ToList(), true, true); }
        g.DrawGeometry(null, new Pen(Noir, 5.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, f);
    }
    static void Membre(DrawingContext g, Point o, double a, double b, double l1, double l2)
    {
        double r = Math.PI / 180, x = o.X + Math.Sin(a * r) * l1, y = o.Y + Math.Cos(a * r) * l1; Trait(g, o, new Point(x, y), new Point(x + Math.Sin((a + b) * r) * l2, y + Math.Cos((a + b) * r) * l2));
    }
    static Point Bonhomme(DrawingContext g, double x, double y, int face, Pose p)
    {
        g.PushTransform(new MatrixTransform(face, 0, 0, 1, x, y));
        double r = p.Penche * Math.PI / 180; var h = new Point(0, -58); var cou = new Point(Math.Sin(r) * 40, -58 - Math.Cos(r) * 40);
        Trait(g, h, cou); Membre(g, h, p.Jg1, p.Jg2, 29, 29); Membre(g, h, p.Jd1, p.Jd2, 29, 29);
        var e = new Point(cou.X * .9, cou.Y + 6); Membre(g, e, p.Bg1, p.Bg2, 24, 23); Membre(g, e, p.Bd1, p.Bd2, 24, 23);
        double tx = cou.X, ty = cou.Y - 16; var trait = new Pen(Noir, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        g.DrawEllipse(Brushes.White, new Pen(Noir, 5), new Point(tx, ty), 16, 16);
        g.DrawEllipse(Noir, null, new Point(tx + 1, ty - 3), 2.2, 2.6); g.DrawEllipse(Noir, null, new Point(tx + 9, ty - 3), 2.2, 2.6);
        if (p.Bouche == 2) g.DrawEllipse(null, trait, new Point(tx + 5, ty + 6), 2.6, 2.8);
        else { double creux = p.Bouche == 1 ? 7 : p.Bouche == 3 ? -4 : 4, b = p.Bouche == 3 ? 8 : 4; var f = new StreamGeometry(); using (var c = f.Open()) { c.BeginFigure(new Point(tx - 1, ty + b), false, false); c.QuadraticBezierTo(new Point(tx + 5, ty + b + creux), new Point(tx + 11, ty + b), true, true); } g.DrawGeometry(null, trait, f); }
        g.Pop(); return new Point(x + face * tx, y + ty);
    }
    void Parole(DrawingContext g, double x, double bas, string s)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 14.5, Brushes.White);
        double w = t.Width + 30, h = 36, gx = Math.Max(4, Math.Min(ActualWidth - w - 4, x - w / 2)), haut = bas - h;
        g.DrawRoundedRectangle(Noir, null, new Rect(gx, haut, w, h), 18, 18);
        var f = new StreamGeometry(); using (var c = f.Open()) { c.BeginFigure(new Point(x - 6, bas - 1), true, true); c.LineTo(new Point(x, bas + 6), true, false); c.LineTo(new Point(x + 6, bas - 1), true, false); } g.DrawGeometry(Noir, null, f);
        g.DrawText(t, new Point(gx + 15, haut + (h - t.Height) / 2));
    }
}

static class Programme
{
    static Window win; static Scene scene; static TextBlock titre, texte; static Button ok, non, croix; static CheckBox bureau; static StackPanel options;
    static readonly Stopwatch chrono = Stopwatch.StartNew(); static double debut; static List<Etape> etapes; static int faites; static Task enCours; static double finEtape; static bool retrait, enCapture; static int page;
    const double Rythme = 1.15;

    [STAThread]
    static int Main(string[] a)
    {
        retrait = !Travaux.ModeInstallation;
        if (a.Length == 1 && a[0] == "/test")
        {
            try { foreach (var e in retrait ? Travaux.Desinstaller() : Travaux.Installer(true)) e.Faire(); if (retrait) Travaux.EffacerApres(); return 0; }
            catch (Exception x) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "optimiseur-test.txt"), x.ToString()); return 1; }
        }
        Construire();
        if (a.Length == 2 && a[0] == "/capture") { Captures(a[1]); return 0; }
        CompositionTarget.Rendering += (s, e) => Avancer(chrono.Elapsed.TotalSeconds - debut);
        new Application().Run(win); return 0;
    }

    static void Construire()
    {
        win = (Window)XamlReader.Parse(Xaml); Func<string, object> n = win.FindName;
        titre = (TextBlock)n("Titre"); texte = (TextBlock)n("Texte"); ok = (Button)n("Ok"); non = (Button)n("Non"); croix = (Button)n("Croix"); bureau = (CheckBox)n("Bureau"); options = (StackPanel)n("Options");
        scene = new Scene { Height = 232, Retrait = retrait }; ((Border)n("Place")).Child = scene;
        ((UIElement)n("Haut")).MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };
        croix.Click += (s, e) => win.Close(); non.Click += (s, e) => win.Close();
        ok.Click += (s, e) =>
        {
            if (page == 0 || page == 3) { etapes = retrait ? Travaux.Desinstaller() : Travaux.Installer(bureau.IsChecked == true); Aller(1); }
            else { if (!retrait) try { Process.Start(Travaux.App); } catch (Exception) { } win.Close(); }
        };
        win.Closing += (s, e) => { if (page == 1) e.Cancel = true; else if (page == 2 && retrait) Travaux.EffacerApres(); };
        Aller(0);
    }

    static void Aller(int p, string erreur = null)
    {
        page = p; debut = chrono.Elapsed.TotalSeconds; scene.Mode = p; bool maj = !enCapture && !retrait && Travaux.DejaInstalle && p == 0;
        if (p == 0) { titre.Text = retrait ? "On se dit au revoir ?" : maj ? "Nouvelle version" : "Bienvenue"; texte.Text = retrait ? "L’application sera enlevée. Tes vidéos restent dans Vidéos › optimizer.tiktok." : "Prépare tes vidéos pour TikTok, gratuitement et sur ton PC."; ok.Content = retrait ? "Désinstaller" : maj ? "Mettre à jour" : "Installer"; scene.Bulle = retrait ? "Tu es sûr ?" : "Coucou ! On y va ?"; }
        if (p == 1) { faites = 0; enCours = null; titre.Text = retrait ? "Désinstallation" : "Installation"; texte.Text = " "; }
        if (p == 2) { titre.Text = retrait ? "C’est fait" : "C’est installé"; texte.Text = retrait ? "Tes vidéos sont toujours dans Vidéos › optimizer.tiktok." : "Tes conversions seront rangées dans Vidéos › optimizer.tiktok."; ok.Content = retrait ? "Fermer" : "Ouvrir l’application"; scene.Bulle = retrait ? "À bientôt !" : "Tout est prêt !"; }
        if (p == 3) { titre.Text = "Petit souci"; texte.Text = erreur; ok.Content = "Réessayer"; scene.Bulle = "Aïe…"; }
        ok.Visibility = p == 1 ? Visibility.Hidden : Visibility.Visible; non.Visibility = p == 1 || (p == 2 && retrait) ? Visibility.Collapsed : Visibility.Visible; non.Content = p == 2 ? "Fermer" : "Annuler";
        options.Visibility = p == 0 && !retrait ? Visibility.Visible : Visibility.Hidden; croix.Visibility = p == 1 ? Visibility.Hidden : Visibility.Visible;
    }

    static void Avancer(double t)
    {
        scene.T = t;
        if (page == 1)
        {
            if (enCours == null && faites < etapes.Count) { var e = etapes[faites]; scene.Bulle = e.Bulle; finEtape = t + Rythme; enCours = Task.Factory.StartNew(e.Faire); }
            // La barre avance pendant l'étape, puis attend si le travail n'est pas fini.
            double dans = 1 - Math.Max(0, finEtape - t) / Rythme; if (!enCours.IsCompleted) dans = Math.Min(dans, .92);
            scene.Prog = Math.Min(1, Math.Max(scene.Prog, (faites + dans) / etapes.Count)); if (faites == 0 && dans < .1) scene.Prog = dans / etapes.Count;
            if (enCours.IsCompleted && t >= finEtape)
            {
                if (enCours.Exception != null) { Aller(3, enCours.Exception.GetBaseException().Message); return; }
                enCours = null; if (++faites == etapes.Count) { scene.Prog = 1; Aller(2); }
            }
        }
        scene.InvalidateVisual();
    }

    // Images pour vérifier le rendu et illustrer la page GitHub (rien n'est installé).
    static void Captures(string dir)
    {
        Directory.CreateDirectory(dir); var racine = (FrameworkElement)win.Content; win.Content = null; racine.Resources = win.Resources; System.Windows.Documents.TextElement.SetFontFamily(racine, win.FontFamily); System.Windows.Documents.TextElement.SetFontSize(racine, win.FontSize); enCapture = true; racine.Width = win.Width; racine.Height = win.Height; int n = 0; etapes = retrait ? Travaux.Desinstaller() : Travaux.Installer(true);
        Action photo = () => { scene.InvalidateVisual(); racine.Measure(new Size(win.Width, win.Height)); racine.Arrange(new Rect(0, 0, win.Width, win.Height)); racine.UpdateLayout(); var b = new RenderTargetBitmap((int)win.Width, (int)win.Height, 96, 96, PixelFormats.Pbgra32); b.Render(racine); var c = new BmpBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0))); using (var f = File.Create(Path.Combine(dir, "i" + (n++).ToString("000") + ".bmp"))) c.Save(f); };
        const double pas = 1 / 15.0; Aller(0); for (double t = .3; t < 2.4; t += pas) { scene.T = t; photo(); }
        Aller(1); for (double t = 0; t < etapes.Count * Rythme; t += pas) { scene.T = t; scene.Prog = t / (etapes.Count * Rythme); scene.Bulle = etapes[Math.Min(etapes.Count - 1, (int)(t / Rythme))].Bulle; photo(); }
        Aller(2); scene.Prog = 1; for (double t = 0; t < 4; t += pas) { scene.T = t; photo(); }
        Aller(3, "L’application est ouverte. Ferme-la, puis clique sur Réessayer."); scene.T = 1; photo();
    }

    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Title='optimiseur.tiktok' Width='760' Height='560' WindowStyle='None' ResizeMode='NoResize' AllowsTransparency='True' Background='Transparent' WindowStartupLocation='CenterScreen' FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='15' Foreground='#0B0B0C'>
 <Window.Resources>
  <Style x:Key='Pilule' TargetType='Button'><Setter Property='Cursor' Value='Hand'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FontSize' Value='16'/><Setter Property='Background' Value='#0B0B0C'/><Setter Property='Foreground' Value='White'/><Setter Property='BorderBrush' Value='#0B0B0C'/><Setter Property='Padding' Value='30,11,30,13'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
   <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='B' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='24' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.78'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='#8A8A90'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Claire' TargetType='Button' BasedOn='{StaticResource Pilule}'><Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#0B0B0C'/><Setter Property='BorderBrush' Value='#E4E4E7'/></Style>
  <Style TargetType='CheckBox'><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><Border x:Name='C' Width='22' Height='22' CornerRadius='7' Background='White' BorderBrush='#C9C9CF' BorderThickness='1.5'><Path x:Name='V' Data='M 0,4.5 L 4,8.5 L 11,0' Stroke='White' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ContentPresenter Margin='10,0,0,1' VerticalAlignment='Center'/></StackPanel><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='C' Property='Background' Value='#0B0B0C'/><Setter TargetName='C' Property='BorderBrush' Value='#0B0B0C'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='C' Property='BorderBrush' Value='#8A8A90'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
 </Window.Resources>
 <Grid><Border Margin='24' CornerRadius='30' Background='White'><Border.Effect><DropShadowEffect BlurRadius='30' ShadowDepth='6' Direction='270' Opacity='0.22'/></Border.Effect></Border>
  <Border Margin='24' CornerRadius='30' BorderBrush='#E4E4E7' BorderThickness='1'><Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#FFFFFF' Offset='0.3'/><GradientStop Color='#F1F1F3' Offset='0.7'/><GradientStop Color='#FFFFFF' Offset='1'/></LinearGradientBrush></Border.Background>
   <DockPanel>
    <Grid x:Name='Haut' DockPanel.Dock='Top' Height='62' Background='#01FFFFFF'><TextBlock FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='18' FontWeight='Black' VerticalAlignment='Center' Margin='32,6,0,0'>optimiseur<Run Foreground='#8A8A90' Text='.tiktok'/></TextBlock><Button x:Name='Croix' Content='✕' ToolTip='Fermer' AutomationProperties.Name='Fermer la fenêtre' Style='{StaticResource Claire}' Background='Transparent' BorderBrush='Transparent' Padding='13,8' FontSize='14' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,6,16,0'/></Grid>
    <Grid DockPanel.Dock='Bottom' Margin='32,0,28,26'><StackPanel x:Name='Options' VerticalAlignment='Center' HorizontalAlignment='Left'><CheckBox x:Name='Bureau' IsChecked='True' Content='Icône sur le bureau'/></StackPanel><StackPanel Orientation='Horizontal' HorizontalAlignment='Right'><Button x:Name='Non' Content='Annuler' Style='{StaticResource Claire}' Padding='22,11,22,13' Margin='0,0,10,0'/><Button x:Name='Ok' Content='Installer' IsDefault='True' Style='{StaticResource Pilule}'/></StackPanel></Grid>
    <StackPanel Margin='32,4,32,0'><TextBlock x:Name='Titre' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='38' FontWeight='Bold'/><TextBlock x:Name='Texte' Foreground='#5C5C63' FontSize='16' TextWrapping='Wrap' Margin='2,4,0,0'/><Border x:Name='Place' Margin='-20,30,-20,0'/></StackPanel>
   </DockPanel></Border></Grid></Window>";
}
