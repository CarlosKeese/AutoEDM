using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Trava da edição em contexto (incidente do EE01, 2026-10-19): com qualquer documento em
    /// contexto, o agente não abre, fecha nem grava documento. Objetos .NET no lugar da SE.
    /// </summary>
    public class InPlaceGuardTests
    {
        public sealed class FakePart
        {
            public string Name { get; set; }
            public bool InPlaceActivated { get; set; }
        }

        public sealed class FakeAssembly
        {
            public string Name { get; set; }
            public bool ModelingInAssembly { get; set; }
        }

        public sealed class FakeDraft
        {
            public string Name { get; set; } = "Desenho.dft";   // sem nenhum dos dois flags
        }

        public sealed class FakeDocs
        {
            private readonly object[] _d;
            public FakeDocs(params object[] d) { _d = d; }
            public int Count => _d.Length;
            public object Item(int i) => _d[i - 1];
        }

        public sealed class FakeApp
        {
            public object ActiveDocument { get; set; }
            public FakeDocs Documents { get; set; } = new FakeDocs();
        }

        [Fact]
        public void ActivePartInContext_IsFound()
        {
            var part = new FakePart { Name = "EE01.par", InPlaceActivated = true };
            var app = new FakeApp { ActiveDocument = part, Documents = new FakeDocs(new FakeAssembly { Name = "Molde.asm" }) };
            Assert.Equal("EE01.par", InPlaceGuard.FindInPlaceDocument(app));
        }

        [Fact]
        public void InContextDocumentAmongTheOpenOnes_IsFound_EvenIfTheActiveIsClean()
        {
            var app = new FakeApp
            {
                ActiveDocument = new FakeDraft(),
                Documents = new FakeDocs(new FakeDraft(), new FakeAssembly { Name = "Molde.asm", ModelingInAssembly = true })
            };
            Assert.Equal("Molde.asm", InPlaceGuard.FindInPlaceDocument(app));
        }

        [Fact]
        public void NothingInContext_ReturnsNull()
        {
            var app = new FakeApp
            {
                ActiveDocument = new FakePart { Name = "A.par" },
                Documents = new FakeDocs(new FakePart { Name = "A.par" }, new FakeAssembly { Name = "M.asm" }, new FakeDraft())
            };
            Assert.Null(InPlaceGuard.FindInPlaceDocument(app));
            Assert.Null(InPlaceGuard.FindInPlaceDocument(new FakeApp()));   // sem documento ativo
            Assert.Null(InPlaceGuard.FindInPlaceDocument(null));
        }

        [Theory]
        [InlineData("Open", true)]
        [InlineData("OpenWithTemplate", true)]
        [InlineData("close", true)]
        [InlineData("SaveAs", true)]
        [InlineData("SaveCopyAs", true)]
        [InlineData("Save", false)]          // grava o próprio arquivo, não descarrega nada
        [InlineData("Activate", false)]
        [InlineData("GetTransform", false)]
        [InlineData("", false)]
        public void RiskyMembers(string member, bool risky) => Assert.Equal(risky, InPlaceGuard.IsRiskyMember(member));

        [Fact]
        public void Refusal_NamesTheDocumentAndTheWayOut()
        {
            string r = InPlaceGuard.Refusal("EE01.par", "Fechar documento");
            Assert.StartsWith("RECUSADO", r);
            Assert.Contains("EE01.par", r);
            Assert.Contains("sair da edição em contexto", r);
        }
    }
}
