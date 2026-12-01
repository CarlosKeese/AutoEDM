using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace AutoEDM.Mcp.Server;

/// <summary>
/// Plano B2 (spec: cancelamento e progresso). Antes, o laço do stdio era sequencial: enquanto uma
/// ferramenta rodava na SE (até 300 s), nenhuma linha era lida — o cancelamento só chegava depois
/// da resposta e até um <c>tools/list</c> esperava.
///
/// Agora o stdin é lido sempre. Só <c>tools/call</c> vai para a fila, que UMA thread atende em
/// ordem (a ponte faz uma operação por vez na SE). O resto responde na hora.
///
/// A operação que já está na SE não tem como ser interrompida no meio (roda na thread da SE);
/// cancelar faz o que dá para fazer com segurança:
///   • chamada ainda na fila: sai da fila e NUNCA chega à SE;
///   • chamada em andamento: termina na SE, mas a resposta não é enviada (a spec pede isso).
/// Com <c>_meta.progressToken</c> no pedido, manda <c>notifications/progress</c> enquanto espera.
/// </summary>
public sealed class McpDispatcher : IDisposable
{
    private readonly McpProtocol _protocol;
    private readonly Action<string> _send;
    private readonly object _sendLock = new();
    private readonly BlockingCollection<Job> _queue = new();
    private readonly ConcurrentDictionary<string, byte> _pending = new();
    private readonly ConcurrentDictionary<string, byte> _cancelled = new();
    private readonly TimeSpan _progressEvery;
    private readonly Thread _worker;
    private readonly Action<string>? _note;
    private int _sawToken, _sawNoToken;

    private sealed record Job(string Line, string IdKey, string Tool, JsonNode? ProgressToken);

    /// <param name="send">Escreve UMA mensagem (JSON numa linha) no stdout. Chamado sob trava.</param>
    /// <param name="progressEvery">Intervalo do aviso de progresso (padrão 5 s; os testes encurtam).</param>
    /// <param name="note">Diagnóstico (como o B1): uma linha na 1ª chamada COM e na 1ª SEM
    /// <c>progressToken</c> — é como se sabe se o cliente pede progresso. Nunca muda a resposta.</param>
    public McpDispatcher(McpProtocol protocol, Action<string> send, TimeSpan? progressEvery = null, Action<string>? note = null)
    {
        _protocol = protocol;
        _send = send;
        _note = note;
        _progressEvery = progressEvery ?? TimeSpan.FromSeconds(5);
        _worker = new Thread(Work) { IsBackground = true, Name = "AutoEDM.Mcp ferramentas" };
        _worker.Start();
    }

    /// <summary>Uma linha do stdin.</summary>
    public void Post(string line)
    {
        JsonObject? obj = null;
        try { obj = JsonNode.Parse(line) as JsonObject; } catch { }
        string method = obj?["method"] is JsonValue mv && mv.TryGetValue(out string? m) && m is not null ? m : "";
        JsonNode? id = obj?["id"];

        if (obj is not null && id is null && method == "notifications/cancelled")
        {
            string key = Key(obj["params"]?["requestId"]);
            // Só marca o que está pendente: id já respondido não fica guardado para sempre.
            if (_pending.ContainsKey(key)) _cancelled[key] = 0;
            Console.Error.WriteLine($"AutoEDM.Mcp: o cliente cancelou o pedido {key}.");
            return;
        }

        if (obj is not null && id is not null && method == "tools/call")
        {
            string key = Key(id);
            string tool = obj["params"]?["name"] is JsonValue nv && nv.TryGetValue(out string? n) && n is not null ? n : "?";
            JsonNode? token = obj["params"]?["_meta"]?["progressToken"]?.DeepClone();
            NoteToken(token is not null, tool);
            _pending[key] = 0;
            _queue.Add(new Job(line, key, tool, token));
            return;
        }

        Reply(_protocol.Handle(line));
    }

