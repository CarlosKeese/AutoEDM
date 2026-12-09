using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;

namespace AutoEDM.Mcp
{
    /// <summary>Estado da SE visto de fora, quando a ponte não responde.</summary>
    public enum SeHostState
    {
        /// <summary>Não deu para saber.</summary>
        Unknown = 0,
        /// <summary>Nenhum Edge.exe rodando.</summary>
        Closed,
        /// <summary>SE aberta, add-in ainda não carregou (nenhum documento aberto nesta sessão).</summary>
        OpenNoAddIn,
        /// <summary>SE aberta e add-in carregado: só a ponte está desligada.</summary>
        AddInLoaded
    }

    /// <summary>
    /// Lado cliente da ponte, usado pelo servidor MCP (processo separado). Conecta sob demanda
    /// e reconecta sozinho: a Solid Edge abre e fecha muitas vezes durante a vida de UMA sessão
    /// do Claude Code, e o agente não deve ter de ser reiniciado por isso.
    /// </summary>
    public sealed class BridgeClient : IDisposable
    {
        private readonly int _connectTimeoutMs;
        private readonly string _pipeName;
        private NamedPipeClientStream _pipe;
        private StreamReader _reader;
        private StreamWriter _writer;
        private int _nextId = 1;

        /// <param name="pipeName">
        /// Nome do pipe; o padrão é o de produção. Parametrizado pelo mesmo motivo do
        /// <see cref="BridgeServer"/>: deixar a suíte rodar mesmo com a ponte de verdade ligada.
        /// </param>
        /// <param name="hostProbe">Diz em que estado está a SE quando a ponte não responde (padrão:
        /// <see cref="DetectHost"/>). Os testes trocam para não depender da SE da máquina.</param>
        public BridgeClient(int connectTimeoutMs = 3000, string pipeName = null, Func<SeHostState> hostProbe = null)
        {
            _connectTimeoutMs = connectTimeoutMs;
            _pipeName = string.IsNullOrEmpty(pipeName) ? BridgeProtocol.PipeName : pipeName;
            _hostProbe = hostProbe ?? (() => DetectHost());
        }

        private readonly Func<SeHostState> _hostProbe;

        public bool Connected
        {
            get { return _pipe != null && _pipe.IsConnected; }
        }

        /// <summary>
        /// Chama uma ferramenta. NUNCA levanta exceção: devolve uma resposta com
        /// <c>Ok = false</c> e um texto que explica o que fazer, porque esse texto vai direto
        /// para o agente — e "pipe não encontrado" sem instrução só gera uma segunda tentativa
        /// idêntica.
        /// </summary>
        public BridgeResponse Call(string tool, string argsJson) => Call(tool, argsJson, null);

