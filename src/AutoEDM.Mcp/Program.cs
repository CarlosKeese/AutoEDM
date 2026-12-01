using System.Text;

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

    /// <summary>Variável só para testes: aponta o servidor para outro pipe, para o teste de
    /// processo não falar com a SE de verdade que estiver aberta na máquina.</summary>
    public const string PipeEnvVar = "AUTOEDM_BRIDGE_PIPE";

    private static readonly BridgeClient Bridge = new(pipeName: Environment.GetEnvironmentVariable(PipeEnvVar));

    /// <summary>
    /// Qual cliente conectou e por qual era (plano B1). Vai ao stderr e, para ser lido sem
    /// depender de onde o cliente guarda o stderr, a %LOCALAPPDATA%\AutoEDM\logs\mcp-servidor.log
    /// (uma linha por era por processo — não cresce com os pedidos). Falha de disco é ignorada.
    /// </summary>
    private static void Note(string text)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} pid {Environment.ProcessId} v{McpProtocol.ServerInfo()["version"]}: {text}";
        Console.Error.WriteLine("AutoEDM.Mcp: " + text);
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PipeEnvVar))) return;   // teste: não suja o log real
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoEDM", "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "mcp-servidor.log"), line + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }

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
        var protocol = new McpProtocol((tool, args, progress) => Bridge.Call(tool, args, progress), Note);
        // O stdin é lido sempre, mesmo com uma ferramenta rodando na SE: cancelamento, progresso
        // e tools/list não esperam a ferramenta (plano B2, McpDispatcher).
        var dispatcher = new McpDispatcher(protocol, json =>
        {
            _protocol.WriteLine(json);
            _protocol.Flush();
        }, note: Note);

        try
        {
            while (true)
            {
                string? line = stdin.ReadLine();
                if (line is null)                    // o cliente fechou: atende a fila e sai
                {
                    dispatcher.Complete();
                    return 0;
                }
                if (line.Length == 0) continue;
                dispatcher.Post(line);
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
