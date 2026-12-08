using System.Collections.Generic;
using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>DXF de corte por processo: sugestão, furo mínimo, camadas FURAR/DOBRA e dobras da planificada.</summary>
    public class CutProcessTests
    {
        [Theory]
        [InlineData("PC", 8.0, CutProcess.Cnc)]
        [InlineData("PVC", 20.0, CutProcess.Cnc)]
        [InlineData("AÇO SAE 1020", 3.0, CutProcess.Laser)]
        [InlineData("STEEL", 12.7, CutProcess.Laser)]
        [InlineData("AÇO SAE 1020", 19.05, CutProcess.Plasma)]
        [InlineData("ASTM A36", 31.75, CutProcess.Oxicorte)]
        [InlineData("AÇO INOX AISI 304", 6.0, CutProcess.Laser)]
        [InlineData("AÇO INOX AISI 304", 16.0, CutProcess.Plasma)]
        [InlineData("ALUMINUM 6061", 40.0, CutProcess.Plasma)]
        [InlineData("SEM MATERIAL", 3.0, CutProcess.Laser)]
        public void Suggest_ByMaterialAndThickness(string material, double t, CutProcess expected)
        {
            Assert.Equal(expected, CutProcessRules.Suggest(PlateCncDxf.MaterialLabel(material), t));
        }

        [Fact]
        public void FolderName_OnePerProcess()
        {
            Assert.Equal(new[] { "CORTES CNC", "CORTES LASER", "CORTES PLASMA", "CORTES OXICORTE" },
                         CutProcessRules.All.Select(CutProcessRules.FolderName));
        }

        [Theory]
        [InlineData(CutProcess.Cnc, 3.0, 0)]
        [InlineData(CutProcess.Laser, 0.5, 1.0)]
        [InlineData(CutProcess.Laser, 6.0, 6.0)]
        [InlineData(CutProcess.Plasma, 2.0, 5.0)]
        [InlineData(CutProcess.Plasma, 10.0, 15.0)]
        [InlineData(CutProcess.Oxicorte, 4.0, 10.0)]
        [InlineData(CutProcess.Oxicorte, 25.0, 50.0)]
        public void MinHole_ByProcess(CutProcess p, double t, double expected)
        {
            Assert.Equal(expected, CutProcessRules.MinHoleMm(p, t), 6);
        }

        [Theory]
        [InlineData("laser", CutProcess.Laser)]
        [InlineData("Oxicorte", CutProcess.Oxicorte)]
        [InlineData("CNC", CutProcess.Cnc)]
        [InlineData(" plasma ", CutProcess.Plasma)]
        public void Parse_Names(string s, CutProcess expected) => Assert.Equal(expected, CutProcessRules.Parse(s));

        [Fact]
        public void Parse_Unknown_IsNull() => Assert.Null(CutProcessRules.Parse("jato"));

        [Fact]
        public void MaterialWarning_PvcNeverThermal_OxicorteOnlyCarbonSteel()
        {
            Assert.Contains("PVC", CutProcessRules.MaterialWarning(CutProcess.Laser, "PVC"));
            Assert.NotNull(CutProcessRules.MaterialWarning(CutProcess.Oxicorte, PlateCncDxf.MaterialLabel("AÇO INOX AISI 304")));
            Assert.Null(CutProcessRules.MaterialWarning(CutProcess.Oxicorte, PlateCncDxf.MaterialLabel("ASTM A36")));
            Assert.Null(CutProcessRules.MaterialWarning(CutProcess.Cnc, "POLICARBONATO"));
        }

        private static List<CncEntity> Plate()
        {
            return new List<CncEntity>
            {
                new CncEntity(PlateCncDxf.CutLayer, CncEntityKind.Line, 0, 0, 100, 0),
                new CncEntity(PlateCncDxf.CutLayer, CncEntityKind.Circle, 20, 20, 2.0),    // Ø4
                new CncEntity(PlateCncDxf.CutLayer, CncEntityKind.Circle, 50, 20, 5.0),    // Ø10
                new CncEntity("CANAL_PROF_3MM", CncEntityKind.Line, 10, 10, 90, 10),
                new CncEntity(CutProcessRules.BendLayer, CncEntityKind.Line, 0, 30, 100, 30),
            };
        }

        [Fact]
        public void Apply_Cnc_KeepsEverything()
        {
            var info = new CutProcessRules.Adjustment();
            List<CncEntity> r = CutProcessRules.Apply(Plate(), CutProcess.Cnc, 6, 100, 50, info);
            Assert.Equal(5, r.Count);
            Assert.Empty(info.DrillDiameters);
            Assert.Empty(info.DroppedGrooveLayers);
        }

        [Fact]
        public void Apply_Laser_SmallHoleBecomesCrossInFurar_GrooveDropped_BendKept()
        {
            var info = new CutProcessRules.Adjustment();
            List<CncEntity> r = CutProcessRules.Apply(Plate(), CutProcess.Laser, 6, 100, 50, info);
            Assert.Equal(new[] { 4.0 }, info.DrillDiameters);
            Assert.Equal(new[] { "CANAL_PROF_3MM" }, info.DroppedGrooveLayers);
            List<CncEntity> drill = r.Where(e => e.Layer == CutProcessRules.DrillLayer).ToList();
            Assert.Equal(2, drill.Count);
            Assert.All(drill, e => Assert.Equal(CncEntityKind.Line, e.Kind));
            Assert.Equal(new[] { 18.0, 20.0, 22.0, 20.0 }, drill[0].V);         // cruz do tamanho do furo
            Assert.Single(r, e => e.Kind == CncEntityKind.Circle && e.V[2] == 5.0);
            Assert.Single(r, e => e.Layer == CutProcessRules.BendLayer);
            Assert.DoesNotContain(r, e => e.Layer.StartsWith(CutProcessRules.GroovePrefix));
        }

        [Fact]
        public void Apply_RoundPart_OuterCircleIsNeverADrill()
        {
            var disc = new List<CncEntity> { new CncEntity(PlateCncDxf.CutLayer, CncEntityKind.Circle, 5, 5, 5.0) };   // disco Ø10
            List<CncEntity> r = CutProcessRules.Apply(disc, CutProcess.Oxicorte, 8, 10, 10, null);
            Assert.Single(r, e => e.Kind == CncEntityKind.Circle);
        }

        [Fact]
        public void DrillSummary_GroupsEqualDiameters()
        {
            Assert.Equal("2x Ø4, Ø8,5", CutProcessRules.DrillSummary(new[] { 4.0, 8.5, 4.0 }));
        }

        [Fact]
        public void Bends_FromBasePar_PairAndClassifyFlatFaces()
        {
            // medido no BASE.par (2026-12-08): faces cilíndricas parciais do dobrado, chapa de 3 mm
            var cyl = new List<double[]>
            {
                new[] { 5.0, 1319.5 }, new[] { 2.0, 527.8 }, new[] { 5.0, 1319.5 }, new[] { 2.0, 527.8 },
                new[] { 4.0, 1055.6 }, new[] { 1.0, 263.9 }, new[] { 4.0, 18.8 }, new[] { 4.0, 18.8 },
            };
            List<double[]> bends = CutProcessRules.PairBends(cyl, 3.0);
            Assert.Equal(3, bends.Count);
            Assert.True(CutProcessRules.IsBendZone(789.0, bends));      // faixa de 168 x 4,7 da dobra R2
            Assert.True(CutProcessRules.IsBendZone(525.1, bends));      // faixa de 168 x 3,12 da dobra R1
            Assert.False(CutProcessRules.IsBendZone(9072.0, bends));    // aba
            Assert.False(CutProcessRules.IsBendZone(1512.0, bends));    // aba
            Assert.False(CutProcessRules.IsBendZone(12629.1, bends));   // fundo
        }

        [Fact]
        public void BendCenterLine_MidwayBetweenSharedEdges()
        {
            var shared = new List<List<double[]>>
            {
                new List<double[]> { new[] { 0.0, 0.0, 0.0 }, new[] { 0.168, 0.0, 0.0 } },
                new List<double[]> { new[] { 0.168, -0.0047, 0.0 }, new[] { 0.0, -0.0047, 0.0 } },   // sentido oposto
            };
            List<double[]> mid = PlateCncDxfExporter.BendCenterLine(shared);
            Assert.NotNull(mid);
            Assert.Equal(0.0, mid[0][0], 9); Assert.Equal(-0.00235, mid[0][1], 9);
            Assert.Equal(0.168, mid[1][0], 9); Assert.Equal(-0.00235, mid[1][1], 9);
        }

        [Fact]
        public void EdgeKey_SameInBothDirections()
        {
            var a = new List<double[]> { new[] { 0.0, 0.0, 0.0 }, new[] { 0.1, 0.0, 0.0 } };
            var b = new List<double[]> { new[] { 0.1, 0.0, 0.0 }, new[] { 0.0, 0.0, 0.0 } };
            Assert.Equal(PlateCncDxfExporter.EdgeKey(a), PlateCncDxfExporter.EdgeKey(b));
        }
    }
}
