using System;
using System.Collections.Generic;
using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>DXF de corte CNC de chapa plástica com canais (regras puras, sem a Solid Edge).</summary>
    public class PlateCncDxfTests
    {
        [Theory]
        [InlineData("301.03", "PC", 8.0, 1, "301.03 - POLICARBONATO - 8,0 mm - 1 pc.dxf")]
        [InlineData("102", "pvc", 3.0, 2, "102 - PVC - 3,0 mm - 2 pc.dxf")]
        [InlineData("601", "", 8.0, 0, "601 - SEM MATERIAL - 8,0 mm - 1 pc.dxf")]
        public void FileName_FollowsHousePattern(string code, string mat, double t, int qty, string expected)
        {
            Assert.Equal(expected, PlateCncDxf.FileName(code, mat, t, qty));
        }

        [Fact]
        public void GrooveLayer_CarriesDepthAndSide()
        {
            Assert.Equal("CANAL_PROF_3MM", PlateCncDxf.GrooveLayer(3, false));
            Assert.Equal("CANAL_VERSO_PROF_2_5MM", PlateCncDxf.GrooveLayer(2.5, true));
        }

        [Fact]
        public void TwoSamples_AreALine()
        {
            var e = PlateCncDxf.FromSamples("CORTE", new[] { new double[] { 0, 0 }, new double[] { 10, 0 } });
            Assert.Single(e);
            Assert.Equal(CncEntityKind.Line, e[0].Kind);
        }

        private static List<double[]> ArcSamples(double cx, double cy, double r, double fromDeg, double toDeg, int n = 24)
        {
            var q = new List<double[]>();
            for (int i = 0; i <= n; i++)
            {
                double a = (fromDeg + (toDeg - fromDeg) * i / n) * Math.PI / 180;
                q.Add(new[] { cx + r * Math.Cos(a), cy + r * Math.Sin(a) });
            }
            return q;
        }

        [Fact]
        public void ClosedRound_IsACircle()
        {
            var e = PlateCncDxf.FromSamples("CORTE", ArcSamples(50, 40, 6, 0, 360));
            Assert.Single(e);
            Assert.Equal(CncEntityKind.Circle, e[0].Kind);
            Assert.Equal(50, e[0].V[0], 6); Assert.Equal(40, e[0].V[1], 6); Assert.Equal(6, e[0].V[2], 6);
        }

        [Theory]
        [InlineData(0, 90)]    // amostrado anti-horário
        [InlineData(90, 0)]    // amostrado horário: o ARC do DXF continua anti-horário de 0 a 90
        public void QuarterArc_IsCounterClockwiseFrom0To90(double from, double to)
        {
            var e = PlateCncDxf.FromSamples("CORTE", ArcSamples(0, 0, 4, from, to));
            Assert.Single(e);
            Assert.Equal(CncEntityKind.Arc, e[0].Kind);
            Assert.Equal(0, e[0].V[3], 4);
            Assert.Equal(90, e[0].V[4], 4);
        }

        [Fact]
        public void GrooveWall_RisesTowardOpening_ThroughHoleGoesDown()
        {
            // chapa de 8 mm em Z (0..0,008), fundo do canal em z = 0,005, canal abre para +Z
            double[] p0 = { 0.005, 0.0, 0.005 }, p1 = { 0.005, 0.204, 0.005 };
            var wall = new[] { new[] { new[] { 0.005, 0.0, 0.005 }, new[] { 0.005, 0.204, 0.008 } } };
            var hole = new[] { new[] { new[] { 0.005, 0.0, 0.0 }, new[] { 0.005, 0.204, 0.005 } } };
            Assert.True(PlateCncDxf.IsGrooveWall(p0, p1, wall, 2, 0.005, +1));
            Assert.False(PlateCncDxf.IsGrooveWall(p0, p1, hole, 2, 0.005, +1));
            // o mesmo fundo, visto como canal que abre para -Z: aí o furo é que "sobe"
            Assert.True(PlateCncDxf.IsGrooveWall(p0, p1, hole, 2, 0.005, -1));
        }

        [Fact]
        public void Write_IsR12_WithLayerTableAndEntities()
        {
            var ents = new List<CncEntity>
            {
                new CncEntity("CORTE", CncEntityKind.Line, 0, 0, 300, 0),
                new CncEntity("CORTE", CncEntityKind.Circle, 20, 20, 3),
                new CncEntity("CANAL_PROF_3MM", CncEntityKind.Arc, 10, 10, 4, 0, 90),
            };
            string dxf = PlateCncDxf.Write(ents);
            string[] l = dxf.Split(new[] { "\r\n" }, StringSplitOptions.None);
            Assert.Contains("AC1009", l);
            int layerTable = Array.FindIndex(l, s => s == "LAYER");
            Assert.Equal("3", l[layerTable + 2].Trim());   // camada 0 + CORTE + CANAL
            Assert.Equal(1, l.Count(s => s == "LINE"));
            Assert.Equal(1, l.Count(s => s == "CIRCLE"));
            Assert.Equal(1, l.Count(s => s == "ARC"));
            Assert.Equal("EOF", l.Last(s => s.Length > 0));
        }

        private static List<double[]> Seg(double x1, double y1, double x2, double y2, double z) =>
            new List<double[]> { new[] { x1, y1, z }, new[] { x2, y2, z } };

        /// <summary>
        /// 301.03 em miniatura: placa 300 x 204 x 8 em Z, canal de 8 mm de largura em x = 5..13 abrindo para -Z.
        /// A vista é pelo lado dos canais (-Z), então Y sai espelhado, e o contorno vem da face +Z inteira.
        /// </summary>
        [Fact]
        public void Entities_ViewFromGrooveSide_KeepsOutlineAndChannelPosition()
        {
            var p = new PlateCncPart
            {
                Code = "301.03", Material = "PC", Axis = 2, LengthAxis = 0, ViewSide = -1,
                ThicknessMm = 8, LengthMm = 300, WidthMm = 204,
                Min = new[] { 0.0, 0.0, 0.0 }, Max = new[] { 0.300, 0.204, 0.008 },
            };
            p.CutEdges.Add(Seg(0, 0, 0.300, 0, 0.008));
            p.CutEdges.Add(Seg(0.300, 0, 0.300, 0.204, 0.008));
            p.CutEdges.Add(Seg(0.300, 0.204, 0, 0.204, 0.008));
            p.CutEdges.Add(Seg(0, 0.204, 0, 0, 0.008));
            var g = new PlateCncGroove { OpenSide = -1, DepthMm = 3 };
            g.Edges.Add(Seg(0.005, 0, 0.005, 0.204, 0.003));
            g.Edges.Add(Seg(0.013, 0, 0.013, 0.204, 0.003));
            p.Grooves.Add(g);

            double l, w;
            List<CncEntity> e = PlateCncDxfExporter.Entities(p, out l, out w);
            Assert.Equal(300, l, 6);
            Assert.Equal(204, w, 6);
            var canal = e.Where(x => x.Layer == "CANAL_PROF_3MM").ToList();
            Assert.Equal(2, canal.Count);
            Assert.Equal(new[] { 5.0, 13.0 }, canal.Select(x => Math.Round(x.V[0], 6)).OrderBy(x => x).ToArray());
            Assert.All(e, x => Assert.InRange(x.V[1], -1e-9, 204 + 1e-9));
        }
    }
}
