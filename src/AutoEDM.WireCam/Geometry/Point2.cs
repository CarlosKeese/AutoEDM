using System;
using System.Globalization;

namespace AutoEDM.WireCam.Geometry
{
    /// <summary>Ponto (ou vetor) no plano XY, em mm.</summary>
    public struct Point2
    {
        public Point2(double x, double y) { X = x; Y = y; }
        public double X { get; }
        public double Y { get; }

        public static Point2 operator +(Point2 a, Point2 b) { return new Point2(a.X + b.X, a.Y + b.Y); }
        public static Point2 operator -(Point2 a, Point2 b) { return new Point2(a.X - b.X, a.Y - b.Y); }
        public static Point2 operator *(Point2 a, double k) { return new Point2(a.X * k, a.Y * k); }

        public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
        public double Angle { get { return Math.Atan2(Y, X); } }

        public Point2 Normalized()
        {
            double l = Length;
            return l == 0 ? this : new Point2(X / l, Y / l);
        }

        /// <summary>Vetor girado 90° à direita (sentido horário).</summary>
        public Point2 RightNormal() { return new Point2(Y, -X); }

        /// <summary>Vetor girado 90° à esquerda (anti-horário).</summary>
        public Point2 LeftNormal() { return new Point2(-Y, X); }

        public static double Cross(Point2 a, Point2 b) { return a.X * b.Y - a.Y * b.X; }
        public static double Dot(Point2 a, Point2 b) { return a.X * b.X + a.Y * b.Y; }

        public static Point2 Polar(Point2 center, double radius, double angle)
        {
            return new Point2(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
        }

        public double DistanceTo(Point2 o) { return (this - o).Length; }

        public override string ToString()
        {
            return "(" + X.ToString("0.####", CultureInfo.InvariantCulture) + "; " +
                   Y.ToString("0.####", CultureInfo.InvariantCulture) + ")";
        }
    }

    public enum Compensation { None, Left, Right }
}
