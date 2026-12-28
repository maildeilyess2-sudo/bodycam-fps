using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;

namespace BodycamLauncher
{
    public class GameInfo
    {
        public string version { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
        public string notes { get; set; }
    }

    static class Config
    {
        // Adresse du fichier version.json en ligne. build.ps1 peut la remplacer.
        public const string DefaultVersionUrl = "@@VERSION_URL@@";

        public static string VersionUrl = DefaultVersionUrl;
        public static string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BodycamFPS");

        // Un fichier launcher.ini à côté du .exe peut changer ces valeurs (pratique pour tester).
        public static void Load()
        {
            string ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launcher.ini");
            if (!File.Exists(ini)) return;
            foreach (string line in File.ReadAllLines(ini))
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string key = line.Substring(0, i).Trim();
                string value = line.Substring(i + 1).Trim();
                if (key == "version_url") VersionUrl = value;
                if (key == "install_dir") InstallDir = value;
            }
        }

        public static string GameExe { get { return Path.Combine(InstallDir, "BodycamFPS.exe"); } }
        public static string PartFile { get { return Path.Combine(InstallDir, "download.part"); } }
        public static string InstalledFile { get { return Path.Combine(InstallDir, "installed.json"); } }
    }

    static class Updater
    {
        static HttpWebRequest Request(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "GameLauncher";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;
            return req;
        }

        public static GameInfo Parse(string json)
        {
            var info = new JavaScriptSerializer().Deserialize<GameInfo>(json);
            if (info == null || String.IsNullOrEmpty(info.version) || String.IsNullOrEmpty(info.url)
                || String.IsNullOrEmpty(info.sha256) || info.size <= 0)
                throw new InvalidDataException("version.json incomplet");
            return info;
        }