        /// <param name="onProgress">Recebe as etapas que a ponte manda enquanto a ferramenta roda
        /// (M7). null = não pede progresso (a ponte não manda nada além da resposta).</param>
        public BridgeResponse Call(string tool, string argsJson, Action<string> onProgress)
        {
            int id = _nextId++;
            try
            {
                // Conexão herdada de uma chamada anterior? Se a Solid Edge foi fechada e reaberta
                // nesse meio-tempo, o pipe está morto mas IsConnected só descobre na escrita.
                bool reused = Connected;
                EnsureConnected();

                string wire = BridgeProtocol.Serialize(new BridgeRequest { Id = id, Tool = tool, ArgsJson = argsJson, WantsProgress = onProgress != null });
                try { _writer.WriteLine(wire); }
                catch (IOException) when (reused)
                {
                    // A escrita falhou, então o pedido NÃO chegou à SE: reconectar e repetir UMA
                    // vez é seguro (não há como executar a operação duas vezes). Sem isto, a
                    // primeira chamada depois de reabrir a SE sempre falhava.
                    Close();
                    EnsureConnected();
                    _writer.WriteLine(wire);
                }

                while (true)
                {
                    string line = _reader.ReadLine();
                    if (line == null)
                    {
                        Close();
                        return BridgeResponse.Bad(id, WithOffState(tool,
                            "A ponte fechou a conexão no meio do pedido. A Solid Edge foi fechada, ou a ponte foi " +
                            "desligada no grupo MCP da ribbon. Chame de novo depois de reabrir."));
                    }

                    BridgeResponse res = BridgeProtocol.Deserialize<BridgeResponse>(line);
                    // Ilegível = a ponte está no ar, mas o modo não dá para saber: sem linha de estado, como no Busy().
                    if (res == null) return BridgeResponse.Bad(id, "A ponte respondeu algo ilegível.");
                    if (res.Progress == null) return res;            // a resposta de verdade
                    try { onProgress?.Invoke(res.Progress); } catch { }
                }
            }
            catch (TimeoutException)
            {
                Close();
                // Connect dá o MESMO timeout para "ninguém hospeda" e para "a única instância do
                // pipe está com outro cliente" — e a instrução para cada caso é oposta.
                // Ocupada = a ponte está no ar com outro cliente: o modo não dá para saber daqui, então sem linha
                // de estado (o leitor cai no texto).
                return BridgeResponse.Bad(id, PipeIsBusy(_pipeName) ? Busy() : WithOffState(tool, NotListening()));
            }
            catch (IOException ex)
            {
                Close();
                return BridgeResponse.Bad(id, WithOffState(tool, "A conexão com a Solid Edge caiu: " + ex.GetBaseException().Message +
                                                                 "\n\n" + NotListening()));
            }
            catch (Exception ex)
            {
                Close();
                return BridgeResponse.Bad(id, WithOffState(tool, "Falha ao falar com a Solid Edge: " + ex.GetBaseException().Message));
            }
        }

        private string NotListening() => NotListeningMessage(_hostProbe());

        /// <summary>
        /// No <c>se_status</c>, a resposta de ponte fora do ar também termina na linha de máquina
        /// (<see cref="StatusLine"/>), como a da ponte ligada. As outras ferramentas ficam só com o texto.
        /// </summary>
        private static string WithOffState(string tool, string text) =>
            string.Equals(tool, "se_status", StringComparison.OrdinalIgnoreCase)
                ? text + "\n\n" + StatusLine.Disconnected()
                : text;

        private const string WhoDecides =
            "Por padrão a ponte NÃO sobe sozinha — quem decide se um agente alcança o CAD é o usuário. " +
            "(\"McpAutoStart\": true no config.json a liga quando o add-in carrega.)";

        /// <summary>
        /// "Ponte fora do ar" tem três causas com instruções diferentes; a mensagem vai para o
        /// agente, que sem a causa certa manda o usuário clicar num botão que nem existe ainda.
        /// </summary>
        public static string NotListeningMessage(SeHostState state)
        {
            switch (state)
            {
                case SeHostState.Closed:
                    return "A Solid Edge está FECHADA: não há ponte do AutoEDM. Para ligar:\n" +
                           "  1. abra a Solid Edge e abra ou crie um documento (o add-in só carrega com o 1º documento);\n" +
                           "  2. com \"McpAutoStart\" a ponte sobe nessa hora; sem ele, aba AutoEDM, grupo MCP, \"Ligar ponte\".\n\n" + WhoDecides;
                case SeHostState.OpenNoAddIn:
                    return "A Solid Edge está ABERTA, mas o add-in AutoEDM ainda NÃO carregou nesta sessão: a SE só carrega " +
                           "add-ins quando o 1º documento abre. Abra ou crie um documento; com \"McpAutoStart\" a ponte sobe " +
                           "nessa hora, sem ele clique em \"Ligar ponte\" (aba AutoEDM, grupo MCP). Se já há documento aberto e " +
                           "não aparece a aba AutoEDM, o add-in está desativado no Gerenciador de complementos da SE.";
                case SeHostState.AddInLoaded:
                    return "A Solid Edge está aberta e o add-in AutoEDM carregado, mas a ponte está DESLIGADA. Para ligar: " +
                           "aba AutoEDM da ribbon, grupo MCP, \"Ligar ponte\".\n\n" + WhoDecides;
                default:
                    return "Ninguém está hospedando a ponte do AutoEDM. Para ligar:\n" +
                           "  1. abra a Solid Edge e abra ou crie um documento (o add-in só carrega com o 1º documento);\n" +
                           "  2. na aba AutoEDM da ribbon, grupo MCP, clique em \"Ligar ponte\".\n\n" + WhoDecides;
            }
        }

