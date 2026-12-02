using System;
using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Fitting
{
    public sealed class TwoPlaneOptions
    {
        /// <summary>Tolerância do ajuste das curvas livres por retas e arcos (mm), nos dois planos.</summary>
        public double FitTolerance { get; set; } = 0.001;

        /// <summary>Folga máxima entre pontas consecutivas (mm); as pontas são unidas no ponto médio.</summary>
        public double JoinTolerance { get; set; } = ContourChainer.DefaultTolerance;

        /// <summary>Sentido de percurso do contorno. Horário com G42 = furo, como na amostra.</summary>
        public bool Clockwise { get; set; } = true;

        /// <summary>Entrada no círculo: 90° = ponto de Y máximo (amostra do Pitágoras).</summary>
        public double CircleEntryAngleDeg { get; set; } = 90;
    }

    public sealed class TwoPlaneReport
    {
        public FitStats Fit { get; } = new FitStats();
        public List<string> Notes { get; } = new List<string>();
    }

    /// <summary>
    /// Casa o contorno fechado da base com o do topo e entrega o <see cref="TwoPlaneContour"/> que o gerador de caminho
    /// usa (F3 em docs/PLANO_WEDM_CAM.md). Regras da 1ª versão:
    /// - os dois no mesmo sentido (<see cref="TwoPlaneOptions.Clockwise"/>);
    /// - mesmo número de curvas, casadas pela rotação que deixa os inícios mais perto um do outro;
    /// - reta com reta e arco com arco (no mesmo sentido); curva livre casa com qualquer uma e é ajustada por biarcos
    ///   junto com o par dela. Forma diferente entre base e topo é recusada com explicação (sincronizar é a F6);
    /// - entrada (hipótese até a pergunta 4): círculo no ângulo do perfil; contorno com retas, no meio da reta mais
    ///   longa; sem retas, no meio do elemento mais longo; curva fechada única, no ponto de Y máximo.
    /// </summary>
    public static class TwoPlaneBuilder
    {
        public static TwoPlaneContour Build(Contour lower, Contour upper, TwoPlaneOptions options = null, TwoPlaneReport report = null)
        {
            var o = options ?? new TwoPlaneOptions();
            var rep = report ?? new TwoPlaneReport();
            if (!lower.Closed || !upper.Closed)
                throw new ArgumentException("O contorno da " + (lower.Closed ? "topo" : "base") + " está aberto.");

            if (lower.Clockwise != o.Clockwise) lower = lower.Reversed();
            if (upper.Clockwise != o.Clockwise) upper = upper.Reversed();

            if (lower.Count != upper.Count)
                throw new ArgumentException("A base tem " + lower.Count + " elemento(s) (" + lower.Describe() + ") e o topo " + upper.Count +
                                            " (" + upper.Describe() + "). A 1ª versão só casa contornos com os mesmos elementos; " +
                                            "topo com forma diferente da base fica para depois (F6).");

            List<Segment> lo, up;
            if (lower.Count == 1)
                SingleClosed(lower.Curves[0], upper.Curves[0], o, rep, out lo, out up);
            else
            {
                int k = Alignment(lower, upper);
                lo = new List<Segment>();
                up = new List<Segment>();
                for (int i = 0; i < lower.Count; i++)
                    Pair(lower.Curves[i], upper.Curves[(i + k) % upper.Count], i + 1, o, rep, lo, up);
                Merge(lo, up);
                Join(lo, o.JoinTolerance, "base");
                Join(up, o.JoinTolerance, "topo");
                ChooseEntry(lo, up, rep);
            }
            return new TwoPlaneContour(lo, up);
        }

        /// <summary>
        /// Leva o contorno das alturas em que foi lido (<paramref name="z0"/> base, <paramref name="z1"/> topo) para os planos
        /// da máquina (<paramref name="newZ0"/>, <paramref name="newZ1"/>), prolongando a parede em linha reta: cada ponto,
        /// centro de arco incluído, anda sobre a reta que liga o par base/topo. É exato na parede regrada que a CUT 20 corta
        /// (o fio é uma reta entre os dois planos), e é o que o Pitágoras faz: os planos são escolhidos pelo usuário, não
        /// são as bordas da face (amostra 15335.109: cone lido entre Z0 e Z62,691, programa no plano Z66 e 70 mm acima).
        /// </summary>
        public static TwoPlaneContour Restack(TwoPlaneContour c, double z0, double z1, double newZ0, double newZ1)
        {
            if (Math.Abs(z1 - z0) < 1e-9)
            {
                // corte reto: as alturas não mudam a forma
                return new TwoPlaneContour(c.Lower, c.Upper);
            }
            double t0 = (newZ0 - z0) / (z1 - z0), t1 = (newZ1 - z0) / (z1 - z0);
            var lo = new List<Segment>();
            var up = new List<Segment>();
            for (int i = 0; i < c.Count; i++)
            {
                lo.Add(Lerp(c.Lower[i], c.Upper[i], t0, i + 1));
                up.Add(Lerp(c.Lower[i], c.Upper[i], t1, i + 1));
            }
            return new TwoPlaneContour(lo, up);
        }

        static Segment Lerp(Segment a, Segment b, double t, int index)
        {
            Func<Point2, Point2, Point2> at = (p, q) => p + (q - p) * t;
            var s = new Segment { Kind = a.Kind, Start = at(a.Start, b.Start), End = at(a.End, b.End), Center = at(a.Center, b.Center) };
            if (a.IsArc)
            {
                // o raio também é linear na parede cônica; se ele zera ou inverte, o canto some antes do plano
                double r = a.Radius + (b.Radius - a.Radius) * t;
                if (r <= 1e-6)
                    throw new ArgumentException("Elemento " + index + ": o arco some (raio " + r.ToString("0.####") +
                                                " mm) ao prolongar a parede até o plano pedido.");
            }
            return s;
        }

        /// <summary>Uma curva fechada em cada plano: círculo, ou curva livre (spline fechada).</summary>
        static void SingleClosed(PlaneCurve lower, PlaneCurve upper, TwoPlaneOptions o, TwoPlaneReport rep,
            out List<Segment> lo, out List<Segment> up)
        {
            var al = lower as ArcCurve;
            var au = upper as ArcCurve;
            if (al != null && au != null && al.IsFull && au.IsFull)
            {
                var c = TwoPlaneContour.Circles(al.Center, al.Radius, au.Center, au.Radius, o.CircleEntryAngleDeg, o.Clockwise);
                lo = c.Lower;
                up = c.Upper;
                rep.Notes.Add("Círculos: entrada a " + o.CircleEntryAngleDeg + "°.");
                return;
            }

            // recomeça a base no ponto de Y máximo e o topo no ponto dele mais perto desse
            var l = PlaneCurve.Reseam(lower, ArgExtreme(lower, p => p.Y));
            var start = l.Start;
            var u = PlaneCurve.Reseam(upper, ArgExtreme(upper, p => -p.DistanceTo(start)));
            lo = new List<Segment>();
            up = new List<Segment>();
            BiarcFitter.FitPair(l, u, o.FitTolerance, lo, up, rep.Fit);
            Merge(lo, up);
            Join(lo, o.JoinTolerance, "base");
            Join(up, o.JoinTolerance, "topo");
            rep.Notes.Add("Curva fechada única: entrada no ponto de Y máximo da base (hipótese).");
        }

        /// <summary>Parâmetro que maximiza <paramref name="score"/> (amostra + refino local).</summary>
        static double ArgExtreme(PlaneCurve c, Func<Point2, double> score)
        {
            const int n = 720;
            int best = 0;
            double bestV = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                double v = score(c.PointAt((double)i / n));
                if (v > bestV) { bestV = v; best = i; }
            }
            double lo = (best - 1.0) / n, hi = (best + 1.0) / n;
            for (int k = 0; k < 50; k++)
            {
                double x1 = hi - (hi - lo) * 0.618033988749895, x2 = lo + (hi - lo) * 0.618033988749895;
                if (score(c.PointAt(Wrap(x1))) > score(c.PointAt(Wrap(x2)))) hi = x2; else lo = x1;
            }
            return Wrap((lo + hi) / 2);
        }

        static double Wrap(double s) { return s - Math.Floor(s); }

        /// <summary>Rotação do topo que deixa os inícios mais perto dos da base, sem casar reta com arco.</summary>
        static int Alignment(Contour lower, Contour upper)
        {
            int n = lower.Count, best = 0;
            double bestCost = double.MaxValue;
            for (int k = 0; k < n; k++)
            {
                double cost = 0;
                for (int i = 0; i < n; i++)
                {
                    var a = lower.Curves[i];
                    var b = upper.Curves[(i + k) % n];
                    cost += a.Start.DistanceTo(b.Start);
                    if (a.Kind != b.Kind && a.Kind != PlaneCurveKind.Free && b.Kind != PlaneCurveKind.Free) cost += 1e9;
                }
                if (cost < bestCost) { bestCost = cost; best = k; }
            }
            return best;
        }

        static void Pair(PlaneCurve a, PlaneCurve b, int index, TwoPlaneOptions o, TwoPlaneReport rep, List<Segment> lo, List<Segment> up)
        {
            if (a.Kind == PlaneCurveKind.Free || b.Kind == PlaneCurveKind.Free)
            {
                BiarcFitter.FitPair(a, b, o.FitTolerance, lo, up, rep.Fit);
                return;
            }
            if (a.Kind != b.Kind)
                throw new ArgumentException("Elemento " + index + ": " + Name(a.Kind) + " na base e " + Name(b.Kind) + " no topo" + Where(a) +
                                            ". A 1ª versão só corta topo com a mesma forma da base (F6).");
            if (a.Kind == PlaneCurveKind.Arc && ((ArcCurve)a).Clockwise != ((ArcCurve)b).Clockwise)
                throw new ArgumentException("Elemento " + index + ": arco da base e do topo em sentidos opostos" + Where(a) +
                                            ". O raio do topo inverteu (canto que some na conicidade?).");
            lo.Add(a.ToSegment());
            up.Add(b.ToSegment());
        }

        static string Name(PlaneCurveKind k)
        {
            return k == PlaneCurveKind.Line ? "reta" : k == PlaneCurveKind.Arc ? "arco" : "curva livre";
        }

        static string Where(PlaneCurve c)
        {
            return " (de " + c.Start + " a " + c.End + (c.Source != null ? ", '" + c.Source + "'" : "") + ")";
        }

        /// <summary>Junta trechos vizinhos que continuam a mesma reta ou o mesmo arco nos DOIS planos.</summary>
        static void Merge(List<Segment> lo, List<Segment> up)
        {
            for (int i = 0; i + 1 < lo.Count;)
            {
                if (Continues(lo[i], lo[i + 1]) && Continues(up[i], up[i + 1]))
                {
                    lo[i] = Joined(lo[i], lo[i + 1]);
                    up[i] = Joined(up[i], up[i + 1]);
                    lo.RemoveAt(i + 1);
                    up.RemoveAt(i + 1);
                }
                else i++;
            }
        }

        static bool Continues(Segment a, Segment b)
        {
            if (a.Kind != b.Kind) return false;
            if (a.End.DistanceTo(b.Start) > 1e-6) return false;
            if (!a.IsArc)
            {
                var da = a.End - a.Start;
                var db = b.End - b.Start;
                double la = da.Length, lb = db.Length;
                if (la <= 0 || lb <= 0) return true;
                return Math.Abs(Point2.Cross(da, db)) <= 1e-9 * la * lb && Point2.Dot(da, db) > 0;
            }
            if (a.Center.DistanceTo(b.Center) > 1e-6 || Math.Abs(a.Radius - b.Radius) > 1e-6) return false;
            return a.Sweep + b.Sweep <= 2 * Math.PI + 1e-9;
        }

        static Segment Joined(Segment a, Segment b)
        {
            if (!a.IsArc) return Segment.Line(a.Start, b.End);
            bool full = a.Sweep + b.Sweep >= 2 * Math.PI - 1e-9;
            return Segment.Arc(a.Start, full ? a.Start : b.End, a.Center, a.Clockwise);
        }

        /// <summary>Une as pontas consecutivas no ponto médio (folgas de leitura do SE, ~1e-5 mm).</summary>
        static void Join(List<Segment> plane, double tolerance, string name)
        {
            for (int i = 0; i < plane.Count; i++)
            {
                var a = plane[i];
                var b = plane[(i + 1) % plane.Count];
                double gap = a.End.DistanceTo(b.Start);
                if (gap > tolerance)
                    throw new ArgumentException("Contorno da " + name + " com folga de " + gap.ToString("0.####") + " mm em " + a.End + ".");
                if (gap == 0) continue;
                var m = (a.End + b.Start) * 0.5;
                bool fullA = a.IsArc && a.Start.DistanceTo(a.End) < 1e-12;
                a.End = m;
                b.Start = m;
                if (fullA) a.Start = m;
            }
        }

        /// <summary>Gira a lista para começar no ponto de entrada (meio da reta mais longa, ou do elemento mais longo).</summary>
        static void ChooseEntry(List<Segment> lo, List<Segment> up, TwoPlaneReport rep)
        {
            int e = -1;
            for (int i = 0; i < lo.Count; i++)
                if (!lo[i].IsArc && (e < 0 || lo[i].Length > lo[e].Length)) e = i;
            string why = "meio da reta mais longa";
            if (e < 0)
            {
                e = 0;
                for (int i = 1; i < lo.Count; i++)
                    if (lo[i].Length > lo[e].Length) e = i;
                why = "meio do elemento mais longo (não há retas)";
            }

            var hl = lo[e].SplitAt(0.5);
            var hu = up[e].SplitAt(0.5);
            var newLo = new List<Segment> { hl[1] };
            var newUp = new List<Segment> { hu[1] };
            for (int k = 1; k < lo.Count; k++)
            {
                newLo.Add(lo[(e + k) % lo.Count]);
                newUp.Add(up[(e + k) % up.Count]);
            }
            newLo.Add(hl[0]);
            newUp.Add(hu[0]);
            lo.Clear(); lo.AddRange(newLo);
            up.Clear(); up.AddRange(newUp);
            rep.Notes.Add("Entrada no " + why + ", em " + hl[1].Start + " (hipótese, pergunta 4 do plano).");
        }
    }
}
