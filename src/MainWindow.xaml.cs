using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Forms = System.Windows.Forms;

namespace Vaiven
{
    public partial class MainWindow : Window
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly string[,] Palette = // nombre, oscuro, claro
        {
            { "Stage", "#0B161A", "#DCE7E4" }, { "Panel", "#13242A", "#F5F9F8" }, { "Raised", "#1B3037", "#FFFFFF" },
            { "Line", "#2B464E", "#C5D3D0" }, { "Text", "#EAF2EF", "#10262C" }, { "Muted", "#93ADB2", "#4C666C" },
        };
        static readonly string[,] AccentColors =
        {
            { "Boya", "#FF7A3D" }, { "Faro", "#F5B82E" }, { "Alga", "#4FC586" }, { "Laguna", "#38B6D8" }, { "Coral", "#F77F9B" },
        };
        static readonly string[,] PatternNames =
        {
            { "Subtle", "Sutil" }, { "Sway", "Vaivén" }, { "Circle", "Círculo" }, { "Infinity", "Infinito" }, { "Square", "Cuadrado" }, { "Natural", "Libre" },
        };

        readonly Settings s;
        readonly Engine engine;
        readonly Forms.NotifyIcon tray;
        readonly Icon iconOn = LoadIcon("vaiven.ico"), iconOff = LoadIcon("reposo.ico");
        readonly Forms.ToolStripItem trayToggle;
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly List<PatternView> patternViews = new List<PatternView>();
        IntPtr handle;
        bool quitting, hotkeyWorks, updating;
        int lastFrame;

        public MainWindow(Settings settings)
        {
            s = settings;
            engine = new Engine(s);
            ApplyTheme();
            DataContext = s;
            InitializeComponent();
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            Map.Engine = Tide.Engine = engine;
            Map.Settings = s;
            BuildLists();
            UpdateNote.Text = "Tienes la versión " + Updater.Current + ".";

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir Vaivén", null, (o, e) => Reveal());
            trayToggle = menu.Items.Add("Empezar", null, (o, e) => engine.Toggle());
            menu.Items.Add("Salir", null, (o, e) => Quit());
            tray = new Forms.NotifyIcon { Icon = iconOff, Text = "Vaivén", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };

            engine.Changed += ShowStatus;
            s.PropertyChanged += SettingChanged;
            saveTimer.Tick += (o, e) => { saveTimer.Stop(); s.Save(); };
            CompositionTarget.Rendering += Frame;
            SystemEvents.UserPreferenceChanged += (o, e) => Dispatcher.BeginInvoke(new Action(ApplyTheme));
            SystemEvents.DisplaySettingsChanged += (o, e) => Dispatcher.BeginInvoke(new Action(BuildScreens));
            SystemEvents.SessionEnding += (o, e) => s.Save();
            PreviewKeyDown += CommitOnEnter;

            // El identificador existe aunque la ventana arranque oculta: el atajo global lo necesita.
            handle = new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(handle).AddHook(Hook);
            RegisterHotkey();
            if (s.StartWithWindows) ApplyStartup(); // por si el .exe ha cambiado de carpeta
            if (s.StartRunning) engine.Start();
            ShowStatus();
            WatchUpdates();
        }

