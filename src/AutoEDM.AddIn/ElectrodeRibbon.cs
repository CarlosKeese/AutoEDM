using System;
using System.Windows.Forms;
using SolidEdgeCommunity.AddIn;
using AutoEDM.AddIn.UI;
using AutoEDM.Com;
using AutoEDM.Config;
using AutoEDM.Diagnostics;
using AutoEDM.Electrode;
using AutoEDM.Import;
using AutoEDM.Interaction;
using AutoEDM.Mcp;
using AutoEDM.Model;
using AutoEDM.Mold;
using AutoEDM.Reporting;
using AutoEDM.Revisions;
using AutoEDM.Reverse;
using AutoEDM.Sealing;
using AutoEDM.Wedm;

namespace AutoEDM.AddIn
{
    /// <summary>
    /// Ribbon "AutoEDM". Carrega o layout de Ribbon.xml (recurso embutido) e trata os
    /// cliques por CommandId (= id do XML). Cada comando é uma casca fina sobre um
    /// método do núcleo AutoEDM.Core, rodando in-process na montagem ATIVA.
    /// </summary>
    public class ElectrodeRibbon : Ribbon
    {
        private const int CmdCriarEletrodos = 1; // Criar eletrodos + base
        private const int CmdCoordenadas = 2;    // Coordenadas: janela com os eletrodos SELECIONADOS (posição + GAP/Ra)
        private const int CmdAnalisarZ = 3;      // Analisar eletrodos por Z
        private const int CmdSpecSheet = 4;      // Ficha (spec-sheet)
        private const int CmdCriarBase = 5;       // Criar Base (ambiente de PEÇA)
        private const int CmdUnirSuperficies = 7;   // Engrossar a queima e unir ao bloco (ISOLADO)
        private const int CmdCriarEletrodoManual = 10; // Criar 1 eletrodo a partir da seleção manual de faces
        private const int CmdAplicarGap = 11;       // GAP + cor + nome no corpo já unido (ambiente de PEÇA)
        private const int CmdDuplicarEletrodo = 12; // Duplicar eletrodo(s) selecionado(s) p/ o próximo Ra da tabela
        private const int CmdAlojamentoORing = 14;  // Alojamento de anel O'ring (janela modeless)
        private const int CmdListaCorte = 16;       // Lista de corte: perfil do estoque + medida na serra dos eletrodos SELECIONADOS
        private const int CmdExportarPerfisWedm = 17; // WEDM: curvas de construção → um .igs por altura Z (PEÇA síncrona)
        private const int CmdCurvasDasSuperficies = 18; // WEDM: curvas nas extremidades paralelas a XY das superfícies (PEÇA síncrona)
        private const int CmdMcpLigar = 19;         // MCP: sobe a ponte (named pipe) para o Claude Code alcançar a SE
        private const int CmdMcpDesligar = 20;      // MCP: derruba a ponte
        private const int CmdMcpStatus = 21;        // MCP: em que pé está a ponte (modo, pedidos atendidos)
        private const int CmdMcpLiberarEscrita = 22; // MCP: permite as ferramentas que ESCREVEM (só o usuário liga)
        private const int CmdMcpSomenteLeitura = 23; // MCP: volta a ponte para somente-leitura
        private const int CmdListaModificacoes = 25; // Folha de revisões: peças com grupo "Rev.N" na árvore ordenada
        private const int CmdNovaPeca = 26;         // MOLDE: peça vazia codificada (.100/.200/.300) na origem das faces escolhidas
        private const int CmdRefrigeracao = 27;     // MOLDE: canais de refrigeração a partir das linhas do esboço 3D (PEÇA ordenada)
        private const int CmdMalhaParaSolido = 28;  // ENG. REVERSA: malha → sólido pela rota prismática (cria PEÇA NOVA) — era 26 até a fusão com o grupo Molde
        private const int CmdLimparImportacao = 29; // IMPORTAÇÃO: peças geometricamente iguais -> uma cópia só, e relações óbvias
        private const int CmdDesenho2D = 30;        // DESENHO: .dft novo — torno (peça torneada, pelas cores) ou chaparia (chapa dobrada)
        private const int CmdOrdenarPathFinder = 31; // MOLDE: ocorrências do 1º nível em sequência pelo código (15335.100, .101…)
        private const int CmdDesenhoProcesso = 32;   // DESENHO: cópia da peça sobre a original numa montagem nova em 02 - PROCESSO
        private const int CmdEletrodoInterpolacao = 33; // Eletrodo redondo: perfil da superfície revolvido em Z, Ø informado
        private const int CmdPortaMolde = 34;        // MOLDE: porta-molde Polimold pelas peças da montagem, guiado por variáveis
        // ids 6, 8, 9, 13, 15 e 24 (Inspecionar, gravador, sondas de rosca, inter-part e malha) foram
        // aposentados em 2026-11-09: viraram ferramentas MCP (se_inspecionar_selecao, se_gravador_*, se_sonda_*).
        private const int CmdAlivioExtratores = 35;  // MOLDE: alívio nos furos de extrator que abrem na face clicada (PEÇA ordenada)
        private const int CmdDxfCnc = 36;            // DESENHO: DXF de corte por processo (CNC, laser, plasma, oxicorte)
        private const int CmdProgramaCut20 = 37;     // WEDM: peça de corte CUTnn → programa ISO da CUT 20 (só lê o modelo)
        private const int CmdSimularPrograma = 38;   // WEDM: janela de simulação de um ISO da CUT 20 (não toca no CAD)
        private const int CmdNovoPlanoEdm = 39;      // ELETRODOS: peça numa montagem nova em 02 - PROCESSO\<código>\<código>_EDM
        private const int CmdFecharAlojamento = 40;  // DESENHO: fecha alojamentos passantes mantendo o chanfro + furo do fio (PEÇA ordenada)

        public ElectrodeRibbon() : base()
        {
            LoadXml(System.Reflection.Assembly.GetExecutingAssembly(), "AutoEDM.AddIn.Ribbon.xml");
            StartStateWatch();
        }

        public override void OnControlClick(RibbonControl control)
        {
            // Rede de segurança: o relógio de estado (StartStateWatch) já deixa o botão
            // cinza no ambiente errado, mas se a SE clicar assim mesmo (estado velho, ribbon
            // ainda não repintada), o comando explica em vez de estragar a peça.
            if (!AllowedHere(control.CommandId, explain: true)) return;

            switch (control.CommandId)
            {
                case CmdCriarEletrodos: CriarEletrodos(); break;
                case CmdCriarEletrodoManual: CriarEletrodoManual(); break;
                case CmdEletrodoInterpolacao: EletrodoInterpolacao(); break;
                case CmdNovaPeca: NovaPeca(); break;
                case CmdRefrigeracao: Refrigeracao(); break;
                case CmdCoordenadas: AbrirCoordenadas(); break;
                case CmdListaCorte: AbrirListaCorte(); break;
                case CmdListaModificacoes: AbrirListaModificacoes(); break;
                case CmdExportarPerfisWedm: ExportarPerfisWedm(); break;
                case CmdProgramaCut20: ProgramaCut20(); break;
                case CmdSimularPrograma: SimularPrograma(); break;
                case CmdCurvasDasSuperficies: CurvasDasSuperficies(); break;
                case CmdAnalisarZ: AnalisarZ(); break;
                case CmdSpecSheet: GerarSpecSheet(); break;
                case CmdCriarBase: CriarBase(); break;
                case CmdUnirSuperficies: UnirSuperficies(); break;
                case CmdAplicarGap: AplicarGap(); break;
                case CmdDuplicarEletrodo: DuplicarEletrodo(); break;
                case CmdAlojamentoORing: AlojamentoORing(); break;
                case CmdMcpLigar: McpLigar(); break;
                case CmdMcpDesligar: McpDesligar(); break;
                case CmdMcpStatus: McpStatus(); break;
                case CmdMcpLiberarEscrita: McpDefinirModo(BridgeMode.Write); break;
                case CmdMcpSomenteLeitura: McpDefinirModo(BridgeMode.ReadOnly); break;
                case CmdMalhaParaSolido: MalhaParaSolido(); break;
                case CmdLimparImportacao: LimparImportacao(); break;
                case CmdDesenho2D: Desenho2D(); break;
                case CmdOrdenarPathFinder: OrdenarPathFinder(); break;
                case CmdDesenhoProcesso: DesenhoProcesso(); break;
                case CmdPortaMolde: PortaMolde(); break;
                case CmdAlivioExtratores: AlivioExtratores(); break;
                case CmdDxfCnc: DxfCnc(); break;
                case CmdNovoPlanoEdm: NovoPlanoEdm(); break;
                case CmdFecharAlojamento: FecharAlojamento(); break;
            }
        }

        // -------------------------------------------------------------- comandos