        public static GameInfo FetchRemote()
        {
            using (var res = Request(Config.VersionUrl).GetResponse())
            using (var reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                return Parse(reader.ReadToEnd());
        }

        // Version installée, ou null si le jeu est absent ou abîmé.
        public static GameInfo ReadInstalled()
        {
            try
            {
                var info = Parse(File.ReadAllText(Config.InstalledFile));
                var exe = new FileInfo(Config.GameExe);
                return exe.Exists && exe.Length == info.size ? info : null;
            }
            catch (Exception) { return null; }
        }

        // Télécharge (avec reprise), vérifie, puis remplace l'ancien jeu.
        public static void Install(GameInfo info, Action<long> progress, Action verifying, Func<bool> cancelled)
        {
            Directory.CreateDirectory(Config.InstallDir);
            string part = Config.PartFile;
            string partId = part + ".id";

            // Un morceau qui vient d'une autre version ne doit pas être réutilisé.
            if (!File.Exists(partId) || File.ReadAllText(partId) != info.sha256)
            {
                File.Delete(part);
                File.WriteAllText(partId, info.sha256);
            }

            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > info.size) { File.Delete(part); have = 0; }

            long missing = info.size - have;
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Config.InstallDir)));
            if (drive.AvailableFreeSpace < missing + 100L * 1024 * 1024)
                throw new IOException("Pas assez de place sur le disque " + drive.Name);

            if (missing > 0)
            {
                var req = Request(info.url);
                if (have > 0) req.AddRange(have);
                using (var res = (HttpWebResponse)req.GetResponse())
                {
                    if (res.StatusCode != HttpStatusCode.PartialContent) have = 0;
                    using (var input = res.GetResponseStream())
                    using (var output = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create))
                    {
                        var buffer = new byte[1 << 17];
                        int n;
                        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (cancelled()) { req.Abort(); throw new OperationCanceledException(); }
                            output.Write(buffer, 0, n);
                            have += n;
                            progress(have);
                        }
                    }
                }
            }

            if (have < info.size) throw new IOException("Téléchargement coupé, clique pour reprendre");

            verifying();
            string hash;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(part))
                hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            if (!String.Equals(hash, info.sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(part);
                throw new InvalidDataException("Fichier abîmé, clique pour recommencer");
            }

            File.Delete(Config.GameExe);
            File.Move(part, Config.GameExe);
            File.WriteAllText(Config.InstalledFile, new JavaScriptSerializer().Serialize(info));
            File.Delete(partId);
        }
    }

    class Launcher
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Bodycam FPS Launcher' Width='1040' Height='640' ResizeMode='CanMinimize'
        WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        WindowStartupLocation='CenterScreen' FontFamily='Segoe UI' UseLayoutRounding='True'>
  <Window.Resources>
    <Style x:Key='Base' TargetType='Button'>
      <Setter Property='Foreground' Value='White'/>
      <Setter Property='Background' Value='#22FFFFFF'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Grid>
              <Border Background='{TemplateBinding Background}' CornerRadius='8'/>
              <Border x:Name='glow' Background='White' CornerRadius='8' Opacity='0'/>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='glow' Property='Opacity' Value='0.14'/></Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter TargetName='glow' Property='Opacity' Value='0.26'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='Big' TargetType='Button' BasedOn='{StaticResource Base}'>
      <Setter Property='FontSize' Value='18'/>
      <Setter Property='FontWeight' Value='Bold'/>
      <Setter Property='Height' Value='60'/>
      <Setter Property='Padding' Value='28,0'/>
    </Style>
    <Style x:Key='Chrome' TargetType='Button' BasedOn='{StaticResource Base}'>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Width' Value='40'/>
      <Setter Property='Height' Value='32'/>
      <Setter Property='FontSize' Value='11'/>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
    </Style>
    <Style TargetType='ProgressBar'>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ProgressBar'>
            <Grid>
              <Border x:Name='PART_Track' Background='#26FFFFFF' CornerRadius='4'/>
              <Border x:Name='PART_Indicator' HorizontalAlignment='Left' CornerRadius='4'>
                <Border.Background>
                  <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                    <GradientStop Color='#FF1F9D45' Offset='0'/>
                    <GradientStop Color='#FF6BFF8F' Offset='1'/>
                  </LinearGradientBrush>
                </Border.Background>
              </Border>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsIndeterminate' Value='True'>
                <Trigger.EnterActions>
                  <BeginStoryboard x:Name='pulse'>
                    <Storyboard>
                      <DoubleAnimation Storyboard.TargetName='PART_Indicator' Storyboard.TargetProperty='Opacity'
                                       From='1' To='0.25' Duration='0:0:0.7' AutoReverse='True' RepeatBehavior='Forever'/>
                    </Storyboard>
                  </BeginStoryboard>
                </Trigger.EnterActions>
                <Trigger.ExitActions><StopStoryboard BeginStoryboardName='pulse'/></Trigger.ExitActions>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Border x:Name='Root' CornerRadius='14' BorderBrush='#33FFFFFF' BorderThickness='1'>
    <Border.Background>
      <RadialGradientBrush Center='0.75,0.35' GradientOrigin='0.75,0.35' RadiusX='0.8' RadiusY='1'>
        <GradientStop Color='#FF2B3A3F' Offset='0'/>
        <GradientStop Color='#FF12181B' Offset='0.55'/>
        <GradientStop Color='#FF07090A' Offset='1'/>
      </RadialGradientBrush>
    </Border.Background>
    <Grid>
      <!-- lignes de camera -->
      <Rectangle IsHitTestVisible='False' Margin='2'>
        <Rectangle.Fill>
          <DrawingBrush TileMode='Tile' Viewport='0,0,4,4' ViewportUnits='Absolute'>
            <DrawingBrush.Drawing>
              <GeometryDrawing Brush='#0AFFFFFF'>
                <GeometryDrawing.Geometry><RectangleGeometry Rect='0,0,4,1'/></GeometryDrawing.Geometry>
              </GeometryDrawing>
            </DrawingBrush.Drawing>
          </DrawingBrush>
        </Rectangle.Fill>
      </Rectangle>

      <!-- viseur -->
      <Canvas Width='360' Height='360' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,70,60,0' IsHitTestVisible='False'>
        <Ellipse Width='360' Height='360' Stroke='#14FFFFFF' StrokeThickness='1'/>
        <Ellipse Canvas.Left='50' Canvas.Top='50' Width='260' Height='260' Stroke='#22FFFFFF' StrokeThickness='14' StrokeDashArray='0.1,0.5'/>
        <Ellipse Canvas.Left='95' Canvas.Top='95' Width='170' Height='170' Stroke='#30FFFFFF' StrokeThickness='1'/>
        <Ellipse Canvas.Left='135' Canvas.Top='135' Width='90' Height='90' Stroke='#553DDC6A' StrokeThickness='2'/>
        <Ellipse Canvas.Left='176' Canvas.Top='176' Width='8' Height='8' Fill='#FF3DDC6A'/>
        <Path Stroke='#40FFFFFF' StrokeThickness='1' Data='M180,20 V120 M180,240 V340 M20,180 H120 M240,180 H340'/>
      </Canvas>
      <Path Stroke='#66FFFFFF' StrokeThickness='2' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='20,52,0,0' Data='M0,26 V0 H26'/>
      <Path Stroke='#66FFFFFF' StrokeThickness='2' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,52,20,0' Data='M0,0 H26 V26'/>

      <Grid>
        <Grid.RowDefinitions>
          <RowDefinition Height='44'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/>
        </Grid.RowDefinitions>

        <Grid x:Name='TitleBar' Background='Transparent'>
          <StackPanel Orientation='Horizontal' VerticalAlignment='Center' Margin='22,0,0,0'>
            <Ellipse x:Name='RecDot' Width='10' Height='10' Fill='#FFFF3B30' Margin='0,0,8,0'/>
            <TextBlock Text='REC' Foreground='White' FontSize='12' FontWeight='Bold' Margin='0,0,14,0'/>
            <TextBlock x:Name='ClockText' Foreground='#99FFFFFF' FontSize='12' FontFamily='Consolas' VerticalAlignment='Center'/>
          </StackPanel>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,0,8,0'>
            <Button x:Name='MinButton' Style='{StaticResource Chrome}' Content='&#xE921;'/>
            <Button x:Name='CloseButton' Style='{StaticResource Chrome}' Content='&#xE8BB;'/>
          </StackPanel>
        </Grid>

        <StackPanel Grid.Row='1' Margin='56,34,0,0' HorizontalAlignment='Left' Width='520'>
          <TextBlock Text='F P S   T A C T I Q U E' Foreground='#FF3DDC6A' FontSize='13' FontWeight='Bold'/>
          <TextBlock Text='BODYCAM' Foreground='White' FontSize='86' FontWeight='Black' FontFamily='Segoe UI Black' Margin='-4,0,0,-22'/>
          <TextBlock Text='FPS' Foreground='#FF3DDC6A' FontSize='86' FontWeight='Black' FontFamily='Segoe UI Black' Margin='-4,0,0,0'/>
          <Border Background='#1FFFFFFF' CornerRadius='13' Padding='12,4' HorizontalAlignment='Left' Margin='0,4,0,0'>
            <TextBlock x:Name='VersionText' Foreground='#FFE5EAEC' FontSize='13'/>
          </Border>
          <StackPanel x:Name='NotesPanel' Margin='0,22,0,0'>
            <TextBlock Text='NOUVEAUTÉS' Foreground='#80FFFFFF' FontSize='11' FontWeight='Bold' Margin='0,0,0,4'/>
            <TextBlock x:Name='NotesText' Foreground='#FFD5DBDF' FontSize='15' TextWrapping='Wrap' MaxHeight='62' TextTrimming='CharacterEllipsis'/>
          </StackPanel>
        </StackPanel>

        <Border Grid.Row='2' Background='#B3000000' CornerRadius='0,0,13,13' Padding='56,22,40,28'>
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <StackPanel VerticalAlignment='Center' Margin='0,0,32,0'>
              <TextBlock x:Name='StatusText' Foreground='White' FontSize='15' TextWrapping='Wrap'/>
              <ProgressBar x:Name='Bar' Height='8' Maximum='1' Margin='0,12,0,0' Visibility='Collapsed'/>
            </StackPanel>
            <StackPanel Grid.Column='1' Orientation='Horizontal'>
              <Button x:Name='SecondButton' AutomationProperties.AutomationId='SecondButton' Style='{StaticResource Big}' MinWidth='140' Margin='0,0,12,0' Visibility='Collapsed'/>
              <Button x:Name='MainButton' AutomationProperties.AutomationId='MainButton' Style='{StaticResource Big}' MinWidth='260' Background='#FF16873A'/>
            </StackPanel>
          </Grid>
        </Border>
      </Grid>
    </Grid>
  </Border>