        static Icon LoadIcon(string name)
        {
            using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/" + name)).Stream)
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        // ---------- Listas ----------

        void BuildLists()
        {
            for (int i = 0; i < PatternNames.GetLength(0); i++)
            {
                string key = PatternNames[i, 0], name = PatternNames[i, 1];
                var view = new PatternView { Pattern = (Pattern)Enum.Parse(typeof(Pattern), key), Height = 58 };
                var label = new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
                var radio = Option("pattern", name, "Pattern", key);
                radio.Content = new StackPanel { Children = { view, label } };
                view.SetBinding(PatternView.ActiveProperty, new Binding("IsChecked") { Source = radio });
                patternViews.Add(view);
                Patterns.Children.Add(radio);
            }
            for (int i = 0; i < AccentColors.GetLength(0); i++)
            {
                var radio = Option("accent", AccentColors[i, 0], "Accent", AccentColors[i, 0]);
                radio.Style = (Style)FindResource("Chip");
                radio.ToolTip = AccentColors[i, 0];
                radio.Content = new System.Windows.Shapes.Ellipse { Width = 22, Height = 22, Fill = Parse(AccentColors[i, 1]) };
                Accents.Children.Add(radio);
            }
            foreach (var d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                int bit = 1 << d;
                string name = System.Globalization.CultureInfo.GetCultureInfo("es-ES").DateTimeFormat.GetDayName((DayOfWeek)d);
                var box = new CheckBox { Style = (Style)FindResource("Day"), Content = name.Substring(0, 2), Tag = bit };
                AutomationProperties.SetName(box, name);
                OnToggle(box, on => { if (on != ((s.Days & bit) != 0)) s.Days ^= bit; });
                DayList.Children.Add(box);
            }
            BuildScreens();
            SyncLists();
            RefreshApps();
        }

        RadioButton Option(string group, string name, string property, string value)
        {
            var radio = new RadioButton { GroupName = group };
            AutomationProperties.SetName(radio, name);
            radio.SetBinding(RadioButton.IsCheckedProperty, new Binding(property) { Converter = new Is(), ConverterParameter = value });
            return radio;
        }

        void BuildScreens()
        {
            ScreenList.Children.Clear();
            var screens = Forms.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                string device = screens[i].DeviceName;
                var box = new CheckBox
                {
                    Content = "Pantalla " + (i + 1) + (screens[i].Primary ? " (principal)" : ""),
                    Tag = screens[i].Bounds.Width + " × " + screens[i].Bounds.Height,
                    Uid = device
                };
                OnToggle(box, on => { if (on != s.Screens.Split('|').Contains(device)) s.Screens = DesktopMap.Flip(s.Screens, device); });
                ScreenList.Children.Add(box);
            }
            SyncLists();
        }

        /// <summary>Click no salta con los lectores de pantalla; Checked y Unchecked, siempre.</summary>
        static void OnToggle(CheckBox box, Action<bool> action)
        {
            box.Checked += (o, e) => action(true);
            box.Unchecked += (o, e) => action(false);
        }

        void SyncLists()
        {
            foreach (CheckBox box in DayList.Children) box.IsChecked = (s.Days & (int)box.Tag) != 0;
            foreach (CheckBox box in ScreenList.Children) box.IsChecked = s.Screens.Split('|').Contains(box.Uid);
            var path = Paths.Build(s.Pattern, new System.Drawing.Point(5000, 5000), s.Size, new Rectangle(0, 0, 10000, 10000), new Random(7));
            TimeNote.Text = !s.MoveCursor || s.Pattern == Pattern.Subtle ? "Se nota cuando el cursor viaja a la zona elegida y vuelve."
                : "Con esta amplitud, cada recorrido dura unos " + (Paths.Time(path, s.Speed) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " segundos. El traslado a la zona elegida va a la misma velocidad.";
            ZoneText.Text = s.ZoneW == 0 ? "Todavía no has dibujado ninguna."
                : s.ZoneW + " × " + s.ZoneH + " píxeles, desde el punto " + s.ZoneX + ", " + s.ZoneY + ".";
        }

        public class AppItem
        {
            public string Key { get; set; }
            public string Name { get; set; }
            public string Title { get; set; }
            public ImageSource Icon { get; set; }
        }

        void RefreshApps()
        {
            var items = Native.Windows().GroupBy(w => w.Key).Select(g => g.First()).Select(w =>
            {
                var path = Native.ExePath(w.Pid);
                string name = w.Key.Split('|').Last();
                if (path != null && !w.Key.Contains("|"))
                {
                    var description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(description)) name = description;
                }
                return new AppItem { Key = w.Key, Name = name, Title = w.Title, Icon = AppIcon(path) };
            }).OrderBy(x => x.Name).ToList();
            if (s.AppKey != "" && items.All(x => x.Key != s.AppKey)) // la elegida sigue en la lista aunque esté cerrada
                items.Insert(0, new AppItem { Key = s.AppKey, Name = s.AppKey.Split('|').Last(), Title = "Ahora mismo está cerrada" });
            Apps.ItemsSource = items;
        }

