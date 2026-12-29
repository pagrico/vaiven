using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Vaiven
{
    /// <summary>Lo básico en cinco pasos. Los cambios se aplican sobre la marcha, así que saltarla en cualquier punto no pierde nada.</summary>
    public partial class WelcomePage : UserControl
    {
        static readonly string[,] Pages =
        {
            { "Te damos la bienvenida", "Vaivén mueve el ratón por ti para que Windows no se dé por inactivo. Elige primero cómo quieres verlo." },
            { "¿Dónde debe moverse?", "Pulsa una pantalla del mapa o deja que siga al cursor." },
            { "¿Cómo se mueve?", "Hay más recorridos en Movimiento, y puedes dibujar el tuyo." },
            { "¿Cada cuánto?", "Si estás usando el equipo, siempre espera a que termines." },
            { "Todo listo", "Así trabajará. Puedes cambiarlo cuando quieras." },
        };
        int step;

        public WelcomePage()
        {
            InitializeComponent();
            Map.Engine = MainWindow.Shell.Engine;
            LookPage.AddAccents(Accents);
            foreach (var p in new[] { Pattern.Sway, Pattern.Subtle, Pattern.Circle, Pattern.Infinity, Pattern.Natural, Pattern.Square })
            {
                var view = new PatternView { Pattern = p, Height = 66 };
                var radio = Option("wpattern", "Pattern", p.ToString(), Texts.PatternName(p));
                radio.Content = new StackPanel { Children = { view, new TextBlock { Text = Texts.PatternName(p), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) } } };
                view.SetBinding(PatternView.ActiveProperty, new Binding("IsChecked") { Source = radio });
                view.SetBinding(PatternView.HoverProperty, new Binding("IsMouseOver") { Source = radio });
                Moves.Children.Add(radio);
            }
            foreach (var t in new[] { new { S = 30, N = "Para programas que se desconectan enseguida." }, new { S = 60, N = "Recomendado para la mayoría." }, new { S = 240, N = "Justo antes de los cinco minutos habituales." }, new { S = 900, N = "Lo mínimo para que Windows no se suspenda." } })
            {
                var radio = Option("wtime", "Interval", t.S.ToString(), Texts.Long(t.S));
                radio.Padding = new Thickness(18, 20, 18, 20);
                radio.Content = new StackPanel { Children = { new TextBlock { Text = "Cada " + Texts.Each(t.S), FontSize = 17, FontFamily = (FontFamily)FindResource("Display") }, new TextBlock { Text = t.N, Style = (Style)FindResource("Note"), Margin = new Thickness(0, 4, 0, 0) } } };
                Times.Children.Add(radio);
            }
            for (int i = 0; i < Pages.GetLength(0); i++) Dots.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0) });
            Show(0);
        }

        static RadioButton Option(string group, string property, string value, string name)
        {
            var radio = new RadioButton { GroupName = group };
            AutomationProperties.SetName(radio, name);
            radio.SetBinding(RadioButton.IsCheckedProperty, new Binding(property) { Source = Store.Live, Converter = new Is(), ConverterParameter = value });
            return radio;
        }

        void Show(int i)
        {
            step = i;
            int last = Pages.GetLength(0) - 1;
            Title.Text = Pages[i, 0];
            Note.Text = Pages[i, 1];
            for (int j = 0; j <= last; j++)
            {
                Steps.Children[j].Visibility = j == i ? Visibility.Visible : Visibility.Collapsed;
                ((Shape)Dots.Children[j]).SetResourceReference(Shape.FillProperty, j == i ? "Accent" : "Line");
            }
            AutomationProperties.SetName(Dots, "Paso " + (i + 1) + " de " + (last + 1));
            BackButton.Visibility = i == 0 ? Visibility.Collapsed : Visibility.Visible;
            Skip.Visibility = i == last ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Content = i == last ? "Empezar" : "Siguiente";
            if (i == last) Summarize();
        }

        void Summarize()
        {
            var s = Store.Live;
            Summary.Children.Clear();
            Line("Dónde", Texts.Where(s));
            Line("Movimiento", Texts.How(s) + ", velocidad " + Texts.SpeedName(s.Speed).ToLower(Texts.Spanish));
            Line("Cuándo", Texts.Every(s));
            Line("Si usas el ratón", s.YieldToUser ? "Te lo cede y espera " + Texts.Short(s.YieldSeconds) : "No espera");
            Line("Para empezar o parar", KeyBox.Name_(Store.Prefs.KeyToggle));
        }

        void Line(string name, string value)
        {
            var label = new TextBlock { Text = name, Width = 180 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Summary.Children.Add(new DockPanel { Margin = new Thickness(0, 9, 0, 9), Children = { label, new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, FontSize = 15 } } });
        }

        void NextClick(object sender, RoutedEventArgs e)
        {
            if (step < Pages.GetLength(0) - 1) { Show(step + 1); return; }
            MainWindow.Shell.EndWelcome();
            MainWindow.Shell.Engine.Start();
        }

        void BackClick(object sender, RoutedEventArgs e) { Show(step - 1); }
        void SkipClick(object sender, RoutedEventArgs e) { MainWindow.Shell.EndWelcome(); }
    }
}
