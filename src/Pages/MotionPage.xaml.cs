using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Vaiven
{
    /// <summary>El nombre de cada sentido de la rueda, según sea vertical u horizontal.</summary>
    public class WheelText : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture)
        {
            bool side = (bool)value;
            switch ((string)parameter)
            {
                case "Down": return side ? "A la derecha" : "Hacia abajo";
                case "Up": return side ? "A la izquierda" : "Hacia arriba";
                default: return "Ida y vuelta";
            }
        }

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) { return Binding.DoNothing; }
    }

    /// <summary>Un sitio seguro donde probar los clics, la rueda y la tecla de verdad.</summary>
    public class TestPad : Border
    {
        static TestPad active;
        readonly TextBlock result = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
        readonly Button button = new Button { Content = "Probar aquí", VerticalAlignment = VerticalAlignment.Center };
        bool testing;

        public TestPad()
        {
            Focusable = true;
            FocusVisualStyle = null;
            CornerRadius = new CornerRadius(10);
            BorderThickness = new Thickness(1.5);
            Padding = new Thickness(18, 14, 18, 14);
            SetResourceReference(BackgroundProperty, "Panel");
            SetResourceReference(BorderBrushProperty, "Line");
            button.SetResourceReference(StyleProperty, "Secondary");
            result.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            result.Text = "El cursor vendrá aquí, hará las acciones activadas y verás lo que ha llegado.";
            AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
            DockPanel.SetDock(button, Dock.Right);
            Child = new DockPanel { Children = { button, new StackPanel { Margin = new Thickness(0, 0, 18, 0), Children = { new TextBlock { Text = "Zona de pruebas" }, result } } } };
            button.Click += async (o, e) =>
            {
                if (testing) return;
                var s = Store.Live;
                if (s.Click == ClickKind.None && !s.Scroll && !s.PressKey) { result.Text = "No hay ninguna acción activada."; return; }
                testing = true;
                active = this;
                result.Text = "";
                var start = Native.Cursor();
                try
                {
                    BringIntoView();
                    UpdateLayout();
                    var p = PointToScreen(new System.Windows.Point(40, ActualHeight / 2));
                    Native.MoveTo(new System.Drawing.Point((int)p.X, (int)p.Y));
                    Focus();
                    await System.Threading.Tasks.Task.Delay(200);
                    await MainWindow.Shell.Engine.Actions(true);
                    await System.Threading.Tasks.Task.Delay(300);
                    if (result.Text == "") result.Text = "No ha llegado nada. Puede que otra ventana tape esta zona.";
                }
                finally { testing = false; active = null; Native.MoveTo(start); }
            };
        }

        void Log(string text) { if (testing) result.Text += (result.Text == "" ? "Ha llegado: " : ", ") + text; }

        public static void Horizontal(int delta) { if (active != null) active.Log("rueda a la " + (delta > 0 ? "derecha" : "izquierda") + " " + Math.Abs(delta) / 120); }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            if (!testing) return;
            Log(e.ChangedButton == MouseButton.Right ? "clic derecho" : e.ClickCount == 2 ? "doble clic" : "clic izquierdo");
            e.Handled = true;
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            if (!testing) return;
            Log("rueda hacia " + (e.Delta > 0 ? "arriba " : "abajo ") + Math.Abs(e.Delta) / 120);
            e.Handled = true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!testing) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            int vk = KeyInterop.VirtualKeyFromKey(key);
            bool modifier = key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin;
            e.Handled = true;
            if (modifier && (Store.Live.ActionKey & 0xFF) > 0x12) return; // solo acompaña a otra tecla
            Log("tecla " + KeyBox.Name_(modifier ? Store.Live.ActionKey : (int)Keyboard.Modifiers << 8 | vk));
        }
    }

    public partial class MotionPage : UserControl
    {
        static Settings S { get { return Store.Live; } }
        bool loading;

        public MotionPage()
        {
            InitializeComponent();
            for (int i = 0; i < Texts.Patterns.GetLength(0); i++)
            {
                string key = Texts.Patterns[i, 0], name = Texts.Patterns[i, 1];
                var view = new PatternView { Pattern = (Pattern)Enum.Parse(typeof(Pattern), key), Height = 54 };
                var radio = new RadioButton { GroupName = "pattern", ToolTip = Texts.Patterns[i, 2], Padding = new Thickness(10, 9, 10, 9) };
                AutomationProperties.SetName(radio, name);
                AutomationProperties.SetHelpText(radio, Texts.Patterns[i, 2]);
                radio.SetBinding(RadioButton.IsCheckedProperty, new Binding("Pattern") { Converter = new Is(), ConverterParameter = key });
                radio.Content = new StackPanel { Children = { view, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) } } };
                view.SetBinding(PatternView.ActiveProperty, new Binding("IsChecked") { Source = radio });
                view.SetBinding(PatternView.HoverProperty, new Binding("IsMouseOver") { Source = radio });
                Patterns.Children.Add(radio);
            }
            PathList.ItemsSource = Store.Paths;
            Editor.Changed += MainWindow.Shell.Save;
            S.PropertyChanged += Changed;
            if (S.Click != ClickKind.None || S.Scroll || S.PressKey) ActionsCard.IsExpanded = true;
            Describe();
        }

        void Changed(object sender, PropertyChangedEventArgs e) { Describe(); }

        void Describe()
        {
            EditorCard.Visibility = S.MoveCursor && S.Pattern == Pattern.Custom ? Visibility.Visible : Visibility.Collapsed;
            var path = Store.PathOf(S);
            if (Editor.Path != path || PathList.SelectedItem != path) ShowPath(path);
            SizeNote.Text = S.Pattern == Pattern.Subtle ? "Sutil siempre se mueve un píxel." : "De punta a punta. Si no cabe en la zona, se reduce lo justo.";
            if (!S.MoveCursor || S.Pattern == Pattern.Subtle) { TimeNote.Text = "Se nota cuando el cursor viaja a la zona elegida y vuelve."; return; }
            var route = Paths.Build(S.Pattern, new PointF(5000, 5000), S.Size, new RectangleF(0, 0, 10000, 10000), new Random(7), path);
            TimeNote.Text = "Cada recorrido dura unos " + (Paths.Time(route.Length, S.Speed) / 1000.0).ToString("0.0", Texts.Spanish) + " segundos. El traslado a la zona va a la misma velocidad, sin pasar de 1,5 segundos.";
        }

        // ---------- Recorridos propios ----------

        void ShowPath(DrawnPath path)
        {
            loading = true;
            Editor.Path = path;
            PathList.SelectedItem = path;
            PathName.Text = path == null ? "" : path.Name;
            Curve.Value = path == null ? 0 : path.Curve;
            Closed.IsChecked = path != null && path.Closed;
            CurveText.Text = Curve.Value == 0 ? "Rectas" : (int)Curve.Value + " %";
            PathName.IsEnabled = Curve.IsEnabled = Closed.IsEnabled = path != null;
            loading = false;
        }

        void PathPicked(object sender, SelectionChangedEventArgs e)
        {
            var path = PathList.SelectedItem as DrawnPath;
            if (loading || path == null) return;
            S.PathId = path.Id;
            Describe();
        }

        void Add(DrawnPath path)
        {
            Store.Paths.Add(path);
            S.PathId = path.Id;
            Describe();
            MainWindow.Shell.Save();
        }

        void NewPath(object sender, RoutedEventArgs e) { Add(DrawnPath.New("Recorrido " + (Store.Paths.Count + 1), "0.1,0.5 0.5,0.15 0.9,0.5", 60, true)); }

        void CopyPath(object sender, RoutedEventArgs e)
        {
            var p = Editor.Path;
            if (p != null) Add(DrawnPath.New(p.Name + " (copia)", p.Points, p.Curve, p.Closed));
        }

        void RestorePath(object sender, RoutedEventArgs e)
        {
            if (Editor.Path == null) return;
            Editor.Path.Points = Editor.Path.Original;
            Editor.Reload();
            Describe();
            MainWindow.Shell.Save();
        }

        async void DeletePath(object sender, RoutedEventArgs e)
        {
            var p = Editor.Path;
            if (p == null || !await MainWindow.Shell.Ask("¿Eliminar «" + p.Name + "»?", "Los perfiles que lo usen pasarán al primero de la lista.", "Eliminar")) return;
            Store.Paths.Remove(p);
            ShowPath(Store.PathOf(S));
            MainWindow.Shell.Save();
        }

        void DefaultPaths(object sender, RoutedEventArgs e)
        {
            var missing = DrawnPath.Defaults().Where(d => Store.Paths.All(p => p.Name != d.Name || p.Points != d.Points)).ToList();
            foreach (var p in missing) Store.Paths.Add(p);
            ShowPath(Store.PathOf(S));
            MainWindow.Shell.Save();
            MainWindow.Shell.Toast(missing.Count == 0 ? "Ya los tienes todos." : missing.Count + " recorridos recuperados.");
        }

        void NameDone(object sender, KeyboardFocusChangedEventArgs e)
        {
            var p = Editor.Path;
            string name = PathName.Text.Trim();
            if (loading || p == null || name == p.Name) return;
            if (name != "") p.Name = name;
            PathList.Items.Refresh();
            ShowPath(p);
            MainWindow.Shell.Save();
        }

        void CurveChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (loading || Editor == null || Editor.Path == null) return;
            Editor.Path.Curve = (int)Curve.Value;
            CurveText.Text = Curve.Value == 0 ? "Rectas" : (int)Curve.Value + " %";
            Editor.InvalidateVisual();
            Describe();
            MainWindow.Shell.SaveSoon();
        }

        void ClosedChanged(object sender, RoutedEventArgs e)
        {
            if (loading || Editor == null || Editor.Path == null) return;
            Editor.Path.Closed = Closed.IsChecked == true;
            Editor.InvalidateVisual();
            Describe();
            MainWindow.Shell.Save();
        }

        void KeyClick(object sender, RoutedEventArgs e) { S.ActionKey = int.Parse((string)((Button)sender).Tag); }
    }
}
