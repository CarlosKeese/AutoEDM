using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.WireCam.Geometry
{
    /// <summary>
    /// Contorno fechado nos dois planos do corte: <see cref="Lower"/> no plano principal (base) e <see cref="Upper"/>
    /// no plano de cima, casados elemento a elemento (mesmo número e mesmo tipo). É o que o ISO de 4 eixos da CUT 20
    /// carrega: cada bloco leva o elemento de baixo e o de cima (docs/PLANO_WEDM_CAM.md, seção 2).
    /// O contorno começa e termina no ponto de entrada do fio.
    /// </summary>
    public sealed class TwoPlaneContour
    {
        public const double ClosureTolerance = 1e-6;

        public TwoPlaneContour(IEnumerable<Segment> lower, IEnumerable<Segment> upper) : this(lower, upper, false) { }

        /// <summary><paramref name="open"/> = perfil aberto (corte a partir da borda da chapa): as pontas não se ligam.</summary>
        public TwoPlaneContour(IEnumerable<Segment> lower, IEnumerable<Segment> upper, bool open)
        {
            Open = open;
            Lower = lower.Select(s => s.Clone()).ToList();
            Upper = upper.Select(s => s.Clone()).ToList();
            Validate();
        }

        /// <summary>Perfil aberto: começa numa ponta e termina na outra (amostras 15335.211, "Perfil Aberto" do Pitágoras).</summary>
        public bool Open { get; }

        public List<Segment> Lower { get; }
        public List<Segment> Upper { get; }
        public int Count { get { return Lower.Count; } }

        public double LowerLength { get { return Lower.Sum(s => s.Length); } }
        public double UpperLength { get { return Upper.Sum(s => s.Length); } }

        /// <summary>
        /// Furo ou pino cilíndrico/cônico: um círculo em cada plano, com a entrada no ângulo
        /// <paramref name="entryAngleDeg"/> (90° = ponto de Y máximo, como na amostra do Pitágoras).
        /// </summary>
        public static TwoPlaneContour Circles(Point2 lowerCenter, double lowerRadius, Point2 upperCenter, double upperRadius,
            double entryAngleDeg = 90, bool clockwise = true)
        {
            double a = entryAngleDeg * Math.PI / 180;
            var pl = Point2.Polar(lowerCenter, lowerRadius, a);
            var pu = Point2.Polar(upperCenter, upperRadius, a);
            return new TwoPlaneContour(
                new[] { Segment.Arc(pl, pl, lowerCenter, clockwise) },
                new[] { Segment.Arc(pu, pu, upperCenter, clockwise) });
        }

        void Validate()
        {
            if (Lower.Count == 0)
                throw new ArgumentException("Contorno vazio.");
            if (Lower.Count != Upper.Count)
                throw new ArgumentException("Base e topo com números de elementos diferentes (" + Lower.Count + " x " + Upper.Count +
                                            "). A 1ª versão não sincroniza contornos diferentes.");
            for (int i = 0; i < Lower.Count; i++)
            {
                if (Lower[i].Kind != Upper[i].Kind)
                    throw new ArgumentException("Elemento " + (i + 1) + ": base " + Lower[i].Kind + " e topo " + Upper[i].Kind + ".");
                if (Lower[i].Kind == SegmentKind.Rapid)
                    throw new ArgumentException("Elemento " + (i + 1) + ": movimento rápido não faz parte de um contorno.");
            }
            CheckChain(Lower, "base", Open);
            CheckChain(Upper, "topo", Open);
        }

        static void CheckChain(List<Segment> plane, string name, bool open)
        {
            for (int i = 0; i < (open ? plane.Count - 1 : plane.Count); i++)
            {
                var next = plane[(i + 1) % plane.Count];
                if (plane[i].End.DistanceTo(next.Start) > ClosureTolerance)
                    throw new ArgumentException("Contorno da " + name + " aberto entre os elementos " + (i + 1) + " e " +
                                                ((i + 1) % plane.Count + 1) + ".");
            }
        }
    }
}
