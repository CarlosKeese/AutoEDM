using AutoEDM.WireCam.Fitting;
using AutoEDM.WireCam.Post;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Perfis e opções que reproduzem cada amostra do Pitágoras. O Pitágoras guarda os elementos do CAD e a entrada que o
    /// usuário escolheu: a 15335.109 veio em meias-voltas com entrada a 90°; as 2D (15335.201/203) em quartos, entrada a 0°,
    /// que é o padrão do AutoEDM.
    /// </summary>
    internal static class WedmTestProfiles
    {
        /// <summary>Meias-voltas e a usinagem sem furo, como a 15335.109.</summary>
        public static PostProfile Sample109()
        {
            var p = PostProfile.Cut20Pitagoras();
            p.Cut.MaxArcSweepDegrees = 180;
            // a 109 não tinha furo definido no Pitágoras: "( USINAGEM 0002 )" em vez de "( FURO X0.0 Y0.0 )"
            p.Program.FigureAtOrigin[1].Block = "( USINAGEM {Operation} )";
            return p;
        }

        /// <summary>Entrada no círculo a 90°, como a 15335.109.</summary>
        public static TwoPlaneOptions Entry90()
        {
            return new TwoPlaneOptions { CircleEntryAngleDeg = 90 };
        }

        /// <summary>Duas passadas (C001/H001 com ponte, C002/H002), como as amostras 2D.</summary>
        public static PostProfile TwoPasses()
        {
            var p = PostProfile.Cut20Pitagoras();
            p.Cut.Passes.RemoveAt(2);
            return p;
        }
    }
}
