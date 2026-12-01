using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using AutoEDM.Diagnostics;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Hospeda o named pipe DENTRO do processo da Solid Edge (add-in). Aceita um cliente por
    /// vez — o Claude Code sobe um servidor MCP só — e reconecta quando ele cai, porque o
    /// agente é reiniciado muito mais vezes que o CAD.
    ///
    /// THREAD, que é o ponto todo desta classe: o laço de aceitação e a leitura do pipe rodam
    /// numa thread de FUNDO, mas COM não pode ser tocado de lá. Então cada pedido é entregue ao
    /// delegado <c>marshal</c>, que o hospedeiro implementa empurrando o trabalho para a thread
    /// STA da própria Solid Edge (um <c>Control.Invoke</c> num controle oculto criado no
    /// OnConnection). A thread do pipe fica BLOQUEADA até a SE responder, o que é exatamente o
    /// desejado: serializa os pedidos e nenhum agente consegue pedir duas operações de
    /// modelagem ao mesmo tempo.
    /// </summary>
    public sealed class BridgeServer : IDisposable
    {
        private readonly Func<BridgeRequest, BridgeResponse> _marshal;
        private readonly string _pipeName;
        private readonly object _gate = new object();

        private Thread _thread;
        private NamedPipeServerStream _current;
        /// <summary>O pipe já criado pelo <see cref="Start"/>, que a thread usa na 1ª volta em vez
        /// de criar um novo — é o que fecha a janela de corrida na reserva do nome.</summary>
        private NamedPipeServerStream _pending;
        private volatile bool _stopping;
        /// <summary>Acorda a pausa entre tentativas do laço quando a ponte é desligada.</summary>
        private readonly ManualResetEventSlim _stopSignal = new ManualResetEventSlim(false);

        /// <summary>true entre o <see cref="Start"/> bem-sucedido e o <see cref="Stop"/>.</summary>
        public bool Running { get; private set; }

        /// <summary>Quantos pedidos esta ponte já atendeu — aparece no "Status" da ribbon, e é
        /// como o Carlos confirma num piscar que o agente chegou de verdade até a SE.</summary>
        public int Served { get; private set; }

        /// <summary>Nome da última ferramenta pedida, para o mesmo Status.</summary>
        public string LastTool { get; private set; }

        /// <param name="pipeName">
        /// Nome do pipe. O padrão é o de produção (<see cref="BridgeProtocol.PipeName"/>); existe
        /// como parâmetro para os TESTES poderem subir uma ponte própria com nome único. Sem isso
        /// a suíte falha sempre que a Solid Edge estiver aberta com a ponte ligada — ela já é a
        /// dona desse nome —, e um teste que só passa com o CAD fechado não serve.
        /// </param>
        public BridgeServer(Func<BridgeRequest, BridgeResponse> marshal, string pipeName = null)
        {
            _marshal = marshal ?? throw new ArgumentNullException(nameof(marshal));
            _pipeName = string.IsNullOrEmpty(pipeName) ? BridgeProtocol.PipeName : pipeName;
        }

        /// <summary>O nome que esta ponte está (ou estaria) escutando.</summary>
        public string PipeName { get { return _pipeName; } }

        /// <summary>
        /// Sobe o laço de aceitação. Devolve false (com o motivo em <paramref name="error"/>)
        /// quando o pipe já está tomado — caso real: uma SEGUNDA instância da Solid Edge com o
        /// add-in carregado. A primeira hospeda; a segunda diz isso em vez de as duas brigarem
        /// pelo mesmo nome em silêncio.
        /// </summary>
        public bool Start(out string error)
        {
            error = null;
            lock (_gate)
            {
                if (Running) { error = "A ponte já está no ar."; return false; }

                // Cria o pipe REAL aqui, de forma síncrona, e entrega-o à thread. Antes isto era
                // um pipe de teste criado-e-descartado, com a thread criando o de verdade depois:
                // entre o descarte e a criação havia uma JANELA em que um segundo hospedeiro
                // passava a reservar o mesmo nome e os dois se davam por no ar. Criar o definitivo
                // agora fecha a janela e mantém a vantagem de o erro "já existe" chegar ao usuário
                // no próprio clique, em vez de escondido num log de thread de fundo.
                NamedPipeServerStream first;
                try
                {
                    first = CreatePipe();
                }
                catch (IOException)
                {
                    error = $"O pipe '{_pipeName}' já está em uso — provavelmente outra instância da " +
                            "Solid Edge (ou outra sessão) já está hospedando a ponte. Só uma pode hospedar.";
                    return false;
                }
                catch (Exception ex)
                {
                    error = "Não foi possível criar o pipe: " + ex.GetBaseException().Message;
                    return false;
                }

                _stopping = false;
                _stopSignal.Reset();
                _current = first;
                _pending = first;
                _thread = new Thread(AcceptLoop) { IsBackground = true, Name = "AutoEDM.Bridge" };
                _thread.Start();
                Running = true;
                Log.Info($"MCP: ponte no ar em '{_pipeName}' (contrato v{BridgeProtocol.Version}).");
                return true;
            }
        }

        public void Stop()
        {
            Thread t;
            NamedPipeServerStream busy;
            lock (_gate)
            {
                if (!Running) return;
                _stopping = true;
                _stopSignal.Set();
                Running = false;
                t = _thread;
                _thread = null;
                // Desbloqueia a thread, que está parada num WaitForConnection ou — com um cliente
                // conectado e ocioso — num ReadLine. O Dispose sozinho NÃO interrompe uma leitura
                // síncrona pendente: a thread seguia viva segurando o pipe, e religar a ponte com
                // o Claude Code conectado dava "o pipe já está em uso". CancelIoEx aborta a E/S
                // pendente de outra thread nesse handle; aí o Dispose libera o nome de fato.
                // O cancelamento é REPETIDO fora do lock (abaixo): CancelIoEx só pega E/S que já está
                // pendente no kernel, e a thread pode estar a um passo de entrar no ReadFile.
                busy = _current;
                _current = null;
                // Se o Start reservou um pipe e a thread ainda não o consumiu, ele vaza sem isto.
                // (na 1ª volta _pending É o _current: esse fica para o cancelamento abaixo.)
                try { if (_pending != null && !ReferenceEquals(_pending, busy)) _pending.Dispose(); } catch { }
                _pending = null;
            }

            if (busy != null)
            {
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    try { CancelIoEx(busy.SafePipeHandle, IntPtr.Zero); } catch { break; }   // handle já fechado
                    if (t == null || t == Thread.CurrentThread || t.Join(50)) break;
                }
                try { busy.Dispose(); } catch { }
            }

            // Cinto e suspensório: se o Dispose acima não desbloqueou (varia entre versões do
            // Windows), uma conexão-fantasma tira a thread do WaitForConnection.
            try
            {
                using (var poke = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut))
                    poke.Connect(200);
            }
            catch { }

            try { if (t != null && !t.Join(2000)) Log.Warn("MCP: a thread da ponte não encerrou em 2 s (segue como background)."); }
            catch { }
            Log.Info("MCP: ponte encerrada.");
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool CancelIoEx(System.Runtime.InteropServices.SafeHandle handle, IntPtr overlapped);

        private NamedPipeServerStream CreatePipe()
        {
#if NET472
            // Pipe restrito ao USUÁRIO corrente. A ponte pode acabar dirigindo modelagem numa
            // montagem de molde viva; o DACL padrão de named pipe é mais aberto que isso
            // precisa ser, e apertar aqui custa três linhas.
            var security = new PipeSecurity();
            System.Security.Principal.SecurityIdentifier me =
                System.Security.Principal.WindowsIdentity.GetCurrent().User;
            security.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));

            return new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, security);
