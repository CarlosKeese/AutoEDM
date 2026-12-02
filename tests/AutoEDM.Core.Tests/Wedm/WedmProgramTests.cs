using System;
using System.IO;
using AutoEDM.Wedm;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>F5 do CAM de fio (docs/PLANO_WEDM_CAM.md): da peça de corte CUTnn ao programa gravado.</summary>
    public class WedmProgramTests
    {
        static WireCurve Circle(double cx, double cy, double r, double z)
        {
            var s = new[] { cx + r, cy, z };
            return WireCurve.HorizontalArc(new[] { cx, cy, z }, r, s, s, new[] { cx - r, cy, z });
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
        public void CutPartAnywhereOnTheTable_GivesTheSampleProgram_WithTheStartAtX0Y0()
        {
            // a mesma CUT01 com o furo fora da origem da peça: o programa sai igual (partida = X0 Y0)
            var contour = WedmContours.Build(new[] { Circle(12.5, -4, 2, 0), Circle(12.5, -4, 3.835, 70) });
            var profile = PostProfile.Cut20Pitagoras();
            var res = WedmProgram.Generate(contour, "PECA_WEDM.CUT01.par", @"X:\PECA_WEDM.CUT01.par", profile, new DateTime(2026, 12, 2));
            Assert.True(res.Ok, res.Message);
            Assert.Equal(0, res.Start.DistanceTo(new Point2(12.5, -4)), 9);
            Assert.Equal(3, res.Check.PassCount);
            Assert.Equal(70, res.Check.PartHeight, 6);

            var golden = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", "furo_conico_3passadas.ISO"));
            var diffs = IsoComparer.Compare(IsoReader.Parse(profile.GetEncoding().GetString(golden)), IsoReader.Parse(res.IsoText));
            Assert.True(diffs.Count == 0, string.Join("\n", diffs));
        }

        [Fact]
        public void FailedExtraction_IsPassedOn()
        {
            var contour = WedmContours.Build(new[] { Circle(0, 0, 2, 0), Circle(10, 0, 2, 0) });
            var res = WedmProgram.Generate(contour, "X.par", null, PostProfile.Cut20Pitagoras(), DateTime.Now);
            Assert.False(res.Ok);
            Assert.Contains("contornos fechados", res.Message);
        }
    }
}
