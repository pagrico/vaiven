using System;
using System.Collections.Generic;
using System.Drawing;

namespace Vaiven
{
    /// <summary>Recorridos en píxeles reales. La vista previa y el motor usan la misma función.</summary>
    public static class Paths
    {
        const int Steps = 120;

        public static List<Point> Build(Pattern pattern, Point start, int size, Rectangle zone, Random random)
        {
            if (pattern == Pattern.Natural) return Natural(start, size, zone, random);

            // Hacia el lado con sitio, para que la figura no se aplaste contra el borde.
            int sx = Side(start.X - zone.Left, zone.Right - 1 - start.X, size), sy = Side(start.Y - zone.Top, zone.Bottom - 1 - start.Y, size);
            var points = new List<Point>();
            if (pattern == Pattern.Subtle)
            {
                points.Add(start);
                points.Add(Clamp(start.X + (start.X + 1 < zone.Right ? 1 : -1), start.Y, zone));
                points.Add(start);
                return points;
            }
            for (int i = 0; i <= Steps; i++)
            {
                double t = (double)i / Steps, a = t * 2 * Math.PI, r = size / 2.0, x = 0, y = 0;
                switch (pattern)
                {
                    case Pattern.Sway: x = r * Math.Sin(a); break;
                    case Pattern.Circle: x = sx * r * Math.Sin(a); y = sy * r * (1 - Math.Cos(a)); break;
                    case Pattern.Infinity: x = r * Math.Sin(a); y = r / 2 * Math.Sin(2 * a); break;
                    case Pattern.Square:
                        double side = t * 4;
                        x = sx * size * (side < 1 ? side : side < 2 ? 1 : side < 3 ? 3 - side : 0);
                        y = sy * size * (side < 1 ? 0 : side < 2 ? side - 1 : side < 3 ? 1 : 4 - side);
                        break;
                }
                points.Add(Clamp(start.X + x, start.Y + y, zone));
            }
            return points;
        }

        static int Side(int before, int after, int size) { return after >= size || after >= before ? 1 : -1; }

        static List<Point> Natural(Point start, int size, Rectangle zone, Random random)
        {
            double angle = random.NextDouble() * 2 * Math.PI, distance = size * (0.4 + 0.6 * random.NextDouble());
            double dx = Math.Cos(angle) * distance, dy = Math.Sin(angle) * distance;
            // Rebota en los bordes en vez de quedarse pegado a ellos.
            if (start.X + dx < zone.Left || start.X + dx >= zone.Right) dx = -dx;
            if (start.Y + dy < zone.Top || start.Y + dy >= zone.Bottom) dy = -dy;
            double b1 = (random.NextDouble() - 0.5) * 0.8, b2 = (random.NextDouble() - 0.5) * 0.8;
            var points = new List<Point>();
            for (int i = 0; i <= Steps; i++)
            {
                double t = (double)i / Steps, u = 1 - t, c1 = 3 * u * u * t, c2 = 3 * u * t * t, c3 = t * t * t;
                points.Add(Clamp(
                    start.X + c1 * (dx * 0.3 - dy * b1) + c2 * (dx * 0.7 - dy * b2) + c3 * dx,
                    start.Y + c1 * (dy * 0.3 + dx * b1) + c2 * (dy * 0.7 + dx * b2) + c3 * dy, zone));
            }
            return points;
        }

        public static List<Point> Line(Point a, Point b)
        {
            var points = new List<Point>();
            for (int i = 0; i <= Steps; i++)
                points.Add(new Point(a.X + (b.X - a.X) * i / Steps, a.Y + (b.Y - a.Y) * i / Steps));
            return points;
        }

        /// <summary>Milisegundos que lleva el recorrido a esa velocidad media, en píxeles por segundo.</summary>
        public static int Time(List<Point> points, int speed)
        {
            double length = 0;
            for (int i = 1; i < points.Count; i++)
                length += Math.Sqrt(Math.Pow(points[i].X - points[i - 1].X, 2) + Math.Pow(points[i].Y - points[i - 1].Y, 2));
            return Math.Max(100, (int)(length * 1000 / speed)); // con menos, la figura no llega a dibujarse
        }

        public static double Ease(double t) { return t * t * (3 - 2 * t); }

        static Point Clamp(double x, double y, Rectangle z)
        {
            return new Point(
                Math.Max(z.Left, Math.Min(z.Right - 1, (int)Math.Round(x))),
                Math.Max(z.Top, Math.Min(z.Bottom - 1, (int)Math.Round(y))));
        }
    }
}
