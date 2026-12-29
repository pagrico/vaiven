using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PixelPoint = System.Drawing.PointF;
using PixelRect = System.Drawing.RectangleF;

namespace Vaiven
{
    /// <summary>¿El valor es alguno de los del parámetro, separados por comas? Con «!» delante, al revés. Para opciones y para mostrar u ocultar.</summary>
    public class Is : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture)
        {
            string wanted = (string)parameter;
            bool not = wanted.StartsWith("!");
            bool match = value != null && wanted.TrimStart('!').Split(',').Contains(value.ToString()) != not;
            if (target == typeof(Visibility)) return match ? Visibility.Visible : Visibility.Collapsed;
            return match;
        }

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture)
        {
            if (!true.Equals(value)) return Binding.DoNothing;
            return target.IsEnum ? Enum.Parse(target, (string)parameter) : System.Convert.ChangeType(parameter, target);
        }
    }

    /// <summary>Segundos como «5 min». Se puede escribir de varias formas; ver Texts.Seconds.</summary>
    public class Duration : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) { return Exact((int)value); }

        static string Exact(int s) { return s > 3600 && s % 60 != 0 ? s + " s" : Texts.Short(s); } // sin perder segundos

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture)
        {
            int s = Texts.Seconds((string)value);
            return s < 0 ? DependencyProperty.UnsetValue : s;
        }
    }

    /// <summary>El deslizador de velocidad va por proporciones: de 50 a 100 hay lo mismo que de 5000 a 10 000.</summary>
    public class SpeedScale : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) { return Math.Log((int)value / 50.0, 200) * 100; }

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture)
        {
            double speed = 50 * Math.Pow(200, (double)value / 100);
            return (int)(Math.Round(speed / (speed < 1000 ? 10 : 100)) * (speed < 1000 ? 10 : 100));
        }
    }

    /// <summary>Un único reloj para todas las animaciones. Solo corre si hay algo animado a la vista.</summary>
    static class Frames
    {
        static readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        static readonly HashSet<Drawing> live = new HashSet<Drawing>();
        static int count;

        static Frames() { timer.Tick += (o, e) => { count++; foreach (var d in live) if (d.Wants(count)) d.InvalidateVisual(); }; }

        public static bool Animated { get { return Store.Prefs.Animations && SystemParameters.ClientAreaAnimation; } }

        static bool paused;
        /// <summary>Con la ventana minimizada no se dibuja nada.</summary>
        public static bool Paused { set { paused = value; Update(); } }

        public static void Watch(Drawing d, bool on)
        {
            if (on) live.Add(d); else live.Remove(d);
            Update();
        }

        static void Update()
        {
            bool needed = live.Count > 0 && !paused;
            if (timer.IsEnabled != needed) timer.IsEnabled = needed;
        }
    }

    public abstract class Drawing : FrameworkElement
    {
        /// <summary>Los dibujos con nombre se anuncian a los lectores de pantalla; los decorativos, no.</summary>
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {
            return System.Windows.Automation.AutomationProperties.GetName(this) == "" ? null : new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
        }

        protected Drawing() { IsVisibleChanged += (o, e) => Frames.Watch(this, IsVisible); }

        /// <summary>¿Hay que volver a dibujarlo en este fotograma?</summary>
        public virtual bool Wants(int frame) { return false; }

        protected Brush Brush(string key) { return (TryFindResource(key) as Brush) ?? Brushes.Gray; }

        protected static double Clock { get { return (Environment.TickCount & int.MaxValue) / 1000.0; } }

        protected static void Trace(DrawingContext dc, Pen pen, IList<Point> points)
        {
            if (points.Count < 2) return;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(points[0], false, false);
                c.PolyLineTo(points.Skip(1).ToList(), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        protected static Pen Round(Brush b, double width)
        {
            return new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }

        protected FormattedText Label(string text, double size, string brush)
        {
            return new FormattedText(text, Texts.Spanish, FlowDirection.LeftToRight, new Typeface("Bahnschrift"), size, Brush(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }
    }

    /// <summary>El agua sube a medida que se acerca el próximo movimiento, se agita al moverse y luego se vacía.</summary>
    public class Tide : Drawing
    {
        public Engine Engine;
        double level = 0.08, storm;

        public Tide() { IsHitTestVisible = false; }

        protected override Geometry GetLayoutClip(Size slot) { return new RectangleGeometry(new Rect(RenderSize), 16, 16); }

        public override bool Wants(int frame) { return Frames.Animated ? Engine.Moving || frame % 2 == 0 : frame % 15 == 0; }

        protected override void OnRender(DrawingContext dc)
        {
            if (Engine == null) return;
            double w = ActualWidth, h = ActualHeight, target = 0.08 + 0.8 * Engine.Progress;
            bool alive = Frames.Animated;
            level += (target - level) * (alive ? 0.12 : 1);
            storm += ((Engine.Moving ? 1 : 0) - storm) * 0.1;
            double t = alive ? Clock : 0, height = 1 + storm * 1.6;
            for (int layer = 0; layer < 2; layer++)
            {
                // Tres ondas cuyos periodos no encajan entre sí: el dibujo no llega a repetirse.
                Func<double, double> surface = x => h * (1 - level) + height * (layer == 0 ? -4 : 0) + height * (
                    5.0 * Math.Sin(x / 97 + t * (0.62 - layer * 0.21) + layer * 2)
                    + 2.6 * Math.Sin(x / 53 - t * (0.47 + layer * 0.13) + layer)
                    + 1.3 * Math.Sin(x / 29 + t * 1.13 + layer * 4));
                var g = new StreamGeometry();
                var crest = new List<Point>();
                for (double x = 0; x <= w + 10; x += 10) crest.Add(new Point(x, surface(x)));
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(0, h), true, true);
                    c.PolyLineTo(crest, false, false);
                    c.LineTo(new Point(w + 10, h), false, false);
                }
                g.Freeze();
                dc.PushOpacity(Engine.Running ? 0.15 : 0.08);
                dc.DrawGeometry(Brush("Accent"), null, g);
                dc.Pop();
                if (layer == 0) continue;
                dc.PushOpacity(Engine.Running ? 0.55 : 0.25);
                Trace(dc, new Pen(Brush("Accent"), 1.5), crest);
                dc.Pop();
            }
        }
    }

    /// <summary>Miniatura de un recorrido. Una boya lo sigue al ritmo real si está elegido o tiene el ratón encima.</summary>
    public class PatternView : Drawing
    {
        public Pattern Pattern { get; set; }
        public Settings Settings = Store.Live;
        public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register("Active", typeof(bool), typeof(PatternView),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty HoverProperty = DependencyProperty.Register("Hover", typeof(bool), typeof(PatternView),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public bool Active { get { return (bool)GetValue(ActiveProperty); } set { SetValue(ActiveProperty, value); } }
        public bool Hover { get { return (bool)GetValue(HoverProperty); } set { SetValue(HoverProperty, value); } }

        public override bool Wants(int frame) { return Frames.Animated && (Active || Hover); }

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            var brush = Brush(Active ? "Ink" : "Muted");
            bool moving = Frames.Animated && (Active || Hover);
            if (Pattern == Pattern.Subtle)
            {
                dc.DrawEllipse(null, new Pen(brush, 1.5), center, 13, 13);
                dc.DrawEllipse(brush, null, new Point(center.X + (moving && Clock % 2 > 1 ? 1.5 : 0), center.Y), 4, 4);
                return;
            }
            var route = Paths.Build(Pattern, new PixelPoint(5000, 5000), 1000, new PixelRect(0, 0, 10000, 10000), new Random(7), Store.PathOf(Settings));
            float x0 = route.Points.Min(p => p.X), x1 = route.Points.Max(p => p.X), y0 = route.Points.Min(p => p.Y), y1 = route.Points.Max(p => p.Y);
            double k = Math.Min((ActualWidth - 16) / Math.Max(1, x1 - x0), (ActualHeight - 12) / Math.Max(1, y1 - y0));
            Func<PixelPoint, Point> map = p => new Point(center.X + (p.X - (x0 + x1) / 2) * k, center.Y + (p.Y - (y0 + y1) / 2) * k);
            Trace(dc, Round(brush, 2), route.Points.Select(map).ToList());
            if (!Active && !Hover) return;
            // La boya tarda lo mismo que tardará el cursor.
            double seconds = Paths.Time(route.Length * Settings.Size / 1000, Settings.Speed) / 1000.0, t = moving ? Clock % seconds / seconds : 0;
            dc.DrawEllipse(Brush("Accent"), new Pen(Brush("Raised"), 2), map(route.At(route.Length * Paths.Ease(t, Settings))), 6, 6);
        }
    }

    /// <summary>Barras por día. El valor se lee al pasar el ratón y el día más alto va rotulado.</summary>
    public class DayBars : Drawing
    {
        public Func<DayStat, double> Value = d => d.Active;
        public Func<double, string> Format = Texts.Short;
        int hover = -1;
        const int Count = 14;

        List<DayStat> Data()
        {
            return Enumerable.Range(0, Count).Select(i => DateTime.Today.AddDays(i - Count + 1).ToString("yyyy-MM-dd"))
                .Select(day => Store.Days.FirstOrDefault(d => d.Day == day) ?? new DayStat { Day = day }).ToList();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var data = Data();
            double max = data.Max(Value), floor = ActualHeight - 24, step = ActualWidth / Count, top = 26;
            dc.DrawRectangle(Brush("Line"), null, new Rect(0, floor, ActualWidth, 1));
            int best = max > 0 ? data.FindIndex(d => Value(d) == max) : -1;
            for (int i = 0; i < Count; i++)
            {
                double value = Value(data[i]), height = max > 0 ? (floor - top) * value / max : 0;
                if (value > 0)
                {
                    dc.PushOpacity(hover < 0 || hover == i ? 1 : 0.45);
                    dc.DrawRoundedRectangle(Brush("Accent"), null, new Rect(i * step + 4, floor - Math.Max(3, height), Math.Max(2, step - 8), Math.Max(3, height)), 3, 3);
                    dc.Pop();
                }
                var date = DateTime.Today.AddDays(i - Count + 1);
                var day = Label(i == Count - 1 ? "hoy" : date.Day.ToString(), 12, "Muted");
                dc.DrawText(day, new Point((i + 0.5) * step - day.Width / 2, floor + 6));
                if (i != (hover >= 0 ? hover : best)) continue;
                var text = Label(Format(value), 13, "Text");
                dc.DrawText(text, new Point(Math.Max(0, Math.Min(ActualWidth - text.Width, (i + 0.5) * step - text.Width / 2)), floor - Math.Max(3, height) - 20));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int now = (int)(e.GetPosition(this).X / (ActualWidth / Count));
            if (now != hover) { hover = Math.Min(Count - 1, now); InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; InvalidateVisual(); }
    }

    /// <summary>Casilla que captura una tecla o un atajo al pulsarlo. Combo es modificadores &lt;&lt; 8 | tecla; 0, nada.</summary>
    public class KeyBox : TextBox
    {
        /// <summary>Un atajo global necesita Ctrl, Alt o Win, y se puede quitar con Supr.</summary>
        public bool Shortcut { get; set; }
        public static readonly DependencyProperty ComboProperty = DependencyProperty.Register("Combo", typeof(int), typeof(KeyBox),
            new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((KeyBox)d).ShowKey()));
        public int Combo { get { return (int)GetValue(ComboProperty); } set { SetValue(ComboProperty, value); } }

        public KeyBox() { IsReadOnly = true; IsReadOnlyCaretVisible = false; ContextMenu = null; }

        void ShowKey() { Text = Name_(Combo); }

        public static string Name_(int combo)
        {
            int mods = combo >> 8, vk = combo & 0xFF;
            if (vk == 0) return "Sin atajo";
            string key = new KeyConverter().ConvertToString(KeyInterop.KeyFromVirtualKey(vk));
            switch (vk)
            {
                case 0x0D: key = "Intro"; break;
                case 0x20: key = "Espacio"; break;
                case 0x10: key = "Mayús"; break;
                case 0x11: key = "Ctrl"; break;
                case 0x12: key = "Alt"; break;
                case 0x21: key = "Re Pág"; break;
                case 0x22: key = "Av Pág"; break;
                case 0x23: key = "Fin"; break;
                case 0x24: key = "Inicio"; break;
                case 0x25: key = "Izquierda"; break;
                case 0x26: key = "Arriba"; break;
                case 0x27: key = "Derecha"; break;
                case 0x28: key = "Abajo"; break;
                case 0x2D: key = "Insertar"; break;
                case 0x2E: key = "Supr"; break;
                case 0x08: key = "Retroceso"; break;
                case 0x1B: key = "Esc"; break;
            }
            return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "")
                + ((mods & 4) != 0 ? "Mayús + " : "") + ((mods & 8) != 0 ? "Win + " : "") + key;
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); Text = Shortcut ? "Pulsa el atajo…" : "Pulsa la tecla…"; }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); ShowKey(); }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            int mods = (int)Keyboard.Modifiers;
            if (key == Key.Tab && (mods & 11) == 0) return; // para poder salir con el teclado
            e.Handled = true;
            if (Shortcut && mods == 0 && (key == Key.Delete || key == Key.Back)) { Combo = 0; ShowKey(); return; }
            if (key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin || key == Key.RWin || key == Key.None || key == Key.DeadCharProcessed) return;
            // Una tecla suelta como atajo global la inutilizaría en todo Windows; las F sí se permiten.
            if (Shortcut && (mods & 11) == 0 && !(key >= Key.F1 && key <= Key.F24)) return;
            if (!Shortcut && key == Key.F4 && (mods & 1) != 0) return; // Alt + F4 cerraría lo que tengas delante
            Combo = mods << 8 | KeyInterop.VirtualKeyFromKey(key);
            ShowKey();
        }
    }
}
