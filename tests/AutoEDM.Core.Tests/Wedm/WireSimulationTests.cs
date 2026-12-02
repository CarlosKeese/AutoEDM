using System;
using System.IO;
using System.Linq;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Simulation;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>F4 do CAM de fio (docs/PLANO_WEDM_CAM.md): o caminho lido do ISO, pronto para desenhar e animar.</summary>
    public class WireSimulationTests
    {
        static WireSimulation Golden()
        {
            var profile = PostProfile.Cut20Pitagoras();
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", "furo_conico_3passadas.ISO"));
            return WireSimulation.Build(IsoReader.Parse(profile.GetEncoding().GetString(bytes)));
        }

        [Fact]
        public void Golden_ReadsHeightsPassesStopAndTaper()
        {
            var sim = Golden();
            Assert.Empty(sim.Problems);
            Assert.True(sim.HeightsFromProgram);
            Assert.Equal(0, sim.MainPlaneHeight, 6);
            Assert.Equal(70, sim.PartHeight, 6);
            Assert.Equal(3, sim.PassCount);
            Assert.Equal(1, sim.StopCount); // M00 antes da ponte, só na 1ª passada
            // no contorno 1,5°; a entrada R0,5 inclina um pouco mais, e é o máximo que conta para a máquina
            Assert.InRange(sim.MaxTaperDeg, Math.Atan2(3.835 - 2, 70) * 180 / Math.PI - 1e-6, 2.0);
            Assert.Equal(-3.835, sim.MinX, 3);
            Assert.Equal(3.835, sim.MaxY, 3);
        }

        [Fact]
        public void Samples_AreOrderedByDistance_AndThePathStartsAndEndsAtTheStartHole()
        {
            var sim = Golden();
            for (int i = 1; i < sim.Samples.Count; i++)
                Assert.True(sim.Samples[i].Distance >= sim.Samples[i - 1].Distance);
            Assert.Equal(sim.Length, sim.Samples.Last().Distance, 9);

            Assert.Equal(0, sim.At(0).Lower.DistanceTo(new Point2(0, 0)), 6);
            Assert.Equal(0, sim.At(sim.Length).Lower.DistanceTo(new Point2(0, 0)), 6);
            Assert.Equal(0, sim.At(sim.Length).Upper.DistanceTo(new Point2(0, 0)), 6);
        }

        [Fact]
        public void At_OnTheContour_LiesOnBothCircles()
        {
            var sim = Golden();
            var contour = sim.Moves.First(m => m.Compensated && m.Source.Lower.IsArc && m.Source.Lower.Radius > 1.9);
            var w = sim.At(contour.StartDistance + contour.Length * 0.37);
            Assert.Equal(2, w.Lower.Length, 3);
            Assert.Equal(3.835, w.Upper.Length, 3);
            // base e topo na mesma fração: o fio fica num plano que passa pelo eixo
            Assert.Equal(0, Point2.Cross(w.Lower, w.Upper), 3);
        }

        [Fact]
        public void Project_SideAndTopViews()
        {
            double u, v, d;
            WireSimulation.Project(1, 2, 3, 0, 0, out u, out v, out d); // de lado: z para cima
            Assert.Equal(1, u, 9); Assert.Equal(3, v, 9); Assert.Equal(2, d, 9);
            WireSimulation.Project(1, 2, 3, 0, 90, out u, out v, out d); // de cima: y para cima
            Assert.Equal(1, u, 9); Assert.Equal(2, v, 9); Assert.Equal(-3, d, 9);
        }

        [Fact]
        public void MissingHeights_AreReported_AndADrawingHeightIsUsed()
        {
            var text = string.Join("\r\n", new[]
            {
                "N0001 G21 G90 ;", "N0002 G92 X0. Y0. U0. V0. ;", "N0003 G01 X10. Y0. : G01 X10. Y0. ;", "N0004 G01 X0. Y0. : G01 X0. Y0. ;",
                "N0005 M02 ;", "",
            });
            var sim = WireSimulation.Build(IsoReader.Parse(text));
            Assert.False(sim.HeightsFromProgram);
            Assert.True(sim.PartHeight > 0);
            Assert.Contains(sim.Problems, p => p.Contains("Alturas"));
            Assert.Equal(20, sim.Length, 6);
        }

        [Fact]
        public void TwoDProgram_WithoutHeights_IsNotAProblem()
        {
            var text = string.Join("\r\n", new[] { "N0001 G21 G90 ;", "N0002 G92 X0. Y0. U0. V0. ;", "N0003 G01 X10. Y0. ;", "N0004 M02 ;", "" });
            var sim = WireSimulation.Build(IsoReader.Parse(text));
            Assert.False(sim.TwoPlane);
            Assert.Empty(sim.Problems);
        }
    }
}
