using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using PixelPoint = System.Drawing.PointF;
using PixelRect = System.Drawing.Rectangle;

namespace Vaiven
{
    /// <summary>La semana de un vistazo. Arrastrar añade un periodo; pulsar un día lo elige para editarlo.</summary>
    public class WeekView : Drawing
    {
        public int Day = 1;
        public event Action DayChanged;
        const double Side = 92, Top = 20;
        int from = -1, to;

        public WeekView() { Height = Top + 7 * 32; }

        public override bool Wants(int frame) { return frame % 900 == 0; } // la marca de la hora actual

        double X(double minute) { return Side + (ActualWidth - Side - 12) * minute / 1440; }
        int MinuteAt(double x) { return Math.Max(0, Math.Min(1440, (int)Math.Round((x - Side) / (ActualWidth - Side - 12) * 96) * 15)); }
        static int RowAt(double y) { return Math.Max(0, Math.Min(6, (int)((y - Top) / 32))); }

        protected override void OnRender(DrawingContext dc)
        {
            for (int h = 0; h <= 24; h += 3)
            {
                double x = X(h * 60);
                dc.DrawRectangle(Brush("Line"), null, new Rect(x, Top, 1, 7 * 32));
                var text = Label(h.ToString(), 12, "Muted");
                dc.DrawText(text, new Point(x - text.Width / 2, 0));
            }
            var periods = Week.Parse(Store.Live.Week);
            for (int row = 0; row < 7; row++)
            {
                int day = Week.Days[row];
                double y = Top + row * 32;
                if (day == Day) dc.DrawRoundedRectangle(Brush("Soft"), null, new Rect(0, y + 3, Side - 10, 26), 6, 6);
                dc.DrawText(Label(Capital(Week.Name(day)), 14, day == Day ? "Text" : "Muted"), new Point(9, y + 7));
                dc.DrawRoundedRectangle(Brush("Panel"), null, new Rect(X(0), y + 5, X(1440) - X(0), 22), 5, 5);
                foreach (var p in periods.Where(p => p.Day == day)) Block(dc, y, p.From, Math.Min(1440, p.To));
                foreach (var p in periods.Where(p => (p.Day + 1) % 7 == day && p.To > 1440)) Block(dc, y, 0, p.To - 1440);
                if (from >= 0 && day == Day && from != to) Block(dc, y, Math.Min(from, to), Math.Max(from, to));
                if ((int)DateTime.Now.DayOfWeek == day)
                    dc.DrawRoundedRectangle(Brush("Text"), null, new Rect(X(DateTime.Now.TimeOfDay.TotalMinutes) - 1, y + 2, 2.5, 28), 1, 1);
            }
            if (from < 0 || from == to) return;
            var range = Label(Week.Clock(Math.Min(from, to)) + " a " + Week.Clock(Math.Max(from, to)), 13, "OnAccent");
            double at = Top + Array.IndexOf(Week.Days, Day) * 32 + 8;
            if (X(Math.Max(from, to)) - X(Math.Min(from, to)) > range.Width + 8) dc.DrawText(range, new Point((X(from) + X(to) - range.Width) / 2, at));
        }

        static string Capital(string s) { return char.ToUpper(s[0], Texts.Spanish) + s.Substring(1); }

        void Block(DrawingContext dc, double y, int a, int b) { dc.DrawRoundedRectangle(Brush("Accent"), null, new Rect(X(a), y + 5, Math.Max(2, X(b) - X(a)), 22), 5, 5); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(this);
            Day = Week.Days[RowAt(p.Y)];
            if (p.X >= Side) { from = to = MinuteAt(p.X); CaptureMouse(); }
            InvalidateVisual();
            if (DayChanged != null) DayChanged();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            Cursor = p.X >= Side ? Cursors.Cross : Cursors.Hand;
            if (from < 0) return;
            to = MinuteAt(p.X);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (from < 0) return;
            ReleaseMouseCapture();
            int a = Math.Min(from, to), b = Math.Max(from, to);
            from = -1;
            if (b - a >= 15) Store.Live.Week = Week.Format(Week.Parse(Store.Live.Week).Concat(new[] { new Period { Day = Day, From = a, To = b } }));
            InvalidateVisual();
        }
    }

