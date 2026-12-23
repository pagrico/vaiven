using System;
using System.Drawing;
using System.Linq;

namespace Vaiven
{
    /// <summary>Vaiven.exe --comprobar: devuelve 0 si la lógica es correcta. Lo ejecuta GitHub antes de publicar.</summary>
    static class SelfCheck
    {
        public static int Run()
        {
            try { Check(); return 0; }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }

        static void That(bool ok, string what) { if (!ok) throw new Exception("Falla: " + what); }

        static void Check()
        {
            var random = new Random(1);
            var zone = new Rectangle(-1920, 100, 300, 200); // monitor a la izquierda del principal
            foreach (Pattern p in Enum.GetValues(typeof(Pattern)))
                foreach (var start in new[] { new Point(-1920, 100), new Point(-1621, 299), new Point(-1770, 200) })
                    foreach (int size in new[] { 10, 150, 600 })
                    {
                        var path = Paths.Build(p, start, size, zone, random);
                        That(path.All(zone.Contains), p + " sale de la zona");
                        That(path[0] == start, p + " no empieza en el cursor");
                        That(path.Any(x => x != start), p + " no se mueve");
                        if (p != Pattern.Natural) That(path.Last() == start, p + " no vuelve al inicio");
                    }

            var line = Paths.Line(new Point(0, 0), new Point(300, 400));
            That(Paths.Time(line, 500) >= 990 && Paths.Time(line, 500) <= 1020, "500 px a 500 px/s es 1 segundo");
            That(Paths.Time(line, 10000) == 100, "duración mínima");

            That(Updater.Parse("https://github.com/pagrico/vaiven/releases/tag/v1.10.0") > new Version(1, 9, 3), "1.10.0 es posterior a 1.9.3");
            That(Updater.Parse("https://github.com/pagrico/vaiven/releases") == null, "dirección sin versión");

            var s = new Settings { ScheduleOn = true, From = "09:00", To = "18:00", BreakOn = true };
            var monday = new DateTime(2026, 12, 21);
            That(s.InSchedule(monday.AddHours(9)), "lunes 9:00");
            That(!s.InSchedule(monday.AddHours(14.5)), "descanso");
            That(!s.InSchedule(monday.AddHours(18)), "lunes 18:00");
            That(!s.InSchedule(monday.AddDays(-1).AddHours(10)), "domingo");
            s.BreakOn = false; s.From = "22:00"; s.To = "6:00";
            That(s.To == "06:00", "formato de hora");
            That(s.InSchedule(monday.AddDays(5).AddHours(3)), "madrugada del sábado, turno del viernes");
            That(!s.InSchedule(monday.AddHours(3)), "madrugada del lunes, turno del domingo");
            s.From = "99:99";
            That(s.From == "22:00", "hora imposible");
            s.Interval = -5;
            That(s.Interval == 1, "intervalo mínimo");
        }
    }
}