        static ImageSource AppIcon(string path)
        {
            if (path == null) return null;
            try
            {
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    return Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch (Exception) { return null; } // sin icono la lista sigue sirviendo
        }

        // ---------- Estado ----------

        void ShowStatus()
        {
            string shortcut = KeyBox.Name_(s.HotkeyMods, s.HotkeyVk), big, small;
            if (engine.Moving) { big = "Moviendo"; small = "Toca el ratón y te lo devuelvo al instante."; }
            else if (!engine.Running) { big = "Listo"; small = engine.Blocked ?? (hotkeyWorks ? "Pulsa Empezar o usa " + shortcut + " desde cualquier programa." : "Pulsa Empezar cuando quieras."); }
            else if (engine.Blocked != null) { big = "En espera"; small = engine.Blocked; }
            else
            {
                int seconds = (int)Math.Ceiling(engine.Remaining.TotalSeconds);
                big = seconds >= 3600 ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss") : TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");
                small = engine.UserActive ? "Estás usando el equipo. Espero a que pares." : "para el próximo movimiento";
            }
            Big.Text = big;
            if (Small.Text != small) Small.Text = small;
            Go.Content = engine.Running ? "Parar" : "Empezar";
            trayToggle.Text = engine.Running ? "Parar" : "Empezar";
            var icon = engine.Running ? iconOn : iconOff;
            if (tray.Icon != icon) tray.Icon = icon;
            string tip = engine.Running ? "Vaivén: en marcha" : "Vaivén: parado";
            if (tray.Text != tip) tray.Text = tip;
        }

        void Frame(object sender, EventArgs e)
        {
            if (!IsVisible || WindowState == WindowState.Minimized || unchecked(Environment.TickCount - lastFrame) < 30) return;
            lastFrame = Environment.TickCount;
            Tide.InvalidateVisual();
            Map.InvalidateVisual();
            foreach (var view in patternViews) if (view.Active && view.IsVisible) view.InvalidateVisual();
        }

        void SettingChanged(object sender, PropertyChangedEventArgs e)
        {
            saveTimer.Stop();
            saveTimer.Start();
            switch (e.PropertyName)
            {
                case "Theme": case "Accent": ApplyTheme(); break;
                case "Place": if (s.Place == Place.App) RefreshApps(); break;
                case "StartWithWindows": ApplyStartup(); break;
                case "HotkeyVk": case "HotkeyMods": RegisterHotkey(); break;
            }
            SyncLists();
        }

