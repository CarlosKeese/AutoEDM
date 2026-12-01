using System.Reflection;
using System.Text.Json.Nodes;

namespace AutoEDM.Mcp.Server;

/// <summary>
/// O protocolo MCP do AutoEDM, separado do laço de stdio para poder ser testado sem processo.
///
/// SERVIDOR DE DUAS ERAS. A revisão 2026-07-28 tirou o handshake: cada pedido traz a versão e
/// as capacidades do cliente em <c>params._meta</c>, existe <c>server/discover</c>, todo
/// resultado leva <c>resultType</c> e o <c>tools/list</c> leva dicas de cache. Mas o cliente
/// instalado na máquina pode ainda falar a era antiga (<c>initialize</c> + <c>ping</c>), e a
/// spec deixa um servidor atender as duas. É o que se faz aqui:
///
/// • pedido com <c>_meta["io.modelcontextprotocol/protocolVersion"]</c> = era nova, sem estado:
///   nada de pedidos anteriores é usado para respondê-lo;
/// • <c>initialize</c> = era antiga, valendo até o fim do processo (o stdio é a "sessão");
/// • sem nenhum dos dois = pedido malformado (-32602), dizendo como acertar.
///
/// Protocolo à mão, sem SDK, pelo mesmo motivo de sempre: a regra de ouro do projeto é não
/// inventar assinatura, e cada campo abaixo vem do schema publicado da revisão.
/// </summary>
public sealed class McpProtocol
{
    public const string ServerName = "autoedm";

    /// <summary>A revisão sem handshake.</summary>
    public const string ModernVersion = "2026-07-28";

