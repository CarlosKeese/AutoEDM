using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using AutoEDM.Com;
using AutoEDM.Config;
using AutoEDM.Diagnostics;
using AutoEDM.Electrode;
using AutoEDM.Modeling;
using AutoEDM.Reverse;
using AutoEDM.Sealing;
using AutoEDM.Selection;
using AutoEDM.Wedm;

namespace AutoEDM.Mcp
{
    /// <summary>
    /// Executa as ferramentas do <see cref="ToolCatalog"/> contra a Solid Edge viva.
    ///
    /// THREAD: todo método público daqui PRESSUPÕE estar na thread STA da Solid Edge. Quem
    /// garante isso é o hospedeiro (o add-in marshala do thread do pipe para a thread da SE
    /// antes de chamar). Chamar COM da thread do pipe atravessaria apartamento e renderia
    /// RPC_E_* aleatório — o mesmo tipo de erro que o OleMessageFilter existe para tratar na
    /// GUI externa.
    /// </summary>
    public sealed partial class SeToolRunner
    {
        private readonly Func<object> _app;
        private readonly Func<BridgeMode> _mode;
        private readonly Func<string> _logPath;

        public SeToolRunner(Func<object> appProvider, Func<BridgeMode> modeProvider, Func<string> logPathProvider)
        {
            _app = appProvider ?? throw new ArgumentNullException(nameof(appProvider));
            _mode = modeProvider ?? throw new ArgumentNullException(nameof(modeProvider));
            _logPath = logPathProvider ?? (() => null);
        }

