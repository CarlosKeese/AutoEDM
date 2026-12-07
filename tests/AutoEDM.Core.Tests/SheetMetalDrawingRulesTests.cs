using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Regras puras do "Des. 2D" › Chaparia, sem Solid Edge: a escala do A3 e a ordem dos cliques das cotas
    /// entre linhas paralelas (medidas reais da 502.02 e da 501.02 do SaltSpray, 2026-11-12).
    /// </summary>
    public class SheetMetalDrawingRulesTests
    {
        private const double A3W = 0.420, A3H = 0.297;

        private static SheetLine L(double x1, double y1, double x2, double y2) => new SheetLine { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };

        [Fact]
        public void Escala_502_02_cabe_em_1_1_com_as_cotas()
        {
            // planificada 192,43 × 30 (2 dobras + comprimento acima, largura à esquerda); dobrada 118,4 × 41,8 × 30.
            // A regra antiga dava 1:2 (planificada limitada a 22 % da altura); com as fileiras contadas, 1:1 cabe.
            Assert.Equal(1, SheetMetalDrawingRules.ChooseScale(0.19243, 0.030, 0.1184, 0.0418, 0.030, 3, 0, 1, 0, A3W, A3H));
        }

        [Fact]
        public void Escala_peca_pequena_sobe()
        {
            // 502.03: 30 × 20 → 2:1 (em 5:1 a dobrada com a lateral passa do carimbo)
            Assert.Equal(2, SheetMetalDrawingRules.ChooseScale(0.030, 0.020, 0.030, 0.020, 0.020, 2, 0, 1, 0, A3W, A3H));
        }

        [Fact]
        public void Escala_chapa_grande_desce_ate_caber()
        {
            // 801.00: 730 × 680 → 1:10 (1:8 ainda estoura a dobrada com a lateral)
            Assert.Equal(0.1, SheetMetalDrawingRules.ChooseScale(0.730, 0.680, 0.730, 0.680, 0.680, 2, 0, 1, 0, A3W, A3H));
        }

        [Fact]
        public void Mais_fileiras_de_cota_baixam_a_escala()
        {
            double sem = SheetMetalDrawingRules.ChooseScale(0.300, 0.290, 0.180, 0.063, 0.178, 1, 0, 1, 0, A3W, A3H);
            double com = SheetMetalDrawingRules.ChooseScale(0.300, 0.290, 0.180, 0.063, 0.178, 9, 6, 6, 6, A3W, A3H);
            Assert.True(com <= sem);
        }

        [Fact]
        public void Linhas_verticais_clicadas_na_mesma_altura()
        {
            // ponta da planificada (x = 82,1 mm) e linha de dobra (x = 112,9 mm), ambas de 208,8 a 218,8 mm
            var ponta = L(0.0821, 0.2088, 0.0821, 0.2188);
            var dobra = L(0.1129, 0.2213, 0.1129, 0.2063);
            DimPick p = SheetMetalDrawingRules.PickOrder(ponta, dobra).First();
            Assert.Equal(p.AY, p.BY, 9);
            Assert.InRange(p.AY, 0.2088, 0.2188);
            Assert.False(p.AKey || p.BKey);
        }

        [Fact]
        public void Linhas_horizontais_clicadas_na_mesma_abscissa_da_sobreposicao()
        {
            var baixo = L(0.040, 0.10, 0.100, 0.10);
            var cima = L(0.060, 0.14, 0.120, 0.14);
            DimPick p = SheetMetalDrawingRules.PickOrder(baixo, cima).First();
            Assert.Equal(p.AX, p.BX, 9);
            Assert.InRange(p.AX, 0.060, 0.100);
        }

        [Fact]
        public void Reserva_linha_ate_ponto_nunca_ponto_com_ponto()
        {
            var a = L(0, 0, 0, 0.01);
            var b = L(0.05, 0, 0.05, 0.01);
            var pares = SheetMetalDrawingRules.PickOrder(a, b);
            Assert.True(pares.Count >= 5);
            Assert.DoesNotContain(pares, p => p.AKey && p.BKey);
            Assert.Contains(pares, p => p.BKey && !p.AKey);
            Assert.Contains(pares, p => p.AKey && !p.BKey);
        }

        [Fact]
        public void Abas_em_U_nao_se_sobrepoem_a_base()
        {
            // topo das abas fora do vão da base: a altura vai para a lateral
            var base_ = L(0.050, 0.10, 0.090, 0.10);
            var aba = L(0.030, 0.14, 0.048, 0.14);
            Assert.False(SheetMetalDrawingRules.OverlapAcross(base_, aba));
            Assert.True(SheetMetalDrawingRules.OverlapAcross(base_, L(0.060, 0.14, 0.080, 0.14)));
        }

        [Fact]
        public void Conjunto_vai_para_a_direita_ate_25_mm()
        {
            // BASE em 1:4: planificada 77,4 mm + 4 fileiras à esquerda + 2 à direita sobra muito → 25 mm (o Carlos moveu ~25)
            Assert.Equal(0.025, SheetMetalDrawingRules.ShiftRight(0.0774 + 0.037 + 0.023, A3W), 6);
            // chapa que já ocupa a coluna inteira não anda
            Assert.Equal(0.0, SheetMetalDrawingRules.ShiftRight(0.26, A3W), 6);
        }

        [Fact]
        public void Isometrica_entre_o_carimbo_e_a_tabela()
        {
            double top = SheetMetalDrawingRules.TableBottom(6, A3H);   // 6 dobras → 7 linhas
            Assert.Equal(0.86 * A3H - 7 * 0.0086, top, 6);
            double[] box = SheetMetalDrawingRules.IsoBox(A3W, A3H, top);
            Assert.Equal(A3W - 0.015, box[2], 6);                      // alinhada à direita
            Assert.Equal(0.222 * A3H, box[1], 6);                      // logo acima do carimbo
            Assert.Equal(top - 0.008, box[3], 6);
            Assert.True(box[2] - box[0] > 0.10);                      // cabe a iso do BASE em 1:3 (~84 mm)
        }

        [Theory]
        // perfil U 118,4 × 41,8 × 30 com dobras de 30: altura do perfil 41,8, profundidade 30
        [InlineData(0.0418, 0.030, 0.030, 0.0418, 0.030)]
        // caixa BASE 178 × 178 × 63 com dobras de ~172: altura 63, profundidade 178
        [InlineData(0.178, 0.063, 0.172, 0.063, 0.178)]
        // sem dobra: altura = o médio, profundidade = o menor
        [InlineData(0.050, 0.020, 0.0, 0.050, 0.020)]
        public void Perfil_dobrado_pela_linha_de_dobra(double mid, double shortSide, double bend, double height, double depth)
        {
            SheetMetalDrawingRules.FoldProfile(mid, shortSide, bend, out double h, out double d);
            Assert.Equal(height, h, 6);
            Assert.Equal(depth, d, 6);
        }
    }
}
