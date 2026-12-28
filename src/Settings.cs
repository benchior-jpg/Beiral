// Configurações salvas em %APPDATA%\Beiral\config.json e a janela que as edita.
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using Windows.UI.Notifications.Management;

namespace Beiral
{
    class Config
    {
        public bool ShowClips = true;
        public int ClipCount = 5;
        public bool ShowShots = true;
        // Desligado por padrão: grava em disco o que passa pela área de transferência.
        public bool SaveCopiedImages = false;
        public string ShotsFolder = "";
        public bool ShowMedia = true;
        public bool ShowWeather = true;
        public string City = "";
        public bool WindowsNotifications = true;
        public bool DoNotDisturb = false;
        public double NotificationSeconds = 5.5;
        public bool HideInFullscreen = true;
        public bool ShowActions = true;
        public bool ShowTimer = true;
        public bool ShowBattery = true;
        public string Accent = "#E0AA6E";
        // Textos fixados são os únicos que vão para o disco.
        public List<string> Pinned = new List<string>();

        public static readonly string[] Accents = { "#E0AA6E", "#5B9DFF", "#5FD38D", "#F28CB1", "#B69CFF" };

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Beiral", "config.json"); }
        }

        public static Config Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath));
                    if (c != null)
                    {
                        c.ClipCount = Math.Max(1, Math.Min(8, c.ClipCount));
                        c.NotificationSeconds = Math.Max(2, Math.Min(30, c.NotificationSeconds));
                        c.City = c.City ?? "";
                        c.ShotsFolder = c.ShotsFolder ?? "";
                        if (Array.IndexOf(Accents, c.Accent) < 0) c.Accent = Accents[0];
                        c.Pinned = c.Pinned ?? new List<string>();
                        return c;
                    }
                }
            }
            catch (Exception) { }
            return new Config();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this));
            }
            catch (Exception) { }
        }

        public string SaveFolder()
        {
            if (ShotsFolder.Trim().Length > 0) return ShotsFolder.Trim();
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        }
    }

    class SettingsWindow : Window
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly Config _config;
        readonly Action _changed;
        readonly StackPanel _nav = new StackPanel { Margin = new Thickness(10, 4, 10, 10) };
        readonly Grid _pages = new Grid();
        readonly List<Border> _tabs = new List<Border>();
        readonly List<ScrollViewer> _views = new List<ScrollViewer>();
        readonly List<Action> _painters = new List<Action>();
        StackPanel _root, _card;
        int _selected;

        const string Styles = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
          <Border Background='#30FFFFFF' CornerRadius='3'/>
        </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";

        public SettingsWindow(Config config, Action changed, Action clearHistory)
        {
            _config = config;
            _changed = changed;
            Title = "Beiral \u2014 Configura\u00E7\u00F5es";
            Width = 700;
            Height = Math.Min(540, SystemParameters.WorkArea.Height - 20);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(186) });
            layout.ColumnDefinitions.Add(new ColumnDefinition());

            var side = new DockPanel();
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 18, 0, 18) };
            var logo = new Border { Width = 30, Height = 12, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
            _painters.Add(delegate { logo.Background = Hex(_config.Accent); });
            brand.Children.Add(logo);
            var name = Label("Beiral", 15, "#FFFFFF");
            name.FontWeight = FontWeights.SemiBold;
            brand.Children.Add(name);
            DockPanel.SetDock(brand, Dock.Top);
            side.Children.Add(brand);
            side.Children.Add(_nav);
            layout.Children.Add(new Border { Child = side, Background = Hex("#FF0A0C11"), CornerRadius = new CornerRadius(14, 0, 0, 14) });

            var main = new DockPanel();
            Grid.SetColumn(main, 1);
            var bar = new DockPanel { Height = 40, Background = Brushes.Transparent };
            bar.MouseLeftButtonDown += delegate { DragMove(); };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 8, 0) };
            buttons.Children.Add(Caption("\uE921", "#26FFFFFF", delegate { WindowState = WindowState.Minimized; }));
            buttons.Children.Add(Caption("\uE8BB", "#FFC42B1C", Close));
            DockPanel.SetDock(buttons, Dock.Right);
            bar.Children.Add(buttons);
            bar.Children.Add(new Border());
            DockPanel.SetDock(bar, Dock.Top);
            main.Children.Add(bar);
            main.Children.Add(_pages);
            layout.Children.Add(main);
            Content = new Border { Child = layout, Background = Hex("#FF12141B"), BorderBrush = Hex("#22FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };

            Page("\uE713", "Geral", "Como o Beiral se comporta no Windows");
            Card(null);
            Toggle("Iniciar com o Windows", null, StartsWithWindows(), SetStartWithWindows);
            Toggle("Esconder em tela cheia", "N\u00E3o atrapalha jogos e v\u00EDdeos", config.HideInFullscreen, delegate(bool v) { config.HideInFullscreen = v; });
            Card("APAR\u00CANCIA");
            Swatches("Cor de destaque");

            Page("\uE8C8", "Textos", "Hist\u00F3rico da \u00E1rea de transfer\u00EAncia");
            Card(null);
            Toggle("Mostrar textos copiados", "Os recentes ficam s\u00F3 na mem\u00F3ria", config.ShowClips, delegate(bool v) { config.ShowClips = v; });
            Choice("Quantidade de textos", new[] { "3", "5", "8" }, new double[] { 3, 5, 8 }, config.ClipCount, delegate(double v) { config.ClipCount = (int)v; });
            Card("FIXADOS");
            Note("Clique com o bot\u00E3o direito em um texto para fixar (at\u00E9 3). Os fixados s\u00E3o salvos em disco e continuam depois de reiniciar.");
            Button("Desafixar todos", delegate { config.Pinned.Clear(); Commit(); });
            Button("Limpar recentes", clearHistory);

            Page("\uE722", "Prints", "Miniaturas das capturas de tela");
            Card(null);
            Toggle("Mostrar prints recentes", null, config.ShowShots, delegate(bool v) { config.ShowShots = v; });
            Toggle("Salvar imagens copiadas", "Grava em disco. Pastas do OneDrive sobem para a nuvem", config.SaveCopiedImages, delegate(bool v) { config.SaveCopiedImages = v; });
            Card("PASTA");
            var folder = Input("Onde salvar os prints copiados", config.SaveFolder(), delegate(string v) { config.ShotsFolder = v; });
            Button("Escolher pasta\u2026", delegate
            {
                using (var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = config.SaveFolder() })
                {
                    if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    folder.Text = config.ShotsFolder = dialog.SelectedPath;
                    Commit();
                }
            });

            Page("\uEA8F", "Notifica\u00E7\u00F5es", "Avisos que aparecem na p\u00EDlula");
            Card(null);
            Toggle("Notifica\u00E7\u00F5es do Windows", null, config.WindowsNotifications, delegate(bool v) { config.WindowsNotifications = v; });
            Toggle("N\u00E3o perturbe", "Guarda a \u00FAltima sem abrir a p\u00EDlula", config.DoNotDisturb, delegate(bool v) { config.DoNotDisturb = v; });
            Choice("Tempo na tela", new[] { "3 s", "5 s", "10 s" }, new double[] { 3, 5.5, 10 }, config.NotificationSeconds, delegate(double v) { config.NotificationSeconds = v; });
            Button("Permitir acesso \u00E0s notifica\u00E7\u00F5es", RequestAccess);

            Page("\uE71D", "Widgets", "Escolha o que aparece no painel");
            Card(null);
            Toggle("A\u00E7\u00F5es r\u00E1pidas", "Capturar, manter acordado, mudo e bloquear", config.ShowActions, delegate(bool v) { config.ShowActions = v; });
            Toggle("Timer", "5, 15 ou 25 minutos, com aviso no final", config.ShowTimer, delegate(bool v) { config.ShowTimer = v; });
            Toggle("Controles de m\u00EDdia", null, config.ShowMedia, delegate(bool v) { config.ShowMedia = v; });
            Toggle("Bateria", "S\u00F3 aparece em notebooks; avisa em 20%", config.ShowBattery, delegate(bool v) { config.ShowBattery = v; });
            Card("CLIMA");
            Toggle("Mostrar clima", "Consulta o wttr.in", config.ShowWeather, delegate(bool v) { config.ShowWeather = v; });
            Input("Cidade (vazio = detectar pelo IP)", config.City, delegate(string v) { config.City = v; });

            Page("\uE946", "Sobre", "Beiral, uma p\u00EDlula para o seu Windows");
            Card(null);
            Note("Passe o mouse na p\u00EDlula para abrir o painel.\nClique em um texto ou print para copiar.\nBot\u00E3o direito em um texto para fixar.");
            Button("Sair do Beiral", delegate { Application.Current.Shutdown(); });

            Select(0);
            Repaint();
        }

        void Repaint()
        {
            foreach (var paint in _painters) paint();
        }

        static TextBlock Icon(string glyph, double size, string color)
        {
            var t = Label(glyph, size, color);
            t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        static Border Caption(string glyph, string hover, Action click)
        {
            var icon = Icon(glyph, 10, "#FFFFFF");
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Child = icon, Width = 34, Height = 28, CornerRadius = new CornerRadius(7), Background = Brushes.Transparent };
            b.MouseEnter += delegate { b.Background = Hex(hover); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }

        void Page(string glyph, string title, string subtitle)
        {
            int index = _tabs.Count;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icon(glyph, 14, "#B8BECC");
            icon.Margin = new Thickness(0, 0, 11, 0);
            content.Children.Add(icon);
            content.Children.Add(Label(title, 13, "#FFFFFF"));
            var tab = new Border { Child = content, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 3), CornerRadius = new CornerRadius(9), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            tab.MouseEnter += delegate { if (_selected != index) tab.Background = Hex("#0DFFFFFF"); };
            tab.MouseLeave += delegate { if (_selected != index) tab.Background = Brushes.Transparent; };
            tab.MouseLeftButtonUp += delegate { Select(index); };
            _painters.Add(delegate { icon.Foreground = Hex(_selected == index ? _config.Accent : "#80889A"); });
            _tabs.Add(tab);
            _nav.Children.Add(tab);

            _root = new StackPanel { Margin = new Thickness(26, 0, 22, 22) };
            var heading = Label(title, 22, "#FFFFFF");
            heading.FontWeight = FontWeights.SemiBold;
            _root.Children.Add(heading);
            var sub = Label(subtitle, 12, "#80889A");
            sub.Margin = new Thickness(0, 2, 0, 4);
            _root.Children.Add(sub);
            var view = new ScrollViewer { Content = _root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            _views.Add(view);
            _pages.Children.Add(view);
        }

        void Select(int index)
        {
            _selected = index;
            for (int i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].Background = i == index ? Hex("#17FFFFFF") : Brushes.Transparent;
                _views[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            }
            Repaint();
        }

        void Card(string title)
        {
            if (title != null)
            {
                var t = Label(title, 10.5, "#80889A");
                t.FontWeight = FontWeights.SemiBold;
                t.Margin = new Thickness(2, 14, 0, 0);
                _root.Children.Add(t);
            }
            _card = new StackPanel();
            _root.Children.Add(new Border { Child = _card, Background = Hex("#0BFFFFFF"), BorderBrush = Hex("#12FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 7, 16, 9), Margin = new Thickness(0, 9, 0, 0) });
        }

        void Note(string text)
        {
            var t = Label(text, 12, "#B8BECC");
            t.LineHeight = 20;
            t.Margin = new Thickness(0, 5, 0, 3);
            _card.Children.Add(t);
        }

        void Swatches(string title)
        {
            var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var color in Config.Accents)
            {
                string c = color;
                var ring = new Border { Child = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Hex(c) }, Padding = new Thickness(2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Margin = new Thickness(5, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                _painters.Add(delegate { ring.BorderBrush = _config.Accent == c ? Brushes.White : Brushes.Transparent; });
                ring.MouseLeftButtonUp += delegate { _config.Accent = c; Commit(); Repaint(); };
                group.Children.Add(ring);
            }
            Row(title, null, group);
        }

        static async void RequestAccess()
        {
            try
            {
                var op = UserNotificationListener.Current.RequestAccessAsync();
                while (op.Status == Windows.Foundation.AsyncStatus.Started) await System.Threading.Tasks.Task.Delay(50);
                if (op.GetResults() == UserNotificationListenerAccessStatus.Allowed) { MessageBox.Show("Acesso permitido.", "Beiral"); return; }
            }
            catch (Exception) { }
            try { System.Diagnostics.Process.Start("ms-settings:privacy-notifications"); }
            catch (Exception) { }
        }

        static bool StartsWithWindows()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue("Beiral") != null;
        }

        static void SetStartWithWindows(bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue("Beiral", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                else key.DeleteValue("Beiral", false);
            }
        }

        static SolidColorBrush Hex(string c)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            b.Freeze();
            return b;
        }

        static TextBlock Label(string text, double size, string color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Hex(color), TextWrapping = TextWrapping.Wrap };
        }

        void Commit()
        {
            _config.Save();
            _changed();
        }

        void Row(string title, string hint, UIElement control)
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            texts.Children.Add(Label(title, 13, "#FFFFFF"));
            if (hint != null) texts.Children.Add(Label(hint, 11, "#80889A"));
            row.Children.Add(texts);
            _card.Children.Add(row);
        }

        void Toggle(string title, string hint, bool value, Action<bool> set)
        {
            var knob = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Brushes.White, Margin = new Thickness(3) };
            var track = new Border { Child = knob, Width = 38, Height = 20, CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            Action paint = delegate
            {
                track.Background = Hex(value ? _config.Accent : "#FF3A3F4B");
                knob.HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            };
            _painters.Add(paint);
            track.MouseLeftButtonUp += delegate
            {
                value = !value;
                try { set(value); }
                catch (Exception) { value = !value; }
                paint();
                Commit();
            };
            Row(title, hint, track);
        }

        void Choice(string title, string[] names, double[] values, double current, Action<double> set)
        {
            var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var items = new Border[names.Length];
            Action paint = delegate
            {
                for (int i = 0; i < items.Length; i++) {
                    items[i].Background = Hex(values[i] == current ? _config.Accent : "#14FFFFFF");
                    ((TextBlock)items[i].Child).Foreground = Hex(values[i] == current ? "#0F1117" : "#FFFFFF");
                }
            };
            for (int i = 0; i < names.Length; i++)
            {
                double v = values[i];
                items[i] = new Border { Child = Label(names[i], 12, "#FFFFFF"), Padding = new Thickness(11, 4, 11, 4), Margin = new Thickness(4, 0, 0, 0), CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand };
                items[i].MouseLeftButtonUp += delegate { current = v; set(v); paint(); Commit(); };
                group.Children.Add(items[i]);
            }
            _painters.Add(paint);
            Row(title, null, group);
        }

        TextBox Input(string title, string value, Action<string> set)
        {
            var label = Label(title, 13, "#FFFFFF");
            label.Margin = new Thickness(0, 5, 0, 5);
            _card.Children.Add(label);
            var box = new TextBox { Text = value, Background = Hex("#14FFFFFF"), Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = Hex("#26FFFFFF"), Padding = new Thickness(6, 4, 6, 4) };
            string saved = value;
            Action commit = delegate
            {
                if (box.Text == saved) return;
                saved = box.Text;
                set(saved.Trim());
                Commit();
            };
            box.LostKeyboardFocus += delegate { commit(); };
            box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) commit(); };
            Closing += delegate { commit(); };
            _card.Children.Add(box);
            return box;
        }

        void Button(string text, Action click)
        {
            var label = Label(text, 12, "#FFFFFF");
            var b = new Border { Child = label, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 6, 0, 2), CornerRadius = new CornerRadius(8), Background = Hex("#14FFFFFF"), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Hex("#26FFFFFF"); };
            b.MouseLeave += delegate { b.Background = Hex("#14FFFFFF"); };
            b.MouseLeftButtonUp += delegate { click(); };
            _card.Children.Add(b);
        }
    }
}
