using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vaiven
{
    public class Check
    {
        public string Name { get; set; }
        public string Detail { get; set; }
        public bool Ok { get; set; }
    }

    /// <summary>Comprobaciones reales del equipo. El informe no incluye el usuario ni títulos de ventana.</summary>
    static class Diagnostics
    {
        public static List<Check> Run(Settings s, Dictionary<string, bool> hotkeys, string update, bool updateOk)
        {
            var list = new List<Check>();
            Action<string, bool, string> add = (name, ok, detail) => list.Add(new Check { Name = name, Ok = ok, Detail = detail });

            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var b = screens[i].Bounds;
                add("Pantalla " + (i + 1), true, b.Width + " × " + b.Height + " al " + Native.ScalePercent(b) + " %, " + (b.Height > b.Width ? "vertical" : "horizontal")
                    + ", en " + b.X + ", " + b.Y + (screens[i].Primary ? ", principal" : ""));
            }

            bool moves = Native.MoveTo(Native.Cursor());
            add("Mover el ratón", moves, "Windows " + (moves ? "acepta" : "rechaza") + " los movimientos de Vaivén.");

            string problem;
            var zones = Places.Find(s, out problem);
            add("Ubicación", problem == null, problem ?? Texts.Where(s) + ": " + (zones.Count == 1 ? "una zona disponible." : zones.Count + " zonas disponibles."));

            if (s.ScheduleOn) add("Horario", Week.Parse(s.Week).Count > 0, Week.Parse(s.Week).Count > 0 ? "Tiene periodos marcados." : "Está activado, pero no tiene ningún periodo: nunca trabajará.");
            if (s.Pattern == Pattern.Custom)
            {
                var path = Store.PathOf(s);
                bool ok = path != null && DrawnPath.Read(path.Points).Distinct().Count() > 1;
                add("Recorrido propio", ok, ok ? "«" + path.Name + "» se puede usar." : "Le faltan puntos: se usará el recorrido Vaivén.");
            }

            foreach (var key in hotkeys) add("Atajo: " + key.Key, key.Value, key.Value ? "Funciona." : "Otro programa ya lo usa. Cámbialo en Ajustes.");

            string saved = Store.Save();
            add("Guardar los ajustes", saved == null, saved ?? "Se guardan en la carpeta de datos de Vaivén.");
            if (Store.Problem != null) add("Leer los ajustes", false, Store.Problem);

            int line, percent;
            bool saver;
            Native.Power(out line, out percent, out saver);
            add("Alimentación", true, Power());

            add("Actualizaciones", updateOk, update);
            return list;
        }

        public static string Power()
        {
            int line, percent;
            bool saver;
            Native.Power(out line, out percent, out saver);
            string text = line == 0 ? "Con batería" : line == 1 ? "Conectado a la corriente" : "Windows no informa de la alimentación";
            if (percent <= 100 && line != 255) text += ", batería al " + percent + " %";
            return text + (saver ? ", ahorrando energía." : ".");
        }

        public static string Report(List<Check> checks)
        {
            var text = new StringBuilder();
            text.AppendLine("Informe técnico de Vaivén " + Updater.Current);
            text.AppendLine(DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            text.AppendLine("Windows compilación " + Registry.GetValue(key, "CurrentBuildNumber", "?") + ", .NET " + Environment.Version);
            text.AppendLine();
            foreach (var c in checks) text.AppendLine((c.Ok ? "[bien]  " : "[revisar] ") + c.Name + ": " + c.Detail);
            text.AppendLine();
            text.AppendLine("Errores recientes");
            var errors = History.Read(DateTime.Today.AddDays(-30), DateTime.MaxValue).Where(h => h.Kind == "Error").Take(30).ToList();
            foreach (var h in errors) text.AppendLine(h.Time.ToString("dd/MM/yyyy HH:mm:ss") + "  " + h.Text);
            if (errors.Count == 0) text.AppendLine("Ninguno en los últimos 30 días.");
            return text.ToString();
        }

        public static string Export(List<Check> checks, string path)
        {
            try { File.WriteAllText(path, Report(checks), Encoding.UTF8); return null; }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
        }
    }
}
