using System;
using System.IO;
using System.Linq;
using AutoEDM.Wedm;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Toolpath;
using AutoEDM.WireCam.Geometry;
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

        static WireCurve Line(double x0, double y0, double x1, double y1, double z)
        {
            return WireCurve.Line(new[] { x0, y0, z }, new[] { x1, y1, z });
        }

        [Fact]
        public void OpenProfile_15335211_Pin_IsThePitagorasProgram()
        {
            // o pino sem a linha da borda (y = -62): entrada 2 mm na direção da corda, H000 nas retas de entrada/saída, 1 passada
            Func<double, double, double, double, WireCurve> l = (a, b, c, d) => Line(a, b, c, d, 20);
            var arc = WireCurve.HorizontalArc(new[] { 0.0, 0, 20 }, 3, new[] { -3.0, 0, 20 }, new[] { 3.0, 0, 20 }, new[] { 0.0, -3, 20 });
            var pin = new[]
            {
                l(-6.5, -62, -6.5, -59), l(-6.5, -59, -6, -59), l(-6, -59, -6, 0), l(-6, 0, -3, 0), arc,
                l(3, 0, 6, 0), l(6, 0, 6, -59), l(6, -59, 6.5, -59), l(6.5, -59, 6.5, -62),
            };
            var res = WedmProgram.Generate(WedmContours.Build(pin), "PECA_WEDM.CUT01.par", null, PostProfile.Cut20Pitagoras(),
                new DateTime(2026, 12, 4), passes: 1);
            AssertSameProgram("perfil_aberto_pino.ISO", res);
        }

        [Fact]
        public void OpenProfile_15335211_StraightCuts_GoAndComeBack_AsThePitagorasProgram()
        {
            // as duas primeiras retas da cut02 (x = 6,5 e 5,5, da borda y = 1 à borda y = -63): entrada de 0,01 mm, sem H000,
            // 2 passadas, a 2ª volta com o lado trocado. Reta solta não diz o lado: aqui ele é dado, como o operador escolheu.
            var profile = PostProfile.Cut20Pitagoras();
            profile.Cut.OpenLeadLength = 0.01;
            profile.Cut.OpenLeadWithoutOffset = false;
            var figures = new[] { new { X = 6.5, Side = Compensation.Left }, new { X = 5.5, Side = Compensation.Right } }
                .Select(c =>
                {
                    var seg = Segment.Line(new Point2(c.X, 1), new Point2(c.X, -63));
                    var cut = new CutParameters
                    {
                        Side = c.Side, OpenLeadLength = 0.01, OpenLeadWithoutOffset = false,
                        Passes = WedmProgram.PassList(profile.Cut.Passes, 2),
                    };
                    var path = WirePathBuilder.Build(new TwoPlaneContour(new[] { seg }, new[] { seg }, open: true), cut);
                    return new WireFigure { Path = path, Open = true };
                }).ToList();
            var program = Cut20Post.Generate(figures, new WireJob { Title = "T", Created = DateTime.Now }, profile);
            var text = profile.GetEncoding().GetString(IsoWriter.ToBytes(program, profile));
            var diffs = IsoComparer.Compare(Golden("perfis_abertos_retos.ISO"), IsoReader.Parse(text));
            Assert.True(diffs.Count == 0, string.Join("\n", diffs.Take(20)) + "\n---\n" + text);
        }

        [Fact]
        public void Punch_EntersFromTheStartHoleOutside_CounterClockwise_WithG42()
        {
            var square = new[]
            {
                WireCurve.Line(new[] { 0.0, 0, 0 }, new[] { 10.0, 0, 0 }), WireCurve.Line(new[] { 10.0, 0, 0 }, new[] { 10.0, 10, 0 }),
                WireCurve.Line(new[] { 10.0, 10, 0 }, new[] { 0.0, 10, 0 }), WireCurve.Line(new[] { 0.0, 10, 0 }, new[] { 0.0, 0, 0 }),
                Circle(-3, 5, 0.5, 0),
            };
            var res = WedmProgram.Generate(WedmContours.Build(square), "P.par", null, PostProfile.Cut20Pitagoras(), DateTime.Now);
            Assert.True(res.Ok, res.Message);
            Assert.Contains("G42 H001", res.IsoText);
            Assert.DoesNotContain("G41", res.IsoText);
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
