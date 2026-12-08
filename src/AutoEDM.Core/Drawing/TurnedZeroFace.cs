using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>
    /// A face "zero" do Desenho 2D (Torno) (Carlos, 2026-10-29): a face plana de onde partem as cotas
    /// de comprimento. Na vista lateral ela fica virada para a DIREITA, como a peça vista do torno
    /// (placa à esquerda, ferramenta faceando à direita). Candidatas: as faces planas perpendiculares
    /// ao eixo — as pontas e os ressaltos.
    /// </summary>
    public static class TurnedZeroFace
    {
        private const double Eps = 0.01;
        private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>
        /// Faces planas da peça na ordem da lista da janela (Carlos, 2026-12-08): as mais REMOTAS primeiro — as duas
        /// pontas, depois os ressaltos da ponta para o meio —, sempre com o lado de MENOR Ø na frente; na mesma
        /// altura, a face maior antes.
        /// </summary>
        public static List<RevolvedFace> Candidates(TurnedProfile p)
        {
            var planes = p.Faces.Where(f => f.Kind == RevolvedKind.Plane).ToList();
            int small = SmallSide(p, planes);
            double half = (p.ZMax - p.ZMin) / 2, mid = (p.ZMin + p.ZMax) / 2;
            return planes.OrderBy(f => Math.Round(half - Math.Abs(f.Z0 - mid), 2))   // distância à ponta mais perto
                         .ThenBy(f => Math.Sign(f.Z0 - mid) == small ? 0 : 1)
                         .ThenByDescending(f => f.R1).ToList();
        }

        /// <summary>
        /// Lado (+1 = Z máximo) de menor Ø: o da maior face plana em cada ponta (o chanfro de 0,5 do 14862.100 já
        /// decide). Empate: a ponta oposta à cabeça.
        /// </summary>
        private static int SmallSide(TurnedProfile p, List<RevolvedFace> planes)
        {
            double atMin = planes.Where(f => Math.Abs(f.Z0 - p.ZMin) < Eps).Select(f => f.R1).DefaultIfEmpty(double.MaxValue).Max();
            double atMax = planes.Where(f => Math.Abs(f.Z0 - p.ZMax) < Eps).Select(f => f.R1).DefaultIfEmpty(double.MaxValue).Max();
            if (Math.Abs(atMin - atMax) > 0.001) return atMin < atMax ? -1 : +1;
            return TurnedDrawingBuilder.HeadAtMaxZ(p) ? -1 : +1;
        }

        /// <summary>Sem escolha: a 1ª da lista (a ponta do lado de menor Ø, a maior face nela). Null = peça sem face plana.</summary>
        public static RevolvedFace Default(TurnedProfile p) => Candidates(p).FirstOrDefault();

        /// <summary>A face plana de <paramref name="id"/>; null se não for uma das candidatas.</summary>
        public static RevolvedFace Find(TurnedProfile p, int id) =>
            p.Faces.FirstOrDefault(f => f.Kind == RevolvedKind.Plane && f.Id == id);

        /// <summary>
        /// Para que lado do eixo (+1 = Z crescente) a face zero olha — é esse lado que vai para a
        /// direita na vista. Ponta da peça olha para fora dela; ressalto, pela normal lida do 3D
        /// (sem ela, para a ponta mais perto).
        /// </summary>
        public static int Facing(TurnedProfile p, RevolvedFace zero)
        {
            if (Math.Abs(zero.Z0 - p.ZMax) < Eps) return +1;
            if (Math.Abs(zero.Z0 - p.ZMin) < Eps) return -1;
            if (zero.AxialFacing != 0) return zero.AxialFacing;
            return zero.Z0 >= (p.ZMin + p.ZMax) / 2 ? +1 : -1;
        }

        /// <summary>Texto da face para a lista: onde está, o anel que ela forma e a cor.</summary>
        public static string Describe(TurnedProfile p, RevolvedFace f)
        {
            // "cabeça" = o lado de Ø maior, pelo mesmo critério da ordem da lista
            bool headAtMax = SmallSide(p, p.Faces.Where(x => x.Kind == RevolvedKind.Plane).ToList()) < 0;
            double headEnd = headAtMax ? p.ZMax : p.ZMin, tipEnd = headAtMax ? p.ZMin : p.ZMax;
            string where;
            if (Math.Abs(f.Z0 - tipEnd) < Eps) where = "Ponta oposta à cabeça";
            else if (Math.Abs(f.Z0 - headEnd) < Eps) where = "Ponta da cabeça (Ø maior)";
            else
            {
                bool towardHead = Facing(p, f) == (headAtMax ? +1 : -1);
                where = $"Ressalto a {N(Math.Abs(f.Z0 - tipEnd))} da ponta, virado para " +
                        (towardHead ? "a cabeça" : "a ponta");
            }
            string ring = f.R0 > Eps ? $"anel Ø{N(2 * f.R0)}–Ø{N(2 * f.R1)}" : $"Ø{N(2 * f.R1)}";
            return $"{where} — {ring}" + (f.Finish != null ? $" ({f.Finish.ColorName})" : "") + $"  [face {f.Id}]";
        }

        private static string N(double v) => v.ToString("0.##", Br);
    }
}