        /// <summary>Documento/ambiente que cada ferramenta exige — mesma ideia da tabela
        /// <c>Specs</c> da ribbon. Ferramenta fora desta tabela não exige documento nenhum.</summary>
        private static readonly Dictionary<string, Requirement> Requirements =
            new Dictionary<string, Requirement>(StringComparer.OrdinalIgnoreCase)
            {
                { "se_inspecionar_selecao",   new Requirement(DocKind.Any,      ModelingEnv.Any) },
                { "se_arvore",               new Requirement(DocKind.Any,      ModelingEnv.Any) },
                { "se_medir_selecao",        new Requirement(DocKind.Any,      ModelingEnv.Any) },
                { "se_analisar_z",           new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_coordenadas",          new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_curvas_superficies",   new Requirement(DocKind.Part,     ModelingEnv.Synchronous) },
                { "se_exportar_perfis_wedm", new Requirement(DocKind.Part,     ModelingEnv.Synchronous) },
                { "se_dxf_cnc",              new Requirement(DocKind.Any,      ModelingEnv.Any) },   // peça, chapa ou montagem com seleção
                { "se_wedm_programa_plano",  new Requirement(DocKind.Any,      ModelingEnv.Any) },   // peça de corte ou montagem WEDM
                { "se_wedm_programa",        new Requirement(DocKind.Any,      ModelingEnv.Any) },
                { "se_planos",               new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_reconhecer_malha",     new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_converter_malha",    new Requirement(DocKind.Part,     ModelingEnv.Any) },

                // --- os botões da ribbon, um a um: a MESMA tabela Specs do ElectrodeRibbon ---
                { "se_trocar_ambiente",       new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_criar_eletrodos",       new Requirement(DocKind.Any,      ModelingEnv.Any) },   // em peça, cria a montagem _EDM
                { "se_criar_eletrodo_manual", new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_nova_peca",             new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_porta_molde_plano",     new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_porta_molde",           new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_refrigeracao_plano",    new Requirement(DocKind.Part, ModelingEnv.Any) },
                { "se_refrigeracao",          new Requirement(DocKind.Part, ModelingEnv.Ordered) },
                { "se_duplicar_eletrodo",     new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_lista_corte",           new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_lista_modificacoes",    new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_ordenar_pathfinder_plano", new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_ordenar_pathfinder",    new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_ficha",                 new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_desenho_2d_plano",      new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_desenho_2d",            new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_desenho_dobra",         new Requirement(DocKind.Any,      ModelingEnv.Any) },   // .psm ou .par com recursos de chapa
                { "se_desenho_chapa",         new Requirement(DocKind.Any,      ModelingEnv.Any) },   // chapa plana: .par ou .psm
                { "se_criar_base",            new Requirement(DocKind.Part,     ModelingEnv.Synchronous) },
                { "se_unir_superficies",      new Requirement(DocKind.Part,     ModelingEnv.Synchronous) },
                { "se_aplicar_gap",           new Requirement(DocKind.Part,     ModelingEnv.Ordered) },
                { "se_alojamento_oring",      new Requirement(DocKind.Part,     ModelingEnv.Ordered) },
                { "se_fechar_alojamento",     new Requirement(DocKind.Part,     ModelingEnv.Ordered) },
                { "se_sonda_malha",           new Requirement(DocKind.Part,     ModelingEnv.Any) },
                { "se_sonda_interpart",       new Requirement(DocKind.Assembly, ModelingEnv.Any) },
                { "se_gravador_iniciar",      new Requirement(DocKind.Any,      ModelingEnv.Any) },
                { "se_gravador_gravar",       new Requirement(DocKind.Any,      ModelingEnv.Any) },
                // 'se_sonda_rosca' também fica de fora: cria a própria peça descartável.
                // 'se_modelar' NÃO entra aqui de propósito: com novaPeca=true não existe peça ativa
                // para conferir, porque o documento é criado durante a chamada. Ele resolve o
                // documento primeiro e só então aplica a MESMA regra (peça + síncrono), lá dentro.
            };

        private enum DocKind { None = 0, Any = -1, Part = 1, Assembly = 3, SheetMetal = 4 } // igSheetMetalDocument (o síncrono, 9, também vale)

        private sealed class Requirement
        {
            public readonly DocKind Kind;
            public readonly ModelingEnv Env;
            public Requirement(DocKind kind, ModelingEnv env) { Kind = kind; Env = env; }
        }

        /// <summary>
        /// Roda uma ferramenta e devolve texto para o agente. NUNCA levanta exceção: uma
        /// exceção que subisse daqui morreria na thread da SE, e o agente veria só o pipe
        /// fechar sem motivo.
        /// </summary>
        public BridgeResponse Execute(BridgeRequest req)
        {
            if (req == null) return BridgeResponse.Bad(0, "Pedido vazio.");

            ToolSpec spec = ToolCatalog.Find(req.Tool);
            if (spec == null)
                return BridgeResponse.Bad(req.Id, $"Ferramenta desconhecida: '{req.Tool}'.");

            // A chave de escrita. Recusa ANTES de tocar no documento: o agente recebe o
            // motivo e o que fazer, em vez de um erro genérico.
            if (spec.Writes && _mode() != BridgeMode.Write)
                return BridgeResponse.Bad(req.Id,
                    $"RECUSADO: '{spec.Name}' ALTERA o modelo ou grava arquivo, e a ponte está em SOMENTE-LEITURA.\n\n" +
                    "A ponte nasce em somente-leitura a cada sessão da Solid Edge, de propósito. Para liberar, o Carlos " +
                    "precisa clicar em \"Liberar escrita\" no grupo MCP da ribbon do AutoEDM. Peça isso a ele — não há " +
                    "como um agente ligar essa chave.");

            try
            {
                // O log é a saída de verdade de várias ferramentas (a introspecção grava tudo
                // nele). Captura o que ESTA chamada gerou e devolve junto, senão o agente
                // receberia "pronto, veja o log" — e não tem como ver o log de outra máquina.
                var captured = new List<string>();
                Action<LogLevel, string> sink = (lvl, msg) =>
                {
                    lock (captured) { if (captured.Count < 4000) captured.Add(lvl == LogLevel.Info ? msg : $"[{lvl}] {msg}"); }
                };

                // Rascunhos (M4): fotografa os documentos antes das ferramentas de experimento.
                bool trackDrafts = DraftRegistry.Sources.Contains(spec.Name);
                List<(long Id, object Doc)> docsBefore = null;
                if (trackDrafts) { dynamic a = _app(); if (a != null) docsBefore = OpenDocuments(a); }

                Log.OnMessage += sink;
                string text;
                _imageBytes = null;
                try { text = Dispatch(spec, req.ArgsJson, captured); }
                finally
                {
                    Log.OnMessage -= sink;
                    if (docsBefore != null) TrackDrafts(spec.Name, docsBefore);
                }

                // Pré-requisito não atendido é ERRO para o agente (isError), igual à recusa da
                // chave de escrita: voltando como sucesso, um "RECUSADO" passava por resultado.
                if (IsRefusal(text)) return BridgeResponse.Bad(req.Id, text);

                BridgeResponse good = BridgeResponse.Good(req.Id, text);
                if (_imageBytes != null)
                {
                    good.ImageBase64 = Convert.ToBase64String(_imageBytes);
                    good.ImageMime = _imageMime;
                    _imageBytes = null;
                }
                return good;
            }
            catch (Exception ex)
            {
                Log.Error($"MCP: ferramenta '{spec.Name}' falhou.", ex);
                return BridgeResponse.Bad(req.Id,
                    $"A ferramenta '{spec.Name}' falhou: {ex.GetBaseException().Message}\n\n" +
                    "O rastro completo está no log do add-in (chame 'se_log').");
            }
        }

        private const string NoApplication =
            "Add-in não inicializado (sem Application da Solid Edge). A SE está aberta com o AutoEDM carregado?";

        private const string NoActiveDocument =
            "Nenhum documento ativo na Solid Edge. Abra a peça ou a montagem e chame de novo.";

        /// <summary>true quando o texto é uma recusa por pré-requisito (sem Application, sem
        /// documento, documento ou ambiente errado) e não o resultado da ferramenta.</summary>
        internal static bool IsRefusal(string text) =>
            text != null &&
            (text.StartsWith("RECUSADO", StringComparison.Ordinal) || text.StartsWith("FALHOU:", StringComparison.Ordinal) ||
             text == NoApplication || text == NoActiveDocument);

        private string Dispatch(ToolSpec spec, string argsJson, List<string> captured)
        {
            dynamic app = _app();
            if (app == null) return NoApplication;

            if (string.Equals(spec.Name, "se_status", StringComparison.OrdinalIgnoreCase)) return Status(app);
            if (string.Equals(spec.Name, "se_log", StringComparison.OrdinalIgnoreCase)) return TailLog(argsJson);
            // Resolve o documento por conta própria (pode CRIAR um), então vem antes da guarda genérica.
            if (string.Equals(spec.Name, "se_modelar", StringComparison.OrdinalIgnoreCase)) return Model(app, argsJson);
            if (string.Equals(spec.Name, "se_sonda_rosca", StringComparison.OrdinalIgnoreCase)) return ThreadProbeTool(app, argsJson);

            // Documentos, captura, seleção e COM genérico: resolvem o alvo por conta própria
            // (a maioria funciona até sem documento ativo), então também vêm antes da guarda.
            string autonomy = DispatchAutonomy(spec.Name, app, argsJson, captured);
            if (autonomy != null) return autonomy;

            // Daqui para baixo tudo exige documento: confere o pré-requisito declarado.
            dynamic doc = null;
            try { doc = app.ActiveDocument; } catch { }
            if (doc == null) return NoActiveDocument;

            string refusal = CheckRequirement(spec.Name, doc);
            if (refusal != null) return refusal;

            switch (spec.Name.ToLowerInvariant())
            {
                case "se_planos": return Planes(doc);
                case "se_inspecionar_selecao": return Inspect(doc, argsJson, captured);
                case "se_arvore": return Tree(doc, ReadBool(argsJson, "detalhado", false));
                case "se_medir_selecao": return Measure(doc);
                case "se_analisar_z": return AnalyzeZ(app, doc);
                case "se_coordenadas": return Coordinates(app, doc);
                case "se_curvas_superficies": return SurfaceRimCurves(doc, captured);
                case "se_exportar_perfis_wedm": return ExportWedm(doc, captured);
                case "se_dxf_cnc": return DxfCnc(doc, argsJson);
                case "se_wedm_programa_plano": return WedmProgramReport(WedmProgram.Plan((object)doc, ReadInt(argsJson, "passadas", 2, 1, 9)), withText: true);
                case "se_wedm_programa": return WedmProgramReport(WedmProgram.Write((object)doc, ReadInt(argsJson, "passadas", 2, 1, 9)), withText: false);
                case "se_reconhecer_malha": return RecognizeMesh(doc, argsJson);
                case "se_converter_malha": return MeshToSolid(app, doc, argsJson);
                default:
                    string button = DispatchButton(spec.Name, app, doc, argsJson, captured);
                    if (button != null) return button;
                    break;
            }
            return $"Ferramenta '{spec.Name}' está no catálogo mas não tem implementação — isto é um defeito do AutoEDM.";
        }

        /// <summary>Mesma regra dos botões: o tipo de documento e o ambiente de modelagem são
        /// pré-requisito, e NENHUMA ferramenta troca o ambiente no meio do caminho. A troca é
        /// um passo à parte e explícito ('se_trocar_ambiente'), dado ANTES de selecionar.</summary>
        private static string CheckRequirement(string tool, dynamic doc)
        {
            Requirement req;
            if (!Requirements.TryGetValue(tool, out req)) return null;

            if (req.Kind != DocKind.Any && req.Kind != DocKind.None)
            {
                int type = -1; try { type = (int)doc.Type; } catch { }
                bool ok = type == (int)req.Kind || (req.Kind == DocKind.SheetMetal && type == 9);   // 9 = igSyncSheetMetalDocument
                if (!ok)
                {
                    string wanted = req.Kind == DocKind.Assembly ? "uma MONTAGEM (.asm)" : req.Kind == DocKind.SheetMetal ? "uma CHAPA (.psm)" : "uma PEÇA (.par)";
                    string got = type == 1 ? "uma peça" : type == 3 ? "uma montagem" : type == 2 ? "um desenho" : type == 4 || type == 9 ? "uma chapa" : $"tipo {type}";
                    return $"RECUSADO: '{tool}' exige {wanted} ativa, e o documento ativo é {got}. " +
                           "Troque a janela em foco no Solid Edge e chame de novo.";
                }
            }

            ModelingEnv actual = ModelingEnvironment.Read(doc);
            if (!ModelingEnvironment.Matches(req.Env, actual))
                return $"RECUSADO: '{tool}' exige modelagem {ModelingEnvironment.Name(req.Env)}, e a peça está em " +
                       $"{ModelingEnvironment.Name(actual)}.\n\n" +
                       "Nenhuma ferramenta troca o ambiente no meio da operação — a troca reconstrói o corpo e mata as faces " +
                       "já lidas. Troque ANTES, como passo à parte: 'se_trocar_ambiente' (exige escrita liberada) ou o " +
                       "usuário na barra de status do Solid Edge. Depois da troca a seleção precisa ser refeita.";
            return null;
        }

        // ------------------------------------------------------------------ ferramentas

        private string Status(dynamic app)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Solid Edge — estado agora");
            sb.AppendLine(Str(() => "  Versão: " + (string)app.Version, "  Versão: (não lida)"));
            BridgeMode mode = _mode();
            sb.AppendLine($"  Modo da ponte MCP: {(mode == BridgeMode.Write ? "ESCRITA LIBERADA" : "SOMENTE-LEITURA")}");

            int docs = -1; try { docs = (int)app.Documents.Count; } catch { }
            sb.AppendLine($"  Documentos abertos: {(docs < 0 ? "(não lido)" : docs.ToString(CultureInfo.InvariantCulture))}");

            dynamic doc = null; try { doc = app.ActiveDocument; } catch { }
            if (doc == null)
            {
                sb.AppendLine("  Documento ATIVO: nenhum.");
                sb.AppendLine();
                sb.AppendLine("Sem documento ativo só 'se_status' e 'se_log' funcionam. Abra a peça ou a montagem no SE.");
                sb.Append(StatusLine.Format(StatusLine.Bridge(mode), null, null, null));
                return sb.ToString();
            }

            int type = -1; try { type = (int)doc.Type; } catch { }
            string kind = type == 1 ? "PEÇA (.par)" : type == 3 ? "MONTAGEM (.asm)" : type == 2 ? "DESENHO (.dft)" : $"tipo {type}";
            string docName = Str(() => (string)doc.Name, null);
            sb.AppendLine($"  Documento ATIVO: {docName ?? "(sem nome)"}  —  {kind}");
            // Documento nunca salvo: FullName devolve só o nome ("Peça2"), sem pasta.
            string fullName = Str(() => (string)doc.FullName, "");
            bool saved = fullName.IndexOf('\\') >= 0 || fullName.IndexOf('/') >= 0;
            sb.AppendLine("  Caminho: " + (saved ? fullName : "(não salvo ainda)"));

            ModelingEnv env = ModelingEnvironment.Read(doc);
            sb.AppendLine($"  Modelagem: {ModelingEnvironment.Name(env)}");

            int sel = -1; try { sel = (int)doc.SelectSet.Count; } catch { }
            sb.AppendLine($"  Selecionado(s): {(sel < 0 ? "(não lido)" : sel.ToString(CultureInfo.InvariantCulture))}");

            sb.AppendLine();
            sb.Append("Lembre: 'se_analisar_z' e 'se_coordenadas' pedem MONTAGEM; as ferramentas de WEDM, 'se_criar_base' e " +
                      "'se_unir_superficies' pedem PEÇA em SÍNCRONO; 'se_aplicar_gap', 'se_alojamento_oring' e 'se_fechar_alojamento' " +
                      "pedem PEÇA em ORDENADO. 'se_trocar_ambiente' alterna — troque ANTES de selecionar, porque a troca perde a seleção.");
            sb.AppendLine();
            sb.Append(StatusLine.Format(StatusLine.Bridge(mode), docName, StatusLine.Kind(type), StatusLine.Environment(env)));
            return sb.ToString();
        }

