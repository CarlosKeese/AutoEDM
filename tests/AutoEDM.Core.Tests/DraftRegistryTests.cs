using System.Linq;
using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>PLANO_TESTE_MCP M4: quem é rascunho do agente (a parte que não precisa da SE).</summary>
    public class DraftRegistryTests
    {
        [Fact]
        public void NewOnes_sao_os_documentos_que_nao_estavam_antes()
        {
            Assert.Equal(new[] { 1, 3 }, DraftRegistry.NewOnes(new long[] { 10, 20 }, new long[] { 10, 30, 20, 40 }));
            Assert.Empty(DraftRegistry.NewOnes(new long[] { 10, 20 }, new long[] { 20 }));      // fechar não registra
            Assert.Equal(new[] { 0 }, DraftRegistry.NewOnes(new long[0], new long[] { 5 }));
        }

        [Theory]
        [InlineData("Peça1", true)]
        [InlineData("", true)]
        [InlineData(null, true)]
        [InlineData(@"C:\moldes\15428\15428.101.par", false)]
        [InlineData("//servidor/moldes/x.par", false)]
        public void NeverSaved_e_o_FullName_sem_pasta(string fullName, bool expected) =>
            Assert.Equal(expected, DraftRegistry.NeverSaved(fullName));

        [Fact]
        public void So_ferramentas_de_experimento_registram()
        {
            // Desenho 2D ou peça codificada pedidos de verdade nunca podem virar rascunho.
            Assert.Equal(new[] { "se_com_chamar", "se_modelar" }, DraftRegistry.Sources.OrderBy(s => s));
        }

        [Fact]
        public void Registro_nao_duplica_e_remove()
        {
            var r = new DraftRegistry();
            r.Register(7, new object(), "Peça1", "se_modelar");
            r.Register(7, new object(), "Peça1", "se_modelar");
            r.Register(8, new object(), "Peça2", "se_com_chamar");
            Assert.Equal(new[] { "Peça1", "Peça2" }, r.Entries.Select(e => e.Name));
            r.Remove(r.Entries[0]);
            Assert.Equal("Peça2", Assert.Single(r.Entries).Name);
        }
    }
}
