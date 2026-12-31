using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Phase : lecture -> pret -> attente -> cours -> fini | erreur
public class Travail : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    void N(string p) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }
    public string Entree, Sortie; public int Debit; public volatile bool Stop; internal Moteur M = new Moteur();
    public string Nom { get; set; }
    string etat = "Lecture du fichier…"; public string Etat { get { return etat; } set { etat = value; N("Etat"); } }
    string phase = "lecture"; public string Phase { get { return phase; } set { phase = value; N("Phase"); } }
    string bilan = ""; public string Bilan { get { return bilan; } set { bilan = value; N("Bilan"); } }
    double av; public double Avance { get { return av; } set { av = value; N("Avance"); } }
    ImageSource img; public ImageSource Image { get { return img; } set { img = value; N("Image"); } }
    public bool Occupe { get { return phase == "attente" || phase == "cours"; } }
}

static class Programme
{
    static readonly string[] Ext = { ".mp4", ".mov", ".m4v", ".mkv", ".avi", ".webm", ".mts", ".m2ts", ".ts", ".wmv", ".3gp", ".mpg", ".mpeg", ".flv" };
    static readonly ObservableCollection<Travail> Liste = new ObservableCollection<Travail>();
    static readonly BlockingCollection<Travail> Attente = new BlockingCollection<Travail>();
    static Window win; static ListBox file; static Button lancer; static FrameworkElement scene;

