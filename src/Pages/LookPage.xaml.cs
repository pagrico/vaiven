using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Vaiven
{
    /// <summary>Una ventana en miniatura con los colores que tendría ese tema.</summary>
    public class LookSample : Drawing
    {
        public ThemeKind Kind { get; set; }

        public LookSample()
        {
            Height = 78;
            Store.Prefs.PropertyChanged += (o, e) => InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var box = new Rect(0, 0, ActualWidth, ActualHeight);
            dc.PushClip(new RectangleGeometry(box, 8, 8));
            if (Kind == ThemeKind.System)
            {
                Sample(dc, box, Theme.Palette(true));
                dc.PushClip(new RectangleGeometry(new Rect(ActualWidth / 2, 0, ActualWidth / 2, ActualHeight)));
                Sample(dc, box, Theme.Palette(false));
                dc.Pop();
            }
            else Sample(dc, box, Theme.Palette(Kind == ThemeKind.Light));
            dc.Pop();
        }

        void Sample(DrawingContext dc, Rect r, Brush[] c)
        {
            double side = r.Width * 0.24;
            dc.DrawRectangle(c[1], null, r);
            dc.DrawRectangle(c[0], null, new Rect(0, 0, side, r.Height));
            for (int i = 0; i < 3; i++) dc.DrawRoundedRectangle(c[5], null, new Rect(8, 14 + i * 14, side - 16, 4), 2, 2);
            dc.DrawRoundedRectangle(c[2], new Pen(c[3], 1), new Rect(side + 12, 14, r.Width - side - 24, r.Height - 28), 5, 5);
            dc.DrawRoundedRectangle(c[4], null, new Rect(side + 22, 25, (r.Width - side) * 0.36, 5), 2, 2);
            dc.DrawRoundedRectangle(Brush("Accent"), null, new Rect(side + 22, 40, (r.Width - side) * 0.24, 13), 4, 4);
        }
    }

    public partial class LookPage : UserControl
    {
        public LookPage()
        {
            InitializeComponent();
            AddAccents(Accents);
            foreach (int k in new[] { 90, 100, 110, 125, 150 }) Scales.Children.Add(Option("scale", k + " %", "Scale", k.ToString(), k + " %"));
        }

        /// <summary>También lo usa la bienvenida.</summary>
        public static void AddAccents(Panel panel)
        {
            for (int i = 0; i < Theme.Accents.GetLength(0); i++)
            {
                string name = Theme.Accents[i, 0];
                var dot = new Ellipse { Width = 26, Height = 26, Fill = Theme.Solid(Theme.Parse(Theme.Accents[i, 1])) };
                var content = new StackPanel { Children = { dot, new TextBlock { Text = name, Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Center } } };
                var radio = Option("accent", name, "Accent", name, content);
                radio.Margin = new Thickness(0, 0, 8, 8);
                panel.Children.Add(radio);
            }
        }

        static RadioButton Option(string group, string name, string property, string value, object content)
        {
            var radio = new RadioButton { GroupName = group, Style = (Style)Application.Current.FindResource("Chip"), Content = content };
            AutomationProperties.SetName(radio, name);
            radio.SetBinding(RadioButton.IsCheckedProperty, new Binding(property) { Source = Store.Prefs, Converter = new Is(), ConverterParameter = value });
            return radio;
        }
    }
}
