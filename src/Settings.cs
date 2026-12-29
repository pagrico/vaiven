using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Vaiven
{
    public enum Place { Cursor, Screens, Zone, App }
    public enum Order { Cursor, InTurn, Random }
    public enum Pattern { Subtle, Sway, Circle, Infinity, Square, Natural, Ellipse, Triangle, Zigzag, Spiral, Arc, Wander, Custom }
    public enum AccelKind { Smooth, Constant, Progressive, Custom }
    public enum ClickKind { None, Left, Double, Right }
    public enum ScrollKind { RoundTrip, Down, Up }
    public enum IntervalKind { Fixed, Range, Margin }
    public enum AwakeKind { No, System, Screen }
    public enum StartKind { Window, Minimized, Tray }
    public enum ThemeKind { System, Light, Dark }
    public enum ToneKind { Sea, Graphite, Midnight }

    /// <summary>Propiedades que avisan al cambiar y se pueden copiar o devolver a su valor inicial.</summary>
    public abstract class Bag : INotifyPropertyChanged
    {
        readonly Dictionary<string, object> values = new Dictionary<string, object>();
        public event PropertyChangedEventHandler PropertyChanged;

        protected T Get<T>(T fallback, [CallerMemberName] string name = null)
        {
            object v;
            return values.TryGetValue(name, out v) ? (T)v : fallback;
        }

        protected void Set(object value, [CallerMemberName] string name = null)
        {
            object old;
            if (values.TryGetValue(name, out old) && Equals(old, value)) return;
            values[name] = value;
            Raise(name);
        }

        void Raise(string name) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(name)); }

        protected static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }

        public void CopyFrom(Bag other)
        {
            foreach (var name in values.Keys.Union(other.values.Keys).ToList())
            {
                object now, then;
                bool had = values.TryGetValue(name, out now), has = other.values.TryGetValue(name, out then);
                if (had == has && Equals(now, then)) continue;
                if (has) values[name] = then; else values.Remove(name);
                Raise(name);
            }
        }

        /// <summary>Sin nombres, todo vuelve a su valor inicial.</summary>
        public void Reset(params string[] names)
        {
            foreach (var name in names.Length == 0 ? values.Keys.ToArray() : names)
                if (values.Remove(name)) Raise(name);
        }
    }

    /// <summary>Lo que cambia de un perfil a otro: dónde, cómo y cuándo trabaja.</summary>
    public class Settings : Bag
    {
        // Ubicación
        public Place Place { get { return Get(Place.Cursor); } set { Set(value); } }
        public bool AroundCursor { get { return Get(false); } set { Set(value); } }
        public int AroundSize { get { return Get(400); } set { Set(Clamp(value, 50, 4000)); } }
        public string Screens { get { return Get(""); } set { Set(value ?? ""); } }
        public string Zones { get { return Get(""); } set { Set(value ?? ""); } } // x,y,ancho,alto|…
        public Order Order { get { return Get(Order.Cursor); } set { Set(value); } }
        public string AppKey { get { return Get(""); } set { Set(value ?? ""); } }
        public bool OnlyForeground { get { return Get(false); } set { Set(value); } }
        public bool OnlyUncovered { get { return Get(false); } set { Set(value); } }
        public bool StopWithApp { get { return Get(false); } set { Set(value); } }
        public bool ReturnCursor { get { return Get(true); } set { Set(value); } }
        public int EdgeMargin { get { return Get(0); } set { Set(Clamp(value, 0, 300)); } }
        public bool AvoidTaskbar { get { return Get(false); } set { Set(value); } }

        // Movimiento
        public bool MoveCursor { get { return Get(true); } set { Set(value); } }
        public Pattern Pattern { get { return Get(Pattern.Sway); } set { Set(value); } }
        public string PathId { get { return Get(""); } set { Set(value ?? ""); } }
        public int Size { get { return Get(120); } set { Set(Clamp(value, 10, 600)); } }
        public int Speed { get { return Get(200); } set { Set(Clamp(value, 50, 10000)); } } // píxeles por segundo
        public AccelKind Accel { get { return Get(AccelKind.Smooth); } set { Set(value); } }
        public int AccelIn { get { return Get(30); } set { Set(Clamp(value, 0, 100)); } } // % del tiempo acelerando
        public int AccelOut { get { return Get(30); } set { Set(Clamp(value, 0, 100)); } }
        public bool PauseStart { get { return Get(false); } set { Set(value); } }
        public bool PauseMiddle { get { return Get(false); } set { Set(value); } }
        public bool PauseEnd { get { return Get(false); } set { Set(value); } }
        public int PauseCount { get { return Get(1); } set { Set(Clamp(value, 1, 10)); } }
        public int PauseMs { get { return Get(500); } set { Set(Clamp(value, 50, 60000)); } }

        public ClickKind Click { get { return Get(ClickKind.None); } set { Set(value); } }
        public int ClickCount { get { return Get(1); } set { Set(Clamp(value, 1, 10)); } }
        public int ClickGap { get { return Get(600); } set { Set(Clamp(value, 50, 10000)); } }
        public bool ClickFirst { get { return Get(false); } set { Set(value); } }
        public bool Scroll { get { return Get(false); } set { Set(value); } }
        public bool ScrollHorizontal { get { return Get(false); } set { Set(value); } }
        public ScrollKind ScrollKind { get { return Get(ScrollKind.RoundTrip); } set { Set(value); } }
        public int ScrollNotches { get { return Get(2); } set { Set(Clamp(value, 1, 20)); } }
        public bool PressKey { get { return Get(false); } set { Set(value); } }
        public int ActionKey { get { return Get(0x7E); } set { Set(value & 0xFFF); } } // modificadores << 8 | tecla; F15 no la usa ninguna app

        // Programación
        public IntervalKind IntervalKind { get { return Get(IntervalKind.Fixed); } set { Set(value); } }
        public int Interval { get { return Get(60); } set { Set(Clamp(value, 1, 86400)); } }
        public int IntervalMax { get { return Get(120); } set { Set(Clamp(value, 1, 86400)); } }
        public int IntervalMargin { get { return Get(15); } set { Set(Clamp(value, 1, 43200)); } }
        public bool ScheduleOn { get { return Get(false); } set { Set(value); } }
        public string Week { get { return Get(Vaiven.Week.Default); } set { Set(value ?? ""); } }
        public bool RestOn { get { return Get(false); } set { Set(value); } }
        public int WorkSeconds { get { return Get(7200); } set { Set(Clamp(value, 60, 86400)); } }
        public int RestSeconds { get { return Get(900); } set { Set(Clamp(value, 60, 86400)); } }
        public bool StopAfterOn { get { return Get(false); } set { Set(value); } }
        public int StopAfter { get { return Get(7200); } set { Set(Clamp(value, 60, 604800)); } }
        public bool StopMovesOn { get { return Get(false); } set { Set(value); } }
        public int StopMoves { get { return Get(100); } set { Set(Clamp(value, 1, 1000000)); } }
        public bool StopAtOn { get { return Get(false); } set { Set(value); } }
        public string StopAt { get { return Get("18:00"); } set { int m = Vaiven.Week.Minutes(value); if (m >= 0) Set(Vaiven.Week.Clock(m)); } }

        // Comportamiento
        public bool YieldToUser { get { return Get(true); } set { Set(value); } }
        public int YieldSeconds { get { return Get(15); } set { Set(Clamp(value, 1, 86400)); } }
        public bool YieldMove { get { return Get(true); } set { Set(value); } }
        public bool YieldClicks { get { return Get(true); } set { Set(value); } }
        public bool YieldKeys { get { return Get(true); } set { Set(value); } }
        public bool PauseFullscreen { get { return Get(false); } set { Set(value); } }
        public bool PauseWithApps { get { return Get(false); } set { Set(value); } }
        public string PauseApps { get { return Get(""); } set { Set(value ?? ""); } }
        public bool PauseAppsFront { get { return Get(true); } set { Set(value); } }
        public bool StopOnLock { get { return Get(false); } set { Set(value); } }
        public AwakeKind Awake { get { return Get(AwakeKind.Screen); } set { Set(value); } }
        public bool SkipOnBattery { get { return Get(false); } set { Set(value); } }
        public bool SkipOnSaver { get { return Get(false); } set { Set(value); } }

        /// <summary>Espera más corta y más larga posibles, en segundos.</summary>
        public void Range(out int min, out int max)
        {
            min = max = Interval;
            if (IntervalKind == IntervalKind.Range) { min = Math.Min(Interval, IntervalMax); max = Math.Max(Interval, IntervalMax); }
            if (IntervalKind == IntervalKind.Margin) { min = Math.Max(1, Interval - IntervalMargin); max = Interval + IntervalMargin; }
        }
    }

    /// <summary>Lo que es igual en todos los perfiles: la propia aplicación.</summary>
    public class Prefs : Bag
    {
        public ThemeKind Theme { get { return Get(ThemeKind.System); } set { Set(value); } }
        public ToneKind Tone { get { return Get(ToneKind.Sea); } set { Set(value); } }
        public string Accent { get { return Get("Boya"); } set { Set(value ?? "Boya"); } }
        public int Scale { get { return Get(100); } set { Set(Clamp(value, 80, 160)); } }
        public bool Animations { get { return Get(true); } set { Set(value); } }
        public bool ShowExtras { get { return Get(true); } set { Set(value); } }

        public bool StartWithWindows { get { return Get(false); } set { Set(value); } }
        public StartKind StartKind { get { return Get(StartKind.Tray); } set { Set(value); } }
        public bool StartRunning { get { return Get(false); } set { Set(value); } }
        public bool AlwaysOnTop { get { return Get(false); } set { Set(value); } }
        public bool MinimizeToTray { get { return Get(false); } set { Set(value); } }
        public bool CloseToTray { get { return Get(true); } set { Set(value); } }
        public bool ConfirmExit { get { return Get(false); } set { Set(value); } }
        public bool RememberWindow { get { return Get(true); } set { Set(value); } }
        public string Window { get { return Get(""); } set { Set(value ?? ""); } }

        // Atajos globales: modificadores << 8 | tecla; 0 es «sin atajo»
        public int KeyToggle { get { return Get(0x356); } set { Set(value & 0xFFF); } } // Ctrl + Alt + V
        public int KeyPause { get { return Get(0); } set { Set(value & 0xFFF); } }
        public int KeyTry { get { return Get(0); } set { Set(value & 0xFFF); } }
        public int KeyOpen { get { return Get(0); } set { Set(value & 0xFFF); } }
        public int KeyProfile { get { return Get(0); } set { Set(value & 0xFFF); } }

        public bool CheckUpdates { get { return Get(true); } set { Set(value); } }
        public bool AutoUpdate { get { return Get(false); } set { Set(value); } }
        public DateTime RemindAfter { get { return Get(DateTime.MinValue); } set { Set(value); } }
        public string Profile { get { return Get(""); } set { Set(value ?? ""); } } // el activo
        public string DefaultProfile { get { return Get(""); } set { Set(value ?? ""); } } // vacío: el último usado
        public bool KeepHistory { get { return Get(true); } set { Set(value); } }
        public bool Welcomed { get { return Get(false); } set { Set(value); } }
        public bool TrayHintShown { get { return Get(false); } set { Set(value); } }
    }
}
