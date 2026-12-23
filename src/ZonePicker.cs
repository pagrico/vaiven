using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using PixelPoint = System.Drawing.Point;
using PixelRect = System.Drawing.Rectangle;

namespace Vaiven
{
    /// <summary>Capa sobre todas las pantallas para dibujar la zona arrastrando.</summary>
    public class ZonePicker : Window
    {
        public PixelRect Zone { get; private set; }
        readonly Brush accent;
        PixelPoint from;
        bool dragging;

        public ZonePicker(Brush accentBrush)
        {
            accent = accentBrush;
            Title = "Dibuja la zona";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            Loaded += (o, e) => { Cover(); Activate(); };
            DpiChanged += (o, e) => Dispatcher.BeginInvoke(new Action(Cover));
        }

        void Cover()
        {
            var v = Forms.SystemInformation.VirtualScreen;
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, v.X, v.Y, v.Width, v.Height, 0x4);
            InvalidateVisual();
        }

        Rect Local(PixelRect r)
        {
            return new Rect(PointFromScreen(new Point(r.Left, r.Top)), PointFromScreen(new Point(r.Right, r.Bottom)));
        }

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
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), new Pen(accent, 3), r, 8, 8);
                Text(dc, Zone.Width + " × " + Zone.Height, 22, new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
            }
            if (dragging || PresentationSource.FromVisual(this) == null) return;
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var r = Local(screen.Bounds);
                Text(dc, "Arrastra para dibujar la zona", 34, new Point(r.X + r.Width / 2, r.Y + r.Height / 2 - 24));
                Text(dc, "Esc para cancelar", 17, new Point(r.X + r.Width / 2, r.Y + r.Height / 2 + 22));
            }
        }

        void Text(DrawingContext dc, string text, double size, Point center)
        {
            var f = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift"),
                size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var box = new Rect(center.X - f.Width / 2 - 14, center.Y - f.Height / 2 - 7, f.Width + 28, f.Height + 14);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(225, 11, 22, 26)), null, box, 8, 8);
            dc.DrawText(f, new Point(center.X - f.Width / 2, center.Y - f.Height / 2));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            from = Native.Cursor();
            dragging = true;
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            var p = Native.Cursor();
            Zone = PixelRect.FromLTRB(Math.Min(from.X, p.X), Math.Min(from.Y, p.Y), Math.Max(from.X, p.X), Math.Max(from.Y, p.Y));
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