        /// <summary>
        /// De fora do processo: a SE está rodando? O add-in carregou nesta sessão dela? Os DLLs
        /// .NET não aparecem na lista de módulos do Edge.exe (medido em 2026-12-01), então o sinal é
        /// o log: o add-in cria <c>AutoEDM_aaaammdd_hhmmss.log</c> ao conectar. Log criado depois do
        /// início da SE mais recente = carregado. Qualquer falha = <see cref="SeHostState.Unknown"/>.
        /// </summary>
        public static SeHostState DetectHost(string logsDir = null)
        {
            try
            {
                Process[] edge = Process.GetProcessesByName("Edge");
                try
                {
                    if (edge.Length == 0) return SeHostState.Closed;
                    DateTime started = edge.Max(p => p.StartTime);
                    logsDir = logsDir ?? Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoEDM", "logs");
                    return AddInLoggedSince(logsDir, started) ? SeHostState.AddInLoaded : SeHostState.OpenNoAddIn;
                }
                finally { foreach (Process p in edge) p.Dispose(); }
            }
            catch { return SeHostState.Unknown; }
        }

        /// <summary>Há log do add-in com carimbo no nome a partir de <paramref name="since"/>? (puro, para teste)</summary>
        public static bool AddInLoggedSince(string logsDir, DateTime since)
        {
            if (!Directory.Exists(logsDir)) return false;
            foreach (string f in Directory.GetFiles(logsDir, "AutoEDM_*.log"))
            {
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f).Substring("AutoEDM_".Length),
                        "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime stamp)
                    && stamp >= since.AddSeconds(-1))
                    return true;
            }
            return false;
        }

        private static string Busy() =>
            "A ponte do AutoEDM está NO AR, mas OCUPADA com outro cliente: ela atende um servidor MCP por vez.\n" +
            "Duas causas: (1) outra sessão do Claude Code (outra janela do VS Code ou outro terminal) conectou " +
            "primeiro — feche-a ou trabalhe por ela; (2) a Solid Edge ainda está terminando uma operação pedida por " +
            "uma sessão que já fechou, ou está com uma caixa de diálogo aberta — espere terminar (ou feche o diálogo) " +
            "e chame de novo. Não é preciso mexer na ribbon.";

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool WaitNamedPipe(string name, int timeoutMs);

        /// <summary>
        /// true quando o pipe EXISTE e todas as instâncias estão tomadas. <c>WaitNamedPipe</c>
        /// distingue os dois casos sem abrir conexão: pipe inexistente falha na hora com
        /// ERROR_FILE_NOT_FOUND (2); pipe ocupado espera e falha com ERROR_SEM_TIMEOUT (121).
        /// </summary>
        private static bool PipeIsBusy(string pipeName)
        {
            try
            {
                if (WaitNamedPipe(@"\\.\pipe\" + pipeName, 1)) return false;   // há instância livre: não é "ocupado"
                return System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 121;
            }
            catch { return false; }
        }

        private void EnsureConnected()
        {
            if (Connected) return;
            Close();

            var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut);
            pipe.Connect(_connectTimeoutMs);   // TimeoutException quando ninguém hospeda

            var utf8 = new UTF8Encoding(false);
            _pipe = pipe;
            _reader = new StreamReader(pipe, utf8, false, 4096, true);
            _writer = new StreamWriter(pipe, utf8, 4096, true) { AutoFlush = true };
        }

        private void Close()
        {
            try { if (_writer != null) _writer.Dispose(); } catch { }
            try { if (_reader != null) _reader.Dispose(); } catch { }
            try { if (_pipe != null) _pipe.Dispose(); } catch { }
            _writer = null; _reader = null; _pipe = null;
        }

        public void Dispose() => Close();
    }
}
