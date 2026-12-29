using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Vaiven
{
    /// <summary>El icono junto al reloj. Avisa de lo que se pulsa; no decide nada.</summary>
    class Tray : IDisposable
    {
        readonly NotifyIcon icon;
        readonly Icon on, off, paused, error;
        readonly ToolStripMenuItem start, pause, stop, profiles;

        public Tray(Engine engine, Action open, Action quit)
        {
            on = Load("vaiven.ico");
            off = Load("reposo.ico");
            paused = Badge(on, Color.FromArgb(242, 190, 85), false);
            error = Badge(off, Color.FromArgb(226, 70, 62), true);

            var menu = new ContextMenuStrip();
            var first = menu.Items.Add("Abrir Vaivén", null, (o, e) => open());
            first.Font = new Font(first.Font, FontStyle.Bold);
            menu.Items.Add(new ToolStripSeparator());
            start = Item(menu, "Empezar", () => { if (engine.Paused) engine.Resume(); else engine.Start(); });
            pause = Item(menu, "Pausar", () => engine.Pause(null));
            stop = Item(menu, "Parar", () => engine.Stop(null));
            menu.Items.Add(new ToolStripSeparator());
            profiles = new ToolStripMenuItem("Cambiar de perfil");
            menu.Items.Add(profiles);
            menu.Items.Add(new ToolStripSeparator());
            Item(menu, "Salir", quit);
            menu.Opening += (o, e) =>
            {
                // Solo lo que se puede hacer ahora.
                start.Text = engine.Paused ? "Reanudar" : "Empezar";
                start.Visible = !engine.Running || engine.Paused;
                pause.Visible = engine.Running && !engine.Paused;
                stop.Visible = engine.Running;
                profiles.DropDownItems.Clear();
                foreach (var p in Store.Profiles)
                {
                    var profile = p;
                    profiles.DropDownItems.Add(new ToolStripMenuItem(p.Name.Replace("&", "&&"), null, (x, y) => Store.Switch(profile)) { Checked = p == Store.Active });
                }
            };
            icon = new NotifyIcon { Icon = off, Text = "Vaivén — Detenido", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) open(); };
        }

        static ToolStripMenuItem Item(ContextMenuStrip menu, string text, Action action)
        {
            var item = new ToolStripMenuItem(text, null, (o, e) => action());
            menu.Items.Add(item);
            return item;
        }

        public void Show(Engine engine)
        {
            bool waiting = engine.State != State.Running && engine.State != State.Moving && engine.State != State.Yielding;
            var now = engine.State == State.Error ? error : !engine.Running ? off : waiting ? paused : on;
            if (icon.Icon != now) icon.Icon = now;
            string text = "Vaivén — " + (engine.State == State.Error ? "Error" : !engine.Running ? "Detenido" : !waiting ? "Funcionando" : engine.State == State.Paused ? "En pausa" : "En espera");
            if (icon.Text != text) icon.Text = text;
        }

        public void Tell(string title, string text) { icon.ShowBalloonTip(4000, title, text, ToolTipIcon.None); }

        static Icon Load(string name)
        {
            using (var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/" + name)).Stream)
                return new Icon(stream, SystemInformation.SmallIconSize);
        }

        /// <summary>El mismo icono con una marca abajo a la derecha: dos barras (pausa) o un punto (error).</summary>
        static Icon Badge(Icon source, Color color, bool dot)
        {
            using (var picture = source.ToBitmap())
            {
                using (var g = Graphics.FromImage(picture))
                using (var brush = new SolidBrush(color))
                using (var dark = new SolidBrush(Color.FromArgb(11, 22, 26)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float w = picture.Width, size = w * 0.62f, x = w - size, y = w - size;
                    g.FillEllipse(brush, x, y, size, size);
                    if (!dot)
                    {
                        g.FillRectangle(dark, x + size * 0.28f, y + size * 0.27f, size * 0.15f, size * 0.46f);
                        g.FillRectangle(dark, x + size * 0.57f, y + size * 0.27f, size * 0.15f, size * 0.46f);
                    }
                }
                var handle = picture.GetHicon();
                try { using (var borrowed = Icon.FromHandle(handle)) return (Icon)borrowed.Clone(); }
                finally { Native.DestroyIcon(handle); }
            }
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
