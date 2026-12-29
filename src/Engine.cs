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
    public enum State { Ready, Running, Moving, Yielding, Paused, OffSchedule, Power, Waiting, Error }

    /// <summary>Decide cuándo toca moverse y mueve el cursor. No sabe nada de la interfaz.</summary>
    public class Engine
    {
        readonly Settings s;
        readonly Random random = new Random();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        DateTime startedAt, cycleStart, lastTick, lastUser = DateTime.MinValue, pausedUntil, workStart, restUntil;
        DateTime? next;
        uint ownInputEnd;
        Point lastCursor;
        AwakeKind awake = AwakeKind.No;
        bool cancel, locked, watched, appSeen, clicking;
        int ticks, turn;
        State logged;
        string zoneProblem;

        public event Action Changed;
        public State State { get; private set; }
        /// <summary>Por qué está así, si hace falta explicarlo.</summary>
        public string Reason { get; private set; }
        public bool Running { get; private set; }
        public bool Moving { get; private set; }
        public bool Paused { get { return Running && pausedUntil > DateTime.UtcNow; } }
        public List<Rectangle> Zones { get; private set; }
        public Route Route { get; private set; }
        public DateTime? LastMove { get; private set; }
        public int Moves { get; private set; }

        public Engine(Settings settings)
        {
            s = settings;
            Zones = new List<Rectangle>();
            ownInputEnd = Native.LastInputTick();
            lastCursor = Native.Cursor();
            s.PropertyChanged += (o, e) =>
            {
                if (e.PropertyName.StartsWith("Interval")) next = null;
                if (e.PropertyName == "AppKey" || e.PropertyName == "Place") appSeen = false;
                ticks = 0; // las zonas se recalculan en el siguiente tic
            };
            SystemEvents.SessionSwitch += (o, e) => timer.Dispatcher.BeginInvoke(new Action(() => SessionChanged(e.Reason)));
            SystemEvents.PowerModeChanged += (o, e) => { if (e.Mode == PowerModes.Resume) timer.Dispatcher.BeginInvoke(new Action(() => { next = null; cancel = true; })); };
            SystemEvents.DisplaySettingsChanged += (o, e) => timer.Dispatcher.BeginInvoke(new Action(() => { cancel = true; ticks = 0; }));
            timer.Tick += Tick;
        }

        void SessionChanged(SessionSwitchReason reason)
        {
            if (reason == SessionSwitchReason.SessionLock || reason == SessionSwitchReason.ConsoleDisconnect || reason == SessionSwitchReason.RemoteDisconnect)
            {
                locked = cancel = true;
                if (Running && s.StopOnLock) Stop("Parado al bloquear Windows.");
            }
            if (reason == SessionSwitchReason.SessionUnlock || reason == SessionSwitchReason.ConsoleConnect || reason == SessionSwitchReason.RemoteConnect) locked = false;
        }

        /// <summary>La interfaz está a la vista y quiere datos en vivo aunque esté parado.</summary>
        public bool Watched
        {
            get { return watched; }
            set { watched = value; Schedule(); }
        }

        /// <summary>Parado y sin nadie mirando no gasta nada.</summary>
        void Schedule()
        {
            bool needed = Running || watched;
            if (needed && !timer.IsEnabled) { ticks = 0; Tick(null, null); timer.Start(); }
            if (!needed) timer.Stop();
        }

        public DateTime? Next { get { return next; } }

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

        public TimeSpan Elapsed { get { return Running ? DateTime.UtcNow - startedAt : TimeSpan.Zero; } }

        public void Toggle() { if (Running) Stop(null); else Start(); }

        public void Start()
        {
            if (Running) return;
            Running = true;
            startedAt = workStart = lastTick = DateTime.UtcNow;
            pausedUntil = restUntil = DateTime.MinValue;
            next = null;
            LastMove = null;
            Moves = 0;
            appSeen = false;
            logged = State = State.Running;
            Store.Today.Sessions++;
            History.Add("Inicio", "En marcha con el perfil «" + Store.Active.Name + "».");
            Schedule();
            Notify();
        }

        /// <summary>Con motivo, se queda a la vista para que se sepa por qué ha parado solo.</summary>
        public void Stop(string why)
        {
            if (!Running) return;
            string total = Moves + (Moves == 1 ? " movimiento" : " movimientos") + " en " + Texts.Short(Elapsed.TotalSeconds) + ".";
            Running = false;
            cancel = true;
            next = null;
            State = State.Ready;
            Reason = why;
            KeepAwake(AwakeKind.No);
            History.Add("Parada", (why ?? "Parado a mano.") + " " + total);
            Schedule();
            Notify();
        }

        /// <summary>Sin duración, hasta que se reanude.</summary>
        public void Pause(TimeSpan? time)
        {
            if (!Running) return;
            pausedUntil = time == null ? DateTime.MaxValue : DateTime.UtcNow + time.Value;
            cancel = true;
            next = null;
            Tick(null, null);
        }

        public void Resume()
        {
            pausedUntil = restUntil = DateTime.MinValue;
            workStart = DateTime.UtcNow;
            Tick(null, null);
        }

        void Notify() { if (Changed != null) Changed(); }

        void KeepAwake(AwakeKind kind)
        {
            if (awake == kind) return;
            awake = kind;
            Native.KeepAwake(kind);
        }

        void Fail(string what)
        {
            State = State.Error;
            Reason = what;
            if (logged != State.Error) History.Add("Error", what);
            logged = State.Error;
            cycleStart = DateTime.UtcNow;
            next = Running ? cycleStart.AddSeconds(Math.Max(5, s.Interval)) : (DateTime?)null; // vuelve a intentarlo solo
        }

        async void Tick(object sender, EventArgs e)
        {
            if (Moving) return;
            try
            {
                bool due = ticks++ % 4 == 0;
                if (watched || due) RefreshZones();
                ReadUserInput();
                if (Running) await Step();
            }
            catch (Exception x) { Fail("Algo ha fallado: " + x.Message); }
            Notify();
        }

        async Task Step()
        {
            var now = DateTime.UtcNow;
            double passed = (now - lastTick).TotalSeconds;
            lastTick = now;
            string end = Limit(now);
            if (end != null) { Stop(end); return; }

            string why;
            var blocked = Blocker(now, out why);
            if (passed < 5) // tras una suspensión no se cuenta el tiempo dormido
            {
                if (blocked == State.Running) Store.Today.Active += passed; else Store.Today.Paused += passed;
            }
            KeepAwake(blocked == State.Running ? s.Awake : AwakeKind.No);
            if (blocked != State.Running)
            {
                next = null;
                Enter(blocked, why);
                return;
            }
            if (next == null)
            {
                int min, max;
                s.Range(out min, out max);
                cycleStart = now;
                next = now.AddSeconds(min + random.NextDouble() * (max - min));
            }
            bool yielding = s.YieldToUser && lastUser.AddSeconds(s.YieldSeconds) > now;
            if (yielding && lastUser.AddSeconds(s.YieldSeconds) > next)
            {
                cycleStart = lastUser;
                next = lastUser.AddSeconds(s.YieldSeconds);
            }
            if (State != State.Error || now >= next)
            {
                if (yielding && (now - lastUser).TotalSeconds < 1.5) Enter(State.Yielding, "Estás usando el equipo. Espero a que pares.");
                else Enter(State.Running, null);
            }
            if (now >= next) await RunCycle();
        }

        /// <summary>Cambia de estado y apunta en el historial las pausas y las reanudaciones, no cada segundo de uso.</summary>
        void Enter(State state, string why)
        {
            State = state;
            Reason = why;
            var kind = state == State.Yielding || state == State.Moving ? State.Running : state;
            if (kind == logged) return;
            logged = kind;
            if (kind == State.Running) History.Add("Reanudación", "Vuelve a trabajar.");
            else History.Add("Pausa", why ?? "En pausa.");
        }

        string Limit(DateTime now)
        {
            if (s.StopAfterOn && now >= startedAt.AddSeconds(s.StopAfter)) return "Ha pasado el tiempo que marcaste (" + Texts.Short(s.StopAfter) + ").";
            if (s.StopMovesOn && Moves >= s.StopMoves) return "Ha hecho los " + s.StopMoves + " movimientos que marcaste.";
            if (s.StopAtOn)
            {
                var begun = startedAt.ToLocalTime();
                var stop = begun.Date.AddMinutes(Week.Minutes(s.StopAt));
                if (stop <= begun) stop = stop.AddDays(1);
                if (now.ToLocalTime() >= stop) return "Han llegado las " + s.StopAt + ".";
            }
            if (s.Place == Place.App && s.StopWithApp && s.AppKey != "")
            {
                if (Zones.Count > 0) appSeen = true;
                else if (appSeen && ticks % 4 == 1 && Native.Windows().All(w => w.Key != s.AppKey)) return "Se ha cerrado " + s.AppKey.Split('|').Last() + ".";
            }
            return null;
        }

        State Blocker(DateTime now, out string why)
        {
            why = null;
            if (pausedUntil > now)
            {
                why = pausedUntil == DateTime.MaxValue ? "En pausa hasta que la reanudes." : "En pausa hasta las " + pausedUntil.ToLocalTime().ToString("HH:mm") + ".";
                return State.Paused;
            }
            if (locked) { why = "La sesión de Windows está bloqueada."; return State.Paused; }
            if (s.ScheduleOn && !Week.Contains(s.Week, DateTime.Now))
            {
                var start = Week.Next(s.Week, DateTime.Now);
                why = start == null ? "El horario no tiene ningún periodo." : "Vuelve " + Texts.When(start.Value) + ".";
                return State.OffSchedule;
            }
            if (s.RestOn)
            {
                if (restUntil > now) { why = "Descanso hasta las " + restUntil.ToLocalTime().ToString("HH:mm") + "."; return State.Paused; }
                if (restUntil != DateTime.MinValue) { restUntil = DateTime.MinValue; workStart = now; }
                if (now >= workStart.AddSeconds(s.WorkSeconds))
                {
                    restUntil = now.AddSeconds(s.RestSeconds);
                    why = "Descanso hasta las " + restUntil.ToLocalTime().ToString("HH:mm") + ".";
                    return State.Paused;
                }
            }
            if (s.SkipOnBattery || s.SkipOnSaver)
            {
                int line, percent;
                bool saver;
                Native.Power(out line, out percent, out saver);
                if (s.SkipOnBattery && line == 0) { why = "Espera a que conectes el equipo a la corriente."; return State.Power; }
                if (s.SkipOnSaver && saver) { why = "Windows está ahorrando energía."; return State.Power; }
            }
            if (s.PauseFullscreen && Native.Fullscreen()) { why = "Hay algo a pantalla completa."; return State.Paused; }
            if (s.PauseWithApps && s.PauseApps != "")
            {
                var apps = s.PauseApps.Split('|');
                var front = s.PauseAppsFront ? Native.Foreground() : null;
                string found = s.PauseAppsFront ? apps.FirstOrDefault(a => front != null && front.Key == a) : apps.FirstOrDefault(Native.Windows().Select(w => w.Key).Contains);
                if (found != null) { why = "Estás usando " + found + "."; return State.Paused; }
            }
            if (zoneProblem != null) { why = zoneProblem; return State.Waiting; }
            return State.Running;
        }

        void RefreshZones() { Zones = Places.Find(s, out zoneProblem); }

        /// <summary>
        /// Entrada real = la última registrada por Windows no es la que enviamos nosotros. Solo se mira si ha habido movimiento,
        /// clic u otra cosa (teclado o rueda): nunca qué tecla era.
        /// </summary>
        void ReadUserInput()
        {
            var cursor = Native.Cursor();
            bool moved = cursor != lastCursor, clicked = Native.Clicked();
            lastCursor = cursor;
            uint tick = Native.LastInputTick();
            if (unchecked((int)(tick - ownInputEnd)) <= 50) return;
            if (moved && s.YieldMove || clicked && s.YieldClicks || !moved && !clicked && s.YieldKeys)
                lastUser = DateTime.UtcNow.AddMilliseconds(-unchecked((uint)Environment.TickCount - tick));
        }

        /// <summary>La zona de este ciclo: la del cursor, por turnos o al azar.</summary>
        Rectangle Choose(Point cursor)
        {
            if (Zones.Count > 1 && (s.Place == Place.Screens || s.Place == Place.Zone))
            {
                if (s.Order == Order.InTurn) return Zones[turn++ % Zones.Count];
                if (s.Order == Order.Random) return Zones[random.Next(Zones.Count)];
            }
            return Zones.FirstOrDefault(z => z.Contains(cursor)).IsEmpty ? Zones[0] : Zones.First(z => z.Contains(cursor));
        }

        static PointF Origin(Point cursor, Rectangle zone)
        {
            return zone.Contains(cursor) ? cursor : new PointF(zone.X + zone.Width / 2, zone.Y + zone.Height / 2);
        }

        /// <summary>El recorrido que haría ahora mismo, para enseñarlo en el mapa.</summary>
        public Route Preview()
        {
            if (Route != null) return Route;
            if (Zones.Count == 0 || !s.MoveCursor) return null;
            var cursor = Native.Cursor();
            var zone = Zones.FirstOrDefault(z => z.Contains(cursor));
            if (zone.IsEmpty) zone = Zones[0];
            return Paths.Build(s.Pattern, Origin(cursor, zone), s.Size, zone, new Random(7), Store.PathOf(s));
        }

        /// <summary>Un movimiento completo. Se detiene en cuanto el usuario toca el ratón.</summary>
        public async Task RunCycle()
        {
            if (Moving) return;
            RefreshZones();
            if (Zones.Count == 0) { Reason = zoneProblem; Notify(); return; }
            Moving = true;
            cancel = false;
            if (Running) Enter(State.Moving, null); else { State = State.Moving; Reason = null; }
            Notify();
            Native.timeBeginPeriod(1);
            Native.Clicked(); // los clics anteriores ya no cuentan
            string failure = null;
            try
            {
                Point start = Native.Cursor();
                bool ok = true;
                if (s.MoveCursor || s.Click != ClickKind.None || s.Scroll)
                {
                    var zone = Choose(start);
                    var origin = Origin(start, zone);
                    var route = s.MoveCursor ? Paths.Build(s.Pattern, origin, s.Size, zone, random, Store.PathOf(s)) : null;
                    ok = await Travel(route == null ? origin : route.Points[0]);
                    if (ok && s.ClickFirst) ok = await Clicks(false);
                    if (ok && route != null) ok = await Follow(route);
                }
                if (ok) ok = await Actions(false);
                if (ok && s.ReturnCursor) await Travel(start);
                if (ok) { LastMove = DateTime.UtcNow; Moves++; Store.Today.Moves++; }
            }
            catch (InvalidOperationException e) { failure = e.Message; }
            finally
            {
                Native.timeEndPeriod(1);
                ownInputEnd = unchecked((uint)Environment.TickCount);
                lastCursor = Native.Cursor();
                Route = null;
                Moving = false;
                next = null;
                State = Running ? State.Running : State.Ready;
                if (failure != null) Fail(failure);
                Notify();
            }
        }

        async Task<bool> Follow(Route route)
        {
            if (s.PauseStart && !await Wait(s.PauseMs)) return false;
            int parts = s.PauseMiddle && s.Pattern != Pattern.Subtle ? s.PauseCount + 1 : 1;
            for (int i = 0; i < parts; i++)
            {
                if (i > 0 && !await Wait(s.PauseMs)) return false;
                double from = route.Length * i / parts, to = route.Length * (i + 1) / parts;
                if (!await Glide(route, from, to, Paths.Time(to - from, s.Speed))) return false;
            }
            return !s.PauseEnd || await Wait(s.PauseMs);
        }

        /// <summary>Clic (si no se hizo al principio), rueda y tecla. En la zona de pruebas de la interfaz no hacen falta las protecciones.</summary>
        public async Task<bool> Actions(bool test)
        {
            if ((test || !s.ClickFirst) && !await Clicks(test)) return false;
            if (s.Scroll && Safe(test))
            {
                int notches = s.ScrollKind == ScrollKind.Up ? s.ScrollNotches : -s.ScrollNotches;
                if (s.ScrollHorizontal) notches = -notches; // en horizontal, positivo es a la derecha
                Native.Wheel(notches, s.ScrollHorizontal);
                if (s.ScrollKind == ScrollKind.RoundTrip)
                {
                    await Task.Delay(250); // sin cancelar a medias: la rueda siempre vuelve a su sitio
                    Native.Wheel(-notches, s.ScrollHorizontal);
                }
            }
            if (s.PressKey)
            {
                var front = Native.Foreground();
                int vk = s.ActionKey & 0xFF;
                bool harmless = vk >= 0x7C && vk <= 0x87; // F13 a F24
                bool own = front != null && front.Pid == Native.OwnPid;
                if (test || (harmless || !own) && (s.Place != Place.App || front != null && front.Key == s.AppKey)) Native.Press(s.ActionKey);
            }
            return test || !cancel;
        }

        async Task<bool> Clicks(bool test)
        {
            if (s.Click == ClickKind.None) return true;
            clicking = true;
            try
            {
                for (int i = 0; i < s.ClickCount; i++)
                {
                    if (i > 0 && !await Wait(s.ClickGap)) return false;
                    if (!Safe(test)) return true;
                    Native.Click(s.Click == ClickKind.Right);
                    if (s.Click == ClickKind.Double) Native.Click(false);
                }
                return true;
            }
            finally { Native.Clicked(); clicking = false; }
        }

        /// <summary>Nunca pulsa sobre Vaivén, ni sobre otra ventana que tape a la aplicación elegida.</summary>
        bool Safe(bool test)
        {
            var under = Native.Under(Native.Cursor());
            if (test) return under != null && under.Pid == Native.OwnPid;
            return under != null && under.Pid != Native.OwnPid && (s.Place != Place.App || under.Key == s.AppKey);
        }

        /// <summary>Ir a la zona o volver: a la velocidad elegida, o más deprisa si así tardaría más de 1,5 s.</summary>
        async Task<bool> Travel(PointF to)
        {
            var from = Native.Cursor();
            if (Math.Abs(from.X - to.X) < 1 && Math.Abs(from.Y - to.Y) < 1) return !cancel;
            var line = Paths.Line(from, to);
            return await Glide(line, 0, line.Length, Math.Min(1500, Paths.Time(line.Length, s.Speed)));
        }

        async Task<bool> Wait(int ms)
        {
            var clock = Stopwatch.StartNew();
            var still = Native.Cursor();
            while (clock.ElapsedMilliseconds < ms)
            {
                if (cancel || Interrupted(still)) return false;
                await Task.Delay((int)Math.Max(1, Math.Min(30, ms - clock.ElapsedMilliseconds)));
            }
            return !cancel;
        }

        async Task<bool> Glide(Route route, double from, double to, int ms)
        {
            Route = route;
            var clock = Stopwatch.StartNew();
            Point? last = null;
            while (!cancel)
            {
                if (last != null && Interrupted(last.Value)) return false;
                double t = Math.Min(1, clock.ElapsedMilliseconds / (double)ms);
                var at = route.At(from + (to - from) * Paths.Ease(t, s));
                var p = new Point((int)Math.Round(at.X), (int)Math.Round(at.Y));
                if (p != last)
                {
                    if (!Native.MoveTo(p)) throw new InvalidOperationException("Windows no deja mover el ratón ahora. Puede haber un aviso de seguridad abierto.");
                    last = p;
                }
                if (t >= 1) return true;
                await Task.Delay(8);
            }
            return false;
        }

        bool Interrupted(Point expected)
        {
            bool touched = !clicking && s.YieldClicks && Native.Clicked();
            // Entre pantallas de distinta altura hay huecos donde Windows recoloca el cursor por su cuenta.
            if (!touched && Screen.AllScreens.Any(x => x.Bounds.Contains(expected)))
            {
                Point p = Native.Cursor();
                touched = Math.Abs(p.X - expected.X) > 2 || Math.Abs(p.Y - expected.Y) > 2;
            }
            if (touched) lastUser = DateTime.UtcNow;
            return touched;
        }
    }
}
