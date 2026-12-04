using System;
using System.IO;
using System.Linq;
using AutoEDM.Wedm;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// F5/F6 do CAM de fio (docs/PLANO_WEDM_CAM.md): da peça de corte CUTnn ao programa. Ouro: os programas do Pitágoras
    /// 15335.109 (cônico), 15335.201 (2D, um furo) e as duas primeiras figuras da 15335.203 (2D, 30 furos).
    /// </summary>
    public class WedmProgramTests
    {
        static WireCurve Circle(double cx, double cy, double r, double z)
        {
            var s = new[] { cx + r, cy, z };
            return WireCurve.HorizontalArc(new[] { cx, cy, z }, r, s, s, new[] { cx - r, cy, z });
        }

        static IsoProgram Golden(string name)
        {
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", name));
            return IsoReader.Parse(PostProfile.Cut20Pitagoras().GetEncoding().GetString(bytes));
        }

        static void AssertSameProgram(string golden, WedmProgramResult res)
        {
            Assert.True(res.Ok, res.Message);
            var diffs = IsoComparer.Compare(Golden(golden), IsoReader.Parse(res.IsoText));
            Assert.True(diffs.Count == 0, string.Join("\n", diffs.Take(20)) + "\n---\n" + res.IsoText);
        }

        [Theory]
        [InlineData(@"W:\MD-15335\15335.109_WEDM.CUT01.par", "15335.109_wedm.cut01_autoedm.ISO")]
        [InlineData("15335.109_wedm.cut12.par", "15335.109_wedm.cut12_autoedm.ISO")]
        [InlineData("PUNCAO.par", "PUNCAO_autoedm.ISO")]
        public void IsoFileName_FollowsThePitagorasSample(string part, string expected)
        {
            Assert.Equal(expected, WedmProgram.IsoFileName(part));
        }

        [Fact]
        public void Conical_15335109_StartAtTheOrigin_IsThePitagorasProgram()
        {
            var contour = WedmContours.Build(new[] { Circle(0, 0, 2, 0), Circle(0, 0, 3.835, 70) }, WedmTestProfiles.Entry90());
            var res = WedmProgram.Generate(contour, "PECA_WEDM.CUT01.par", @"X:\PECA_WEDM.CUT01.par", WedmTestProfiles.Sample109(), new DateTime(2026, 12, 2));
            AssertSameProgram("furo_conico_3passadas.ISO", res);
            Assert.Equal(3, res.Check.PassCount);
            Assert.True(res.Check.TwoPlane);
        }

        [Fact]
        public void Straight_15335201_OneHoleAwayFromTheOrigin_IsThePitagorasProgram()
        {
            // furo R2,5075 em (59; -15), um nível só: 2D, coordenadas absolutas, M50/G00/M60/FURO/G92 antes das passadas
            var contour = WedmContours.Build(new[] { Circle(59, -15, 2.5075, 20) });
            var res = WedmProgram.Generate(contour, "PECA_WEDM.CUT01.par", null, WedmTestProfiles.TwoPasses(), new DateTime(2026, 11, 26));
            AssertSameProgram("furo_2d_2passadas.ISO", res);
            Assert.False(res.Check.TwoPlane);
        }

        [Fact]
        public void Straight_15405203_HoleAtTheOrigin_IsThePitagorasProgram()
        {
            // furo R6,7575 na origem (programa do operador, 2026-12-04): sem M50/G00/M60, só "( FURO X0.0 Y0.0 )"
            var contour = WedmContours.Build(new[] { Circle(0, 0, 6.7575, 30) });
            var res = WedmProgram.Generate(contour, "PECA_WEDM.CUT01.par", null, WedmTestProfiles.TwoPasses(), new DateTime(2026, 12, 4));
            AssertSameProgram("furo_2d_na_origem.ISO", res);
            Assert.Contains("( FURO X0.0 Y0.0 )", res.IsoText);
        }

        [Fact]
        public void Straight_15335203_TwoHoles_IsThePitagorasProgram()
        {
            // as duas primeiras das 30 figuras da 15335.203, na ordem do Pitágoras (que é a do vizinho mais próximo aqui)
            var contour = WedmContours.Build(new[] { Circle(0, 22.5, 2.5075, 20), Circle(0, -22.5, 2.5075, 20) });
            Assert.Equal(-22.5, contour.Figures[0].Start.Y, 9);
            var res = WedmProgram.Generate(contour, "PECA_WEDM.CUT01.par", null, WedmTestProfiles.TwoPasses(), new DateTime(2026, 11, 28));
            AssertSameProgram("dois_furos_2d_2passadas.ISO", res);
        }

        [Fact]
        public void Punch_EntersFromTheStartHoleOutside_WithG41()
        {
            var square = new[]
            {
                WireCurve.Line(new[] { 0.0, 0, 0 }, new[] { 10.0, 0, 0 }), WireCurve.Line(new[] { 10.0, 0, 0 }, new[] { 10.0, 10, 0 }),
                WireCurve.Line(new[] { 10.0, 10, 0 }, new[] { 0.0, 10, 0 }), WireCurve.Line(new[] { 0.0, 10, 0 }, new[] { 0.0, 0, 0 }),
                Circle(-3, 5, 0.5, 0),
            };
            var res = WedmProgram.Generate(WedmContours.Build(square), "P.par", null, PostProfile.Cut20Pitagoras(), DateTime.Now);
            Assert.True(res.Ok, res.Message);
            Assert.Contains("G41 H001", res.IsoText);
            Assert.DoesNotContain("G42", res.IsoText);
            Assert.Contains("G40 G00 X-3. Y5.", res.IsoText);
            // o fio fica fora do quadrado em todo o contorno
            var cutting = res.Check.Moves.Where(m => m.Compensated && m.Pass == 1).ToList();
            Assert.NotEmpty(cutting);
        }

        [Fact]
        public void FailedExtraction_IsPassedOn()
        {
            var contour = WedmContours.Build(new[] { Circle(0, 0, 2, 0), Circle(10, 0, 2, 0), Circle(5, 0, 2, 10) });
            var res = WedmProgram.Generate(contour, "X.par", null, PostProfile.Cut20Pitagoras(), DateTime.Now);
            Assert.False(res.Ok);
            Assert.Contains("figura", res.Message);
        }
    }
}
