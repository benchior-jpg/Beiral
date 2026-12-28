// Pílula dark glass: clima + hora em repouso; expande para mostrar notificações.
// Compilar: build.ps1 (csc.exe do .NET Framework, C# 5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Beiral
{
    class Note
    {
        public string App, Title, Body, Source, Id, Aumid;
    }

    class PillWindow : Window
    {
        const int Port = 47830;
        const string WppFocusUrl = "http://127.0.0.1:47831/focus";
        const double CompactW = 164, CompactH = 32, OpenW = 400, OpenH = 78, PanelPad = 40, ClipRowH = 29, ClipHeadH = 20;
        const int MaxClips = 8, MaxPinned = 3, PreviewChars = 44, MaxClipChars = 100000, WM_CLIPBOARDUPDATE = 0x031D;
        const int MaxShots = 4;
        const double ShotW = 87, ShotH = 54;
        const string OwnImageFormat = "Beiral.Print";

        [DllImport("user32.dll")] static extern bool GetCursorPos(out CURSOR p);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
        struct CURSOR { public int X, Y; }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        struct RECT { public int L, T, R, B; }
        const int GWL_STYLE = -16, GWL_EXSTYLE = -20, WS_CAPTION = 0x00C00000;
        const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

        readonly Border _pill;
        readonly SolidColorBrush _glass;
        const string IdleGlass = "#120B0D12", OpenGlass = "#E60F1117";
        readonly TextBlock _idle, _title, _body, _initial;
        readonly Grid _card;
        readonly Ellipse _dot;
        readonly DispatcherTimer _close, _tick, _raise;
        readonly HashSet<uint> _seen = new HashSet<uint>();
        IntPtr _hwnd;
        Note _current;
        string _temp = "";
        DateTime _nextWeather = DateTime.MinValue;
        bool _fullscreen, _primed, _polling;

        StackPanel _panel, _clipSection, _shotSection;
        DockPanel _mediaRow, _timerRow;
        UIElement _actions;
        TextBlock _timerText, _timerStop;
        DispatcherTimer _countdown;
        DateTime _timerEnd;
        int _timerMinutes;
        bool _awake, _batteryWarned;
        SettingsWindow _settings;
        readonly Config _config = Config.Load();
        TextBlock _date, _last, _media, _play;
        DispatcherTimer _hover;
        Note _lastNote;
        // Textos ficam só em memória; imagens copiadas (prints) são salvas na pasta de capturas.
        readonly List<string> _clips = new List<string>();
        StackPanel _clipList;
        string _copied;
        int _clipRead;
        StackPanel _shotList;
        int _shotCount;
        byte[] _lastPrint;
        readonly Dictionary<string, BitmapSource> _thumbs = new Dictionary<string, BitmapSource>();
        bool _panelOpen, _needLeave;
        int _inside, _outside;

        static SolidColorBrush Hex(string c)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            b.Freeze();
            return b;
        }

        // Borda com reflexo: clara em cima, quase sumindo embaixo.
        static Brush Rim()
        {
            var b = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#18FFFFFF"), (Color)ColorConverter.ConvertFromString("#06FFFFFF"), 90);
            b.Freeze();
            return b;
        }

        void Glass(string color)
        {
            _glass.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation((Color)ColorConverter.ConvertFromString(color), TimeSpan.FromMilliseconds(220)));
        }

        static TextBlock Text(double size, string color)
        {
            var t = new TextBlock();
            t.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            t.FontSize = size;
            t.Foreground = Hex(color);
            return t;
        }

        public PillWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Width = OpenW + 20;
            Height = 260 + ClipHeadH + (MaxClips + MaxPinned) * ClipRowH + ShotH;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
            Title = "Beiral";

            _idle = Text(13, "#FFFFFF");
            _idle.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            // Sombra curta para o texto continuar legível sobre wallpaper claro.
            _idle.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.85, Color = Colors.Black };
            _idle.HorizontalAlignment = HorizontalAlignment.Center;
            _idle.VerticalAlignment = VerticalAlignment.Center;

            _card = new Grid();
            _card.Width = OpenW - 2;
            _card.Height = OpenH - 2;
            _card.Opacity = 0;
            _card.Visibility = Visibility.Collapsed;
            _card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            _card.ColumnDefinitions.Add(new ColumnDefinition());
            _card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

            var icon = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center };
            _dot = new Ellipse();
            _initial = Text(15, "#0F1117");
            _initial.FontWeight = FontWeights.Bold;
            _initial.HorizontalAlignment = HorizontalAlignment.Center;
            _initial.VerticalAlignment = VerticalAlignment.Center;
            icon.Children.Add(_dot);
            icon.Children.Add(_initial);
            _card.Children.Add(icon);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _title = Text(13, "#FFFFFF");
            _title.FontWeight = FontWeights.SemiBold;
            _title.TextTrimming = TextTrimming.CharacterEllipsis;
            _body = Text(12, "#B8BECC");
            _body.TextWrapping = TextWrapping.Wrap;
            _body.TextTrimming = TextTrimming.CharacterEllipsis;
            _body.LineHeight = 16;
            _body.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _body.MaxHeight = 32;
            texts.Children.Add(_title);
            texts.Children.Add(_body);
            Grid.SetColumn(texts, 1);
            _card.Children.Add(texts);

            var x = Text(11, "#80889A");
            x.Text = "\u2715";
            x.Padding = new Thickness(8);
            x.Cursor = Cursors.Hand;
            x.HorizontalAlignment = HorizontalAlignment.Center;
            x.VerticalAlignment = VerticalAlignment.Top;
            x.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Collapse(); };
            Grid.SetColumn(x, 2);
            _card.Children.Add(x);

            var content = new Grid { ClipToBounds = true };
            content.Children.Add(_idle);
            content.Children.Add(_card);

            _pill = new Border();
            _pill.Width = CompactW;
            _pill.Height = CompactH;
            _pill.CornerRadius = new CornerRadius(CompactH / 2);
            // Vidro: quase transparente em repouso; escurece só quando há mensagem.
            _glass = new SolidColorBrush((Color)ColorConverter.ConvertFromString(IdleGlass));
            _pill.Background = _glass;
            _pill.BorderBrush = Rim();
            _pill.BorderThickness = new Thickness(1);
            _pill.HorizontalAlignment = HorizontalAlignment.Center;
            _pill.VerticalAlignment = VerticalAlignment.Top;
            _pill.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(BuildPanel());
            _pill.Child = content;
            Content = _pill;

            _close = new DispatcherTimer();
            _close.Tick += delegate { Collapse(); };
            _pill.MouseEnter += delegate { _close.Stop(); };
            _pill.MouseLeave += delegate { if (_current != null) Arm(2.5); };
            _pill.MouseLeftButtonUp += delegate { OpenSource(); };
            _pill.MouseRightButtonUp += delegate { Collapse(); };

            _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _tick.Tick += delegate { Tick(); };
            _raise = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _raise.Tick += delegate { RaiseToTop(); };

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                SetClickThrough(true);
                HwndSource.FromHwnd(_hwnd).AddHook(WndProc);
                AddClipboardFormatListener(_hwnd);
                ReadClipboard(false);
                Tick();
                _tick.Start();
                // Em repouso a janela deixa o clique passar, então o hover é lido pela posição do cursor.
                _hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                _hover.Tick += delegate { CheckHover(); };
                _hover.Start();
                StartServer();
            };
        }

        UIElement BuildPanel()
        {
            _panel = new StackPanel { Width = OpenW - 34, Opacity = 0, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };

            _date = Text(13, "#FFFFFF");
            _date.FontWeight = FontWeights.SemiBold;
            var header = new DockPanel();
            var gear = Glyph("\uE713", "#B8BECC");
            gear.Padding = new Thickness(8, 2, 6, 2);
            gear.Background = Brushes.Transparent;
            gear.Cursor = Cursors.Hand;
            gear.ToolTip = "Configura\u00E7\u00F5es";
            gear.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShowSettings(); };
            DockPanel.SetDock(gear, Dock.Right);
            header.Children.Add(gear);
            header.Children.Add(_date);
            _panel.Children.Add(header);

            _last = Text(12, "#B8BECC");
            _last.TextTrimming = TextTrimming.CharacterEllipsis;
            _last.Margin = new Thickness(0, 6, 0, 6);
            _last.Background = Brushes.Transparent;
            _last.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                var n = _lastNote;
                if (n == null) return;
                ClosePanel();
                _needLeave = true;
                Open(n);
            };
            _panel.Children.Add(_last);

            _actions = BuildActions();
            _panel.Children.Add(_actions);
            _panel.Children.Add(BuildTimer());

            var row = _mediaRow = new DockPanel();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            buttons.Children.Add(MediaButton("\uE892", 0xB1));
            var play = MediaButton("\uE768", 0xB3);
            _play = (TextBlock)play.Child;
            buttons.Children.Add(play);
            buttons.Children.Add(MediaButton("\uE893", 0xB0));
            row.Children.Add(buttons);
            _media = Text(12, "#FFFFFF");
            _media.TextTrimming = TextTrimming.CharacterEllipsis;
            _media.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(_media);
            _panel.Children.Add(row);

            _clipList = new StackPanel();
            _clipSection = Section(_clipList);
            _shotList = new StackPanel { Orientation = Orientation.Horizontal, Height = ShotH };
            _shotSection = Section(_shotList);
            return _panel;
        }

        UIElement BuildActions()
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 2, 0, 6) };
            grid.Children.Add(Action("\uE722", "Capturar", delegate
            {
                ClosePanel();
                _needLeave = true;
                try { System.Diagnostics.Process.Start("explorer.exe", "ms-screenclip:"); }
                catch (Exception) { }
            }, null));
            grid.Children.Add(Action("\uE706", "Acordado", delegate
            {
                _awake = !_awake;
                // CONTINUOUS, mais SYSTEM e DISPLAY enquanto ligado.
                SetThreadExecutionState(_awake ? 0x80000003u : 0x80000000u);
            }, delegate { return _awake; }));
            grid.Children.Add(Action("\uE74F", "Mudo", delegate
            {
                keybd_event(0xAD, 0, 1, UIntPtr.Zero);
                keybd_event(0xAD, 0, 3, UIntPtr.Zero);
            }, null));
            grid.Children.Add(Action("\uE72E", "Bloquear", delegate { ClosePanel(); LockWorkStation(); }, null));
            return grid;
        }

        Border Action(string glyph, string name, Action click, Func<bool> active)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Glyph(glyph, "#FFFFFF");
            icon.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(icon);
            var label = Text(11, "#D5D9E4");
            label.Text = name;
            content.Children.Add(label);
            var b = new Border { Child = content, Height = 28, Margin = new Thickness(2, 0, 2, 0), CornerRadius = new CornerRadius(8), Background = Hex("#0FFFFFFF"), Cursor = Cursors.Hand };
            System.Action paint = delegate
            {
                bool on = active != null && active();
                icon.Foreground = Hex(on ? _config.Accent : "#FFFFFF");
                b.Background = Hex(b.IsMouseOver ? "#26FFFFFF" : "#0FFFFFFF");
            };
            b.MouseEnter += delegate { paint(); };
            b.MouseLeave += delegate { paint(); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; click(); paint(); };
            return b;
        }

        UIElement BuildTimer()
        {
            _timerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            foreach (int minutes in new[] { 5, 15, 25 })
            {
                int m = minutes;
                buttons.Children.Add(TimerButton(m + " min", delegate { StartTimer(m); }));
            }
            var stop = TimerButton("Parar", StopTimer);
            _timerStop = (TextBlock)stop.Child;
            _timerStop.Tag = stop;
            stop.Visibility = Visibility.Collapsed;
            buttons.Children.Add(stop);
            _timerRow.Children.Add(buttons);
            _timerText = Text(12, "#FFFFFF");
            _timerText.Text = "Timer";
            _timerText.VerticalAlignment = VerticalAlignment.Center;
            _timerRow.Children.Add(_timerText);
            _countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdown.Tick += delegate { CountDown(); };
            return _timerRow;
        }

        Border TimerButton(string name, System.Action click)
        {
            var t = Text(11, "#D5D9E4");
            t.Text = name;
            var b = new Border { Child = t, Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(4, 0, 0, 0), CornerRadius = new CornerRadius(7), Background = Hex("#0FFFFFFF"), Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Hex("#26FFFFFF"); };
            b.MouseLeave += delegate { b.Background = Hex("#0FFFFFFF"); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; click(); };
            return b;
        }

        bool TimerRunning { get { return _countdown.IsEnabled; } }

        string Remaining()
        {
            var left = _timerEnd - DateTime.Now;
            int seconds = Math.Max(0, (int)Math.Ceiling(left.TotalSeconds));
            return (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        }

        void StartTimer(int minutes)
        {
            _timerMinutes = minutes;
            _timerEnd = DateTime.Now.AddMinutes(minutes);
            _countdown.Start();
            ((UIElement)_timerStop.Tag).Visibility = Visibility.Visible;
            CountDown();
        }

        void StopTimer()
        {
            _countdown.Stop();
            _timerText.Text = "Timer";
            ((UIElement)_timerStop.Tag).Visibility = Visibility.Collapsed;
            RenderIdle();
        }

        void CountDown()
        {
            if (DateTime.Now < _timerEnd)
            {
                _timerText.Text = "Timer  " + Remaining();
                RenderIdle();
                return;
            }
            StopTimer();
            System.Media.SystemSounds.Exclamation.Play();
            var note = new Note { App = "Timer", Title = "Tempo esgotado", Body = _timerMinutes + " minutos se passaram", Source = "timer" };
            // O aviso do timer foi pedido pelo usuário, então ignora o "não perturbe".
            if (!Present(note, true)) _lastNote = note;
        }

        string Battery()
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            if (!_config.ShowBattery || (power.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0) return "";
            if (power.BatteryLifePercent > 1) return "";
            return (int)Math.Round(power.BatteryLifePercent * 100) + "%";
        }

        void CheckBattery()
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            bool low = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline && power.BatteryLifePercent <= 0.20f;
            if (!low) { _batteryWarned = false; return; }
            if (_batteryWarned || Battery().Length == 0) return;
            _batteryWarned = Present(new Note { App = "Bateria", Title = "Bateria fraca", Body = "Restam " + Battery() + ". Conecte o carregador.", Source = "battery" });
        }

        StackPanel Section(UIElement content)
        {
            var section = new StackPanel();
            section.Children.Add(new Border { Height = 1, Background = Hex("#1AFFFFFF"), Margin = new Thickness(0, 4, 0, 4) });
            section.Children.Add(content);
            _panel.Children.Add(section);
            return section;
        }

        void ShowSettings()
        {
            ClosePanel();
            _needLeave = true;
            if (_settings == null)
            {
                _settings = new SettingsWindow(_config, ApplyConfig, delegate { _clips.Clear(); _copied = null; });
                _settings.Closed += delegate { _settings = null; };
                _settings.Show();
            }
            _settings.WindowState = WindowState.Normal;
            AllowSetForegroundWindow(-1);
            _settings.Activate();
        }

        void ApplyConfig()
        {
            if (!_config.ShowClips) _clips.Clear();
            while (_clips.Count > _config.ClipCount) _clips.RemoveAt(_clips.Count - 1);
            if (!_config.ShowTimer && TimerRunning) StopTimer();
            _temp = "";
            _nextWeather = DateTime.MinValue;
            Tick();
        }

        Border MediaButton(string glyph, byte key)
        {
            var t = Text(13, "#FFFFFF");
            t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.Text = glyph;
            var b = new Border { Child = t, Padding = new Thickness(9, 6, 9, 6), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                keybd_event(key, 0, 1, UIntPtr.Zero);
                keybd_event(key, 0, 3, UIntPtr.Zero);
            };
            return b;
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == WM_CLIPBOARDUPDATE) ReadClipboard(true);
            return IntPtr.Zero;
        }

        async void ReadClipboard(bool savePrints)
        {
            int read = ++_clipRead;
            // Quem copiou pode ainda estar segurando a área de transferência; tenta de novo.
            for (int i = 0; i < 5; i++)
            {
                await Task.Delay(80);
                if (read != _clipRead) return;
                try
                {
                    var data = Clipboard.GetDataObject();
                    if (data == null || IsPrivate(data)) return;
                    if (IsPrint(data))
                    {
                        var image = ClipboardImage(data);
                        if (image != null && savePrints && _config.SaveCopiedImages) SavePrint(image);
                        return;
                    }
                    if (!_config.ShowClips) return;
                    var s = data.GetData(DataFormats.UnicodeText) as string;
                    if (s == null || s.Trim().Length == 0 || s.Length > MaxClipChars) return;
                    if (_config.Pinned.Contains(s)) return;
                    _clips.Remove(s);
                    _clips.Insert(0, s);
                    while (_clips.Count > _config.ClipCount) _clips.RemoveAt(_clips.Count - 1);
                    if (_panelOpen) { RenderClips(); Size(OpenW, PanelHeight()); }
                    return;
                }
                catch (Exception) { }
            }
        }

        // Marcas que gerenciadores de senha usam para pedir que o conteúdo não entre em históricos.
        static bool IsPrivate(IDataObject data)
        {
            if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
            if (data.GetDataPresent("Clipboard Viewer Ignore")) return true;
            if (!data.GetDataPresent("CanIncludeInClipboardHistory")) return false;
            var flag = data.GetData("CanIncludeInClipboardHistory") as MemoryStream;
            return flag != null && flag.ReadByte() == 0;
        }

        double PanelHeight()
        {
            _panel.Measure(new System.Windows.Size(_panel.Width, double.PositiveInfinity));
            return _panel.DesiredSize.Height + PanelPad;
        }

        // Print = imagem pura. Imagens copiadas de sites (HTML), planilhas (texto) ou arquivos ficam de fora.
        static bool IsPrint(IDataObject data)
        {
            if (data.GetDataPresent(OwnImageFormat) || data.GetDataPresent(DataFormats.UnicodeText)) return false;
            if (data.GetDataPresent(DataFormats.Html) || data.GetDataPresent(DataFormats.FileDrop)) return false;
            return data.GetDataPresent("PNG") || data.GetDataPresent(DataFormats.Bitmap);
        }

        static BitmapSource ClipboardImage(IDataObject data)
        {
            var png = data.GetDataPresent("PNG") ? data.GetData("PNG") as MemoryStream : null;
            BitmapSource image;
            if (png != null)
            {
                png.Position = 0;
                image = BitmapFrame.Create(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            }
            else
            {
                image = Clipboard.GetImage();
                if (image == null) return null;
                // O canal alfa que vem da área de transferência costuma ser lixo (imagem sai transparente).
                image = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
            }
            var copy = new WriteableBitmap(image);
            copy.Freeze();
            return copy;
        }

        static string PicturesDir()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        List<FileInfo> RecentShots()
        {
            var files = new List<FileInfo>();
            AddShots(files, System.IO.Path.Combine(PicturesDir(), "Screenshots"), false);
            AddShots(files, System.IO.Path.Combine(PicturesDir(), "Capturas de tela"), false);
            // O Lightshot salva na Área de Trabalho; lá só entra o que tem nome de print.
            AddShots(files, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), true);
            string custom = _config.SaveFolder();
            if (!files.Exists(delegate(FileInfo f) { return string.Equals(f.DirectoryName, custom.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }))
                AddShots(files, custom, false);
            files.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            return files;
        }

        static void AddShots(List<FileInfo> files, string dir, bool onlyNamed)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in new DirectoryInfo(dir).GetFiles())
                {
                    string ext = f.Extension.ToLowerInvariant(), name = f.Name.ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
                    if (onlyNamed && !(name.StartsWith("screenshot") || name.StartsWith("captura"))) continue;
                    // Arquivo só na nuvem (OneDrive): ler faria baixar.
                    if (((int)f.Attributes & (0x1000 | 0x400000)) != 0) continue;
                    files.Add(f);
                }
            }
            catch (Exception) { }
        }

        async void SavePrint(BitmapSource image)
        {
            try
            {
                DateTime since = DateTime.Now.AddSeconds(-5);
                // A Ferramenta de Captura copia e também salva o arquivo; espera para não duplicar.
                await Task.Delay(2500);
                foreach (var f in RecentShots())
                {
                    if (f.LastWriteTime < since) break;
                    using (var s = f.OpenRead())
                    {
                        var frame = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                        if (frame.PixelWidth == image.PixelWidth && frame.PixelHeight == image.PixelHeight) { RefreshShots(); return; }
                    }
                }
                byte[] bytes = await Task.Run(delegate
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(image));
                    using (var m = new MemoryStream()) { enc.Save(m); return m.ToArray(); }
                });
                if (SameBytes(bytes, _lastPrint)) return;
                _lastPrint = bytes;
                string dir = _config.SaveFolder();
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Print " + DateTime.Now.ToString("yyyy-MM-dd HHmmss-fff") + ".png"), bytes);
                RefreshShots();
            }
            catch (Exception) { }
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        void RefreshShots()
        {
            if (!_panelOpen || !_config.ShowShots) return;
            RenderShots();
            Size(OpenW, PanelHeight());
        }

        static BitmapImage LoadImage(string path, int decodeWidth)
        {
            var image = new BitmapImage();
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
                image.StreamSource = s;
                image.EndInit();
            }
            image.Freeze();
            return image;
        }

        void RenderShots()
        {
            _shotList.Children.Clear();
            var keep = new Dictionary<string, BitmapSource>();
            foreach (var f in RecentShots())
            {
                if (keep.Count == MaxShots) break;
                try
                {
                    string key = f.FullName + "|" + f.LastWriteTime.Ticks;
                    BitmapSource thumb;
                    if (!_thumbs.TryGetValue(key, out thumb)) thumb = LoadImage(f.FullName, 180);
                    keep[key] = thumb;
                    _shotList.Children.Add(Shot(f.FullName, thumb));
                }
                catch (Exception) { }
            }
            _thumbs.Clear();
            foreach (var pair in keep) _thumbs[pair.Key] = pair.Value;
            _shotCount = keep.Count;
            _shotList.Height = _shotCount > 0 ? ShotH : ClipRowH;
            if (_shotCount > 0) return;
            var empty = Text(12, "#80889A");
            empty.Text = "Nenhum print recente";
            empty.Padding = new Thickness(6, 4, 6, 0);
            _shotList.Children.Add(empty);
        }

        // Clique copia a imagem; o botão de pasta abre o Explorer com o arquivo selecionado.
        UIElement Shot(string path, BitmapSource thumb)
        {
            var grid = new Grid();
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = new ImageBrush(thumb) { Stretch = Stretch.UniformToFill } });

            var done = Text(11, "#FFFFFF");
            done.HorizontalAlignment = HorizontalAlignment.Center;
            done.VerticalAlignment = VerticalAlignment.Center;
            var shade = new Border { Child = done, CornerRadius = new CornerRadius(6), Background = Hex("#B0000000"), Visibility = Visibility.Collapsed };
            grid.Children.Add(shade);

            var glyph = Text(11, "#FFFFFF");
            glyph.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            glyph.Text = "\uE8B7";
            var folder = new Border { Child = glyph, Padding = new Thickness(5, 4, 5, 4), CornerRadius = new CornerRadius(5), Background = Hex("#CC0F1117"), Margin = new Thickness(0, 2, 2, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Abrir na pasta" };
            folder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                AllowSetForegroundWindow(-1);
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); }
                catch (Exception) { }
                ClosePanel();
                _needLeave = true;
            };
            grid.Children.Add(folder);

            var b = new Border { Child = grid, Width = ShotW, Height = ShotH, Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), BorderBrush = Hex("#26FFFFFF"), Background = Hex("#14FFFFFF"), Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.BorderBrush = Hex("#B0FFFFFF"); };
            b.MouseLeave += delegate { b.BorderBrush = Hex("#26FFFFFF"); shade.Visibility = Visibility.Collapsed; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try
                {
                    var data = new DataObject();
                    data.SetImage(LoadImage(path, 0));
                    data.SetData(OwnImageFormat, "1");
                    Clipboard.SetDataObject(data, true);
                    done.Text = "\u2713 Copiado";
                }
                catch (Exception) { done.Text = "Falhou"; }
                shade.Visibility = Visibility.Visible;
            };
            return b;
        }

        void RenderClips()
        {
            _clipList.Children.Clear();
            var head = Text(10.5, "#80889A");
            head.Text = "COPIADOS RECENTEMENTE";
            head.FontWeight = FontWeights.SemiBold;
            head.Height = ClipHeadH;
            head.Padding = new Thickness(2, 1, 0, 0);
            _clipList.Children.Add(head);
            foreach (var pinned in _config.Pinned) _clipList.Children.Add(ClipRow(pinned));
            if (_clips.Count == 0 && _config.Pinned.Count == 0)
            {
                var empty = Text(12, "#80889A");
                empty.Text = "Nada copiado ainda";
                empty.Height = ClipRowH;
                empty.Padding = new Thickness(2, 4, 0, 0);
                _clipList.Children.Add(empty);
                return;
            }
            foreach (var clip in _clips) _clipList.Children.Add(ClipRow(clip));
        }

        // Só a prévia aparece; o clique copia o texto inteiro.
        static string Preview(string clip)
        {
            string s = clip.Length > 400 ? clip.Substring(0, 400) : clip;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length <= PreviewChars && clip.Length <= 400) return s;
            int cut = Math.Min(s.Length, PreviewChars);
            if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
            return s.Substring(0, cut).TrimEnd() + "\u2026";
        }

        static TextBlock Glyph(string glyph, string color)
        {
            var t = Text(12, color);
            t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.Text = glyph;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        Border ClipRow(string clip)
        {
            string start = clip.TrimStart();
            bool link = start.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || start.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var row = new DockPanel();
            bool isPinned = _config.Pinned.Contains(clip);
            var icon = Glyph(isPinned ? "\uE718" : link ? "\uE71B" : "\uE8A5", isPinned ? _config.Accent : link ? "#7FB2FF" : "#80889A");
            icon.Margin = new Thickness(0, 0, 9, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);

            bool copied = clip == _copied;
            var action = Glyph(copied ? "\uE73E" : "\uE8C8", copied ? "#5FD38D" : "#B8BECC");
            action.Margin = new Thickness(8, 0, 0, 0);
            action.Opacity = copied ? 1 : 0;
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);

            var t = Text(12, "#E4E7F0");
            t.Text = Preview(clip);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(t);

            var b = new Border { Child = row, Height = ClipRowH - 3, Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(9, 0, 9, 0), CornerRadius = new CornerRadius(8), Background = Hex("#0FFFFFFF"), Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Hex("#26FFFFFF"); action.Opacity = 1; };
            b.MouseLeave += delegate { b.Background = Hex("#0FFFFFFF"); if (clip != _copied) action.Opacity = 0; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { Clipboard.SetDataObject(clip, true); }
                catch (Exception) { t.Text = "N\u00E3o foi poss\u00EDvel copiar"; return; }
                _copied = clip;
                RenderClips();
            };
            b.ToolTip = isPinned ? "Bot\u00E3o direito para desafixar" : "Bot\u00E3o direito para fixar";
            b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                TogglePin(clip);
            };
            return b;
        }

        void TogglePin(string clip)
        {
            if (_config.Pinned.Remove(clip))
            {
                _clips.Insert(0, clip);
                while (_clips.Count > _config.ClipCount) _clips.RemoveAt(_clips.Count - 1);
            }
            else if (_config.Pinned.Count < MaxPinned)
            {
                _config.Pinned.Add(clip);
                _clips.Remove(clip);
            }
            else return;
            _config.Save();
            RenderClips();
            Size(OpenW, PanelHeight());
        }

        void CheckHover()
        {
            if (_fullscreen || _current != null) { _inside = 0; return; }
            CURSOR c;
            if (!GetCursorPos(out c)) return;
            Point p = _pill.PointFromScreen(new Point(c.X, c.Y));
            // A folga acima cobre a margem até a borda da tela.
            bool over = p.X >= 0 && p.X <= _pill.ActualWidth && p.Y >= -7 && p.Y <= _pill.ActualHeight;
            if (!over) _needLeave = false;
            _inside = over && !_needLeave ? _inside + 1 : 0;
            _outside = over ? 0 : _outside + 1;
            if (!_panelOpen) { if (_inside >= 2) OpenPanel(); return; }
            if (_outside >= 3) { ClosePanel(); return; }
            if (_inside % 7 == 0) UpdateMedia();
        }

        void OpenPanel()
        {
            _panelOpen = true;
            var pt = new System.Globalization.CultureInfo("pt-BR");
            string day = DateTime.Now.ToString("dddd, d 'de' MMMM", pt);
            _date.Text = char.ToUpper(day[0]) + day.Substring(1) + "   \u2022   " + DateTime.Now.ToString("HH:mm") + (_temp.Length > 0 ? "   \u2022   " + _temp : "") + (Battery().Length > 0 ? "   \u2022   " + Battery() : "");
            _date.TextTrimming = TextTrimming.CharacterEllipsis;
            _last.Text = _lastNote == null ? "Nenhuma notifica\u00E7\u00E3o recente" : OneLine(_lastNote.Title + ": " + _lastNote.Body);
            _last.Cursor = _lastNote == null ? Cursors.Arrow : Cursors.Hand;
            UpdateMedia();
            _mediaRow.Visibility = _config.ShowMedia ? Visibility.Visible : Visibility.Collapsed;
            _clipSection.Visibility = _config.ShowClips ? Visibility.Visible : Visibility.Collapsed;
            _shotSection.Visibility = _config.ShowShots ? Visibility.Visible : Visibility.Collapsed;
            _actions.Visibility = _config.ShowActions ? Visibility.Visible : Visibility.Collapsed;
            _timerRow.Visibility = _config.ShowTimer ? Visibility.Visible : Visibility.Collapsed;
            RenderClips();
            if (_config.ShowShots) RenderShots();
            Glass(OpenGlass);
            SetClickThrough(false);
            RaiseToTop();
            _panel.Visibility = Visibility.Visible;
            _pill.CornerRadius = new CornerRadius(24);
            Fade(_idle, 0, 100);
            Fade(_panel, 1, 220);
            Size(OpenW, PanelHeight());
        }

        void ClosePanel()
        {
            if (!_panelOpen) return;
            _panelOpen = false;
            _copied = null;
            _inside = 0;
            SetClickThrough(true);
            Glass(IdleGlass);
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            fade.Completed += delegate
            {
                if (_panelOpen) return;
                _panel.Visibility = Visibility.Collapsed;
                if (_current == null) _pill.CornerRadius = new CornerRadius(CompactH / 2);
            };
            _panel.BeginAnimation(OpacityProperty, fade);
            Fade(_idle, 1, 300);
            Size(CompactW, CompactH);
        }

        async void UpdateMedia()
        {
            string text = "Nada tocando", glyph = "\uE768";
            try
            {
                var req = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                while (req.Status == Windows.Foundation.AsyncStatus.Started) await Task.Delay(30);
                var session = req.GetResults().GetCurrentSession();
                if (session != null)
                {
                    var op = session.TryGetMediaPropertiesAsync();
                    while (op.Status == Windows.Foundation.AsyncStatus.Started) await Task.Delay(30);
                    var m = op.GetResults();
                    if (!string.IsNullOrEmpty(m.Title))
                        text = OneLine(string.IsNullOrEmpty(m.Artist) ? m.Title : m.Title + " \u2014 " + m.Artist);
                    if (session.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        glyph = "\uE769";
                }
            }
            catch (Exception) { }
            _media.Text = text;
            _play.Text = glyph;
        }

        // Outras janelas "sempre no topo" podem passar na frente; reassume o topo sem roubar o foco.
        void RaiseToTop()
        {
            SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        void SetClickThrough(bool on)
        {
            int ex = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            ex = on ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            SetWindowLong(_hwnd, GWL_EXSTYLE, ex);
        }

        bool IsFullscreen()
        {
            IntPtr f = GetForegroundWindow();
            if (f == IntPtr.Zero || f == _hwnd) return false;
            var cls = new StringBuilder(64);
            GetClassName(f, cls, 64);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;
            RECT r;
            if (!GetWindowRect(f, out r)) return false;
            bool covers = r.L <= 0 && r.T <= 0 && r.R >= (int)SystemParameters.PrimaryScreenWidth && r.B >= (int)SystemParameters.PrimaryScreenHeight;
            // Janelas maximizadas mantêm a barra de título; jogos e vídeo em tela cheia não.
            return covers && (GetWindowLong(f, GWL_STYLE) & WS_CAPTION) != WS_CAPTION;
        }

        void Tick()
        {
            bool full = _config.HideInFullscreen && IsFullscreen();
            if (full != _fullscreen)
            {
                _fullscreen = full;
                if (full) { ClosePanel(); Collapse(); Hide(); } else Show();
            }
            RenderIdle();
            if (!full) { RaiseToTop(); CheckBattery(); }
            if (_config.ShowWeather && DateTime.Now >= _nextWeather) UpdateWeather();
            if (!_config.WindowsNotifications) _primed = false;
            else if (!_polling) PollWindows();
        }

        void RenderIdle()
        {
            _idle.Inlines.Clear();
            string left = TimerRunning ? Remaining() : _temp;
            if (left.Length > 0)
            {
                _idle.Inlines.Add(new System.Windows.Documents.Run(left) { Foreground = Hex("#E6FFFFFF") });
                _idle.Inlines.Add(new System.Windows.Documents.Run("   \u2022   ") { Foreground = Hex(_config.Accent), FontSize = 10 });
            }
            _idle.Inlines.Add(new System.Windows.Documents.Run(DateTime.Now.ToString("HH:mm")) { FontWeight = FontWeights.SemiBold });
        }

        async void UpdateWeather()
        {
            _nextWeather = DateTime.Now.AddMinutes(15);
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    string s = (await wc.DownloadStringTaskAsync("https://wttr.in/" + Uri.EscapeDataString(_config.City) + "?m&format=%25t")).Trim().Replace("+", "");
                    if (s.Length > 0 && s.Length < 10 && _config.ShowWeather) _temp = s;
                }
            }
            catch (Exception) { _nextWeather = DateTime.Now.AddMinutes(2); }
        }

        // Notificações gerais do Windows (WinRT). As do WhatsApp Lite chegam pela ponte HTTP.
        async void PollWindows()
        {
            _polling = true;
            try
            {
                var listener = UserNotificationListener.Current;
                if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) return;
                var op = listener.GetNotificationsAsync(NotificationKinds.Toast);
                while (op.Status == Windows.Foundation.AsyncStatus.Started) await Task.Delay(40);
                var list = op.GetResults();
                var alive = new HashSet<uint>();
                foreach (var n in list)
                {
                    alive.Add(n.Id);
                    if (!_seen.Add(n.Id) || !_primed) continue;
                    try
                    {
                        string aumid = n.AppInfo.AppUserModelId ?? "";
                        string app = n.AppInfo.DisplayInfo.DisplayName ?? "Windows";
                        string key = (aumid + "|" + app).ToLowerInvariant();
                        if (key.Contains("whatsapplite") || key.Contains("whatsapp-desktop-lite") || key.Contains("whatsapp desktop lite")) continue;
                        var binding = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                        if (binding == null) continue;
                        var lines = new List<string>();
                        foreach (var t in binding.GetTextElements()) lines.Add(t.Text);
                        if (lines.Count == 0) continue;
                        string title = lines[0];
                        lines.RemoveAt(0);
                        Present(new Note { App = app, Title = title, Body = string.Join(" ", lines.ToArray()), Source = "windows", Aumid = aumid });
                    }
                    catch (Exception) { }
                }
                _seen.IntersectWith(alive);
                _primed = true;
            }
            catch (Exception) { }
            finally { _polling = false; }
        }

        bool Present(Note n, bool important = false)
        {
            if (_fullscreen) return false;
            if (_config.DoNotDisturb && !important) { _lastNote = n; return false; }
            ClosePanel();
            _current = n;
            _lastNote = n;
            bool wpp = n.Source == "whatsapp";
            _dot.Fill = Hex(wpp ? "#25D366" : _config.Accent);
            _initial.Text = n.App.Length > 0 ? n.App.Substring(0, 1).ToUpper() : "?";
            _title.Text = OneLine(wpp ? n.Title + "  \u00B7  WhatsApp" : n.Title + "  \u00B7  " + n.App);
            _body.Text = OneLine(n.Body);
            _pill.BorderBrush = wpp ? Hex("#8025D366") : Rim();
            Glass(OpenGlass);
            _pill.Cursor = Cursors.Hand;
            SetClickThrough(false);
            RaiseToTop();
            _raise.Start();
            _card.Visibility = Visibility.Visible;
            _pill.CornerRadius = new CornerRadius(24);
            Fade(_idle, 0, 100);
            Fade(_card, 1, 260);
            Size(OpenW, OpenH);
            if (!_pill.IsMouseOver) Arm(_config.NotificationSeconds);
            return true;
        }

        static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        void Arm(double seconds)
        {
            _close.Stop();
            _close.Interval = TimeSpan.FromSeconds(seconds);
            _close.Start();
        }

        void Collapse()
        {
            _close.Stop();
            _raise.Stop();
            if (_current == null) return;
            _current = null;
            _needLeave = true;
            SetClickThrough(true);
            _pill.Cursor = Cursors.Arrow;
            _pill.BorderBrush = Rim();
            Glass(IdleGlass);
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            fade.Completed += delegate
            {
                if (_current != null) return;
                _card.Visibility = Visibility.Collapsed;
                if (!_panelOpen) _pill.CornerRadius = new CornerRadius(CompactH / 2);
            };
            _card.BeginAnimation(OpacityProperty, fade);
            Fade(_idle, 1, 300);
            Size(CompactW, CompactH);
        }

        static void Fade(UIElement e, double to, int ms)
        {
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
        }

        void Size(double w, double h)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(280);
            _pill.BeginAnimation(WidthProperty, new DoubleAnimation(w, d) { EasingFunction = ease });
            _pill.BeginAnimation(HeightProperty, new DoubleAnimation(h, d) { EasingFunction = ease });
        }

        void OpenSource()
        {
            var n = _current;
            if (n == null) return;
            Collapse();
            Open(n);
        }

        void Open(Note n)
        {
            AllowSetForegroundWindow(-1);
            if (n.Source == "whatsapp")
            {
                string json = new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "id", n.Id ?? "" } });
                Task.Factory.StartNew(delegate
                {
                    try
                    {
                        using (var wc = new WebClient())
                        {
                            wc.Proxy = null;
                            wc.Headers[HttpRequestHeader.ContentType] = "application/json";
                            wc.UploadString(WppFocusUrl, json);
                        }
                    }
                    catch (Exception) { }
                });
            }
            else if (!string.IsNullOrEmpty(n.Aumid) && n.Aumid.IndexOf('"') < 0)
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "\"shell:AppsFolder\\" + n.Aumid + "\""); }
                catch (Exception) { }
            }
        }

        // ---- Ponte HTTP local (somente 127.0.0.1) ----
        void StartServer()
        {
            var server = new TcpListener(IPAddress.Loopback, Port);
            server.Start();
            var th = new Thread(delegate()
            {
                while (true)
                {
                    try { using (var c = server.AcceptTcpClient()) Handle(c); }
                    catch (Exception) { }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Handle(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 2000;
            var s = c.GetStream();
            var head = new StringBuilder();
            while (!head.ToString().EndsWith("\r\n\r\n"))
            {
                int b = s.ReadByte();
                if (b < 0 || head.Length > 8192) return;
                head.Append((char)b);
            }
            string[] lines = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            string[] first = lines[0].Split(' ');
            if (first.Length < 2) return;
            int length = 0;
            string host = "";
            bool fromWeb = false, expect = false;
            foreach (var line in lines)
            {
                int i = line.IndexOf(':');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim().ToLowerInvariant(), v = line.Substring(i + 1).Trim();
                if (k == "content-length") int.TryParse(v, out length);
                else if (k == "host") host = v;
                else if (k == "origin") fromWeb = true;
                else if (k == "expect") expect = true;
            }
            // Páginas web sempre enviam Origin em POST; Host diferente indica DNS rebinding.
            if (fromWeb || host != "127.0.0.1:" + Port) { Reply(s, "403 Forbidden", "{\"ok\":false}"); return; }
            if (length < 0 || length > 16384) { Reply(s, "413 Payload Too Large", "{\"ok\":false}"); return; }
            if (expect) Write(s, "HTTP/1.1 100 Continue\r\n\r\n");
            var body = new byte[length];
            for (int got = 0; got < length; )
            {
                int r = s.Read(body, got, length - got);
                if (r <= 0) return;
                got += r;
            }
            string route = first[0] + " " + first[1];
            if (route == "GET /health") { Reply(s, "200 OK", "{\"ok\":true}"); return; }
            if (route == "POST /quit")
            {
                Reply(s, "200 OK", "{\"ok\":true}");
                Dispatcher.BeginInvoke(new Action(delegate { Application.Current.Shutdown(); }));
                return;
            }
            if (route == "POST /settings")
            {
                Reply(s, "200 OK", "{\"ok\":true}");
                Dispatcher.BeginInvoke(new Action(ShowSettings));
                return;
            }
            if (route != "POST /notify") { Reply(s, "404 Not Found", "{\"ok\":false}"); return; }
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(body));
            string app = Get(d, "app", "App");
            var note = new Note
            {
                App = app,
                Title = Get(d, "sender", app),
                Body = Get(d, "message", ""),
                Id = Get(d, "id", ""),
                Source = string.Equals(app, "WhatsApp", StringComparison.OrdinalIgnoreCase) ? "whatsapp" : "http"
            };
            bool shown = (bool)Dispatcher.Invoke(new Func<bool>(delegate { return Present(note); }));
            Reply(s, "200 OK", "{\"ok\":true,\"shown\":" + (shown ? "true" : "false") + "}");
        }

        static string Get(Dictionary<string, object> d, string k, string fallback)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return fallback;
            string s = v.ToString();
            return s.Length > 300 ? s.Substring(0, 300) : s;
        }

        static void Write(Stream s, string text)
        {
            var b = Encoding.UTF8.GetBytes(text);
            s.Write(b, 0, b.Length);
        }

        static void Reply(Stream s, string status, string json)
        {
            Write(s, "HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nContent-Length: " + json.Length + "\r\nConnection: close\r\n\r\n" + json);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "Beiral.SingleInstance", out first))
            {
                if (!first) return;
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                var app = new Application();
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e) { e.Handled = true; };
                app.Run(new PillWindow());
            }
        }
    }
}
