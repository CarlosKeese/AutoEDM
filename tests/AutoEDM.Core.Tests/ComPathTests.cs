using System;
using System.Collections.Generic;
using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// O caminho COM que o agente escreve em 'se_com_ler' / 'se_com_chamar'. A análise do texto e a
    /// regra "leitura não executa método" são testáveis sem Solid Edge: o InvokeMember trata um
    /// objeto .NET comum do mesmo jeito.
    /// </summary>
    public class ComPathTests
    {
        public sealed class Leaf
        {
            public int Value { get; set; } = 42;
            public bool Deleted { get; private set; }
            public void Delete() { Deleted = true; }
        }

        public sealed class Bag
        {
            public Leaf Only { get; } = new Leaf();
            public Leaf Item(int index) => index == 1 ? Only : null;
            public string Named(string key) => "<" + key + ">";
        }

        [Fact]
        public void Parse_SplitsRootStepsAndArguments()
        {
            List<ComPathSegment> s = ComPath.Parse("doc.Models.Item(1).Body.Faces(1)[3].Style('Azul claro', 2.5, true)");

            Assert.Equal(new[] { "doc", "Models", "Item", "Body", "Faces", "Item", "Style" }, s.ConvertAll(x => x.Name).ToArray());
            Assert.Null(s[1].Args);                       // propriedade simples
            Assert.Equal(new object[] { 1 }, s[2].Args);
            Assert.Equal(new object[] { 3 }, s[5].Args);  // [3] = Item(3)
            Assert.Equal(new object[] { "Azul claro", 2.5, true }, s[6].Args);
        }

        [Fact]
        public void Parse_AcceptsHandleRootAndNegativeNumbers()
        {
            List<ComPathSegment> s = ComPath.Parse("$12.Move(-0.02, 1e-3)");
            Assert.Equal("$12", s[0].Name);
            Assert.Equal(new object[] { -0.02, 0.001 }, s[1].Args);
        }

        [Theory]
        [InlineData("")]
        [InlineData("doc.")]
        [InlineData("doc..Models")]
        [InlineData("doc.Item(1")]
        [InlineData("doc.Item(abc)")]
        [InlineData("doc(1).Models")]
        [InlineData("[1].Name")]
        public void Parse_RejectsMalformedPaths(string path) => Assert.Throws<FormatException>(() => ComPath.Parse(path));

        [Fact]
        public void Evaluate_WalksPropertiesAndItem()
        {
            var bag = new Bag();
            Assert.Equal(42, ComPath.Evaluate(_ => bag, "x.Only.Value", readOnly: true));
            Assert.Equal(42, ComPath.Evaluate(_ => bag, "x.Item(1).Value", readOnly: true));
            Assert.Equal(42, ComPath.Evaluate(_ => bag, "x[1].Value", readOnly: true));
        }

        [Fact]
        public void Evaluate_ReadOnly_NeverRunsAMethod()
        {
            // A garantia de 'se_com_ler': um caminho de leitura não executa Delete/Save/Close.
            var bag = new Bag();
            var ex = Assert.Throws<InvalidOperationException>(() => ComPath.Evaluate(_ => bag, "x.Only.Delete()", readOnly: true));
            Assert.False(bag.Only.Deleted);
            Assert.Contains("se_com_chamar", ex.Message);

            Assert.Throws<InvalidOperationException>(() => ComPath.Evaluate(_ => bag, "x.Named('a')", readOnly: true));
            Assert.Equal("<a>", ComPath.Evaluate(_ => bag, "x.Named('a')", readOnly: false));
        }

        [Fact]
        public void Evaluate_SaysWhichStepFailed()
        {
            var ex = Assert.Throws<InvalidOperationException>(() => ComPath.Evaluate(_ => new Bag(), "x.Only.Nope.Value", readOnly: true));
            Assert.Contains("x.Only.Nope", ex.Message);

            ex = Assert.Throws<InvalidOperationException>(() => ComPath.Evaluate(_ => new Bag(), "x.Item(2).Value", readOnly: true));
            Assert.Contains("devolveu vazio", ex.Message);
        }

        // ------------------------------------------------- trava do FWKAUTO (PropertySets.Item)

        public sealed class FakeSet
        {
            public string Name { get; set; }
        }

        /// <summary>Imita o PropertySets da SE: qualquer Item que não seja um índice 1..Count
        /// "derruba" o FWKAUTO (aqui, marca Crashed).</summary>
        public sealed class FakePropertySets
        {
            private readonly FakeSet[] _sets =
            {
                new FakeSet { Name = "SummaryInformation" }, new FakeSet { Name = "ProjectInformation" }, new FakeSet { Name = "Custom" }
            };
            public bool Crashed { get; private set; }
            public int Count => _sets.Length;
            public FakeSet Item(object key)
            {
                if (key is int i && i >= 1 && i <= _sets.Length) return _sets[i - 1];
                Crashed = true;
                return null;
            }
        }

        private static object Guarded(FakePropertySets ps, string path) =>
            ComPath.Evaluate(_ => new { Properties = ps }, path, readOnly: true, guardedItem: o => o is FakePropertySets);

        [Theory]
        [InlineData("x.Properties.Item(0)", "fora de 1..3")]
        [InlineData("x.Properties[4]", "fora de 1..3")]
        [InlineData("x.Properties.Item(-1)", "fora de 1..3")]
        [InlineData("x.Properties.Item('MechanicalModeling')", "Existem 3: SummaryInformation, ProjectInformation, Custom")]
        [InlineData("x.Properties.Item(1, 2)", "exatamente uma chave")]
        public void PropertySetsItem_BadKey_IsRefusedBeforeReachingSolidEdge(string path, string expected)
        {
            var ps = new FakePropertySets();
            var ex = Assert.Throws<InvalidOperationException>(() => Guarded(ps, path));
            Assert.Contains(expected, ex.Message);
            Assert.False(ps.Crashed);
        }

        [Fact]
        public void PropertySetsItem_ValidIndexOrExistingName_Works_WithoutPassingTheName()
        {
            var ps = new FakePropertySets();
            Assert.Equal("ProjectInformation", Guarded(ps, "x.Properties.Item(2).Name"));
            Assert.Equal("Custom", Guarded(ps, "x.Properties['custom'].Name"));   // nome sem diferenciar maiúsculas
            Assert.False(ps.Crashed);
        }

        [Fact]
        public void PropertySetsItem_WithoutGuard_WouldCrash()
        {
            // Prova que o falso imita o perigo: sem a trava, o nome chega ao Item e "derruba".
            var ps = new FakePropertySets();
            ComPath.Evaluate(_ => new { Properties = ps }, "x.Properties.Item('Custom')", readOnly: true);
            Assert.True(ps.Crashed);
        }

        [Fact]
        public void GroupOccurrences_CollapsesRepeatsIntoRanges()
        {
            var input = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(1, "15428.101.par"),
                new KeyValuePair<int, string>(2, "13337.par"),
                new KeyValuePair<int, string>(3, "13337.par"),
                new KeyValuePair<int, string>(4, "13337.par"),
                new KeyValuePair<int, string>(5, "8937.par"),
                new KeyValuePair<int, string>(6, "13337.par"),
                new KeyValuePair<int, string>(7, "8937.PAR"),
            };

            Assert.Equal(
                new[] { "[1] 15428.101.par", "13337.par  ×4  (índices 2–4, 6)", "8937.par  ×2  (índices 5, 7)" },
                SeToolRunner.GroupOccurrences(input).ToArray());
        }

        [Fact]
        public void NewTools_AreInTheCatalog_WithTheRightWriteFlag()
        {
            foreach (string read in new[] { "se_captura", "se_documentos", "se_ativar_documento", "se_selecionar", "se_com_ler", "se_rascunhos" })
                Assert.False(ToolCatalog.Find(read).Writes, read + " é leitura.");
            foreach (string write in new[] { "se_abrir_documento", "se_fechar_documento", "se_com_chamar", "se_limpar_rascunhos" })
                Assert.True(ToolCatalog.Find(write).Writes, write + " tem de exigir a escrita liberada.");
        }
    }
}