    static T E<T>(string n) where T : class { return win.FindName(n) as T; }
    // Vidéos\optimizer.tiktok : créé au lancement, avec un dossier par conversion.
    static readonly string Racine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "optimizer.tiktok");
    static string NouveauDossier(string video)
    {
        string n = Path.GetFileNameWithoutExtension(video).TrimEnd(' ', '.'); if (n == "") n = "video";
        string d = Path.Combine(Racine, n); for (int i = 2; Directory.Exists(d) || File.Exists(d); i++) d = Path.Combine(Racine, n + " (" + i + ")");
        Directory.CreateDirectory(d); return d;
    }
    static void Convertir(Travail t)
    {
        string d = NouveauDossier(t.Entree), copie = Path.Combine(d, "non optimisée" + Path.GetExtension(t.Entree)); bool ok = false;
        t.Sortie = Path.Combine(d, "optimisée.mp4");
        try
        {
            t.M.Process_(t.Entree, t.Sortie, t.Debit, (p, s) => { t.Avance = Math.Min(p, 0.98); t.Etat = p >= 1 ? "Copie de la vidéo de base…" : s; });
            File.Copy(t.Entree, copie); File.SetAttributes(copie, FileAttributes.Normal);
            if (t.Stop) throw new OperationCanceledException();
            ok = true;
        }
        finally
        {
            // Conversion ratée ou annulée : on ne laisse pas de dossier incomplet.
            if (!ok) try { File.Delete(t.Sortie); File.Delete(copie); Directory.Delete(d); } catch (Exception) { }
        }
    }

    [STAThread]
    static int Main(string[] a)
    {
        bool ff = Moteur.FindFfmpeg();
        if (a.Length >= 3 && a[0] == "--cli")
        {
            try { var m = new Moteur(); m.Process_(a[1], a[2], a.Length > 3 ? int.Parse(a[3]) : 20, (p, s) => { }); File.WriteAllText(a[2] + ".log", "OK " + m.EncoderUsed + "\n" + m.LastArgs); return 0; }
            catch (Exception x) { File.WriteAllText(a[2] + ".log", "ERREUR " + x); return 1; }
        }
        if (!ff) { MessageBox.Show("Le fichier outils\\ffmpeg.exe est introuvable.\nGarde le dossier « outils » à côté de l’application.", "optimiseur.tiktok"); return 1; }
        try { Directory.CreateDirectory(Racine); } catch (Exception x) { MessageBox.Show("Impossible de créer le dossier " + Racine + "\n" + x.Message, "optimiseur.tiktok"); return 1; }
        win = (Window)XamlReader.Parse(Xaml);
        file = E<ListBox>("File"); file.ItemsSource = Liste; lancer = E<Button>("Lancer"); scene = E<FrameworkElement>("Scene"); var zone = E<Border>("Zone");
        file.SelectionChanged += (s, e) => Rafraichir();
        win.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        win.DragEnter += (s, e) => zone.Tag = "survol"; win.DragLeave += (s, e) => zone.Tag = null;
        win.Drop += (s, e) => { zone.Tag = null; var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) Ajouter(f); };
        E<Button>("Choisir").Click += (s, e) => Parcourir(); E<Button>("Ajouter").Click += (s, e) => Parcourir();
        zone.MouseLeftButtonUp += (s, e) => { if (Courant == null) Parcourir(); };
        lancer.Click += (s, e) => Lancer();
        E<Button>("Dossier").Click += (s, e) => { if (Courant != null) Process.Start("explorer.exe", "/select,\"" + Courant.Sortie + "\""); };
        E<Button>("Fermer").Click += (s, e) =>
        {
            var t = Courant; if (t == null) return;
            t.Stop = true; if (t.Phase != "fini") t.M.Cancel();
            int i = file.SelectedIndex; Liste.Remove(t); if (Liste.Count > 0) file.SelectedIndex = Math.Min(i, Liste.Count - 1); Rafraichir();
        };
        win.Closing += (s, e) =>
        {
            if (Liste.Any(t => t.Occupe) && MessageBox.Show(win, "Une vidéo est en cours. Quitter quand même ?", "optimiseur.tiktok", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            foreach (var t in Liste) { t.Stop = true; t.M.Cancel(); }
        };
        new Thread(Boucle) { IsBackground = true }.Start();
        Rafraichir(); if (a.Length == 3 && a[0] == "--capture") { Captures(a[1], a[2]); return 0; }
        if (a.Length > 0) win.Loaded += (s, e) => Ajouter(a);
        new Application().Run(win); return 0;
    }

    static Travail Courant { get { return file.SelectedItem as Travail; } }

    static void Rafraichir()
    {
        var t = Courant; scene.DataContext = t;
        E<UIElement>("Accueil").Visibility = t == null ? Visibility.Visible : Visibility.Collapsed;
        E<UIElement>("Pied").Visibility = t != null ? Visibility.Visible : Visibility.Collapsed;
        file.Visibility = Liste.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        int n = Liste.Count(x => x.Phase == "pret");
        lancer.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        lancer.Content = n > 1 ? "Optimiser les " + n + " vidéos" : "Optimiser";
    }
    static void Ui(Action a) { win.Dispatcher.BeginInvoke(a); }

    static void Parcourir()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Choisir des vidéos", Filter = "Vidéos|" + string.Join(";", Ext.Select(x => "*" + x)) + "|Tous les fichiers|*.*" };
        if (d.ShowDialog(win) == true) Ajouter(d.FileNames);
    }

    static void Ajouter(IEnumerable<string> chemins)
    {
        Travail premier = null;
        foreach (var c in chemins.SelectMany(c => Directory.Exists(c) ? Directory.GetFiles(c).Where(x => Ext.Contains(Path.GetExtension(x).ToLowerInvariant())) : new[] { c }).Where(File.Exists))
        {
            var t = new Travail { Entree = c, Nom = Path.GetFileName(c) }; Liste.Add(t); if (premier == null) premier = t;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    var i = t.M.Probe(t.Entree); string r = i.Resume(); BitmapImage b = null;
                    var png = t.M.Apercu(t.Entree, i);
                    if (png != null) { b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(png); b.EndInit(); b.Freeze(); }
                    Ui(() => { t.Image = b; t.Etat = r + " · " + Taille(t.Entree); t.Phase = "pret"; Rafraichir(); });
                }
                catch (OperationCanceledException) { }
                catch (Exception x) { Ui(() => { t.Etat = x.Message; t.Phase = "erreur"; Rafraichir(); }); }
            });
        }
        if (premier != null) file.SelectedItem = premier; Rafraichir();
    }

    static void Lancer()
    {
        int debit = new[] { "Standard", "Haute", "Legere" }.Select(n => E<RadioButton>(n)).Where(r => r.IsChecked == true).Select(r => int.Parse((string)r.Tag)).First();
        foreach (var t in Liste.Where(x => x.Phase == "pret").ToList()) { t.Debit = debit; t.Phase = "attente"; t.Etat = "En attente"; Attente.Add(t); }
        Rafraichir();
    }

    static void Boucle()
    {
        foreach (var x in Attente.GetConsumingEnumerable())
        {
            var t = x; if (t.Stop) continue;
            Ui(() => { t.Phase = "cours"; if (Courant == null || !Courant.Occupe) file.SelectedItem = t; });
            try
            {
                Convertir(t);
                string b = Taille(t.Entree) + " → " + Taille(t.Sortie) + "\nVidéos › optimizer.tiktok › " + Path.GetFileName(Path.GetDirectoryName(t.Sortie));
                Ui(() => { t.Etat = "Terminé"; t.Bilan = b; t.Phase = "fini"; Rafraichir(); });
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Ui(() => { t.Etat = e.Message; t.Phase = "erreur"; Rafraichir(); }); }
        }
    }
    // Images de la page GitHub, dessinées sans ouvrir de fenêtre.
    static void Captures(string dir, string video)
    {
        Directory.CreateDirectory(dir); var racine = (FrameworkElement)win.Content; win.Content = null; racine.Resources = win.Resources;
        System.Windows.Documents.TextElement.SetFontFamily(racine, win.FontFamily); System.Windows.Documents.TextElement.SetFontSize(racine, win.FontSize);
        racine.Width = 980; var defil = racine as ScrollViewer ?? LogicalTreeHelper.GetChildren(racine).OfType<ScrollViewer>().First(); defil.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        Action<string> photo = nom =>
        {
            racine.Height = double.NaN; win.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background); racine.InvalidateMeasure(); racine.Measure(new Size(980, double.PositiveInfinity)); int haut = (int)Math.Ceiling(racine.DesiredSize.Height / 2) * 2;
            var r = new Rect(0, 0, 980, haut); racine.Height = haut;
            for (int k = 0; k < 3; k++) { win.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background); racine.InvalidateMeasure(); racine.Measure(r.Size); racine.Arrange(r); racine.UpdateLayout(); }
            var b = new RenderTargetBitmap(1470, haut * 3 / 2, 144, 144, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var g = v.RenderOpen()) g.DrawRectangle(win.Background, null, r); b.Render(v); b.Render(racine);
            v = new DrawingVisual(); using (var g = v.RenderOpen()) { g.PushClip(new RectangleGeometry(r, 26, 26)); g.DrawImage(b, r); g.Pop(); g.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(214, 214, 219)), 2), new Rect(1, 1, r.Width - 2, r.Height - 2), 25, 25); }
            var z = new RenderTargetBitmap(1470, haut * 3 / 2, 144, 144, PixelFormats.Pbgra32); z.Render(v); var c = new PngBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(z)); using (var f = File.Create(Path.Combine(dir, nom + ".png"))) c.Save(f);
        };
        photo("accueil");
        var x = new Travail { Entree = video, Nom = Path.GetFileName(video) }; var i = x.M.Probe(video); var im = new BitmapImage(); im.BeginInit(); im.StreamSource = new MemoryStream(x.M.Apercu(video, i)); im.CacheOption = BitmapCacheOption.OnLoad; im.EndInit();
        x.Image = im; x.Etat = i.Resume() + " · " + Taille(video); x.Phase = "pret"; Liste.Add(x); file.SelectedItem = x; Rafraichir(); photo("pret");
        x.Phase = "cours"; x.Avance = .62; x.Etat = "Compression 62 % · encore 9 s"; Rafraichir(); photo("conversion");
        x.Etat = "Terminé"; x.Bilan = "Vidéos › optimizer.tiktok › " + Path.GetFileNameWithoutExtension(video); x.Phase = "fini"; Rafraichir(); photo("termine");
    }
    static string Taille(string f) { return (new FileInfo(f).Length / 1e6).ToString("0.#") + " Mo"; }

    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
 Title='optimiseur.tiktok' Width='980' Height='900' MinWidth='720' MinHeight='560' AllowDrop='True' FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='15' Foreground='#0B0B0C' WindowStartupLocation='CenterScreen' UseLayoutRounding='True' TextOptions.TextFormattingMode='Ideal'>
 <Window.Background><LinearGradientBrush StartPoint='0,0' EndPoint='1,0.6'><GradientStop Color='#FFFFFF' Offset='0.2'/><GradientStop Color='#F3F3F4' Offset='0.6'/><GradientStop Color='#FFFFFF' Offset='1'/></LinearGradientBrush></Window.Background>
 <Window.Resources>
  <DropShadowEffect x:Key='Ombre' BlurRadius='28' ShadowDepth='6' Direction='270' Opacity='0.12'/>
  <Style x:Key='Pilule' TargetType='Button'><Setter Property='Cursor' Value='Hand'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Background' Value='#0B0B0C'/><Setter Property='Foreground' Value='White'/><Setter Property='BorderBrush' Value='#0B0B0C'/><Setter Property='Padding' Value='20,9,20,10'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
   <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='B' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='22' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
    <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.78'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='#8A8A90'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Claire' TargetType='Button' BasedOn='{StaticResource Pilule}'><Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#0B0B0C'/><Setter Property='BorderBrush' Value='#E4E4E7'/></Style>
  <Style x:Key='Moteur' TargetType='RadioButton'><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Foreground' Value='#0B0B0C'/>
   <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'><Border x:Name='B' CornerRadius='29' Height='58' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
    <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#F4F4F5'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='B' Property='Background' Value='#0B0B0C'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='#8A8A90'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Coche' TargetType='TextBlock'><Setter Property='Foreground' Value='#5C5C63'/><Setter Property='FontSize' Value='14'/><Setter Property='Margin' Value='16,0,0,0'/></Style>
 </Window.Resources>
 <Grid>
  <ScrollViewer VerticalScrollBarVisibility='Auto' Focusable='False'><StackPanel Margin='28,112,28,36' MaxWidth='900'>
   <TextBlock FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='42' FontWeight='Bold' LineHeight='46' LineStackingStrategy='BlockLineHeight'>Optimiseur<LineBreak/>pour TikTok</TextBlock>
   <TextBlock Text='Choisis une qualité, puis ajoute ta vidéo.' Foreground='#5C5C63' FontSize='16' Margin='2,10,0,24'/>
   <Border CornerRadius='32' BorderBrush='#E4E4E7' BorderThickness='1' Background='White' Padding='18'><StackPanel>
     <Grid><Border CornerRadius='33' Background='White' Effect='{StaticResource Ombre}'/><Border CornerRadius='33' Background='White' Padding='4'><UniformGrid Rows='1'>
       <RadioButton x:Name='Standard' Tag='20' IsChecked='True' GroupName='q' Style='{StaticResource Moteur}'><StackPanel><TextBlock Text='Standard' FontWeight='Bold' FontSize='16' HorizontalAlignment='Center'/><TextBlock Text='20 Mb/s' FontSize='13' Opacity='0.7' HorizontalAlignment='Center'/></StackPanel></RadioButton>
       <RadioButton x:Name='Haute' Tag='35' GroupName='q' Style='{StaticResource Moteur}'><StackPanel><TextBlock Text='Haute' FontWeight='Bold' FontSize='16' HorizontalAlignment='Center'/><TextBlock Text='35 Mb/s' FontSize='13' Opacity='0.7' HorizontalAlignment='Center'/></StackPanel></RadioButton>
       <RadioButton x:Name='Legere' Tag='12' GroupName='q' Style='{StaticResource Moteur}'><StackPanel><TextBlock Text='Légère' FontWeight='Bold' FontSize='16' HorizontalAlignment='Center'/><TextBlock Text='12 Mb/s' FontSize='13' Opacity='0.7' HorizontalAlignment='Center'/></StackPanel></RadioButton>
     </UniformGrid></Border></Grid>
     <WrapPanel HorizontalAlignment='Center' Margin='0,20,0,20'><TextBlock Text='Gratuit et illimité' FontWeight='SemiBold' FontSize='14'/><TextBlock Text='✓ Jusqu’à 4K' Style='{StaticResource Coche}'/><TextBlock Text='✓ 120 images/seconde' Style='{StaticResource Coche}'/><TextBlock Text='✓ Tout reste sur ton PC' Style='{StaticResource Coche}'/></WrapPanel>
     <Border x:Name='Scene' CornerRadius='28' Background='#F6F6F7' Padding='14'><StackPanel>
       <Border x:Name='Zone' CornerRadius='20' Height='360'><Border.Style><Style TargetType='Border'><Setter Property='Background' Value='#000000'/><Style.Triggers><Trigger Property='Tag' Value='survol'><Setter Property='Background' Value='#2A2A2E'/></Trigger></Style.Triggers></Style></Border.Style>
        <Grid><Border CornerRadius='20'><Border.Background><ImageBrush ImageSource='{Binding Image}' Stretch='Uniform'/></Border.Background></Border>
         <StackPanel x:Name='Accueil' VerticalAlignment='Center' HorizontalAlignment='Center'><TextBlock Text='Dépose ta vidéo ici' Foreground='White' FontSize='20' FontWeight='SemiBold' HorizontalAlignment='Center'/><TextBlock Text='MP4, MOV, MKV, AVI, WEBM' Foreground='#9A9AA1' FontSize='14' Margin='0,6,0,20' HorizontalAlignment='Center'/><Button x:Name='Choisir' Content='Choisir une vidéo' Style='{StaticResource Claire}' HorizontalAlignment='Center'/></StackPanel></Grid></Border>
       <Grid x:Name='Pied' Margin='8,14,4,2'><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <StackPanel VerticalAlignment='Center' Margin='0,0,16,0'><TextBlock Text='{Binding Nom}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
         <TextBlock Text='{Binding Etat}' FontSize='13.5' Margin='0,2,0,0' TextWrapping='Wrap'><TextBlock.Style><Style TargetType='TextBlock'><Setter Property='Foreground' Value='#6B6B72'/><Style.Triggers><DataTrigger Binding='{Binding Phase}' Value='erreur'><Setter Property='Foreground' Value='#B42318'/></DataTrigger></Style.Triggers></Style></TextBlock.Style></TextBlock></StackPanel>
        <Button x:Name='Ajouter' Grid.Column='1' Content='Ajouter' Style='{StaticResource Claire}' Padding='16,6,16,7'/>
        <Button x:Name='Fermer' Grid.Column='2' Content='✕' ToolTip='Retirer cette vidéo' AutomationProperties.Name='Retirer cette vidéo' Style='{StaticResource Claire}' Background='Transparent' BorderBrush='Transparent' Padding='12,6' Margin='4,0,0,0'/></Grid>
      </StackPanel></Border>
     <StackPanel DataContext='{Binding DataContext, ElementName=Scene}'>
      <ProgressBar Height='6' Margin='8,22,8,6' Maximum='1' Value='{Binding Avance, Mode=OneWay}'><ProgressBar.Style><Style TargetType='ProgressBar'><Setter Property='Visibility' Value='Collapsed'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ProgressBar'><Grid><Border x:Name='PART_Track' CornerRadius='3' Background='#D9D9DD'/><Border x:Name='PART_Indicator' CornerRadius='3' Background='#0B0B0C' HorizontalAlignment='Left'/></Grid></ControlTemplate></Setter.Value></Setter><Style.Triggers><DataTrigger Binding='{Binding Phase}' Value='cours'><Setter Property='Visibility' Value='Visible'/></DataTrigger></Style.Triggers></Style></ProgressBar.Style></ProgressBar>
      <StackPanel HorizontalAlignment='Center' Margin='0,20,0,8'><StackPanel.Style><Style TargetType='StackPanel'><Setter Property='Visibility' Value='Collapsed'/><Style.Triggers><DataTrigger Binding='{Binding Phase}' Value='fini'><Setter Property='Visibility' Value='Visible'/></DataTrigger></Style.Triggers></Style></StackPanel.Style>
       <Border Width='60' Height='60' CornerRadius='30' Background='#0B0B0C' HorizontalAlignment='Center'><Path Data='M 0,8 L 8,16 L 23,0' Stroke='White' StrokeThickness='2.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
       <TextBlock Text='Ta vidéo est prête' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='28' FontWeight='Bold' HorizontalAlignment='Center' Margin='0,12,0,4'/>
       <TextBlock Text='{Binding Bilan}' Foreground='#6B6B72' HorizontalAlignment='Center' TextWrapping='Wrap' TextAlignment='Center'/>
       <Button x:Name='Dossier' Content='Ouvrir le dossier' Style='{StaticResource Pilule}' HorizontalAlignment='Center' Margin='0,18,0,0'/></StackPanel>
     </StackPanel>
     <Button x:Name='Lancer' Content='Optimiser' Style='{StaticResource Pilule}' FontSize='16' Padding='40,11,40,13' HorizontalAlignment='Center' Margin='0,20,0,4'/>
     <ListBox x:Name='File' BorderThickness='0' Background='Transparent' Margin='0,18,0,0' ScrollViewer.VerticalScrollBarVisibility='Disabled' ScrollViewer.HorizontalScrollBarVisibility='Disabled'>
      <ListBox.ItemContainerStyle><Style TargetType='ListBoxItem'><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='B' CornerRadius='16' Padding='18,10' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#FAFAFA'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='B' Property='Background' Value='#F1F1F3'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style></ListBox.ItemContainerStyle>
      <ListBox.ItemTemplate><DataTemplate><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions><TextBlock Text='{Binding Nom}' FontWeight='SemiBold' FontSize='14' TextTrimming='CharacterEllipsis'/><TextBlock Grid.Column='1' Text='{Binding Etat}' FontSize='13' Foreground='#6B6B72' HorizontalAlignment='Right' TextTrimming='CharacterEllipsis'/></Grid></DataTemplate></ListBox.ItemTemplate></ListBox>
   </StackPanel></Border>
  </StackPanel></ScrollViewer>
  <Grid VerticalAlignment='Top' Margin='18,18,18,0' Height='58' MaxWidth='940'><Border CornerRadius='29' Background='White' Effect='{StaticResource Ombre}'/><Border CornerRadius='29' Background='#FCFFFFFF' BorderBrush='#E4E4E7' BorderThickness='1' Padding='24,0'><TextBlock FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='21' FontWeight='Black' VerticalAlignment='Center'>optimiseur<Run Foreground='#8A8A90' Text='.tiktok'/></TextBlock></Border></Grid>
 </Grid></Window>";
}
