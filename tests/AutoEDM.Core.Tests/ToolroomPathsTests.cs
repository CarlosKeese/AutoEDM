using System;
using System.IO;
using AutoEDM.Config;
using AutoEDM.Mold;
using AutoEDM.Mold.MoldBase;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Pastas que dependem do computador (Carlos, 2026-12-09): a raiz da ferramentaria com a biblioteca por caminho
    /// relativo, e a pasta de processo achada pelo nome, ou escolhida quando não existe.
    /// </summary>
    public class ToolroomPathsTests
    {
        private const string Process = "02 - PROCESSO";

        [Theory]
        [InlineData("02 - PROCESSO")]
        [InlineData("02-processo")]
        [InlineData("  02  -  Processo ")]
        public void ProcessFolder_IgnoresCaseAndSpacesAroundHyphen(string name) =>
            Assert.True(ToolroomPaths.IsProcessFolder(name, Process));

        [Theory]
        [InlineData("02 - PROCESSOS")]
        [InlineData("03 - PROCESSO")]
        [InlineData("")]
        public void ProcessFolder_OtherNamesDoNotMatch(string name) =>
            Assert.False(ToolroomPaths.IsProcessFolder(name, Process));

        [Fact]
        public void ProcessFolder_CustomNameFromConfig() =>
            Assert.True(ToolroomPaths.IsProcessFolder("05-usinagem", "05 - USINAGEM"));

        [Fact]
        public void Combine_EmptyRootMeansNoLibrary()
        {
            Assert.Null(ToolroomPaths.Combine("", ToolroomPaths.LibraryRelative));
            Assert.Null(ToolroomPaths.Combine("   ", ToolroomPaths.LibraryRelative));
            Assert.Equal(@"D:\Ferramentaria\01 - Biblioteca", ToolroomPaths.Combine(@"D:\Ferramentaria", ToolroomPaths.LibraryRelative));
        }

        [Fact]
        public void DefaultRoot_KeepsTheOldServerPaths()
        {
            // Quem nunca mexeu no config.json continua com os mesmos caminhos de antes.
            Assert.Equal(@"\\servidor02\ferramentaria$\01 - Biblioteca\Padrões\Preferences\Templates\PanFlight",
                ToolroomPaths.Combine(ToolroomPaths.DefaultRoot, ToolroomPaths.TemplatesRelative));
            Assert.Equal(@"\\servidor02\ferramentaria$\09 - Projetos\Projetos Atuais\01 - PORTA MOLDES\" +
                         MoldBaseStandards.MudFrameName + @"\" + MoldBaseStandards.MudFrameName + ".asm",
                ToolroomPaths.Combine(ToolroomPaths.DefaultRoot, MoldBaseStandards.MudFrameRelative));
        }

        [Fact]
        public void TemplateFolder_NullFollowsRoot_EmptyMeansLocalCopy()
        {
            var cfg = new AutoEdmConfig { ToolroomFolder = @"D:\Ferr", TemplateFolder = null };
            Assert.Equal(@"D:\Ferr\" + ToolroomPaths.TemplatesRelative, cfg.ResolveTemplateFolder());
            cfg.TemplateFolder = "";
            Assert.Equal("", cfg.ResolveTemplateFolder());
            cfg.TemplateFolder = @"E:\Templates";
            Assert.Equal(@"E:\Templates", cfg.ResolveTemplateFolder());
            cfg = new AutoEdmConfig { ToolroomFolder = "", TemplateFolder = null };
            Assert.Equal("", cfg.ResolveTemplateFolder());
        }

        [Fact]
        public void ProcessRootIn_ChosenMoldFolderGetsTheSubfolder()
        {
            Assert.Equal(@"D:\Moldes\MD-1\02 - PROCESSO", ToolroomPaths.ProcessRootIn(@"D:\Moldes\MD-1", Process));
            Assert.Equal(@"D:\Moldes\MD-1\02-processo", ToolroomPaths.ProcessRootIn(@"D:\Moldes\MD-1\02-processo", Process));
            Assert.Equal(@"D:\Moldes\peca\02 - PROCESSO", ToolroomPaths.SuggestProcessRoot(@"D:\Moldes\peca\x.par", Process));
        }

        [Fact]
        public void FindProcessRoot_ClimbsFromThePartFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), "toolroom-" + Guid.NewGuid().ToString("N"));
            try
            {
                string mold = Path.Combine(root, "MD-1");
                string deep = Path.Combine(mold, "01 - PROJETO", "sub");
                Directory.CreateDirectory(deep);
                Directory.CreateDirectory(Path.Combine(mold, "02-Processo"));
                Assert.Equal(Path.Combine(mold, "02-Processo"), ToolroomPaths.FindProcessRoot(deep, Process));
                Assert.Null(ToolroomPaths.FindProcessRoot(deep, "05 - USINAGEM"));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Fact]
        public void Plans_UseTheChosenProcessFolderEvenIfItDoesNotExistYet()
        {
            string root = Path.Combine(Path.GetTempPath(), "toolroom-" + Guid.NewGuid().ToString("N"));
            try
            {
                string part = Path.Combine(root, "solta", "15428.204.par");
                Directory.CreateDirectory(Path.GetDirectoryName(part));
                File.WriteAllText(part, "");
                string chosen = Path.Combine(root, "solta", Process);   // ainda não existe: nasce no Build

                ProcessSetupPlan edm = ProcessSetupBuilder.Plan(SetupKind.Edm, part, chosen);
                Assert.True(edm.Ready, edm.Error);
                Assert.Equal(Path.Combine(chosen, "15428.204", "15428.204_EDM"), edm.Folder);

                ProcessDrawingPlan proc = ProcessDrawingBuilder.Plan(part, ProcessMachine.Cdu, chosen);
                Assert.Null(proc.Error);
                Assert.Equal(Path.Combine(chosen, "15428.204"), proc.Folder);
                Assert.False(Directory.Exists(chosen));   // planejar não cria nada
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }
}
