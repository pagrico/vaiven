using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Serialization;

namespace Vaiven
{
    public enum Place { Cursor, Screens, Zone, App }
    public enum Pattern { Subtle, Sway, Circle, Infinity, Square, Natural }
    public enum ClickKind { None, Left, Double, Right }
    public enum ThemeKind { System, Light, Dark }

    public class Settings : INotifyPropertyChanged
    {
        readonly Dictionary<string, object> values = new Dictionary<string, object>();
        public event PropertyChangedEventHandler PropertyChanged;

        T Get<T>(T fallback, [CallerMemberName] string name = null)
        {
            object v;
            return values.TryGetValue(name, out v) ? (T)v : fallback;
        }

        void Set(object value, [CallerMemberName] string name = null)
        {
            object old;
            if (values.TryGetValue(name, out old) && Equals(old, value)) return;
            values[name] = value;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(name));
        }

        static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }

        // Dónde
        public Place Place { get { return Get(Place.Cursor); } set { Set(value); } }
        public string Screens { get { return Get(""); } set { Set(value ?? ""); } }
        public int ZoneX { get { return Get(0); } set { Set(value); } }
        public int ZoneY { get { return Get(0); } set { Set(value); } }
        public int ZoneW { get { return Get(0); } set { Set(value); } }
        public int ZoneH { get { return Get(0); } set { Set(value); } }
        public string AppKey { get { return Get(""); } set { Set(value ?? ""); } }
        public bool OnlyForeground { get { return Get(false); } set { Set(value); } }
        public bool ReturnCursor { get { return Get(true); } set { Set(value); } }

        // Cómo
        public bool MoveCursor { get { return Get(true); } set { Set(value); } }
        public Pattern Pattern { get { return Get(Pattern.Sway); } set { Set(value); } }
        public int Size { get { return Get(120); } set { Set(Clamp(value, 10, 600)); } }
        public int Speed { get { return Get(200); } set { Set(Clamp(value, 50, 10000)); } } // píxeles por segundo
        public ClickKind Click { get { return Get(ClickKind.None); } set { Set(value); } }
        public bool Scroll { get { return Get(false); } set { Set(value); } }
        public int ScrollNotches { get { return Get(2); } set { Set(Clamp(value, 1, 20)); } }
        public bool PressKey { get { return Get(false); } set { Set(value); } }
        public int ActionVk { get { return Get(0x7E); } set { Set(Clamp(value, 1, 254)); } } // F15: ninguna app la usa

        // Cuándo
        public int Interval { get { return Get(30); } set { Set(Clamp(value, 1, 86400)); } }
        public bool RandomInterval { get { return Get(false); } set { Set(value); } }
        public int IntervalMax { get { return Get(60); } set { Set(Clamp(value, 1, 86400)); } }
        public bool YieldToUser { get { return Get(true); } set { Set(value); } }
        public int YieldSeconds { get { return Get(15); } set { Set(Clamp(value, 1, 86400)); } }
        public bool ScheduleOn { get { return Get(false); } set { Set(value); } }
        public int Days { get { return Get(0x3E); } set { Set(value & 0x7F); } } // bit = DayOfWeek; lunes a viernes
        public string From { get { return Get("09:00"); } set { SetTime(value); } }
        public string To { get { return Get("18:00"); } set { SetTime(value); } }
        public bool BreakOn { get { return Get(false); } set { Set(value); } }
        public string BreakFrom { get { return Get("14:00"); } set { SetTime(value); } }
        public string BreakTo { get { return Get("15:00"); } set { SetTime(value); } }
        public bool AutoStop { get { return Get(false); } set { Set(value); } }
        public int AutoStopMinutes { get { return Get(120); } set { Set(Clamp(value, 1, 10080)); } }
        public bool SkipOnBattery { get { return Get(false); } set { Set(value); } }

        // Ajustes
        public ThemeKind Theme { get { return Get(ThemeKind.System); } set { Set(value); } }
        public string Accent { get { return Get("Boya"); } set { Set(value ?? "Boya"); } }
        public bool KeepAwake { get { return Get(true); } set { Set(value); } }
        public bool StartWithWindows { get { return Get(false); } set { Set(value); } }
        public bool StartRunning { get { return Get(false); } set { Set(value); } }
        public bool CloseToTray { get { return Get(true); } set { Set(value); } }
        public bool AlwaysOnTop { get { return Get(false); } set { Set(value); } }
        public bool TrayHintShown { get { return Get(false); } set { Set(value); } }
        public int HotkeyMods { get { return Get(3); } set { Set(value & 0xF); } } // Ctrl + Alt
        public int HotkeyVk { get { return Get(0x56); } set { Set(Clamp(value, 1, 254)); } } // V

        void SetTime(string value, [CallerMemberName] string name = null)
        {
            DateTime t;
            if (DateTime.TryParseExact((value ?? "").Trim(), new[] { "H:mm", "H.mm", "HHmm", "%H" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                Set(t.ToString("HH:mm", CultureInfo.InvariantCulture), name);
        }

        public bool InSchedule(DateTime now)
        {
            if (!ScheduleOn) return true;
            TimeSpan from = TimeSpan.Parse(From), to = TimeSpan.Parse(To), t = now.TimeOfDay;
            // Un horario nocturno (22:00 a 06:00) pertenece al día en que empezó.
            var day = from > to && t < to ? now.AddDays(-1).DayOfWeek : now.DayOfWeek;
            if ((Days & (1 << (int)day)) == 0 || !Within(t, from, to)) return false;
            return !BreakOn || BreakFrom == BreakTo || !Within(t, TimeSpan.Parse(BreakFrom), TimeSpan.Parse(BreakTo));
        }

        static bool Within(TimeSpan t, TimeSpan from, TimeSpan to)
        {
            if (from == to) return true;
            return from < to ? t >= from && t < to : t >= from || t < to;
        }

        public void Reset()
        {
            var names = values.Keys.Where(k => k != "TrayHintShown").ToList();
            foreach (var n in names) values.Remove(n);
            foreach (var n in names)
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(n));
        }

        static readonly string File_ = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vaiven", "ajustes.xml");

        public static Settings Load()
        {
            try
            {
                using (var f = File.OpenRead(File_))
                    return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(f);
            }
            catch (Exception e)
            {
                if (e is InvalidOperationException) // archivo dañado: se conserva una copia y se empieza de cero
                    try { File.Copy(File_, File_ + ".roto", true); } catch (IOException) { }
                return new Settings();
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File_));
                var temp = File_ + ".tmp";
                using (var f = File.Create(temp)) new XmlSerializer(typeof(Settings)).Serialize(f, this);
                if (File.Exists(File_)) File.Replace(temp, File_, null); else File.Move(temp, File_);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
