using System.Collections.Generic;
using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Plano das cotas da vista plana de chapa (planificada da dobra / chapa plana), sem Solid Edge:
    /// furos, recortes e dobras em linha de base a partir das bordas (Carlos, 2026-12-07).
    /// Coordenadas em METROS da folha, escala 1 (= tamanho real).
    /// </summary>
    public class SheetDimPlanTests
    {
        private static SheetLine L(double x1, double y1, double x2, double y2, int edge = 1) =>
            new SheetLine { X1 = x1 / 1000, Y1 = y1 / 1000, X2 = x2 / 1000, Y2 = y2 / 1000, EdgeType = edge };

        private static SheetCircle C(double cx, double cy, double d) => new SheetCircle { CX = cx / 1000, CY = cy / 1000, R = d / 2000 };

        private static List<SheetLine> Rect(double w, double h) => new List<SheetLine>
        { L(0, 0, w, 0), L(w, 0, w, h), L(w, h, 0, h), L(0, h, 0, 0) };

        private static List<double> Mm(SheetDimPlan.Plan p, SheetDimRow row) =>
            p.Dims.Where(d => d.Row == row && d.Kind != SheetDimKind.Diameter).OrderBy(d => d.Level)
             .Select(d => System.Math.Round(d.ExpectedM * 1000, 2)).ToList();

        [Fact]
        public void Furos_posicao_distinta_e_um_diametro_por_grupo()
        {
            var circles = new List<SheetCircle> { C(20, 25, 10), C(80, 25, 10), C(50, 40, 6) };
            var p = SheetDimPlan.Flat(Rect(100, 50), circles, 1);
            Assert.Equal(new List<double> { 100 }, Mm(p, SheetDimRow.Above));             // só o comprimento
            Assert.Equal(new List<double> { 20, 50, 80 }, Mm(p, SheetDimRow.Below));       // X dos centros
            Assert.Equal(new List<double> { 25, 40, 50 }, Mm(p, SheetDimRow.Left));        // Y distintos + largura por fora
            var dia = p.Dims.Where(d => d.Kind == SheetDimKind.Diameter).Select(d => d.Name).ToList();
            Assert.Equal(new List<string> { "Ø6", "2x Ø10" }, dia);
            var furo = p.Dims.First(d => d.Kind == SheetDimKind.LineToCenter && d.Row == SheetDimRow.Below);
            Assert.Equal(0.080, furo.AlternateM, 9);                                       // L − x também vale
        }

        [Fact]
        public void Dobras_e_recorte_acima_alivio_ignorado()
        {
            var ls = Rect(100, 50);
            ls.Add(L(10, 0, 10, 50, SheetDimPlan.EdgeBend));
            ls.Add(L(90, 0, 90, 50, SheetDimPlan.EdgeBend));
            ls.Add(L(11.5, 50, 11.5, 48));       // alívio da dobra a 10: não cota
            ls.Add(L(40, 50, 40, 45));           // recorte de 5 mm: cota
            var p = SheetDimPlan.Flat(ls, null, 1);
            Assert.Equal(new List<double> { 10, 40, 90, 100 }, Mm(p, SheetDimRow.Above));
            Assert.StartsWith("recorte", p.Dims.First(d => d.Row == SheetDimRow.Above && d.Level == 1).Name);
            Assert.Equal(4, p.Rows(SheetDimRow.Above));
        }

        [Fact]
        public void Dobra_e_degrau_no_mesmo_lugar_viram_uma_cota_de_dobra()
        {
            var ls = Rect(100, 50);
            ls.Add(L(0, 30, 100, 30, SheetDimPlan.EdgeBend));
            ls.Add(L(60, 30, 100, 30));          // degrau do contorno na mesma altura da dobra
            var p = SheetDimPlan.Flat(ls, null, 1);
            var right = p.Dims.Where(d => d.Row == SheetDimRow.Right).ToList();
            Assert.Single(right);
            Assert.StartsWith("dobra", right[0].Name);
        }

        [Fact]
        public void Tampa_com_degraus_cota_cada_degrau_uma_vez()
        {
            // contorno da TAMPA DO TANQUE (788 × 338, dois degraus no lado de cima)
            var ls = new List<SheetLine>
            {
                L(0, 0, 788, 0), L(788, 0, 788, 300), L(788, 300, 760, 300), L(760, 300, 760, 338),
                L(760, 338, 400, 338), L(400, 338, 400, 280), L(400, 280, 350, 280), L(350, 280, 350, 300),
                L(350, 300, 0, 300), L(0, 300, 0, 0),
            };
            var p = SheetDimPlan.Flat(ls, new List<SheetCircle> { C(60, 60, 30) }, 1);
            Assert.Equal(new List<double> { 350, 400, 760, 788 }, Mm(p, SheetDimRow.Above));
            Assert.Equal(new List<double> { 280, 300 }, Mm(p, SheetDimRow.Right));
            Assert.Equal(new List<double> { 60, 338 }, Mm(p, SheetDimRow.Left));
        }
    }
}
