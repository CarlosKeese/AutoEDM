using System;
using System.Collections.Generic;
using System.Linq;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Toolpath
{
    /// <summary>
    /// Gera o caminho do fio de um contorno de dois planos, como o Pitágoras faz na amostra da CUT 20:
    /// 1. arcos acima de <see cref="CutParameters.MaxArcSweepDegrees"/> divididos ao meio;
    /// 2. ponte: o último trecho de <see cref="CutParameters.BridgeLength"/> no plano mais longo, cortado na MESMA
    ///    fração do elemento nos dois planos (base e topo continuam casados);
    /// 3. entrada: reta do furo de partida tangente a um arco de raio <see cref="CutParameters.LeadRadius"/>, que por sua
    ///    vez é tangente ao contorno no ponto de entrada; saída: o mesmo arco continuado até a outra tangente, e reta
    ///    de volta ao furo. Cada plano tem a sua entrada, a partir do mesmo furo.
    /// A divisão da ponte vale para todas as passadas; só a passada com Bridge para nela.
    /// </summary>
    public static class WirePathBuilder
    {
        public static WirePath Build(TwoPlaneContour contour, CutParameters cut)
        {
            if (cut.Side == Compensation.None)
                throw new ArgumentException("O corte precisa de um lado de compensação (G41/G42).");
            if (cut.LeadRadius <= 0)
                throw new ArgumentException("Raio de entrada precisa ser positivo.");
            if (cut.Passes == null || cut.Passes.Count == 0)
                throw new ArgumentException("Nenhuma passada.");

            if (contour.Open) return BuildOpen(contour, cut);
            var lower = SplitLongArcs(contour.Lower, cut.MaxArcSweepDegrees, cut.FullCircleParts);
            var upper = SplitLongArcs(contour.Upper, cut.MaxArcSweepDegrees, cut.FullCircleParts);

            int bridgeStart = cut.BridgeLength > 0 ? SplitBridge(lower, upper, cut.BridgeLength) : -1;

            var leadLower = Lead.Of(lower[0].Start, lower[0].TangentAt(0), cut.Start, cut.LeadRadius, cut.Side, "base");
            var leadUpper = Lead.Of(upper[0].Start, upper[0].TangentAt(0), cut.Start, cut.LeadRadius, cut.Side, "topo");

            var path = new WirePath { Start = cut.Start };
            foreach (var pp in cut.Passes)
            {
                var pass = new WirePass { Parameters = pp, Side = cut.Side, BridgeStart = pp.Bridge ? bridgeStart : -1 };
                pass.LeadIn.Add(new WireMove(leadLower.InLine, leadUpper.InLine));
                pass.LeadIn.Add(new WireMove(leadLower.InArc, leadUpper.InArc));
                for (int i = 0; i < lower.Count; i++)
                    pass.Contour.Add(new WireMove(lower[i].Clone(), upper[i].Clone()));
                pass.LeadOut.Add(new WireMove(leadLower.OutArc, leadUpper.OutArc));
                pass.Return = new WireMove(leadLower.OutLine, leadUpper.OutLine);
                path.Passes.Add(pass);
            }
            return path;
        }

        /// <summary>
        /// Perfil aberto (amostras 15335.211): entra pela borda na direção da corda (de uma ponta à outra), corta da 1ª ponta à
        /// última e sai além dela; sem ponte. A passada seguinte volta no sentido contrário, do lado trocado (G41 ↔ G42), a
        /// partir de onde a anterior terminou — o fio continua do mesmo lado do material.
        /// </summary>
        public static WirePath BuildOpen(TwoPlaneContour contour, CutParameters cut)
        {
            if (cut.Side == Compensation.None)
                throw new ArgumentException("O corte precisa de um lado de compensação (G41/G42).");
            if (cut.Passes == null || cut.Passes.Count == 0)
                throw new ArgumentException("Nenhuma passada.");
            if (cut.OpenLeadLength <= 0)
                throw new ArgumentException("A entrada do perfil aberto precisa de comprimento positivo.");

            var lower = SplitLongArcs(contour.Lower, cut.MaxArcSweepDegrees, cut.FullCircleParts);
            var upper = SplitLongArcs(contour.Upper, cut.MaxArcSweepDegrees, cut.FullCircleParts);
            Point2 lowerIn, lowerOut, upperIn, upperOut;
            OpenLeads(lower, cut.OpenLeadLength, out lowerIn, out lowerOut);
            OpenLeads(upper, cut.OpenLeadLength, out upperIn, out upperOut);

            var path = new WirePath { Start = lowerIn };
            for (int p = 0; p < cut.Passes.Count; p++)
            {
                bool forward = p % 2 == 0;
                var side = forward ? cut.Side : (cut.Side == Compensation.Right ? Compensation.Left : Compensation.Right);
                var pass = new WirePass { Parameters = cut.Passes[p], Side = side, LeadWithoutOffset = cut.OpenLeadWithoutOffset };
                int n = lower.Count;
                if (forward)
                {
                    pass.LeadIn.Add(new WireMove(Segment.Line(lowerIn, lower[0].Start), Segment.Line(upperIn, upper[0].Start)));
                    for (int i = 0; i < n; i++)
                        pass.Contour.Add(new WireMove(lower[i].Clone(), upper[i].Clone()));
                    pass.Return = new WireMove(Segment.Line(lower[n - 1].End, lowerOut), Segment.Line(upper[n - 1].End, upperOut));
                }
                else
                {
                    pass.LeadIn.Add(new WireMove(Segment.Line(lowerOut, lower[n - 1].End), Segment.Line(upperOut, upper[n - 1].End)));
                    for (int i = n - 1; i >= 0; i--)
                        pass.Contour.Add(new WireMove(Reverse(lower[i]), Reverse(upper[i])));
                    pass.Return = new WireMove(Segment.Line(lower[0].Start, lowerIn), Segment.Line(upper[0].Start, upperIn));
                }
                path.Passes.Add(pass);
            }
            return path;
        }

        /// <summary>Pontos de entrada e saída: cada ponta prolongada na direção da corda, para fora.</summary>
        static void OpenLeads(List<Segment> plane, double length, out Point2 leadIn, out Point2 leadOut)
        {
            var first = plane[0].Start;
            var last = plane[plane.Count - 1].End;
            var chord = last - first;
            if (chord.Length < 1e-9)
                throw new ArgumentException("Perfil aberto com as pontas no mesmo lugar: é um contorno fechado.");
            var dir = chord.Normalized();
            leadIn = first - dir * length;
            leadOut = last + dir * length;
        }

        static Segment Reverse(Segment s)
        {
            if (!s.IsArc) return Segment.Line(s.End, s.Start);
            return Segment.Arc(s.End, s.Start, s.Center, !s.Clockwise);
        }

        static List<Segment> SplitLongArcs(List<Segment> plane, double maxSweepDeg, int fullCircleParts)
        {
            double max = maxSweepDeg * Math.PI / 180 + 1e-9;
            var result = new List<Segment>();
            foreach (var s in plane)
            {
                bool full = s.IsArc && s.Sweep >= 2 * Math.PI - 1e-9;
                if (s.IsArc && (s.Sweep > max || (full && fullCircleParts > 1)))
                {
                    // a decisão vem do ângulo, igual nos dois planos casados: base e topo dividem juntos
                    int parts = full && fullCircleParts > 1 ? fullCircleParts : (int)Math.Ceiling(s.Sweep / max);
                    var rest = s.Clone();
                    for (int k = parts; k > 1; k--)
                    {
                        var halves = rest.SplitAt(1.0 / k);
                        result.Add(halves[0]);
                        rest = halves[1];
                    }
                    result.Add(rest);
                }
                else
                    result.Add(s.Clone());
            }
            return result;
        }

        /// <summary>Divide o elemento onde a ponte começa e devolve o índice do 1º trecho da ponte.</summary>
        static int SplitBridge(List<Segment> lower, List<Segment> upper, double bridgeLength)
        {
            var measured = upper.Sum(s => s.Length) >= lower.Sum(s => s.Length) ? upper : lower;
            double total = measured.Sum(s => s.Length);
            if (bridgeLength >= total)
                throw new ArgumentException("Ponte de " + bridgeLength + " mm não cabe num contorno de " + total.ToString("0.###") + " mm.");

            double remaining = bridgeLength;
            for (int i = measured.Count - 1; i >= 0; i--)
            {
                double len = measured[i].Length;
                if (remaining < len - 1e-9)
                {
                    double t = 1 - remaining / len;
                    var lo = lower[i].SplitAt(t);
                    var up = upper[i].SplitAt(t);
                    lower[i] = lo[0]; lower.Insert(i + 1, lo[1]);
                    upper[i] = up[0]; upper.Insert(i + 1, up[1]);
                    return i + 1;
                }
                remaining -= len;
                if (Math.Abs(remaining) <= 1e-9)
                    return i; // a ponte começa exatamente num vértice
            }
            return 0;
        }

        sealed class Lead
        {
            public Segment InLine, InArc, OutArc, OutLine;

            /// <summary>Entrada e saída num plano. <paramref name="entry"/> é o ponto de entrada no contorno e <paramref name="tangent"/> a direção de avanço nele.</summary>
            public static Lead Of(Point2 entry, Point2 tangent, Point2 start, double r, Compensation side, string plane)
            {
                bool right = side == Compensation.Right;
                var normal = right ? tangent.RightNormal() : tangent.LeftNormal();
                var center = entry + normal * r;
                bool cw = right; // centro à direita do avanço = giro horário

                double d = start.DistanceTo(center);
                if (d <= r + 1e-9)
                    throw new ArgumentException("Furo de partida dentro do arco de entrada (" + plane + "): distância " +
                                                d.ToString("0.###") + " mm ao centro do arco de R" + r + ".");

                // as duas tangentes do furo ao círculo de entrada
                double theta = (start - center).Angle, alpha = Math.Acos(r / d);
                var q1 = Point2.Polar(center, r, theta + alpha);
                var q2 = Point2.Polar(center, r, theta - alpha);

                // entrada: avançando do furo até q, o giro em volta do centro segue o sentido do arco
                Point2 qIn = TravelMatches(start, q1, center, cw) ? q1 : q2;
                // saída: girando até q, a reta de q ao furo segue o sentido do arco
                Point2 qOut = TravelMatches(q1, start, center, cw) ? q1 : q2;

                return new Lead
                {
                    InLine = Segment.Line(start, qIn),
                    InArc = Segment.Arc(qIn, entry, center, cw),
                    OutArc = Segment.Arc(entry, qOut, center, cw),
                    OutLine = Segment.Line(qOut, start),
                };
            }

            /// <summary>Andar de <paramref name="from"/> para <paramref name="to"/> mantém o centro do lado do giro (direita = horário)?</summary>
            static bool TravelMatches(Point2 from, Point2 to, Point2 center, bool cw)
            {
                double cross = Point2.Cross(to - from, center - from);
                return cw ? cross < 0 : cross > 0;
            }
        }
    }
}