    /// <summary>Lienzo para dibujar un recorrido: clic añade, arrastrar mueve, Supr o clic derecho borra.</summary>
    public class PathEditor : Drawing
    {
        DrawnPath path;
        List<PixelPoint> points = new List<PixelPoint>();
        int selected = -1;
        bool dragging;
        public event Action Changed;

        public PathEditor() { Focusable = true; FocusVisualStyle = null; Height = 260; Cursor = Cursors.Cross; ClipToBounds = true; }

        public DrawnPath Path
        {
            get { return path; }
            set { path = value; Reload(); }
        }

        public void Reload()
        {
            points = path == null ? new List<PixelPoint>() : DrawnPath.Read(path.Points);
            selected = -1;
            InvalidateVisual();
        }

        public override bool Wants(int frame) { return Frames.Animated && path != null; }

        // El lienzo es cuadrado: lo que se ve es la forma que saldrá.
        double Size { get { return Math.Min(ActualWidth, ActualHeight) - 24; } }
        Point Map(PixelPoint p) { return new Point((ActualWidth - Size) / 2 + p.X * Size, (ActualHeight - Size) / 2 + p.Y * Size); }

        PixelPoint Real(Point p)
        {
            return new PixelPoint((float)Math.Max(0, Math.Min(1, (p.X - (ActualWidth - Size) / 2) / Size)), (float)Math.Max(0, Math.Min(1, (p.Y - (ActualHeight - Size) / 2) / Size)));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Brush("Panel"), new Pen(Brush("Line"), 1), new Rect(0, 0, ActualWidth, ActualHeight), 10, 10);
            for (int i = 0; i <= 10; i++)
                for (int j = 0; j <= 10; j++) dc.DrawEllipse(Brush("Line"), null, Map(new PixelPoint(i / 10f, j / 10f)), 1.2, 1.2);
            if (path == null) return;
            if (points.Count > 1)
            {
                var route = new Route(Paths.Curve(points, path.Curve, path.Closed));
                Trace(dc, Round(Brush("Ink"), 2.5), route.Points.Select(Map).ToList());
                if (Frames.Animated && !dragging && route.Length > 0)
                    dc.DrawEllipse(Brush("Accent"), null, Map(route.At(route.Length * Paths.Ease(Clock % 4 / 4, Store.Live))), 5, 5);
            }
            else
            {
                var hint = Label("Haz clic para añadir puntos", 15, "Muted");
                dc.DrawText(hint, new Point((ActualWidth - hint.Width) / 2, ActualHeight / 2 - 30));
            }
            for (int i = 0; i < points.Count; i++)
                dc.DrawEllipse(Brush(i == selected ? "Accent" : "Raised"), new Pen(Brush(i == 0 ? "Text" : "Ink"), 2), Map(points[i]), 7, 7);
        }

        int PointAt(Point p) { return points.FindIndex(q => (Map(q) - p).Length < 12); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (path == null) return;
            Focus();
            var p = e.GetPosition(this);
            selected = PointAt(p);
            if (selected < 0 && points.Count < 60) { selected = Nearest(p); points.Insert(selected, Real(p)); }
            if (selected < 0) return;
            dragging = true;
            CaptureMouse();
            InvalidateVisual();
        }

