using System.Collections.Generic;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Toolpath
{
    /// <summary>Um trecho do fio nos dois planos.</summary>
    public sealed class WireMove
    {
        public WireMove(Segment lower, Segment upper)
        {
            Lower = lower;
            Upper = upper;
        }

        public Segment Lower { get; }
        public Segment Upper { get; }
    }

    /// <summary>
    /// Uma passada: entrada (reta + arco), contorno, saída (arco) e volta ao furo de partida.
    /// A ponte são os últimos trechos do contorno, a partir de <see cref="BridgeStart"/>.
    /// </summary>
    public sealed class WirePass
    {
        public PassParameters Parameters { get; set; }
        public Compensation Side { get; set; }
        public List<WireMove> LeadIn { get; } = new List<WireMove>();
        public List<WireMove> Contour { get; } = new List<WireMove>();
        public List<WireMove> LeadOut { get; } = new List<WireMove>();
        public WireMove Return { get; set; }

        /// <summary>Índice em <see cref="Contour"/> onde a ponte começa, ou -1 se a passada não para na ponte.</summary>
        public int BridgeStart { get; set; } = -1;

        /// <summary>Perfil aberto com a entrada e a saída sem offset: G4x H000 na entrada e G40 H000 no fim (15335.211 cut01).</summary>
        public bool LeadWithoutOffset { get; set; }
    }

    /// <summary>O caminho completo do fio, antes do pós: independe do formato da máquina.</summary>
    public sealed class WirePath
    {
        public Point2 Start { get; set; }
        public List<WirePass> Passes { get; } = new List<WirePass>();
    }
}