        void ApplyTheme()
        {
            bool light = s.Theme == ThemeKind.Light;
            if (s.Theme == ThemeKind.System)
                light = !0.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1));
            var resources = Application.Current.Resources;
            for (int i = 0; i < Palette.GetLength(0); i++) resources[Palette[i, 0]] = Parse(Palette[i, light ? 2 : 1]);
            string accent = AccentColors[0, 1];
            for (int i = 0; i < AccentColors.GetLength(0); i++) if (AccentColors[i, 0] == s.Accent) accent = AccentColors[i, 1];
            resources["Accent"] = Parse(accent);
            resources["OnAccent"] = Parse("#14100C");
        }

        static Brush Parse(string color)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            b.Freeze();
            return b;
        }

        void ApplyStartup()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (s.StartWithWindows) key.SetValue("Vaiven", "\"" + Assembly.GetExecutingAssembly().Location + "\" --bandeja");
                    else key.DeleteValue("Vaiven", false);
            }
            catch (UnauthorizedAccessException) { s.StartWithWindows = false; }
        }

        void RegisterHotkey()
        {
            if (handle == IntPtr.Zero) return;
            Native.UnregisterHotKey(handle, 1);
            hotkeyWorks = Native.RegisterHotKey(handle, 1, (uint)s.HotkeyMods | 0x4000, (uint)s.HotkeyVk);
            HotkeyNote.Text = hotkeyWorks ? "Funciona desde cualquier programa." : "Otro programa ya usa este atajo. Elige uno distinto.";
        }

        IntPtr Hook(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x0312) { engine.Toggle(); handled = true; }
            return IntPtr.Zero;
        }

        // ---------- Actualizaciones ----------

        async void WatchUpdates()
        {
            await Task.Delay(3000);
            Updater.CleanUp();
            while (!quitting)
            {
                await Update(false);
                await Task.Delay(TimeSpan.FromHours(24));
            }
        }

        async void UpdateClick(object sender, RoutedEventArgs e)
        {
            Tabs.SelectedIndex = Tabs.Items.Count - 1; // ahí se cuenta cómo va
            await Dispatcher.BeginInvoke(new Action(UpdateButton.BringIntoView), DispatcherPriority.Loaded);
            await Update(true);
        }

        async Task Update(bool install)
        {
            if (updating) return;
            updating = true;
            UpdateButton.IsEnabled = UpdateBadge.IsEnabled = !install;
            try
            {
                if (install) UpdateNote.Text = "Buscando la última versión…";
                var latest = await Updater.Latest();
                if (latest <= Updater.Current)
                {
                    UpdateBadge.Visibility = Visibility.Collapsed;
                    UpdateNote.Text = "Tienes la versión " + Updater.Current + ", la más reciente.";
                }
                else if (!install)
                {
                    UpdateBadge.Content = "Actualizar a la " + latest;
                    UpdateBadge.Visibility = Visibility.Visible;
                    UpdateNote.Text = "Tienes la versión " + Updater.Current + " y ya está disponible la " + latest + ".";
                }
                else
                {
                    UpdateNote.Text = "Descargando la versión " + latest + ". Vaivén se volverá a abrir solo.";
                    await Updater.Install(latest);
                    ((App)Application.Current).RestartArgs = (IsVisible ? "" : "--bandeja ") + (engine.Running ? "--en-marcha" : "");
                    Quit();
                }
            }
            catch (Exception e) // pase lo que pase, la versión actual sigue funcionando
            {
                if (install)
                    UpdateNote.Text = "No se ha podido actualizar. " + (e is WebException ? "Comprueba tu conexión y vuelve a intentarlo."
                        : e is UnauthorizedAccessException ? "Vaivén no puede escribir en su carpeta: muévelo a otra, por ejemplo Documentos." : e.Message);
            }
            finally
            {
                updating = false;
                UpdateButton.IsEnabled = UpdateBadge.IsEnabled = true;
            }
        }

        // ---------- Ventana ----------

        public void StartMoving() { if (!engine.Running) engine.Start(); }

        public void Reveal()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        void Quit() { quitting = true; Close(); }

        protected override void OnClosing(CancelEventArgs e)
        {
            CommitFocused(); // un número recién escrito también cuenta
            if (s.CloseToTray && !quitting)
            {
                e.Cancel = true;
                Hide();
                if (!s.TrayHintShown)
                {
                    s.TrayHintShown = true;
                    tray.ShowBalloonTip(4000, "Vaivén sigue aquí", "Ábrelo o ciérralo del todo desde este icono, junto al reloj.", Forms.ToolTipIcon.None);
                }
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            engine.Stop();
            s.Save();
            Native.UnregisterHotKey(handle, 1);
            tray.Dispose();
            Application.Current.Shutdown();
        }

        static void CommitFocused()
        {
            var box = Keyboard.FocusedElement as TextBox;
            var binding = box == null || box is KeyBox ? null : box.GetBindingExpression(TextBox.TextProperty);
            if (binding == null) return;
            binding.UpdateSource();
            binding.UpdateTarget(); // si lo escrito no valía, vuelve el valor anterior
        }

        static void CommitOnEnter(object sender, KeyEventArgs e)
        {
            var box = Keyboard.FocusedElement as TextBox;
            if (box == null || box is KeyBox) return;
            int n;
            if (e.Key == Key.Enter) { CommitFocused(); box.SelectAll(); }
            else if ((e.Key == Key.Up || e.Key == Key.Down) && int.TryParse(box.Text, out n))
            {
                box.Text = (n + (e.Key == Key.Up ? 1 : -1)).ToString();
                CommitFocused();
                e.Handled = true;
            }
        }

        // ---------- Botones ----------

        void GoClick(object sender, RoutedEventArgs e) { engine.Toggle(); }
        async void TryClick(object sender, RoutedEventArgs e) { await engine.RunCycle(); }
        void MinimizeClick(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }
        void CloseClick(object sender, RoutedEventArgs e) { Close(); }
        void PresetClick(object sender, RoutedEventArgs e) { s.Interval = int.Parse((string)((Button)sender).Tag); }
        void UseF15Click(object sender, RoutedEventArgs e) { s.ActionVk = 0x7E; }
        void RefreshAppsClick(object sender, RoutedEventArgs e) { RefreshApps(); }
        void NewsClick(object sender, RoutedEventArgs e) { Process.Start(Updater.Releases); }

        void AppPicked(object sender, SelectionChangedEventArgs e)
        {
            var item = Apps.SelectedItem as AppItem;
            if (item != null) s.AppKey = item.Key;
        }

        void ResetClick(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "Se perderán todos tus ajustes actuales.", "Restablecer ajustes", MessageBoxButton.OKCancel) == MessageBoxResult.OK) s.Reset();
        }

        void DrawZoneClick(object sender, RoutedEventArgs e)
        {
            Hide();
            var picker = new ZonePicker((Brush)FindResource("Accent"));
            if (picker.ShowDialog() == true)
            {
                s.ZoneX = picker.Zone.X; s.ZoneY = picker.Zone.Y; s.ZoneW = picker.Zone.Width; s.ZoneH = picker.Zone.Height;
            }
            Reveal();
        }
    }
}