    private void NoteToken(bool has, string tool)
    {
        if (_note is null) return;
        int first = has ? Interlocked.Exchange(ref _sawToken, 1) : Interlocked.Exchange(ref _sawNoToken, 1);
        if (first != 0) return;
        try
        {
            _note(has
                ? $"o cliente pede progresso (_meta.progressToken na 1ª vez em '{tool}')"
                : $"tools/call SEM progressToken (1ª vez em '{tool}'): sem avisos de progresso");
        }
        catch { }
    }

    /// <summary>Fim do stdin: atende o que já está na fila e para.</summary>
    public void Complete()
    {
        if (!_queue.IsAddingCompleted) _queue.CompleteAdding();
        _worker.Join();
    }

    public void Dispose() => Complete();

    private void Work()
    {
        foreach (Job job in _queue.GetConsumingEnumerable())
        {
            try
            {
                if (_cancelled.ContainsKey(job.IdKey))
                {
                    Console.Error.WriteLine($"AutoEDM.Mcp: '{job.Tool}' ({job.IdKey}) cancelado na fila — não chegou à SE.");
                    continue;
                }

                JsonNode? response;
                using (var ticker = job.ProgressToken is null ? null : new ProgressTicker(this, job))
                    response = _protocol.Handle(job.Line, ticker is null ? null : ticker.Step);

                if (_cancelled.ContainsKey(job.IdKey))
                {
                    Console.Error.WriteLine($"AutoEDM.Mcp: '{job.Tool}' ({job.IdKey}) terminou na SE depois do cancelamento — resposta descartada.");
                    continue;
                }
                Reply(response);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"AutoEDM.Mcp: falha atendendo {job.IdKey} — {ex}");
            }
            finally
            {
                _pending.TryRemove(job.IdKey, out _);
                _cancelled.TryRemove(job.IdKey, out _);
            }
        }
    }

    private void Reply(JsonNode? response)
    {
        if (response is null) return;
        string json = response.ToJsonString();
        lock (_sendLock) _send(json);
    }

    /// <summary>Id do JSON-RPC como chave: número e texto não se confundem (5 ≠ "5").</summary>
    private static string Key(JsonNode? id) => id?.ToJsonString() ?? "null";

    /// <summary>
    /// Avisos de progresso enquanto a SE trabalha. <c>progress</c> cresce a cada aviso (segundos
    /// decorridos; sem <c>total</c>, que não se conhece). Nenhum aviso sai depois da resposta: o
    /// Dispose fecha sob a mesma trava do envio.
    /// </summary>
    private sealed class ProgressTicker : IDisposable
    {
        private readonly McpDispatcher _owner;
        private readonly Job _job;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Timer _timer;
        private bool _done;
        private int _last;

        public ProgressTicker(McpDispatcher owner, Job job)
        {
            _owner = owner;
            _job = job;
            _timer = new Timer(_ => Tick(), null, owner._progressEvery, owner._progressEvery);
        }

        /// <summary>Última etapa que a ponte mandou (M7); null enquanto não veio nenhuma.</summary>
        private string? _step;

        private void Tick() => Send(null);

        /// <summary>Etapa nova vinda da ponte (thread do pedido): avisa na hora.</summary>
        public void Step(string text) => Send(text);

        private void Send(string? step)
        {
            lock (_owner._sendLock)
            {
                if (_done || _owner._cancelled.ContainsKey(_job.IdKey)) return;
                if (step is not null) _step = step;
                // 'progress' só cresce: o contador de avisos, não o tempo (duas etapas no mesmo segundo).
                _last++;
                int seconds = (int)_clock.Elapsed.TotalSeconds;
                var note = new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["method"] = "notifications/progress",
                    ["params"] = new JsonObject
                    {
                        ["progressToken"] = _job.ProgressToken!.DeepClone(),
                        ["progress"] = _last,
                        ["message"] = _step is null
                            ? $"A Solid Edge ainda está executando '{_job.Tool}' ({seconds} s)."
                            : $"{_job.Tool} ({seconds} s): {_step}"
                    }
                };
                try { _owner._send(note.ToJsonString()); } catch { }
            }
        }

        public void Dispose()
        {
            lock (_owner._sendLock) _done = true;
            _timer.Dispose();
        }
    }
}
