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
    /// <summary>Tus pantallas a escala, con la zona de trabajo, el recorrido y el cursor reales. En modo edición, también dibuja y mueve zonas.</summary>
    public class DesktopMap : Drawing
    {
        public Engine Engine;
        /// <summary>Deja dibujar zonas cuando la ubicación es «Zona dibujada».</summary>
        public bool Editable { get; set; }
        public event Action ZoneSelected;
        static Settings S { get { return Store.Live; } }

        double scale;
        Vector offset;
        List<PixelRect> editing;
        int selected = -1;
        Point grab;
        PixelRect before;
        bool resizing;

        public DesktopMap()
        {
            Focusable = true;
            FocusVisualStyle = null;
            IsVisibleChanged += (o, e) => { if (!IsVisible) selected = -1; };
        }

        public override bool Wants(int frame) { return Engine != null && (Engine.Moving || frame % 2 == 0); }

        bool Editing { get { return Editable && S.Place == Place.Zone; } }
        List<PixelRect> Zones { get { return editing ?? Places.Rects(S.Zones); } }
        public PixelRect? Selected { get { var z = Zones; return selected >= 0 && selected < z.Count ? z[selected] : (PixelRect?)null; } }

        Rect Map(PixelRect r) { return new Rect(r.X * scale + offset.X, r.Y * scale + offset.Y, r.Width * scale, r.Height * scale); }
        Point Map(PixelPoint p) { return new Point((p.X + 0.5) * scale + offset.X, (p.Y + 0.5) * scale + offset.Y); }
        PixelPoint Real(Point p) { return new PixelPoint((float)((p.X - offset.X) / scale), (float)((p.Y - offset.Y) / scale)); }

        protected override void OnRender(DrawingContext dc)
        {
            if (Engine == null || ActualWidth < 20 || ActualHeight < 20) return;
            var all = Forms.SystemInformation.VirtualScreen;
            scale = Math.Min((ActualWidth - 4) / all.Width, (ActualHeight - 4) / all.Height);
            offset = new Vector((ActualWidth - all.Width * scale) / 2 - all.X * scale, (ActualHeight - all.Height * scale) / 2 - all.Y * scale);

            var screens = Forms.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var b = screens[i].Bounds;
                var r = Map(b);
                r.Inflate(-3, -3);
                dc.DrawRoundedRectangle(Brush("Panel"), new Pen(Brush("Line"), 1), r, 8, 8);
                dc.PushClip(new RectangleGeometry(r));
                var number = Label((i + 1).ToString(), 17, "Text");
                dc.DrawText(number, new Point(r.X + 11, r.Y + 7));
                if (screens[i].Primary && r.Width > 110) dc.DrawText(Label("Principal", 12, "Muted"), new Point(r.X + 17 + number.Width, r.Y + 11));
                string size = b.Width + " × " + b.Height, extra = "  " + Native.ScalePercent(b) + " %" + (b.Height > b.Width ? "  vertical" : "");
                var text = Label(size + (r.Width > 170 ? extra : ""), 12, "Muted");
                if (r.Width > text.Width + 20 && r.Height > 54) dc.DrawText(text, new Point(r.X + 11, r.Bottom - 23));
                dc.Pop();
            }

            if (Editing) DrawEditable(dc);
            else foreach (var z in Engine.Zones)
            {
                var r = Map(z);
                if (S.Place == Place.Screens || S.Place == Place.Cursor && !S.AroundCursor) r.Inflate(-3, -3);
                if (r.Width < 1 || r.Height < 1) continue;
                dc.DrawRoundedRectangle(Brush("Soft"), new Pen(Brush("Accent"), 2), r, 8, 8);
            }

            var route = Engine.Preview();
            if (route != null) Trace(dc, Round(Brush("Ink"), 2), route.Points.Select(Map).ToList());
            var c = Map(new PixelPoint(Native.Cursor().X, Native.Cursor().Y));
            dc.DrawEllipse(Brush("Accent"), new Pen(Brush("Raised"), 1.5), c, 5, 5);
        }

        void DrawEditable(DrawingContext dc)
        {
            var zones = Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                var r = Map(zones[i]);
                bool on = i == selected;
                var pen = new Pen(Brush("Accent"), on ? 2.5 : 1.5);
                if (!on) pen.DashStyle = DashStyles.Dash;
                dc.DrawRoundedRectangle(Brush("Soft"), pen, r, 4, 4);
                if (!on) continue;
                dc.DrawRoundedRectangle(Brush("Accent"), new Pen(Brush("Raised"), 2), new Rect(r.Right - 7, r.Bottom - 7, 14, 14), 4, 4);
                var text = Label(zones[i].Width + " × " + zones[i].Height, 13, "Text");
                if (r.Width > text.Width + 8 && r.Height > 24) dc.DrawText(text, new Point(r.X + (r.Width - text.Width) / 2, r.Y + (r.Height - text.Height) / 2));
            }
            if (zones.Count > 0) return;
            var hint = Label("Arrastra aquí para dibujar una zona", 15, "Text");
            dc.DrawText(hint, new Point((ActualWidth - hint.Width) / 2, (ActualHeight - hint.Height) / 2));
        }

        // ---------- Ratón y teclado ----------

        bool OnHandle(int i, Point p)
        {
            var r = Map(Zones[i]);
            return Math.Abs(p.X - r.Right) < 12 && Math.Abs(p.Y - r.Bottom) < 12;
        }

        int ZoneAt(Point p)
        {
            var zones = Zones;
            if (selected >= 0 && selected < zones.Count && (OnHandle(selected, p) || Map(zones[selected]).Contains(p))) return selected;
            return zones.FindLastIndex(z => Map(z).Contains(p));
        }

        void Select(int i)
        {
            selected = i;
            InvalidateVisual();
            if (ZoneSelected != null) ZoneSelected();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (editing != null) { Drag(p); return; }
            if (!Editing) { Cursor = ScreenAt(p) == null ? null : Cursors.Hand; return; }
            int i = ZoneAt(p);
            Cursor = i < 0 ? Cursors.Cross : i == selected && OnHandle(i, p) ? Cursors.SizeNWSE : Cursors.SizeAll;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!Editing) return;
            Focus();
            var p = e.GetPosition(this);
            var zones = Zones;
            int i = ZoneAt(p);
            resizing = i < 0 || i == selected && OnHandle(i, p);
            if (i < 0)
            {
                var at = Real(p);
                zones.Add(new PixelRect((int)at.X, (int)at.Y, 1, 1));
                i = zones.Count - 1;
            }
            before = zones[i];
            grab = p;
            editing = zones;
            Select(i);
            CaptureMouse();
        }

        void Drag(Point p)
        {
            var all = Forms.SystemInformation.VirtualScreen;
            int dx = (int)((p.X - grab.X) / scale), dy = (int)((p.Y - grab.Y) / scale);
            PixelRect r;
            if (!resizing)
            {
                r = before;
                r.X = Math.Max(all.Left, Math.Min(all.Right - r.Width, r.X + dx));
                r.Y = Math.Max(all.Top, Math.Min(all.Bottom - r.Height, r.Y + dy));
            }
            else
            {
                int x = before.X, y = before.Y, x2 = before.Right + dx, y2 = before.Bottom + dy;
                r = PixelRect.Intersect(all, PixelRect.FromLTRB(Math.Min(x, x2), Math.Min(y, y2), Math.Max(x, x2), Math.Max(y, y2)));
            }
            editing[selected] = r;
            InvalidateVisual();
            if (ZoneSelected != null) ZoneSelected();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (editing != null)
            {
                ReleaseMouseCapture();
                var zones = editing;
                editing = null;
                if (zones[selected].Width < 20 || zones[selected].Height < 20) // un clic suelto no es una zona
                {
                    if (before.Width > 1) zones[selected] = before; else { zones.RemoveAt(selected); selected = -1; }
                }
                S.Zones = Places.Format(zones);
                Select(selected);
                return;
            }
            var hit = ScreenAt(e.GetPosition(this));
            if (hit == null || Editing) return;
            if (S.Place != Place.Screens) { S.Screens = hit.DeviceName; S.Place = Place.Screens; }
            else S.Screens = Places.Flip(S.Screens, hit.DeviceName);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Editing || Selected == null) return;
            var zones = Zones;
            var r = zones[selected];
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            int dx = e.Key == Key.Left ? -10 : e.Key == Key.Right ? 10 : 0, dy = e.Key == Key.Up ? -10 : e.Key == Key.Down ? 10 : 0;
            if (e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; return; }
            if (dx == 0 && dy == 0) return;
            e.Handled = true;
            if (shift) { r.Width = Math.Max(20, r.Width + dx); r.Height = Math.Max(20, r.Height + dy); } else r.Offset(dx, dy);
            if (!Forms.SystemInformation.VirtualScreen.Contains(r)) return;
            zones[selected] = r;
            S.Zones = Places.Format(zones);
            Select(selected);
        }

        public void RemoveSelected()
        {
            if (Selected == null) return;
            var zones = Zones;
            zones.RemoveAt(selected);
            S.Zones = Places.Format(zones);
            Select(-1);
        }

        Forms.Screen ScreenAt(Point p) { return Forms.Screen.AllScreens.FirstOrDefault(x => Map(x.Bounds).Contains(p)); }
    }
}