        /// <summary>Sobre una línea, el punto entra en ese tramo; fuera de ella, al final.</summary>
        int Nearest(Point p)
        {
            for (int i = 0; i + 1 < points.Count; i++)
            {
                Point a = Map(points[i]), b = Map(points[i + 1]);
                Vector ab = b - a;
                double t = ab.LengthSquared == 0 ? 0 : Math.Max(0, Math.Min(1, (p - a) * ab / ab.LengthSquared));
                if ((a + ab * t - p).Length < 10) return i + 1;
            }
            return points.Count;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (!dragging) { Cursor = PointAt(p) >= 0 ? Cursors.SizeAll : Cursors.Cross; return; }
            points[selected] = Real(p);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            ReleaseMouseCapture();
            Commit();
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { selected = PointAt(e.GetPosition(this)); RemoveSelected(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (selected < 0) return;
            float dx = e.Key == Key.Left ? -.01f : e.Key == Key.Right ? .01f : 0, dy = e.Key == Key.Up ? -.01f : e.Key == Key.Down ? .01f : 0;
            if (e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; }
            if (dx == 0 && dy == 0) return;
            points[selected] = new PixelPoint(Math.Max(0, Math.Min(1, points[selected].X + dx)), Math.Max(0, Math.Min(1, points[selected].Y + dy)));
            e.Handled = true;
            Commit();
        }

        public void RemoveSelected()
        {
            if (selected < 0 || selected >= points.Count) return;
            points.RemoveAt(selected);
            selected = Math.Min(selected, points.Count - 1);
            Commit();
        }

        void Commit()
        {
            path.Points = DrawnPath.Write(points);
            InvalidateVisual();
            if (Changed != null) Changed();
        }
    }

    /// <summary>Capa sobre todas las pantallas para dibujar una zona a tamaño real o señalar una ventana.</summary>
    public class Picker : Window
    {
        public PixelRect Zone { get; private set; }
        public string AppKey { get; private set; }
        readonly bool pickWindow;
        readonly List<OpenWindow> windows;
        System.Drawing.Point from;
        bool dragging;
        string name;

        public Picker(bool pickWindow)
        {
            this.pickWindow = pickWindow;
            windows = pickWindow ? Native.Windows() : null;
            Title = pickWindow ? "Señala una ventana" : "Dibuja la zona";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = pickWindow ? Cursors.Hand : Cursors.Cross;
            Loaded += (o, e) => { Cover(); Activate(); };
            DpiChanged += (o, e) => Dispatcher.BeginInvoke(new Action(Cover));
        }

        void Cover()
        {
            var v = Forms.SystemInformation.VirtualScreen;
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, v.X, v.Y, v.Width, v.Height, 0x4);
            InvalidateVisual();
        }

        Rect Local(PixelRect r) { return new Rect(PointFromScreen(new Point(r.Left, r.Top)), PointFromScreen(new Point(r.Right, r.Bottom))); }

        protected override void OnRender(DrawingContext dc)
        {
            var shade = new SolidColorBrush(Color.FromArgb(150, 11, 22, 26));
            var all = new RectangleGeometry(new Rect(RenderSize));
            if (Zone.IsEmpty) dc.DrawGeometry(shade, null, all);
            else
            {
                var r = Local(Zone);
                dc.DrawGeometry(shade, null, new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(r, 8, 8)));
                // Casi invisible, pero necesario para que la zona siga recibiendo el ratón.
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), new Pen((Brush)FindResource("Accent"), 3), r, 8, 8);
                Write(dc, pickWindow ? name : Zone.Width + " × " + Zone.Height, 22, new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
            }
            if (dragging || pickWindow && !Zone.IsEmpty || PresentationSource.FromVisual(this) == null) return;
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var r = Local(screen.Bounds);
                Write(dc, pickWindow ? "Haz clic en la ventana donde debe trabajar" : "Arrastra para dibujar la zona", 32, new Point(r.X + r.Width / 2, r.Y + r.Height / 2 - 24));
                Write(dc, "Esc para cancelar", 17, new Point(r.X + r.Width / 2, r.Y + r.Height / 2 + 24));
            }
        }

        void Write(DrawingContext dc, string text, double size, Point center)
        {
            var f = new FormattedText(text, Texts.Spanish, FlowDirection.LeftToRight, new Typeface("Bahnschrift"), size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(225, 11, 22, 26)), null, new Rect(center.X - f.Width / 2 - 14, center.Y - f.Height / 2 - 7, f.Width + 28, f.Height + 14), 8, 8);
            dc.DrawText(f, new Point(center.X - f.Width / 2, center.Y - f.Height / 2));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (pickWindow) { if (AppKey != null) DialogResult = true; return; }
            from = Native.Cursor();
            dragging = true;
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = Native.Cursor();
            if (pickWindow)
            {
                var hit = windows.FirstOrDefault(w => Native.Bounds(w.Handle).Contains(p)); // van de delante a atrás
                AppKey = hit == null ? null : hit.Key;
                name = hit == null ? "" : hit.Key.Split('|').Last();
                Zone = hit == null ? PixelRect.Empty : Native.Bounds(hit.Handle);
            }
            else if (dragging) Zone = PixelRect.FromLTRB(Math.Min(from.X, p.X), Math.Min(from.Y, p.Y), Math.Max(from.X, p.X), Math.Max(from.Y, p.Y));
            else return;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            ReleaseMouseCapture();
            if (Zone.Width >= 20 && Zone.Height >= 20) DialogResult = true;
            else { Zone = PixelRect.Empty; InvalidateVisual(); }
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) DialogResult = false; }
    }
}
