using System;
using System.Collections.Generic;
using System.Linq;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Fitting
{
    /// <summary>Curvas encadeadas ponta com ponta num plano, na ordem e no sentido de percurso.</summary>
    public sealed class Contour
    {
        public Contour(IEnumerable<PlaneCurve> curves, bool closed)
        {
            Curves = curves.ToList();
            Closed = closed;
            if (Curves.Count == 0) throw new ArgumentException("Contorno vazio.");
        }

        public List<PlaneCurve> Curves { get; }
        public bool Closed { get; }
        public int Count { get { return Curves.Count; } }
        public Point2 Start { get { return Curves[0].Start; } }
        public Point2 End { get { return Curves[Curves.Count - 1].End; } }

        /// <summary>Maior folga entre o fim de uma curva e o início da seguinte (inclui o fechamento, se fechado).</summary>
        public double MaxGap
        {
            get
            {
                double gap = 0;
                int last = Closed ? Curves.Count : Curves.Count - 1;
                for (int i = 0; i < last; i++)
                    gap = Math.Max(gap, Curves[i].End.DistanceTo(Curves[(i + 1) % Curves.Count].Start));
                return gap;
            }
        }

        /// <summary>Contorno amostrado como polígono (o último ponto de cada curva fica para a seguinte).</summary>
        public List<Point2> Polygon(int perCurve = 32)
        {
            var pts = new List<Point2>();
            foreach (var c in Curves)
            {
                int n = c.Kind == PlaneCurveKind.Line ? 1 : perCurve;
                for (int i = 0; i < n; i++) pts.Add(c.PointAt((double)i / n));
            }
            return pts;
        }

        /// <summary>Área com sinal: positiva = anti-horário.</summary>
        public double SignedArea
        {
            get
            {
                var p = Polygon();
                double a = 0;
                for (int i = 0; i < p.Count; i++) a += Point2.Cross(p[i], p[(i + 1) % p.Count]);
                return a / 2;
            }
        }

        public bool Clockwise { get { return SignedArea < 0; } }

        /// <summary>Centro de área (polígono amostrado).</summary>
        public Point2 Centroid
        {
            get
            {
                var p = Polygon();
                double a = 0, cx = 0, cy = 0;
                for (int i = 0; i < p.Count; i++)
                {
                    var q = p[(i + 1) % p.Count];
                    double k = Point2.Cross(p[i], q);
                    a += k;
                    cx += (p[i].X + q.X) * k;
                    cy += (p[i].Y + q.Y) * k;
                }
                if (Math.Abs(a) < 1e-12) return p[0];
                return new Point2(cx / (3 * a), cy / (3 * a));
            }
        }

        /// <summary>O ponto está dentro do contorno fechado? (par/ímpar no polígono amostrado)</summary>
        public bool Contains(Point2 pt)
        {
            var p = Polygon(64);
            bool inside = false;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                if ((p[i].Y > pt.Y) != (p[j].Y > pt.Y) &&
                    pt.X < (p[j].X - p[i].X) * (pt.Y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X)
                    inside = !inside;
            }
            return inside;
        }

        public Contour Reversed()
        {
            return new Contour(Enumerable.Reverse(Curves).Select(c => c.Reversed()), Closed);
        }

        /// <summary>"3 retas, 4 arcos, 1 curva livre" — para as mensagens.</summary>
        public string Describe()
        {
            return Describe(Curves.Select(c => c.Kind));
        }

        public static string Describe(IEnumerable<PlaneCurveKind> kinds)
        {
            var parts = new List<string>();
            var list = kinds.ToList();
            int lines = list.Count(k => k == PlaneCurveKind.Line);
            int arcs = list.Count(k => k == PlaneCurveKind.Arc);
            int free = list.Count(k => k == PlaneCurveKind.Free);
            if (lines > 0) parts.Add(lines + (lines == 1 ? " reta" : " retas"));
            if (arcs > 0) parts.Add(arcs + (arcs == 1 ? " arco" : " arcos"));
            if (free > 0) parts.Add(free + (free == 1 ? " curva livre" : " curvas livres"));
            return string.Join(", ", parts);
        }
    }
}