        private static string Inspect(dynamic doc, string argsJson, List<string> captured)
        {
            int depth = ReadInt(argsJson, "profundidade", 1, 0, 3);

            dynamic ss = null; try { ss = doc.SelectSet; } catch { }
            int n = 0; try { n = (int)ss.Count; } catch { }
            if (n == 0)
                return "Nada selecionado no Solid Edge. Selecione no modelo a feature, face, aresta, superfície ou ocorrência " +
                       "que você quer conhecer e chame de novo.\n\n" +
                       "Dica de seleção de FACE: clique na peça e clique DE NOVO no mesmo ponto (ou segure Alt) — é o " +
                       "comportamento nativo de 2 cliques do SE, não existe um modo a ligar.";

            Log.Info($"===== MCP: INSPECIONAR SELEÇÃO ({n} objeto(s), profundidade {depth}) =====");
            for (int i = 1; i <= n; i++)
            {
                object item; try { item = ss.Item(i); } catch (Exception ex) { Log.Warn($"Seleção[{i}] inacessível: {ex.GetBaseException().Message}"); continue; }
                ComDiagnostics.DumpObject($"Seleção[{i}]", item, depth);
            }
            Log.Info("===== FIM (MCP: INSPECIONAR SELEÇÃO) =====");

            return $"{n} objeto(s) inspecionado(s), profundidade {depth}.\n\n" + Join(captured);
        }

        /// <summary>"13337.par ×12 (25–36)" em vez de doze linhas iguais: num molde real a lista
        /// crua passava de 130 linhas, quase tudo parafuso repetido.</summary>
        public static List<string> GroupOccurrences(IList<KeyValuePair<int, string>> indexAndFile)
        {
            var order = new List<string>();
            var groups = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, string> p in indexAndFile)
            {
                if (!groups.TryGetValue(p.Value, out List<int> list)) { groups[p.Value] = list = new List<int>(); order.Add(p.Value); }
                list.Add(p.Key);
            }

            var lines = new List<string>();
            foreach (string file in order)
            {
                List<int> idx = groups[file];
                // índices em faixas: 25–36, 100, 102–106
                var ranges = new List<string>();
                for (int i = 0; i < idx.Count; i++)
                {
                    int start = idx[i];
                    while (i + 1 < idx.Count && idx[i + 1] == idx[i] + 1) i++;
                    ranges.Add(start == idx[i] ? start.ToString(CultureInfo.InvariantCulture) : $"{start}–{idx[i]}");
                }
                lines.Add(idx.Count == 1 ? $"[{idx[0]}] {file}" : $"{file}  ×{idx.Count}  (índices {string.Join(", ", ranges)})");
            }
            return lines;
        }

        private static string Tree(dynamic doc, bool detailed)
        {
            int type = -1; try { type = (int)doc.Type; } catch { }
            var sb = new StringBuilder();
            sb.AppendLine($"Árvore de '{Str(() => (string)doc.Name, "(sem nome)")}'");

            if (type == 3) // montagem
            {
                sb.AppendLine();
                sb.AppendLine("Ocorrências:");
                int n = 0; try { n = (int)doc.Occurrences.Count; } catch { }
                if (n == 0) sb.AppendLine("  (nenhuma)");
                var files = new List<KeyValuePair<int, string>>();
                for (int i = 1; i <= n && i <= 2000; i++)
                {
                    dynamic occ = null; try { occ = doc.Occurrences.Item(i); } catch { continue; }
                    string name = Str(() => (string)occ.Name, "?");
                    string file = Str(() => System.IO.Path.GetFileName((string)occ.OccurrenceFileName), "?");
                    if (detailed) sb.AppendLine($"  [{i}] {name}   ({file})");
                    else files.Add(new KeyValuePair<int, string>(i, file));
                }
                if (!detailed)
                {
                    List<string> lines = GroupOccurrences(files);
                    foreach (string line in lines) sb.AppendLine("  " + line);
                    sb.AppendLine();
                    sb.Append($"{n} ocorrência(s) no 1º nível, {lines.Count} arquivo(s) distinto(s). O índice é o de Occurrences.Item(n); " +
                              "\"detalhado\": true lista uma por linha, com o nome da ocorrência.");
                }
                if (n > 2000) sb.AppendLine().Append($"  ... e mais {n - 2000} (cortado).");
                return sb.ToString();
            }

            // peça. O cast para object é OBRIGATÓRIO: com 'doc' dynamic, a chamada inteira vira
            // dinâmica, e o compilador proíbe passar lambda/delegado anônimo para uma chamada
            // ligada dinamicamente (CS1977).
            object part = doc;
            AppendCollection(sb, part, "Models", "Corpos (Models)", delegate (dynamic m)
            {
                string extra = "";
                try { if ((bool)m.IsFacetBody) extra = "  [CORPO DE FACETAS / MALHA]"; } catch { }
                if (extra.Length == 0) { try { if ((bool)m.IsMixedFacetBody) extra = "  [MISTO: facetas + B-rep]"; } catch { } }
                return Str(() => (string)m.Name, "(sem nome)") + extra;
            });
            AppendCollection(sb, part, "Features", "Features (ordem da árvore)", delegate (dynamic f) { return Str(() => (string)f.Name, "(sem nome)"); });
            AppendCollection(sb, part, "Constructions", "Superfícies de construção", delegate (dynamic c) { return Str(() => (string)c.Name, "(sem nome)"); });
            AppendCollection(sb, part, "DesignEdgebarFeatures", "Curvas/recursos da EdgeBar", delegate (dynamic c) { return Str(() => (string)c.Name, "(sem nome)"); });
            return sb.ToString();
        }

