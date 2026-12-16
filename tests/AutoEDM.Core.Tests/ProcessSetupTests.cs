using System;
using System.IO;
using AutoEDM.Mold;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>Montagens EDM e WEDM do "Desenho de processo": pasta, código do item, pose e ponto clicado (sem a Solid Edge).</summary>
    public class ProcessSetupTests
    {
        private static double[] Apply(double[] r, double[] t, double x, double y, double z) => new[]
        {
            r[0] * x + r[1] * y + r[2] * z + t[0], r[3] * x + r[4] * y + r[5] * z + t[1], r[6] * x + r[7] * y + r[8] * z + t[2],
        };

        private static void Near(double[] expected, double[] actual)
        {
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], actual[i], 9);
        }

        private static double Det(double[] r) =>
            r[0] * (r[4] * r[8] - r[5] * r[7]) - r[1] * (r[3] * r[8] - r[5] * r[6]) + r[2] * (r[3] * r[7] - r[4] * r[6]);

        /// <summary>Um molde de mentira em %TEMP% com a peça e a pasta de processo.</summary>
        private static void InMold(string partName, bool processFolder, Action<string, string> test)
        {
            string root = Path.Combine(Path.GetTempPath(), "processo-" + Guid.NewGuid().ToString("N"));
            try
            {
                string part = Path.Combine(root, "01 - PROJETO", partName);
                Directory.CreateDirectory(Path.GetDirectoryName(part));
                if (processFolder) Directory.CreateDirectory(Path.Combine(root, "02 - PROCESSO"));
                File.WriteAllText(part, "");
                test(root, part);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Theory]
        [InlineData(@"C:\x\15428.204.par", "15428.204")]
        [InlineData(@"C:\x\15428.204_CDU.par", "15428.204")]
        [InlineData(@"C:\x\15428.204_cdt.par", "15428.204")]
        [InlineData(@"C:\x\INSERTO_A.par", "INSERTO_A")]
        public void CodeOf_DropsProcessSuffix(string path, string expected) => Assert.Equal(expected, ProcessSetupBuilder.CodeOf(path));

        [Fact]
        public void Plan_Edm_GoesToProcessFolderOfTheItem() => InMold("15428.204.par", true, (root, part) =>
        {
            ProcessSetupPlan plan = ProcessSetupBuilder.Plan(SetupKind.Edm, part);
            Assert.True(plan.Ready, plan.Error);
            string folder = Path.Combine(root, "02 - PROCESSO", "15428.204", "15428.204_EDM");
            Assert.Equal(Path.Combine(folder, "15428.204_EDM.asm"), plan.AssemblyPath);
            Assert.Equal(Path.Combine(folder, "Eletrodos"), plan.ElectrodesFolder);
            Assert.Null(plan.CutPartPath);
            Assert.False(plan.AssemblyExists);
        });

        [Fact]
        public void Plan_Wedm_GoesToWedmFolder_WithACutPartTheCut20ProgramReads() => InMold("15335.109_CDU.par", true, (root, part) =>
        {
            ProcessSetupPlan plan = ProcessSetupBuilder.Plan(SetupKind.Wedm, part);
            string folder = Path.Combine(root, "02 - PROCESSO", "15335.109", "WEDM");
            Assert.Equal(Path.Combine(folder, "15335.109_WEDM.asm"), plan.AssemblyPath);
            Assert.Equal(Path.Combine(folder, "15335.109_WEDM.CUT01.par"), plan.CutPartPath);
            Assert.Null(plan.ElectrodesFolder);
            Assert.Equal("15335.109_wedm.cut01_autoedm.ISO", AutoEDM.Wedm.WedmProgram.IsoFileName(plan.CutPartPath));
        });

        [Theory]
        [InlineData(SetupKind.Edm, @"02 - PROCESSO\15335.100\EDM\15335.100_EDM.asm")]          // 15335.100
        [InlineData(SetupKind.Edm, @"01 - PROJETO\15335.100_EDM.asm")]                          // "Criar Eletrodos" antigo
        [InlineData(SetupKind.Wedm, @"02 - PROCESSO\15335.100\15335.100_WEDM.asm")]             // 15335.211
        [InlineData(SetupKind.Wedm, @"02 - PROCESSO\15335.100\15335.100_WEDM\15335.100_WEDM.asm")]
        public void Plan_FindsTheAssemblyWhereTheShopAlreadyKeepsIt(SetupKind kind, string existing) => InMold("15335.100.par", true, (root, part) =>
        {
            string asm = Path.Combine(root, existing);
            Directory.CreateDirectory(Path.GetDirectoryName(asm));
            File.WriteAllText(asm, "");
            ProcessSetupPlan plan = ProcessSetupBuilder.Plan(kind, part);
            Assert.True(plan.AssemblyExists);
            Assert.Equal(asm, plan.AssemblyPath);
        });

        [Fact]
        public void Plan_OwnAssemblyWithTheItemName_IsReported_AndOpenedOnlyIfChosen() => InMold("13069.106.par", true, (root, part) =>
        {
            string item = Path.Combine(root, "02 - PROCESSO", "13069.106"), own = Path.Combine(item, "13069.106.asm");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(part), "13069.106.asm"), "");   // ao lado da peça não conta
            Assert.Null(ProcessSetupBuilder.Plan(SetupKind.Wedm, part).OtherAssemblyPath);

            Directory.CreateDirectory(item);
            File.WriteAllText(own, "");
            ProcessSetupPlan plan = ProcessSetupBuilder.Plan(SetupKind.Wedm, part);
            Assert.Equal(own, plan.OtherAssemblyPath);
            Assert.False(plan.AssemblyExists);
            Assert.EndsWith("13069.106_WEDM.asm", plan.AssemblyPath);

            plan.UseOther();
            Assert.True(plan.AssemblyExists);
            Assert.Equal(own, plan.AssemblyPath);

            // com a _WEDM no lugar, ela vale e a outra não é citada
            File.WriteAllText(Path.Combine(item, "13069.106_WEDM.asm"), "");
            Assert.Null(ProcessSetupBuilder.Plan(SetupKind.Wedm, part).OtherAssemblyPath);
        });

        [Fact]
        public void Plan_WithoutProcessFolder_Explains_OrGoesBesideThePart() => InMold("peca.par", false, (root, part) =>
        {
            ProcessSetupPlan plan = ProcessSetupBuilder.Plan(SetupKind.Edm, part);
            Assert.False(plan.Ready);
            Assert.Contains("02 - PROCESSO", plan.Error);

            plan = ProcessSetupBuilder.Plan(SetupKind.Edm, part, besidePart: true);
            Assert.True(plan.Ready, plan.Error);
            Assert.Equal(Path.Combine(Path.GetDirectoryName(part), "peca_EDM.asm"), plan.AssemblyPath);
        });

        [Theory]
        [InlineData(UpSide.PlusZ)]
        [InlineData(UpSide.MinusZ)]
        [InlineData(UpSide.PlusX)]
        [InlineData(UpSide.MinusX)]
        [InlineData(UpSide.PlusY)]
        [InlineData(UpSide.MinusY)]
        public void Rotation_TakesChosenSideToPlusZ_AndIsProper(UpSide up)
        {
            double[] n = ProcessPose.NormalOf(up), r = ProcessPose.RotationFor(n);
            Near(new double[] { 0, 0, 1 }, Apply(r, new double[3], n[0], n[1], n[2]));
            Assert.Equal(1, Det(r), 9);   // giro, não espelho
            Assert.Equal(up, ProcessPose.AxisOf(n));
        }

        [Fact]
        public void Rotation_InclinedFace_GoesToPlusZ_AndIsProper()
        {
            double[] n = { 0.3, -0.5, 0.8 };
            double len = Math.Sqrt(0.98);
            double[] r = ProcessPose.RotationFor(n);
            Assert.Null(ProcessPose.AxisOf(n));
            Near(new[] { 0, 0, len }, Apply(r, new double[3], n[0], n[1], n[2]));
            Assert.Equal(1, Det(r), 9);
        }

        // bloco 100 x 60 x 40 fora da origem
        private static readonly double[] Mn = { 10, -20, 5 }, Mx = { 110, 40, 45 };

        private static double[] Pose(UpSide up, bool baseAtZero, double[] plane, double[] zero, out double[] r)
        {
            r = ProcessPose.Rotation(up);
            ProcessPose.Extents(r, ProcessPose.Corners(Mn, Mx), out double[] lo, out double[] hi);
            return ProcessPose.Translation(r, lo, hi, baseAtZero, plane, zero);
        }

        [Fact]
        public void Edm_WithoutPlane_TopAtZeroAndXYCentred()
        {
            Near(new[] { -60.0, -10.0, -45.0 }, Pose(UpSide.PlusZ, false, null, null, out _));
            // −Z para cima: depois do giro de 180° em X o topo é o antigo fundo (z = 5 → −5)
            Near(new[] { -60.0, 10.0, 5.0 }, Pose(UpSide.MinusZ, false, null, null, out _));
        }

        [Fact]
        public void Edm_ClosingPlaneGoesToZero_EvenBelowTheTop()
        {
            double[] t = Pose(UpSide.PlusZ, false, new double[] { 0, 0, 38 }, null, out double[] r);
            Near(new double[] { 0, 0, 0 }, Apply(r, t, 60, 10, 38));
            Near(new double[] { 0, 0, 7 }, Apply(r, t, 60, 10, 45));   // o que passa do fechamento fica acima do zero
        }

        [Fact]
        public void Wedm_BaseAtZero_WhateverThePlaneClicked()
        {
            // −X para cima: a base é a face x = 110 e a altura, 100
            double[] t = Pose(UpSide.MinusX, true, new double[] { 10, 0, 0 }, null, out double[] r);
            Near(new double[] { 0, 0, 0 }, Apply(r, t, 110, 10, 25));
            Near(new double[] { 0, 0, 100 }, Apply(r, t, 10, 10, 25));
        }

        [Fact]
        public void Wedm_Shim_LiftsThePartAndKeepsXY()
        {
            double[] r = ProcessPose.Rotation(UpSide.PlusZ);
            ProcessPose.Extents(r, ProcessPose.Corners(Mn, Mx), out double[] lo, out double[] hi);
            double[] t = ProcessPose.Translation(r, lo, hi, true, null, null, 12.5);
            Near(new[] { 0, 0, 12.5 }, Apply(r, t, 60, 10, 5));
            Near(new[] { 0, 0, 52.5 }, Apply(r, t, 60, 10, 45));
        }

        [Fact]
        public void Wedm_ZeroAtTheClickedPoint()
        {
            double[] t = Pose(UpSide.MinusZ, true, null, new double[] { 30, 12, 45 }, out double[] r);
            double[] p = Apply(r, t, 30, 12, 45);
            Near(new double[] { 0, 0, 0 }, p);                         // z = 45 é a base com −Z para cima
            Near(new double[] { 0, 0, 40 }, Apply(r, t, 30, 12, 5));   // o mesmo X Y em toda a altura
        }

        [Fact]
        public void Nearest_CircleCountsByItsRim_VertexByItself()
        {
            var hole = new SnapPoint { PointMm = new double[] { 0, 0, 0 }, RadiusMm = 10, Label = "centro" };
            var corner = new SnapPoint { PointMm = new double[] { 20, 0, 0 }, Label = "vértice" };
            Assert.Same(hole, ProcessSetupPick.Nearest(new[] { corner, hole }, new double[] { 12, 0, 0 }));
            Assert.Same(corner, ProcessSetupPick.Nearest(new[] { corner, hole }, new double[] { 18, 0, 0 }));
            Assert.Same(hole, ProcessSetupPick.Nearest(new[] { corner, hole }, new double[] { 1, 0, 0 }));
            Assert.Null(ProcessSetupPick.Nearest(new SnapPoint[0], new double[] { 0, 0, 0 }));
        }
    }
}
