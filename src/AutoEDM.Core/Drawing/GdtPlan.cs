using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Característica geométrica (ISO 1101) que o desenho automático usa.</summary>
    public enum GdtSymbol { Cylindricity, Flatness, Perpendicularity, Parallelism, CircularRunout, Position }

    /// <summary>Um quadro de controle: a face, a característica, o valor e a referência (null = forma).</summary>
    public sealed class GdtFrame
    {
        public RevolvedFace Face { get; set; }
        public GdtSymbol Symbol { get; set; }
        public double Tolerance { get; set; }
        public string Datum { get; set; }
        /// <summary>Zona cilíndrica (Ø antes do valor): posição do eixo de um cilindro.</summary>
        public bool DiameterZone { get; set; }

        public override string ToString()
        {
            string t = (DiameterZone ? "Ø" : "") + Tolerance.ToString("0.0##", CultureInfo.GetCultureInfo("pt-BR"));
            return Datum == null ? $"{Name(Symbol)} {t}" : $"{Name(Symbol)} {t} | {Datum}";
        }

        public static string Name(GdtSymbol s)
        {
            switch (s)
            {
                case GdtSymbol.Cylindricity: return "cilindricidade";
                case GdtSymbol.Flatness: return "planeza";
                case GdtSymbol.Perpendicularity: return "perpendicularidade";
                case GdtSymbol.Parallelism: return "paralelismo";
                case GdtSymbol.Position: return "posição";
                default: return "batimento circular";
            }
        }
    }

    /// <summary>
    /// GD&amp;T da peça torneada, decidido pelas cores. O desenho à mão do Carlos não tinha GD&amp;T
    /// ("faltava", 2026-10-19); a regra vem da nota da tabela da ferramentaria: "Tolerâncias de
    /// forma e posição = 0,01 mm (sempre que possível)".
    ///
    /// Desde 2026-10-20 o controle é só TOLERÂNCIA DE POSIÇÃO (pedido do Carlos, no lugar de
    /// cilindricidade, perpendicularidade, batimento e paralelismo):
    /// • Só as faces de PRECISÃO recebem quadro — as cores de ajuste/fechamento de faixa
    ///   apertada (10, 11, 15, 16, 17, 19 e as de Ra de erosão). Vedação (±0,1), água (±0,2) e
    ///   folgas não pedem forma nem posição.
    /// • Referência A = eixo do cilindro de precisão de maior área (o ajuste que centra a peça).
    /// • Referência B = face plana de precisão de maior área (o encosto/fechamento).
    ///   As referências levam só o símbolo, sem quadro.
    /// • Demais cilindros de precisão: posição Ø0,01 a A (zona cilíndrica no eixo); cones: posição 0,01 a A.
    /// • Demais planos de precisão: posição 0,01 a B.
    /// Sem cilindro de precisão não há A (e nada que dependa dele); sem plano de precisão não há B.
    /// </summary>
    public sealed class GdtPlan
    {
        public const double DefaultTolerance = 0.01;
        private static readonly HashSet<string> PrecisionCodes =
            new HashSet<string> { "10", "11", "15", "16", "17", "19", "Ra" };

        public RevolvedFace DatumA { get; private set; }
        public RevolvedFace DatumB { get; private set; }
        public List<GdtFrame> Frames { get; } = new List<GdtFrame>();

        public static bool IsPrecision(RevolvedFace f) =>
            f?.Finish != null && !f.Finish.NeedsReview && PrecisionCodes.Contains(f.Finish.Code);

        /// <param name="zeroZ">Z da face zero do desenho: a referência B é ela quando é de precisão (Carlos, 14862.100,
        /// 2026-12-08: as cotas no eixo partem dela, então o B vai nela, e não na maior face plana).</param>
        public static GdtPlan Build(TurnedProfile profile, double tolerance = DefaultTolerance, double? zeroZ = null)
        {
            var g = new GdtPlan();
            // Fundo de furo cego (plano no meio da peça que chega ao eixo) não leva quadro: o Carlos tirou o do Z=6,841.
            List<RevolvedFace> precise = profile.Faces.Where(IsPrecision).Where(f => !IsBoreBottom(f, profile)).ToList();

            g.DatumA = precise.Where(f => f.Kind == RevolvedKind.Cylinder).OrderByDescending(Area).FirstOrDefault();
            var planes = precise.Where(f => f.Kind == RevolvedKind.Plane).ToList();
            g.DatumB = (zeroZ.HasValue ? planes.Where(f => Math.Abs(f.Z0 - zeroZ.Value) < 0.01).OrderByDescending(Area).FirstOrDefault() : null)
                       ?? planes.OrderByDescending(Area).FirstOrDefault();

            // Face plana partida em pedaços (rasgos, cavidade: 6 na 14862.100) é UMA face no desenho: um quadro por Z,
            // e nenhum no mesmo Z da referência B.
            var planeZ = new List<double>();
            if (g.DatumB != null) planeZ.Add(g.DatumB.Z0);
            foreach (RevolvedFace f in precise)
            {
                if (ReferenceEquals(f, g.DatumA) || ReferenceEquals(f, g.DatumB)) continue;
                if (f.Kind == RevolvedKind.Plane)
                {
                    if (planeZ.Any(z => Math.Abs(z - f.Z0) < 0.01)) continue;
                    planeZ.Add(f.Z0);
                }
                if ((f.Kind == RevolvedKind.Cylinder || f.Kind == RevolvedKind.Cone) && g.DatumA != null)
                {
                    g.Frames.Add(new GdtFrame { Face = f, Symbol = GdtSymbol.Position, Tolerance = tolerance, Datum = "A",
                                                DiameterZone = f.Kind == RevolvedKind.Cylinder });
                }
                else if (f.Kind == RevolvedKind.Plane && g.DatumB != null)
                {
                    g.Frames.Add(new GdtFrame { Face = f, Symbol = GdtSymbol.Position, Tolerance = tolerance, Datum = "B" });
                }
            }
            return g;
        }

        /// <summary>Plano entre as pontas que chega ao eixo: só pode ser o fundo de um furo cego.</summary>
        public static bool IsBoreBottom(RevolvedFace f, TurnedProfile p) =>
            f.Kind == RevolvedKind.Plane && f.R0 < 1e-3 && f.Z0 > p.ZMin + 0.01 && f.Z0 < p.ZMax - 0.01;

        /// <summary>Área da face (mm²) — só para escolher a referência, então aproximada.</summary>
        public static double Area(RevolvedFace f)
        {
            switch (f.Kind)
            {
                case RevolvedKind.Plane: return Math.PI * Math.Abs(f.R1 * f.R1 - f.R0 * f.R0);
                case RevolvedKind.Cylinder: return 2 * Math.PI * f.R0 * f.Length;
                case RevolvedKind.Cone: return Math.PI * (f.R0 + f.R1) * Math.Sqrt(f.Length * f.Length + (f.R1 - f.R0) * (f.R1 - f.R0));
                default: return 0;
            }
        }
    }
}
