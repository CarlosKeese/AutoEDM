using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using AutoEDM.Mcp;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Testes da ponte MCP que rodam SEM Solid Edge. Cobrem as três coisas que dariam errado em
    /// silêncio: o contrato de fio, o catálogo que o agente lê, e — a mais importante — a
    /// recusa das ferramentas que escrevem quando a ponte está em somente-leitura.
    /// </summary>
    public class McpBridgeTests
    {
        /// <summary>
        /// Nome de pipe único por teste. A suíte NÃO pode usar o nome de produção: se a Solid Edge
        /// estiver aberta com a ponte ligada, ela já é a dona dele e todo teste de pipe falharia —
        /// um teste que só passa com o CAD fechado não serve de rede.
        /// </summary>
        private static string FreshPipe() => "AutoEDM.Test." + System.Guid.NewGuid().ToString("N");

        // ------------------------------------------------------------- contrato de fio

        [Fact]
        public void Request_RoundTrips()
        {
            var sent = new BridgeRequest { Id = 7, Tool = "se_status", ArgsJson = "{\"linhas\":10}" };

            BridgeRequest back = BridgeProtocol.Deserialize<BridgeRequest>(BridgeProtocol.Serialize(sent));

            Assert.Equal(7, back.Id);
            Assert.Equal("se_status", back.Tool);
            Assert.Equal("{\"linhas\":10}", back.ArgsJson);
            Assert.Equal(BridgeProtocol.Version, back.Version);
        }

        [Fact]
        public void Response_RoundTrips_AndKeepsNewlinesEscaped()
        {
            // O enquadramento é POR LINHA: se um texto com \n viajasse cru, ele partiria a
            // mensagem em duas e o leitor travaria no meio de um JSON.
            var sent = BridgeResponse.Good(3, "linha 1\nlinha 2\nlinha 3");

            string wire = BridgeProtocol.Serialize(sent);
            Assert.DoesNotContain("\n", wire);
            Assert.DoesNotContain("\r", wire);

            BridgeResponse back = BridgeProtocol.Deserialize<BridgeResponse>(wire);
            Assert.True(back.Ok);
            Assert.Equal("linha 1\nlinha 2\nlinha 3", back.Text);
        }

        // ---------------------------------------------------------------- catálogo

        [Fact]
        public void Catalog_HasUniqueNames()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ToolSpec t in ToolCatalog.All)
                Assert.True(seen.Add(t.Name), $"nome de ferramenta repetido: {t.Name}");
        }

        [Fact]
        public void Catalog_EverySchemaIsValidJsonObject()
        {
            // O servidor MCP publica isto como inputSchema. Schema inválido = ferramenta
            // inutilizável no cliente, e o erro apareceria só em produção.
            foreach (ToolSpec t in ToolCatalog.All)
            {
                using JsonDocument doc = JsonDocument.Parse(t.InputSchemaJson);
                Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
                Assert.Equal("object", doc.RootElement.GetProperty("type").GetString());
            }
        }

        [Fact]
        public void Catalog_EveryToolHasDescription()
        {
            foreach (ToolSpec t in ToolCatalog.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(t.Name));
                // A descrição é como o agente escolhe a ferramenta certa; uma linha solta não basta.
                Assert.True(t.Description != null && t.Description.Length > 60,
                    $"'{t.Name}' precisa de uma descrição que diga o pré-requisito e o efeito.");
            }
        }

        [Fact]
        public void Catalog_Find_IsCaseInsensitive_AndRejectsUnknown()
        {
            Assert.NotNull(ToolCatalog.Find("SE_STATUS"));
            Assert.NotNull(ToolCatalog.Find("se_status"));
            Assert.Null(ToolCatalog.Find("se_apagar_tudo"));
            Assert.Null(ToolCatalog.Find(null));
        }

        [Fact]
        public void Catalog_WritingToolsAreExactlyTheExpectedSet()
        {
            // Trava a fronteira: qualquer ferramenta NOVA que altere o modelo tem de aparecer
            // aqui de propósito. Sem este teste, um Writes esquecido em false passaria a
            // permitir escrita com a ponte em somente-leitura — e ninguém notaria.
            var writers = new List<string>();
            foreach (ToolSpec t in ToolCatalog.All) if (t.Writes) writers.Add(t.Name);
            writers.Sort(StringComparer.Ordinal);   // a ordem no catálogo é de apresentação, não contrato

            Assert.Equal(
                new[]
                {
                    "se_abrir_documento", "se_alojamento_oring", "se_aplicar_gap", "se_com_chamar", "se_criar_base", "se_criar_eletrodo_manual",
                    "se_criar_eletrodos", "se_curvas_superficies", "se_desenho_2d", "se_desenho_chapa", "se_desenho_dobra", "se_duplicar_eletrodo", "se_dxf_cnc", "se_exportar_perfis_wedm",
                    "se_fechar_alojamento", "se_fechar_documento", "se_ficha", "se_limpar_rascunhos", "se_modelar", "se_nova_peca", "se_ordenar_pathfinder", "se_porta_molde", "se_refrigeracao", "se_sonda_interpart", "se_sonda_rosca", "se_trocar_ambiente",
                    "se_unir_superficies", "se_wedm_programa"
                },
                writers.ToArray());
        }

        // ------------------------------------------------- a chave de escrita (segurança)

        [Fact]
        public void ReadOnlyMode_RefusesEveryWritingTool_WithoutTouchingSolidEdge()
        {
            // appProvider devolve null de propósito: se a recusa NÃO viesse antes de tocar no
            // Application, este teste veria "add-in não inicializado" em vez da recusa — e a
            // ordem é o que importa, porque é ela que garante que o modo é conferido primeiro.
            var runner = new SeToolRunner(
                appProvider: () => null,
                modeProvider: () => BridgeMode.ReadOnly,
                logPathProvider: () => null);

            foreach (ToolSpec t in ToolCatalog.All)
            {
                if (!t.Writes) continue;

                BridgeResponse res = runner.Execute(new BridgeRequest { Id = 1, Tool = t.Name, ArgsJson = "{}" });

                Assert.False(res.Ok, $"'{t.Name}' deveria ser RECUSADA em somente-leitura.");
                Assert.Contains("SOMENTE-LEITURA", res.Text);
                // A recusa tem de dizer o que fazer, senão o agente só repete a chamada.
                Assert.Contains("Liberar escrita", res.Text);
            }
        }

        [Fact]
        public void WriteMode_LetsWritingToolsThrough_ToTheSolidEdgeCheck()
        {
            // Com a escrita liberada, a recusa por modo sai do caminho e a ferramenta chega ao
            // passo seguinte — que aqui falha por não haver SE, e é exatamente o que se espera.
            var runner = new SeToolRunner(
                appProvider: () => null,
                modeProvider: () => BridgeMode.Write,
                logPathProvider: () => null);

            BridgeResponse res = runner.Execute(
                new BridgeRequest { Id = 1, Tool = "se_curvas_superficies", ArgsJson = "{}" });

            Assert.DoesNotContain("SOMENTE-LEITURA", res.Text);
            Assert.Contains("Add-in não inicializado", res.Text);
        }

        [Fact]
        public void UnknownTool_IsRejected()
        {
            var runner = new SeToolRunner(() => null, () => BridgeMode.Write, () => null);

            BridgeResponse res = runner.Execute(new BridgeRequest { Id = 1, Tool = "rm_-rf", ArgsJson = "{}" });

            Assert.False(res.Ok);
            Assert.Contains("desconhecida", res.Text);
        }

        [Fact]
        public void ReadOnlyTools_FailGracefully_WithNoSolidEdge()
        {
            // Nenhuma ferramenta pode levantar exceção: ela morreria na thread da SE e o agente
            // veria só o pipe fechar sem motivo.
            var runner = new SeToolRunner(() => null, () => BridgeMode.ReadOnly, () => null);

            foreach (ToolSpec t in ToolCatalog.All)
            {
                if (t.Writes) continue;
                BridgeResponse res = runner.Execute(new BridgeRequest { Id = 1, Tool = t.Name, ArgsJson = "{}" });
                Assert.False(string.IsNullOrWhiteSpace(res.Text), $"'{t.Name}' respondeu vazio.");
            }
        }

        // ------------------------------------------------------ ponte de verdade, num pipe real

        [Fact]
        public void Bridge_CarriesACallEndToEnd_OverARealPipe()
        {
            // Servidor + cliente de verdade, no named pipe de verdade, com um marshaler falso no
            // lugar da Solid Edge. É o que prova o enquadramento por linha, a ida e a volta.
            string pipe = FreshPipe();
            BridgeRequest seen = null;
            var server = new BridgeServer(req =>
            {
                seen = req;
                return BridgeResponse.Good(req.Id, $"ecoando {req.Tool} com {req.ArgsJson}");
            }, pipe);

            string error;
            Assert.True(server.Start(out error), "a ponte não subiu: " + error);
            try
            {
                using var client = new BridgeClient(connectTimeoutMs: 5000, pipeName: pipe);

                BridgeResponse first = client.Call("se_status", "{}");
                Assert.True(first.Ok, first.Text);
                Assert.Equal("ecoando se_status com {}", first.Text);
                Assert.Equal("se_status", seen.Tool);

                // Segunda chamada na MESMA conexão: o laço tem de seguir servindo, não só atender
                // o primeiro pedido e parar.
                BridgeResponse second = client.Call("se_arvore", "{\"x\":1}");
                Assert.True(second.Ok, second.Text);
                Assert.Equal("ecoando se_arvore com {\"x\":1}", second.Text);
                Assert.Equal(2, server.Served);
                Assert.Equal("se_arvore", server.LastTool);

                // Os ids são distintos e voltam pareados — é o que permite casar resposta com pedido.
                Assert.NotEqual(first.Id, second.Id);
            }
            finally { server.Dispose(); }
        }

        [Fact]
        public void Bridge_RejectsAMismatchedContractVersion()
        {
            // O caso real: pacote novo instalado com a Solid Edge AINDA ABERTA, que segue com o
            // add-in antigo em memória. Sem esta checagem o sintoma seria um campo faltando
            // muito mais tarde, longe da causa.
            string pipeName = FreshPipe();
            var server = new BridgeServer(req => BridgeResponse.Good(req.Id, "não deveria chegar aqui"), pipeName);

            string error;
            Assert.True(server.Start(out error), "a ponte não subiu: " + error);
            try
            {
                using var pipe = new System.IO.Pipes.NamedPipeClientStream(
                    ".", pipeName, System.IO.Pipes.PipeDirection.InOut);
                pipe.Connect(5000);

                var utf8 = new System.Text.UTF8Encoding(false);
                using var writer = new System.IO.StreamWriter(pipe, utf8, 4096, true) { AutoFlush = true };
                using var reader = new System.IO.StreamReader(pipe, utf8, false, 4096, true);

                writer.WriteLine(BridgeProtocol.Serialize(
                    new BridgeRequest { Id = 1, Tool = "se_status", ArgsJson = "{}", Version = 999 }));

                BridgeResponse res = BridgeProtocol.Deserialize<BridgeResponse>(reader.ReadLine());
                Assert.False(res.Ok);
                Assert.Contains("incompatível", res.Text);
                Assert.Contains("Feche e reabra", res.Text);   // a instrução que resolve
            }
            finally { server.Dispose(); }
        }

        [Fact]
        public void Bridge_RefusesASecondHostOnTheSamePipe()
        {
            // Duas instâncias da Solid Edge com o add-in carregado: a primeira hospeda, a segunda
            // tem de DIZER isso em vez de as duas brigarem pelo nome em silêncio.
            string pipe = FreshPipe();
            var first = new BridgeServer(req => BridgeResponse.Good(req.Id, "primeiro"), pipe);
            string error;
            Assert.True(first.Start(out error), "a primeira ponte não subiu: " + error);
            try
            {
                var second = new BridgeServer(req => BridgeResponse.Good(req.Id, "segundo"), pipe);
                Assert.False(second.Start(out error));
                Assert.Contains("já está em uso", error);
                second.Dispose();
            }
            finally { first.Dispose(); }
        }

        [Fact]
        public void Client_ExplainsHowToTurnTheBridgeOn_WhenNobodyIsHosting()
        {
            // Sem ponte no ar, a resposta vai para o agente — então ela tem de trazer o passo a
            // passo, senão o agente só tenta de novo.
            // Nome novo e nunca hospedado: garante "ninguém escutando" mesmo com a ponte real no ar.
            using var client = new BridgeClient(connectTimeoutMs: 300, pipeName: FreshPipe());

            BridgeResponse res = client.Call("se_status", "{}");

            Assert.False(res.Ok);
            Assert.Contains("Ligar ponte", res.Text);
            Assert.Contains("Solid Edge", res.Text);
        }

        [Theory]
        [InlineData(SeHostState.Closed, "FECHADA")]
        [InlineData(SeHostState.OpenNoAddIn, "NÃO carregou")]
        [InlineData(SeHostState.AddInLoaded, "DESLIGADA")]
        [InlineData(SeHostState.Unknown, "Ninguém está hospedando")]
        public void Client_NamesTheCause_WhenNobodyIsHosting(SeHostState state, string expected)
        {
            // Três causas, três instruções: SE fechada, SE sem documento (add-in não carregou),
            // ponte desligada. Antes era um texto só, e o agente mandava clicar num botão inexistente.
            using var client = new BridgeClient(connectTimeoutMs: 300, pipeName: FreshPipe(), hostProbe: () => state);

            BridgeResponse res = client.Call("se_status", "{}");

            Assert.False(res.Ok);
            Assert.Contains(expected, res.Text);
            Assert.Contains("Ligar ponte", res.Text);
        }

        [Fact]
        public void Progress_LogLinesTravelBeforeTheAnswer_OnlyWhenAsked()
        {
            // M7: as etapas que a ferramenta escreve no log viram linhas de progresso no pipe.
            string pipe = FreshPipe();
            string tag = Guid.NewGuid().ToString("N").Substring(0, 6);   // outras classes de teste também logam
            var server = new BridgeServer(req =>
            {
                AutoEDM.Diagnostics.Log.Info($"{tag} etapa 1");
                AutoEDM.Diagnostics.Log.Info($"[DIAG] {tag} despejo");
                AutoEDM.Diagnostics.Log.Warn($"{tag} aviso");
                AutoEDM.Diagnostics.Log.Info($"{tag} etapa 2\nsegunda linha");
                return BridgeResponse.Good(req.Id, "pronto");
            }, pipe) { ProgressMinInterval = TimeSpan.Zero };
            Assert.True(server.Start(out string error), "a ponte não subiu: " + error);
            try
            {
                using var client = new BridgeClient(5000, pipe);
                var steps = new List<string>();
                BridgeResponse res = client.Call("se_status", "{}", s => steps.Add(s));
                Assert.True(res.Ok);
                Assert.Equal("pronto", res.Text);
                Assert.Equal(new[] { $"{tag} etapa 1", $"{tag} etapa 2" }, steps.FindAll(s => s.StartsWith(tag)));

                // Sem pedir: nada de progresso, e a próxima resposta não se mistura com sobras.
                BridgeResponse again = client.Call("se_status", "{}");
                Assert.True(again.Ok);
                Assert.Equal("pronto", again.Text);
                Assert.Null(again.Progress);
            }
            finally { server.Dispose(); }
        }

        [Theory]
        [InlineData(AutoEDM.Diagnostics.LogLevel.Info, "Primitivo criado — chassi", "Primitivo criado — chassi")]
        [InlineData(AutoEDM.Diagnostics.LogLevel.Info, "[DIAG] Profile (77): AddRef…", null)]
        [InlineData(AutoEDM.Diagnostics.LogLevel.Warn, "algo", null)]
        [InlineData(AutoEDM.Diagnostics.LogLevel.Info, "  ", null)]
        [InlineData(AutoEDM.Diagnostics.LogLevel.Info, "linha 1\nlinha 2", "linha 1")]
        public void Progress_TextFromLog(AutoEDM.Diagnostics.LogLevel level, string message, string expected) =>
            Assert.Equal(expected, BridgeServer.ProgressText(level, message));

        [Fact]
        public void AddInLog_CountsOnlyLogsFromThisSeSession()
        {
            string dir = Path.Combine(Path.GetTempPath(), "AutoEDM.Teste." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var seStart = new DateTime(2026, 12, 1, 9, 2, 32);
                Assert.False(BridgeClient.AddInLoggedSince(dir, seStart));                 // pasta vazia
                File.WriteAllText(Path.Combine(dir, "AutoEDM_20261201_080125.log"), "");
                File.WriteAllText(Path.Combine(dir, "mcp-servidor.log"), "");
                Assert.False(BridgeClient.AddInLoggedSince(dir, seStart));                 // sessão anterior
                File.WriteAllText(Path.Combine(dir, "AutoEDM_20261201_090401.log"), "");
                Assert.True(BridgeClient.AddInLoggedSince(dir, seStart));                  // depois de abrir a SE
                Assert.False(BridgeClient.AddInLoggedSince(Path.Combine(dir, "nao-existe"), seStart));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void Client_SaysTheBridgeIsBusy_WhenAnotherClientHoldsIt()
        {
            // A ponte atende UM servidor MCP por vez. O segundo (outra janela do Claude Code)
            // recebia "ninguém está hospedando" — instrução errada: mandava ligar o que já está ligado.
            string pipe = FreshPipe();
            var server = new BridgeServer(req => BridgeResponse.Good(req.Id, "ok"), pipe);
            string error;
            Assert.True(server.Start(out error), "a ponte não subiu: " + error);
            try
            {
                using var first = new BridgeClient(5000, pipe);
                Assert.True(first.Call("se_status", "{}").Ok);

                using var second = new BridgeClient(connectTimeoutMs: 300, pipeName: pipe);
                BridgeResponse res = second.Call("se_status", "{}");

                Assert.False(res.Ok);
                Assert.Contains("OCUPADA", res.Text);
                Assert.DoesNotContain("Ligar ponte", res.Text);
            }
            finally { server.Dispose(); }
        }

        [Fact]
        public void Client_ReconnectsAndRetries_WhenTheBridgeWasRestarted()
        {
            // A Solid Edge fecha e reabre com o MESMO servidor MCP vivo: a conexão guardada está
            // morta, e a primeira chamada depois disso tem de reconectar sozinha, não falhar.
            string pipe = FreshPipe();
            string error;
            using var client = new BridgeClient(5000, pipe);

            var before = new BridgeServer(req => BridgeResponse.Good(req.Id, "antes"), pipe);
            Assert.True(before.Start(out error), "a ponte não subiu: " + error);
            Assert.Equal("antes", client.Call("se_status", "{}").Text);
            before.Dispose();

            var after = new BridgeServer(req => BridgeResponse.Good(req.Id, "depois"), pipe);
            Assert.True(after.Start(out error), "a ponte não subiu de novo: " + error);
            try
            {
                BridgeResponse res = client.Call("se_status", "{}");
                Assert.True(res.Ok, res.Text);
                Assert.Equal("depois", res.Text);
            }
            finally { after.Dispose(); }
        }

        [Fact]
        public void PrerequisiteRefusal_ComesBackAsError()
        {
            // "Sem Application" e "RECUSADO: exige montagem" são recusas, não resultado: têm de
            // chegar ao agente com isError, como a recusa da chave de escrita.
            var runner = new SeToolRunner(() => null, () => BridgeMode.ReadOnly, () => null);

            BridgeResponse res = runner.Execute(new BridgeRequest { Id = 1, Tool = "se_arvore", ArgsJson = "{}" });

            Assert.False(res.Ok);
            Assert.Contains("Add-in não inicializado", res.Text);
        }

        [Fact]
        public void Bridge_SurvivesTheClientReconnecting()
        {
            // O Claude Code é reiniciado muito mais vezes que o CAD: a ponte tem de aceitar um
            // cliente novo depois do primeiro ir embora, sem precisar ser religada na ribbon.
            string pipe = FreshPipe();
            var server = new BridgeServer(req => BridgeResponse.Good(req.Id, "vivo"), pipe);

            string error;
            Assert.True(server.Start(out error), "a ponte não subiu: " + error);
            try
            {
                using (var a = new BridgeClient(5000, pipe))
                    Assert.True(a.Call("se_status", "{}").Ok);

                // O laço de aceitação precisa de um instante para recriar o pipe após a queda.
                BridgeResponse second = null;
                for (int attempt = 0; attempt < 20 && (second == null || !second.Ok); attempt++)
                {
                    using var b = new BridgeClient(1000, pipe);
                    second = b.Call("se_status", "{}");
                    if (!second.Ok) Thread.Sleep(100);
                }

                Assert.True(second != null && second.Ok, "a ponte não aceitou um segundo cliente: " + second?.Text);
            }
            finally { server.Dispose(); }
        }
    }
}
