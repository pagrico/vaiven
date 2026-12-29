using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace Vaiven
{
    public class Profile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Settings Settings { get; set; }
    }

    public class DayStat
    {
        public string Day { get; set; } // aaaa-mm-dd
        public double Active { get; set; }
        public double Paused { get; set; }
        public int Moves { get; set; }
        public int Sessions { get; set; }
    }

    [XmlRoot("Vaiven")]
    public class StoreFile
    {
        public Prefs Prefs { get; set; }
        public List<Profile> Profiles { get; set; }
        public List<DrawnPath> Paths { get; set; }
        public List<DayStat> Days { get; set; }
    }

    /// <summary>Todo lo que se guarda en disco. Live es la configuración en uso; los perfiles son copias con nombre.</summary>
    public static class Store
    {
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vaiven");
        /// <summary>Con --datos: una copia aparte que no toca el inicio de Windows.</summary>
        public static bool Isolated;

        public static readonly Prefs Prefs = new Prefs();
        public static readonly Settings Live = new Settings();
        public static readonly ObservableCollection<Profile> Profiles = new ObservableCollection<Profile>();
        public static readonly ObservableCollection<DrawnPath> Paths = new ObservableCollection<DrawnPath>();
        public static List<DayStat> Days = new List<DayStat>();
        /// <summary>Qué ha pasado al leer los datos, si hay algo que contar.</summary>
        public static string Problem;
        public static event Action ProfileChanged;
        static bool blocked;

        static string FilePath { get { return Path.Combine(Folder, "vaiven.xml"); } }
        static readonly XmlSerializer Format = new XmlSerializer(typeof(StoreFile));

        public static Profile Active { get { return Profiles.FirstOrDefault(p => p.Id == Prefs.Profile) ?? Profiles[0]; } }

        public static DrawnPath PathOf(Settings s) { return Paths.FirstOrDefault(p => p.Id == s.PathId) ?? Paths.FirstOrDefault(); }

        public static DayStat Today
        {
            get
            {
                string day = DateTime.Today.ToString("yyyy-MM-dd");
                var last = Days.LastOrDefault();
                if (last == null || last.Day != day)
                {
                    last = new DayStat { Day = day };
                    Days.Add(last);
                    if (Days.Count > 730) Days.RemoveAt(0);
                }
                return last;
            }
        }

        public static void Load()
        {
            StoreFile file = null;
            blocked = false;
            Problem = null;
            if (File.Exists(FilePath))
            {
                try { file = Read(FilePath); }
                catch (Exception e)
                {
                    if (!(e is InvalidOperationException || e is XmlException || e is IOException || e is UnauthorizedAccessException)) throw;
                    Problem = "No se han podido leer tus ajustes y se ha empezado de cero.";
                    try { File.Copy(FilePath, FilePath + ".roto", true); Problem += " Hay una copia en " + FilePath + ".roto."; }
                    catch (Exception x)
                    {
                        if (!(x is IOException || x is UnauthorizedAccessException)) throw;
                        blocked = true; // otro programa lo tiene abierto: puede estar bien, así que no se pisa
                        Problem = "Otro programa tiene abiertos tus ajustes. Cierra Vaivén y vuelve a abrirlo; hasta entonces no se guarda nada.";
                    }
                }
            }
            else file = Legacy(Path.Combine(Folder, "ajustes.xml"));
            Use(file ?? new StoreFile());
        }

        static void Use(StoreFile file)
        {
            if (file.Prefs != null) Prefs.CopyFrom(file.Prefs);
            Profiles.Clear();
            foreach (var p in Valid(file)) Profiles.Add(p);
            if (Profiles.Count == 0) Profiles.Add(new Profile { Id = NewId(), Name = "Principal", Settings = new Settings() });
            Paths.Clear();
            foreach (var p in file.Paths ?? DrawnPath.Defaults()) if (p.Id != null) Paths.Add(p);
            Days = file.Days ?? new List<DayStat>();
            var first = Profiles.FirstOrDefault(p => p.Id == Prefs.DefaultProfile) ?? Active;
            Prefs.Profile = first.Id;
            Live.CopyFrom(first.Settings);
        }

        static IEnumerable<Profile> Valid(StoreFile file) { return (file.Profiles ?? new List<Profile>()).Where(p => p.Id != null && p.Settings != null); }

        static StoreFile Read(string path)
        {
            // Un perfil puede venir de otra persona: sin DTD ni referencias externas.
            using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                return (StoreFile)Format.Deserialize(reader);
        }

        /// <summary>Los ajustes de Vaivén 1.x. El archivo antiguo se queda como estaba, por si se vuelve atrás.</summary>
        public static StoreFile Legacy(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var root = XDocument.Load(path).Root;
                Func<string, string> text = name => { var e = root.Element(name); return e == null ? "" : e.Value; };
                Func<string, bool> on = name => text(name) == "true";
                Func<string, int> number = name => { int n; return int.TryParse(text(name), out n) ? n : 0; };

                var s = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(root.CreateReader());
                if (number("ZoneW") > 0) s.Zones = text("ZoneX") + "," + text("ZoneY") + "," + text("ZoneW") + "," + text("ZoneH");
                if (on("RandomInterval")) s.IntervalKind = IntervalKind.Range;
                if (number("ActionVk") > 0) s.ActionKey = number("ActionVk");
                if (text("KeepAwake") == "false") s.Awake = AwakeKind.No;
                if (on("AutoStop")) { s.StopAfterOn = true; s.StopAfter = number("AutoStopMinutes") * 60; }
                if (text("Days") != "") s.Week = LegacyWeek(number("Days"), text("From"), text("To"), on("BreakOn"), text("BreakFrom"), text("BreakTo"));

                var prefs = (Prefs)new XmlSerializer(typeof(Prefs), new XmlRootAttribute("Settings")).Deserialize(root.CreateReader());
                if (number("HotkeyVk") > 0) prefs.KeyToggle = number("HotkeyMods") << 8 | number("HotkeyVk");
                prefs.Welcomed = true;
                return new StoreFile { Prefs = prefs, Profiles = new List<Profile> { new Profile { Id = NewId(), Name = "Principal", Settings = s } } };
            }
            catch (Exception e)
            {
                if (!(e is InvalidOperationException || e is XmlException || e is IOException || e is UnauthorizedAccessException)) throw;
                Problem = "No se han podido traer los ajustes de la versión anterior.";
                return null;
            }
        }

        public static string LegacyWeek(int days, string from, string to, bool hasBreak, string breakFrom, string breakTo)
        {
            int a = Math.Max(0, Week.Minutes(from)), b = Math.Max(0, Week.Minutes(to)), x = Week.Minutes(breakFrom), y = Week.Minutes(breakTo);
            if (b <= a) b += 1440;
            if (x < a) x += 1440;
            if (y < x) y += 1440;
            var list = new List<Period>();
            for (int d = 0; d < 7; d++)
            {
                if ((days & 1 << d) == 0) continue;
                if (hasBreak && x != y && x < b)
                {
                    if (x > a) list.Add(new Period { Day = d, From = a, To = x });
                    if (y < b) list.Add(y < 1440 ? new Period { Day = d, From = y, To = b } : new Period { Day = (d + 1) % 7, From = y - 1440, To = b - 1440 });
                }
                else list.Add(new Period { Day = d, From = a, To = b });
            }
            return Week.Format(list);
        }

        /// <summary>Devuelve null si ha ido bien, o qué ha fallado.</summary>
        public static string Save()
        {
            if (blocked) return "Otro programa los tenía abiertos al empezar.";
            Active.Settings.CopyFrom(Live);
            return Write(FilePath, new StoreFile { Prefs = Prefs, Profiles = Profiles.ToList(), Paths = Paths.ToList(), Days = Days });
        }

        static string Write(string path, StoreFile content)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temp = path + ".tmp";
                using (var f = File.Create(temp)) Format.Serialize(f, content);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                return null;
            }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
        }

        // ---------- Perfiles ----------

        /// <summary>Como recién instalado. El historial tiene su propio botón.</summary>
        public static void Wipe()
        {
            Prefs.Reset();
            Profiles.Clear();
            Use(new StoreFile());
            Notify();
        }

        static string NewId() { return Guid.NewGuid().ToString("N"); }

        public static void Switch(Profile profile)
        {
            if (profile == Active) return;
            Active.Settings.CopyFrom(Live);
            Prefs.Profile = profile.Id;
            Live.CopyFrom(profile.Settings);
            History.Add("Perfil", "Cambio al perfil «" + profile.Name + "».");
            Notify();
        }

        public static void Next() { Switch(Profiles[(Profiles.IndexOf(Active) + 1) % Profiles.Count]); }

        static void Notify() { if (ProfileChanged != null) ProfileChanged(); }

        static string Free(string name)
        {
            string result = name;
            for (int i = 2; Profiles.Any(p => string.Equals(p.Name, result, StringComparison.CurrentCultureIgnoreCase)); i++) result = name + " " + i;
            return result;
        }

        /// <summary>Sin origen, el perfil nace con los valores iniciales.</summary>
        public static Profile Add(string name, Settings from)
        {
            var p = new Profile { Id = NewId(), Name = Free(name), Settings = new Settings() };
            if (from != null) p.Settings.CopyFrom(from);
            Profiles.Add(p);
            History.Add("Perfil", "Perfil «" + p.Name + "» creado.");
            Notify();
            return p;
        }

        /// <summary>Devuelve null si se ha cambiado, o por qué no.</summary>
        public static string Rename(Profile p, string name)
        {
            name = (name ?? "").Trim();
            if (name == "") return "El perfil necesita un nombre.";
            if (name.Length > 40) return "El nombre no puede pasar de 40 letras.";
            if (Profiles.Any(o => o != p && string.Equals(o.Name, name, StringComparison.CurrentCultureIgnoreCase))) return "Ya hay un perfil con ese nombre.";
            p.Name = name;
            Notify();
            return null;
        }

        public static void Remove(Profile p)
        {
            if (Profiles.Count == 1) return;
            if (p == Active) Switch(Profiles.First(o => o != p));
            Profiles.Remove(p);
            if (Prefs.DefaultProfile == p.Id) Prefs.DefaultProfile = "";
            History.Add("Perfil", "Perfil «" + p.Name + "» eliminado.");
            Notify();
        }

        public static string Export(Profile p, string path)
        {
            if (p == Active) p.Settings.CopyFrom(Live);
            var drawn = p.Settings.Pattern == Pattern.Custom ? PathOf(p.Settings) : null;
            return Write(path, new StoreFile { Profiles = new List<Profile> { p }, Paths = drawn == null ? null : new List<DrawnPath> { drawn } });
        }

        /// <summary>Añade los perfiles del archivo. Nunca sustituye los que ya existen, y llegan sin clics ni teclas activados.</summary>
        public static string Import(string path, out Profile added)
        {
            added = null;
            StoreFile file;
            try { file = Read(path); }
            catch (Exception e)
            {
                if (e is InvalidOperationException || e is XmlException) return "Ese archivo no es un perfil de Vaivén.";
                if (e is IOException || e is UnauthorizedAccessException) return "No se ha podido leer el archivo.";
                throw;
            }
            foreach (var p in Valid(file))
            {
                foreach (var d in file.Paths ?? new List<DrawnPath>())
                    if (d.Id != null && Paths.All(o => o.Id != d.Id)) Paths.Add(d);
                p.Settings.Reset("Click", "Scroll", "PressKey");
                added = Add(string.IsNullOrWhiteSpace(p.Name) ? "Importado" : p.Name.Trim(), p.Settings);
            }
            return added == null ? "Ese archivo no contiene ningún perfil." : null;
        }
    }
}
