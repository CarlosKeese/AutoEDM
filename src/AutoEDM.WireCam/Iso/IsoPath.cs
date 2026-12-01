using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>Um movimento do fio lido do ISO: o trecho na base e o trecho em cima, com o estado da máquina naquele ponto.</summary>
    public sealed class IsoMove
    {
        public int SourceLine { get; set; }
        public int? BlockNumber { get; set; }
        public Segment Lower { get; set; }
        public Segment Upper { get; set; }
        public Compensation Compensation { get; set; }
        /// <summary>Registrador do offset em uso (H001 → 1), ou -1.</summary>
        public int OffsetRegister { get; set; } = -1;
        /// <summary>Último código C em vigor (regime de corte; hipótese, ver o plano), ou -1.</summary>
        public int Condition { get; set; } = -1;
        /// <summary>Houve M00 (parada para o operador) desde o movimento anterior.</summary>
        public bool StopBefore { get; set; }
    }

    /// <summary>O caminho do fio interpretado a partir do ISO.</summary>
    public sealed class IsoPath
    {
        public List<IsoMove> Moves { get; } = new List<IsoMove>();

        /// <summary>Códigos que o interpretador não conhece ou situações fora do formato previsto. Não param a leitura.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>O programa terminou em M02/M30.</summary>
        public bool Ended { get; set; }
    }
}
