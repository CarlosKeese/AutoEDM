using System;
using System.Collections.Generic;

namespace AutoEDM.WireCam.Geometry
{
    public enum PlaneCurveKind { Line, Arc, Free }

    /// <summary>
    /// Curva de perfil num plano, ainda como veio do modelo: reta, arco ou curva livre (B-spline, polilinha).
    /// É a entrada da extração (F3): o encadeamento monta contornos com elas e o ajuste por biarcos troca as livres
    /// por retas e arcos, que é o que o controle aceita. Parâmetro <c>s</c> de 0 (início) a 1 (fim).
    /// </summary>
    public abstract class PlaneCurve
    {
        /// <summary>De onde veio (nome da curva no SE), só para mensagens.</summary>
        public string Source { get; set; }

        public abstract PlaneCurveKind Kind { get; }
        public abstract Point2 PointAt(double s);
        public abstract PlaneCurve Reversed();

        /// <summary>Trecho de <paramref name="s0"/> a <paramref name="s1"/> (pode ser invertido).</summary>
        public abstract PlaneCurve Sub(double s0, double s1);

        /// <summary>Elemento exato do ISO, quando existe (reta e arco); null na curva livre.</summary>
        public virtual Segment ToSegment() { return null; }

        /// <summary>
        /// Direção de avanço unitária. Na curva livre, por diferença finita de 2ª ordem (central no meio, de três
        /// pontos para um lado só nas pontas: a de 1ª ordem errava o raio do biarco em ~1e-5 mm).
        /// </summary>
        public virtual Point2 TangentAt(double s)
        {
            const double h = 1e-5;
            if (s - h < 0)
                return (PointAt(s) * -3 + PointAt(s + h) * 4 - PointAt(s + 2 * h)).Normalized();
            if (s + h > 1)
                return (PointAt(s) * 3 - PointAt(s - h) * 4 + PointAt(s - 2 * h)).Normalized();
            return (PointAt(s + h) - PointAt(s - h)).Normalized();
        }

        public Point2 Start { get { return PointAt(0); } }
        public Point2 End { get { return PointAt(1); } }

        public bool IsClosed(double tolerance) { return Start.DistanceTo(End) <= tolerance; }

        /// <summary><paramref name="n"/> + 1 pontos de 0 a 1.</summary>
        public List<Point2> Sample(int n)
        {
            var pts = new List<Point2>(n + 1);
            for (int i = 0; i <= n; i++) pts.Add(PointAt((double)i / n));
            return pts;
        }

        public double ApproxLength(int n = 64)
        {
            double len = 0;
            var prev = PointAt(0);
            for (int i = 1; i <= n; i++)
            {
                var p = PointAt((double)i / n);
                len += p.DistanceTo(prev);
                prev = p;
            }
            return len;
        }

        /// <summary>Espelho em torno do eixo X (Y troca de sinal): a peça virada na máquina por um giro de 180° em X.</summary>
        public static PlaneCurve MirrorY(PlaneCurve c)
        {
            Func<Point2, Point2> m = p => new Point2(p.X, -p.Y);
            var line = c as LineCurve;
            if (line != null) return new LineCurve(m(line.A), m(line.B)) { Source = c.Source };
            var arc = c as ArcCurve;
            if (arc != null) return new ArcCurve(m(arc.Center), arc.Radius, -arc.StartAngle, -arc.Sweep) { Source = c.Source };
            return new FreeCurve(s => m(c.PointAt(s)), 0, 1) { Source = c.Source };
        }

        /// <summary>
        /// Curva fechada recomeçando em <paramref name="s0"/>: a mesma volta, com outro ponto de partida.
        /// O arco completo continua arco; a curva livre vira um embrulho periódico.
        /// </summary>
        public static PlaneCurve Reseam(PlaneCurve closed, double s0)
        {
            s0 -= Math.Floor(s0);
            if (s0 < 1e-12) return closed;
            var arc = closed as ArcCurve;
            if (arc != null)
                return new ArcCurve(arc.Center, arc.Radius, arc.StartAngle + arc.Sweep * s0, arc.Sweep) { Source = closed.Source };
            return new FreeCurve(s =>
            {
                double x = s0 + s;
                if (x > 1) x -= 1;
                return closed.PointAt(x);
            }, 0, 1) { Source = closed.Source };
        }
    }

    public sealed class LineCurve : PlaneCurve
    {
        public LineCurve(Point2 a, Point2 b) { A = a; B = b; }
        public Point2 A { get; }
        public Point2 B { get; }