        /// <summary>
        /// LIMPAR IMPORTAÇÃO. Um projeto vindo de outro CAD traz cada posição da mesma peça como
        /// um ARQUIVO diferente: 48 pinos iguais chegam como 48 arquivos. Este botão acha as
        /// peças geometricamente iguais, faz todas as posições apontarem para UMA cópia e, se
        /// pedido, cria as relações de montagem óbvias — sem mover nada de lugar.
        ///
        /// SÃO DUAS CONFERÊNCIAS, e de propósito. A varredura das repetidas é só leitura e vira
        /// a primeira janela; as relações só podem ser deduzidas DEPOIS da unificação (ela troca
        /// as ocorrências), então elas têm a sua própria janela. Cada confirmação trata de uma
        /// coisa só — misturar as duas obrigaria o usuário a aprovar no escuro a metade que
        /// ainda não foi calculada.
        /// </summary>
        private void LimparImportacao()
        {
            Run(CmdLimparImportacao, (connector, doc, p) =>
            {
                const string title = "AutoEDM — Limpar importação";

                ImportCleanupChoice choice = PickImportCleanup(title);
                if (choice == null) return;

                // --- fase 1: peças repetidas (varredura só leitura, depois a troca)
                UnifyResult applied = null;
                if (choice.Unify)
                {
                    UnifyScan scan = AssemblyUnifier.Scan((object)doc, choice.ToleranceMm, choice.AllowMirror);
                    if (!scan.Ok)
                    {
                        MessageBox.Show("A varredura não concluiu: " + scan.Error, title,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    Log.Info(scan.Summary());
                    if (scan.Groups.Count == 0 || scan.OccurrencesToReplace == 0)
                    {
                        MessageBox.Show(scan.Summary() + "\nNada foi alterado.", title,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        if (!choice.Relations) return;
                    }
                    else
                    {
                        string ask = scan.Summary() +
                            "\nCada ocorrência das peças dispensadas será trocada por uma ocorrência da " +
                            "peça-mestra, NA MESMA POSIÇÃO — a posição é lida de volta e conferida depois de " +
                            "escrita, e a troca é desfeita se não bater.\n\n" +
                            "Nenhum arquivo é apagado do disco e a montagem NÃO é salva automaticamente.\n\n" +
                            "No modelo: VERDE = peça-mestra (fica), LARANJA = ocorrências que serão trocadas.\n\n" +
                            "Aplicar?";
                        bool go;
                        using (var hl = new OccurrenceHighlight((object)doc, "Limpar importação"))
                        {
                            var masters = new System.Collections.Generic.List<object>();
                            var replaced = new System.Collections.Generic.List<object>();
                            foreach (DuplicateGroup g in scan.Groups)
                            {
                                foreach (ImportedOccurrence o in g.Master.Occurrences) masters.Add(o.Com);
                                foreach (GroupMember m in g.Members)
                                    foreach (ImportedOccurrence o in m.Part.Occurrences) replaced.Add(o.Com);
                            }
                            hl.Add(masters, OccurrenceHighlight.Green);
                            hl.Add(replaced, OccurrenceHighlight.Orange);
                            go = ShowReport(title + " — peças repetidas", ask, "Aplicar");
                        }
                        if (!go) return;

                        applied = AssemblyUnifier.Apply((object)doc, scan, choice.ToleranceMm);
                        Log.Info(applied.Summary());
                        if (applied.OrphanedFiles.Count > 0)
                            foreach (string f in applied.OrphanedFiles) Log.Info("[IMPORT] órfão: " + f);

                        if (!choice.Relations)
                        {
                            MessageBox.Show(applied.Summary() + "\nConfira a montagem e SALVE se estiver certo.",
                                title, MessageBoxButtons.OK,
                                applied.Failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                            return;
                        }
                    }
                }

                // --- fase 2: relações óbvias (sobre a montagem JÁ unificada)
                RelationResult proposed = RelationInferrer.Run((object)doc, dryRun: true, choice.MaxRelations);
                string plan = string.Join(Environment.NewLine, proposed.Messages.ToArray());
                if (proposed.Outcomes.Count == 0)
                {
                    string none = (applied != null ? applied.Summary() + Environment.NewLine : "") +
                        "Nenhuma relação óbvia encontrada: o AutoEDM só propõe o que a posição ATUAL já " +
                        "satisfaz, e apenas em faces e eixos paralelos a X, Y ou Z da montagem.";
                    MessageBox.Show(none, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                string askRel =
                    (applied != null ? applied.Summary() + Environment.NewLine : "") + plan +
                    Environment.NewLine +
                    "Como isto é feito: a peça MAIOR fica de referência (segue aterrada) e cada outra é " +
                    "DESATERRADA para que a relação de fato a governe — relação entre duas peças aterradas " +
                    "o Solid Edge aceita e não cumpre.\n\n" +
                    "Cada relação é criada, MEDIDA e desfeita se mover a peça: a posição importada é a " +
                    "verdade, então relação que move é relação errada. O sinalizador de alinhamento das " +
                    "normais é decidido assim, medindo os dois valores, em vez de presumido.\n\n" +
                    "Criar as relações?";
                if (!ShowReport(title + " — relações de montagem", askRel, "Criar relações")) return;

                RelationResult made = RelationInferrer.Run((object)doc, dryRun: false, choice.MaxRelations);
                string text = (applied != null ? applied.Summary() + Environment.NewLine : "") + made.Summary() +
                              Environment.NewLine + "O detalhe de cada relação está no log.";
                Log.Info(text);
                MessageBox.Show(text + Environment.NewLine + "Confira a montagem e SALVE se estiver certo.",
                    title, MessageBoxButtons.OK,
                    made.Refused > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>O que o usuário escolheu na janela de opções da limpeza de importação.</summary>
        private sealed class ImportCleanupChoice
        {
            public bool Unify = true;
            public bool Relations;
            public bool AllowMirror;
            public double ToleranceMm = AssemblyUnifier.DefaultToleranceMm;
            public int MaxRelations = 3;
        }

        private static ImportCleanupChoice PickImportCleanup(string title)
        {
            using (var form = new Form())
            using (var head = new Label())
            using (var unify = new CheckBox())
            using (var mirror = new CheckBox())
            using (var relations = new CheckBox())
            using (var tolLabel = new Label())
            using (var tol = new TextBox())
            using (var maxLabel = new Label())
            using (var max = new NumericUpDown())
            using (var note = new Label())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = form.MaximizeBox = false;
                form.ClientSize = new System.Drawing.Size(560, 330);

                head.Text = "Projeto importado de outro CAD traz cada posição da mesma peça como um arquivo " +
                            "separado. Esta limpeza faz todas as posições apontarem para uma cópia só, sem " +
                            "mudar nada de lugar.";
                head.SetBounds(12, 10, 536, 48);

                unify.Text = "Unificar as peças geometricamente iguais (mantém 1 arquivo por peça)";
                unify.Checked = true;
                unify.SetBounds(12, 64, 536, 22);

                // A caixa de "tratar espelhada como igual" SAIU (2026-10-18). Ela prometia algo
                // que não se faz por este caminho: o encaixe espelhado tem matriz de
                // determinante -1, que não é posicionamento rígido, e PutMatrix não coloca peça
                // assim. Pior, era um convite a unificar mão esquerda com mão direita. Peça
                // espelhada agora é sempre REPORTADA e nunca unificada.
                mirror.Text = "";
                mirror.Visible = false;
                mirror.SetBounds(30, 90, 0, 0);
                note.Text = "Peça ESPELHADA (mão esquerda e mão direita) tem volume, área e topologia idênticos e " +
                            "parece igual na tela, mas nenhum movimento rígido leva uma na outra. O AutoEDM as " +
                            "identifica no relatório e NUNCA as unifica — trocar uma pela outra é refugo.";
                note.SetBounds(30, 90, 518, 48);
                note.ForeColor = System.Drawing.SystemColors.GrayText;

                tolLabel.Text = "Tolerância de \"mesma geometria\" (mm):";
                tolLabel.SetBounds(30, 146, 240, 22);
                tol.SetBounds(274, 144, 70, 24);
                tol.Text = AssemblyUnifier.DefaultToleranceMm.ToString("0.###",
                    System.Globalization.CultureInfo.CurrentCulture);

                relations.Text = "Criar as relações de montagem óbvias (contato de faces e eixo de pino/furo)";
                relations.SetBounds(12, 198, 536, 22);

                maxLabel.Text = "No máximo, relações por peça:";
                maxLabel.SetBounds(30, 226, 200, 22);
                max.SetBounds(234, 224, 60, 24);
                max.Minimum = 1; max.Maximum = 6; max.Value = 3;
                maxLabel.Enabled = max.Enabled = false;
                relations.CheckedChanged += (s, e) => maxLabel.Enabled = max.Enabled = relations.Checked;
                unify.CheckedChanged += (s, e) => note.Enabled = tol.Enabled = tolLabel.Enabled = unify.Checked;

                ok.Text = "Continuar"; ok.DialogResult = DialogResult.OK; ok.SetBounds(378, 292, 85, 26);
                cancel.Text = "Cancelar"; cancel.DialogResult = DialogResult.Cancel; cancel.SetBounds(469, 292, 79, 26);

                form.Controls.AddRange(new Control[]
                    { head, unify, mirror, note, tolLabel, tol, relations, maxLabel, max, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                if (form.ShowDialog() != DialogResult.OK) return null;
                if (!unify.Checked && !relations.Checked)
                {
                    MessageBox.Show("Marque pelo menos uma das duas etapas.", title,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return null;
                }

                double t;
                if (!double.TryParse(tol.Text.Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.CurrentCulture, out t) || t <= 0 || t > 1.0)
                {
                    MessageBox.Show("A tolerância tem de ser um número entre 0 e 1 mm. " +
                                    "O padrão (0,01 mm) cobre o arredondamento de tradutor de STEP sem " +
                                    "confundir duas peças de medidas vizinhas.",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return null;
                }

                return new ImportCleanupChoice
                {
                    Unify = unify.Checked,
                    Relations = relations.Checked,
                    AllowMirror = false,   // ver a nota acima: espelho é reportado, nunca unificado
                    ToleranceMm = t,
                    MaxRelations = (int)max.Value
                };
            }
        }

        /// <summary>
        /// Mostra um relatório longo em caixa rolável, com um botão que confirma e outro que
        /// desiste. Um <c>MessageBox</c> não serve aqui: o plano de unificação tem uma linha por
        /// peça repetida e passa fácil da altura da tela, e um texto cortado faz o usuário
        /// aprovar o que não leu.
        /// </summary>
        private static bool ShowReport(string title, string text, string applyCaption)
        {
            using (var form = new Form())
            using (var box = new TextBox())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                form.Text = title;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new System.Drawing.Size(700, 520);
                form.MinimumSize = new System.Drawing.Size(500, 320);

                box.Multiline = true;
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Vertical;
                box.WordWrap = true;
                box.Font = new System.Drawing.Font("Consolas", 9f);
                box.Text = text.Replace("\n", Environment.NewLine);
                box.SetBounds(12, 12, 676, 456);
                box.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                box.Select(0, 0);

                ok.Text = applyCaption;
                ok.DialogResult = DialogResult.OK;
                ok.SetBounds(480, 480, 120, 28);
                ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

                cancel.Text = "Cancelar";
                cancel.DialogResult = DialogResult.Cancel;
                cancel.SetBounds(608, 480, 80, 28);
                cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

                form.Controls.AddRange(new Control[] { box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog() == DialogResult.OK;
            }
        }

        /// <summary>Analisa (NÃO-destrutivo) e propõe os eletrodos por nível de Z.</summary>
        private void AnalisarZ()
        {
            Run(CmdAnalisarZ, (connector, doc, p) =>
            {
                Selection.ZAnalysisResult res = NewBuilder(connector).AnalyzeElectrodesByZ(doc, p);

                // A usinabilidade só aparece quando reprovou alguma coisa: silêncio aqui é
                // resultado bom, e um bloco fixo dizendo "nada encontrado" a cada clique treina o
                // usuário a fechar a janela sem ler.
                string machinability = res.DescribeMachinability();
                MessageBox.Show(
                    $"{res.Electrodes.Count} eletrodo(s) proposto(s), por nível de Z.\n" +
                    $"({res.FlatFaces} piso / {res.SteepFaces} parede)\n" +
                    (machinability.Length > 0 ? "\n" + machinability + "\n" : "") +
                    "\nVeja as posições no log.",
                    "AutoEDM — Analisar eletrodos", MessageBoxButtons.OK,
                    res.HasEdmOnlyGeometry ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// "Criar eletrodos" inteligente (regras do Carlos de 2026-11-10; docs/PLANO_CRIAR_ELETRODOS.md): em PEÇA
        /// cria a montagem _EDM; mostra o PLANO (queima achada, regiões, eletrodos, barra de cada um) e, com o
        /// sim do usuário, constrói cada eletrodo como sólido com base. A montagem não é salva.
        /// </summary>
        private void CriarEletrodos()
        {
            Run(CmdCriarEletrodos, (connector, doc, p) =>
            {
                var builder = NewBuilder(connector);
                var options = new SmartElectrodeOptions();
                // T9: com faces selecionadas, UM eletrodo só com elas. A seleção é lida AGORA: o plano abre a _EDM e ela some.
                var selNotes = new System.Collections.Generic.List<string>();
                options.Selection = ElectrodeBuilder.ReadSelectionForSmart(doc, selNotes);
                int selected = options.Selection.Count;

                SmartElectrodeReport plan = builder.CreateSmart(doc, p, options, build: false);
                if (plan.Failure != null || plan.Electrodes.Count == 0)
                {
                    MessageBox.Show(plan.Describe() + Environment.NewLine + Environment.NewLine + "Nada foi criado.",
                        "AutoEDM — Criar eletrodos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var confirm = MessageBox.Show(
                    (selected > 0 ? $"1 eletrodo com {selected} face(s) selecionada(s)." + Environment.NewLine + Environment.NewLine : "") +
                    plan.Describe() + Environment.NewLine + Environment.NewLine +
                    "Cada eletrodo nasce como SÓLIDO (negativo da peça dentro da pegada) com faixa de medição, bloco e " +
                    "fixação, na subpasta 'Eletrodos'. A montagem NÃO será salva automaticamente." +
                    Environment.NewLine + Environment.NewLine + "Criar os eletrodos?",
                    "AutoEDM — Conferir antes de criar", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) { Log.Info("Criação cancelada pelo usuário (conferência)."); return; }

                // O plano pode ter criado e ativado a montagem de erosão: a construção roda nela.
                dynamic target = plan.Assembly ?? (object)doc;
                SmartElectrodeReport done = builder.CreateSmart(target, p, options, build: true);
                MessageBox.Show(done.Describe(), "AutoEDM — Criar eletrodos", MessageBoxButtons.OK,
                    done.Built.Exists(x => !x.Ok) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// Versão MANUAL do "Criar eletrodos" (Carlos): em vez da detecção automática por
        /// cor/nível de Z, o usuário escolhe à mão a(s) FACE(s) do fundo do bolsão. Desde
        /// 2026-09-24 o botão não exige mais a pré-seleção: abre uma janela MODELESS que assume
        /// o mouse da SE e recebe as faces clique a clique (<see cref="ManualElectrodeForm"/>);
        /// o que já estava selecionado entra na lista. Cada "Criar eletrodo" cria e posiciona
        /// UMA peça VAZIA no centro XY + Z mais fundo das faces — mesmo pipeline do automático
        /// — e a janela segue aberta para o próximo. ESCREVE na montagem (não salva).
        /// </summary>
        private void CriarEletrodoManual()
        {
            OpenFacePick(CmdCriarEletrodoManual, "CRIAR ELETRODO (MANUAL)", appObj => new FacePickSpec
            {
                Title = "AutoEDM — Criar eletrodo (manual)",
                Instructions = "Clique direto no modelo, na(s) FACE(s) do fundo do bolsão a erodir — uma por clique. " +
                               "Clicar de novo numa face já escolhida a retira. O eletrodo nasce no centro XY e no Z " +
                               "mais fundo das faces escolhidas.",
                CreateCaption = "Criar eletrodo",
                LogTag = "Criar eletrodo manual",
                NextHint = "Pronto para o próximo: clique nas faces dele.",
                MultiOwnerNote = "o centro sai de todas, a orientação da 1ª.",
                // `object`, não `dynamic`: com argumento dynamic a chamada inteira vira dinâmica
                // (a regra do "Duplicar eletrodo"), e aqui o tipo de retorno importa.
                Create = (doc, faces) =>
                {
                    ManualElectrodeResult r = NewBuilder(SolidEdgeConnector.Attach(appObj)).CreateElectrodeFromFaces(doc, LoadParams(), faces);
                    return new FacePickResult { Created = r.Created, Message = r.Message };
                },
            });
        }

        /// <summary>
        /// Eletrodo de INTERPOLAÇÃO (Carlos, 2026-10-22): eletrodo redondo que gira no próprio eixo e
        /// percorre o perímetro da peça para erodir um rebaixo. Mesma janela de seleção do eletrodo
        /// manual, com o campo do Ø final. O perfil sai da seção da superfície pelo plano vertical da
        /// normal da face e é revolvido em torno de Z, com a origem no eixo e na menor altura
        /// (<see cref="ElectrodeBuilder.CreateInterpolationElectrode"/>). ESCREVE na montagem (não salva).
        /// </summary>
        private void EletrodoInterpolacao()
        {
            OpenFacePick(CmdEletrodoInterpolacao, "ELETRODO DE INTERPOLAÇÃO", appObj =>
            {
                var panel = new InterpolationOptionsPanel();
                return new FacePickSpec
                {
                    Title = "AutoEDM — Eletrodo de interpolação",
                    Instructions = "Clique direto no modelo nas FACES da região negativa (rebaixo) — uma por clique; clicar " +
                                   "de novo tira. O perfil é cortado no plano vertical da normal da face e revolvido em " +
                                   "torno de Z; a origem fica no eixo, na menor altura das faces.",
                    CreateCaption = "Criar eletrodo",
                    LogTag = "Eletrodo de interpolação",
                    NextHint = "Pronto para o próximo: clique nas faces dele.",
                    MultiOwnerNote = "a seção corta todas; o plano sai da face mais próxima da vertical.",
                    Options = panel,
                    Create = (doc, faces) =>
                    {
                        ManualElectrodeResult r = NewBuilder(SolidEdgeConnector.Attach(appObj))
                            .CreateInterpolationElectrode(doc, LoadParams(), faces, panel.DiameterMm);
                        return new FacePickResult { Created = r.Created, Message = r.Message };
                    },
                };
            });
        }

        /// <summary>
        /// Botão "Nova peça" do grupo Molde (Carlos, 2026-09-24): mesma janela de seleção do eletrodo
        /// manual, com o painel da peça do molde — parte (série .100/.200/.300 do código), eixo da
        /// altura e origem no ponto mais baixo/alto. Cria a peça vazia com o próximo número livre e a
        /// posiciona com a ORIENTAÇÃO DA MONTAGEM (<see cref="NewPartBuilder"/>). Não salva a montagem.
        /// </summary>
        private void NovaPeca()
        {
            OpenFacePick(CmdNovaPeca, "NOVA PEÇA (MOLDE)", appObj =>
            {
                dynamic app = appObj;
                string asmPath = null;
                try { asmPath = (string)app.ActiveDocument.FullName; } catch { }
                var panel = new NewPartOptionsPanel(() => { try { return (object)app.ActiveDocument; } catch { return null; } }, asmPath);
                return new FacePickSpec
                {
                    Title = "AutoEDM — Nova peça (molde)",
                    Instructions = "Clique direto no modelo nas FACES de referência da peça nova — uma por clique; clicar de " +
                                   "novo tira. A origem fica no centro delas e, no eixo da altura, no ponto mais baixo ou " +
                                   "mais alto; os eixos da peça são os da montagem.",
                    CreateCaption = "Criar peça",
                    LogTag = "Nova peça",
                    NextHint = "Pronto para a próxima: clique nas faces dela.",
                    MultiOwnerNote = "a origem sai do conjunto delas.",
                    Options = panel,
                    Create = (doc, faces) =>
                    {
                        NewPartResult r = NewPartBuilder.Create(appObj, doc, faces, panel.Options);
                        panel.RefreshName();          // o número andou
                        return new FacePickResult { Created = r.Created, Message = r.Message };
                    },
                };
            });
        }

        /// <summary>
        /// Botão "Refrigeração" do grupo Molde (Carlos, 2026-09-24): na PEÇA ordenada, as linhas do
        /// esboço 3D viram furos de canal (ponta de broca e sobrefuro nos cruzamentos) e as pontas
        /// livres recebem cega/passante/engate/tampão. Janela modeless única, como o O'ring.
        /// </summary>
        private static CoolingChannelForm _coolingForm;

        private void Refrigeracao()
        {
            if (!AllowedHere(CmdRefrigeracao, explain: true)) return;
            dynamic app = AddInSession.App;
            if (app == null) { MessageBox.Show("Add-in não inicializado.", "AutoEDM"); return; }
            try
            {
                if (_coolingForm != null && !_coolingForm.IsDisposed) { _coolingForm.BringToFront(); _coolingForm.Activate(); return; }
                if (_pickForm != null && !_pickForm.IsDisposed) _pickForm.Close();   // uma janela com o mouse da SE por vez
                Log.Info("===== REFRIGERAÇÃO — janela aberta =====");
                _coolingForm = new CoolingChannelForm((object)app);
                _coolingForm.FormClosed += (s, e) => { _coolingForm = null; Log.Info("===== FIM (REFRIGERAÇÃO) ====="); };
                _coolingForm.Show();
            }
            catch (Exception ex) { Fail("abrir a refrigeração", ex); }
        }

        /// <summary>
        /// Botão "Alívio de extratores" do grupo Molde (Carlos, 2026-11-09): na PEÇA ordenada, clica-se
        /// na face de trás da placa; os furos que abrem nela (menos roscados, com rebaixo, chanfro,
        /// cegos) ganham alívio, deixando a guia do extrator na outra ponta. Janela modeless única.
        /// </summary>
        private static EjectorReliefForm _ejectorForm;

        private void AlivioExtratores()
        {
            if (!AllowedHere(CmdAlivioExtratores, explain: true)) return;
            dynamic app = AddInSession.App;
            if (app == null) { MessageBox.Show("Add-in não inicializado.", "AutoEDM"); return; }
            try
            {
                if (_ejectorForm != null && !_ejectorForm.IsDisposed) { _ejectorForm.BringToFront(); _ejectorForm.Activate(); return; }
                if (_pickForm != null && !_pickForm.IsDisposed) _pickForm.Close();   // uma janela com o mouse da SE por vez
                Log.Info("===== ALÍVIO DE EXTRATORES — janela aberta =====");
                _ejectorForm = new EjectorReliefForm((object)app);
                _ejectorForm.FormClosed += (s, e) => { _ejectorForm = null; Log.Info("===== FIM (ALÍVIO DE EXTRATORES) ====="); };
                _ejectorForm.Show();
            }
            catch (Exception ex) { Fail("abrir o alívio de extratores", ex); }
        }

        /// <summary>
        /// A janela de seleção de faces aberta agora (só UMA por vez: cada uma assume o mouse da SE,
        /// e duas brigariam pelo clique) e o comando dono dela.
        /// </summary>
        private static FacePickForm _pickForm;
        private static int _pickFormCommand;

        private void OpenFacePick(int commandId, string logTitle, Func<object, FacePickSpec> buildSpec)
        {
            if (!AllowedHere(commandId, explain: true)) return;
            dynamic app = AddInSession.App;
            if (app == null) { MessageBox.Show("Add-in não inicializado.", "AutoEDM"); return; }
            try
            {
                if (_pickForm != null && !_pickForm.IsDisposed)
                {
                    if (_pickFormCommand == commandId)
                    {
                        _pickForm.BringToFront();
                        _pickForm.Activate();
                        return;
                    }
                    _pickForm.Close();            // a outra janela devolve o mouse antes desta assumir
                }

                Log.Info($"===== {logTitle} — janela aberta =====");
                object appObj = app;
                var form = new FacePickForm(appObj, buildSpec(appObj));
                form.FormClosed += (s, e) =>
                {
                    if (ReferenceEquals(_pickForm, form)) _pickForm = null;
                    Log.Info($"===== FIM ({logTitle}) =====");
                };
                _pickForm = form;
                _pickFormCommand = commandId;
                form.Show();
            }
            catch (Exception ex) { Fail("abrir a janela de " + logTitle.ToLowerInvariant(), ex); }
        }

        /// <summary>
        /// Botão "Coordenadas" (ambiente de MONTAGEM, Carlos, 2026-08-04): SEM detecção
        /// automática por cor — o usuário SELECIONA na montagem os eletrodos de interesse
        /// (ocorrências) e clica. Abre uma janela com uma linha por eletrodo: a posição
        /// (mesma leitura de "Propriedades de Ocorrência" no SE) e o GAP/Ra gravados na
        /// peça (mesma fonte que "Duplicar eletrodo" usa). Somente leitura — não altera a
        /// montagem nem as peças.
        /// </summary>
        private void AbrirCoordenadas()
        {
            Run(CmdCoordenadas, (connector, doc, p) =>
            {
                var items = NewBuilder(connector).ListSelectedElectrodes(doc);
                if (items.Count == 0)
                {
                    MessageBox.Show(
                        "Nenhum eletrodo selecionado. Na montagem, selecione a(s) ocorrência(s) do(s) eletrodo(s) " +
                        "(clique na peça, não numa face) e clique em \"Coordenadas\" de novo.",
                        "AutoEDM — Coordenadas", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                using (var form = new ElectrodeListForm(items))
                {
                    form.ShowDialog();
                }
            });
        }

        /// <summary>
        /// Botão "Des. 2D" (Carlos, 2026-10-19; opções Torno / Chaparia em 2026-11-12): a janela pergunta
        /// que desenho criar, com a opção do tipo do documento já marcada (.par → torno, .psm → chaparia).
        /// Nos dois casos o desenho fica aberto e SEM salvar: o nome e a pasta são do Carlos, e nenhum .dft
        /// que já exista ao lado da peça corre o risco de ser sobrescrito.
        /// </summary>
        private void Desenho2D()
        {
            Run(CmdDesenho2D, (connector, doc, p) =>
            {
                int type = -1; try { type = (int)doc.Type; } catch { }
                string name = null; try { name = (string)doc.Name; } catch { }
                bool part = type == 1, sheetDoc = IsSheetMetalType(type);
                // .par com padrão plano também é chapa dobrada (o BASE.par do Carlos é assim)
                bool hasFlat = false;
                if (part) { try { hasFlat = (int)doc.FlatPatternModels.Count > 0; } catch { } }
                bool flat = (part || sheetDoc) && AutoEDM.Drawing.PlateDrawingBuilder.LooksFlat((object)doc);
                Drawing2DKind kind; int qty;
                using (var form = new Drawing2DKindForm(name, part, sheetDoc || hasFlat, flat))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    kind = form.Kind;
                    qty = form.Quantity;
                }
                if (kind == Drawing2DKind.SheetMetal) Desenho2DChaparia(doc, qty);
                else if (kind == Drawing2DKind.Plate) Desenho2DChapaPlana(doc, qty);
                else Desenho2DTorno(doc, kind == Drawing2DKind.TurningCenter
                    ? AutoEDM.Drawing.TurningMode.TurningCenter : AutoEDM.Drawing.TurningMode.Lathe);
            });
        }

        /// <summary>
        /// Des. 2D › Torno (2026-10-19; face zero em 2026-10-29): desenho automático da peça torneada, cotado
        /// pelas cores das faces (tabela da ferramentaria). A janela pede a face ZERO — as cotas de
        /// comprimento partem dela e ela fica virada para a direita, como no torno — e mostra o plano de
        /// cotas, que o Carlos confere antes de gastar o tempo de montar as vistas.
        /// </summary>
        /// <remarks>
        /// Modos (Carlos, 2026-12-08): Torno cota só o concêntrico ao eixo e ignora o resto; CDT (centro de
        /// torneamento, sem eixo Y) cota também chatos e furos axiais/radiais e, se a peça tem o que a máquina
        /// não faz, lista e pergunta antes de desenhar o resto.
        /// </remarks>
        private void Desenho2DTorno(dynamic doc, AutoEDM.Drawing.TurningMode mode)
        {
            bool cdt = mode == AutoEDM.Drawing.TurningMode.TurningCenter;
            string title = cdt ? "AutoEDM — Des. 2D (CDT)" : "AutoEDM — Des. 2D (Torno)";
            string partPath = null;
            try { partPath = (string)doc.FullName; } catch { }
            if (string.IsNullOrEmpty(partPath))
            {
                MessageBox.Show("Salve a peça primeiro — o desenho se liga ao arquivo .par.", title,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            AutoEDM.Drawing.TurnedProfile profile =
                AutoEDM.Drawing.TurnedProfileReader.Read((object)doc, new AutoEDM.Drawing.FinishCatalog(Config.BuildColorMap()), mode);
            if (!profile.IsTurned)
            {
                MessageBox.Show(
                    "Esta peça não é torneada — o Des. 2D precisa de faces de revolução em torno de um eixo." +
                    Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, System.Linq.Enumerable.Take(profile.Rejected, 8)),
                    title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (cdt && profile.OutOfLimits.Count > 0)
            {
                string list = string.Join(Environment.NewLine, System.Linq.Enumerable.Take(
                    AutoEDM.Drawing.TurnedPlanFormatter.Grouped(profile.OutOfLimits), 10));
                if (MessageBox.Show(
                        $"{profile.OutOfLimits.Count} face(s) fora dos limites do CDT (sem eixo Y):" + Environment.NewLine + list +
                        Environment.NewLine + Environment.NewLine +
                        "Desenhar o resto, com a nota \"DEMAIS DETALHES CONFORME 3D\"?",
                        title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }

            AutoEDM.Drawing.TurnedDimensionPlan plan = AutoEDM.Drawing.TurnedDimensionPlan.Build(profile);
            AutoEDM.Drawing.RevolvedFace zero;
            using (var form = new TurnedZeroFaceForm((object)doc, profile, plan))
            {
                if (form.ShowDialog() != DialogResult.OK) return;
                zero = form.Zero;
            }

            AutoEDM.Drawing.TurnedDrawingResult res = AutoEDM.Drawing.TurnedDrawingBuilder.Create(
                (object)AddInSession.App, (object)doc, profile, plan,
                new AutoEDM.Drawing.TurnedDrawingOptions { ZeroFaceId = zero?.Id });

            string undrawn = "";
            int skipped = profile.Ignored.Count + profile.OutOfLimits.Count + profile.FaceMilled.Count;
            if (skipped > 0)
                undrawn = $"Não cotado ({skipped} face(s) {(cdt ? "fresadas na face ou fora dos limites do CDT" : "fora do eixo")}): " +
                          "nota \"DEMAIS DETALHES CONFORME 3D\"." + Environment.NewLine;
            MessageBox.Show(res.Summary + undrawn + "O desenho está aberto e AINDA NÃO FOI SALVO.", title,
                MessageBoxButtons.OK, res.Failed.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        /// <summary>
        /// Des. 2D › Chaparia (dobra) (Carlos, 2026-11-12): planificada cotada com a posição das dobras,
        /// tabela de dobras, vistas dobradas e isométrica — <see cref="AutoEDM.Drawing.SheetMetalDrawingBuilder"/>.
        /// Sem padrão plano, ele é criado e a chapa fica alterada, sem salvar.
        /// </summary>
        private void Desenho2DChaparia(dynamic doc, int qty)
        {
            const string title = "AutoEDM — Des. 2D (Chaparia)";
            if (!SavedForDrawing(doc, title)) return;
            AutoEDM.Drawing.SheetMetalDrawingResult res = AutoEDM.Drawing.SheetMetalDrawingBuilder.Create(
                (object)AddInSession.App, (object)doc, new AutoEDM.Drawing.SheetMetalDrawingOptions { Quantity = qty });
            MessageBox.Show(res.Summary + (res.Ok ? Environment.NewLine + "O desenho está aberto e AINDA NÃO FOI SALVO." : ""), title,
                MessageBoxButtons.OK, res.Ok && res.Failed.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        /// <summary>
        /// Des. 2D › Chapa plana (Carlos, 2026-12-07): desenho de corte da chapa plana — recortes e furos cotados,
        /// espessura, isométrica e NOTAS com material, quantidade e arquivo de corte (<see cref="AutoEDM.Drawing.PlateDrawingBuilder"/>).
        /// </summary>
        private void Desenho2DChapaPlana(dynamic doc, int qty)
        {
            const string title = "AutoEDM — Des. 2D (Chapa plana)";
            if (!SavedForDrawing(doc, title)) return;
            AutoEDM.Drawing.PlateDrawingResult res = AutoEDM.Drawing.PlateDrawingBuilder.Create(
                (object)AddInSession.App, (object)doc, new AutoEDM.Drawing.PlateDrawingOptions { Quantity = qty });
            MessageBox.Show(res.Summary + (res.Ok ? Environment.NewLine + "O desenho está aberto e AINDA NÃO FOI SALVO." : ""), title,
                MessageBoxButtons.OK, res.Ok && res.Failed.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private static bool SavedForDrawing(dynamic doc, string title)
        {
            string path = null;
            try { path = (string)doc.FullName; } catch { }
            if (!string.IsNullOrEmpty(path)) return true;
            MessageBox.Show("Salve a peça primeiro — o desenho se liga ao arquivo.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        /// <summary>
        /// Botão "Desenho de processo" (Carlos, 2026-10-21; máquinas e vínculo em 2026-10-22): a peça
        /// ativa — ou a selecionada na montagem do molde — ganha, para cada máquina escolhida na janela
        /// (CDU e/ou CDT), uma peça &lt;peça&gt;_CDU / _CDT em &lt;molde&gt;\02 - PROCESSO\&lt;peça&gt;\ com
        /// Cópia de peça VINCULADA à original, e todas vão para &lt;peça&gt;_WP.asm na origem, que fica
        /// aberta. Montagem que já existe recebe só o que falta; nada é sobrescrito.
        /// </summary>
        private void DesenhoProcesso()
        {
            const string title = "AutoEDM — Desenho de processo";
            Run(CmdDesenhoProcesso, (connector, doc, p) =>
            {
                dynamic app = AddInSession.App;
                bool unsaved;
                string error;
                string source = AutoEDM.Mold.ProcessDrawingBuilder.ResolveSource((object)doc, out unsaved, out error);
                if (source == null) { MessageBox.Show(error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                if (!ResolveProcessRoot(title, source, out string processRoot)) return;

                AutoEDM.Mold.ProcessDrawingPlan plan;
                using (var form = new ProcessMachineForm(source, unsaved, m => AutoEDM.Mold.ProcessDrawingBuilder.Plan(source, m, processRoot)))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    plan = form.Plan;
                }
                if (plan.NothingToDo) { AutoEDM.Mold.ProcessDrawingBuilder.Open((object)app, plan.AssemblyPath); return; }

                if (!AutoEDM.Mold.ProcessDrawingBuilder.Build((object)app, plan, out error))
                    MessageBox.Show("O desenho de processo não foi concluído: " + error + Environment.NewLine + Environment.NewLine +
                                    "Log: " + AddInSession.LogPath, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// A pasta de processo do molde: a que existe acima da peça; sem ela, a que o usuário escolher na janela
        /// (sugerida ao lado da peça). False = cancelou. A pasta escolhida só nasce quando o comando gravar.
        /// </summary>
        private static bool ResolveProcessRoot(string title, string partPath, out string processRoot)
        {
            processRoot = AutoEDM.Mold.ProcessDrawingBuilder.FindProcessRoot(System.IO.Path.GetDirectoryName(partPath));
            if (processRoot != null) return true;
            processRoot = ProcessFolderDialog.Ask(title, partPath);
            if (processRoot != null) Log.Info($"{title}: pasta de processo escolhida — {processRoot}.");
            return processRoot != null;
        }

        /// <summary>
        /// Botão "Fechar alojamento" do grupo Desenho (Carlos, 2026-12-09): na peça de processo ORDENADA, cada
        /// alojamento passante de que uma parede foi selecionada é fechado mantendo o chanfro (espessura de 1 mm +
        /// excluir faces) e ganha o furo de passagem do fio com o Ø digitado. Casca fina sobre
        /// <see cref="AutoEDM.Mold.PocketClose.PocketCloseModeler"/>.
        /// </summary>
        private void FecharAlojamento()
        {
            const string title = "AutoEDM — Fechar alojamento";
            Run(CmdFecharAlojamento, (connector, doc, p) =>
            {
                dynamic app = AddInSession.App;
                var faces = new System.Collections.Generic.List<object>();
                foreach (AutoEDM.Selection.PickedFace f in ElectrodeBuilder.ReadSelectedFaces((object)doc, out int _)) faces.Add(f.Face);
                if (faces.Count == 0)
                {
                    MessageBox.Show("Selecione UMA parede de cada alojamento passante a fechar (a face lateral do encaixe, " +
                                    "não o chanfro nem o topo) e clique de novo.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var plans = AutoEDM.Mold.PocketClose.PocketCloseModeler.PlanSelected((object)doc, faces,
                    out System.Collections.Generic.List<string> problems);
                if (plans.Count == 0)
                {
                    MessageBox.Show("Nenhum alojamento a fechar:" + Environment.NewLine + "  " +
                                    string.Join(Environment.NewLine + "  ", problems), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                double? dia = WireHoleDialog.Ask(plans.Count);
                if (dia == null) return;

                var r = AutoEDM.Mold.PocketClose.PocketCloseModeler.Close((object)app, faces, dia.Value);
                MessageBox.Show(r.Summary(), title, MessageBoxButtons.OK,
                    r.Failed.Count > 0 || r.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// Botão "Novo plano EDM" do grupo Eletrodos (Carlos, 2026-12-08): a peça ativa (ou a selecionada na
        /// montagem do molde) entra numa montagem nova com o lado escolhido para cima, topo em Z = 0 e origem no
        /// centro do bloco, salva em 02 - PROCESSO\&lt;código&gt;\&lt;código&gt;_EDM com a subpasta Eletrodos.
        /// Montagem que já existe é só aberta.
        /// </summary>
        private void NovoPlanoEdm()
        {
            const string title = "AutoEDM — Novo plano EDM";
            Run(CmdNovoPlanoEdm, (connector, doc, p) =>
            {
                dynamic app = AddInSession.App;
                bool unsaved;
                string error;
                string source = AutoEDM.Mold.ProcessDrawingBuilder.ResolveSource((object)doc, out unsaved, out error);
                if (source == null) { MessageBox.Show(error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                if (!ResolveProcessRoot(title, source, out string processRoot)) return;
                AutoEDM.Mold.EdmPlan plan = AutoEDM.Mold.EdmPlanBuilder.Plan(source, processRoot);
                if (!plan.Ready) { MessageBox.Show(plan.Error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

                AutoEDM.Mold.EdmUp? fromSel = AutoEDM.Mold.EdmPlanBuilder.SuggestFromSelection((object)doc);
                AutoEDM.Mold.EdmUp up;
                using (var form = new EdmPlanForm(plan, unsaved, fromSel ?? AutoEDM.Mold.EdmUp.PlusZ, fromSel != null))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    up = form.Up;
                }
                var notes = new System.Collections.Generic.List<string>();
                if (!AutoEDM.Mold.EdmPlanBuilder.Build((object)app, plan, up, out error, notes))
                {
                    MessageBox.Show("O plano EDM não foi concluído: " + error + Environment.NewLine + Environment.NewLine +
                                    "Log: " + AddInSession.LogPath, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (notes.Count > 0 && !plan.AssemblyExists)
                    MessageBox.Show(string.Join(Environment.NewLine, notes), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Botão "Porta-molde" do grupo Molde (Carlos, 2026-10-23): lê as peças dispostas na montagem ativa,
        /// escolhe a série Polimold, as espessuras de P1/P2 e o curso, confere área, espessuras, curso, espaço de
        /// refrigeração e flexão da placa suporte, e mostra o plano antes. Cria a submontagem
        /// Porta Molde\Porta Molde.asm com uma peça ordenada por placa, guiada por variáveis — ou, se ela já
        /// existe, troca os valores nas mesmas peças e reempilha (<see cref="AutoEDM.Mold.MoldBase.MoldBaseBuilder"/>).
        /// Não salva a montagem ativa.
        /// </summary>
        private void PortaMolde()
        {
            const string title = "AutoEDM — Porta-molde";
            Run(CmdPortaMolde, (connector, doc, p) =>
            {
                dynamic app = AddInSession.App;
                string asmPath = null;
                try { asmPath = (string)doc.FullName; } catch { }
                MoldProjectSettings settings = MoldProjectSettings.Load(asmPath);
                AutoEDM.Mold.MoldBase.MoldBaseScan scan = AutoEDM.Mold.MoldBase.MoldBaseBuilder.Scan((object)doc, settings.HeightAxis);
                if (scan.Problem != null && scan.Existing == null)
                {
                    MessageBox.Show(scan.Problem, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                AutoEDM.Mold.MoldBase.MoldBaseOptions initial = AutoEDM.Mold.MoldBase.MoldBaseBuilder.InitialOptions(scan, settings.MoldBaseChoices);
                AutoEDM.Mold.MoldBase.MoldBasePlan plan;
                AutoEDM.Mold.MoldBase.MoldBaseOptions chosen;
                using (var form = new MoldBaseForm(scan, settings.HeightAxis, initial, o => AutoEDM.Mold.MoldBase.MoldBaseBuilder.Plan(scan, o), (object)doc))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    plan = form.Plan;
                    chosen = form.Options;
                }
                AutoEDM.Mold.MoldBase.MoldBaseBuilder.RememberItems(scan, chosen);
                settings.MoldBaseChoices = chosen;
                settings.Save(asmPath);

                AutoEDM.Mold.MoldBase.MoldBaseResult r = AutoEDM.Mold.MoldBase.MoldBaseBuilder.Apply((object)app, (object)doc, scan, plan);
                string text = r.Message;
                if (r.Warnings.Count > 0) text += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, r.Warnings);
                if (!r.Ok) text += Environment.NewLine + Environment.NewLine + "Log: " + AddInSession.LogPath;
                MessageBox.Show(text, title, MessageBoxButtons.OK, r.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Botão "Ordenar PathFinder" (ambiente de MONTAGEM, Carlos, 2026-10-19): as ocorrências do 1º
        /// nível em sequência pelo código do arquivo — 15335.100.par antes de 15335.101.par, e os
        /// números comparados pelo valor (15335.99 antes de 15335.100). Mostra a ordem nova antes,
        /// confere a árvore lida de volta depois e não salva a montagem.
        /// </summary>
        private void OrdenarPathFinder()
        {
            const string title = "AutoEDM — Ordenar PathFinder";
            Run(CmdOrdenarPathFinder, (connector, doc, p) =>
            {
                AutoEDM.Assembly.PathFinderSortResult plan = AutoEDM.Assembly.PathFinderSorter.Plan((object)doc);
                if (!plan.Ok || plan.AlreadySorted)
                {
                    MessageBox.Show(plan.Summary(), title, MessageBoxButtons.OK,
                        plan.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    return;
                }
                Log.Info(plan.Summary());
                string ask = plan.Summary() + Environment.NewLine +
                    "Ordem nova (→ = muda de lugar):" + Environment.NewLine + plan.Listing() + Environment.NewLine +
                    "Só a ORDEM da árvore muda — posição, relações e arquivos ficam como estão. " +
                    "Submontagens não são abertas. A montagem NÃO é salva.";
                if (!ShowReport(title, ask, "Ordenar")) return;

                AutoEDM.Assembly.PathFinderSortResult res = AutoEDM.Assembly.PathFinderSorter.Apply((object)doc);
                Log.Info(res.Summary());
                MessageBox.Show(res.Summary() + Environment.NewLine + "Confira o PathFinder e SALVE se estiver certo.", title,
                    MessageBoxButtons.OK, res.Ok && res.Failures.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Botão "Lista de corte" (ambiente de MONTAGEM, Carlos, 2026-09-14): mesma seleção do
        /// "Coordenadas", agrupada por ARQUIVO — posições na montagem, perfil de cobre do estoque
        /// (identificado pelas medidas da peça) e medida na serra com 5 mm de sobremetal. A janela
        /// copia a tabela formatada para impressão. Somente leitura.
        /// </summary>
        private void AbrirListaCorte()
        {
            Run(CmdListaCorte, (connector, doc, p) =>
            {
                ElectrodeBuilder builder = NewBuilder(connector);
                System.Collections.Generic.List<SawCutListItem> items = builder.ListSawCuts(doc);
                if (items.Count == 0)
                {
                    MessageBox.Show(
                        "Nenhum eletrodo selecionado. Na montagem, selecione a(s) ocorrência(s) do(s) eletrodo(s) " +
                        "(clique na peça, não numa face) e clique em \"Lista de corte\" de novo.",
                        "AutoEDM — Lista de corte", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string asmName = null;
                try { asmName = (string)doc.Name; } catch { }
                string asmFolder = null;
                try { asmFolder = System.IO.Path.GetDirectoryName((string)doc.FullName); } catch { }
                using (var form = new SawCutListForm(items, builder.BlankCatalog, asmName,
                           it => PartThumbnail.Render(it.PartDocument), asmFolder))
                {
                    form.ShowDialog();
                }
            });
        }

        /// <summary>
        /// Botão "Lista de modificações" (ambiente de MONTAGEM, Carlos, 2026-09-17/18): a folha de
        /// revisões do molde, que hoje ele monta à mão no Google Sheets. Varre as peças DO PROJETO
        /// (as de catálogo ficam de fora pelo caminho do arquivo), acha em cada uma o grupo "Rev.N"
        /// mais recente da árvore ordenada e abre a janela para ele escrever descrição e ações.
        /// Somente leitura no modelo: o que sai daqui é .xlsx e um .json ao lado da montagem.
        /// </summary>
        private void AbrirListaModificacoes()
        {
            const string title = "AutoEDM — Lista de modificações";
            Run(CmdListaModificacoes, (connector, doc, p) =>
            {
                string asmPath = null, asmName = null;
                try { asmPath = (string)doc.FullName; } catch { }
                try { asmName = (string)doc.Name; } catch { }

                ProjectFolder folder = ProjectFolder.Parse(asmPath);
                int revision;
                System.Collections.Generic.List<PartChange> parts =
                    RevisionScanner.Scan(doc, folder.Directory, out revision,
                        AutoEdmConfig.LoadOrCreateDefault().RevisionPropertyNames);

                if (parts.Count == 0)
                {
                    MessageBox.Show(
                        "Nenhuma peça desta montagem tem um grupo \"Rev.N\" na árvore ordenada." +
                        Environment.NewLine + Environment.NewLine +
                        "É assim que o AutoEDM sabe o que mudou: agrupe os recursos da alteração na árvore da peça " +
                        "e nomeie o grupo \"Rev.1\", \"Rev.2\"... Depois clique aqui de novo.",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var report = new ChangeReport
                {
                    Revision = revision,
                    AssemblyName = asmName,
                    ProductCode = folder.ProductCode,
                    PartNumbers = folder.PartNumbers,
                    MoldCode = folder.MoldCode,
                    MoldBaseCode = folder.MoldCode,   // na folha do Carlos o PM costuma ser o próprio MD
                    ProjectDirectory = folder.Directory,
                };
                report.Parts.AddRange(parts);

                string storePath = ChangeReportStore.PathFor(asmPath);
                ChangeReportStore.Apply(ChangeReportStore.Load(storePath), report);

                ElectrodeBuilder builder = NewBuilder(connector);
                using (var form = new ChangeReportForm(report, storePath,
                           part => RenderPartPngs(builder, part)))
                {
                    form.ShowDialog();
                }
            });
        }

        /// <summary>
        /// As miniaturas de uma peça da Lista de modificações, em PNG: isométrica DE CIMA (Z+) e DE
        /// BAIXO (Z−) — a alteração pode estar de qualquer lado, e é justamente o lado escondido
        /// que costuma faltar no desenho de bancada (Carlos, 2026-09-18). As faces das features da
        /// revisão saem em roxo, com a chamada numerada de cada uma. Peça de molde, não eletrodo:
        /// por isso a vista de cima vem primeiro. Lista vazia = a folha sai sem imagem.
        /// </summary>
        private static System.Collections.Generic.List<byte[]> RenderPartPngs(ElectrodeBuilder builder, PartChange part)
        {
            var images = new System.Collections.Generic.List<byte[]>();
            if (part?.PartDocument == null) return images;

            foreach (var view in new[] { ElectrodeThumbnail.View.FromAbove, ElectrodeThumbnail.View.FromBelow })
            {
                try
                {
                    // 300 px: as duas vistas cabem lado a lado na planilha sem cobrir o bloco de texto.
                    using (System.Drawing.Bitmap bmp = PartThumbnail.Render(
                               part.PartDocument, 300, view, part.RevisionFeature))
                    {
                        if (bmp == null) continue;
                        using (var buffer = new System.IO.MemoryStream())
                        {
                            bmp.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                            images.Add(buffer.ToArray());
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn($"Miniatura ({view}) de '{part.FileName}' falhou — {ex.GetBaseException().Message}");
                }
            }
            return images;
        }

        /// <summary>
        /// Botão "Curvas das superfícies" do grupo WEDM (PEÇA síncrona, Carlos, 2026-09-15): cria na
        /// peça uma curva derivada sobre cada extremidade PARALELA AO PLANO XY das superfícies —
        /// contorno do fundo (Z mínimo) e do topo (Z máximo). Não exporta: quem grava os .igs
        /// continua sendo o "Exportar perfis (IGES)", que lê estas curvas como quaisquer outras.
        /// </summary>
        private void CurvasDasSuperficies()
        {
            const string title = "AutoEDM — Curvas das superfícies";
            Run(CmdCurvasDasSuperficies, (connector, doc, p) =>
            {
                SurfaceRimResult r = SurfaceRimCurveBuilder.Build((object)doc);
                if (!r.Ok)
                {
                    MessageBox.Show(r.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"{r.Curves.Count} curva(s) criada(s) a partir de {r.SurfacesRead} superfície(s) — {r.Source}.");
                sb.AppendLine();
                foreach (var g in System.Linq.Enumerable.OrderBy(
                             System.Linq.Enumerable.GroupBy(r.Curves, c => new { c.Label, c.IsTop }),
                             g => double.Parse(g.Key.Label, System.Globalization.CultureInfo.InvariantCulture)))
                {
                    int edges = System.Linq.Enumerable.Sum(g, c => c.EdgeCount);
                    int open = System.Linq.Enumerable.Count(g, c => !c.Closed);
                    int pieces = System.Linq.Enumerable.Sum(g, c => c.PieceCount);
                    int contours = System.Linq.Enumerable.Count(g);
                    sb.AppendLine($"   Z = {g.Key.Label} ({(g.Key.IsTop ? "topo" : "fundo")})  —  " +
                                  $"{contours} contorno(s), {edges} aresta(s)" +
                                  (pieces > contours ? $", em {pieces} curva(s) na árvore" : "") +
                                  (open > 0 ? $", {open} aberto(s)" : ""));
                }

                var notes = new System.Collections.Generic.List<string>();
                if (r.Deleted > 0)
                    notes.Add($"{r.Deleted} curva(s) desta mesma ferramenta, de uma rodada anterior, foram substituídas.");
                // Contorno aberto é normal em corte reto (o fio entra e sai da peça), então só
                // vira ATENÇÃO quando as pontas ficaram perto demais para ser abertura de projeto.
                if (r.LoopsSuspect > 0)
                    notes.Add($"{r.LoopsSuspect} contorno(s) abertos com as pontas a menos de 1 mm uma da outra (ou de outro contorno) — " +
                              "provavelmente é um perfil só que se partiu em pedaços por uma folga entre as arestas. Veja as distâncias no log.");
                if (r.LoopsSplit > 0)
                    notes.Add($"{r.LoopsSplit} contorno(s) o Solid Edge recusou inteiros e saíram FATIADOS, uma curva por aresta. " +
                              "O perfil está completo e a exportação não se importa, mas a árvore fica com várias curvas no mesmo Z.");
                if (r.RenameFailed)
                    notes.Add("Alguma curva não ficou com o nome \"WEDM Z = ...\" — a próxima rodada NÃO vai substituí-la. " +
                              "Apague as curvas desta rodada à mão antes de clicar de novo, senão o perfil sai duplicado no .igs.");
                if (r.EdgesDropped > 0)
                    notes.Add($"{r.EdgesDropped} aresta(s) horizontal(is) em alturas intermediárias ficaram de fora (só o Z mínimo e o máximo viram curva).");
                if (r.SurfacesWithoutRim > 0)
                    notes.Add($"{r.SurfacesWithoutRim} superfície(s) não têm extremidade paralela ao plano XY.");
                if (r.LoopsFailed > 0)
                    notes.Add($"{r.LoopsFailed} contorno(s) não viraram curva — veja o log.");
                foreach (string w in System.Linq.Enumerable.Take(r.Warnings, 5)) notes.Add(w);
                if (notes.Count > 0)
                {
                    sb.AppendLine();
                    foreach (string n in notes) sb.AppendLine("ATENÇÃO: " + n);
                }
                sb.AppendLine();
                sb.Append("As curvas estão na árvore da peça com o nome \"WEDM Z = ...\". Confira e clique em \"Exportar perfis (IGES)\" para gerar os arquivos.");

                MessageBox.Show(sb.ToString(), title, MessageBoxButtons.OK,
                    notes.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// Botão "Exportar perfis (IGES)" do grupo WEDM (PEÇA síncrona, Carlos, 2026-09-14): as curvas
        /// de construção visíveis da peça viram um .igs por altura Z, na pasta da peça, com o nome
        /// dela + "Z = XX.XX" — perfis de corte a fio para o Pitágoras, nas coordenadas da peça. Não
        /// altera o modelo.
        /// </summary>
        private void ExportarPerfisWedm()
        {
            const string title = "AutoEDM — Exportar perfis WEDM";
            Run(CmdExportarPerfisWedm, (connector, doc, p) =>
            {
                WedmExportResult r = WedmProfileExporter.Export((object)doc);
                if (!r.Ok)
                {
                    MessageBox.Show(r.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"{r.Files.Count} perfil(is) gravado(s) em:");
                sb.AppendLine(r.Folder);
                sb.AppendLine();
                foreach (WedmLevelFile f in r.Files)
                    sb.AppendLine($"   {System.IO.Path.GetFileName(f.Path)}  —  {f.CurveCount} curva(s){(f.Replaced ? " (substituído)" : "")}");

                var notes = new System.Collections.Generic.List<string>();
                if (r.NotHorizontal.Count > 0)
                    notes.Add($"{r.NotHorizontal.Count} curva(s) fora de plano horizontal NÃO foram exportadas.");
                if (r.Read.FeaturesHidden > 0)
                    notes.Add($"{r.Read.FeaturesHidden} curva(s) oculta(s) ou suprimida(s) ficaram de fora.");
                if (r.Read.EdgesStroked > 0)
                    notes.Add($"{r.Read.EdgesStroked} curva(s) sem leitura exata saíram como polilinha de 0,001 mm.");
                if (r.Read.EdgesFailed > 0)
                    notes.Add($"{r.Read.EdgesFailed} aresta(s) não puderam ser lidas — veja o log.");
                if (r.StaleFiles.Count > 0)
                    notes.Add($"{r.StaleFiles.Count} arquivo(s) de outros níveis, de uma exportação anterior, continuam na pasta: " +
                              string.Join(", ", System.Linq.Enumerable.Select(r.StaleFiles, System.IO.Path.GetFileName)));
                if (notes.Count > 0)
                {
                    sb.AppendLine();
                    foreach (string n in notes) sb.AppendLine("ATENÇÃO: " + n);
                }
                sb.AppendLine();
                sb.Append("Abrir a pasta?");

                bool attention = notes.Count > 0;
                if (MessageBox.Show(sb.ToString(), title, MessageBoxButtons.YesNo,
                        attention ? MessageBoxIcon.Warning : MessageBoxIcon.Information) == DialogResult.Yes)
                    System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{r.Files[0].Path}\"");
            });
        }

        /// <summary>
        /// Botão "Programa CUT 20" do grupo WEDM (F5 do CAM, docs/PLANO_WEDM_CAM.md): a peça de corte CUTnn vira o
        /// programa ISO, gravado ao lado do .par. Casca fina sobre <see cref="WedmProgram"/>; só lê o modelo.
        /// </summary>
        private void ProgramaCut20()
        {
            const string title = "AutoEDM — Programa CUT 20";
            Run(CmdProgramaCut20, (connector, doc, p) =>
            {
                int? passes = PassCountDialog.Ask();
                if (passes == null) return;
                WedmProgramResult plan = WedmProgram.Plan((object)doc, passes);
                if (!plan.Ok)
                {
                    MessageBox.Show(plan.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (plan.IsoPath == null)
                {
                    MessageBox.Show("Salve a peça de corte (.par) antes: o programa é gravado ao lado dela.", title,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (System.IO.File.Exists(plan.IsoPath) &&
                    MessageBox.Show($"O programa já existe:\n{plan.IsoPath}\n\nSubstituir?", title,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                WedmProgramResult r = WedmProgram.Write((object)doc, passes);
                if (!r.Ok)
                {
                    MessageBox.Show(r.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Programa gravado{(r.Replaced ? " (substituído)" : "")}:");
                sb.AppendLine(r.IsoPath);
                sb.AppendLine();
                sb.AppendLine(r.Contour.Summary());
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} passada(s), caminho de {1:0.###} mm, inclinação máxima do fio {2:0.###}°. Furo(s) de partida: {3}.",
                    r.Check.PassCount, r.Check.Length, r.Check.MaxTaperDeg, WedmProgram.DescribeStarts(r.Contour)));
                sb.AppendLine("Perfil da máquina: " + r.ProfileSource);
                if (r.Contour.Report != null)
                    foreach (string n in r.Contour.Report.Notes) sb.AppendLine("Nota: " + n);
                foreach (string w in System.Linq.Enumerable.Distinct(r.Warnings)) sb.AppendLine("ATENÇÃO: " + w);
                sb.AppendLine();
                sb.Append("Simular agora?");
                if (MessageBox.Show(sb.ToString(), title, MessageBoxButtons.YesNo,
                        r.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information) == DialogResult.Yes)
                    OpenSimulation(r.IsoPath);
            });
        }

        private static WireSimulationForm _simForm;

        /// <summary>
        /// Botão "Simular programa" do grupo WEDM (F4/F5 do CAM): abre a simulação do ISO da peça de corte ativa, se já
        /// existir; senão a janela abre vazia e o usuário escolhe o arquivo. Não toca no CAD.
        /// </summary>
        private void SimularPrograma()
        {
            string iso = null;
            try
            {
                dynamic app = AddInSession.App;
                dynamic doc = null;
                try { doc = app?.ActiveDocument; } catch { }
                if (doc != null)
                {
                    string why;
                    object part = WedmProgram.ResolveCutPart((object)doc, out why);
                    string full = null;
                    try { full = part == null ? null : (string)((dynamic)part).FullName; } catch { }
                    if (!string.IsNullOrEmpty(full))
                    {
                        string candidate = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(full), WedmProgram.IsoFileName(full));
                        if (System.IO.File.Exists(candidate)) iso = candidate;
                    }
                }
            }
            catch (Exception ex) { Log.Warn("SIMULAR PROGRAMA: peça de corte não resolvida — " + ex.Message); }
            OpenSimulation(iso);
        }

        /// <summary>Janela de simulação (uma só, sem modal: o SE continua usável).</summary>
        private static void OpenSimulation(string isoPath)
        {
            try
            {
                if (_simForm == null || _simForm.IsDisposed)
                {
                    Log.Info("===== SIMULAR PROGRAMA (janela aberta) =====" + (isoPath != null ? " " + isoPath : ""));
                    _simForm = new WireSimulationForm(isoPath);
                    _simForm.FormClosed += (s, e) => { _simForm = null; Log.Info("===== FIM (SIMULAR PROGRAMA) ====="); };
                    _simForm.Show();
                    return;
                }
                if (isoPath != null) _simForm.LoadProgram(isoPath);
                _simForm.BringToFront();
                _simForm.Activate();
            }
            catch (Exception ex) { Log.Error("SIMULAR PROGRAMA", ex); MessageBox.Show("Não consegui abrir a simulação: " + ex.Message, "AutoEDM"); }
        }

        /// <summary>
        /// Botão "DXF de corte" do grupo Desenho (fresadora CNC desde a revisão PVC/PC do SaltSpray, 2026-11-24;
        /// laser, plasma e oxicorte em 2026-12-08): a janela pede o processo (vem marcado o provável pelo
        /// material e espessura) e o DXF sai dos laços do modelo — CORTE, CANAL_PROF_&lt;d&gt;MM (só CNC), DOBRA
        /// (planificada) e FURAR (furo abaixo do mínimo do térmico). Peça aberta = 1 arquivo; montagem = as
        /// peças selecionadas, com a quantidade da montagem inteira.
        /// </summary>
        private void DxfCnc()
        {
            const string title = "AutoEDM — DXF de corte";
            Run(CmdDxfCnc, (connector, doc, p) =>
            {
                string name = null; try { name = (string)doc.Name; } catch { }
                string material; double thickness;
                bool read = Drawing.PlateCncDxfExporter.Peek((object)doc, out material, out thickness);
                Drawing.CutProcess suggested = read ? Drawing.CutProcessRules.Suggest(material, thickness) : Drawing.CutProcess.Cnc;
                Drawing.CutProcess process;
                using (var form = new CutProcessForm(name, read ? material : null, read ? thickness : 0, suggested))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    process = form.Process;
                }

                Drawing.PlateCncDxfResult r = Drawing.PlateCncDxfExporter.ExportActive((object)doc, process);
                var sb = new System.Text.StringBuilder();
                if (!r.Ok)
                {
                    sb.AppendLine(r.Message);
                    foreach (string s in r.Skipped) sb.AppendLine("   " + s);
                    MessageBox.Show(sb.ToString(), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                sb.AppendLine($"{Drawing.CutProcessRules.Label(process)}: {r.Files.Count} DXF gravado(s) em:");
                sb.AppendLine(r.Folder);
                sb.AppendLine();
                bool attention = r.Skipped.Count > 0;
                foreach (Drawing.PlateCncFile f in r.Files)
                {
                    var parts = new System.Collections.Generic.List<string>();
                    if (f.GrooveLayers.Count > 0) parts.Add(string.Join(", ", f.GrooveLayers));
                    if (f.FromFlatPattern) parts.Add($"planificada, {f.BendLines} dobra(s)");
                    if (parts.Count == 0) parts.Add("só corte");
                    string check = f.OutlineMatches ? "" : $"  — ATENÇÃO: contorno {f.OutlineLengthMm:0.##} x {f.OutlineWidthMm:0.##} difere do 3D";
                    if (!f.OutlineMatches) attention = true;
                    sb.AppendLine($"   {System.IO.Path.GetFileName(f.Path)}  —  {string.Join("; ", parts)}{(f.Replaced ? " (substituído)" : "")}{check}");
                    if (f.FlatPatternCreated) { sb.AppendLine("      padrão plano CRIADO: a peça ficou alterada, sem salvar"); attention = true; }
                    if (f.DrillDiameters.Count > 0) { sb.AppendLine($"      furar depois (camada FURAR): {Drawing.CutProcessRules.DrillSummary(f.DrillDiameters)}"); attention = true; }
                    if (f.DroppedGrooveLayers.Count > 0) { sb.AppendLine($"      canal(is) ignorado(s), usinar à parte: {string.Join(", ", f.DroppedGrooveLayers)}"); attention = true; }
                    if (f.MaterialWarning != null) { sb.AppendLine($"      ATENÇÃO: {f.MaterialWarning}"); attention = true; }
                }
                if (r.Skipped.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Ficaram de fora:");
                    foreach (string s in r.Skipped) sb.AppendLine("   " + s);
                }
                sb.AppendLine();
                sb.AppendLine(process == Drawing.CutProcess.Cnc
                    ? "Camadas: CORTE = contorno e recortes passantes; CANAL_PROF_<d>MM = canal/rebaixo com profundidade d, visto pelo lado dos canais; DOBRA = linha de dobra."
                    : $"Camadas: CORTE = contorno e recortes; DOBRA = linha de dobra; FURAR = centro dos furos abaixo de {Drawing.CutProcessRules.MinHoleMm(process, r.Files[0].ThicknessMm):0.#} mm.");
                sb.AppendLine();
                sb.Append("Abrir a pasta?");
                if (MessageBox.Show(sb.ToString(), title, MessageBoxButtons.YesNo,
                        attention ? MessageBoxIcon.Warning : MessageBoxIcon.Information) == DialogResult.Yes)
                    System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{r.Files[0].Path}\"");
            });
        }

        /// <summary>Folha de dados (spec-sheet) por eletrodo (.txt + .csv). Somente leitura.</summary>
        private void GerarSpecSheet()
        {
            Run(CmdSpecSheet, (connector, doc, p) =>
            {
                ElectrodeBuildPlan plan = NewBuilder(connector).PlanFromAssemblyDocument(doc, p);
                Log.Info(ElectrodeSpecSheet.ToText(plan, p));
                string path = ElectrodeSpecSheetWriter.Save(plan, p, folder: ElectrodeNaming.ResolveProjectFolder(doc));
                MessageBox.Show(
                    $"Ficha gerada para {plan.Regions.Count} detalhe(s).\n\nArquivos (.txt e .csv):\n{path}",
                    "AutoEDM — Ficha", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// "Criar Base" (ambiente de PEÇA): abre a janela com parâmetros + Preview. O usuário
        /// já copiou as faces de queima na peça manualmente; o AutoEDM cria a base (bloco +
        /// faixa de medição) e aplica a fixação. SEM gap/offset por cor (a superfície copiada
        /// não carrega a cor original) — isso e o trabalho de superfície ficam no botão
        /// "Unir superfícies". ESCREVE na peça.
        /// </summary>
        private void CriarBase()
        {
            Run(CmdCriarBase, (connector, doc, p) =>
            {
                // O Core loga cada passo + o probe.
                var builder = new SurfaceBlockBuilder();
                using (var form = new BlockOverSurfacesForm(builder, (object)connector.Application, (object)doc))
                {
                    form.ShowDialog();
                }
            });
        }

        /// <summary>
        /// Botão ISOLADO "Unir superfícies" (ambiente de PEÇA): engrossa a superfície de
        /// queima selecionada para cima até dentro do bloco e une num sólido único. Separado
        /// do "Criar Base" porque o thicken, ao falhar, envenenava o doc e
        /// derrubava a fixação — aqui o experimento fica isolado. SÓ UNE (Carlos, 2026-07-21:
        /// separado do GAP/cor/nome — quando a união automática falha, ele une NA MÃO no SE e
        /// segue direto para "Aplicar GAP", sem precisar que este botão também acerte a união).
        /// ESCREVE na peça.
        /// </summary>
        private void UnirSuperficies()
        {
            Run(CmdUnirSuperficies, (connector, doc, p) =>
            {
                var builder = new SurfaceBlockBuilder();
                BlockOverSurfacesResult res = builder.UniteSurfacesToBlock(doc, new BlockOverSurfacesOptions());
                string gaps = res.SideGapsPatched > 0
                    ? $"{res.SideGapsPatched} região(ões) aberta(s) fechada(s) automaticamente com 'Limite'.\n\n"
                    : "";
                string msg = res.SurfacesUnited
                    ? gaps + "Superfície unida ao bloco ✓. Confira no modelo — depois use 'Aplicar GAP' para o offset/cor.\n\nDetalhe no log (linhas 'Unir:')."
                    : gaps + "Não uni as superfícies ao bloco ainda.\n\nVeja o log (linhas 'Unir:') para o ponto exato — o bloco/faixa/furos NÃO foram tocados. " +
                      "Se preferir, una NA MÃO no SE e use 'Aplicar GAP' no corpo já mesclado.";
                if (res.Warnings.Count > 0) msg += "\n\n⚠ " + string.Join("\n⚠ ", res.Warnings);
                MessageBox.Show(msg, "AutoEDM — Unir superfícies", MessageBoxButtons.OK,
                    res.SurfacesUnited ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Botão "Aplicar GAP" (ambiente de PEÇA, Carlos, 2026-07-21): separado de "Unir
        /// superfícies" — roda tanto depois de uma união automática quanto de uma união MANUAL
        /// feita direto no SE (quando o botão "Unir" falha, o Carlos tem essa saída). Selecione
        /// as faces de queima no corpo já unido (ou deixe em branco logo após um "Unir
        /// superfícies" bem-sucedido na mesma sessão — cai no heurístico antigo) e clique.
        /// A lista já abre pré-selecionada no Ra gravado na peça, se houver (detectado da cor
        /// pela seleção manual, ou de uma aplicação anterior). ESCREVE na peça.
        /// </summary>
        private void AplicarGap()
        {
            Run(CmdAplicarGap, (connector, doc, p) =>
            {
                double? preselect = RaVariableStore.TryRead(doc, out double ra) ? (double?)ra : null;
                var choices = RaGapPresets.All(p.Material, Config.BuildColorMap(), Config.BuildOffsetPolicy());
                RaGapPresets.Choice chosen;
                using (var picker = new RaGapPickerForm(preselect, choices))
                {
                    if (picker.ShowDialog() != DialogResult.OK || picker.Chosen == null)
                    {
                        Log.Info("Aplicar GAP: cancelado pelo usuário.");
                        return;
                    }
                    chosen = picker.Chosen;
                }
                Log.Info($"Aplicar GAP: escolhido {chosen.Label}.");

                var builder = new SurfaceBlockBuilder();
                BlockOverSurfacesResult res = builder.ApplyGapToUnitedSurfaces(doc, chosen);
                string msg = res.SurfacesOffset
                    ? $"GAP {chosen.GapMm:0.00}mm (Ra {chosen.Ra:0.0}) aplicado + cor + nome da feature. Confira no modelo.\n\nDetalhe no log (linhas 'Aplicar GAP:')."
                    : "Não apliquei o GAP.\n\n" + (res.Warnings.Count > 0 ? res.Warnings[0] : "Veja o log (linhas 'Aplicar GAP:').");
                MessageBox.Show(msg, "AutoEDM — Aplicar GAP", MessageBoxButtons.OK,
                    res.SurfacesOffset ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Botão "Duplicar eletrodo" (ambiente de MONTAGEM, Carlos, 2026-07-21): selecione a
        /// ocorrência de UM eletrodo já com GAP aplicado (tem Ra gravado — variável ou feature
        /// "GAP: ... - Ra: ...") e clique. Cria uma cópia da peça com o GAP no PRÓXIMO Ra da
        /// escada (mais grosso = desbaste, <see cref="Selection.RaColorMap.RoughingRaFor"/>) e posiciona
        /// essa cópia em TODAS as posições onde o eletrodo original aparece na montagem (copia
        /// as instâncias — não só a selecionada) — assim um par desbaste/acabamento sai em 1
        /// clique por posição repetida. Não salva a montagem.
        /// </summary>
        private void DuplicarEletrodo()
        {
            Run(CmdDuplicarEletrodo, (connector, doc, p) =>
            {
                const string title = "AutoEDM — Duplicar eletrodo";
                // Prévia por realce: as posições que recebem a cópia ficam acesas enquanto a pergunta está aberta.
                // (object)doc: com `dynamic` a chamada seria despachada em tempo de execução, e lambda não pode ser
                // argumento de chamada dinâmica.
                DuplicateElectrodeResult res = NewBuilder(connector).DuplicateElectrodeToNextGap((object)doc, p, (positions, ask) =>
                {
                    using (var hl = new OccurrenceHighlight((object)doc, "Duplicar eletrodo"))
                    {
                        hl.Add(positions, OccurrenceHighlight.Orange);
                        return MessageBox.Show(ask, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
                    }
                });
                if (res.Cancelled) return;
                MessageBox.Show(res.Message, title, MessageBoxButtons.OK,
                    res.Created ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            });
        }

        /// <summary>
        /// Alojamento de anel O'ring (ambiente de PEÇA). Abre a janela MODELESS — a única do
        /// add-in — porque o fluxo é "selecione uma face, depois uma aresta" e uma janela modal
        /// congelaria o Solid Edge justamente na hora de clicar no modelo.
        ///
        /// A janela é guardada num campo estático: um Form modeless que sai de escopo é
        /// coletado e some da tela sem erro nenhum. Se já estiver aberta, traz para a frente
        /// em vez de abrir uma segunda.
        /// </summary>
        private static ORingGrooveForm _oringForm;

        private void AlojamentoORing()
        {
            if (!AllowedHere(CmdAlojamentoORing, explain: true)) return;
            dynamic app = AddInSession.App;
            if (app == null) { MessageBox.Show("Add-in não inicializado.", "AutoEDM"); return; }
            try
            {
                if (_oringForm != null && !_oringForm.IsDisposed)
                {
                    _oringForm.BringToFront();
                    _oringForm.Activate();
                    return;
                }

                Log.Info("===== ALOJAMENTO DE O'RING (janela aberta) =====");
                var catalog = ORingCatalog.LoadOrCreateDefault();
                _oringForm = new ORingGrooveForm((object)app, catalog);
                _oringForm.FormClosed += (s, e) => { _oringForm = null; Log.Info("===== FIM (ALOJAMENTO DE O'RING) ====="); };
                _oringForm.Show();
            }
            catch (Exception ex) { Fail("abrir o alojamento de O'ring", ex); }
        }

        // ------------------------------------------------------------------ MCP

        /// <summary>
        /// A ponte MCP. Um por sessão da Solid Edge, criada NA THREAD DA SE (este clique roda
        /// nela) e nunca sozinha: enquanto o Carlos não clicar em "Ligar ponte", nenhum agente
        /// alcança o CAD. Esse é o ponto — a decisão de expor uma montagem de molde viva a um
        /// agente é do usuário, não do add-in.
        /// </summary>
        private static McpBridgeHost _mcp;

        private static McpBridgeHost Mcp => _mcp ?? (_mcp = new McpBridgeHost());

        /// <summary>
        /// Derruba a ponte quando a Solid Edge descarrega o add-in. Sem isto, o pipe ficaria
        /// escutando num processo que está fechando, e a próxima instância da SE veria o nome
        /// tomado — o sintoma seria "a ponte não sobe mais" sem motivo aparente.
        /// </summary>
        internal static void ShutdownMcp()
        {
            try { if (_mcp != null) { _mcp.Dispose(); _mcp = null; } }
            catch (Exception ex) { Log.Warn("MCP: falha ao derrubar a ponte no encerramento — " + ex.GetBaseException().Message); }
        }

        /// <summary>
        /// <c>McpAutoStart</c> no config.json: sobe a ponte no OnConnection, sem diálogo — um
        /// MessageBox na carga da SE seria uma janela a cada abertura. Sempre em somente-leitura.
        /// </summary>
        internal static void AutoStartMcp()
        {
            try
            {
                if (!Config.McpAutoStart) return;
                string error;
                if (!Mcp.Start(out error)) { Log.Warn("MCP: McpAutoStart não subiu a ponte — " + error); return; }
                Log.Info($"MCP: ponte ligada automaticamente (McpAutoStart), pipe {BridgeProtocol.PipeName}.");
                // McpAutoWrite: decisão do usuário no config.json desta máquina, não do agente.
                if (Config.McpAutoWrite) Mcp.SetMode(BridgeMode.Write);
            }
            catch (Exception ex) { Log.Warn("MCP: McpAutoStart falhou — " + ex.GetBaseException().Message); }
        }

        private void McpLigar()
        {
            try
            {
                string error;
                if (Mcp.Start(out error))
                {
                    MessageBox.Show(
                        "Ponte MCP NO AR.\n\n" +
                        $"Pipe: {BridgeProtocol.PipeName}\n" +
                        "Modo: SOMENTE-LEITURA (as ferramentas que alteram o modelo estão recusando).\n\n" +
                        "No Claude Code, o servidor 'autoedm' já encontra a Solid Edge — peça a ele um 'se_status' " +
                        "para confirmar a ligação ponta a ponta.\n\n" +
                        "Para permitir que o agente ALTERE a peça, clique em \"Liberar escrita\".",
                        "AutoEDM — MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show("A ponte NÃO subiu.\n\n" + error, "AutoEDM — MCP",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex) { Fail("ligar a ponte MCP", ex); }
        }

        private void McpDesligar()
        {
            try
            {
                if (_mcp == null || !_mcp.Running)
                {
                    MessageBox.Show("A ponte já está desligada.", "AutoEDM — MCP",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _mcp.Stop();
                MessageBox.Show(
                    "Ponte MCP desligada. Nenhum agente alcança a Solid Edge agora.\n\n" +
                    "Ao religar, a ponte volta em SOMENTE-LEITURA — a liberação de escrita não sobrevive a um " +
                    "desligamento, de propósito.",
                    "AutoEDM — MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail("desligar a ponte MCP", ex); }
        }

        private void McpStatus()
        {
            try
            {
                bool up = _mcp != null && _mcp.Running;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine(up ? "Ponte MCP: NO AR" : "Ponte MCP: DESLIGADA");
                sb.AppendLine($"Pipe: {BridgeProtocol.PipeName}  (contrato v{BridgeProtocol.Version})");
                if (up)
                {
                    sb.AppendLine($"Modo: {(_mcp.Mode == BridgeMode.Write ? "ESCRITA LIBERADA" : "SOMENTE-LEITURA")}");
                    sb.AppendLine($"Pedidos atendidos nesta sessão: {_mcp.Served}");
                    sb.AppendLine($"Última ferramenta pedida: {_mcp.LastTool ?? "(nenhuma ainda)"}");
                }
                sb.AppendLine();
                sb.AppendLine($"Ferramentas no catálogo: {ToolCatalog.All.Count}");
                foreach (ToolSpec t in ToolCatalog.All)
                    sb.AppendLine($"   {(t.Writes ? "[escreve]" : "[leitura]")}  {t.Name}");

                MessageBox.Show(sb.ToString(), "AutoEDM — MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail("ler o status da ponte MCP", ex); }
        }

        private void McpDefinirModo(BridgeMode mode)
        {
            try
            {
                if (_mcp == null || !_mcp.Running)
                {
                    MessageBox.Show("A ponte está desligada — ligue-a antes de escolher o modo.",
                        "AutoEDM — MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (mode == BridgeMode.Write)
                {
                    // Confirmação explícita: daqui em diante um agente pode criar curva na peça e
                    // gravar arquivo. Vale uma pergunta, não um clique acidental.
                    var r = MessageBox.Show(
                        "Liberar ESCRITA para o agente?\n\n" +
                        "Com a escrita liberada, o Claude Code pode ALTERAR o documento aberto (criar as curvas de WEDM) " +
                        "e GRAVAR arquivos na pasta da peça, sem pedir confirmação a cada operação.\n\n" +
                        "Recomendado: salve o que estiver aberto antes. A liberação vale só até a ponte ser desligada " +
                        "ou a Solid Edge fechar.\n\n" +
                        "Liberar?",
                        "AutoEDM — MCP", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (r != DialogResult.Yes) { Log.Info("MCP: liberação de escrita cancelada pelo usuário."); return; }
                }

                _mcp.SetMode(mode);
                MessageBox.Show(
                    mode == BridgeMode.Write
                        ? "Escrita LIBERADA. O agente pode alterar o documento aberto e gravar arquivos."
                        : "Ponte de volta para SOMENTE-LEITURA. As ferramentas que alteram o modelo voltam a recusar.",
                    "AutoEDM — MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { Fail("trocar o modo da ponte MCP", ex); }
        }

        // ------------------------------------------------------------ Eng. Reversa

        /// <summary>
        /// MALHA → SÓLIDO, rota prismática (2,5D). Lê a malha, reconhece as superfícies, monta o
        /// plano de faixas Z com contorno exato e mostra o plano ANTES de construir — com os
        /// três volumes e os avisos de faixa não prismática. Se o usuário confirmar, constrói
        /// numa PEÇA NOVA (ordenada, não salva). A peça da malha nunca é alterada.
        /// </summary>
        private void MalhaParaSolido()
        {
            Run(CmdMalhaParaSolido, (connector, doc, p) =>
            {
                const string title = "AutoEDM — Malha → sólido";

                var bodies = MeshToSolidBatch.ListMeshBodies((object)doc);
                if (bodies.Count == 0)
                {
                    MessageBox.Show("Esta peça não tem corpo de MALHA (facetas). Importe o STL/OBJ como malha e tente de novo.",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                MeshBodyChoice choice = PickMeshBodies(title, bodies, MeshToSolidBatch.DefaultFolder(doc));
                if (choice == null || choice.Bodies.Count == 0) return;

                if (choice.Bodies.Count == 1 && !choice.Assembly)
                {
                    ConvertOne(title, doc, choice.Bodies[0]);
                    return;
                }

                object app = AddInSession.App;
                BatchResult planned = MeshToSolidBatch.Run(app, (object)doc, choice.Bodies, false, false, null, null);
                string ask = MeshToSolidBatch.Summary(planned) + "\nConstruir " + choice.Bodies.Count + " peça(s) nova(s)" +
                             (choice.Assembly ? ", salvar em\n" + choice.Folder + "\ne reunir todas numa MONTAGEM nova?" : " (ordenadas, não salvas)?");
                bool anyOut = planned.Bodies.Exists(b => b.Whole != null && b.Whole.OutOfScope);
                if (MessageBox.Show(ask, title, MessageBoxButtons.YesNo, anyOut ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
                        anyOut ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button1) != DialogResult.Yes) return;

                BatchResult built = MeshToSolidBatch.Run(app, (object)doc, choice.Bodies, true, choice.Assembly, choice.Folder, null);
                foreach (BatchBodyResult b in built.Bodies)
                    if (b.Whole != null) Log.Info(PrismaticReport.Format(b.Whole, b.Build, b.Body.Name, b.Recognition));
                string text = MeshToSolidBatch.Summary(built) + "\n(O relatório completo de cada corpo está no log.)";
                Log.Info(text);
                MessageBox.Show(text, title, MessageBoxButtons.OK,
                    built.Bodies.Exists(b => b.Error != null) || built.Messages.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        /// <summary>Um corpo, sem montagem: o fluxo detalhado de sempre (plano → confirmação →
        /// peça nova → relatório completo).</summary>
        private static void ConvertOne(string title, dynamic doc, MeshBody body)
        {
            dynamic model = doc.Models.Item(body.Index);
            string name = "[" + body.Index + "] " + body.Name;
            MeshData mesh = MeshReader.Read((object)model.Body, 0.01);
            if (!mesh.Ok)
            {
                MessageBox.Show("Não consegui ler os triângulos: " + mesh.Error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            RecognitionResult rec = SurfaceRecognizer.Recognize(mesh.PointsMm, new RecognizerOptions());
            MeshToSolidPlan whole = MeshToSolidPlanner.Plan(mesh.PointsMm, rec, null);
            PrismaticPlan plan = whole.Plan;
            string planText = PrismaticReport.Format(whole, null, name, rec);
            Log.Info(planText);

            if (plan.Bands.Count == 0)
            {
                MessageBox.Show(PrismaticReport.Summary(whole, null, name), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Só o RESUMO na janela: o relatório inteiro (centenas de linhas de aviso) empurrava os
            // botões Sim/Não para fora da tela. O completo já foi para o log acima.
            // Fora do alcance: a pergunta diz isso e o padrão é NÃO — Enter não constrói um sólido
            // que a previsão já sabe que não se parece com a peça.
            var go = whole.OutOfScope
                ? MessageBox.Show(PrismaticReport.Summary(whole, null, name) + "\nConstruir MESMO ASSIM numa peça nova?",
                    title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                : MessageBox.Show(PrismaticReport.Summary(whole, null, name) + "\nConstruir este sólido numa PEÇA NOVA (ordenada, não salva)?",
                    title, MessageBoxButtons.YesNo, plan.Warnings.Count == 0 ? MessageBoxIcon.Question : MessageBoxIcon.Warning);
            if (go != DialogResult.Yes) return;

            PrismaticBuildResult built = PrismaticBuilder.Build((object)AddInSession.App, plan, whole.Corrections,
                name, mesh.PointsMm);
            string text = PrismaticReport.Format(whole, built, name, rec);
            Log.Info(text);
            MessageBox.Show(PrismaticReport.Summary(whole, built, name), title, MessageBoxButtons.OK,
                built.BandsFailed == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private sealed class MeshBodyChoice
        {
            public System.Collections.Generic.List<MeshBody> Bodies = new System.Collections.Generic.List<MeshBody>();
            public bool Assembly;
            public string Folder;
        }

        /// <summary>Quais corpos converter (todos marcados de início) e se as peças vão para uma
        /// montagem, com a pasta de saída.</summary>
        private static MeshBodyChoice PickMeshBodies(string title, System.Collections.Generic.List<MeshBody> bodies, string defaultFolder)
        {
            using (var form = new Form())
            using (var label = new Label())
            using (var list = new CheckedListBox())
            using (var all = new CheckBox())
            using (var asm = new CheckBox())
            using (var folder = new TextBox())
            using (var browse = new Button())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ClientSize = new System.Drawing.Size(520, 360);

                label.Text = "A peça tem " + bodies.Count + " corpo(s) de malha. Marque os que vão virar sólido — cada um numa peça nova:";
                label.SetBounds(12, 10, 496, 32);
                list.SetBounds(12, 46, 496, 170);
                list.CheckOnClick = true;
                foreach (MeshBody b in bodies) list.Items.Add("[" + b.Index + "] " + b.Name, true);

                all.Text = "Marcar / desmarcar todos";
                all.Checked = true;
                all.SetBounds(12, 222, 300, 22);
                all.CheckedChanged += (s, e) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, all.Checked); };

                asm.Text = "Salvar as peças e reunir todas numa MONTAGEM nova (cada uma na posição original)";
                asm.SetBounds(12, 252, 496, 22);
                folder.SetBounds(30, 280, 390, 24);
                folder.Text = defaultFolder ?? "";
                browse.Text = "Pasta…";
                browse.SetBounds(426, 279, 82, 26);
                folder.Enabled = browse.Enabled = false;
                asm.CheckedChanged += (s, e) => folder.Enabled = browse.Enabled = asm.Checked;
                browse.Click += (s, e) =>
                {
                    using (var dlg = new FolderBrowserDialog())
                    {
                        dlg.Description = "Pasta das peças convertidas e da montagem";
                        if (System.IO.Directory.Exists(folder.Text)) dlg.SelectedPath = folder.Text;
                        if (dlg.ShowDialog(form) == DialogResult.OK) folder.Text = dlg.SelectedPath;
                    }
                };

                ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.SetBounds(352, 322, 75, 26);
                cancel.Text = "Cancelar"; cancel.DialogResult = DialogResult.Cancel; cancel.SetBounds(433, 322, 75, 26);
                form.Controls.AddRange(new Control[] { label, list, all, asm, folder, browse, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                if (form.ShowDialog() != DialogResult.OK) return null;
                var choice = new MeshBodyChoice { Assembly = asm.Checked, Folder = folder.Text.Trim() };
                for (int i = 0; i < list.Items.Count; i++) if (list.GetItemChecked(i)) choice.Bodies.Add(bodies[i]);
                if (choice.Assembly && string.IsNullOrWhiteSpace(choice.Folder))
                {
                    MessageBox.Show("Para montar, informe a pasta onde as peças e a montagem serão salvas " +
                                    "(a peça da malha ainda não foi salva, então não há pasta ao lado dela).",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return null;
                }
                return choice;
            }
        }

        /// <summary>Lista simples para escolher um item; −1 se cancelar.</summary>
        private static int PickFromList(string title, string prompt, System.Collections.Generic.List<string> items)
        {
            using (var form = new Form())
            using (var label = new Label())
            using (var list = new ListBox())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ClientSize = new System.Drawing.Size(420, 260);

                label.Text = prompt;
                label.SetBounds(12, 10, 396, 20);
                list.SetBounds(12, 34, 396, 180);
                foreach (string it in items) list.Items.Add(it);
                list.SelectedIndex = 0;
                list.DoubleClick += (s, e) => form.DialogResult = DialogResult.OK;

                ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.SetBounds(252, 224, 75, 26);
                cancel.Text = "Cancelar"; cancel.DialogResult = DialogResult.Cancel; cancel.SetBounds(333, 224, 75, 26);
                form.Controls.AddRange(new Control[] { label, list, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                return form.ShowDialog() == DialogResult.OK ? list.SelectedIndex : -1;
            }
        }

        // -------------------------------------------------------------- infra

        /// <summary>Tipo de documento exigido por um comando (= SolidEdgeFramework.DocumentTypeConstants).</summary>
        private enum DocKind { Any = 0, Part = 1, Assembly = 3, PartOrSheetMetal = -2 } // igPartDocument / igAssemblyDocument; chapa = 4 (ou 9, síncrona)

        /// <summary>O que um comando exige do documento ativo para PODER rodar.</summary>
        private sealed class CommandSpec
        {
            public readonly string Title;
            public readonly DocKind Kind;
            public readonly ModelingEnv Env;
            public CommandSpec(string title, DocKind kind, ModelingEnv env) { Title = title; Kind = kind; Env = env; }
        }

        /// <summary>
        /// PRÉ-REQUISITO DE CADA BOTÃO, num lugar só (Carlos, 2026-09-08). Antes cada comando
        /// declarava apenas o TIPO de documento, e o ambiente de modelagem era resolvido lá
        /// dentro — às vezes TROCANDO o modo da peça pelas costas do usuário. Daí saíram os
        /// dois problemas relatados:
        ///
        /// • esboços presos entre síncrono e ordenado, impossíveis de apagar: o alojamento de
        ///   O'ring criava esboço ORDENADO (<c>ProfileSets</c> só faz desse tipo) e o consumia
        ///   com um recurso SÍNCRONO — o esboço fica órfão no nó "Ordenado" do PathFinder e a
        ///   interface do SE se recusa a removê-lo;
        /// • "Aplicar GAP" errando quando a peça estava em síncrono: ele coletava as faces
        ///   selecionadas, TROCAVA o documento para ordenado e só então pintava/offsetava — a
        ///   troca reconstrói o corpo, e as faces lidas antes dela viram proxies mortos.
        ///
        /// A regra passa a ser uma só, para todo botão: <b>o comando declara o ambiente que
        /// exige; o AutoEDM nunca troca o ambiente da peça.</b> No ambiente errado o botão fica
        /// CINZA (<see cref="RefreshControlStates"/>) e, se ainda assim for clicado, explica ao
        /// usuário como trocar no SE.
        /// </summary>
        private static readonly System.Collections.Generic.Dictionary<int, CommandSpec> Specs =
            new System.Collections.Generic.Dictionary<int, CommandSpec>
            {
                // --- montagem: nada aqui depende do ambiente de modelagem de peça ---
                { CmdAnalisarZ,           new CommandSpec("ANALISAR ELETRODOS (Z)",               DocKind.Assembly, ModelingEnv.Any) },
                { CmdCriarEletrodos,      new CommandSpec("CRIAR ELETRODOS",                      DocKind.Any,      ModelingEnv.Any) },   // em peça, cria a montagem _EDM
                { CmdCriarEletrodoManual, new CommandSpec("CRIAR ELETRODO (MANUAL, da seleção)",  DocKind.Assembly, ModelingEnv.Any) },
                { CmdEletrodoInterpolacao, new CommandSpec("ELETRODO DE INTERPOLAÇÃO",            DocKind.Assembly, ModelingEnv.Any) },
                { CmdNovaPeca,            new CommandSpec("NOVA PEÇA (MOLDE)",                   DocKind.Assembly, ModelingEnv.Any) },
                { CmdPortaMolde,          new CommandSpec("PORTA-MOLDE",                         DocKind.Assembly, ModelingEnv.Any) },
                { CmdDuplicarEletrodo,    new CommandSpec("DUPLICAR ELETRODO",                    DocKind.Assembly, ModelingEnv.Any) },
                { CmdCoordenadas,         new CommandSpec("COORDENADAS (eletrodos selecionados)", DocKind.Assembly, ModelingEnv.Any) },
                { CmdListaCorte,          new CommandSpec("LISTA DE CORTE (eletrodos selecionados)", DocKind.Assembly, ModelingEnv.Any) },
                { CmdListaModificacoes,   new CommandSpec("LISTA DE MODIFICAÇÕES (folha de revisões)", DocKind.Assembly, ModelingEnv.Any) },
                { CmdSpecSheet,           new CommandSpec("FICHA DE ELETRODOS (spec-sheet)",      DocKind.Assembly, ModelingEnv.Any) },
                // Limpeza de importação: trabalha nas OCORRÊNCIAS da montagem (substitui e
                // relaciona). Não cria recurso de peça nenhum, então o ambiente de modelagem
                // das peças não entra na conta.
                { CmdLimparImportacao,    new CommandSpec("LIMPAR IMPORTAÇÃO (peças repetidas)",  DocKind.Assembly, ModelingEnv.Any) },
                // Só muda a ORDEM da árvore — nada de geometria, então qualquer ambiente serve.
                { CmdOrdenarPathFinder,   new CommandSpec("ORDENAR PATHFINDER",   DocKind.Assembly, ModelingEnv.Any) },
                // Peça aberta OU ocorrência selecionada na montagem: o tipo é conferido no próprio comando.
                { CmdDesenhoProcesso,     new CommandSpec("DESENHO DE PROCESSO",  DocKind.Any, ModelingEnv.Any) },

                // --- peça: cada botão tem UM ambiente, o do recurso que ele cria ---
                // Bloco + faixa + furos: extrusão e furação da família síncrona (BlankModeler),
                // validadas em campo com a peça em síncrono (ModelingMode=1 nos logs 55/58).
                { CmdCriarBase,           new CommandSpec("CRIAR BASE",           DocKind.Part, ModelingEnv.Synchronous) },
                // "Limite", Costurar, Anexar e a booleana de união são SÍNCRONAS — em ordenado
                // o botão criava só uma feature de costura e não unia (relato de 2026-07-20).
                { CmdUnirSuperficies,     new CommandSpec("UNIR SUPERFÍCIES",     DocKind.Part, ModelingEnv.Synchronous) },
                // Model.FaceOffsets (o GAP que fica editável na árvore) só existe em ORDENADO.
                { CmdAplicarGap,          new CommandSpec("APLICAR GAP",          DocKind.Part, ModelingEnv.Ordered) },
                // Esboço + corte revolvido: em ORDENADO o esboço é filho legítimo do recurso e
                // some junto quando o usuário apaga o canal. Em síncrono viraria órfão.
                { CmdAlojamentoORing,     new CommandSpec("ALOJAMENTO DE O'RING", DocKind.Part, ModelingEnv.Ordered) },
                // Furos ordenados, cada um com esboço num plano normal à linha — o esboço é filho do
                // furo (mesma regra do O'ring); em síncrono ficaria órfão.
                { CmdRefrigeracao,        new CommandSpec("REFRIGERAÇÃO",         DocKind.Part, ModelingEnv.Ordered) },
                // Alívios = furos ordenados com esboço no plano da face (receita da Refrigeração).
                { CmdAlivioExtratores,    new CommandSpec("ALÍVIO DE EXTRATORES", DocKind.Part, ModelingEnv.Ordered) },
                // Desenho 2D: só LÊ a peça e cria um DOCUMENTO NOVO (.dft). Não cria recurso na peça,
                // então qualquer ambiente serve.
                { CmdDesenho2D,           new CommandSpec("DES. 2D",DocKind.PartOrSheetMetal, ModelingEnv.Any) },
                // DXF CNC: só LÊ a geometria e grava .dxf. Peça/chapa aberta ou peças selecionadas na
                // montagem — o tipo é conferido no próprio comando.
                { CmdDxfCnc,              new CommandSpec("DXF de corte (CNC, laser, plasma, oxicorte)", DocKind.Any, ModelingEnv.Any) },
                { CmdNovoPlanoEdm,        new CommandSpec("Novo plano EDM", DocKind.Any, ModelingEnv.Any) },
                { CmdFecharAlojamento,    new CommandSpec("FECHAR ALOJAMENTO", DocKind.Part, ModelingEnv.Ordered) },
                // WEDM: só LÊ as curvas e grava .igs. Síncrono porque é onde o Carlos prepara os perfis.
                { CmdExportarPerfisWedm,  new CommandSpec("EXPORTAR PERFIS WEDM (IGES por Z)", DocKind.Part, ModelingEnv.Synchronous) },
                // Cria curva derivada a partir das arestas das superfícies: mesmo ambiente do
                // resto do WEDM (é onde as superfícies copiadas vivem) e onde o Carlos trabalha.
                { CmdCurvasDasSuperficies, new CommandSpec("CURVAS DAS SUPERFÍCIES (extremidades XY)", DocKind.Part, ModelingEnv.Synchronous) },
                // CAM de fio: só LÊ a peça de corte (peça ativa ou ocorrência da montagem WEDM), em qualquer ambiente;
                // a simulação nem precisa de documento (abre um ISO qualquer).
                { CmdProgramaCut20,       new CommandSpec("PROGRAMA CUT 20 (WEDM)", DocKind.Any, ModelingEnv.Any) },
                { CmdSimularPrograma,     new CommandSpec("SIMULAR PROGRAMA (WEDM)", DocKind.Any, ModelingEnv.Any) },

                // Lê a malha em qualquer ambiente; constrói numa peça NOVA, que ele mesmo põe em ordenado.
                { CmdMalhaParaSolido,     new CommandSpec("MALHA → SÓLIDO (ENG. REVERSA)", DocKind.Part, ModelingEnv.Any) },

                // --- os 5 comandos do grupo MCP ficam DE FORA desta tabela de propósito ---
                // Ligar/desligar a ponte e ler o status não dependem de documento nenhum: o Carlos
                // precisa poder subir a ponte com a Solid Edge recém-aberta e VAZIA, que é o caso
                // normal (o agente é quem vai pedir para abrir o arquivo). Comando ausente daqui
                // é permitido em qualquer contexto — ver AllowedHere. Quem confere documento e
                // ambiente para as FERRAMENTAS do agente é o SeToolRunner, com a mesma regra.
            };

        /// <summary>
        /// O documento ativo atende ao pré-requisito deste comando? Com
        /// <paramref name="explain"/>, também diz ao usuário o que falta — o clique explica, o
        /// relógio de estado não (senão abriria caixas de diálogo sozinho).
        /// </summary>
        /// <summary>igSheetMetalDocument (4) ou igSyncSheetMetalDocument (9).</summary>
        private static bool IsSheetMetalType(int type) => type == 4 || type == 9;

        private static bool AllowedHere(int commandId, bool explain)
        {
            CommandSpec spec;
            if (!Specs.TryGetValue(commandId, out spec)) return true; // comando sem pré-requisito declarado

            dynamic app = AddInSession.App;
            if (app == null)
            {
                if (explain) MessageBox.Show("Add-in não inicializado.", "AutoEDM");
                return false;
            }

            dynamic doc = null;
            try { doc = app.ActiveDocument; } catch { }
            if (doc == null)
            {
                if (explain) MessageBox.Show("Nenhum documento ativo.", "AutoEDM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (spec.Kind != DocKind.Any)
            {
                int type = -1; try { type = (int)doc.Type; } catch { }
                bool kindOk = spec.Kind == DocKind.PartOrSheetMetal ? (type == 1 || IsSheetMetalType(type)) : type == (int)spec.Kind;
                if (!kindOk)
                {
                    if (explain)
                        MessageBox.Show(spec.Kind == DocKind.Assembly
                            ? "Abra uma MONTAGEM (.asm) ativa (a cavidade no zero-máquina) para usar esta ferramenta."
                            : spec.Kind == DocKind.PartOrSheetMetal
                                ? "Abra uma PEÇA (.par) ou uma CHAPA (.psm) ativa para usar esta ferramenta."
                                : "Abra uma PEÇA (.par) ativa, com as faces de queima já copiadas nela, para usar esta ferramenta.",
                            "AutoEDM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }

            ModelingEnv actual = ModelingEnvironment.Read(doc);
            if (!ModelingEnvironment.Matches(spec.Env, actual))
            {
                if (explain)
                    MessageBox.Show(ModelingEnvironment.WrongEnvironmentMessage(spec.Title, spec.Env, actual),
                        "AutoEDM — ambiente de modelagem", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        // --------------------------------------------- botão cinza quando o ambiente é o errado

        /// <summary>
        /// O Solid Edge pergunta o estado de cada comando do add-in enquanto a faixa está
        /// visível (<c>ISEAddInEventsEx.OnCommandUpdateUI</c>) e o framework responde com o que
        /// estiver em <c>RibbonControl.Enabled</c> naquele instante — é uma propriedade comum
        /// (auto-property), sem callback para interceptar. Então quem mantém esse valor fresco
        /// é este relógio: a cada tique ele relê documento + ambiente e liga/desliga cada botão.
        ///
        /// Roda na thread STA da própria SE (o add-in é in-process), então ler COM daqui é
        /// seguro e não passa por marshaling. Tudo é best-effort: um tique que falhe não pode
        /// derrubar a ribbon e, no pior caso, o botão continua clicável — por isso o clique
        /// ainda passa por <see cref="AllowedHere"/>.
        /// </summary>
        private Timer _stateTimer;
        private bool _refreshing;

        private void StartStateWatch()
        {
            try
            {
                _stateTimer = new Timer { Interval = 750 };
                _stateTimer.Tick += (s, e) => RefreshControlStates();
                _stateTimer.Start();
            }
            catch (Exception ex) { Log.Warn("Estado dos botões: relógio não iniciou — " + ex.GetBaseException().Message); }
        }

        private void RefreshControlStates()
        {
            if (_refreshing) return;                 // um tique lento não pode empilhar o próximo
            _refreshing = true;
            try
            {
                foreach (RibbonControl c in Controls)
                {
                    bool allowed = AllowedHere(c.CommandId, explain: false);
                    if (c.Enabled != allowed) c.Enabled = allowed;
                }
            }
            catch { /* estado do botão é conforto, nunca motivo de erro dentro da SE */ }
            finally { _refreshing = false; }
        }

        /// <summary>
        /// Boilerplate comum aos comandos: confere o pré-requisito declarado em
        /// <see cref="Specs"/> (tipo de documento + ambiente de modelagem), conecta, loga
        /// início/fim e envolve qualquer exceção em <see cref="Fail"/> — nenhuma exceção sobe
        /// direto pro Solid Edge por esquecimento de try/catch (achado A1 da revisão do
        /// add-in). Os 3 comandos de diagnóstico/gravador
        /// (IniciarLeitura/GravarLeitura/InspecionarSelecao) têm fluxo próprio
        /// (ConfirmDocParaGravacao) — ficam fora deste wrapper de propósito.
        /// </summary>
        private void Run(int commandId, Action<SolidEdgeConnector, dynamic, ElectrodeParams> body)
        {
            CommandSpec spec = Specs[commandId];
            if (!AllowedHere(commandId, explain: true)) return;

            dynamic app = AddInSession.App;
            dynamic doc = null;
            try { doc = app?.ActiveDocument; } catch { }
            if (app == null || doc == null) { MessageBox.Show("Nenhum documento ativo.", "AutoEDM"); return; }

            try
            {
                Log.Info($"===== {spec.Title} (add-in) — modelagem {ModelingEnvironment.Name(ModelingEnvironment.Read(doc))} =====");
                body(SolidEdgeConnector.Attach(app), doc, LoadParams());
                Log.Info($"===== FIM ({spec.Title}) =====");
            }
            catch (Exception ex) { Fail(spec.Title.ToLowerInvariant(), ex); }
        }

        /// <summary>
        /// Configuração do usuário (revisão A3, docs/REVISAO-AutoEDM.md): lida uma vez por
        /// sessão do add-in de %LOCALAPPDATA%\AutoEDM\config.json (criado com os defaults de
        /// sempre se ainda não existir). Prefixo do eletrodo, tabela de Ra e mapa de cor de
        /// queima passam a vir daqui em vez de fixos no código.
        /// </summary>
        private static AutoEdmConfig _config;
        private static AutoEdmConfig Config => _config ?? (_config = AutoEdmConfig.LoadOrCreateDefault());

        private static ElectrodeParams LoadParams() => Config.ToElectrodeParams();

        /// <summary>Novo <see cref="ElectrodeBuilder"/> já com a tabela de Ra e o mapa de cor
        /// desta configuração — sem isso, a detecção de queima e o cálculo de GAP usariam
        /// sempre a paleta de fábrica mesmo com um config.json customizado.</summary>
        private static ElectrodeBuilder NewBuilder(SolidEdgeConnector connector) =>
            new ElectrodeBuilder(connector, offsetPolicy: Config.BuildOffsetPolicy(), raColorMap: Config.BuildColorMap());

        /// <summary>
        /// Avisa (não bloqueia) quando o documento ativo NÃO é uma PEÇA — o Gravador quase
        /// sempre registra ação manual numa peça (fechar/costurar/estender superfície), e
        /// `Application.ActiveDocument` segue a janela do SE com FOCO no momento do clique: se
        /// a janela da MONTAGEM estiver na frente (em vez da peça) quando o usuário clica
        /// "Iniciar leitura" OU "Gravar log", o snapshot sai do documento errado e o diff dá
        /// "nada mudou" mesmo com features novas de verdade na peça (2026-07-17, log real: os
        /// dois cliques leram '14595.101_EDM.asm' Type=3 — a peça nunca foi vista). Pega o erro
        /// NA HORA em vez de só no fim, quando o trabalho manual já foi feito.
        /// </summary>
        private static bool ConfirmDocParaGravacao(dynamic doc, string acao)
        {
            int type = -1; string name = "?";
            try { type = (int)doc.Type; } catch { }
            try { name = (string)doc.Name; } catch { }
            if (type == 1) return true; // 1 = igPartDocument — caso normal, sem aviso

            string tipoDesc = type == 3 ? "uma MONTAGEM" : type == 2 ? "um DESENHO" : $"tipo {type}";
            var r = MessageBox.Show(
                $"O documento ativo agora é {tipoDesc} ('{name}'), não uma PEÇA.\n\n" +
                "O Gravador normalmente registra ações numa PEÇA (fechar/costurar/estender superfície de queima). " +
                "Se a janela da peça não estiver em foco no SE neste clique, a gravação sai vazia ou compara o documento errado.\n\n" +
                $"Trocar para a janela da peça e clicar de novo é o mais seguro. Continuar mesmo assim ({acao})?",
                "AutoEDM — Gravador", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            return r == DialogResult.Yes;
        }

        private static void Fail(string what, Exception ex)
        {
            Log.Error($"Falha ao {what}.", ex);
            string logPath = AddInSession.LogPath;
            string detail = string.IsNullOrEmpty(logPath)
                ? "Detalhes técnicos no log em %LOCALAPPDATA%\\AutoEDM\\logs."
                : $"Detalhes técnicos no log:\n{logPath}";
            MessageBox.Show($"Não foi possível {what}.\n\n{detail}", "AutoEDM — erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
