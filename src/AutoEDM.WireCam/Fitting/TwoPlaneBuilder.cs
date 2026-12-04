using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>Entrada no círculo: 0° = ponto de X máximo, como nos 31 furos das amostras 2D (15335.201 e .203); a 15335.109 entrou a 90°.</summary>
        public double CircleEntryAngleDeg { get; set; } = 0;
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
    ///   longa; sem retas, no meio do elemento mais longo; curva fechada única, no ponto de X máximo (0°, como os círculos).
    /// </summary>
    public static class TwoPlaneBuilder
    {
        /// <summary>
        /// Perfil aberto (corte de pino a partir da borda da chapa, amostra 15335.211 cut01): o Carlos desenha o perfil sem a
        /// linha da borda (02/12). O lado sai da área que o perfil fecha com a corda entre as pontas: o perfil é percorrido com
        /// essa área à ESQUERDA (anti-horário) e o fio à direita (G42), por fora — exatamente como o Pitágoras fez. Reta solta
        /// (sem área) não diz o lado e é recusada. Base e topo casados elemento a elemento, na mesma ordem.
        /// </summary>
        public static TwoPlaneContour BuildOpen(Contour lower, Contour upper, TwoPlaneOptions options = null, TwoPlaneReport report = null)
        {
            var o = options ?? new TwoPlaneOptions();
            var rep = report ?? new TwoPlaneReport();
            lower = OrientOpen(lower, "base");
            upper = OrientOpen(upper, "topo");
            if (lower.Count != upper.Count)
                throw new ArgumentException("O perfil aberto tem " + lower.Count + " elemento(s) na base (" + lower.Describe() + ") e " +
                                            upper.Count + " no topo (" + upper.Describe() + ").");
            var lo = new List<Segment>();
            var up = new List<Segment>();
            for (int i = 0; i < lower.Count; i++)
                Pair(lower.Curves[i], upper.Curves[i], i + 1, o, rep, lo, up);
            Merge(lo, up);
            Join(lo, o.JoinTolerance, "base", open: true);
            Join(up, o.JoinTolerance, "topo", open: true);
            rep.Notes.Add("Perfil aberto: o fio passa por fora da área fechada pelo perfil e a corda entre as pontas.");
            return new TwoPlaneContour(lo, up, open: true);
        }

        /// <summary>Anti-horário em volta da área perfil + corda; reta solta não tem lado.</summary>
        static Contour OrientOpen(Contour c, string name)
        {
            double area = c.SignedArea;
            double size = c.Polygon(16).Select(p => p.DistanceTo(c.Start)).Max();
            if (Math.Abs(area) <= 1e-6 * Math.Max(1, size * size))
                throw new ArgumentException("Perfil aberto reto (" + name + ", de " + c.Start + " a " + c.End + "): uma reta solta não diz de " +
                                            "que lado o fio passa. Desenhe o perfil inteiro da peça a manter (sem a linha da borda da chapa).");
            return area > 0 ? c : c.Reversed();
        }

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

            // recomeça a base no ponto de X máximo (0°, como os círculos das amostras 2D) e o topo no ponto dele mais perto desse
            var l = PlaneCurve.Reseam(lower, ArgExtreme(lower, p => p.X));
            var start = l.Start;
            var u = PlaneCurve.Reseam(upper, ArgExtreme(upper, p => -p.DistanceTo(start)));
            lo = new List<Segment>();
            up = new List<Segment>();
            BiarcFitter.FitPair(l, u, o.FitTolerance, lo, up, rep.Fit);
            Merge(lo, up);
            Join(lo, o.JoinTolerance, "base");
            Join(up, o.JoinTolerance, "topo");
            rep.Notes.Add("Curva fechada única: entrada no ponto de X máximo da base (hipótese).");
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
        static void Join(List<Segment> plane, double tolerance, string name, bool open = false)
        {
            for (int i = 0; i < (open ? plane.Count - 1 : plane.Count); i++)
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
