#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// O servidor MCP como PROCESSO, falando pelo stdio de verdade (plano A1 de docs/PLANO_TESTE_MCP.md).
    /// O <see cref="McpProtocolTests"/> cobre o protocolo sem processo; aqui se prova o que só o
    /// processo mostra: o stdout tem SÓ JSON-RPC, uma mensagem por linha, sem log do Core vazando
    /// (o Core loga com Console.WriteLine — sem o desvio do Program.Main isso derrubaria a sessão).
    /// O pipe aponta para um nome sorteado: nenhuma SE de verdade é tocada, e o caminho "ponte
    /// fora do ar" (que loga) é exercitado de propósito.
    /// </summary>
    public class McpProcessTests
    {
        private const string Meta =
            "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientCapabilities\":{}}";

        private static (List<string> Stdout, string Stderr, int ExitCode) Run(params string[] lines)
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "AutoEDM.Mcp.exe");
            Assert.True(File.Exists(exe), "AutoEDM.Mcp.exe não foi copiado para a saída dos testes: " + exe);

            var psi = new ProcessStartInfo(exe)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
            };
            psi.Environment["AUTOEDM_BRIDGE_PIPE"] =    // Program.PipeEnvVar (internal)
"AutoEDM.Teste." + Guid.NewGuid().ToString("N");

            using var p = Process.Start(psi)!;
            var stderr = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (stderr) stderr.AppendLine(e.Data); };
            p.BeginErrorReadLine();

            // Sem BOM e com \n puro: é o que um cliente MCP manda.
            using (var stdin = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { NewLine = "\n" })
                foreach (string l in lines) stdin.WriteLine(l);   // fechar o stdin = fim normal do servidor

            string all = p.StandardOutput.ReadToEnd();
            Assert.True(p.WaitForExit(30_000), "o servidor não terminou depois de o stdin fechar");
            p.WaitForExit();   // drena o stderr assíncrono

            var stdout = all.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.Length > 0).ToList();
            lock (stderr) return (stdout, stderr.ToString(), p.ExitCode);
        }

        [Fact]
        public void BothEras_StdoutIsOnlyJsonRpc_OneMessagePerLine()
        {
            var (stdout, _, exit) = Run(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"server/discover\",\"params\":{" + Meta + "}}",
                "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\",\"params\":{" + Meta + "}}",
                // ponte fora do ar: o BridgeClient falha e o Core pode logar — nada disso pode ir ao stdout
                "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\"," + Meta + "}}",
                "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":99}}",  // id não pendente: sem resposta, sem efeito
                "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}",
                "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}",                               // sem resposta
                "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"ping\"}",
                "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\"}}",
                "{nao é json");

            Assert.Equal(0, exit);
            Assert.Equal(7, stdout.Count);   // 9 linhas − 2 notificações

            var ids = new List<string>();
            foreach (string line in stdout)
            {
                JsonObject msg = Assert.IsType<JsonObject>(JsonNode.Parse(line));   // cada linha é UM objeto JSON
                Assert.Equal("2.0", (string)msg["jsonrpc"]!);
                ids.Add(msg["id"]?.ToJsonString() ?? "null");
            }
            // O stdin é lido em paralelo com a ponte (McpDispatcher): a ordem entre respostas não é fixa.
            Assert.Equal(new[] { "1", "2", "3", "4", "5", "6", "null" }, ids.OrderBy(s => s == "null" ? "~" : s, StringComparer.Ordinal));

            // Ponte fora do ar = resultado com isError e texto acionável, não erro de protocolo.
            JsonNode call = JsonNode.Parse(stdout[ids.IndexOf("3")])!["result"]!;
            Assert.True((bool)call["isError"]!);
            Assert.Equal("complete", (string)call["resultType"]!);
            Assert.False(string.IsNullOrWhiteSpace((string)call["content"]![0]!["text"]!));

            Assert.Equal(-32700, (int)JsonNode.Parse(stdout[ids.IndexOf("null")])!["error"]!["code"]!);
        }

        [Fact]
        public void ToolsList_TravelsAsAsciiOnOneLine()
        {
            // Acentos e travessões das descrições vão escapados: a linha é ASCII puro, então a
            // codepage do console não interfere, e nenhum \n do texto quebra o enquadramento.
            var (stdout, _, _) = Run("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{" + Meta + "}}");

            string line = Assert.Single(stdout);
            Assert.All(line, c => Assert.True(c < 128, $"caractere não-ASCII U+{(int)c:X4} na linha do protocolo"));
            Assert.True(JsonNode.Parse(line)!["result"]!["tools"]!.AsArray().Count > 0);
        }
    }
}
