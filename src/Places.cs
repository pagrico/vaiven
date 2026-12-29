using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Vaiven
{
    /// <summary>Traduce «dónde debe trabajar» a rectángulos reales del escritorio.</summary>
    public static class Places
    {
        public static List<Rectangle> Rects(string text)
        {
            var list = new List<Rectangle>();
            foreach (var item in (text ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int n;
                var v = item.Split(',').Select(x => int.TryParse(x, out n) ? n : 0).ToArray();
                if (v.Length == 4 && v[2] > 0 && v[3] > 0) list.Add(new Rectangle(v[0], v[1], v[2], v[3]));
            }
            return list;
        }

        public static string Format(IEnumerable<Rectangle> list) { return string.Join("|", list.Select(r => r.X + "," + r.Y + "," + r.Width + "," + r.Height)); }

        /// <summary>Quita el elemento de la lista separada por «|» si está, o lo añade si no.</summary>
        public static string Flip(string list, string item)
        {
            var items = list.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (!items.Remove(item)) items.Add(item);
            return string.Join("|", items);
        }

        /// <summary>Las zonas en las que puede moverse ahora. Si no hay ninguna, problem explica por qué.</summary>
        public static List<Rectangle> Find(Settings s, out string problem)
        {
            problem = null;
            var cursor = Native.Cursor();
            var zones = new List<Rectangle>();
            switch (s.Place)
            {
                case Place.Cursor:
                    var here = Safe(s, Screen.FromPoint(cursor));
                    if (s.AroundCursor) here.Intersect(new Rectangle(cursor.X - s.AroundSize / 2, cursor.Y - s.AroundSize / 2, s.AroundSize, s.AroundSize));
                    if (here.Width > 1 && here.Height > 1) zones.Add(here);
                    else problem = "El cursor está fuera del área permitida.";
                    break;
                case Place.Screens:
                    // shortcut: Windows puede renumerar las pantallas al cambiar cables; usar el id del monitor si molesta.
                    var chosen = s.Screens.Split('|');
                    zones.AddRange(Screen.AllScreens.Where(x => chosen.Contains(x.DeviceName)).Select(x => Safe(s, x)));
                    problem = s.Screens == "" ? "Elige al menos una pantalla en Ubicación." : "La pantalla elegida no está conectada.";
                    break;
                case Place.Zone:
                    foreach (var r in Rects(s.Zones)) zones.AddRange(Visible(s, r));
                    problem = s.Zones == "" ? "Dibuja una zona en Ubicación." : "La zona dibujada está fuera de las pantallas conectadas.";
                    break;
                case Place.App:
                    problem = App(s, zones);
                    break;
            }
            if (zones.Count > 0) problem = null;
            return zones;
        }

        static string App(Settings s, List<Rectangle> zones)
        {
            if (s.AppKey == "") return "Elige una aplicación en Ubicación.";
            string name = s.AppKey.Split('|').Last();
            if (s.OnlyForeground)
            {
                var front = Native.Foreground();
                if (front == null || front.Key != s.AppKey) return "Esperando a que " + name + " esté en primer plano.";
                Add(s, front, zones);
                return name + " no está a la vista.";
            }
            var windows = Native.Windows().Where(w => w.Key == s.AppKey).ToList();
            bool covered = false;
            foreach (var w in windows)
            {
                Add(s, w, zones);
                if (zones.Count == 0) continue;
                if (!s.OnlyUncovered) return null;
                var z = zones[0];
                var top = Native.Under(new Point(z.X + z.Width / 2, z.Y + z.Height / 2));
                if (top != null && top.Key == s.AppKey) return null;
                covered = true;
                zones.Clear();
            }
            return windows.Count == 0 ? "Esperando a que abras " + name + "." : covered ? "Otra ventana está tapando " + name + "." : name + " está minimizada.";
        }

        static void Add(Settings s, OpenWindow w, List<Rectangle> zones) { zones.AddRange(Visible(s, Native.Bounds(w.Handle))); }

        /// <summary>La pantalla sin la barra de tareas ni el margen, si así se ha pedido.</summary>
        static Rectangle Safe(Settings s, Screen screen)
        {
            var r = s.AvoidTaskbar ? screen.WorkingArea : screen.Bounds;
            r.Inflate(-s.EdgeMargin, -s.EdgeMargin);
            return r;
        }

        static IEnumerable<Rectangle> Visible(Settings s, Rectangle r)
        {
            return Screen.AllScreens.Select(x => Rectangle.Intersect(Safe(s, x), r)).Where(x => x.Width > 1 && x.Height > 1);
        }
    }
}
