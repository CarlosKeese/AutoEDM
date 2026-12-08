using System;
using System.IO;
using AutoEDM.Mold;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>"Novo plano EDM": pasta, código do item, rotação e translação da peça (sem a Solid Edge).</summary>
    public class EdmPlanTests
    {
        [Theory]
        [InlineData(@"C:\x\15428.204.par", "15428.204")]
        [InlineData(@"C:\x\15428.204_CDU.par", "15428.204")]
        [InlineData(@"C:\x\15428.204_cdt.par", "15428.204")]
        [InlineData(@"C:\x\INSERTO_A.par", "INSERTO_A")]
        public void CodeOf_DropsProcessSuffix(string path, string expected) => Assert.Equal(expected, EdmPlanBuilder.CodeOf(path));

        [Fact]
        public void Plan_GoesToProcessFolderOfTheItem()
        {
            string root = Path.Combine(Path.GetTempPath(), "edmplan-" + Guid.NewGuid().ToString("N"));
            try
            {
                string mold = Path.Combine(root, "MD-15428");
                string part = Path.Combine(mold, "01 - PROJETO", "15428.204.par");
                Directory.CreateDirectory(Path.GetDirectoryName(part));
                Directory.CreateDirectory(Path.Combine(mold, "02 - PROCESSO"));
                File.WriteAllText(part, "");

                EdmPlan plan = EdmPlanBuilder.Plan(part);
                Assert.True(plan.Ready, plan.Error);
                string folder = Path.Combine(mold, "02 - PROCESSO", "15428.204", "15428.204_EDM");
                Assert.Equal(folder, plan.Folder);
                Assert.Equal(Path.Combine(folder, "15428.204_EDM.asm"), plan.AssemblyPath);
                Assert.Equal(Path.Combine(folder, "Eletrodos"), plan.ElectrodesFolder);
                Assert.False(plan.AssemblyExists);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Fact]
        public void Plan_WithoutProcessFolder_Explains()
        {
            string root = Path.Combine(Path.GetTempPath(), "edmplan-" + Guid.NewGuid().ToString("N"));
            try
            {
                string part = Path.Combine(root, "solta", "peca.par");
                Directory.CreateDirectory(Path.GetDirectoryName(part));
                File.WriteAllText(part, "");
                EdmPlan plan = EdmPlanBuilder.Plan(part);
                Assert.False(plan.Ready);
                Assert.Contains("02 - PROCESSO", plan.Error);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Theory]
        [InlineData(EdmUp.PlusZ, 0, 0, 1)]
        [InlineData(EdmUp.MinusZ, 0, 0, -1)]
        [InlineData(EdmUp.PlusX, 1, 0, 0)]
        [InlineData(EdmUp.MinusX, -1, 0, 0)]
        [InlineData(EdmUp.PlusY, 0, 1, 0)]
        [InlineData(EdmUp.MinusY, 0, -1, 0)]
        public void Rotation_TakesChosenSideToPlusZ_AndIsProper(EdmUp up, double x, double y, double z)
        {
            double[] r = EdmPlanBuilder.Rotation(up);
            Assert.Equal(0, r[0] * x + r[1] * y + r[2] * z, 9);
            Assert.Equal(0, r[3] * x + r[4] * y + r[5] * z, 9);
            Assert.Equal(1, r[6] * x + r[7] * y + r[8] * z, 9);
            double det = r[0] * (r[4] * r[8] - r[5] * r[7]) - r[1] * (r[3] * r[8] - r[5] * r[6]) + r[2] * (r[3] * r[7] - r[4] * r[6]);
            Assert.Equal(1, det, 9);   // giro, não espelho
        }

        [Fact]
        public void Translation_TopAtZeroAndXYCentered()
        {
            // bloco 100 x 60 x 40 fora da origem
            double[] mn = { 10, -20, 5 }, mx = { 110, 40, 45 };
            double[] t = EdmPlanBuilder.Translation(EdmPlanBuilder.Rotation(EdmUp.PlusZ), mn, mx);
            Assert.Equal(new[] { -60.0, -10.0, -45.0 }, t);

            // −Z para cima: depois do giro de 180° em X o topo é o antigo fundo (z = 5 → −5)
            t = EdmPlanBuilder.Translation(EdmPlanBuilder.Rotation(EdmUp.MinusZ), mn, mx);
            Assert.Equal(new[] { -60.0, 10.0, 5.0 }, t);
        }

        [Theory]
        [InlineData(0, 0, 1, EdmUp.PlusZ)]
        [InlineData(0.05, 0, -0.9987, EdmUp.MinusZ)]
        [InlineData(-1, 0, 0, EdmUp.MinusX)]
        [InlineData(0, 1, 0, EdmUp.PlusY)]
        public void FromNormal_NearestAxis(double x, double y, double z, EdmUp expected) =>
            Assert.Equal(expected, EdmPlanBuilder.FromNormal(new[] { x, y, z }));

        [Fact]
        public void FromNormal_InclinedFace_NoSuggestion() =>
            Assert.Null(EdmPlanBuilder.FromNormal(new[] { 0.0, 0.5, 0.866 }));
    }
}
