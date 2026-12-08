using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Forma de uma face de peça torneada, pela geometria analítica do Solid Edge.</summary>
    public enum RevolvedKind { Other = 0, Plane, Cylinder, Cone, Torus }

    /// <summary>
    /// Uma face da peça torneada, já no sistema do EIXO: <see cref="Z0"/>/<see cref="Z1"/> são as
    /// posições ao longo do eixo (mm, Z0 ≤ Z1) e <see cref="R0"/>/<see cref="R1"/> o raio em cada
    /// uma delas. Plano perpendicular ao eixo tem Z0 = Z1 e R0/R1 = raio interno/externo do anel.
    /// </summary>
    public sealed class RevolvedFace
    {
        public int Id { get; set; }
        public RevolvedKind Kind { get; set; }
        public double Z0 { get; set; }
        public double Z1 { get; set; }
        public double R0 { get; set; }
        public double R1 { get; set; }
        /// <summary>Raio do tubo (toro = arredondamento).</summary>
        public double MinorRadius { get; set; }
        /// <summary>Toro: raio do círculo dos centros do tubo e a posição dele no eixo (mm).</summary>
        public double MajorRadius { get; set; }
        public double CenterZ { get; set; }
        /// <summary>Meio-ângulo do cone em graus (0° = cilindro, 90° = plano).</summary>
        public double HalfAngleDeg { get; set; }
        /// <summary>Normal apontando para FORA do eixo: face de eixo (true) ou de furo (false).</summary>
        public bool External { get; set; } = true;
        /// <summary>Plano: para que lado do eixo a normal (que sai do material) aponta — +1, −1 ou 0 se ilegível.</summary>
        public int AxialFacing { get; set; }
        public string StyleName { get; set; }
        public FinishClass Finish { get; set; }

        public double Length => Z1 - Z0;
        public double RMax => Math.Max(R0, R1);

        /// <summary>Chanfro: cone a ~45° com perna curta. Recebe cota de chanfro, não de diâmetro.</summary>
        public bool IsChamfer(double maxLegMm) =>
            Kind == RevolvedKind.Cone && Math.Abs(HalfAngleDeg - 45) < 1.0 && Length <= maxLegMm + 1e-6;

        /// <summary>Cone de pouca conicidade (saída/ajuste): cota de Ø nas duas pontas + ângulo.</summary>
        public bool IsTaper(double maxHalfAngleDeg) =>
            Kind == RevolvedKind.Cone && HalfAngleDeg > 1e-3 && HalfAngleDeg <= maxHalfAngleDeg;

        /// <summary>Arredondamento pequeno de canto: recebe cota de raio, e as pontas dele não viram estação.</summary>
        public bool IsSmallFillet(double maxRadiusMm) =>
            Kind == RevolvedKind.Torus && MinorRadius <= maxRadiusMm + 1e-6;

        public override string ToString() =>
            $"{Kind} id={Id} z=[{Z0:0.###};{Z1:0.###}] r=[{R0:0.###};{R1:0.###}]" +
            (Finish != null ? " " + Finish : "");
    }

    /// <summary>
    /// Chato: face plana PARALELA ao eixo (fresada no centro de torneamento). Não é de revolução,
    /// mas não impede o desenho de torno (Carlos, 2026-12-04): vira cota "entre chatos" na vista de topo.
    /// </summary>
    public sealed class FlatFace
    {
        public int Id { get; set; }
        /// <summary>Normal unitária no modelo, saindo do MATERIAL (perpendicular ao eixo).</summary>
        public double[] Normal { get; set; }
        /// <summary>Posição do plano ao longo da normal, a partir do eixo (mm, com sinal).</summary>
        public double Offset { get; set; }
        public string StyleName { get; set; }
        public FinishClass Finish { get; set; }
        /// <summary>Trecho do eixo que o chato ocupa (mm, pelas pontas das arestas); Z0 = Z1 = não lido.</summary>
        public double Z0 { get; set; }
        public double Z1 { get; set; }
        /// <summary>Comprimento do chato ao longo do eixo (0 = não lido): profundidade do rasgo, altura do chato.</summary>
        public double AxialLength => Z1 - Z0;

        /// <summary>Distância do eixo ao plano (mm).</summary>
        public double Distance => Math.Abs(Offset);

        public override string ToString() =>
            $"Flat id={Id} a {Distance:0.###} mm do eixo" + (Finish != null ? " " + Finish : "");
    }

    /// <summary>
    /// Para que máquina é o desenho (Carlos, 2026-12-08). <see cref="Lathe"/> cota só o que é concêntrico ao eixo
    /// e ignora o resto; <see cref="TurningCenter"/> (CDT, sem eixo Y) cota também chatos e furos axiais/radiais e
    /// aponta o que a máquina não faz.
    /// </summary>
    public enum TurningMode { Lathe = 0, TurningCenter = 1 }

    /// <summary>
    /// Furo do centro de torneamento: AXIAL (paralelo ao eixo, em qualquer raio, posicionado pelo C) ou RADIAL
    /// (perpendicular ao eixo, com a linha passando pelo centro — sem eixo Y não há furo radial deslocado).
    /// </summary>
    public sealed class CdtHole
    {
        public bool Radial { get; set; }
        /// <summary>Ø de cada trecho cilíndrico, do maior para o menor (escalonado / rebaixo).</summary>
        public List<double> Diameters { get; } = new List<double>();
        /// <summary>Profundidade de cada Ø de <see cref="Diameters"/> (mm, ao longo do furo): o rebaixo e o furo.</summary>
        public List<double> DiameterDepths { get; } = new List<double>();
        public double Diameter => Diameters.Count == 0 ? 0 : Diameters[0];
        /// <summary>Axial: distância do eixo da peça ao eixo do furo (mm). Radial: 0.</summary>
        public double AxisDistance { get; set; }
        /// <summary>Posição angular (C, graus 0–360) em torno do eixo da peça, a partir de <see cref="TurnedProfile.RefDir"/>.</summary>
        public double AngleDeg { get; set; }
        /// <summary>Axial: faixa no eixo da peça (mm). Radial: Z0 = Z1 = posição do eixo do furo.</summary>
        public double Z0 { get; set; }
        public double Z1 { get; set; }
        /// <summary>Radial: faixa a partir do centro (mm): de RIn até ROut.</summary>
        public double RIn { get; set; }
        public double ROut { get; set; }
        /// <summary>Tem ponta de broca (cone que fecha num ponto).</summary>
        public bool DrillTip { get; set; }
        /// <summary>Atravessa a peça (axial: de ponta a ponta; radial: dos dois lados do eixo).</summary>
        public bool Through { get; set; }
        /// <summary>Axial: ponta por onde entra (−1 = Z mínimo, +1 = Z máximo, 0 = passante ou interno).</summary>
        public int EntrySide { get; set; }
        /// <summary>Ponto do eixo do furo e direção (modelo, mm / unitária).</summary>
        public double[] Point { get; set; }
        public double[] Dir { get; set; }
        public List<int> FaceIds { get; } = new List<int>();
        public FinishClass Finish { get; set; }

        public double Depth => Radial ? ROut - RIn : Z1 - Z0;

        public override string ToString() =>
            Radial
                ? $"furo radial Ø{Diameter:0.###} em Z={Z0:0.###}, C={AngleDeg:0.#}°, r=[{RIn:0.###};{ROut:0.###}]{(Through ? " passante" : "")}"
                : $"furo axial Ø{Diameter:0.###} a R{AxisDistance:0.###}, C={AngleDeg:0.#}°, z=[{Z0:0.###};{Z1:0.###}]{(Through ? " passante" : "")}{(DrillTip ? " c/ ponta" : "")}";
    }

    /// <summary>A peça torneada inteira: faces no sistema do eixo, ordenáveis por Z.</summary>
    public sealed class TurnedProfile
    {
        public TurningMode Mode { get; set; } = TurningMode.Lathe;
        public List<RevolvedFace> Faces { get; } = new List<RevolvedFace>();
        /// <summary>Chatos (planos paralelos ao eixo) — não entram em <see cref="Faces"/>. Só no CDT.</summary>
        public List<FlatFace> Flats { get; } = new List<FlatFace>();
        /// <summary>Furos axiais e radiais (só no CDT).</summary>
        public List<CdtHole> Holes { get; } = new List<CdtHole>();
        /// <summary>CDT: faces de fresamento na face por C+X (fundo de bolsão, canto de rasgo) — ainda sem cota automática.</summary>
        public List<string> FaceMilled { get; } = new List<string>();
        /// <summary>CDT: o que a máquina não faz (parede com saída, superfície livre, furo deslocado/inclinado).</summary>
        public List<string> OutOfLimits { get; } = new List<string>();
        /// <summary>Torno: o que não é concêntrico ao eixo e por isso não é cotado.</summary>
        public List<string> Ignored { get; } = new List<string>();
        /// <summary>Motivo que impede o desenho (nenhuma face de revolução). Vazio = dá para desenhar.</summary>
        public List<string> Rejected { get; } = new List<string>();
        /// <summary>
        /// Torno: normal do chato que não é cotado. A vista lateral continua olhando de frente para ele — senão a
        /// silhueta de cima cai no chato e o chanfro/Ø não são achados (14862.100). Null = sem preferência.
        /// </summary>
        public double[] PreferredView { get; set; }
        /// <summary>Direção de C = 0° (perpendicular ao eixo, unitária): o eixo do modelo mais perpendicular ao da peça.</summary>
        public double[] RefDir { get; set; } = { 1, 0, 0 };
        /// <summary>Faces internas concêntricas (furo, alojamento): o que vai para a vista em corte.</summary>
        public IEnumerable<RevolvedFace> InternalFaces => Faces.Where(f => !f.External && f.Kind != RevolvedKind.Plane);
        /// <summary>Há detalhe que o desenho não cota (vai a nota "demais detalhes conforme 3D").</summary>
        public bool HasUndrawn => Ignored.Count > 0 || OutOfLimits.Count > 0 || FaceMilled.Count > 0;
        /// <summary>Eixo da peça no sistema do modelo (unitário) e um ponto dele, em mm.</summary>
        public double[] AxisDir { get; set; } = { 0, 0, 1 };
        public double[] AxisPoint { get; set; } = { 0, 0, 0 };

        public double ZMin => Faces.Count == 0 ? 0 : Faces.Min(f => f.Z0);
        public double ZMax => Faces.Count == 0 ? 0 : Faces.Max(f => f.Z1);
        public double RMax => Faces.Count == 0 ? 0 : Faces.Max(f => f.RMax);
        public double Length => ZMax - ZMin;
        public bool IsTurned => Faces.Count > 0 && Rejected.Count == 0;
    }
}
