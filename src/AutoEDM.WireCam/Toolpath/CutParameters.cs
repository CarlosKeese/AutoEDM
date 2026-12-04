using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Toolpath
{
    /// <summary>
    /// Como cortar um contorno: partida, entrada/saída, ponte e passadas. Os padrões vêm do perfil
    /// (seção "Cut" do JSON) e reproduzem a amostra do Pitágoras; cada peça pode mudar o que quiser.
    /// </summary>
    public sealed class CutParameters
    {
        /// <summary>Furo de partida (mesmo XY nos dois planos: o furo é vertical).</summary>
        public double StartX { get; set; }
        public double StartY { get; set; }

        /// <summary>Lado do fio em relação ao avanço: Right = G42. Furo percorrido em sentido horário pede Right.</summary>
        public Compensation Side { get; set; } = Compensation.Right;

        /// <summary>Raio do arco de entrada e de saída, tangente ao contorno (mm).</summary>
        public double LeadRadius { get; set; } = 0.5;

        /// <summary>Comprimento da ponte que segura o miolo, medido no plano de contorno mais longo (mm). 0 = sem ponte.</summary>
        public double BridgeLength { get; set; } = 1.0;

        /// <summary>
        /// Arco com varredura maior que isto é dividido ao meio (a volta inteira sai em duas meias-voltas,
        /// como na amostra). Hipótese: limite do controle ou costume do Pitágoras.
        /// </summary>
        public double MaxArcSweepDegrees { get; set; } = 180;

        /// <summary>
        /// Em quantas partes a volta inteira sai: 4 (quartos) nas amostras 2D 15335.201/203 e 15405.203; a 15335.109 veio em 2.
        /// Arco que não é volta inteira fica inteiro até <see cref="MaxArcSweepDegrees"/> (a 15335.211 tem um de 180°).
        /// </summary>
        public int FullCircleParts { get; set; } = 4;

        /// <summary>Perfil aberto: entrada e saída na direção da corda, além de cada ponta (mm). 2 na 15335.211 cut01, 0,01 na cut02.</summary>
        public double OpenLeadLength { get; set; } = 2.0;

        /// <summary>Perfil aberto: as retas de entrada e saída sem offset (H000), como a 15335.211 cut01; a cut02 entra já com H00n.</summary>
        public bool OpenLeadWithoutOffset { get; set; } = true;

        public List<PassParameters> Passes { get; set; } = new List<PassParameters>
        {
            new PassParameters { Condition = 1, Offset = 1, Bridge = true },
            new PassParameters { Condition = 2, Offset = 2 },
            new PassParameters { Condition = 3, Offset = 3 },
        };

        public Point2 Start { get { return new Point2(StartX, StartY); } }
    }

    /// <summary>Uma passada: regime (código C) e registrador do offset (H). A ponte fica na passada que a tiver.</summary>
    public sealed class PassParameters
    {
        public int Condition { get; set; }
        public int Offset { get; set; }

        /// <summary>Para antes da ponte (M00) e corta a ponte depois. Normalmente só na 1ª passada.</summary>
        public bool Bridge { get; set; }
    }
}
