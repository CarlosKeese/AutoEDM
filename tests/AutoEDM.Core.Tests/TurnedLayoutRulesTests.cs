using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    public class TurnedLayoutRulesTests
    {
        private static readonly double[] Scales = { 10, 5, 2, 1, 0.5, 0.2, 0.1 };

        [Fact]
        public void Placa14862_CdtCabeEm2Para1NaA3()
        {
            // 14862.100 (2026-12-08): Ø52 × 14, 3 Ø no perfil, 3 grupos de furo e 3 cotas de chato — saía 1:1 com espaço sobrando
            ViewRoom side = TurnedLayoutRules.SideRoom(3, 1, 2, true);
            ViewRoom end = TurnedLayoutRules.EndRoom(3, 3, true);
            TurnedLayout l = TurnedLayoutRules.Plan(0.420, 0.297, 14, 52, side, end, Scales);
            Assert.True(l.Fits);
            Assert.Equal(2, l.Scale);
            Assert.True(l.EndCenterX < l.SideCenterX);                  // topo à esquerda da lateral
            Assert.True(l.IsoBox[2] > l.IsoBox[0] && l.IsoBox[3] > l.IsoBox[1]);
        }

        [Fact]
        public void EixoLongo_DesceAEscalaECabe()
        {
            ViewRoom side = TurnedLayoutRules.SideRoom(5, 1, 1, true);
            ViewRoom end = TurnedLayoutRules.EndRoom(0, 0, false);
            TurnedLayout l = TurnedLayoutRules.Plan(0.420, 0.297, 300, 20, side, end, Scales);
            Assert.True(l.Fits);
            Assert.True(l.Scale <= 1);
        }

        [Fact]
        public void SemFuros_FaixaDaVistaDeTopoEhEstreita()
        {
            ViewRoom com = TurnedLayoutRules.EndRoom(2, 1, true);
            ViewRoom sem = TurnedLayoutRules.EndRoom(0, 0, false);
            Assert.True(sem.Right < com.Right && sem.Left < com.Left && sem.Bottom < com.Bottom);
        }
    }
}