        public override PlaneCurveKind Kind { get { return PlaneCurveKind.Line; } }
        public override Point2 PointAt(double s) { return A + (B - A) * s; }
        public override Point2 TangentAt(double s) { return (B - A).Normalized(); }
        public override PlaneCurve Reversed() { return new LineCurve(B, A) { Source = Source }; }
        public override PlaneCurve Sub(double s0, double s1) { return new LineCurve(PointAt(s0), PointAt(s1)) { Source = Source }; }
        public override Segment ToSegment() { return Segment.Line(A, B); }
    }

    /// <summary>Arco de círculo; <see cref="Sweep"/> com sinal (positivo = anti-horário); ±2π é a volta inteira.</summary>
    public sealed class ArcCurve : PlaneCurve
    {
        public ArcCurve(Point2 center, double radius, double startAngle, double sweep)
        {
            if (radius <= 0) throw new ArgumentException("Raio do arco precisa ser positivo.");
            Center = center; Radius = radius; StartAngle = startAngle; Sweep = sweep;
        }

        public Point2 Center { get; }
        public double Radius { get; }
        public double StartAngle { get; }
        public double Sweep { get; }
        public bool Clockwise { get { return Sweep < 0; } }
        public bool IsFull { get { return Math.Abs(Sweep) >= 2 * Math.PI - 1e-9; } }

        public override PlaneCurveKind Kind { get { return PlaneCurveKind.Arc; } }
        public override Point2 PointAt(double s) { return Point2.Polar(Center, Radius, StartAngle + Sweep * s); }

        public override Point2 TangentAt(double s)
        {
            var radial = (PointAt(s) - Center).Normalized();
            return Clockwise ? radial.RightNormal() : radial.LeftNormal();
        }

        public override PlaneCurve Reversed() { return new ArcCurve(Center, Radius, StartAngle + Sweep, -Sweep) { Source = Source }; }

        public override PlaneCurve Sub(double s0, double s1)
        {
            return new ArcCurve(Center, Radius, StartAngle + Sweep * s0, Sweep * (s1 - s0)) { Source = Source };
        }

        public override Segment ToSegment()
        {
            var a = PointAt(0);
            return Segment.Arc(a, IsFull ? a : PointAt(1), Center, Clockwise);
        }
    }

    /// <summary>
    /// Curva livre dada por uma função do parâmetro: a B-spline do SE (avaliada pelo Core) ou uma polilinha.
    /// <see cref="T0"/> e <see cref="T1"/> são o trecho da função usado; T1 &lt; T0 percorre ao contrário.
    /// </summary>
    public sealed class FreeCurve : PlaneCurve
    {
        readonly Func<double, Point2> f;

        public FreeCurve(Func<double, Point2> function, double t0, double t1)
        {
            f = function ?? throw new ArgumentNullException(nameof(function));
            T0 = t0; T1 = t1;
        }

        public double T0 { get; }
        public double T1 { get; }

        public override PlaneCurveKind Kind { get { return PlaneCurveKind.Free; } }
        public override Point2 PointAt(double s) { return f(T0 + (T1 - T0) * s); }
        public override PlaneCurve Reversed() { return new FreeCurve(f, T1, T0) { Source = Source }; }

        public override PlaneCurve Sub(double s0, double s1)
        {
            return new FreeCurve(f, T0 + (T1 - T0) * s0, T0 + (T1 - T0) * s1) { Source = Source };
        }

        /// <summary>Polilinha percorrida por comprimento: s = fração do comprimento total.</summary>
        public static FreeCurve Polyline(IList<Point2> points)
        {
            if (points == null || points.Count < 2) throw new ArgumentException("Polilinha com menos de 2 pontos.");
            var pts = new List<Point2>(points);
            var cum = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + pts[i].DistanceTo(pts[i - 1]);
            double total = cum[cum.Length - 1];
            if (total <= 0) throw new ArgumentException("Polilinha de comprimento zero.");
            return new FreeCurve(s =>
            {
                double d = Math.Max(0, Math.Min(1, s)) * total;
                int i = Array.BinarySearch(cum, d);
                if (i >= 0) return pts[i];
                i = ~i;
                if (i <= 0) return pts[0];
                if (i >= pts.Count) return pts[pts.Count - 1];
                double span = cum[i] - cum[i - 1];
                double t = span <= 0 ? 0 : (d - cum[i - 1]) / span;
                return pts[i - 1] + (pts[i] - pts[i - 1]) * t;
            }, 0, 1);
        }
    }
}
