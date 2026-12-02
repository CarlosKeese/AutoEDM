using System;
using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Fitting
{
    /// <summary>Resultado acumulado do ajuste (para o relatório e o log).</summary>
    public sealed class FitStats
    {
        /// <summary>Curvas livres (pares base/topo) ajustadas.</summary>
        public int Curves { get; set; }
        /// <summary>Elementos gerados por plano.</summary>
        public int Pieces { get; set; }
        /// <summary>Maior desvio medido entre a curva e os elementos, nos dois planos (mm).</summary>
        public double MaxDeviation { get; set; }
    }

    /// <summary>
    /// Troca um PAR de curvas livres (base e topo do mesmo trecho) por retas e arcos, que é o que o controle aceita
    /// (docs/PLANO_WEDM_CAM.md, riscos: o biarco tem de respeitar a tolerância nos dois planos CASADOS).
    ///
    /// Os dois planos são divididos juntos: o trecho [s0, s1] da base corresponde a [u(s0), u(s1)] do topo, onde u é
    /// o ponto do topo mais perto (normal ao contorno, o que vale para parede de ângulo constante). Cada trecho vira
    /// um biarco em cada plano; se algum plano passa da tolerância, ou se os elementos dos dois planos não são do
    /// mesmo tipo (reta x arco, horário x anti-horário), o trecho é dividido ao meio nos dois. Assim base e topo
    /// saem com o mesmo número de elementos, do mesmo tipo, casados um a um.
    /// </summary>
    public static class BiarcFitter
    {
        /// <summary>Profundidade máxima da divisão (2^16 trechos por curva).</summary>
        public const int MaxDepth = 16;

        /// <summary>Raio acima do qual o arco vira reta (mm).</summary>
        public const double MaxRadius = 1e5;

        const int Samples = 12;

        public static void FitPair(PlaneCurve lower, PlaneCurve upper, double tolerance,
            List<Segment> outLower, List<Segment> outUpper, FitStats stats)
        {
            var map = Correspondence(lower, upper);
            stats.Curves++;
            int before = outLower.Count;
            if (!TrySingle(lower, upper, map, tolerance, outLower, outUpper, stats))
                Fit(lower, upper, map, 0, 1, tolerance, 0, outLower, outUpper, stats);
            stats.Pieces += outLower.Count - before;
        }

        /// <summary>A curva inteira já é uma reta ou um arco (nos dois planos)? Evita picar à toa uma spline reta.</summary>
        static bool TrySingle(PlaneCurve lower, PlaneCurve upper, Func<double, double> map, double tol,
            List<Segment> outLower, List<Segment> outUpper, FitStats stats)
        {
            var lines = new[] { Segment.Line(lower.Start, lower.End), Segment.Line(upper.Start, upper.End) };
            if (lines[0].Length > tol && lines[1].Length > tol && TryAccept(lower, upper, map, 0, 1, new[] { lines[0] }, new[] { lines[1] }, tol, outLower, outUpper, stats))
                return true;

            var al = ThreePointArc(lower.Start, lower.PointAt(0.5), lower.End);
            var au = ThreePointArc(upper.Start, upper.PointAt(map(0.5)), upper.End);
            if (al == null || au == null || al.Kind != au.Kind) return false;
            return TryAccept(lower, upper, map, 0, 1, new[] { al }, new[] { au }, tol, outLower, outUpper, stats);
        }

        static bool TryAccept(PlaneCurve lower, PlaneCurve upper, Func<double, double> map, double s0, double s1,
            Segment[] lo, Segment[] up, double tol, List<Segment> outLower, List<Segment> outUpper, FitStats stats)
        {
            double dl = Deviation(lower, s0, s1, lo);
            if (dl > tol) return false;
            double du = Deviation(upper, map(s0), map(s1), up);
            if (du > tol) return false;
            outLower.AddRange(lo);
            outUpper.AddRange(up);
            stats.MaxDeviation = Math.Max(stats.MaxDeviation, Math.Max(dl, du));
            return true;
        }

        static void Fit(PlaneCurve lower, PlaneCurve upper, Func<double, double> map, double s0, double s1, double tol, int depth,
            List<Segment> outLower, List<Segment> outUpper, FitStats stats)
        {
            double u0 = map(s0), u1 = map(s1);
            var lo = Biarc(lower.PointAt(s0), lower.TangentAt(s0), lower.PointAt(s1), lower.TangentAt(s1));
            var up = Biarc(upper.PointAt(u0), upper.TangentAt(u0), upper.PointAt(u1), upper.TangentAt(u1));
            if (Harmonize(lo, up, tol) && TryAccept(lower, upper, map, s0, s1, lo, up, tol, outLower, outUpper, stats))
                return;
            if (depth >= MaxDepth)
                throw new ArgumentException("Não consegui trocar a curva '" + (lower.Source ?? upper.Source ?? "?") + "' por retas e arcos dentro de " +
                                            tol + " mm casando a base com o topo (perto de " + lower.PointAt(s0) + ").");
            double sm = (s0 + s1) / 2;
            Fit(lower, upper, map, s0, sm, tol, depth + 1, outLower, outUpper, stats);
            Fit(lower, upper, map, sm, s1, tol, depth + 1, outLower, outUpper, stats);
        }

        /// <summary>
        /// Deixa os dois biarcos com elementos do mesmo tipo: arco quase reto (flecha dentro da tolerância) vira reta
        /// quando o par dele é reta. Devolve false se ainda sobrar diferença (aí o trecho é dividido).
        /// </summary>
        static bool Harmonize(Segment[] lo, Segment[] up, double tol)
        {
            for (int i = 0; i < lo.Length; i++)
            {
                if (lo[i].Kind == up[i].Kind) continue;
                bool flatL = Sagitta(lo[i]) <= tol, flatU = Sagitta(up[i]) <= tol;
                if (flatL && flatU)
                {
                    lo[i] = Segment.Line(lo[i].Start, lo[i].End);
                    up[i] = Segment.Line(up[i].Start, up[i].End);
                }
                else if (flatL && !up[i].IsArc) lo[i] = Segment.Line(lo[i].Start, lo[i].End);
                else if (flatU && !lo[i].IsArc) up[i] = Segment.Line(up[i].Start, up[i].End);
                else return false;
            }
            return true;
        }

        static double Sagitta(Segment s)
        {
            return s.IsArc ? s.Radius * (1 - Math.Cos(s.Sweep / 2)) : 0;
        }

        /// <summary>Maior distância das amostras internas da curva ao trecho ajustado.</summary>
        static double Deviation(PlaneCurve c, double s0, double s1, Segment[] fit)
        {
            double max = 0;
            for (int k = 1; k <= Samples; k++)
            {
                var p = c.PointAt(s0 + (s1 - s0) * k / (Samples + 1));
                double d = double.MaxValue;
                foreach (var seg in fit) d = Math.Min(d, seg.DistanceTo(p));
                max = Math.Max(max, d);
            }
            // e o ponto de junção do biarco tem de estar sobre a curva (o arco não pode inchar entre as amostras)
            if (fit.Length > 1)
            {
                var j = fit[0].End;
                double d = double.MaxValue;
                for (int k = 0; k <= 4 * Samples; k++) d = Math.Min(d, c.PointAt(s0 + (s1 - s0) * k / (4.0 * Samples)).DistanceTo(j));
                max = Math.Max(max, d);
            }
            return max;
        }

        /// <summary>
        /// Biarco de tangentes de mesmo comprimento: dois arcos tangentes entre si, o 1º tangente a <paramref name="t1"/>
        /// em <paramref name="p1"/> e o 2º a <paramref name="t2"/> em <paramref name="p2"/>. Arco de raio enorme sai reta.
        /// </summary>
        public static Segment[] Biarc(Point2 p1, Point2 t1, Point2 p2, Point2 t2)
        {
            var v = p2 - p1;
            var t = t1 + t2;
            double vt = Point2.Dot(v, t), vv = Point2.Dot(v, v), denom = 2 * (1 - Point2.Dot(t1, t2));
            Point2 pm;
            if (denom < 1e-12)
            {
                double vt2 = Point2.Dot(v, t2);
                if (Math.Abs(vt2) < 1e-12) pm = p1 + v * 0.5;
                else
                {
                    double d = vv / (4 * vt2);
                    pm = ((p1 + t1 * d) + (p2 - t2 * d)) * 0.5;
                }
            }
            else
            {
                double d = (-vt + Math.Sqrt(vt * vt + denom * vv)) / denom;
                pm = d > 0 && !double.IsNaN(d) ? ((p1 + t1 * d) + (p2 - t2 * d)) * 0.5 : p1 + v * 0.5;
            }
            return new[] { ArcFromStart(p1, t1, pm), ArcToEnd(pm, p2, t2) };
        }

        /// <summary>Arco de <paramref name="a"/> (tangente <paramref name="ta"/>) até <paramref name="b"/>.</summary>
        static Segment ArcFromStart(Point2 a, Point2 ta, Point2 b)
        {
            var w = b - a;
            var n = ta.LeftNormal();
            double ww = Point2.Dot(w, w), nw = Point2.Dot(n, w);
            if (ww < 1e-18 || Math.Abs(nw) < 1e-15) return Segment.Line(a, b);
            double r = ww / (2 * nw);
            if (Math.Abs(r) > MaxRadius) return Segment.Line(a, b);
            return Segment.Arc(a, b, a + n * r, r < 0);
        }

        /// <summary>Arco de <paramref name="a"/> até <paramref name="b"/>, chegando com a tangente <paramref name="tb"/>.</summary>
        static Segment ArcToEnd(Point2 a, Point2 b, Point2 tb)
        {
            var w = a - b;
            var n = tb.LeftNormal();
            double ww = Point2.Dot(w, w), nw = Point2.Dot(n, w);
            if (ww < 1e-18 || Math.Abs(nw) < 1e-15) return Segment.Line(a, b);
            double r = ww / (2 * nw);
            if (Math.Abs(r) > MaxRadius) return Segment.Line(a, b);
            return Segment.Arc(a, b, b + n * r, r < 0);
        }

        /// <summary>Arco pelos três pontos, no sentido de a → m → b; null se colineares ou fechado.</summary>
        static Segment ThreePointArc(Point2 a, Point2 m, Point2 b)
        {
            double cross = Point2.Cross(m - a, b - m);
            if (Math.Abs(cross) < 1e-12 || a.DistanceTo(b) < 1e-9) return null;
            // circuncentro
            double d = 2 * (a.X * (m.Y - b.Y) + m.X * (b.Y - a.Y) + b.X * (a.Y - m.Y));
            double a2 = a.X * a.X + a.Y * a.Y, m2 = m.X * m.X + m.Y * m.Y, b2 = b.X * b.X + b.Y * b.Y;
            var c = new Point2((a2 * (m.Y - b.Y) + m2 * (b.Y - a.Y) + b2 * (a.Y - m.Y)) / d,
                               (a2 * (b.X - m.X) + m2 * (a.X - b.X) + b2 * (m.X - a.X)) / d);
            if (c.DistanceTo(a) > MaxRadius) return null;
            return Segment.Arc(a, b, c, cross < 0);
        }

        /// <summary>
        /// Correspondência base → topo: para cada parâmetro s da base, o parâmetro u do ponto do topo mais perto,
        /// buscado para a frente (monotônico) numa janela, com as pontas presas (0 → 0, 1 → 1).
        /// </summary>
        public static Func<double, double> Correspondence(PlaneCurve lower, PlaneCurve upper)
        {
            const int N = 64, M = 512, Window = M / 8;
            var up = upper.Sample(M);
            var us = new double[N + 1];
            us[N] = 1;
            int j0 = 0;
            for (int i = 1; i < N; i++)
            {
                var p = lower.PointAt((double)i / N);
                int best = j0;
                double bestD = double.MaxValue;
                for (int j = j0; j <= Math.Min(M, j0 + Window); j++)
                {
                    double d = up[j].DistanceTo(p);
                    if (d < bestD) { bestD = d; best = j; }
                }
                // refino por seção áurea entre os vizinhos
                double lo = Math.Max(0, (best - 1.0) / M), hi = Math.Min(1, (best + 1.0) / M);
                for (int k = 0; k < 40; k++)
                {
                    double x1 = hi - (hi - lo) * 0.618033988749895, x2 = lo + (hi - lo) * 0.618033988749895;
                    if (upper.PointAt(x1).DistanceTo(p) < upper.PointAt(x2).DistanceTo(p)) hi = x2; else lo = x1;
                }
                us[i] = Math.Max(us[i - 1], Math.Min(1, (lo + hi) / 2));
                j0 = best;
            }
            return s =>
            {
                if (s <= 0) return 0;
                if (s >= 1) return 1;
                double x = s * N;
                int i = Math.Min(N - 1, (int)x);
                return us[i] + (us[i + 1] - us[i]) * (x - i);
            };
        }
    }
}
