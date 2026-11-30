using System.Text;
using System.Text.Json.Nodes;
using AutoEDM.Mcp;

namespace AutoEDM.Mcp.Server;

/// <summary>
/// Servidor MCP do AutoEDM: JSON-RPC 2.0 em stdio, uma mensagem por linha. Este arquivo é só o
/// laço de stdio; o protocolo (duas eras: 2026-07-28 sem handshake e as antigas com
/// <c>initialize</c>) está em <see cref="McpProtocol"/>, que os testes exercitam sem processo.
///
/// O trabalho de verdade é do add-in dentro da Solid Edge; este processo é um tradutor.
/// </summary>
internal static class Program
{
    /// <summary>stdout DE VERDADE: só o protocolo escreve aqui.</summary>
    private static TextWriter _protocol = TextWriter.Null;

    private static readonly BridgeClient Bridge = new();

    private static int Main()
    {
        // PRIMEIRA COISA, antes de qualquer outra linha de código: stdout é o transporte do
        // MCP, e o AutoEDM.Core loga com Console.WriteLine. Sem este desvio, a primeira
        // mensagem de log do Core entraria no meio do JSON-RPC e derrubaria a sessão com um
        // erro de parsing que não aponta para lugar nenhum.
        // UTF-8 EXPLÍCITO nas duas pontas, sem BOM. Hoje isto é cinto de segurança: o
        // System.Text.Json escapa todo caractere não-ASCII, então o que trafega é ASCII puro e a
        // codepage do console não interfere. Mas essa é uma propriedade do encoder padrão, não do
        // protocolo — amarrando a codificação aqui, trocá-lo deixa de ser uma armadilha.
        var utf8 = new UTF8Encoding(false);
        _protocol = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = false };
        Console.SetOut(Console.Error);

        var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
        var protocol = new McpProtocol(Bridge.Call);

        try
        {
            while (true)
            {
                string? line = stdin.ReadLine();
                if (line is null) return 0;          // o cliente fechou: fim normal
                if (line.Length == 0) continue;

                JsonNode? response = protocol.Handle(line);
                if (response is null) continue;      // notificação ou resposta: não se responde

                _protocol.WriteLine(response.ToJsonString());
                _protocol.Flush();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("AutoEDM.Mcp: encerrando por erro — " + ex);
            return 1;
        }
        finally
        {
            Bridge.Dispose();
        }
    }
}