#else
            // Este alvo (net8.0-windows) existe só para os TESTES do Core rodarem fora do CAD —
            // a ponte de verdade sempre sobe no add-in, que é net472.
            return new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.None);
#endif
        }

        private void AcceptLoop()
        {
            int failures = 0;
            while (!_stopping)
            {
                NamedPipeServerStream pipe = null;
                try
                {
                    // Depois de um tropeço, espera antes de tentar de novo (250 ms, dobrando até
                    // 5 s). Sem a pausa, um CreatePipe que falha sempre — outro hospedeiro pegou o
                    // nome enquanto o pipe era recriado — girava o laço a 100% de CPU e enchia o log.
                    if (failures > 0 && _stopSignal.Wait(Math.Min(5000, 250 << Math.Min(failures - 1, 5)))) return;

                    lock (_gate)
                    {
                        // 1ª volta: usa o pipe que o Start já reservou. Dali em diante, cria.
                        pipe = _pending;
                        _pending = null;
                    }
                    if (pipe == null) pipe = CreatePipe();
                    lock (_gate)
                    {
                        if (_stopping) { pipe.Dispose(); return; }
                        _current = pipe;
                    }

                    pipe.WaitForConnection();
                    if (_stopping) return;
                    failures = 0;
                    Log.Info("MCP: servidor conectado à ponte.");
                    Serve(pipe);
                    Log.Info("MCP: servidor desconectado da ponte.");
                }
                catch (Exception ex)
                {
                    // Parada normal aparece aqui como ObjectDisposed/IO — não é erro.
                    if (_stopping) continue;
                    failures++;
                    // Registra o 1º tropeço e depois um a cada 20, para a causa aparecer sem inundar o log.
                    if (failures == 1 || failures % 20 == 0)
                        Log.Warn($"MCP: laço da ponte tropeçou ({failures}x seguidas) — " + ex.GetBaseException().Message);
                }
                finally
                {
                    try { if (pipe != null) pipe.Dispose(); } catch { }
                    lock (_gate) { if (ReferenceEquals(_current, pipe)) _current = null; }
                }
            }
        }

        /// <summary>Atende um cliente conectado: uma linha de JSON por pedido, uma por resposta.</summary>
        private void Serve(NamedPipeServerStream pipe)
        {
            var utf8 = new UTF8Encoding(false);
            using (var reader = new StreamReader(pipe, utf8, false, 4096, true))
            using (var writer = new StreamWriter(pipe, utf8, 4096, true) { AutoFlush = true })
            {
                var writeLock = new object();
                while (!_stopping && pipe.IsConnected)
                {
                    string line = reader.ReadLine();
                    if (line == null) return;              // cliente fechou
                    if (line.Length == 0) continue;

                    // Progresso sai pela thread da SE (no meio da ferramenta), a resposta por esta:
                    // a trava e o 'open' garantem que nenhuma linha de progresso venha depois da final.
                    bool open = true;
                    BridgeResponse response = Handle(line, json =>
                    {
                        lock (writeLock)
                        {
                            if (!open) return;
                            try { writer.WriteLine(json); } catch { }
                        }
                    });
                    lock (writeLock)
                    {
                        open = false;
                        writer.WriteLine(BridgeProtocol.Serialize(response));
                    }
                }
            }
        }

        /// <summary>Intervalo mínimo entre duas linhas de progresso (M7). Os testes encurtam.</summary>
        public TimeSpan ProgressMinInterval { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Linha do log que vira progresso: só Info, sem os despejos de diagnóstico, uma linha só,
        /// curta. Puro, para teste.
        /// </summary>
        public static string ProgressText(LogLevel level, string message)
        {
            if (level != LogLevel.Info || string.IsNullOrWhiteSpace(message)) return null;
            string m = message.Trim();
            if (m.StartsWith("[DIAG]", StringComparison.Ordinal)) return null;
            int nl = m.IndexOfAny(new[] { '\r', '\n' });
            if (nl >= 0) m = m.Substring(0, nl).TrimEnd();
            return m.Length > 200 ? m.Substring(0, 199) + "…" : m;
        }

        private BridgeResponse Handle(string line, Action<string> sendLine)
        {
            BridgeRequest peek = null;
            try { peek = BridgeProtocol.Deserialize<BridgeRequest>(line); } catch { }
            if (peek == null || !peek.WantsProgress) return Handle(line);

            // M7: as linhas de log da ferramenta (já escritas pelos botões, etapa por etapa) viram
            // progresso. Throttle: no máximo uma por ProgressMinInterval.
            DateTime last = DateTime.MinValue;
            Action<LogLevel, string> relay = (lvl, msg) =>
            {
                string text = ProgressText(lvl, msg);
                if (text == null || DateTime.UtcNow - last < ProgressMinInterval) return;
                last = DateTime.UtcNow;
                sendLine(BridgeProtocol.Serialize(new BridgeResponse { Id = peek.Id, Ok = true, Progress = text }));
            };
            Log.OnMessage += relay;
            try { return Handle(line); }
            finally { Log.OnMessage -= relay; }
        }

        private BridgeResponse Handle(string line)
        {
            BridgeRequest req;
            try { req = BridgeProtocol.Deserialize<BridgeRequest>(line); }
            catch (Exception ex) { return BridgeResponse.Bad(0, "Pedido ilegível: " + ex.GetBaseException().Message); }
            if (req == null) return BridgeResponse.Bad(0, "Pedido vazio.");

            if (req.Version != BridgeProtocol.Version)
                return BridgeResponse.Bad(req.Id,
                    $"Versão de contrato incompatível: o servidor MCP fala v{req.Version} e este add-in fala " +
                    $"v{BridgeProtocol.Version}.\n\n" +
                    "Quase sempre isto é pacote novo instalado com a Solid Edge AINDA ABERTA: ela mantém o add-in " +
                    "ANTIGO em memória. Feche e reabra a Solid Edge.");

            lock (_gate) { Served++; LastTool = req.Tool; }

            try { return _marshal(req); }
            catch (Exception ex)
            {
                Log.Error("MCP: marshaling para a thread da Solid Edge falhou.", ex);
                return BridgeResponse.Bad(req.Id,
                    "Não foi possível entregar o pedido à thread da Solid Edge: " + ex.GetBaseException().Message +
                    "\n\nSe a SE estiver com uma caixa de diálogo aberta, feche-a e tente de novo.");
            }
        }

        public void Dispose() => Stop();
    }
}