        /// <summary>Uma coleção da peça, best-effort: coleção que não existe nesta versão da SE
        /// simplesmente não aparece, em vez de derrubar a ferramenta inteira.</summary>
        private static void AppendCollection(StringBuilder sb, object doc, string property, string title, Func<dynamic, string> describe)
        {
            dynamic col = null;
            try { col = InvokeByName(doc, property); } catch { }
            if (col == null) return;

            int n = -1; try { n = (int)col.Count; } catch { }
            if (n < 0) return;

            sb.AppendLine();
            sb.AppendLine($"{title}: {n}");
            for (int i = 1; i <= n && i <= 300; i++)
            {
                dynamic item = null; try { item = col.Item(i); } catch { continue; }
                string d; try { d = describe(item); } catch { d = "(indescritível)"; }
                sb.AppendLine($"  [{i}] {d}");
            }
            if (n > 300) sb.AppendLine($"  ... e mais {n - 300} (cortado).");
        }

        private static dynamic InvokeByName(object target, string property) =>
            target.GetType().InvokeMember(property, System.Reflection.BindingFlags.GetProperty, null, target, null);

        private static string Measure(dynamic doc)
        {
            dynamic ss = null; try { ss = doc.SelectSet; } catch { }
            int n = 0; try { n = (int)ss.Count; } catch { }
            if (n == 0) return "Nada selecionado. Selecione face(s), aresta(s) ou corpo(s) no Solid Edge e chame de novo.";

            var sb = new StringBuilder();
            sb.AppendLine($"{n} objeto(s) selecionado(s) — medidas em MILÍMETROS, coordenadas da própria peça.");
            for (int i = 1; i <= n; i++)
            {
                object item; try { item = ss.Item(i); } catch { sb.AppendLine($"  [{i}] inacessível."); continue; }

                string type = Str(() => ComTypeName(item), "?");
                sb.AppendLine();
                sb.AppendLine($"  [{i}] {type}");

                string geom = TryGeometryKind(item);
                if (geom != null) sb.AppendLine($"       geometria: {geom}");

                double[] min, max;
                // Exato primeiro: em aresta B-spline o GetRange devolve caixa INFLADA (±0,005 mm
                // por lado, medido em 2026-09-16) e uma medida assim mente sobre planaridade.
                if (FaceGeometry.TryGetExactRangeMm(item, out min, out max) ||
                    FaceGeometry.TryGetRangeMm(item, out min, out max))
                {
                    sb.AppendLine($"       min: X={F(min[0])}  Y={F(min[1])}  Z={F(min[2])}");
                    sb.AppendLine($"       max: X={F(max[0])}  Y={F(max[1])}  Z={F(max[2])}");
                    sb.AppendLine($"       tamanho: {F(max[0] - min[0])} × {F(max[1] - min[1])} × {F(max[2] - min[2])}");
                }
                else sb.AppendLine("       extensão: não foi possível medir (o objeto não expõe GetRange/GetExactRange).");
            }
            return sb.ToString();
        }

        /// <summary>Tipo de superfície/curva subjacente, quando o objeto expõe Geometry.Type.</summary>
        private static string TryGeometryKind(object com)
        {
            try
            {
                dynamic d = com;
                dynamic g = d.Geometry;
                if (g == null) return null;
                int t = (int)g.Type;
                switch (t)
                {
                    case 1: return "plano";
                    case 2: return "cilindro";
                    case 3: return "cone";
                    case 4: return "esfera";
                    case 5: return "toro";
                    case 6: return "superfície B-spline";
                    default: return $"tipo {t}";
                }
            }
            catch { return null; }
        }

        private static string AnalyzeZ(dynamic app, dynamic doc)
        {
            AutoEdmConfig cfg = AutoEdmConfig.LoadOrCreateDefault();
            var builder = new ElectrodeBuilder(SolidEdgeConnector.Attach(app),
                offsetPolicy: cfg.BuildOffsetPolicy(), raColorMap: cfg.BuildColorMap());

            ZAnalysisResult res = builder.AnalyzeElectrodesByZ(doc, cfg.ToElectrodeParams());

            var sb = new StringBuilder();
            sb.AppendLine($"{res.Electrodes.Count} eletrodo(s) proposto(s), por nível de Z.");
            sb.AppendLine($"Faces: {res.TotalFaces} no total, {res.FlatFaces} piso, {res.SteepFaces} parede, {res.BurnFaceCount} de queima.");
            sb.AppendLine();
            sb.AppendLine(res.DescribeBurnDetection());

            string mach = res.DescribeMachinability();
            if (!string.IsNullOrWhiteSpace(mach))
            {
                sb.AppendLine();
                sb.AppendLine("USINABILIDADE:");
                sb.AppendLine(mach);
            }
            else sb.AppendLine("\nUsinabilidade: nada reprovado.");

            if (res.HasDominantUnmappedColor)
                sb.AppendLine("\nATENÇÃO: a maior região colorida está numa cor FORA do mapa de queima — a detecção pode estar " +
                              "olhando a cor errada. Confira o mapa de cores no config.json antes de criar eletrodo.");
            return sb.ToString();
        }

