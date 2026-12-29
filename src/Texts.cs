using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Vaiven
{
    /// <summary>Cómo se cuentan las cosas al usuario. Aquí no se decide nada, solo se redacta.</summary>
    public static class Texts
    {
        public static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

        public static readonly string[,] Patterns =
        {
            { "Subtle", "Sutil", "Un píxel y vuelta. No se nota." }, { "Sway", "Vaivén", "Línea de ida y vuelta." },
            { "Circle", "Círculo", "Una vuelta completa." }, { "Infinity", "Infinito", "Un ocho tumbado." },
            { "Square", "Cuadrado", "Cuatro lados iguales." }, { "Natural", "Libre", "Una curva distinta cada vez." },
            { "Ellipse", "Elipse", "Un óvalo alargado." }, { "Triangle", "Triángulo", "Tres lados iguales." },
            { "Zigzag", "Zigzag", "Barre en dientes de sierra." }, { "Spiral", "Espiral", "Se abre y se recoge." },
            { "Arc", "Arco", "Medio círculo de ida y vuelta." }, { "Wander", "Paseo", "Vueltas al azar, siempre cerca." },
            { "Custom", "Propio", "El que dibujes tú." },
        };

        public static string PatternName(Pattern p)
        {
            for (int i = 0; i < Patterns.GetLength(0); i++) if (Patterns[i, 0] == p.ToString()) return Patterns[i, 1];
            return "";
        }

        /// <summary>«45 s», «5 min», «1 h 30 min».</summary>
        public static string Short(double seconds)
        {
            int s = (int)Math.Round(seconds), h = s / 3600, m = s % 3600 / 60;
            var parts = new List<string>();
            if (h > 0) parts.Add(h + " h");
            if (m > 0) parts.Add(m + " min");
            if (s % 60 > 0 && h == 0 || s == 0) parts.Add(s % 60 + " s");
            return string.Join(" ", parts);
        }

        /// <summary>Detrás de «cada»: «cada minuto», pero «cada 2 minutos».</summary>
        public static string Each(int seconds)
        {
            string text = Long(seconds);
            return seconds == 1 || seconds == 60 || seconds == 3600 ? text.Substring(2) : text;
        }

        /// <summary>«4 minutos y 32 segundos».</summary>
        public static string Long(int s)
        {
            var parts = new List<string>();
            Action<int, string> add = (n, unit) => { if (n > 0) parts.Add(n + " " + unit + (n == 1 ? "" : "s")); };
            add(s / 3600, "hora");
            add(s % 3600 / 60, "minuto");
            if (s < 3600) add(s % 60, "segundo");
            return parts.Count == 0 ? "un instante" : string.Join(" y ", parts);
        }

        /// <summary>Entiende «90», «90 s», «5 min», «1 h 30 min» y «1:30». Devuelve -1 si no es una duración.</summary>
        public static int Seconds(string text)
        {
            text = (text ?? "").Trim().ToLowerInvariant().Replace(',', '.');
            var clock = Regex.Match(text, @"^(\d{1,5}):([0-5]\d)$");
            if (clock.Success) return int.Parse(clock.Groups[1].Value) * 60 + int.Parse(clock.Groups[2].Value);
            var match = Regex.Match(text, @"^(?:(\d{1,7}(?:\.\d+)?)\s*(h|hora|horas|m|min|minuto|minutos|s|seg|segundo|segundos|)\s*)+$");
            if (!match.Success) return -1;
            double total = 0;
            for (int i = 0; i < match.Groups[1].Captures.Count; i++)
            {
                string unit = match.Groups[2].Captures[i].Value;
                total += double.Parse(match.Groups[1].Captures[i].Value, CultureInfo.InvariantCulture) * (unit.StartsWith("h") ? 3600 : unit.StartsWith("m") ? 60 : 1);
            }
            return (int)Math.Min(int.MaxValue / 2, Math.Round(total));
        }

        public static string Countdown(int s)
        {
            return s >= 3600 ? TimeSpan.FromSeconds(s).ToString(@"h\:mm\:ss") : TimeSpan.FromSeconds(s).ToString(@"mm\:ss");
        }

        public static string When(DateTime local)
        {
            string hour = local.ToString("HH:mm", Spanish);
            int days = (local.Date - DateTime.Today).Days;
            return days == 0 ? "hoy a las " + hour : days == 1 ? "mañana a las " + hour : days == -1 ? "ayer a las " + hour
                : local.ToString(Math.Abs(days) < 7 ? "dddd 'a las' HH:mm" : "d 'de' MMMM 'a las' HH:mm", Spanish);
        }

        public static string Ago(DateTime utc)
        {
            double s = (DateTime.UtcNow - utc).TotalSeconds;
            return s < 5 ? "ahora mismo" : "hace " + Short(s < 60 ? s : Math.Floor(s / 60) * 60);
        }

        public static string Where(Settings s)
        {
            switch (s.Place)
            {
                case Place.Screens:
                    int n = s.Screens.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Length;
                    return n == 0 ? "Sin pantalla elegida" : n == 1 ? "Una pantalla" : n + " pantallas";
                case Place.Zone:
                    int z = Places.Rects(s.Zones).Count;
                    return z == 0 ? "Sin zona dibujada" : z == 1 ? "Una zona dibujada" : z + " zonas dibujadas";
                case Place.App: return s.AppKey == "" ? "Sin aplicación elegida" : "Dentro de " + s.AppKey.Split('|').Last();
                default: return s.AroundCursor ? "Alrededor del cursor" : "Donde esté el cursor";
            }
        }

        public static string How(Settings s)
        {
            if (!s.MoveCursor) return "Sin mover el cursor";
            var path = s.Pattern == Pattern.Custom ? Store.PathOf(s) : null;
            return path != null ? path.Name : PatternName(s.Pattern);
        }

        public static string SpeedName(int speed)
        {
            switch (speed)
            {
                case 100: return "Lenta";
                case 200: return "Normal";
                case 600: return "Rápida";
                case 1500: return "Muy rápida";
                case 4000: return "Turbo";
                case 10000: return "Al instante";
                default: return speed.ToString("N0", Spanish) + " px/s";
            }
        }

        public static string Every(Settings s)
        {
            int min, max;
            s.Range(out min, out max);
            return min == max ? "Cada " + Short(min) : "Entre " + Short(min) + " y " + Short(max);
        }
    }
}
