using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using AutoEDM.Mcp;
using AutoEDM.Mcp.Server;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// PLANO_TESTE_MCP B2: o stdin é lido enquanto a ferramenta roda. A "SE" é um delegate que
    /// fica preso num portão até o teste soltar.
    /// </summary>
    public class McpDispatcherTests : IDisposable
    {
        private readonly ManualResetEventSlim _gate = new(false);
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ConcurrentQueue<string> _calls = new();
        private readonly BlockingCollection<JsonObject> _sent = new();
        private readonly McpDispatcher _d;

        public McpDispatcherTests()
        {
            var p = new McpProtocol((tool, args) =>
            {
                _calls.Enqueue(tool);
                _entered.Set();
                _gate.Wait(TimeSpan.FromSeconds(10));
                return new BridgeResponse { Ok = true, Text = "ok:" + tool };
            });
            _d = new McpDispatcher(p, json => _sent.Add((JsonObject)JsonNode.Parse(json)!), TimeSpan.FromMilliseconds(40));
        }

        public void Dispose()
        {
            _gate.Set();
            _d.Complete();
        }

        private const string Meta =
            "\"" + McpProtocol.MetaProtocolVersion + "\":\"" + McpProtocol.ModernVersion + "\",\"" +
            McpProtocol.MetaClientCapabilities + "\":{}";

        private static string Call(int id, string extraMeta = "") =>
            "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"tools/call\",\"params\":{\"name\":\"se_status\"," +
            "\"arguments\":{},\"_meta\":{" + Meta + extraMeta + "}}}";

        private static string Cancel(int id) =>
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":" + id + "}}";

        private JsonObject Next() =>
            _sent.TryTake(out JsonObject m, TimeSpan.FromSeconds(5)) ? m : throw new TimeoutException("nada enviado");

        private List<JsonObject> Drain()
        {
            _gate.Set();
            _d.Complete();
            return _sent.ToList();
        }

        private static bool IsResponse(JsonObject m, int id) => m["id"]?.GetValue<int>() == id;

        [Fact]
        public void Tools_list_responde_com_ferramenta_presa_na_SE()
        {
            _d.Post(Call(1));
            Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));

            _d.Post("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\",\"params\":{\"_meta\":{" + Meta + "}}}");
            JsonObject list = Next();
            Assert.True(IsResponse(list, 2));
            Assert.NotNull(list["result"]?["tools"]);

            List<JsonObject> rest = Drain();
            Assert.Contains(rest, m => IsResponse(m, 1));
        }

        [Fact]
        public void Cancelada_na_fila_nunca_chega_a_SE()
        {
            _d.Post(Call(1));
            Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));
            _d.Post(Call(2));
            _d.Post(Cancel(2));

            List<JsonObject> sent = Drain();
            Assert.Single(_calls);                                  // só a 1ª foi à SE
            Assert.Contains(sent, m => IsResponse(m, 1));
            Assert.DoesNotContain(sent, m => IsResponse(m, 2));
        }

        [Fact]
        public void Cancelada_em_andamento_nao_tem_resposta()
        {
            _d.Post(Call(1));
            Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));
            _d.Post(Cancel(1));

            List<JsonObject> sent = Drain();
            Assert.Single(_calls);
            Assert.DoesNotContain(sent, m => IsResponse(m, 1));
        }

        [Fact]
        public void Progresso_enquanto_espera_e_nada_depois_da_resposta()
        {
            _d.Post(Call(1, ",\"progressToken\":\"tk\""));
            Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));
            JsonObject first = Next();
            Assert.Equal("notifications/progress", first["method"]?.GetValue<string>());
            Assert.Equal("tk", first["params"]?["progressToken"]?.GetValue<string>());

            Drain();
            Thread.Sleep(150);                                      // um tique a mais não pode sair
            List<JsonObject> sent = _sent.ToList();

            int resp = sent.FindIndex(m => IsResponse(m, 1));
            Assert.True(resp >= 0);
            Assert.Equal(resp, sent.Count - 1);                     // a resposta é a última mensagem
            var progress = new[] { first }.Concat(sent.Take(resp))
                .Select(m => m["params"]!["progress"]!.GetValue<int>()).ToList();
            Assert.True(progress.Zip(progress.Skip(1), (a, b) => b > a).All(x => x), "progress tem de crescer");
        }

        [Fact]
        public void Registra_uma_vez_se_o_cliente_pede_progresso()
        {
            var notes = new ConcurrentQueue<string>();
            var p = new McpProtocol((t, a) => new BridgeResponse { Ok = true, Text = "ok" });
            var d = new McpDispatcher(p, _ => { }, note: notes.Enqueue);
            d.Post(Call(1));
            d.Post(Call(2, ",\"progressToken\":\"a\""));
            d.Post(Call(3));
            d.Post(Call(4, ",\"progressToken\":\"b\""));
            d.Complete();

            Assert.Equal(2, notes.Count);                           // uma de cada, não uma por pedido
            Assert.Contains(notes, n => n.Contains("SEM progressToken"));
            Assert.Contains(notes, n => n.Contains("pede progresso"));
        }

        [Fact]
        public void Etapa_da_ponte_vira_aviso_de_progresso_na_hora()
        {
            // M7: a ponte manda a etapa ("Primitivo criado — chassi"); o aviso sai sem esperar o tique.
            var sent = new BlockingCollection<JsonObject>();
            var p = new McpProtocol((tool, args, progress) =>
            {
                progress?.Invoke("Primitivo criado — chassi");
                return new BridgeResponse { Ok = true, Text = "ok" };
            });
            var d = new McpDispatcher(p, json => sent.Add((JsonObject)JsonNode.Parse(json)!), TimeSpan.FromHours(1));
            d.Post(Call(1, ",\"progressToken\":7"));
            d.Complete();

            List<JsonObject> all = sent.ToList();
            Assert.Equal(2, all.Count);
            Assert.Equal("notifications/progress", all[0]["method"]!.GetValue<string>());
            Assert.Equal(7, all[0]["params"]!["progressToken"]!.GetValue<int>());
            Assert.Contains("Primitivo criado — chassi", all[0]["params"]!["message"]!.GetValue<string>());
            Assert.True(IsResponse(all[1], 1));

            // Sem token, o callback nem chega à ponte.
            Action<string> seen = null;
            var q = new McpProtocol((tool, args, progress) => { seen = progress; return new BridgeResponse { Ok = true, Text = "ok" }; });
            var d2 = new McpDispatcher(q, _ => { });
            d2.Post(Call(1));
            d2.Complete();
            Assert.Null(seen);
        }

        [Fact]
        public void Sem_token_nao_ha_progresso()
        {
            _d.Post(Call(1));
            Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));
            Thread.Sleep(150);
            List<JsonObject> sent = Drain();
            Assert.Single(sent);
            Assert.True(IsResponse(sent[0], 1));
        }
    }
}
