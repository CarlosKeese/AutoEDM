using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Uma cota de chato: entre dois planos paralelos (B != null) ou do eixo até o plano.</summary>
    public sealed class FlatSpec
    {
        public FlatFace A { get; set; }
        public FlatFace B { get; set; }
        /// <summary>Valor da cota (mm).</summary>
        public double Value { get; set; }
        /// <summary>Material ENTRE os dois planos (entre chatos, coluna de eixos); false = rasgo (coluna de furos).</summary>
        public bool External { get; set; } = true;
        public FinishClass Finish => A?.Finish ?? B?.Finish;

        public override string ToString() =>
            B != null ? $"{Value:0.###} {(External ? "entre chatos" : "largura do rasgo")} (faces {A.Id} e {B.Id})"
                      : $"{Value:0.###} do eixo ao chato (face {A.Id})";
    }

    /// <summary>
    /// O que cotar nos chatos de uma peça torneada (Carlos, 2026-12-04: peça com chatos também se
    /// faz no centro de torneamento). Pares de planos paralelos de normais opostas viram UMA cota
    /// entre eles; chato sem par, cota do eixo ao plano. Valores iguais (sextavado) saem uma vez só.
    /// </summary>
    public static class FlatPlan
    {
        private const double ParallelTol = 1e-4;

        public static List<FlatSpec> Build(TurnedProfile profile)
        {
            var specs = new List<FlatSpec>();
            var used = new HashSet<FlatFace>();
            List<FlatFace> flats = profile.Flats.OrderBy(f => f.Id).ToList();

            foreach (FlatFace a in flats)
            {
                if (used.Contains(a)) continue;
                FlatFace b = flats.Where(o => !ReferenceEquals(o, a) && !used.Contains(o) && Dot(a.Normal, o.Normal) < -1 + ParallelTol)
                                  .FirstOrDefault();
                used.Add(a);
                if (b != null)
                {
                    used.Add(b);
                    // Offset de b medido na normal de b = −normal de a. Na normal de a: −b.Offset.
                    double gap = a.Offset - (-b.Offset);
                    // As normais saem do material: material entre os planos quando a normal de a
                    // aponta para longe de b (gap > 0).
                    specs.Add(new FlatSpec { A = a, B = b, Value = Math.Abs(gap), External = gap > 0 });
                }
                else specs.Add(new FlatSpec { A = a, Value = a.Distance });
            }

            // Sextavado: três pares com o mesmo valor e a mesma cor = uma cota.
            return specs.GroupBy(s => (Math.Round(s.Value, 3), s.B != null, s.External, s.Finish?.ToString()))
                        .Select(g => g.First()).ToList();
        }

        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    }
}
