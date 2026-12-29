using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Vaiven
{
    /// <summary>El armazón: navegación, bandeja, atajos y avisos. Cada sección es una página aparte.</summary>
    public partial class MainWindow : Window
    {
        class Section
        {
            public string Name, Icon, Note;
            public Func<UserControl> Create;
            public UserControl Page;
            public string[] Reset; // propiedades que devuelve a su valor inicial
            public Bag Bag;
            public RadioButton Button;
        }

        public static MainWindow Shell { get; private set; }
        public readonly Engine Engine = new Engine(Store.Live);
        /// <summary>Nombre de cada atajo configurado y si Windows lo ha aceptado.</summary>
        public readonly Dictionary<string, bool> Hotkeys = new Dictionary<string, bool>();
        public event Action HotkeysChanged;
        public readonly UpdateState Updates;

        readonly List<Section> sections;
        readonly Tray tray;
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        readonly DispatcherTimer statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        Section current;
        IntPtr handle;
        bool quitting;
        string saveProblem;
        TaskCompletionSource<bool> asking;

        public MainWindow()
        {
            Shell = this;
            Theme.Apply(Store.Prefs);
            DataContext = Store.Live;
            InitializeComponent();
            sections = new List<Section>
            {
                new Section { Name = "Inicio", Icon = "\uE80F", Create = () => new HomePage() },
                new Section { Name = "Ubicación", Icon = "\uE707", Note = "En qué parte del escritorio se mueve el ratón.", Create = () => new LocationPage(), Bag = Store.Live,
                    Reset = new[] { "Place", "AroundCursor", "AroundSize", "Screens", "Zones", "Order", "AppKey", "OnlyForeground", "OnlyUncovered", "StopWithApp", "ReturnCursor", "EdgeMargin", "AvoidTaskbar" } },
                new Section { Name = "Movimiento", Icon = "\uE7C2", Note = "Qué recorrido hace, a qué tamaño y a qué velocidad.", Create = () => new MotionPage(), Bag = Store.Live,
                    Reset = new[] { "MoveCursor", "Pattern", "PathId", "Size", "Speed", "Accel", "AccelIn", "AccelOut", "PauseStart", "PauseMiddle", "PauseEnd", "PauseCount", "PauseMs",
                        "Click", "ClickCount", "ClickGap", "ClickFirst", "Scroll", "ScrollHorizontal", "ScrollKind", "ScrollNotches", "PressKey", "ActionKey" } },
                new Section { Name = "Programación", Icon = "\uE787", Note = "Cada cuánto se mueve, en qué horario y cuándo termina.", Create = () => new ProgramPage(), Bag = Store.Live,
                    Reset = new[] { "IntervalKind", "Interval", "IntervalMax", "IntervalMargin", "ScheduleOn", "Week", "RestOn", "WorkSeconds", "RestSeconds", "StopAfterOn", "StopAfter", "StopMovesOn", "StopMoves", "StopAtOn", "StopAt" } },
                new Section { Name = "Comportamiento", Icon = "\uE9E9", Note = "Cómo convive contigo y con Windows.", Create = () => new BehaviorPage(), Bag = Store.Live,
                    Reset = new[] { "YieldToUser", "YieldSeconds", "YieldMove", "YieldClicks", "YieldKeys", "PauseFullscreen", "PauseWithApps", "PauseApps", "PauseAppsFront", "StopOnLock", "Awake", "SkipOnBattery", "SkipOnSaver",
                        "StartWithWindows", "StartKind", "StartRunning", "AlwaysOnTop", "MinimizeToTray", "CloseToTray", "ConfirmExit", "RememberWindow" } },
                new Section { Name = "Apariencia", Icon = "\uE790", Note = "Los cambios se ven al momento en toda la ventana.", Create = () => new LookPage(), Bag = Store.Prefs,
                    Reset = new[] { "Theme", "Tone", "Accent", "Scale", "Animations", "ShowExtras" } },
                new Section { Name = "Avanzado", Icon = "\uEC7A", Note = "Perfiles, actividad y herramientas para resolver problemas.", Create = () => new AdvancedPage() },
                new Section { Name = "Ajustes", Icon = "\uE713", Note = "Atajos de teclado, actualizaciones y privacidad.", Create = () => new SettingsPage(), Bag = Store.Prefs,
                    Reset = new[] { "KeyToggle", "KeyPause", "KeyTry", "KeyOpen", "KeyProfile", "CheckUpdates", "AutoUpdate", "KeepHistory" } },
            };
            foreach (var section in sections)
            {
                var target = section;
                section.Button = new RadioButton { Style = (Style)FindResource("Nav"), Content = section.Name, Tag = section.Icon };
                section.Button.Checked += (o, e) => Open(target);
                (section.Name == "Ajustes" ? NavBottom : Nav).Children.Add(section.Button);
            }
            Updates = new UpdateState(this);
            VersionLink.Content = "Versión " + Updater.Current;

            tray = new Tray(Engine, Reveal, () => Quit(true));
            Engine.Changed += ShowStatus;
            Store.Live.PropertyChanged += (o, e) => SaveSoon();
            Store.Prefs.PropertyChanged += PrefChanged;
            Store.ProfileChanged += () => { SaveSoon(); ShowStatus(); };
            saveTimer.Tick += (o, e) => Save();
            statsTimer.Tick += (o, e) => { if (Engine.Running) Save(); };
            statsTimer.Start();
            SystemEvents.UserPreferenceChanged += (o, e) => Dispatcher.BeginInvoke(new Action(() => Theme.Apply(Store.Prefs)));
            SystemEvents.SessionEnding += (o, e) => { Engine.Stop("Windows se está cerrando."); Store.Save(); };
            IsVisibleChanged += (o, e) => Watch();
            StateChanged += OnStateChanged;
            SizeChanged += (o, e) => Adapt();
            EventManager.RegisterClassHandler(typeof(TextBox), LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(ShowRealValue));
            PreviewKeyDown += Keys;

            // El identificador existe aunque la ventana arranque oculta: los atajos globales lo necesitan.
            handle = new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(handle).AddHook(Hook);
            RegisterHotkeys();
            ApplyScale();
            Locate();
            if (Store.Prefs.StartWithWindows) ApplyStartup(); // por si el .exe ha cambiado de carpeta
            sections[0].Button.IsChecked = true;
            if (Store.Prefs.StartRunning) Engine.Start();
            ShowStatus();
            Updates.Watch();
            if (Store.Problem != null) { History.Add("Error", Store.Problem); Loaded += (o, e) => Toast(Store.Problem); }
            if (!Store.Prefs.Welcomed) Welcome();
        }

        // ---------- Navegación ----------

        public void Go(string name) { sections.First(x => x.Name == name).Button.IsChecked = true; }

        void Open(Section section)
        {
            current = section;
            if (section.Page == null) section.Page = section.Create();
            bool home = section.Name == "Inicio";
            Header.Visibility = Bar.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
            PageTitle.Text = section.Name;
            PageNote.Text = section.Note;
            ResetButton.Visibility = section.Reset == null ? Visibility.Collapsed : Visibility.Visible;
            Host.Content = section.Page;
            Scroll.ScrollToTop();
            ShowStatus();
            if (!Frames.Animated) return;
            var move = new TranslateTransform();
            Host.RenderTransform = move;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
            // Al acabar se quita todo: con una transformación puesta, WPF dibuja el texto menos nítido.
            var slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
            slide.Completed += (o, e) => { if (Host.RenderTransform != move) return; Host.RenderTransform = null; Host.BeginAnimation(OpacityProperty, null); };
            move.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        async void ResetClick(object sender, RoutedEventArgs e)
        {
            if (!await Ask("¿Restablecer " + current.Name + "?", "Esta sección volverá a sus valores iniciales. El resto no cambia.", "Restablecer")) return;
            current.Bag.Reset(current.Reset);
            if (current.Name == "Comportamiento") Store.Prefs.Reset(current.Reset); // mezcla ajustes del perfil y de la aplicación
            History.Add("Ajustes", "Sección " + current.Name + " restablecida.");
            Toast(current.Name + " ha vuelto a sus valores iniciales.");
        }

        void VersionClick(object sender, RoutedEventArgs e)
        {
            Go("Ajustes");
            Dispatcher.BeginInvoke(new Action(((SettingsPage)current.Page).ShowUpdates), DispatcherPriority.Loaded);
        }

        /// <summary>Con poco ancho, la barra lateral se queda en iconos.</summary>
        void Adapt()
        {
            bool wide = ActualWidth * 100 / Store.Prefs.Scale >= 1000;
            Side.Tag = wide ? "wide" : "narrow";
            Side.Width = wide ? 222 : 74;
            Brand.Visibility = SideText.Visibility = VersionLink.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            var home = sections[0].Page;
            if (home != null) home.MinHeight = Math.Max(0, Scroll.ActualHeight - 20);
        }

        void ApplyScale()
        {
            double k = Store.Prefs.Scale / 100.0;
            Root.LayoutTransform = k == 1 ? null : new ScaleTransform(k, k);
            Adapt();
        }

        // ---------- Estado ----------

        void ShowStatus()
        {
            var state = Engine.State;
            var brush = (Brush)FindResource(Theme.Of(state));
            string name = Theme.Name(state);
            SideDot.Fill = BarDot.Fill = brush;
            string side = state == State.Running && Engine.Next != null ? Texts.Countdown(Seconds) : name;
            if (SideText.Text != side) SideText.Text = side;
            tray.Show(Engine);
            if (current == null || Bar.Visibility != Visibility.Visible) return;
            BarTitle.Text = name;
            BarNote.Text = Detail();
            BarGo.Content = GoText;
            BarTry.Visibility = Engine.Running ? Visibility.Collapsed : Visibility.Visible;
            BarTry.IsEnabled = !Engine.Moving;
        }

        public int Seconds { get { return (int)Math.Ceiling(Engine.Remaining.TotalSeconds); } }

        /// <summary>El botón principal siempre dice lo que va a hacer.</summary>
        public string GoText { get { return Engine.Paused ? "Reanudar" : Engine.Running ? "Parar" : "Empezar"; } }

        public string Detail()
        {
            switch (Engine.State)
            {
                case State.Running: return "Próximo movimiento en " + Texts.Long(Seconds) + ".";
                case State.Moving: return "Toca el ratón y te lo devuelve al instante.";
                case State.Ready:
                    bool works;
                    if (Engine.Reason != null) return Engine.Reason;
                    return Hotkeys.TryGetValue("Empezar o parar", out works) && works ? "Pulsa Empezar o usa " + KeyBox.Name_(Store.Prefs.KeyToggle) + " desde cualquier programa." : "Pulsa Empezar cuando quieras.";
                default: return Engine.Reason ?? "";
            }
        }

        public void GoClick(object sender, RoutedEventArgs e) { if (Engine.Paused) Engine.Resume(); else Engine.Toggle(); }

        public async void TryClick(object sender, RoutedEventArgs e) { await Engine.RunCycle(); }

        void Watch()
        {
            bool seen = IsVisible && WindowState != WindowState.Minimized;
            Engine.Watched = seen;
            Frames.Paused = !seen;
        }

        // ---------- Avisos ----------

        public void Toast(string text)
        {
            ToastText.Text = text;
            var show = new DoubleAnimationUsingKeyFrames();
            double seconds = 2 + text.Length / 25.0;
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(130)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(seconds)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(seconds + 0.3)));
            ToastBox.BeginAnimation(OpacityProperty, show);
        }

        public Task<bool> Ask(string title, string text, string yes, string no = "Cancelar")
        {
            if (asking != null) asking.TrySetResult(false);
            asking = new TaskCompletionSource<bool>();
            AskTitle.Text = title;
            AskText.Text = text;
            AskYes.Content = yes;
            AskNo.Content = no;
            AskBox.Visibility = Overlay.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(() => AskYes.Focus()), DispatcherPriority.Loaded);
            return asking.Task;
        }

        void Answer(bool yes)
        {
            AskBox.Visibility = Visibility.Collapsed;
            if (WelcomeHost.Content == null) Overlay.Visibility = Visibility.Collapsed;
            var task = asking;
            asking = null;
            if (task != null) task.TrySetResult(yes);
        }

        void AskYesClick(object sender, RoutedEventArgs e) { Answer(true); }
        void AskNoClick(object sender, RoutedEventArgs e) { Answer(false); }

        public void Welcome()
        {
            AskBox.Visibility = Visibility.Collapsed;
            WelcomeHost.Content = new WelcomePage();
            Overlay.Visibility = Visibility.Visible;
        }

        public void EndWelcome()
        {
            Store.Prefs.Welcomed = true;
            WelcomeHost.Content = null;
            Overlay.Visibility = Visibility.Collapsed;
        }

        /// <summary>Un menú con el aspecto de la aplicación, bajo el botón.</summary>
        public static ContextMenu Menu(FrameworkElement under)
        {
            return new ContextMenu { PlacementTarget = under, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        }

        public static void AddItem(ContextMenu menu, string text, Action action, bool isChecked = false)
        {
            var item = new MenuItem { Header = text, IsChecked = isChecked };
            item.Click += (o, e) => action();
            menu.Items.Add(item);
        }

        // ---------- Guardar y aplicar ----------

        public void SaveSoon() { saveTimer.Stop(); saveTimer.Start(); }

        public void Save()
        {
            saveTimer.Stop();
            string problem = Store.Save();
            if (problem != null && problem != saveProblem) { History.Add("Error", "No se han podido guardar los ajustes. " + problem); Toast("No se han podido guardar los ajustes. " + problem); }
            saveProblem = problem;
        }

        void PrefChanged(object sender, PropertyChangedEventArgs e)
        {
            SaveSoon();
            switch (e.PropertyName)
            {
                case "Theme": case "Accent": case "Tone": Theme.Apply(Store.Prefs); ShowStatus(); break;
                case "Scale": ApplyScale(); break;
                case "StartWithWindows": ApplyStartup(); break;
                case "KeyToggle": case "KeyPause": case "KeyTry": case "KeyOpen": case "KeyProfile": RegisterHotkeys(); break;
            }
        }

        void ApplyStartup()
        {
            if (Store.Isolated) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    if (Store.Prefs.StartWithWindows) key.SetValue("Vaiven", "\"" + Assembly.GetExecutingAssembly().Location + "\" --inicio");
                    else key.DeleteValue("Vaiven", false);
            }
            catch (UnauthorizedAccessException) { Store.Prefs.StartWithWindows = false; Toast("Windows no deja cambiar los programas de inicio."); }
        }

        void RegisterHotkeys()
        {
            if (handle == IntPtr.Zero) return;
            var p = Store.Prefs;
            var keys = new[] { p.KeyToggle, p.KeyPause, p.KeyTry, p.KeyOpen, p.KeyProfile };
            var names = new[] { "Empezar o parar", "Pausar o reanudar", "Probar una vez", "Abrir la ventana", "Cambiar de perfil" };
            Hotkeys.Clear();
            for (int i = 0; i < keys.Length; i++) Native.UnregisterHotKey(handle, i + 1);
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] != 0) Hotkeys[names[i]] = Native.RegisterHotKey(handle, i + 1, (uint)(keys[i] >> 8) | 0x4000, (uint)(keys[i] & 0xFF));
            if (HotkeysChanged != null) HotkeysChanged();
        }

        IntPtr Hook(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x020E) TestPad.Horizontal((short)(w.ToInt64() >> 16)); // WPF no avisa de la rueda horizontal
            if (message != 0x0312) return IntPtr.Zero;
            handled = true;
            switch (w.ToInt32())
            {
                case 1: Engine.Toggle(); break;
                case 2: if (Engine.Paused) Engine.Resume(); else Engine.Pause(null); break;
                case 3: TryClick(null, null); break;
                case 4: Reveal(); break;
                case 5: Store.Next(); tray.Tell("Perfil " + Store.Active.Name, Texts.How(Store.Live) + ", " + Texts.Every(Store.Live).ToLower(Texts.Spanish) + "."); break;
            }
            return IntPtr.Zero;
        }

        // ---------- Ventana ----------

        /// <summary>Donde se quedó, si esa pantalla sigue conectada; si no, en el centro.</summary>
        void Locate()
        {
            double w, h, x, y;
            var v = Store.Prefs.Window.Split(';');
            var number = CultureInfo.InvariantCulture;
            if (Store.Prefs.RememberWindow && v.Length == 5 && double.TryParse(v[0], NumberStyles.Float, number, out x) && double.TryParse(v[1], NumberStyles.Float, number, out y)
                && double.TryParse(v[2], NumberStyles.Float, number, out w) && double.TryParse(v[3], NumberStyles.Float, number, out h)
                && x + w > SystemParameters.VirtualScreenLeft + 80 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80
                && y >= SystemParameters.VirtualScreenTop - 10 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80)
            {
                Left = x; Top = y; Width = Math.Max(MinWidth, w); Height = Math.Max(MinHeight, h);
                if (v[4] == "1") WindowState = WindowState.Maximized;
                return;
            }
            var area = SystemParameters.WorkArea;
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + (area.Height - Height) / 2;
        }

        void Remember()
        {
            var r = RestoreBounds;
            if (Store.Prefs.RememberWindow && !r.IsEmpty)
                Store.Prefs.Window = string.Format(CultureInfo.InvariantCulture, "{0:0};{1:0};{2:0};{3:0};{4}", r.X, r.Y, r.Width, r.Height, WindowState == WindowState.Maximized ? 1 : 0);
        }

        public void Reveal()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        void OnStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized && Store.Prefs.MinimizeToTray) HideToTray();
            Watch();
            Adapt();
        }

        void HideToTray()
        {
            Hide();
            if (Store.Prefs.TrayHintShown) return;
            Store.Prefs.TrayHintShown = true;
            tray.Tell("Vaivén sigue aquí", "Ábrelo o ciérralo del todo desde este icono, junto al reloj.");
        }

        public async void Quit(bool ask)
        {
            if (ask && Store.Prefs.ConfirmExit)
            {
                Reveal();
                if (!await Ask("¿Salir de Vaivén?", Engine.Running ? "Dejará de mover el ratón." : "Podrás abrirlo de nuevo cuando quieras.", "Salir")) return;
            }
            quitting = true;
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            CommitFocused(); // un número recién escrito también cuenta
            Remember();
            if (!quitting)
            {
                e.Cancel = true;
                if (Store.Prefs.CloseToTray) HideToTray(); else Dispatcher.BeginInvoke(new Action(() => Quit(true)));
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            Engine.Stop("Vaivén se ha cerrado.");
            Store.Save();
            for (int i = 1; i <= 5; i++) Native.UnregisterHotKey(handle, i);
            tray.Dispose();
            Application.Current.Shutdown();
        }

        static System.Windows.Data.BindingExpression Bound(object box)
        {
            var text = box as TextBox;
            return text == null || text is KeyBox ? null : text.GetBindingExpression(TextBox.TextProperty);
        }

        static void CommitFocused()
        {
            var binding = Bound(Keyboard.FocusedElement);
            if (binding == null) return;
            binding.UpdateSource();
            binding.UpdateTarget();
        }

        /// <summary>Si lo escrito no valía o se ha ajustado a los límites, la casilla enseña el valor que de verdad se usa.</summary>
        static void ShowRealValue(object sender, KeyboardFocusChangedEventArgs e)
        {
            var binding = Bound(sender);
            if (binding != null) binding.UpdateTarget();
        }

        void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && AskBox.IsVisible && asking != null) { Answer(false); e.Handled = true; return; }
            // Ctrl + 1…8 va a cada sección.
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key < Key.D1 + sections.Count && !Overlay.IsVisible && !(Keyboard.FocusedElement is KeyBox))
            {
                sections[e.Key - Key.D1].Button.IsChecked = true;
                e.Handled = true;
                return;
            }
            var box = Keyboard.FocusedElement as TextBox;
            if (Bound(box) == null) return;
            int n;
            if (e.Key == Key.Enter) { CommitFocused(); box.SelectAll(); }
            else if ((e.Key == Key.Up || e.Key == Key.Down) && int.TryParse(box.Text, out n))
            {
                box.Text = (n + (e.Key == Key.Up ? 1 : -1)).ToString();
                CommitFocused();
                e.Handled = true;
            }
        }

        void MinimizeClick(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }
        void MaximizeClick(object sender, RoutedEventArgs e) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        void CloseClick(object sender, RoutedEventArgs e) { Close(); }

        public void ShowBadge(string text)
        {
            UpdateBadge.Content = text;
            UpdateBadge.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
