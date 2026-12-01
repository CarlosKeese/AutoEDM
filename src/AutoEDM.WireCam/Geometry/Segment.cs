using System;

namespace AutoEDM.WireCam.Geometry
{
    public enum SegmentKind { Rapid, Line, ArcCw, ArcCcw }

    /// <summary>
    /// Trecho de caminho num plano: reta ou arco. Arco com início = fim é a volta inteira.
    /// O centro é absoluto (o ISO grava I/J incrementais ao início).
    /// </summary>
    public sealed class Segment
    {
        public SegmentKind Kind { get; set; }
        public Point2 Start { get; set; }
        public Point2 End { get; set; }
        public Point2 Center { get; set; }

        public static Segment Line(Point2 a, Point2 b)
        {
            return new Segment { Kind = SegmentKind.Line, Start = a, End = b, Center = a };
        }

        public static Segment Arc(Point2 a, Point2 b, Point2 center, bool clockwise)
        {
            return new Segment { Kind = clockwise ? SegmentKind.ArcCw : SegmentKind.ArcCcw, Start = a, End = b, Center = center };
        }

        public bool IsArc { get { return Kind == SegmentKind.ArcCw || Kind == SegmentKind.ArcCcw; } }
        public bool Clockwise { get { return Kind == SegmentKind.ArcCw; } }

        /// <summary>Raio no início; num arco bem formado é igual ao do fim.</summary>
        public double Radius { get { return Start.DistanceTo(Center); } }

        /// <summary>Ângulo varrido pelo arco, em radianos, sempre positivo; início = fim dá 2π.</summary>
        public double Sweep
        {
            get
            {
                if (!IsArc) return 0;
                double a0 = (Start - Center).Angle, a1 = (End - Center).Angle;
                double sweep = Clockwise ? a0 - a1 : a1 - a0;
                while (sweep <= 1e-9) sweep += 2 * Math.PI;
                while (sweep > 2 * Math.PI + 1e-9) sweep -= 2 * Math.PI;
                return sweep;
            }
        }

        public double Length { get { return IsArc ? Sweep * Radius : Start.DistanceTo(End); } }

        /// <summary>Ponto na fração <paramref name="t"/> (0..1) do trecho: comprimento na reta, ângulo no arco.</summary>
        public Point2 PointAt(double t)
        {
            if (!IsArc)
                return Start + (End - Start) * t;
            double a0 = (Start - Center).Angle;
            double a = Clockwise ? a0 - Sweep * t : a0 + Sweep * t;
            return Point2.Polar(Center, Radius, a);
        }

        /// <summary>Direção de avanço (unitária) na fração <paramref name="t"/>.</summary>
        public Point2 TangentAt(double t)
        {
            if (!IsArc)
                return (End - Start).Normalized();
            var radial = (PointAt(t) - Center).Normalized();
            return Clockwise ? radial.RightNormal() : radial.LeftNormal();
        }

        /// <summary>Divide na fração <paramref name="t"/>; as pontas originais são mantidas exatas.</summary>
        public Segment[] SplitAt(double t)
        {
            var p = PointAt(t);
            return new[]
            {
                new Segment { Kind = Kind, Start = Start, End = p, Center = Center },
                new Segment { Kind = Kind, Start = p, End = End, Center = Center },
            };
        }

        public Segment Clone()
        {
            return new Segment { Kind = Kind, Start = Start, End = End, Center = Center };
        }
    }
}