    /// <summary>Revisões antigas atendidas via <c>initialize</c>, da mais nova para a mais velha.</summary>
    public static readonly IReadOnlyList<string> LegacyVersions =
        new[] { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

    // Chaves de _meta da revisão 2026-07-28 (RequestMetaObject / ResultMetaObject).
    public const string MetaProtocolVersion = "io.modelcontextprotocol/protocolVersion";
    public const string MetaClientCapabilities = "io.modelcontextprotocol/clientCapabilities";
    public const string MetaServerInfo = "io.modelcontextprotocol/serverInfo";

    // Códigos de erro novos da revisão.
    public const int UnsupportedProtocolVersion = -32022;

    /// <summary>
    /// Quanto o cliente pode guardar a lista de ferramentas / o discover. O catálogo é fixo
    /// enquanto o processo vive (ferramenta nova exige reinstalar o servidor, o que reinicia o
    /// processo), então uma hora é folgada sem ser eterna.
    /// </summary>
    public const int ListTtlMs = 3_600_000;

    public const string Instructions =
        "Dirige o Solid Edge através do add-in AutoEDM. Chame 'se_status' PRIMEIRO: ele diz se a ponte está " +
        "ligada, qual documento está ativo, o ambiente de modelagem (síncrono/ordenado) e se a escrita está " +
        "liberada. Quase toda ferramenta exige um tipo de documento e um ambiente específicos, e recusa com " +
        "explicação quando o pré-requisito não bate — o AutoEDM nunca troca o ambiente de modelagem sozinho, " +
        "porque a troca reconstrói o corpo e invalida as faces já lidas. As ferramentas marcadas como de " +
        "escrita só funcionam depois que o usuário clicar em 'Liberar escrita' no grupo MCP da ribbon; nenhum " +
        "agente pode ligar essa chave. Para descobrir a API COM real do Solid Edge, use " +
        "'se_inspecionar_selecao' em vez de supor uma assinatura.";

    public const string MetaClientInfo = "io.modelcontextprotocol/clientInfo";

    private readonly Func<string, string, Action<string>?, BridgeResponse> _call;
    private readonly Action<string>? _note;

    /// <summary>Versão combinada no <c>initialize</c>; null enquanto ninguém fez o handshake antigo.</summary>
    private volatile string? _legacyVersion;

    /// <summary>Eras já anunciadas por <see cref="_note"/> (uma linha por era, não por pedido).</summary>
    private readonly HashSet<string> _announced = new();

    /// <param name="call">Quem executa a ferramenta (nome, argumentos JSON). Em produção, a ponte.</param>
    /// <param name="note">Recebe UMA linha por era usada no processo: qual cliente, qual revisão.
    /// Diagnóstico (plano B1): é como se sabe se o cliente instalado já fala a revisão nova.
    /// Nunca muda a resposta — a era nova continua sem estado.</param>
    public McpProtocol(Func<string, string, BridgeResponse> call, Action<string>? note = null)
        : this((tool, args, _) => call(tool, args), note) { }

    /// <param name="call">Como acima, recebendo também quem quer o progresso da ferramenta (M7):
    /// null quando o pedido não trouxe progressToken.</param>
    public McpProtocol(Func<string, string, Action<string>?, BridgeResponse> call, Action<string>? note = null)
    {
        _call = call;
        _note = note;
    }

    private void Announce(string era, string version, JsonNode? clientInfo)
    {
        // Trava: com o McpDispatcher, chamada de ferramenta e tools/list rodam em threads diferentes.
        lock (_announced) if (_note is null || !_announced.Add(era)) return;
        string client = clientInfo is JsonObject ci
            ? $"{AsString(ci["name"]) ?? "?"} {AsString(ci["version"]) ?? ""}".Trim()
            : "(sem clientInfo)";
        try { _note($"era {era}, revisão {version}, cliente {client}"); } catch { }
    }

    /// <summary>Todas as versões que este servidor fala, a nova primeiro.</summary>
    public static IEnumerable<string> SupportedVersions => new[] { ModernVersion }.Concat(LegacyVersions);

    /// <summary>Trata uma linha. Devolve null quando não há o que responder (notificação, resposta).</summary>
    public JsonNode? Handle(string line) => Handle(line, null);

    /// <param name="progress">Recebe as etapas da ferramenta enquanto ela roda na SE (M7).</param>
    public JsonNode? Handle(string line, Action<string>? progress)
    {
        JsonNode? msg;
        try { msg = JsonNode.Parse(line); }
        catch (Exception ex) { return Error(null, -32700, "JSON inválido: " + ex.Message); }

        // Só objeto: um lote (array) ou um escalar levantaria exceção no indexador e derrubaria
        // o servidor por causa de uma mensagem malformada.
        if (msg is not JsonObject obj)
            return Error(null, -32600, "Pedido inválido: esperado um objeto JSON-RPC (lotes não são suportados).");

        string method = obj["method"] is JsonValue mv && mv.TryGetValue(out string? m) && m is not null ? m : "";
        JsonNode? id = obj["id"];

        // Sem "id" é NOTIFICAÇÃO: o protocolo proíbe responder. O notifications/cancelled de
        // verdade é tratado antes, no McpDispatcher (fila e resposta descartada).
        if (id is null)
        {
            if (method == "notifications/cancelled")
                Console.Error.WriteLine("AutoEDM.Mcp: o cliente cancelou um pedido.");
            return null;
        }

        // Com "id" e sem "method" é RESPOSTA do cliente: não fazemos pedidos, e responder a uma
        // resposta seria erro de protocolo.
        if (method.Length == 0 && (obj.ContainsKey("result") || obj.ContainsKey("error"))) return null;

        JsonObject? prms = obj["params"] as JsonObject;

        try
        {
            if (method == "initialize")
            {
                JsonObject init = Initialize(prms);
                Announce("antiga (initialize)", (string)init["protocolVersion"]!, prms?["clientInfo"]);
                return Ok(id, init, modern: false);
            }

            JsonObject? meta = prms?["_meta"] as JsonObject;
            string? metaVersion = AsString(meta?[MetaProtocolVersion]);
            if (metaVersion is not null)
            {
                Announce("nova (sem handshake)", metaVersion, meta![MetaClientInfo]);
                return HandleModern(id, method, prms!, meta!, metaVersion, progress);
            }
            if (_legacyVersion is not null || method == "ping") return HandleLegacy(id, method, prms, progress);

            return Error(id, -32602,
                $"Faltou '_meta.{MetaProtocolVersion}' (e '{MetaClientCapabilities}'). Na revisão {ModernVersion} " +
                "cada pedido declara a própria versão; clientes antigos precisam mandar 'initialize' antes.",
                Supported());
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"AutoEDM.Mcp: '{method}' falhou — {ex}");
            return Error(id, -32603, "Erro interno: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------ era nova (sem estado)

    private JsonObject HandleModern(JsonNode id, string method, JsonObject prms, JsonObject meta, string version, Action<string>? progress)
    {
        if (!SupportedVersions.Contains(version))
            return Error(id, UnsupportedProtocolVersion, "Unsupported protocol version",
                new JsonObject { ["supported"] = Supported(), ["requested"] = version });

        if (meta[MetaClientCapabilities] is not JsonObject)
            return Error(id, -32602, $"Faltou '_meta.{MetaClientCapabilities}' (objeto; pode ser {{}}).");

        switch (method)
        {
            case "server/discover": return Ok(id, Discover(), modern: true);
            case "tools/list": return Ok(id, ToolsList(cacheHints: true), modern: true);
            case "tools/call":
            {
                string name = AsString(prms["name"]) ?? "";
                if (ToolCatalog.Find(name) is null)
                    return Error(id, -32602, $"Ferramenta desconhecida: '{name}'. Disponíveis: {KnownTools()}.");
                // Argumento inválido é ERRO DA FERRAMENTA (isError), não de protocolo: a spec manda
                // assim para o modelo ler a mensagem e corrigir a chamada. Ferramenta desconhecida,
                // acima, continua -32602.
                if (prms["arguments"] is JsonNode a && a is not JsonObject)
                    return Ok(id, ArgumentsNotObject(), modern: true);
                return Ok(id, ToolsCall(name, prms["arguments"], progress), modern: true);
            }
            default:
                // 'ping' e 'logging/setLevel' saíram nesta revisão: caem aqui de propósito.
                return Error(id, -32601, $"Método não suportado: '{method}'. Este servidor expõe apenas ferramentas.");
        }
    }

    private static JsonObject Discover()
    {
        var supported = new JsonArray();
        foreach (string v in SupportedVersions) supported.Add(v);
        return new JsonObject
        {
            ["supportedVersions"] = supported,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["instructions"] = Instructions,
            ["ttlMs"] = ListTtlMs,
            ["cacheScope"] = "public"
        };
    }

    // ------------------------------------------------------------------ era antiga (initialize)

    private JsonObject HandleLegacy(JsonNode id, string method, JsonObject? prms, Action<string>? progress)
    {
        switch (method)
        {
            case "ping": return Ok(id, new JsonObject(), modern: false);
            case "tools/list": return Ok(id, ToolsList(cacheHints: false), modern: false);
            case "tools/call":
            {
                string name = AsString(prms?["name"]) ?? "";
                if (name.Length == 0) return TextResult("Faltou o nome da ferramenta ('name').", isError: true).Wrap(id);
                // Na era antiga a ferramenta desconhecida volta como resultado com isError: o modelo
                // vê a lista do que existe e corrige sozinho.
                if (ToolCatalog.Find(name) is null)
                    return TextResult($"Ferramenta desconhecida: '{name}'. Disponíveis: {KnownTools()}.", isError: true).Wrap(id);
                if (prms?["arguments"] is JsonNode a && a is not JsonObject)
                    return Ok(id, ArgumentsNotObject(), modern: false);
                return Ok(id, ToolsCall(name, prms?["arguments"], progress), modern: false);
            }
            default:
                return Error(id, -32601, $"Método não suportado: '{method}'. Este servidor expõe apenas ferramentas.");
        }
    }

    private JsonObject Initialize(JsonObject? prms)
    {
        // Ecoa a versão pedida quando é uma revisão antiga conhecida; senão oferece a mais nova da
        // era antiga (é a regra da negociação daquela era). Quem pede 2026-07-28 por initialize
        // está no caminho errado: a revisão nova não tem handshake e usa server/discover.
        string? asked = AsString(prms?["protocolVersion"]);
        string version = asked is not null && LegacyVersions.Contains(asked) ? asked : LegacyVersions[0];
        _legacyVersion = version;

        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = ServerInfo(),
            ["instructions"] = Instructions
        };
    }

    // ------------------------------------------------------------------ comum às duas eras

    private static JsonObject ToolsList(bool cacheHints)
    {
        var tools = new JsonArray();
        foreach (ToolSpec spec in ToolCatalog.All)
        {
            // O schema vive no catálogo como texto; aqui tem de virar OBJETO JSON.
            JsonNode schema;
            try { schema = JsonNode.Parse(spec.InputSchemaJson) ?? new JsonObject { ["type"] = "object" }; }
            catch { schema = new JsonObject { ["type"] = "object" }; }

            string description = spec.Description;
            if (spec.Writes)
                description += "\n\nESCREVE: só funciona com a ponte em modo escrita (o usuário libera na ribbon do AutoEDM).";

            // Dicas para o cliente (não confiáveis por definição): leitura pode ser aprovada sem
            // perguntar; nada sai da máquina (a outra ponta é a SE local). A trava de verdade
            // continua sendo a chave de escrita, do lado da SE.
            var annotations = new JsonObject
            {
                ["readOnlyHint"] = !spec.Writes,
                ["openWorldHint"] = false
            };
            // Só têm sentido em ferramenta de escrita (spec). Sem destructiveHint o cliente supõe
            // destrutiva: declarar separa quem só acrescenta (peça nova, sólido novo) do resto.
            if (spec.Writes)
            {
                annotations["destructiveHint"] = !spec.Additive;
                annotations["idempotentHint"] = spec.Idempotent;
            }

            tools.Add(new JsonObject
            {
                ["name"] = spec.Name,
                ["description"] = description,
                ["inputSchema"] = schema,
                ["annotations"] = annotations
            });
        }

        var result = new JsonObject { ["tools"] = tools };
        if (cacheHints)
        {
            // Catálogo igual para qualquer usuário e sem dado pessoal: pode ser cache público.
            result["ttlMs"] = ListTtlMs;
            result["cacheScope"] = "public";
        }
        return result;
    }

    private JsonObject ToolsCall(string name, JsonNode? args, Action<string>? progress)
    {
        // Os argumentos seguem como JSON cru: quem sabe interpretá-los é a ponte, do lado da SE.
        BridgeResponse res = _call(name, args?.ToJsonString() ?? "{}", progress);
        JsonObject result = TextResult(res.Text ?? "(a ponte respondeu sem texto)", isError: !res.Ok);

        // 'se_captura' devolve a tela: vai como conteúdo de imagem, ao lado do texto.
        if (!string.IsNullOrEmpty(res.ImageBase64))
            result["content"]!.AsArray().Add(new JsonObject
            {
                ["type"] = "image",
                ["data"] = res.ImageBase64,
                ["mimeType"] = res.ImageMime ?? "image/jpeg"
            });
        return result;
    }

    private static JsonObject ArgumentsNotObject() =>
        TextResult("'arguments' tem de ser um objeto JSON com os parâmetros da ferramenta (ex.: {\"caminho\": \"doc.Name\"}).", isError: true);

    private static JsonObject TextResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
        ["isError"] = isError
    };

    public static JsonObject ServerInfo() => new()
    {
        ["name"] = ServerName,
        // InformationalVersion (ex.: 0.0.0+ce26b79), a mesma da 1ª linha do log do add-in. A
        // AssemblyVersion é fixa em 1.0.0.0 de propósito e não diz qual build está rodando.
        ["version"] = typeof(McpProtocol).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(McpProtocol).Assembly.GetName().Version?.ToString() ?? "0.0.0"
    };

    private static JsonArray Supported()
    {
        var a = new JsonArray();
        foreach (string v in SupportedVersions) a.Add(v);
        return a;
    }

    private static string KnownTools() => string.Join(", ", ToolCatalog.All.Select(t => t.Name));

    private static string? AsString(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>
    /// Resposta de sucesso. Na era nova todo resultado leva <c>resultType</c> e o
    /// <c>serverInfo</c> vai em <c>_meta</c> (não há mais handshake que o entregue).
    /// </summary>
    private static JsonObject Ok(JsonNode id, JsonObject result, bool modern)
    {
        if (modern)
        {
            result["resultType"] = "complete";
            result["_meta"] = new JsonObject { [MetaServerInfo] = ServerInfo() };
        }
        return result.Wrap(id);
    }

    private static JsonObject Error(JsonNode? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null) error["data"] = data;
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = error };
    }
}

internal static class JsonRpcExtensions
{
    public static JsonObject Wrap(this JsonObject result, JsonNode id) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id.DeepClone(),
        ["result"] = result
    };
}