</Window>";

        Window window;
        TextBlock versionText, notesText, statusText;
        ProgressBar bar;
        Button main, second;
        Action mainAction, secondAction;
        GameInfo installed, remote;
        volatile bool cancel;
        bool busy;

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "BodycamFPSLauncher", out first))
            {
                if (!first) return;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                Config.Load();
                new Launcher().Run();
            }
        }

        void Run()
        {
            window = (Window)XamlReader.Parse(Xaml);
            versionText = (TextBlock)window.FindName("VersionText");
            notesText = (TextBlock)window.FindName("NotesText");
            statusText = (TextBlock)window.FindName("StatusText");
            bar = (ProgressBar)window.FindName("Bar");
            main = (Button)window.FindName("MainButton");
            second = (Button)window.FindName("SecondButton");
            main.Click += delegate { if (mainAction != null) mainAction(); };
            second.Click += delegate { if (secondAction != null) secondAction(); };
            ((FrameworkElement)window.FindName("TitleBar")).MouseLeftButtonDown += delegate { window.DragMove(); };
            ((Button)window.FindName("MinButton")).Click += delegate { window.WindowState = WindowState.Minimized; };
            ((Button)window.FindName("CloseButton")).Click += delegate { window.Close(); };

            var clockText = (TextBlock)window.FindName("ClockText");
            var dot = (UIElement)window.FindName("RecDot");
            var timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += delegate
            {
                clockText.Text = DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");
                dot.Opacity = dot.Opacity < 1 ? 1 : 0.25;
            };
            timer.Start();
            clockText.Text = DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");

            window.Loaded += delegate { Check(); };
            new Application().Run(window);
        }

        void Ui(Action a) { window.Dispatcher.BeginInvoke(a); }

        static void Background(Action a)
        {
            var t = new Thread(delegate() { a(); });
            t.IsBackground = true;
            t.Start();
        }

        void Buttons(string text, Action action, string text2, Action action2)
        {
            main.Content = text;
            mainAction = action;
            main.IsEnabled = action != null;
            second.Content = text2;
            secondAction = action2;
            second.Visibility = text2 == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void Check()
        {
            installed = Updater.ReadInstalled();
            statusText.Text = "Recherche de mises à jour...";
            Buttons("PATIENTE", null, null, null);
            Background(delegate
            {
                GameInfo info = null;
                try { info = Updater.FetchRemote(); }
                catch (Exception) { }
                Ui(delegate { remote = info; Refresh(null); });
            });
        }

        // Choisit les boutons selon ce qui est installé et ce qui est en ligne.
        void Refresh(string message)
        {
            busy = false;
            bar.Visibility = Visibility.Collapsed;
            GameInfo shown = remote ?? installed;
            notesText.Text = shown == null ? "" : shown.notes;
            ((UIElement)window.FindName("NotesPanel")).Visibility =
                String.IsNullOrEmpty(notesText.Text) ? Visibility.Collapsed : Visibility.Visible;
            versionText.Text = installed != null ? "Version installée : " + installed.version
                : remote != null ? "Version " + remote.version + "  •  " + Size(remote.size) : "Version inconnue";

            bool update = installed != null && remote != null
                && !String.Equals(installed.sha256, remote.sha256, StringComparison.OrdinalIgnoreCase);

            if (update)
            {
                statusText.Text = "Mise à jour " + remote.version + " disponible (" + Size(remote.size) + ")";
                Buttons("METTRE À JOUR", Download, "JOUER", Play);
            }
            else if (installed != null)
            {
                statusText.Text = remote == null ? "Hors ligne : impossible de chercher les mises à jour" : "Le jeu est à jour";
                Buttons("▶  JOUER", Play, null, null);
            }
            else if (remote != null)
            {
                statusText.Text = "Prêt à télécharger";
                Buttons("TÉLÉCHARGER", Download, null, null);
            }
            else
            {
                statusText.Text = "Impossible de contacter le serveur. Vérifie ta connexion.";
                Buttons("RÉESSAYER", Check, null, null);
            }
            if (message != null) statusText.Text = message;
        }

        static bool GameRunning()
        {
            foreach (var p in Process.GetProcessesByName("BodycamFPS"))
            {
                try
                {
                    if (String.Equals(p.MainModule.FileName, Path.GetFullPath(Config.GameExe), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (Exception) { }
            }
            return false;
        }

        void Download()
        {
            if (busy) return;
            if (GameRunning()) { statusText.Text = "Ferme le jeu avant de le mettre à jour"; return; }
            busy = true;
            cancel = false;
            GameInfo target = remote;
            bar.Value = 0;
            bar.Visibility = Visibility.Visible;
            statusText.Text = "Connexion...";
            Buttons("TÉLÉCHARGEMENT", null, "PAUSE", delegate { cancel = true; });

            Background(delegate
            {
                var clock = Stopwatch.StartNew();
                long last = -1000, start = -1;
                string message = null;
                try
                {
                    Updater.Install(target,
                        delegate(long done)
                        {
                            long now = clock.ElapsedMilliseconds;
                            if (start < 0) start = done;
                            if (now - last < 200 && done < target.size) return;
                            last = now;
                            double speed = now > 500 ? (done - start) / (now / 1000.0) : 0;
                            Ui(delegate
                            {
                                bar.Value = (double)done / target.size;
                                statusText.Text = String.Format("{0:0} %  •  {1} / {2}", 100.0 * done / target.size, Size(done), Size(target.size))
                                    + (speed > 0 ? "  •  " + Size((long)speed) + "/s" : "");
                            });
                        },
                        delegate
                        {
                            Ui(delegate
                            {
                                bar.IsIndeterminate = true;
                                statusText.Text = "Vérification des fichiers...";
                                second.Visibility = Visibility.Collapsed;
                            });
                        },
                        delegate { return cancel; });
                }
                catch (OperationCanceledException) { message = "En pause : le téléchargement reprendra où il en était"; }
                catch (WebException) { message = "Connexion perdue, clique pour reprendre"; }
                catch (Exception e) { message = "Erreur : " + e.Message; }
                Ui(delegate
                {
                    bar.IsIndeterminate = false;
                    installed = Updater.ReadInstalled();
                    Refresh(message);
                });
            });
        }

        void Play()
        {
            try
            {
                var psi = new ProcessStartInfo(Path.GetFullPath(Config.GameExe));
                psi.WorkingDirectory = Path.GetFullPath(Config.InstallDir);
                Process.Start(psi);
                window.WindowState = WindowState.Minimized;
            }
            catch (Exception e) { statusText.Text = "Impossible de lancer le jeu : " + e.Message; }
        }

        static string Size(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.00") + " Go";
            return (bytes / (double)(1L << 20)).ToString("0.0") + " Mo";
        }
    }
}
