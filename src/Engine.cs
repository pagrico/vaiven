using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vaiven
{
    public class Engine
    {
        readonly Settings s;
        readonly Random random = new Random();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        DateTime startedAt, cycleStart, lastUser = DateTime.MinValue;
        DateTime? next;
        uint ownInputEnd;
        bool cancel, awake, locked;

        public event Action Changed;
        public bool Running { get; private set; }
        public bool Moving { get; private set; }
        /// <summary>Qué le impide trabajar, o null si nada.</summary>
        public string Blocked { get; private set; }
        public List<Rectangle> Zones { get; private set; }
        public List<Point> Path { get; private set; }

        public Engine(Settings settings)
        {
            s = settings;
            Zones = new List<Rectangle>();
            ownInputEnd = Native.LastInputTick();
            s.PropertyChanged += (o, e) => { if (e.PropertyName.Contains("Interval")) next = null; };
            SystemEvents.SessionSwitch += (o, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
                if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
            };
            timer.Tick += Tick;
            timer.Start();
        }

        public TimeSpan Remaining
        {
            get { var r = (next ?? DateTime.UtcNow) - DateTime.UtcNow; return r < TimeSpan.Zero ? TimeSpan.Zero : r; }
        }

        public double Progress
        {
            get
            {
                if (Moving) return 1;
                if (!Running || next == null || next <= cycleStart) return 0;
                return Math.Max(0, Math.Min(1, (DateTime.UtcNow - cycleStart).TotalSeconds / (next.Value - cycleStart).TotalSeconds));
            }
        }

        public bool UserActive { get { return s.YieldToUser && (DateTime.UtcNow - lastUser).TotalSeconds < 1.5; } }

        public void Toggle() { if (Running) Stop(); else Start(); }

        public void Start()
        {
            Running = true;
            startedAt = DateTime.UtcNow;
            next = null;
            Notify();
        }

        public void Stop()
        {
            Running = false;
            cancel = true;
            next = null;
            Awake(false);
            Notify();
        }

        void Notify() { if (Changed != null) Changed(); }

        void Awake(bool on)
        {
            if (awake == on) return;
            awake = on;
            Native.KeepAwake(on);
        }

        async void Tick(object sender, EventArgs e)
        {
            if (Moving) return;
            Blocked = RefreshZones();
            ReadUserInput();
            if (Running)
            {
                var now = DateTime.UtcNow;
                if (s.AutoStop && now >= startedAt.AddMinutes(s.AutoStopMinutes)) { Stop(); return; }
                Blocked = Blocker() ?? Blocked;
                Awake(Blocked == null && s.KeepAwake);
                if (Blocked != null) next = null;
                else
                {
                    if (next == null)
                    {
                        cycleStart = now;
                        int max = Math.Max(s.Interval, s.IntervalMax);
                        next = now.AddSeconds(s.RandomInterval ? s.Interval + random.NextDouble() * (max - s.Interval) : s.Interval);
                    }
                    if (s.YieldToUser && lastUser.AddSeconds(s.YieldSeconds) > next)
                    {
                        cycleStart = lastUser;
                        next = lastUser.AddSeconds(s.YieldSeconds);
                    }
                    if (now >= next) await RunCycle();
                }
            }
            Notify();
        }

        /// <summary>Entrada real = la última registrada por Windows no es la que enviamos nosotros.</summary>
        void ReadUserInput()
        {
            uint tick = Native.LastInputTick();
            if (unchecked((int)(tick - ownInputEnd)) <= 50) return;
            lastUser = DateTime.UtcNow.AddMilliseconds(-unchecked((uint)Environment.TickCount - tick));
        }

        string Blocker()
        {
            if (locked) return "La sesión está bloqueada.";
            if (!s.InSchedule(DateTime.Now)) return "Fuera del horario que has marcado.";
            if (s.SkipOnBattery && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
                return "El equipo está usando la batería.";
            return null;
        }

        string RefreshZones()
        {
            string problem = null;
            var screens = Screen.AllScreens.Select(x => x.Bounds).ToList();
            var zones = new List<Rectangle>();
            switch (s.Place)
            {
                case Place.Cursor:
                    zones.Add(Screen.FromPoint(Native.Cursor()).Bounds);
                    break;
                case Place.Screens:
                    // shortcut: Windows puede renumerar las pantallas al cambiar cables; usar el id del monitor si molesta.
                    var chosen = s.Screens.Split('|');
                    zones.AddRange(Screen.AllScreens.Where(x => chosen.Contains(x.DeviceName)).Select(x => x.Bounds));
                    problem = "Elige al menos una pantalla conectada.";
                    break;
                case Place.Zone:
                    zones = Visible(new Rectangle(s.ZoneX, s.ZoneY, s.ZoneW, s.ZoneH), screens);
                    problem = s.ZoneW == 0 ? "Dibuja la zona en la que quieres que trabaje." : "La zona está fuera de las pantallas conectadas.";
                    break;
                case Place.App:
                    problem = AppZone(zones, screens);
                    break;
            }
            Zones = zones;
            return zones.Count == 0 ? problem : null;
        }

        string AppZone(List<Rectangle> zones, List<Rectangle> screens)
        {
            if (s.AppKey == "") return "Elige la aplicación en la que quieres que trabaje.";
            string name = s.AppKey.Split('|').Last();
            if (s.OnlyForeground)
            {
                var front = Native.Foreground();
                if (front == null || front.Key != s.AppKey) return "Esperando a que " + name + " esté en primer plano.";
                zones.AddRange(Visible(Native.Bounds(front.Handle), screens));
                return "Esperando a que " + name + " esté a la vista.";
            }
            var windows = Native.Windows().Where(w => w.Key == s.AppKey).ToList();
            foreach (var w in windows)
            {
                zones.AddRange(Visible(Native.Bounds(w.Handle), screens));
                if (zones.Count > 0) return null;
            }
            return windows.Count == 0 ? "Esperando a que abras " + name + "." : name + " está minimizada.";
        }

        static List<Rectangle> Visible(Rectangle r, List<Rectangle> screens)
        {
            return screens.Select(x => Rectangle.Intersect(x, r)).Where(x => x.Width > 1 && x.Height > 1).ToList();
        }

        public static Point Origin(Point cursor, List<Rectangle> zones, out Rectangle zone)
        {
            zone = zones.FirstOrDefault(z => z.Contains(cursor));
            if (!zone.IsEmpty) return cursor;
            zone = zones[0];
            return new Point(zone.X + zone.Width / 2, zone.Y + zone.Height / 2);
        }

        /// <summary>Un movimiento completo. Se detiene en cuanto el usuario toca el ratón.</summary>
        public async Task RunCycle()
        {
            if (Moving) return;
            RefreshZones();
            if (Zones.Count == 0) return;
            Moving = true;
            cancel = false;
            Notify();
            try
            {
                Point start = Native.Cursor();
                bool ok = true;
                if (s.MoveCursor || s.Click != ClickKind.None || s.Scroll)
                {
                    Rectangle zone;
                    Point origin = Origin(start, Zones, out zone);
                    if (origin != start) ok = await Travel(start, origin);
                    if (ok && s.MoveCursor)
                    {
                        var path = Paths.Build(s.Pattern, origin, s.Size, zone, random);
                        ok = await Glide(path, s.Pattern == Pattern.Subtle ? 100 : Paths.Time(path, s.Speed));
                    }
                }
                if (ok) ok = await Act();
                if (ok && s.ReturnCursor && Native.Cursor() != start) await Travel(Native.Cursor(), start);
            }
            finally
            {
                ownInputEnd = unchecked((uint)Environment.TickCount);
                Path = null;
                Moving = false;
                next = null;
                Notify();
            }
        }

        async Task<bool> Act()
        {
            var under = Native.Under(Native.Cursor());
            // Nunca pulsa sobre Vaivén, ni sobre otra ventana que tape a la aplicación elegida.
            bool safe = under != null && under.Pid != Process.GetCurrentProcess().Id && (s.Place != Place.App || under.Key == s.AppKey);
            if (safe && s.Click != ClickKind.None)
            {
                Native.Click(s.Click == ClickKind.Right);
                if (s.Click == ClickKind.Double) Native.Click(false);
            }
            if (safe && s.Scroll)
            {
                Native.Wheel(-s.ScrollNotches);
                await Task.Delay(250);
                Native.Wheel(s.ScrollNotches);
            }
            if (s.PressKey)
            {
                var front = Native.Foreground();
                if (s.Place != Place.App || (front != null && front.Key == s.AppKey)) Native.Press(s.ActionVk);
            }
            return !cancel;
        }

        /// <summary>Ir a la zona o volver: a la velocidad elegida, pero sin eternizarse entre pantallas.</summary>
        Task<bool> Travel(Point from, Point to)
        {
            var line = Paths.Line(from, to);
            return Glide(line, Math.Min(1500, Paths.Time(line, s.Speed)));
        }

        async Task<bool> Glide(List<Point> points, int ms)
        {
            Path = points;
            var clock = Stopwatch.StartNew();
            Point? last = null;
            while (!cancel)
            {
                if (last != null && UserMoved(last.Value)) { lastUser = DateTime.UtcNow; return false; }
                double t = ms <= 0 ? 1 : Math.Min(1, clock.ElapsedMilliseconds / (double)ms);
                // Entre dos puntos se interpola: a baja velocidad avanza píxel a píxel, sin saltos.
                double at = Paths.Ease(t) * (points.Count - 1);
                int i = Math.Min((int)at, points.Count - 2);
                Point a = points[i], b = points[i + 1];
                var p = new Point((int)Math.Round(a.X + (b.X - a.X) * (at - i)), (int)Math.Round(a.Y + (b.Y - a.Y) * (at - i)));
                if (p != last) { Native.MoveTo(p); last = p; }
                if (t >= 1) return true;
                await Task.Delay(10);
            }
            return false;
        }

        static bool UserMoved(Point expected)
        {
            // Entre pantallas de distinta altura hay huecos donde Windows recoloca el cursor por su cuenta.
            if (!Screen.AllScreens.Any(x => x.Bounds.Contains(expected))) return false;
            Point p = Native.Cursor();
            return Math.Abs(p.X - expected.X) > 2 || Math.Abs(p.Y - expected.Y) > 2;
        }
    }
}
