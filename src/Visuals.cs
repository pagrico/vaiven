using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;

namespace Vaiven
{
    /// <summary>¿El valor es el del parámetro? Sirve para botones de opción y para mostrar u ocultar.</summary>
    public class Is : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture)
        {
            bool match = value != null && value.ToString() == (string)parameter;
            if (target == typeof(Visibility)) return match ? Visibility.Visible : Visibility.Collapsed;
            return match;
        }

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture)
        {
            if (!true.Equals(value)) return Binding.DoNothing;
            return target.IsEnum ? Enum.Parse(target, (string)parameter) : System.Convert.ChangeType(parameter, target);
        }
    }

    public abstract class Drawing : FrameworkElement
    {
        protected Brush Brush(string key) { return (TryFindResource(key) as Brush) ?? Brushes.Gray; }

        protected static double Clock { get { return Environment.TickCount / 1000.0; } }

        protected static void Trace(DrawingContext dc, Pen pen, IList<Point> points)
        {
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
    }

    /// <summary>El agua sube a medida que se acerca el próximo movimiento.</summary>
    public class Tide : Drawing
    {
        public Engine Engine;
        double level;

        protected override void OnRender(DrawingContext dc)
        {
            if (Engine == null) return;
            double w = ActualWidth, h = ActualHeight;
            level += ((0.06 + 0.84 * Engine.Progress) - level) * 0.12;
            double sway = SystemParameters.ClientAreaAnimation ? Clock : 0;
            for (int layer = 0; layer < 2; layer++)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(0, h), true, true);
                    for (double x = 0; x <= w + 12; x += 12)
                        c.LineTo(new Point(x, h * (1 - level) + (6 + layer * 3) * Math.Sin(x / (90 + layer * 40) + sway * (0.9 - layer * 0.35) + layer * 2)), false, false);
                    c.LineTo(new Point(w, h), false, false);
                }
                g.Freeze();
                dc.PushOpacity(Engine.Running ? 0.13 : 0.06);
                dc.DrawGeometry(Brush("Accent"), null, g);
                dc.Pop();
            }
        }
    }

    /// <summary>Tus pantallas a escala, con la zona de trabajo, el recorrido y el cursor reales.</summary>
    public class DesktopMap : Drawing
    {
        public Engine Engine;
        public Settings Settings;
        double scale;
        Vector offset;

        Rect Map(PixelRect r)
        {
            return new Rect(r.X * scale + offset.X, r.Y * scale + offset.Y, r.Width * scale, r.Height * scale);
        }

        Point Map(PixelPoint p) { return new Point((p.X + 0.5) * scale + offset.X, (p.Y + 0.5) * scale + offset.Y); }

        protected override void OnRender(DrawingContext dc)
        {
            if (Engine == null || ActualWidth < 20 || ActualHeight < 20) return;
            var all = Forms.SystemInformation.VirtualScreen;
            scale = Math.Min((ActualWidth - 4) / all.Width, (ActualHeight - 4) / all.Height);
            offset = new Vector((ActualWidth - all.Width * scale) / 2 - all.X * scale, ActualHeight - (all.Y + all.Height) * scale);

            var screens = Forms.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var r = Map(screens[i].Bounds);
                r.Inflate(-3, -3);
                dc.DrawRoundedRectangle(Brush("Raised"), new Pen(Brush("Line"), 1), r, 8, 8);
                Label(dc, (i + 1).ToString(), 15, "Muted", new Point(r.X + 11, r.Y + 7));
                if (r.Width > 150)
                    Label(dc, screens[i].Bounds.Width + " × " + screens[i].Bounds.Height, 11, "Muted", new Point(r.X + 11, r.Bottom - 22));
            }

            var zones = Engine.Zones;
            foreach (var z in zones)
            {
                var r = Map(z);
                if (Settings.Place != Place.Zone && Settings.Place != Place.App) r.Inflate(-3, -3);
                dc.PushOpacity(0.1);
                dc.DrawRoundedRectangle(Brush("Accent"), null, r, 8, 8);
                dc.Pop();
                dc.DrawRoundedRectangle(null, new Pen(Brush("Accent"), 2), r, 8, 8);
            }

            var cursor = Native.Cursor();
            var path = Engine.Path;
            if (path == null && zones.Count > 0 && Settings.MoveCursor)
            {
                PixelRect zone;
                var origin = Engine.Origin(cursor, zones, out zone);
                path = Paths.Build(Settings.Pattern, origin, Settings.Size, zone, new Random(7));
            }
            if (path != null) Trace(dc, Round(Brush("Accent"), 2), path.Select(Map).ToList());

            var c = Map(cursor);
            dc.DrawEllipse(Brush("Accent"), new Pen(Brush("Raised"), 1.5), c, 4.5, 4.5);
        }

        void Label(DrawingContext dc, string text, double size, string brush, Point at)
        {
            dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Bahnschrift"), size, Brush(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip), at);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = ScreenAt(e.GetPosition(this)) == null ? null : Cursors.Hand;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            var hit = ScreenAt(e.GetPosition(this));
            if (hit == null) return;
            if (Settings.Place != Place.Screens) { Settings.Screens = hit.DeviceName; Settings.Place = Place.Screens; }
            else Settings.Screens = Flip(Settings.Screens, hit.DeviceName);
        }

        Forms.Screen ScreenAt(Point p) { return Forms.Screen.AllScreens.FirstOrDefault(x => Map(x.Bounds).Contains(p)); }

        public static string Flip(string list, string item)
        {
            var items = list.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (!items.Remove(item)) items.Add(item);
            return string.Join("|", items);
        }
    }

    /// <summary>Miniatura de un recorrido, con una boya que lo sigue si está elegido.</summary>
    public class PatternView : Drawing
    {
        public Pattern Pattern { get; set; }
        public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register("Active", typeof(bool), typeof(PatternView),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public bool Active { get { return (bool)GetValue(ActiveProperty); } set { SetValue(ActiveProperty, value); } }

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            var brush = Brush(Active ? "Accent" : "Muted");
            bool moving = Active && SystemParameters.ClientAreaAnimation;
            if (Pattern == Pattern.Subtle)
            {
                dc.DrawEllipse(null, new Pen(brush, 1.5), center, 13, 13);
                dc.DrawEllipse(brush, null, new Point(center.X + (moving && Clock % 2 > 1 ? 1.5 : 0), center.Y), 4, 4);
                return;
            }
            var raw = Paths.Build(Pattern, new PixelPoint(5000, 5000), 1000, new PixelRect(0, 0, 10000, 10000), new Random(7));
            double x0 = raw.Min(p => p.X), x1 = raw.Max(p => p.X), y0 = raw.Min(p => p.Y), y1 = raw.Max(p => p.Y);
            double k = Math.Min((ActualWidth - 16) / Math.Max(1, x1 - x0), (ActualHeight - 10) / Math.Max(1, y1 - y0));
            var points = raw.Select(p => new Point(center.X + (p.X - (x0 + x1) / 2) * k, center.Y + (p.Y - (y0 + y1) / 2) * k)).ToList();
            Trace(dc, Round(brush, 2), points);
            if (!Active) return;
            // La boya tarda lo mismo que tardará el cursor.
            var s = (Settings)DataContext;
            double seconds = Paths.Time(raw, s.Speed) / 1000.0 * s.Size / 1000, t = moving ? Clock % seconds / seconds : 0;
            dc.DrawEllipse(Brush("Accent"), new Pen(Brush("Raised"), 2), points[(int)(Paths.Ease(t) * (points.Count - 1))], 6, 6);
        }
    }

    /// <summary>Casilla que captura una tecla o un atajo al pulsarlo.</summary>
    public class KeyBox : TextBox
    {
        public bool Shortcut { get; set; }
        public static readonly DependencyProperty VkProperty = Register("Vk");
        public static readonly DependencyProperty ModsProperty = Register("Mods");
        public int Vk { get { return (int)GetValue(VkProperty); } set { SetValue(VkProperty, value); } }
        public int Mods { get { return (int)GetValue(ModsProperty); } set { SetValue(ModsProperty, value); } }

        static DependencyProperty Register(string name)
        {
            return DependencyProperty.Register(name, typeof(int), typeof(KeyBox), new FrameworkPropertyMetadata(0,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((KeyBox)d).ShowKey()));
        }

        public KeyBox() { IsReadOnly = true; IsReadOnlyCaretVisible = false; ContextMenu = null; }

        void ShowKey() { Text = Name_(Mods, Vk); }

        public static string Name_(int mods, int vk)
        {
            string key = new KeyConverter().ConvertToString(KeyInterop.KeyFromVirtualKey(vk));
            if (vk == 0x0D) key = "Intro";
            if (vk == 0x20) key = "Espacio";
            return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "")
                + ((mods & 4) != 0 ? "Mayús + " : "") + ((mods & 8) != 0 ? "Win + " : "") + key;
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); Text = Shortcut ? "Pulsa el atajo…" : "Pulsa una tecla…"; }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); ShowKey(); }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) return; // para poder salir con el teclado
            e.Handled = true;
            bool modifier = key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin || key == Key.RWin;
            if (Shortcut)
            {
                int mods = (int)Keyboard.Modifiers;
                // Una tecla suelta como atajo global la inutilizaría en todo Windows; las F sí se permiten.
                if (modifier || (mods & 11) == 0 && !(key >= Key.F1 && key <= Key.F24)) return;
                Mods = mods;
            }
            Vk = KeyInterop.VirtualKeyFromKey(key);
            ShowKey();
        }
    }
}
