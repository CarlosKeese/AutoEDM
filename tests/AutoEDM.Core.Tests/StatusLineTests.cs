using System;
using System.Linq;
using System.Text.Json;
using AutoEDM.Com;
using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// A última linha do <c>se_status</c> (<c>estado: {…}</c>) é o contrato com o mod <c>ponte-autoedm</c>: quatro chaves
    /// fixas, sem acento, JSON compacto numa linha. O texto humano acima não muda.
    /// </summary>
    public class StatusLineTests
    {
        public sealed class FakeSelectSet { public int Count { get; set; } }

        public sealed class FakeDoc
        {
            public string Name { get; set; } = "Eletrodo1.par";
            public string FullName { get; set; } = @"C:\Moldes\Eletrodo1.par";
            public int Type { get; set; } = 1;
            public int ModelingMode { get; set; } = 1;
            public FakeSelectSet SelectSet { get; set; } = new FakeSelectSet();
        }

        public sealed class FakeDocs { public int Count { get; set; } }

        public sealed class FakeApp
        {
            public string Version { get; set; } = "223.00.13.05";
            public FakeDocs Documents { get; set; } = new FakeDocs { Count = 1 };
            public object ActiveDocument { get; set; }
        }

        private static string Status(object app, BridgeMode mode)
        {
            var runner = new SeToolRunner(() => app, () => mode, () => null);
            BridgeResponse res = runner.Execute(new BridgeRequest { Id = 1, Tool = "se_status", ArgsJson = "{}" });
            Assert.True(res.Ok, res.Text);
            return res.Text;
        }

        /// <summary>A última linha, conferida: prefixo, uma linha só, as quatro chaves na ordem.</summary>
        private static JsonElement LastState(string text)
        {
            string last = text.Replace("\r\n", "\n").Split('\n').Last();
            Assert.StartsWith(StatusLine.Prefix, last);
            JsonElement e = JsonDocument.Parse(last.Substring(StatusLine.Prefix.Length)).RootElement;
            Assert.Equal(new[] { "ponte", "documento", "tipo", "ambiente" }, e.EnumerateObject().Select(p => p.Name));
            return e;
        }

        private static string Get(JsonElement e, string key) =>
            e.GetProperty(key).ValueKind == JsonValueKind.Null ? null : e.GetProperty(key).GetString();

        [Fact]
        public void BridgeOn_WithDocument_EndsWithTheState()
        {
            var app = new FakeApp { ActiveDocument = new FakeDoc() };

            string text = Status(app, BridgeMode.Write);

            Assert.EndsWith("estado: {\"ponte\":\"escrita\",\"documento\":\"Eletrodo1.par\",\"tipo\":\"peca\",\"ambiente\":\"sincrono\"}", text);
            // o texto humano que o mod e os modelos leem continua lá
            Assert.Contains("Modo da ponte MCP: ESCRITA LIBERADA", text);
            Assert.Contains("Documento ATIVO: Eletrodo1.par  —  PEÇA (.par)", text);
            Assert.Contains("Modelagem: SÍNCRONO", text);
        }

        [Fact]
        public void BridgeOn_OrderedPartWithQuotesAndAccents_IsEscapedJson()
        {
            var app = new FakeApp { ActiveDocument = new FakeDoc { Name = "Peça \"A\\B\".par", ModelingMode = 2 } };

            JsonElement e = LastState(Status(app, BridgeMode.ReadOnly));

            Assert.Equal("leitura", Get(e, "ponte"));
            Assert.Equal("Peça \"A\\B\".par", Get(e, "documento"));
            Assert.Equal("ordenado", Get(e, "ambiente"));
        }

        [Fact]
        public void BridgeOn_Drawing_HasNoEnvironment()
        {
            var app = new FakeApp { ActiveDocument = new FakeDoc { Name = "Desenho1.dft", Type = 2, ModelingMode = 0 } };

            JsonElement e = LastState(Status(app, BridgeMode.Write));

            Assert.Equal("desenho", Get(e, "tipo"));
            Assert.Null(Get(e, "ambiente"));
        }

        [Fact]
        public void BridgeOn_NoDocument_StateHasNulls()
        {
            string text = Status(new FakeApp { ActiveDocument = null }, BridgeMode.ReadOnly);

            Assert.Contains("Documento ATIVO: nenhum.", text);
            Assert.EndsWith("estado: {\"ponte\":\"leitura\",\"documento\":null,\"tipo\":null,\"ambiente\":null}", text);
        }

        [Fact]
        public void BridgeOff_StatusEndsWithTheState_OtherToolsDoNot()
        {
            string pipe = "AutoEDM.Test." + Guid.NewGuid().ToString("N");
            using var client = new BridgeClient(connectTimeoutMs: 300, pipeName: pipe, hostProbe: () => SeHostState.Unknown);

            BridgeResponse status = client.Call("se_status", "{}");
            BridgeResponse other = client.Call("se_arvore", "{}");

            Assert.False(status.Ok);
            Assert.Contains("Ninguém está hospedando a ponte", status.Text);
            Assert.EndsWith("estado: {\"ponte\":\"desligada\",\"documento\":null,\"tipo\":null,\"ambiente\":null}", status.Text);
            Assert.DoesNotContain(StatusLine.Prefix, other.Text);
        }

        [Theory]
        [InlineData(1, "peca")]
        [InlineData(8, "peca")]
        [InlineData(2, "desenho")]
        [InlineData(3, "conjunto")]
        [InlineData(4, "chapa")]
        [InlineData(9, "chapa")]
        [InlineData(-1, null)]
        [InlineData(42, "tipo42")]
        public void Kind_IsLowercaseWithoutAccents(int type, string expected) =>
            Assert.Equal(expected, StatusLine.Kind(type));

        [Theory]
        [InlineData(ModelingEnv.Synchronous, "sincrono")]
        [InlineData(ModelingEnv.Ordered, "ordenado")]
        [InlineData(ModelingEnv.Any, null)]
        public void Environment_IsNullWhenItDoesNotApply(ModelingEnv env, string expected) =>
            Assert.Equal(expected, StatusLine.Environment(env));
    }
}
