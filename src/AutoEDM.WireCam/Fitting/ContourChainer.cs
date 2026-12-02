using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Fitting
{
    public sealed class ChainResult
    {
        public List<Contour> Closed { get; } = new List<Contour>();
        public List<Contour> Open { get; } = new List<Contour>();
    }

    /// <summary>
    /// Monta contornos com as curvas soltas de um nível: liga ponta com ponta (invertendo a curva quando preciso)
    /// até voltar ao começo. Não fecha nada por conta própria: o que não fecha volta em <see cref="ChainResult.Open"/>
    /// com as pontas soltas, para a mensagem dizer onde está o buraco (pendência dos contornos abertos do botão 18).
    /// </summary>
    public static class ContourChainer
    {
        /// <summary>Folga máxima entre pontas para ligar duas curvas (mm), a mesma do encadeamento do botão 18.</summary>
        public const double DefaultTolerance = 0.01;

        public static ChainResult Chain(IEnumerable<PlaneCurve> curves, double tolerance = DefaultTolerance)
        {
            var result = new ChainResult();
            var pending = new List<PlaneCurve>();
            foreach (var c in curves)
            {
                if (c.IsClosed(tolerance)) result.Closed.Add(new Contour(new[] { c }, true));
                else pending.Add(c);
            }

            while (pending.Count > 0)
            {
                var chain = new LinkedList<PlaneCurve>();
                chain.AddFirst(pending[0]);
                pending.RemoveAt(0);
                bool closed = false;

                // estende pelo fim; quando não dá mais, pelo começo
                while (true)
                {
                    if (chain.Last.Value.End.DistanceTo(chain.First.Value.Start) <= tolerance && chain.Count > 1)
                    {
                        closed = true;
                        break;
                    }
                    var next = TakeNearest(pending, chain.Last.Value.End, tolerance, atStart: true);
                    if (next != null) { chain.AddLast(next); continue; }
                    var prev = TakeNearest(pending, chain.First.Value.Start, tolerance, atStart: false);
                    if (prev != null) { chain.AddFirst(prev); continue; }
                    break;
                }

                var contour = new Contour(chain, closed);
                if (closed) result.Closed.Add(contour);
                else result.Open.Add(contour);
            }
            return result;
        }

        /// <summary>
        /// Tira da lista a curva com uma ponta mais perto de <paramref name="p"/>, já virada para encaixar:
        /// <paramref name="atStart"/> = ela tem de COMEÇAR em p (vem depois); senão tem de TERMINAR em p (vem antes).
        /// </summary>
        static PlaneCurve TakeNearest(List<PlaneCurve> pending, Point2 p, double tolerance, bool atStart)
        {
            int best = -1;
            bool reverse = false;
            double bestD = tolerance;
            for (int i = 0; i < pending.Count; i++)
            {
                double dStart = pending[i].Start.DistanceTo(p), dEnd = pending[i].End.DistanceTo(p);
                double same = atStart ? dStart : dEnd, flipped = atStart ? dEnd : dStart;
                if (same <= bestD) { best = i; reverse = false; bestD = same; }
                if (flipped < bestD) { best = i; reverse = true; bestD = flipped; }
            }
            if (best < 0) return null;
            var c = pending[best];
            pending.RemoveAt(best);
            return reverse ? c.Reversed() : c;
        }
    }
}
