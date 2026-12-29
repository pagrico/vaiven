using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Vaiven
{
    /// <summary>Un recorrido en píxeles que se puede consultar por la distancia ya andada: así la velocidad es la real en cada tramo.</summary>
    public class Route
    {
        public readonly List<PointF> Points;
        readonly double[] walked;
        public double Length { get { return walked[walked.Length - 1]; } }

        public Route(List<PointF> points)
        {
            Points = points;
            walked = new double[points.Count];
            for (int i = 1; i < points.Count; i++)
            {
                double dx = points[i].X - points[i - 1].X, dy = points[i].Y - points[i - 1].Y;
                walked[i] = walked[i - 1] + Math.Sqrt(dx * dx + dy * dy);
            }
        }

        public PointF At(double distance)
        {
            int i = Array.BinarySearch(walked, distance);
            if (i >= 0) return Points[i];
            i = ~i;
            if (i == 0) return Points[0];
            if (i >= walked.Length) return Points[walked.Length - 1];
            double k = (distance - walked[i - 1]) / (walked[i] - walked[i - 1]);
            PointF a = Points[i - 1], b = Points[i];
            return new PointF((float)(a.X + (b.X - a.X) * k), (float)(a.Y + (b.Y - a.Y) * k));
        }
    }

    /// <summary>Un recorrido dibujado por el usuario. Los puntos van de 0 a 1.</summary>
    public class DrawnPath
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Points { get; set; }
        public string Original { get; set; }
        public int Curve { get; set; } // 0 recto, 100 muy curvo
        public bool Closed { get; set; }

        public static DrawnPath New(string name, string points, int curve, bool closed)
        {
            return new DrawnPath { Id = Guid.NewGuid().ToString("N"), Name = name, Points = points, Original = points, Curve = curve, Closed = closed };
        }

        public static List<DrawnPath> Defaults()
        {
            return new List<DrawnPath>
            {
                New("Estrella", "0.5,0.05 0.61,0.38 0.95,0.38 0.68,0.59 0.78,0.92 0.5,0.72 0.22,0.92 0.32,0.59 0.05,0.38 0.39,0.38", 0, true),
                New("Montañas", "0.05,0.8 0.25,0.3 0.4,0.6 0.6,0.15 0.78,0.55 0.95,0.8", 0, true),
                New("Ola", "0.05,0.6 0.2,0.35 0.35,0.6 0.5,0.8 0.65,0.6 0.8,0.35 0.95,0.6", 100, false),
            };
        }

        public static List<PointF> Read(string text)
        {
            var list = new List<PointF>();
            foreach (var pair in (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var xy = pair.Split(',');
                float x, y;
                if (xy.Length == 2 && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y) && x >= 0 && x <= 1 && y >= 0 && y <= 1)
                    list.Add(new PointF(x, y));
            }
            return list;
        }

        public static string Write(IEnumerable<PointF> points)
        {
            return string.Join(" ", points.Select(p => p.X.ToString("0.###", CultureInfo.InvariantCulture) + "," + p.Y.ToString("0.###", CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Todas las figuras. La vista previa y el motor usan las mismas.</summary>
    public static class Paths
    {
        const int Steps = 180;

        /// <summary>La figura, del tamaño pedido y entera dentro de la zona. Empieza en start si ahí cabe; si no, se desplaza lo justo.</summary>
        public static Route Build(Pattern pattern, PointF start, int size, RectangleF zone, Random random, DrawnPath drawn = null)
        {
            if (pattern == Pattern.Subtle) // un píxel, hacia donde haya sitio
            {
                var s = Clamp(start.X, start.Y, zone);
                return new Route(new List<PointF> { s, Clamp(s.X + (s.X + 2 <= zone.Right ? 1 : -1), s.Y, zone), s });
            }
            var shape = Shape(pattern, random, drawn);
            float x0 = shape.Min(p => p.X), x1 = shape.Max(p => p.X), y0 = shape.Min(p => p.Y), y1 = shape.Max(p => p.Y);
            double k = size / (double)Math.Max(1e-6f, Math.Max(x1 - x0, y1 - y0));
            k = Math.Min(k, Math.Min((zone.Width - 1) / Math.Max(1e-6, x1 - x0), (zone.Height - 1) / Math.Max(1e-6, y1 - y0)));
            double ox = start.X - shape[0].X * k, oy = start.Y - shape[0].Y * k;
            ox += Fit(ox + x0 * k, ox + x1 * k, zone.Left, zone.Right - 1);
            oy += Fit(oy + y0 * k, oy + y1 * k, zone.Top, zone.Bottom - 1);
            return new Route(shape.Select(p => Clamp(ox + p.X * k, oy + p.Y * k, zone)).ToList());
        }

        static double Fit(double low, double high, double min, double max) { return low < min ? min - low : high > max ? max - high : 0; }

        static List<PointF> Shape(Pattern pattern, Random random, DrawnPath drawn)
        {
            const float h = 0.8660254f;
            switch (pattern)
            {
                case Pattern.Circle: return Plot(a => Math.Sin(a), a => 1 - Math.Cos(a));
                case Pattern.Ellipse: return Plot(a => Math.Sin(a), a => 0.5 * (1 - Math.Cos(a)));
                case Pattern.Infinity: return Plot(a => Math.Sin(a), a => 0.5 * Math.Sin(2 * a));
                case Pattern.Arc: return Plot(a => -Math.Cos((1 - Math.Cos(a)) * Math.PI / 2), a => -Math.Sin((1 - Math.Cos(a)) * Math.PI / 2));
                case Pattern.Spiral: return Plot(a => Turn(a) * Math.Cos(Turn(a) * 5 * Math.PI), a => Turn(a) * Math.Sin(Turn(a) * 5 * Math.PI));
                case Pattern.Square: return Dots(0, 0, 1, 0, 1, 1, 0, 1, 0, 0);
                case Pattern.Triangle: return Dots(0, 0, 0.5f, h, -0.5f, h, 0, 0);
                case Pattern.Zigzag: return Dots(0, 0, .125f, -.3f, .25f, 0, .375f, -.3f, .5f, 0, .625f, -.3f, .75f, 0, .875f, -.3f, 1, 0, 0, 0);
                case Pattern.Natural:
                    double angle = random.NextDouble() * 2 * Math.PI, dx = Math.Cos(angle), dy = Math.Sin(angle);
                    double b1 = (random.NextDouble() - 0.5) * 0.8, b2 = (random.NextDouble() - 0.5) * 0.8;
                    return Enumerable.Range(0, Steps + 1).Select(i =>
                    {
                        double t = (double)i / Steps, u = 1 - t, c1 = 3 * u * u * t, c2 = 3 * u * t * t, c3 = t * t * t;
                        return new PointF((float)(c1 * (dx * 0.3 - dy * b1) + c2 * (dx * 0.7 - dy * b2) + c3 * dx),
                            (float)(c1 * (dy * 0.3 + dx * b1) + c2 * (dy * 0.7 + dx * b2) + c3 * dy));
                    }).ToList();
                case Pattern.Wander:
                    var stops = new List<PointF> { new PointF(0, 0) };
                    double turn = random.NextDouble() * 2 * Math.PI;
                    for (int i = 0; i < 6; i++) // cada parada, hacia otro lado: así no se amontonan
                    {
                        turn += 1.9 + random.NextDouble();
                        double far = 0.25 + 0.25 * random.NextDouble();
                        stops.Add(new PointF((float)(Math.Cos(turn) * far), (float)(Math.Sin(turn) * far)));
                    }
                    return Curve(stops, 100, true);
                case Pattern.Custom:
                    var points = drawn == null ? new List<PointF>() : DrawnPath.Read(drawn.Points);
                    if (points.Distinct().Count() > 1) return Curve(points, drawn.Curve, drawn.Closed);
                    break;
            }
            return Plot(a => Math.Sin(a), a => 0); // vaivén
        }

        static double Turn(double a) { return (1 - Math.Cos(a)) / 2; }

        static List<PointF> Plot(Func<double, double> x, Func<double, double> y)
        {
            return Enumerable.Range(0, Steps + 1).Select(i => i * 2 * Math.PI / Steps).Select(a => new PointF((float)x(a), (float)y(a))).ToList();
        }

        static List<PointF> Dots(params float[] xy)
        {
            return Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[i * 2], xy[i * 2 + 1])).ToList();
        }

        /// <summary>Pasa por todos los puntos. La curvatura va de 0 (recto) a 100.</summary>
        public static List<PointF> Curve(List<PointF> p, int curve, bool closed)
        {
            int n = p.Count, spans = closed ? n : n - 1;
            var result = new List<PointF> { p[0] };
            Func<int, PointF> at = i => closed ? p[(i + n) % n] : p[Math.Max(0, Math.Min(n - 1, i))];
            for (int i = 0; i < spans; i++)
            {
                PointF a = at(i - 1), b = at(i), c = at(i + 1), d = at(i + 2);
                float m = curve / 200f;
                for (int j = curve == 0 ? 20 : 1; j <= 20; j++)
                {
                    float t = j / 20f, t2 = t * t, t3 = t2 * t, h1 = 2 * t3 - 3 * t2 + 1, h2 = t3 - 2 * t2 + t, h3 = 3 * t2 - 2 * t3, h4 = t3 - t2;
                    result.Add(new PointF(h1 * b.X + h2 * m * (c.X - a.X) + h3 * c.X + h4 * m * (d.X - b.X),
                        h1 * b.Y + h2 * m * (c.Y - a.Y) + h3 * c.Y + h4 * m * (d.Y - b.Y)));
                }
            }
            return result;
        }

        public static Route Line(PointF a, PointF b) { return new Route(new List<PointF> { a, b }); }

        /// <summary>Milisegundos a esa velocidad media, en píxeles por segundo.</summary>
        public static int Time(double length, int speed) { return Math.Max(100, (int)(length * 1000 / speed)); } // con menos, la figura no llega a dibujarse

        /// <summary>Parte andada (0 a 1) en el instante t, acelerando durante a y frenando durante d. La velocidad media no cambia.</summary>
        public static double Ease(double t, double a, double d)
        {
            if (a + d > 1) { double sum = a + d; a /= sum; d /= sum; }
            double top = 1 / (1 - a / 2 - d / 2);
            if (t < a) return top * t * t / (2 * a);
            if (t <= 1 - d) return top * (t - a / 2);
            return 1 - top * (1 - t) * (1 - t) / (2 * d);
        }

        public static double Ease(double t, Settings s)
        {
            switch (s.Accel)
            {
                case AccelKind.Constant: return t;
                case AccelKind.Progressive: return Ease(t, 0.8, 0);
                case AccelKind.Custom: return Ease(t, s.AccelIn / 100.0, s.AccelOut / 100.0);
                default: return Ease(t, 0.3, 0.3);
            }
        }

        static PointF Clamp(double x, double y, RectangleF z)
        {
            return new PointF((float)Math.Max(z.Left, Math.Min(z.Right - 1, x)), (float)Math.Max(z.Top, Math.Min(z.Bottom - 1, y)));
        }
    }
}
