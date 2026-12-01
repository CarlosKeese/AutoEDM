#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using AutoEDM.Mcp;
using AutoEDM.Mcp.Server;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// O protocolo MCP do servidor nas duas eras: 2026-07-28 (sem handshake, metadados em
    /// <c>_meta</c> a cada pedido) e as revisões antigas (<c>initialize</c> + <c>ping</c>).
    /// A ponte é trocada por um delegate falso — nada de SE nem de pipe.
    /// </summary>
    public class McpProtocolTests
    {
        private readonly List<(string Tool, string Args)> _calls = new();

        private McpProtocol NewProtocol() => new((tool, args) =>
        {
            _calls.Add((tool, args));
            return new BridgeResponse { Ok = true, Text = "ok:" + tool };
        });

        private static string Meta(string version = McpProtocol.ModernVersion) =>
            "\"_meta\":{\"" + McpProtocol.MetaProtocolVersion + "\":\"" + version + "\",\"" +
            McpProtocol.MetaClientCapabilities + "\":{}}";

        private static JsonObject Send(McpProtocol p, string line) => (JsonObject)p.Handle(line)!;

        // ------------------------------------------------------------- era nova

        [Fact]
        public void Discover_DeclaresVersionsCapabilitiesAndCacheHints()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"server/discover\",\"params\":{" + Meta() + "}}");

            JsonNode res = r["result"]!;
            Assert.Equal("complete", (string)res["resultType"]!);
            var versions = res["supportedVersions"]!.AsArray().Select(v => (string)v!).ToList();
            Assert.Equal(McpProtocol.ModernVersion, versions[0]);
            Assert.Contains("2025-11-25", versions);
            Assert.NotNull(res["capabilities"]!["tools"]);
            Assert.Equal("public", (string)res["cacheScope"]!);
            Assert.True((int)res["ttlMs"]! >= 0);
            Assert.Equal("autoedm", (string)res["_meta"]![McpProtocol.MetaServerInfo]!["name"]!);
        }

        [Fact]
        public void ToolsList_Modern_WorksWithoutHandshake_AndCarriesCacheHints()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":\"a\",\"method\":\"tools/list\",\"params\":{" + Meta() + "}}");

            JsonNode res = r["result"]!;
            Assert.Equal("a", (string)r["id"]!);
            Assert.Equal("complete", (string)res["resultType"]!);
            Assert.Equal(ToolCatalog.All.Count, res["tools"]!.AsArray().Count);
            Assert.Equal("public", (string)res["cacheScope"]!);
            Assert.Equal(McpProtocol.ListTtlMs, (int)res["ttlMs"]!);

            // inputSchema é objeto (não texto) e a anotação de leitura segue a trava de escrita.
            foreach (JsonNode? t in res["tools"]!.AsArray())
            {
                Assert.Equal("object", (string)t!["inputSchema"]!["type"]!);
                ToolSpec spec = ToolCatalog.Find((string)t["name"]!)!;
                Assert.Equal(!spec.Writes, (bool)t["annotations"]!["readOnlyHint"]!);
                if (spec.Writes)
                {
                    Assert.Equal(!spec.Additive, (bool)t["annotations"]!["destructiveHint"]!);
                    Assert.Equal(spec.Idempotent, (bool)t["annotations"]!["idempotentHint"]!);
                }
                else
                {
                    Assert.Null(t["annotations"]!["destructiveHint"]);
                    Assert.Null(t["annotations"]!["idempotentHint"]);
                }
            }
        }

        [Fact]
        public void Anotacoes_de_escrita_sao_decisao_explicita()
        {
            // destructiveHint:false deixa o cliente tratar a ferramenta como inofensiva: entrar nesta
            // lista é decisão (só acrescenta, nunca apaga nem altera), não acidente.
            Assert.Equal(new[] { "se_modelar", "se_nova_peca" },
                ToolCatalog.All.Where(t => t.Additive).Select(t => t.Name).OrderBy(n => n));
            Assert.Equal(new[] { "se_curvas_superficies", "se_limpar_rascunhos", "se_ordenar_pathfinder" },
                ToolCatalog.All.Where(t => t.Idempotent).Select(t => t.Name).OrderBy(n => n));
            Assert.All(ToolCatalog.All.Where(t => t.Additive || t.Idempotent), t => Assert.True(t.Writes, t.Name));
        }

        [Fact]
        public void ToolsCall_Modern_ForwardsArgumentsAndMarksComplete()
        {
            McpProtocol p = NewProtocol();
            JsonObject r = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\",\"arguments\":{\"x\":1}," + Meta() + "}}");

            Assert.Equal("complete", (string)r["result"]!["resultType"]!);
            Assert.False((bool)r["result"]!["isError"]!);
            Assert.Equal("ok:se_status", (string)r["result"]!["content"]![0]!["text"]!);
            Assert.Equal(("se_status", "{\"x\":1}"), _calls.Single());
        }

        [Fact]
        public void ToolsCall_Modern_UnknownTool_IsInvalidParams()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"nao_existe\"," + Meta() + "}}");

            Assert.Equal(-32602, (int)r["error"]!["code"]!);
            Assert.Empty(_calls);
        }

        [Theory]
        [InlineData("[1,2]")]
        [InlineData("\"texto\"")]
        [InlineData("7")]
        public void ToolsCall_ArgumentsNotAnObject_IsToolError_InBothEras(string args)
        {
            // Spec 2026-07-28: argumento inválido = resultado com isError (o modelo lê e corrige),
            // não erro JSON-RPC. E a ponte nem é chamada.
            McpProtocol p = NewProtocol();
            JsonObject modern = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\",\"arguments\":" + args + "," + Meta() + "}}");
            Assert.True((bool)modern["result"]!["isError"]!);
            Assert.Equal("complete", (string)modern["result"]!["resultType"]!);

            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}");
            JsonObject legacy = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\",\"arguments\":" + args + "}}");
            Assert.True((bool)legacy["result"]!["isError"]!);

            Assert.Empty(_calls);
        }

        [Fact]
        public void Modern_UnsupportedVersion_Returns32022WithSupportedList()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/list\",\"params\":{" + Meta("2099-01-01") + "}}");

            Assert.Equal(McpProtocol.UnsupportedProtocolVersion, (int)r["error"]!["code"]!);
            Assert.Equal("2099-01-01", (string)r["error"]!["data"]!["requested"]!);
            Assert.Contains(McpProtocol.ModernVersion, r["error"]!["data"]!["supported"]!.AsArray().Select(v => (string)v!));
        }

        [Fact]
        public void Modern_MissingClientCapabilities_IsInvalidParams()
        {
            string line = "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/list\",\"params\":{\"_meta\":{\"" +
                          McpProtocol.MetaProtocolVersion + "\":\"" + McpProtocol.ModernVersion + "\"}}}";

            Assert.Equal(-32602, (int)Send(NewProtocol(), line)["error"]!["code"]!);
        }

        [Fact]
        public void Modern_PingWasRemoved()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\",\"params\":{" + Meta() + "}}");

            Assert.Equal(-32601, (int)r["error"]!["code"]!);
        }

        [Fact]
        public void NoMetaAndNoHandshake_IsInvalidParams_NamingTheVersions()
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"tools/list\"}");

            Assert.Equal(-32602, (int)r["error"]!["code"]!);
            Assert.Contains(McpProtocol.ModernVersion, r["error"]!["data"]!.AsArray().Select(v => (string)v!));
        }

        [Fact]
        public void Modern_DoesNotDependOnAnEarlierInitialize()
        {
            // Mesmo depois de um initialize antigo, um pedido com _meta é servido pela era nova.
            McpProtocol p = NewProtocol();
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}");

            JsonObject r = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\",\"params\":{" + Meta() + "}}");

            Assert.Equal("complete", (string)r["result"]!["resultType"]!);
            Assert.NotNull(r["result"]!["ttlMs"]);
        }

        // ------------------------------------------------------------- era antiga

        [Theory]
        [InlineData("2025-06-18", "2025-06-18")]
        [InlineData("2025-11-25", "2025-11-25")]
        [InlineData("2026-07-28", "2025-11-25")]   // a revisão nova não tem initialize
        [InlineData("1999-01-01", "2025-11-25")]
        public void Initialize_NegotiatesALegacyVersion(string asked, string expected)
        {
            JsonObject r = Send(NewProtocol(), "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"" + asked + "\"}}");

            Assert.Equal(expected, (string)r["result"]!["protocolVersion"]!);
            Assert.Equal("autoedm", (string)r["result"]!["serverInfo"]!["name"]!);
            Assert.Null(r["result"]!["resultType"]);
        }

        [Fact]
        public void Legacy_AfterInitialize_ListPingAndCallWorkWithoutMeta()
        {
            McpProtocol p = NewProtocol();
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}");
            Assert.Null(p.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));

            Assert.NotNull(Send(p, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}")["result"]);

            JsonObject list = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}");
            Assert.Equal(ToolCatalog.All.Count, list["result"]!["tools"]!.AsArray().Count);
            Assert.Null(list["result"]!["ttlMs"]);

            JsonObject call = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\"}}");
            Assert.Equal("ok:se_status", (string)call["result"]!["content"]![0]!["text"]!);
            Assert.Equal("{}", _calls.Single().Args);
        }

        [Fact]
        public void Legacy_UnknownTool_ComesBackAsToolError()
        {
            McpProtocol p = NewProtocol();
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}");

            JsonObject r = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"nao_existe\"}}");

            Assert.True((bool)r["result"]!["isError"]!);
        }

        // ------------------------------------------------------------- diagnóstico (B1)

        [Fact]
        public void Note_OneLinePerEra_WithClientInfo_AndResponsesUnchanged()
        {
            var notes = new List<string>();
            var p = new McpProtocol((t, a) => new BridgeResponse { Ok = true, Text = "ok" }, notes.Add);
            string meta = "\"_meta\":{\"" + McpProtocol.MetaProtocolVersion + "\":\"2026-07-28\",\"" + McpProtocol.MetaClientCapabilities +
                          "\":{},\"" + McpProtocol.MetaClientInfo + "\":{\"name\":\"claude-code\",\"version\":\"9.9.9\"}}";

            JsonObject r1 = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{" + meta + "}}");
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\",\"params\":{" + meta + "}}");
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"clientInfo\":{\"name\":\"velho\",\"version\":\"1\"}}}");
            Send(p, "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/list\"}");

            Assert.Equal(2, notes.Count);
            Assert.Contains("nova", notes[0]); Assert.Contains("2026-07-28", notes[0]); Assert.Contains("claude-code 9.9.9", notes[0]);
            Assert.Contains("antiga", notes[1]); Assert.Contains("2025-06-18", notes[1]); Assert.Contains("velho 1", notes[1]);
            Assert.Equal("complete", (string)r1["result"]!["resultType"]!);
        }

        [Fact]
        public void Note_ThatThrows_DoesNotBreakTheResponse()
        {
            var p = new McpProtocol((t, a) => new BridgeResponse { Ok = true, Text = "ok" }, _ => throw new System.IO.IOException("disco"));
            JsonObject r = Send(p, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{" + Meta() + "}}");
            Assert.NotNull(r["result"]);
        }

        // ------------------------------------------------------------- JSON-RPC

        [Fact]
        public void Notifications_AndClientResponses_GetNoReply()
        {
            McpProtocol p = NewProtocol();
            Assert.Null(p.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":1}}"));
            Assert.Null(p.Handle("{\"jsonrpc\":\"2.0\",\"id\":9,\"result\":{}}"));
        }

        [Fact]
        public void Malformed_ReturnsJsonRpcErrors_WithoutThrowing()
        {
            McpProtocol p = NewProtocol();
            Assert.Equal(-32700, (int)Send(p, "{nao é json")["error"]!["code"]!);
            Assert.Equal(-32600, (int)Send(p, "[1,2]")["error"]!["code"]!);
        }
    }
}