        private static string Coordinates(dynamic app, dynamic doc)
        {
            AutoEdmConfig cfg = AutoEdmConfig.LoadOrCreateDefault();
            var builder = new ElectrodeBuilder(SolidEdgeConnector.Attach(app),
                offsetPolicy: cfg.BuildOffsetPolicy(), raColorMap: cfg.BuildColorMap());

            List<ElectrodeListItem> items = builder.ListSelectedElectrodes(doc);
            if (items.Count == 0)
                return "Nenhum eletrodo selecionado. Na montagem, selecione a(s) OCORRÊNCIA(s) do(s) eletrodo(s) " +
                       "(clique na peça, não numa face) e chame de novo.";

            var sb = new StringBuilder();
            sb.AppendLine($"{items.Count} eletrodo(s) selecionado(s) — posições em MILÍMETROS.");
            foreach (ElectrodeListItem it in items)
            {
                sb.AppendLine();
                sb.AppendLine($"  {it.Name}");
                sb.AppendLine(it.PositionKnown
                    ? $"    posição: X={F(it.X)}  Y={F(it.Y)}  Z={F(it.Z)}   giro Z={F(it.AzDeg)}°"
                    : "    posição: NÃO lida (veja as notas)");
                if (it.Ra.HasValue) sb.AppendLine($"    Ra gravado: {F(it.Ra.Value)}   GAP: {(it.GapMm.HasValue ? F(it.GapMm.Value) + " mm" : "(sem GAP)")}");
                else sb.AppendLine("    Ra gravado: nenhum (o eletrodo ainda não passou pelo 'Aplicar GAP')");
                if (it.BurnAreaCm2.HasValue) sb.AppendLine($"    área de queima: {F(it.BurnAreaCm2.Value)} cm²");
                if (it.SectionZMm.HasValue) sb.AppendLine($"    seção em Z: {F(it.SectionZMm.Value)} mm");
                foreach (string note in it.Notes) sb.AppendLine($"    nota: {note}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Planos de referência por índice, com a NORMAL medida onde a API deixa. Existe para que
        /// o eixo de uma extrusão seja DESCOBERTO e não suposto: o mapeamento índice → plano não é
        /// garantido, e o próprio BlankModeler descreve os índices como "calibráveis".
        /// </summary>
        private static string Planes(dynamic doc)
        {
            dynamic planes = null;
            try { planes = doc.RefPlanes; } catch { }
            if (planes == null) return "doc.RefPlanes inacessível nesta peça.";

            int n = 0; try { n = (int)planes.Count; } catch { }
            if (n == 0) return "A peça não tem planos de referência (RefPlanes.Count = 0).";

            var sb = new StringBuilder();
            sb.AppendLine($"{n} plano(s) de referência. A NORMAL é o eixo da extrusão de quem desenhar nele.");
            sb.AppendLine();

            for (int i = 1; i <= n && i <= 50; i++)
            {
                dynamic plane = null;
                try { plane = planes.Item(i); } catch { sb.AppendLine($"  [{i}] inacessível."); continue; }

                string name = Str(() => (string)plane.Name, "(sem nome)");
                bool visible = true; try { visible = (bool)plane.Visible; } catch { }

                // RefPlane.GetNormal / GetRootPoint ([out] double[3] cada) — é o que a typelib
                // declara e o que respondeu na sonda de 2026-11-10 (SE 223.00.13.05, peça nova:
                // 1 = +Z, 2 = +X, 3 = −Y). 'GetNormalVector' é de Plane (geometria de FACE); o
                // RefPlane não o tem nem expõe Geometry, e era por isso que a normal vinha
                // DISP_E_UNKNOWNNAME. A falha, se houver, fica no log (ProfilePlaneFrame avisa).
                ProfilePlaneFrame frame = ProfilePlaneFrame.OfRefPlane((object)plane);
                string normal = frame == null
                    ? "não lida (RefPlane.GetNormal/GetRootPoint falhou — detalhe no log)"
                    : Describe(frame.Normal) + "  (via RefPlane.GetNormal)";

                sb.AppendLine($"  [{i}] {name}{(visible ? "" : "  (oculto)")}");
                sb.AppendLine($"       normal: {normal}");
                if (frame != null)
                    sb.AppendLine($"       passa por: ({F(frame.Origin[0])}, {F(frame.Origin[1])}, {F(frame.Origin[2])}) mm");
            }

            sb.AppendLine();
            sb.Append("Para 'se_modelar': o plano de normal Z serve a quem sobe em Z (chassi, bloco); " +
                      "o de normal Y serve a eixo horizontal (roda, pino atravessado).");
            return sb.ToString();
        }

        /// <summary>Nomeia o eixo quando a normal é (quase) canônica — é isso que responde
        /// "qual índice é o XY", que é a pergunta real de quem vai modelar.</summary>
        private static string Describe(double[] v)
        {
            if (v == null || v.Length < 3) return "(vetor vazio)";
            string raw = $"({F(v[0])}, {F(v[1])}, {F(v[2])})";
            const double tol = 1e-6;
            for (int axis = 0; axis < 3; axis++)
            {
                int a = (axis + 1) % 3, b = (axis + 2) % 3;
                if (Math.Abs(Math.Abs(v[axis]) - 1.0) < tol && Math.Abs(v[a]) < tol && Math.Abs(v[b]) < tol)
                {
                    string eixo = axis == 0 ? "X" : axis == 1 ? "Y" : "Z";
                    string plano = axis == 0 ? "YZ" : axis == 1 ? "XZ" : "XY";
                    return $"{raw} = {(v[axis] > 0 ? "+" : "−")}{eixo}  →  este é o plano {plano}";
                }
            }
            return raw + " (não canônica)";
        }

        /// <summary>
        /// Cria sólidos primitivos. Resolve o documento primeiro (pode criar uma peça NOVA) e só
        /// então aplica a guarda de peça + síncrono — a mesma dos botões, porque a receita de
        /// extrusão do BlankModeler é a que foi validada nesse ambiente.
        /// </summary>
        private string Model(dynamic app, string argsJson)
        {
            bool novaPeca = ReadBool(argsJson, "novaPeca", false);

            dynamic doc;
            if (novaPeca)
            {
                try { doc = HouseTemplates.Add((object)app, HouseDocumentKind.Part); }
                catch (Exception ex) { return "Não foi possível criar a peça nova: " + ex.GetBaseException().Message; }
                Log.Info("MCP: peça NOVA criada para modelar (não será salva).");
            }
            else
            {
                doc = null;
                try { doc = app.ActiveDocument; } catch { }
                if (doc == null)
                    return "Nenhum documento ativo. Abra uma peça, ou chame de novo com \"novaPeca\": true.";
            }

            int type = -1; try { type = (int)doc.Type; } catch { }
            if (type != 1)
                return "RECUSADO: 'se_modelar' exige uma PEÇA (.par). O documento é " +
                       (type == 3 ? "uma montagem" : type == 2 ? "um desenho" : $"tipo {type}") +
                       ". Chame com \"novaPeca\": true para modelar numa peça nova.";

            ModelingEnv env = ModelingEnvironment.Read(doc);
            if (!ModelingEnvironment.Matches(ModelingEnv.Synchronous, env))
                return $"RECUSADO: 'se_modelar' exige modelagem SÍNCRONA e a peça está em {ModelingEnvironment.Name(env)}.\n\n" +
                       "A receita de extrusão usada aqui é a mesma do botão \"Criar Base\", validada em síncrono. Em ordenado o " +
                       "esboço criado por código fica preso na árvore sem o usuário conseguir apagá-lo.\n\n" +
                       "Troque antes com 'se_trocar_ambiente' (escrita liberada), ou o usuário na barra de status do Solid Edge." +
                       (novaPeca ? "\n\nA peça nova ficou aberta e VAZIA — dá para trocar o ambiente nela e chamar de novo." : "");

            List<Primitive> prims = ReadPrimitives(argsJson);
            if (prims == null || prims.Count == 0)
                return "Nada para modelar. Passe \"primitivas\" com a lista, ou \"exemplo\": \"carrinho\" para a carga de teste.";

            PrimitiveBuildResult res = PrimitiveModeler.Build(doc, prims);

            string head = novaPeca
                ? $"Peça NOVA '{Str(() => (string)doc.Name, "?")}' (não salva).\n"
                : $"Peça '{Str(() => (string)doc.Name, "?")}'.\n";
            return head + res.Message;
        }

        /// <summary>Lê a lista de primitivas do JSON, ou monta o exemplo pedido.</summary>
        private static List<Primitive> ReadPrimitives(string argsJson)
        {
            if (string.IsNullOrWhiteSpace(argsJson)) return null;
            try
            {
                using (JsonDocument d = JsonDocument.Parse(argsJson))
                {
                    JsonElement root = d.RootElement;

                    JsonElement ex;
                    if (root.TryGetProperty("exemplo", out ex) && ex.ValueKind == JsonValueKind.String &&
                        string.Equals(ex.GetString(), "carrinho", StringComparison.OrdinalIgnoreCase))
                    {
                        int xy = ReadInt(argsJson, "planoXY", 1, 1, 50);
                        int xz = ReadInt(argsJson, "planoXZ", 2, 1, 50);
                        Log.Info($"MCP: exemplo 'carrinho' (planoXY={xy}, planoXZ={xz}).");
                        return PrimitiveModeler.ToyCar(xy, xz);
                    }

                    JsonElement arr;
                    if (!root.TryGetProperty("primitivas", out arr) || arr.ValueKind != JsonValueKind.Array) return null;

                    var list = new List<Primitive>();
                    foreach (JsonElement it in arr.EnumerateArray())
                    {
                        if (it.ValueKind != JsonValueKind.Object) continue;
                        list.Add(new Primitive
                        {
                            Kind = Text(it, "kind"),
                            Name = Text(it, "name") ?? "(sem nome)",
                            SizeXMm = Num(it, "sizeXMm"),
                            SizeYMm = Num(it, "sizeYMm"),
                            DiameterMm = Num(it, "diameterMm"),
                            HeightMm = Num(it, "heightMm"),
                            PlaneIndex = (int)Num(it, "planeIndex", 1),
                            ExtrudeSide = (int)Num(it, "extrudeSide", 2),
                            LiftMm = Num(it, "liftMm"),
                            LiftSide = (int)Num(it, "liftSide", 2),
                            CenterXMm = Num(it, "centerXMm"),
                            CenterYMm = Num(it, "centerYMm")
                        });
                    }
                    return list;
                }
            }
            catch (Exception ex) { Log.Warn("MCP: lista de primitivas ilegível — " + ex.GetBaseException().Message); return null; }
        }

        private static string Text(JsonElement o, string name)
        {
            JsonElement e;
            return o.TryGetProperty(name, out e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        }

        private static double Num(JsonElement o, string name, double fallback = 0.0)
        {
            JsonElement e;
            if (!o.TryGetProperty(name, out e)) return fallback;
            if (e.ValueKind == JsonValueKind.Number) return e.GetDouble();
            double v;
            if (e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString(),
                    System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        private static bool ReadBool(string argsJson, string name, bool fallback)
        {
            if (string.IsNullOrWhiteSpace(argsJson)) return fallback;
            try
            {
                using (JsonDocument d = JsonDocument.Parse(argsJson))
                {
                    JsonElement el;
                    if (!d.RootElement.TryGetProperty(name, out el)) return fallback;
                    if (el.ValueKind == JsonValueKind.True) return true;
                    if (el.ValueKind == JsonValueKind.False) return false;
                    bool b;
                    if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out b)) return b;
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>
        /// Lê os triângulos do corpo e devolve as superfícies reconhecidas. SÓ LEITURA: não cria
        /// feature, não altera a peça, não salva — o reconhecimento acontece todo do lado de cá,
        /// sobre a cópia dos triângulos.
        ///
        /// Por que a tolerância de tesselação é argumento: num corpo de FACETAS ela é irrelevante
        /// (os triângulos já existem, a SE devolve os que tem), mas num corpo B-rep é ela que
        /// decide o quão fina é a malha gerada — e portanto o quanto o ajuste tem para medir.
        /// </summary>
        private static string RecognizeMesh(dynamic doc, string argsJson)
        {
            MeshData mesh; string name, route, error;
            if (!TryReadMesh(doc, argsJson, out mesh, out name, out route, out error)) return error;

            RecognitionResult r = SurfaceRecognizer.Recognize(mesh.PointsMm, RecognizerOptionsFrom(argsJson));
            Log.Info($"[MALHA] reconhecimento em '{name}': {r.Surfaces.Count} superfície(s) " +
                     $"sobre {r.TriangleCount} triângulo(s).");
            return SurfaceReport.Format(r, route, name);
        }

        /// <summary>
        /// Malha → sólido pela rota prismática. Sem 'construir' é SÓ LEITURA: devolve o plano
        /// (níveis, contornos exatos, volumes e avisos), que é o que se olha antes de gastar uma
        /// peça. Com 'construir' cria uma PEÇA NOVA e precisa da escrita liberada — a peça da
        /// malha não é tocada em nenhum dos dois casos.
        /// </summary>
        private string MeshToSolid(dynamic app, dynamic doc, string argsJson)
        {
            bool build = ReadBool(argsJson, "construir", false);
            if (build && _mode() != BridgeMode.Write)
                return "RECUSADO: 'construir' cria uma peça nova, e a ponte está em SOMENTE-LEITURA. Rode sem 'construir' " +
                       "para ver o plano, ou peça ao Carlos para clicar em \"Liberar escrita\" no grupo MCP da ribbon.";

            bool all = ReadBool(argsJson, "todos", false);
            bool assembly = ReadBool(argsJson, "montagem", false);
            List<int> wanted = ReadIntList(argsJson, "corpos");
            if (assembly && !build)
                return "RECUSADO: 'montagem' monta as peças CONSTRUÍDAS — use junto com 'construir': true.";
            if (all || assembly || (wanted != null && wanted.Count > 0))
                return MeshToSolidBatchTool(app, doc, argsJson, all, wanted, build, assembly);

            MeshData mesh; string name, route, error;
            if (!TryReadMesh(doc, argsJson, out mesh, out name, out route, out error)) return error;

            RecognitionResult r = SurfaceRecognizer.Recognize(mesh.PointsMm, RecognizerOptionsFrom(argsJson));
            MeshToSolidPlan whole = MeshToSolidPlanner.Plan(mesh.PointsMm, r, ReadString(argsJson, "direcao"));
            PrismaticPlan plan = whole.Plan;
            Log.Info($"[MALHA] plano prismático de '{name}' em {whole.Frame.AxisName}: {plan.Bands.Count} faixa(s), " +
                     $"{plan.Warnings.Count} aviso(s), erro de forma previsto {whole.Evaluation.FarErrorMm3:0.#} mm³.");

            PrismaticBuildResult result = null;
            if (build && plan.Bands.Count > 0)
                result = PrismaticBuilder.Build((object)app, plan, whole.Corrections, name, mesh.PointsMm);

            return PrismaticReport.Format(whole, result, name, r) +
                   (build ? "" : "\n(Só o plano. Para construir o sólido numa peça nova: 'construir': true, com a escrita liberada.)");
        }

        /// <summary>
        /// Lote: vários corpos ('corpos' ou 'todos'), cada um numa peça nova; com 'montagem', as
        /// peças são salvas (pasta 'pasta', ou "&lt;peça&gt; - sólidos" ao lado da peça da malha)
        /// e reunidas numa montagem nova, cada uma na posição identidade. O detalhe de cada
        /// corpo vai para o log; a resposta traz o resumo e a identificação de cada um.
        /// </summary>
        private string MeshToSolidBatchTool(dynamic app, dynamic doc, string argsJson, bool all, List<int> wanted,
            bool build, bool assembly)
        {
            List<MeshBody> bodies = MeshToSolidBatch.ListMeshBodies((object)doc);
            if (bodies.Count == 0) return "Esta peça não tem corpo de MALHA (facetas).";
            if (!all)
            {
                var missing = wanted.Where(w => bodies.All(b => b.Index != w)).ToList();
                if (missing.Count > 0)
                    return "Corpo(s) " + string.Join(", ", missing) + " não são de malha. Corpos de malha: " +
                           string.Join(", ", bodies.Select(b => b.Index + " = " + b.Name)) + ".";
                bodies = bodies.Where(b => wanted.Contains(b.Index)).ToList();
            }

            BatchResult result = MeshToSolidBatch.Run((object)app, (object)doc, bodies, build, assembly,
                ReadString(argsJson, "pasta"), RecognizerOptionsFrom(argsJson));

            var sb = new StringBuilder(MeshToSolidBatch.Summary(result));
            foreach (BatchBodyResult b in result.Bodies)
            {
                if (b.Plan == null) continue;
                Log.Info(PrismaticReport.Format(b.Whole, b.Build, b.Body.Name, b.Recognition));
                sb.AppendLine();
                sb.AppendLine("[" + b.Body.Index + "] " + b.Body.Name);
                sb.Append(SurfaceReport.Identify(b.Recognition));
            }
            sb.AppendLine();
            sb.AppendLine(build
                ? "(O relatório completo de cada corpo está no log — se_log.)"
                : "(Só o plano. Para construir: 'construir': true; para reunir numa montagem: 'montagem': true.)");
            return sb.ToString();
        }

        private static RecognizerOptions RecognizerOptionsFrom(string argsJson)
        {
            return new RecognizerOptions
            {
                PlaneAngleToleranceDeg = ReadDouble(argsJson, "anguloPlanoGraus", 2.0, 0.1, 30.0),
                PlaneDistanceToleranceMm = ReadDouble(argsJson, "distanciaPlanoMm", 0.05, 0.0001, 5.0),
                CreaseAngleDeg = ReadDouble(argsJson, "anguloQuinaGraus", 35.0, 1.0, 89.0),
                CylinderAbsoluteToleranceMm = ReadDouble(argsJson, "toleranciaCilindroMm", 0.005, 0.0001, 1.0),
                RoundToMm = ReadDouble(argsJson, "arredondarMm", 0.01, 0.0, 1.0)
            };
        }

        /// <summary>Lê os triângulos do corpo pedido ('corpo', padrão 1) — comum ao reconhecimento
        /// e à conversão.</summary>
        private static bool TryReadMesh(dynamic doc, string argsJson, out MeshData mesh, out string name,
            out string route, out string error)
        {
            mesh = null; name = null; route = null; error = null;
            int wanted = ReadInt(argsJson, "corpo", 1, 1, 1000);

            dynamic models = null;
            try { models = doc.Models; } catch { }
            int count = 0;
            if (models != null) { try { count = (int)models.Count; } catch { } }
            if (count <= 0) { error = "Esta peça não tem corpo nenhum para ler."; return false; }
            if (wanted > count) { error = $"A peça tem {count} corpo(s); você pediu o [{wanted}]."; return false; }

            dynamic model = null;
            try { model = models.Item(wanted); }
            catch (Exception ex) { error = $"Models.Item({wanted}) falhou: {ex.GetBaseException().Message}"; return false; }

            name = "Model[" + wanted + "]";
            try { name = (string)model.BodyName; } catch { try { name = (string)model.Name; } catch { } }

            bool isFacet = false, isMixed = false;
            try { isFacet = (bool)model.IsFacetBody; } catch { }
            try { isMixed = (bool)model.IsMixedFacetBody; } catch { }

            object body = null;
            try { body = model.Body; } catch (Exception ex) { error = "model.Body falhou: " + ex.GetBaseException().Message; return false; }
            if (body == null) { error = "O corpo não devolveu Body."; return false; }

            double tolMm = ReadDouble(argsJson, "toleranciaMm", 0.01, 0.0001, 5.0);
            mesh = MeshReader.Read(body, tolMm);
            if (!mesh.Ok)
            {
                error = $"Não consegui ler os triângulos do corpo '{name}': {mesh.Error}\n\n" +
                        "O detalhe da tentativa está no log ('se_log').";
                return false;
            }

            string kind = isFacet ? "corpo de facetas" : isMixed ? "misto (facetas + B-rep)" : "B-rep tesselado";
            route = mesh.Route + $"  |  {kind}, tolerância {tolMm.ToString("0.####", CultureInfo.InvariantCulture)} mm";
            if (mesh.FaceIds != null && mesh.FaceIds.Length > 0)
                route += $"  |  {mesh.FaceIds.Length} FaceID(s) vieram junto";
            return true;
        }

        /// <summary>Lê um double do JSON de argumentos, com limites. Mesma regra do ReadInt:
        /// ausente, nulo ou fora de faixa cai no padrão em vez de virar erro.</summary>
        private static double ReadDouble(string argsJson, string name, double fallback, double min, double max)
        {
            if (string.IsNullOrWhiteSpace(argsJson)) return fallback;
            try
            {
                using (JsonDocument d = JsonDocument.Parse(argsJson))
                {
                    JsonElement el;
                    if (!d.RootElement.TryGetProperty(name, out el)) return fallback;

                    double v;
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out v))
                        return v < min ? min : v > max ? max : v;
                    // "NaN" em string passava pelo TryParse e pelo limite (toda comparação com NaN é falsa).
                    if (el.ValueKind == JsonValueKind.String &&
                        double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v))
                        return v < min ? min : v > max ? max : v;
                }
            }
            catch { }
            return fallback;
        }

        private static string SurfaceRimCurves(dynamic doc, List<string> captured)
        {
            SurfaceRimResult r = SurfaceRimCurveBuilder.Build((object)doc);
            if (!r.Ok) return "Não criou curva nenhuma: " + r.Message;

            var sb = new StringBuilder();
            sb.AppendLine($"{r.Curves.Count} curva(s) criada(s) a partir de {r.SurfacesRead} superfície(s) — {r.Source}.");
            foreach (RimCurveCreated c in r.Curves)
                sb.AppendLine($"  Z = {c.Label} ({(c.IsTop ? "topo" : "fundo")})  —  {c.EdgeCount} aresta(s)" +
                              (c.Closed ? "" : ", ABERTO") + (c.PieceCount > 1 ? $", em {c.PieceCount} pedaço(s)" : ""));

            if (r.Deleted > 0) sb.AppendLine($"\nSubstituiu {r.Deleted} curva(s) de uma rodada anterior desta mesma ferramenta.");
            if (r.LoopsSuspect > 0) sb.AppendLine($"ATENÇÃO: {r.LoopsSuspect} contorno(s) aberto(s) com as pontas a menos de 1 mm — provavelmente um perfil só que se partiu por folga entre arestas.");
            if (r.LoopsSplit > 0) sb.AppendLine($"ATENÇÃO: {r.LoopsSplit} contorno(s) saíram FATIADOS (uma curva por aresta). O perfil está completo e a exportação não se importa.");
            if (r.RenameFailed) sb.AppendLine("ATENÇÃO: alguma curva não ficou com o nome 'WEDM Z = ...' — a próxima rodada NÃO vai substituí-la, e o perfil sairia duplicado no .igs.");
            if (r.EdgesDropped > 0) sb.AppendLine($"{r.EdgesDropped} aresta(s) horizontal(is) em altura intermediária ficaram de fora (só Z mínimo e máximo viram curva).");
            if (r.SurfacesWithoutRim > 0) sb.AppendLine($"{r.SurfacesWithoutRim} superfície(s) não têm extremidade paralela ao plano XY.");
            if (r.LoopsFailed > 0) sb.AppendLine($"ATENÇÃO: {r.LoopsFailed} contorno(s) não viraram curva.");
            foreach (string w in r.Warnings) sb.AppendLine("ATENÇÃO: " + w);

            sb.AppendLine("\nAs curvas estão na árvore como 'WEDM Z = ...'. Confira antes de exportar com 'se_exportar_perfis_wedm'.");
            return sb.ToString();
        }

        private static string ExportWedm(dynamic doc, List<string> captured)
        {
            WedmExportResult r = WedmProfileExporter.Export((object)doc);
            if (!r.Ok) return "Não exportou nada: " + r.Message;

            var sb = new StringBuilder();
            sb.AppendLine($"{r.Files.Count} arquivo(s) .igs gravado(s).");
            foreach (WedmLevelFile f in r.Files) sb.AppendLine("  " + Describe(f));
            if (r.Read != null) sb.AppendLine($"\nCurvas lidas: {DescribeRead(r.Read)}");
            sb.AppendLine("\nDetalhe por curva no log ('se_log').");
            return sb.ToString();
        }

        /// <summary>Relatório do programa da CUT 20 (F5 do CAM de fio, docs/PLANO_WEDM_CAM.md).</summary>
        private static string WedmProgramReport(WedmProgramResult r, bool withText)
        {
            if (!r.Ok) return "Programa não gerado: " + r.Message;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine($"Peça de corte: {r.PartName}");
            sb.AppendLine(r.Contour.Summary());
            sb.AppendLine(string.Format(inv, "{0} movimento(s), {1} passada(s), {2} M00, caminho {3:0.###} mm, inclinação máx. {4:0.###}°; furo(s): {5}.",
                r.Check.Moves.Count, r.Check.PassCount, r.Check.StopCount, r.Check.Length, r.Check.MaxTaperDeg, WedmProgram.DescribeStarts(r.Contour)));
            sb.AppendLine("Perfil: " + r.ProfileSource);
            if (r.Contour.Report != null) foreach (string n in r.Contour.Report.Notes) sb.AppendLine("Nota: " + n);
            foreach (string w in r.Warnings.Distinct()) sb.AppendLine("Aviso: " + w);
            if (r.Written) sb.AppendLine($"Gravado{(r.Replaced ? " (substituído)" : "")}: {r.IsoPath}");
            else if (r.IsoPath != null) sb.AppendLine($"Seria gravado em: {r.IsoPath}");
            if (withText)
            {
                string[] lines = r.IsoText.Replace("\r\n", "\n").Split('\n');
                sb.AppendLine($"\n--- ISO ({lines.Length} linhas) ---");
                foreach (string l in lines.Take(400)) sb.AppendLine(l);
                if (lines.Length > 400) sb.AppendLine($"... ({lines.Length - 400} linha(s) cortada(s))");
            }
            return sb.ToString();
        }

        private static string DxfCnc(dynamic doc, string argsJson)
        {
            string arg = ReadString(argsJson, "processo");
            AutoEDM.Drawing.CutProcess process;
            string how;
            if (!string.IsNullOrEmpty(arg))
            {
                AutoEDM.Drawing.CutProcess? parsed = AutoEDM.Drawing.CutProcessRules.Parse(arg);
                if (parsed == null) return $"Processo '{arg}' desconhecido: use cnc, laser, plasma ou oxicorte.";
                process = parsed.Value; how = "pedido";
            }
            else
            {
                string mat; double esp;
                process = AutoEDM.Drawing.PlateCncDxfExporter.Peek((object)doc, out mat, out esp)
                    ? AutoEDM.Drawing.CutProcessRules.Suggest(mat, esp) : AutoEDM.Drawing.CutProcess.Cnc;
                how = $"sugerido pelo material/espessura ({mat ?? "?"}, {esp:0.##} mm)";
            }
            AutoEDM.Drawing.PlateCncDxfResult r = AutoEDM.Drawing.PlateCncDxfExporter.ExportActive((object)doc, process);
            var sb = new StringBuilder();
            sb.AppendLine($"Processo: {AutoEDM.Drawing.CutProcessRules.Label(process)} ({how}).");
            if (!r.Ok) sb.AppendLine("Nenhum DXF gravado: " + r.Message);
            else
            {
                sb.AppendLine($"{r.Files.Count} DXF gravado(s) em {r.Folder}");
                foreach (AutoEDM.Drawing.PlateCncFile f in r.Files)
                {
                    sb.AppendLine($"  {System.IO.Path.GetFileName(f.Path)} — contorno {f.OutlineLengthMm:0.##} x {f.OutlineWidthMm:0.##} mm " +
                                  $"({(f.OutlineMatches ? "confere com o 3D" : "DIFERE do 3D")}), {f.CutEntities} de corte, " +
                                  $"{f.GrooveEntities} de canal{(f.GrooveLayers.Count > 0 ? " em " + string.Join(", ", f.GrooveLayers) : "")}" +
                                  (f.FromFlatPattern ? $", planificada com {f.BendLines} dobra(s) em DOBRA" : "") +
                                  (f.Replaced ? " (substituído)" : ""));
                    if (f.FlatPatternCreated) sb.AppendLine("    padrão plano CRIADO: a peça ficou alterada, sem salvar");
                    if (f.DrillDiameters.Count > 0)
                        sb.AppendLine($"    abaixo do furo mínimo, marcados em FURAR: {AutoEDM.Drawing.CutProcessRules.DrillSummary(f.DrillDiameters)}");
                    if (f.DroppedGrooveLayers.Count > 0)
                        sb.AppendLine($"    canal(is) ignorado(s) (corte térmico não rebaixa): {string.Join(", ", f.DroppedGrooveLayers)}");
                    if (f.MaterialWarning != null) sb.AppendLine("    ATENÇÃO: " + f.MaterialWarning);
                }
            }
            if (r.Skipped.Count > 0)
            {
                sb.AppendLine("Ficaram de fora:");
                foreach (string s in r.Skipped) sb.AppendLine("  " + s);
            }
            return sb.ToString();
        }

        // Estes dois ficam tolerantes de propósito: os DTOs do WEDM podem ganhar campo, e uma
        // ferramenta de leitura não deve quebrar por causa de um nome de propriedade.
        private static string Describe(object f)
        {
            try { dynamic d = f; return $"{System.IO.Path.GetFileName((string)d.Path)}  —  {d.CurveCount} curva(s)"; }
            catch { return f == null ? "(nulo)" : f.ToString(); }
        }

        private static string DescribeRead(object read)
        {
            try { dynamic d = read; return $"{d.Curves.Count} curva(s) de construção."; }
            catch { return "(não descrito)"; }
        }

        private string TailLog(string argsJson)
        {
            int want = ReadInt(argsJson, "linhas", 200, 1, 2000);
            string path = _logPath();
            if (string.IsNullOrEmpty(path))
                return "O add-in não abriu arquivo de log nesta sessão (a gravação em arquivo é best-effort).";
            if (!System.IO.File.Exists(path))
                return $"O log ainda não existe em disco: {path}";

            var tail = new LinkedList<string>();
            try
            {
                // Abre com ReadWrite compartilhado: o FileLogSink está com o arquivo ABERTO
                // para escrita, e sem ShareWrite isto daria IOException a cada chamada.
                using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open,
                           System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                using (var sr = new System.IO.StreamReader(fs))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        tail.AddLast(line);
                        if (tail.Count > want) tail.RemoveFirst();
                    }
                }
            }
            catch (Exception ex) { return $"Não foi possível ler o log ({path}): {ex.GetBaseException().Message}"; }

            var sb = new StringBuilder();
            sb.AppendLine($"Últimas {tail.Count} linha(s) de {path}:");
            sb.AppendLine();
            foreach (string l in tail) sb.AppendLine(l);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ utilidades

        private static string Join(List<string> captured)
        {
            lock (captured)
            {
                if (captured.Count == 0) return "(o log desta chamada saiu vazio)";
                var sb = new StringBuilder();
                foreach (string l in captured) sb.AppendLine(l);
                return sb.ToString();
            }
        }

        /// <summary>Lê um inteiro do JSON de argumentos, com limites. Argumento ausente,
        /// nulo ou fora de faixa cai no padrão em vez de virar erro.</summary>
        private static int ReadInt(string argsJson, string name, int fallback, int min, int max)
        {
            if (string.IsNullOrWhiteSpace(argsJson)) return fallback;
            try
            {
                using (JsonDocument d = JsonDocument.Parse(argsJson))
                {
                    JsonElement el;
                    if (!d.RootElement.TryGetProperty(name, out el)) return fallback;
                    int v;
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out v))
                        return v < min ? min : v > max ? max : v;
                    // Um agente às vezes manda número como string; aceitar é mais útil que recusar.
                    if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out v))
                        return v < min ? min : v > max ? max : v;
                }
            }
            catch { }
            return fallback;
        }

        private static string ComTypeName(object com)
        {
            string t = ComDiagnostics.TypeNameOf(com);
            if (!string.IsNullOrEmpty(t)) return t;
            // Late-bound sem type info: GetType().Name dá "__ComObject", então avisa em vez de mentir.
            try { return com.GetType().Name; } catch { return "?"; }
        }

        private static string Str(Func<string> read, string fallback)
        {
            try { string s = read(); return string.IsNullOrEmpty(s) ? fallback : s; }
            catch { return fallback; }
        }

        private static string F(double mm) => mm.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
