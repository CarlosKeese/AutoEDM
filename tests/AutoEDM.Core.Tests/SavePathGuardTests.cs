using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Trava do destino de gravação (B7, 2026-11-30): SaveAs para pasta inexistente abre um aviso
    /// modal na SE e trava a ponte até o timeout. A pasta é simulada pelo delegate.
    /// </summary>
    public class SavePathGuardTests
    {
        private static bool Exists(string dir) => dir == @"C:\existe";

        [Theory]
        [InlineData("SaveAs")]
        [InlineData("saveas")]
        [InlineData("SaveCopyAs")]
        [InlineData("SaveAsFlatDXFEx")]
        public void Pasta_inexistente_e_recusada(string member)
        {
            string r = SavePathGuard.Check(member, new object[] { @"C:\nao\existe\p.par" }, Exists);
            Assert.StartsWith("RECUSADO: a pasta não existe", r);
        }

        [Fact]
        public void Pasta_existente_passa()
        {
            Assert.Null(SavePathGuard.Check("SaveAs", new object[] { @"C:\existe\p.par", 1 }, Exists));
        }

        [Fact]
        public void Caminho_relativo_e_recusado()
        {
            Assert.Contains("caminho COMPLETO", SavePathGuard.Check("SaveAs", new object[] { "p.par" }, Exists));
        }

        [Theory]
        [InlineData(@"C:\existe\a?b.par")]
        [InlineData(@"C:\existe\")]
        public void Nome_invalido_e_recusado(string path)
        {
            Assert.Contains("nome do arquivo é inválido", SavePathGuard.Check("SaveCopyAs", new object[] { path }, Exists));
        }

        [Fact]
        public void Destino_vazio_e_recusado()
        {
            Assert.Contains("sem arquivo de destino", SavePathGuard.Check("SaveAs", new object[] { " " }, Exists));
        }

        [Theory]
        [InlineData("Save")]
        [InlineData("Close")]
        [InlineData("Open")]
        public void Outros_membros_nao_sao_conferidos(string member)
        {
            Assert.Null(SavePathGuard.Check(member, new object[] { @"C:\nao\existe\p.par" }, Exists));
        }

        [Fact]
        public void Primeiro_argumento_que_nao_e_texto_nao_e_conferido()
        {
            Assert.Null(SavePathGuard.Check("SaveAs", new object[] { 3 }, Exists));
            Assert.Null(SavePathGuard.Check("SaveAs", new object[0], Exists));
            Assert.Null(SavePathGuard.Check("SaveAs", null, Exists));
        }
    }
}
