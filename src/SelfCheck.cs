using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace Vaiven
{
    /// <summary>Vaiven.exe --comprobar: devuelve 0 si la lógica es correcta. Lo ejecutan GitHub antes de publicar y cada equipo antes de instalar.</summary>
    static class SelfCheck
    {
        public static int Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Vaiven-" + Guid.NewGuid().ToString("N"));
            Store.Folder = folder; // nunca los datos del usuario
            Store.Isolated = true;
            try
            {
                Directory.CreateDirectory(folder);
                Routes();
                Times();
                Schedules();
                Limits();
                Saving(folder);
                Updates();
                Installing();
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        static void That(bool ok, string what) { if (!ok) throw new Exception("Falla: " + what); }

        static void Routes()
        {
            var random = new Random(1);
            var star = DrawnPath.Defaults()[0];
            var open = new[] { Pattern.Natural };
            foreach (var zone in new[] { new RectangleF(-1920, 100, 300, 200), new RectangleF(0, -1080, 1920, 1080), new RectangleF(50, 50, 12, 9) })
                foreach (Pattern p in Enum.GetValues(typeof(Pattern)))
                    foreach (var start in new[] { zone.Location, new PointF(zone.Right - 1, zone.Bottom - 1), new PointF(zone.X + zone.Width / 2, zone.Y + zone.Height / 2) })
                        foreach (int size in new[] { 10, 150, 600 })
                        {
                            var points = Paths.Build(p, start, size, zone, random, star).Points;
                            That(points.All(q => q.X >= zone.Left && q.X <= zone.Right - 1 && q.Y >= zone.Top && q.Y <= zone.Bottom - 1), p + " sale de la zona");
                            That(points.Any(q => Math.Abs(q.X - points[0].X) + Math.Abs(q.Y - points[0].Y) >= 0.99), p + " no se mueve");
                            if (!open.Contains(p)) That(Near(points[0], points.Last()), p + " no vuelve al inicio");
                            float w = points.Max(q => q.X) - points.Min(q => q.X), h = points.Max(q => q.Y) - points.Min(q => q.Y);
                            if (p != Pattern.Subtle && size < 200 && zone.Width > 1000) That(Math.Abs(Math.Max(w, h) - size) < 0.5, p + " no tiene la amplitud pedida");
                        }
            var middle = new PointF(960, -540);
            That(Near(Paths.Build(Pattern.Circle, middle, 200, new RectangleF(0, -1080, 1920, 1080), random).Points[0], middle), "con sitio, empieza en el cursor");

            var line = Paths.Line(new PointF(0, 0), new PointF(300, 400));
            That(Math.Abs(line.Length - 500) < 0.001 && Near(line.At(250), new PointF(150, 200)), "distancia andada");
            That(Paths.Time(500, 500) == 1000 && Paths.Time(500, 10000) == 100, "duración");
            foreach (var ease in new[] { new[] { 0.0, 0 }, new[] { 0.3, 0.3 }, new[] { 0.8, 0 }, new[] { 1.0, 1 }, new[] { 0.0, 1 } })
            {
                double last = 0;
                for (int i = 0; i <= 100; i++) { double at = Paths.Ease(i / 100.0, ease[0], ease[1]); That(at >= last - 1e-9 && at <= 1 + 1e-9, "aceleración"); last = at; }
                That(Paths.Ease(0, ease[0], ease[1]) == 0 && Math.Abs(last - 1) < 1e-9, "extremos de la aceleración");
            }
            That(DrawnPath.Write(DrawnPath.Read("0.5,0.25 2,0 x,1 1,1")) == "0.5,0.25 1,1", "puntos dibujados");
        }

        static bool Near(PointF a, PointF b) { return Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01; }

        static void Times()
        {
            var cases = new Dictionary<string, int> { { "90", 90 }, { "90 s", 90 }, { "5 min", 300 }, { "1 h 30 min", 5400 }, { "1:30", 90 }, { "2h", 7200 }, { "1,5 min", 90 }, { "", -1 }, { "hola", -1 }, { "-5", -1 } };
            foreach (var c in cases) That(Texts.Seconds(c.Key) == c.Value, "duración «" + c.Key + "»");
            foreach (int s in new[] { 1, 59, 60, 61, 300, 3600, 5400, 3661, 86400 }) That(Texts.Seconds((string)new Duration().Convert(s, null, null, null)) == s, "ida y vuelta de " + s + " s");
            That(Texts.Long(272) == "4 minutos y 32 segundos" && Texts.Countdown(272) == "04:32" && Texts.Each(60) == "minuto" && Texts.Each(90) == "1 minuto y 30 segundos", "cuenta atrás");
            That(Week.Minutes("9") == 540 && Week.Minutes("9.30") == 570 && Week.Minutes("99:99") == -1 && Week.Clock(1440) == "24:00", "horas");
        }

        static void Schedules()
        {
            var monday = new DateTime(2026, 12, 21);
            string week = "1=540-840,900-1080;5=1320-1800";
            That(Week.Format(Week.Parse(week)) == week, "horario de ida y vuelta");
            That(Week.Contains(week, monday.AddHours(9)) && !Week.Contains(week, monday.AddHours(14.5)) && !Week.Contains(week, monday.AddHours(18)), "periodos del lunes");
            That(Week.Contains(week, monday.AddDays(5).AddHours(3)) && !Week.Contains(week, monday.AddDays(5).AddHours(6)), "madrugada del sábado, turno del viernes");
            That(Week.Next(week, monday.AddHours(14.5)) == monday.AddHours(15), "siguiente periodo");
            That(Week.Next(week, monday.AddDays(5).AddHours(10)) == monday.AddDays(7).AddHours(9), "siguiente semana");
            That(Week.Next("", monday) == null, "horario vacío");
            That(Week.Format(new[] { new Period { Day = 1, From = 60, To = 120 }, new Period { Day = 1, From = 100, To = 200 } }) == "1=60-200", "periodos que se pisan");
            That(Week.Contains("6=1320-1800", new DateTime(2026, 12, 27, 3, 0, 0)), "del sábado al domingo");
            That(Store.LegacyWeek(0x3E, "09:00", "18:00", true, "14:00", "15:00") == "1=540-840,900-1080;2=540-840,900-1080;3=540-840,900-1080;4=540-840,900-1080;5=540-840,900-1080", "horario de la versión 1");
        }

        static void Limits()
        {
            int min, max;
            var s = new Settings { Interval = -5, StopAt = "99:99" };
            That(s.Interval == 1 && s.StopAt == "18:00", "valores imposibles");
            s.Interval = 300; s.IntervalMargin = 30; s.IntervalKind = IntervalKind.Margin;
            s.Range(out min, out max);
            That(min == 270 && max == 330, "margen");
            s.IntervalKind = IntervalKind.Range; s.IntervalMax = 60;
            s.Range(out min, out max);
            That(min == 60 && max == 300, "tiempos al revés");
            That(s.Click == ClickKind.None && !s.Scroll && !s.PressKey, "las acciones nacen apagadas");
            That(Places.Format(Places.Rects("-1920,0,300,200|0,0,0,5|mal")) == "-1920,0,300,200", "zonas");
            That(Places.Flip("a|b", "a") == "b" && Places.Flip("", "a") == "a", "listas");
        }

        static void Saving(string folder)
        {
            File.WriteAllText(Path.Combine(folder, "ajustes.xml"), "<?xml version=\"1.0\"?><Settings><Place>App</Place><ZoneX>-10</ZoneX><ZoneY>5</ZoneY><ZoneW>200</ZoneW><ZoneH>100</ZoneH><AppKey>mstsc</AppKey><Pattern>Circle</Pattern><Speed>2000</Speed>"
                + "<Interval>120</Interval><RandomInterval>true</RandomInterval><IntervalMax>180</IntervalMax><AutoStop>true</AutoStop><AutoStopMinutes>90</AutoStopMinutes><Days>2</Days><From>09:00</From><To>18:00</To><BreakOn>false</BreakOn><BreakFrom>14:00</BreakFrom><BreakTo>15:00</BreakTo>"
                + "<ActionVk>126</ActionVk><KeepAwake>false</KeepAwake><Accent>Alga</Accent><StartWithWindows>true</StartWithWindows><HotkeyMods>3</HotkeyMods><HotkeyVk>87</HotkeyVk></Settings>", Encoding.UTF8);
            Store.Load();
            var s = Store.Live;
            That(s.Place == Place.App && s.AppKey == "mstsc" && s.Pattern == Pattern.Circle && s.Speed == 2000 && s.Zones == "-10,5,200,100", "traer los ajustes de la versión 1");
            That(s.IntervalKind == IntervalKind.Range && s.StopAfterOn && s.StopAfter == 5400 && s.Week == "1=540-1080" && s.Awake == AwakeKind.No, "traer la programación de la versión 1");
            That(Store.Prefs.Accent == "Alga" && Store.Prefs.StartWithWindows && Store.Prefs.KeyToggle == 0x357 && Store.Prefs.Welcomed, "traer las preferencias de la versión 1");

            var first = Store.Active;
            Store.Switch(Store.Add("Otro", null));
            That(Store.Live.Place == Place.Cursor && first.Settings.Place == Place.App, "los perfiles no se mezclan");
            Store.Live.Interval = 7;
            Store.Live.Click = ClickKind.Left;
            Store.Live.Pattern = Pattern.Custom;
            string file = Path.Combine(folder, "perfil.vaiven");
            That(Store.Export(Store.Active, file) == null, "exportar");
            Profile added;
            That(Store.Import(file, out added) == null && added.Name == "Otro 2" && added.Settings.Interval == 7 && added.Settings.Click == ClickKind.None, "importar, sin clics");
            File.WriteAllText(file, "esto no es un perfil");
            That(Store.Import(file, out added) != null && added == null, "rechazar un archivo cualquiera");
            That(Store.Rename(first, " otro ") != null && Store.Rename(first, "Trabajo") == null, "nombres repetidos");
            That(Store.Save() == null, "guardar");
            Store.Load();
            That(Store.Profiles.Count == 3 && Store.Active.Name == "Otro" && Store.Live.Interval == 7 && Store.Paths.Count == 3, "volver a leer");
            Store.Remove(Store.Active);
            That(Store.Profiles.Count == 2 && Store.Live.Interval == 120, "eliminar el perfil en uso");
            string saved = Path.Combine(folder, "vaiven.xml"), before = File.ReadAllText(saved);
            using (File.Open(saved, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Store.Load();
            That(Store.Save() != null && File.ReadAllText(saved) == before, "no pisar unos ajustes que estaban bloqueados");
            File.WriteAllText(saved, "<Vaiven><Prefs>");
            Store.Load();
            That(Store.Problem != null && File.Exists(Path.Combine(folder, "vaiven.xml.roto")), "conservar un archivo dañado");
        }

        static void Updates()
        {
            const string json = "{\"tag_name\":\"v2.10.0\",\"published_at\":\"2026-12-29T10:00:00Z\",\"body\":\"## Novedades\\r\\n- **Perfiles**\\r\\n\\r\\n**Full Changelog**: x\",\"assets\":[{\"name\":\"Vaiven.exe\",\"size\":1234,\"digest\":\"sha256:ab\"}],\"otra\":1}";
            var r = Updater.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)));
            That(r.Version > new Version(2, 9, 3) && r.Exe.Size == 1234 && r.Exe.Digest == "sha256:ab" && r.Date != null, "leer la versión de GitHub");
            That(r.Notes == "Novedades\n•  Perfiles", "novedades sin marcas");
            That(Updater.Parse("https://github.com/pagrico/vaiven/releases") == null, "dirección sin versión");
        }

        static void Installing()
        {
            That(Installer.IsSetup(@"C:\x\Vaiven-Instalador (1).exe") && !Installer.IsSetup(@"C:\Vaiven-Instalador\Vaiven.exe"), "reconocer el instalador");
            That(Installer.ExeOf("\"D:\\Mis cosas\\Vaiven.exe\" --inicio") == @"D:\Mis cosas\Vaiven.exe" && Installer.ExeOf(null) == null && Installer.ExeOf("x") == null, "leer el programa de inicio");
            That(Installer.FolderFor(@"D:\") == @"D:\Vaiven" && Installer.FolderFor(@" D:\vaiven\ ") == @"D:\vaiven" && Installer.FolderFor(@"D:\Apps") == @"D:\Apps\Vaiven", "carpeta propia");
            foreach (var bad in new[] { "", "Apps", "D:", @"\Apps", "D:\\a|b" }) That(Installer.FolderFor(bad) == null, "rechazar la carpeta " + bad);
        }
    }
}
