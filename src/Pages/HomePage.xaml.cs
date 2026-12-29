using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace Vaiven
{
    public partial class HomePage : UserControl
    {
        readonly MainWindow shell = MainWindow.Shell;
        readonly Engine engine = MainWindow.Shell.Engine;
        readonly Dictionary<string, TextBlock> values = new Dictionary<string, TextBlock>();
        bool wasMoving;

        public HomePage()
        {
            InitializeComponent();
            Map.Engine = Tide.Engine = engine;
            Row("Ubicación", "Dónde");
            Row("Movimiento", "Recorrido");
            Row("Movimiento", "Velocidad");
            Row("Movimiento", "Amplitud");
            Row("Programación", "Intervalo");
            foreach (var name in new[] { "Último movimiento", "Movimientos", "Tiempo en marcha", "Próxima ejecución" }) Fact(name);
            Store.Live.PropertyChanged += (o, e) => Describe();
            Store.ProfileChanged += Describe;
            engine.Changed += Update;
            IsVisibleChanged += (o, e) => Update();
            Describe();
            Update();
        }

        void Row(string section, string name)
        {
            var value = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right, Foreground = (Brush)FindResource("Text") };
            value.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            var label = new TextBlock { Text = name, Margin = new Thickness(0, 0, 16, 0) };
            DockPanel.SetDock(label, Dock.Left);
            var row = new Button { Style = (Style)FindResource("Link"), HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "Ir a " + section, Content = new DockPanel { Children = { label, value } } };
            row.Click += (o, e) => shell.Go(section);
            values[name] = value;
            Summary.Children.Add(row);
        }

        void Fact(string name)
        {
            var value = new TextBlock { FontSize = 18, FontFamily = (FontFamily)FindResource("Display"), Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            values[name] = value;
            Facts.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { new TextBlock { Text = name, Style = (Style)FindResource("Note") }, value } });
        }

        void Describe()
        {
            var s = Store.Live;
            Put("Dónde", Texts.Where(s));
            Put("Recorrido", Texts.How(s));
            Put("Velocidad", Texts.SpeedName(s.Speed));
            Put("Amplitud", !s.MoveCursor ? "—" : s.Pattern == Pattern.Subtle ? "1 px" : s.Size + " px");
            Put("Intervalo", Texts.Every(s));
            foreach (Button row in Summary.Children)
            {
                var texts = (DockPanel)row.Content;
                AutomationProperties.SetName(row, ((TextBlock)texts.Children[0]).Text + ": " + ((TextBlock)texts.Children[1]).Text);
            }
            ProfileButton.Content = "Perfil: " + Store.Active.Name + "  ▾";
        }

        void Put(string name, string text) { if (values[name].Text != text) values[name].Text = text; }

        void Update()
        {
            if (!IsVisible) return;
            var state = engine.State;
            string big = state == State.Running && engine.Next != null ? Texts.Countdown(shell.Seconds) : Theme.Name(state);
            bool words = !char.IsDigit(big[0]);
            Big.FontSize = words && big.Length > 12 ? 52 : words ? 64 : 78;
            if (Big.Text != big) Big.Text = big;
            string small = shell.Detail();
            if (Small.Text != small) Small.Text = small;
            // Si el estado ya está escrito en grande, no se repite al lado.
            Pill.Visibility = words ? Visibility.Hidden : Visibility.Visible;
            Big.SetResourceReference(TextBlock.ForegroundProperty, state == State.Error ? "Bad" : words && Theme.Of(state) == "Warn" ? "Warn" : "Text");
            StateText.Text = Theme.Name(state);
            Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, Theme.Of(state));

            // Solo las acciones que tienen sentido ahora.
            Go.Content = shell.GoText;
            PauseButton.Visibility = engine.Running && !engine.Paused ? Visibility.Visible : Visibility.Collapsed;
            StopButton.Visibility = engine.Paused ? Visibility.Visible : Visibility.Collapsed;
            TryButton.Visibility = engine.Running ? Visibility.Collapsed : Visibility.Visible;
            TryButton.IsEnabled = !engine.Moving;

            Put("Último movimiento", engine.LastMove == null ? "Ninguno aún" : Texts.Ago(engine.LastMove.Value));
            Put("Movimientos", engine.Moves.ToString("N0", Texts.Spanish));
            Put("Tiempo en marcha", engine.Running ? Texts.Short(engine.Elapsed.TotalSeconds) : "—");
            DateTime? next = engine.Next == null ? null : (DateTime?)engine.Next.Value.ToLocalTime();
            if (state == State.OffSchedule) next = Week.Next(Store.Live.Week, DateTime.Now);
            string when = next == null ? "—" : next.Value.Date == DateTime.Today ? next.Value.ToString("HH:mm:ss") : Texts.When(next.Value);
            Put("Próxima ejecución", when);

            if (engine.Moving != wasMoving && Frames.Animated)
            {
                var pulse = new ScaleTransform();
                Big.RenderTransform = pulse;
                var a = new DoubleAnimation(engine.Moving ? 0.94 : 1.03, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                pulse.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                pulse.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                Big.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(320)));
            }
            wasMoving = engine.Moving;
        }

        void ProfileClick(object sender, RoutedEventArgs e)
        {
            var menu = MainWindow.Menu(ProfileButton);
            foreach (var p in Store.Profiles) { var profile = p; MainWindow.AddItem(menu, p.Name, () => Store.Switch(profile), p == Store.Active); }
            MainWindow.AddItem(menu, "Administrar perfiles…", () => shell.Go("Avanzado"));
            menu.IsOpen = true;
        }

        void PauseClick(object sender, RoutedEventArgs e)
        {
            var menu = MainWindow.Menu(PauseButton);
            MainWindow.AddItem(menu, "Hasta que la reanude", () => engine.Pause(null));
            foreach (int m in new[] { 15, 30, 60, 120 }) { int minutes = m; MainWindow.AddItem(menu, "Durante " + Texts.Long(m * 60), () => engine.Pause(TimeSpan.FromMinutes(minutes))); }
            menu.IsOpen = true;
        }

        void GoClick(object sender, RoutedEventArgs e) { shell.GoClick(sender, e); }
        void StopClick(object sender, RoutedEventArgs e) { engine.Stop(null); }
        void TryClick(object sender, RoutedEventArgs e) { shell.TryClick(sender, e); }
    }
}
