using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Vaiven
{
    /// <summary>Colores de la interfaz. Todos los controles los toman como recursos, así que cambian al momento.</summary>
    static class Theme
    {
        static readonly string[] Names = { "Stage", "Panel", "Raised", "Line", "Text", "Muted" };
        static readonly string[,] Dark =
        {
            { "#0B161A", "#111F24", "#182B31", "#2A434B", "#EAF2EF", "#93ADB2" }, // Mar
            { "#121315", "#1A1C1F", "#24272B", "#3A3E44", "#F0F1F2", "#A4A9B0" }, // Grafito
            { "#000000", "#07090D", "#11151C", "#262D39", "#EDF1F7", "#98A3B5" }, // Medianoche
        };
        static readonly string[,] Light =
        {
            { "#DCE7E4", "#F1F6F5", "#FFFFFF", "#C9D7D4", "#10262C", "#4C666C" },
            { "#E3E4E6", "#F4F5F6", "#FFFFFF", "#D0D3D7", "#1A1C1F", "#5A6068" },
            { "#DAE1EC", "#F0F3F9", "#FFFFFF", "#C6CFDE", "#0E1626", "#4D5A73" },
        };
        public static readonly string[,] Accents =
        {
            { "Boya", "#FF7A3D" }, { "Faro", "#F5B82E" }, { "Alga", "#4FC586" }, { "Laguna", "#38B6D8" }, { "Coral", "#F77F9B" },
        };

        public static bool IsLight(Prefs p)
        {
            if (p.Theme != ThemeKind.System) return p.Theme == ThemeKind.Light;
            return !0.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1));
        }

        public static void Apply(Prefs p)
        {
            var r = Application.Current.Resources;
            if (SystemParameters.HighContrast)
            {
                r["Stage"] = r["Panel"] = r["Raised"] = SystemColors.WindowBrush;
                r["Line"] = r["Text"] = r["Muted"] = SystemColors.WindowTextBrush;
                r["Accent"] = r["Ink"] = r["Good"] = r["Warn"] = r["Bad"] = SystemColors.HighlightBrush;
                r["OnAccent"] = SystemColors.HighlightTextBrush;
                r["Soft"] = SystemColors.ControlBrush;
                return;
            }
            bool light = IsLight(p);
            var palette = light ? Light : Dark;
            for (int i = 0; i < Names.Length; i++) r[Names[i]] = Solid(Parse(palette[(int)p.Tone, i]));
            var accent = Parse(Accents[0, 1]);
            for (int i = 0; i < Accents.GetLength(0); i++) if (Accents[i, 0] == p.Accent) accent = Parse(Accents[i, 1]);
            r["Accent"] = Solid(accent);
            // Sobre blanco, estos tonos no se leen en letra ni en líneas finas: ahí van más oscuros.
            r["Ink"] = Solid(light ? Scale(accent, 0.62) : accent);
            r["Soft"] = Solid(Color.FromArgb(light ? (byte)52 : (byte)38, accent.R, accent.G, accent.B));
            r["OnAccent"] = Solid(Parse("#14100C"));
            r["Good"] = Solid(Parse(light ? "#1E7F4C" : "#5FD398"));
            r["Warn"] = Solid(Parse(light ? "#94610A" : "#F2BE55"));
            r["Bad"] = Solid(Parse(light ? "#B3312F" : "#FF8A80"));
        }

        /// <summary>Fondo, panel, tarjeta, línea, texto y texto secundario del tono elegido.</summary>
        public static Brush[] Palette(bool light)
        {
            var result = new Brush[Names.Length];
            for (int i = 0; i < Names.Length; i++) result[i] = Solid(Parse((light ? Light : Dark)[(int)Store.Prefs.Tone, i]));
            return result;
        }

        static Color Scale(Color c, double k) { return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k)); }
        public static Color Parse(string color) { return (Color)ColorConverter.ConvertFromString(color); }

        public static Brush Solid(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>El color de cada estado, como nombre de recurso.</summary>
        public static string Of(State s)
        {
            switch (s)
            {
                case State.Running: case State.Moving: return "Accent";
                case State.Error: return "Bad";
                case State.Ready: return "Muted";
                default: return "Warn";
            }
        }

        public static string Name(State s)
        {
            switch (s)
            {
                case State.Running: return "En marcha";
                case State.Moving: return "Moviendo";
                case State.Yielding: return "Te cede el ratón";
                case State.Paused: return "En pausa";
                case State.OffSchedule: return "Fuera de horario";
                case State.Power: return "Esperando corriente";
                case State.Waiting: return "En espera";
                case State.Error: return "Error";
                default: return "Listo";
            }
        }
    }
}
