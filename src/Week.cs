using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Vaiven
{
    /// <summary>Un periodo de actividad. To pasa de 1440 cuando termina al día siguiente.</summary>
    public class Period { public int Day, From, To; }

    /// <summary>Horario semanal como texto: «día=desde-hasta,desde-hasta;día=…», en minutos y con el lunes como 1 y el domingo como 0.</summary>
    public static class Week
    {
        public const string Default = "1=540-1080;2=540-1080;3=540-1080;4=540-1080;5=540-1080";
        public static readonly int[] Days = { 1, 2, 3, 4, 5, 6, 0 };

        public static List<Period> Parse(string text)
        {
            var list = new List<Period>();
            foreach (var part in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                int day, from, to;
                if (pair.Length != 2 || !int.TryParse(pair[0], out day) || day < 0 || day > 6) continue;
                foreach (var span in pair[1].Split(','))
                {
                    var ends = span.Split('-');
                    if (ends.Length == 2 && int.TryParse(ends[0], out from) && int.TryParse(ends[1], out to)
                        && from >= 0 && from < 1440 && to > from && to <= from + 1440)
                        list.Add(new Period { Day = day, From = from, To = to });
                }
            }
            return list;
        }

        /// <summary>Une los periodos que se pisan y los deja en orden.</summary>
        public static string Format(IEnumerable<Period> periods)
        {
            var days = new List<string>();
            foreach (var group in periods.GroupBy(p => p.Day).OrderBy(g => g.Key))
            {
                var merged = new List<Period>();
                foreach (var p in group.OrderBy(p => p.From))
                {
                    var last = merged.LastOrDefault();
                    if (last != null && p.From <= last.To) last.To = Math.Min(last.From + 1440, Math.Max(last.To, p.To));
                    else merged.Add(new Period { Day = p.Day, From = p.From, To = p.To });
                }
                days.Add(group.Key + "=" + string.Join(",", merged.Select(p => p.From + "-" + p.To)));
            }
            return string.Join(";", days);
        }

        static int Start(Period p) { return p.Day * 1440 + p.From; }
        static double Now(DateTime t) { return (int)t.DayOfWeek * 1440 + t.TimeOfDay.TotalMinutes; }

        public static bool Contains(string week, DateTime time)
        {
            double now = Now(time);
            return Parse(week).Any(p => (now - Start(p) + 10080) % 10080 < p.To - p.From);
        }

        /// <summary>Cuándo empieza el siguiente periodo, o null si no hay ninguno.</summary>
        public static DateTime? Next(string week, DateTime time)
        {
            double now = Now(time);
            var waits = Parse(week).Select(p => (Start(p) - now + 10080) % 10080).ToList();
            return waits.Count == 0 ? (DateTime?)null : time.AddMinutes(waits.Min());
        }

        /// <summary>«9», «9:30», «9.30» o «0930» en minutos; -1 si no es una hora. «24:00» vale como final del día.</summary>
        public static int Minutes(string text)
        {
            DateTime t;
            text = (text ?? "").Trim();
            if (text == "24:00" || text == "24") return 1440;
            return DateTime.TryParseExact(text, new[] { "H:mm", "H.mm", "HHmm", "%H" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)
                ? (int)t.TimeOfDay.TotalMinutes : -1;
        }

        public static string Clock(int minutes)
        {
            if (minutes != 1440) minutes %= 1440;
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        public static string Name(int day) { return Texts.Spanish.DateTimeFormat.GetDayName((DayOfWeek)day); }
    }
}
