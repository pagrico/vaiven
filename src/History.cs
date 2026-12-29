using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Vaiven
{
    public class HistoryEntry
    {
        public DateTime Time { get; set; }
        public string Kind { get; set; }
        public string Text { get; set; }
        public string Hour { get { return Time.ToString("HH:mm:ss", Texts.Spanish); } }
        public string Day { get { return Time.ToString("dddd, d 'de' MMMM", Texts.Spanish); } }
    }

    /// <summary>Registro local, una línea por suceso: fecha, tipo y texto. Nunca guarda teclas ni títulos de ventana.</summary>
    public static class History
    {
        static string FilePath { get { return Path.Combine(Store.Folder, "historial.txt"); } }
        public static event Action Changed;

        public static void Add(string kind, string text)
        {
            if (!Store.Prefs.KeepHistory) return;
            try
            {
                Directory.CreateDirectory(Store.Folder);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > 1000000) // se queda con la mitad más reciente
                {
                    var lines = File.ReadAllLines(FilePath);
                    File.WriteAllLines(FilePath, lines.Skip(lines.Length / 2));
                }
                File.AppendAllText(FilePath, DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\t" + kind + "\t" + text.Replace('\t', ' ').Replace('\n', ' ').Replace("\r", "") + Environment.NewLine);
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            if (Changed != null) Changed();
        }

        /// <summary>Lo más reciente primero.</summary>
        public static List<HistoryEntry> Read(DateTime from, DateTime to)
        {
            var list = new List<HistoryEntry>();
            try
            {
                if (!File.Exists(FilePath)) return list;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var parts = line.Split('\t');
                    DateTime time;
                    if (parts.Length == 3 && DateTime.TryParseExact(parts[0], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out time) && time >= from && time < to)
                        list.Add(new HistoryEntry { Time = time, Kind = parts[1], Text = parts[2] });
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            list.Reverse();
            return list;
        }

        public static void Clear()
        {
            File.Delete(FilePath);
            if (Changed != null) Changed();
        }
    }
}
