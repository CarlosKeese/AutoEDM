using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Model;
using AutoEDM.Selection;

namespace AutoEDM.Electrode
{
    /// <summary>Parâmetros do botão "Criar Base" (ambiente de PEÇA).</summary>
    public sealed class BlockOverSurfacesOptions
    {
        /// <summary>Material do eletrodo (filtra o catálogo de blanks). Default "Cobre".</summary>
        public string Material { get; set; } = "Cobre";

        /// <summary>Blank/uso escolhido no pop-up (em pé ou deitado c/ corte). Null = auto (o mais compacto).</summary>
        public BlankChoice ChosenBlank { get; set; }

        /// <summary>Comprimento máximo de corte da barra (mm) — a "medida variável". Default 500.</summary>
        public double BarMaxLengthMm { get; set; } = 500.0;

        /// <summary>Espaço (mm) entre o TOPO das superfícies e a BASE do bloco — o controle
        /// "aumentar o espaço". Default 0 (Carlos, 2026-07-17): esse espaço só fazia sentido
        /// como folga para o "Unir superfícies" ESTENDER a superfície até o bloco; enquanto
        /// esse estender não é automatizado, deixar espaço só cria um vão solto — melhor a
        /// base tocar direto no topo da superfície (gap 0), pronta p/ unir sem precisar
        /// estender.</summary>
        public double GapMm { get; set; } = 0.0;

        /// <summary>Altura do bloco/holder (mm).</summary>
        public double BlockHeightMm { get; set; } = 15.0;

        /// <summary>
        /// SOBREMETAL do bloco por LADO (mm): o bloco ULTRAPASSA a pegada da queima para
        /// deixar material de usinagem (Carlos, 2026-07-15: "considerar um aumento de 0,5 no
        /// bloco para garantir sobremetal para usinagem" — o bloco vinha exatamente nos
        /// limites das superfícies). Entra no dimensionamento/corte do blank; a FAIXA continua
        /// contendo a pegada. Default 0,5 mm/lado.
        /// </summary>
        public double BlockOversizeMm { get; set; } = 0.5;

        /// <summary>Aplicar a fixação (furos M6+2×Ø4 se couberem, senão eixo no topo).</summary>
        public bool ApplyFixation { get; set; } = true;

        /// <summary>Padrão de fixação (diâmetros/profundidades/eixo).</summary>
        public FixationPattern Fixation { get; set; } = new FixationPattern();

        // -------- Faixa de medição (item 5, [[electrode-anatomy]]) --------

        /// <summary>Criar a FAIXA DE MEDIÇÃO (degrau menor + chanfro de orientação) sob o bloco.</summary>
        public bool AddMeasurementBand { get; set; } = true;

        /// <summary>Altura da faixa de medição (mm). Anatomia real = 5 mm.</summary>
        public double BandHeightMm { get; set; } = 5.0;

        /// <summary>Quanto a faixa é menor que o bloco, POR LADO (mm) — "um pouco menor que o blank".</summary>
        public double BandMarginMm { get; set; } = 0.5;

        /// <summary>Perna do chanfro 1×45° de orientação no canto X+ Y− (blank QUAD/RET); no
        /// blank REDONDO, a mesma medida vira a profundidade do FLAT de orientação em Y−
        /// (Carlos, 2026-07-17: a faixa redonda precisa de uma face chata voltada para Y−,
        /// em vez do canto chanfrado — não faz sentido chanfrar um canto que não existe).</summary>
        public double ChamferLegMm { get; set; } = 3.0;

        /// <summary>
        /// FECHAR SOZINHO os vãos laterais (X,Y) da superfície de queima, com "Limite"
        /// (<c>Constructions.SurfaceByBoundaries.Add</c>), um patch por contorno aberto — o passo
        /// que o Carlos fazia à mão antes de cada "Unir". Desligue para voltar ao comportamento
        /// antigo (só diagnosticar e bloquear).
        /// </summary>
        public bool AutoCloseSideGaps { get; set; } = true;

        /// <summary>
        /// Após unir, ALTERNAR para modelamento ORDENADO (item 7) — deixa a feature de união
        /// editável (o operador ajusta o offset/gap na árvore). 2 = igOrdered.
        /// </summary>
        public bool SwitchToOrdered { get; set; } = true;
    }

    /// <summary>Resultado do dimensionamento SEM modelar — alimenta o pop-up e o resumo ao vivo.</summary>
    public sealed class BlockOverSurfacesPlan
    {
        public bool SurfacesFound;
        public string SurfaceSource = "(nenhuma)";
        public int SurfaceFaceCount;

        public BoundingBox Footprint;
        public double FootprintXmm, FootprintYmm;
        public double FootprintCenterXmm, FootprintCenterYmm; // centro XY da PEGADA (pode estar deslocado da origem)
        public double CenterXmm, CenterYmm;         // centro do BLOCO/faixa/fixação = ORIGEM (0,0), p/ fixação/zero-máquina
        public double SurfacesTopZmm, SurfacesBottomZmm;

        public IReadOnlyList<BlankChoice> EligibleBlanks = new List<BlankChoice>();
        public BlankChoice ChosenBlank;
        public bool RoundBlank;
        public double BlockXmm, BlockYmm, BlockHmm;
        public double BandBaseZmm;                  // topo das superfícies + gap (base da FAIXA)
        public double BlockBaseZmm;                 // base do BLOCO = faixa (base+altura) OU só o gap se sem faixa
        public bool HasBand;                        // a faixa de medição entra no dimensionamento?

        public readonly List<string> Warnings = new List<string>();

        /// <summary>Texto de 1 parágrafo p/ o rótulo da janela.</summary>
        public string Summary()
        {
            if (!SurfacesFound) return "Nenhuma superfície encontrada. Selecione a superfície copiada e tente de novo.";
            string blk = ChosenBlank != null ? ChosenBlank.Describe() : "sem blank do catálogo (bloco = pegada / comprar material)";
            string orientKey = RoundBlank ? "flat em Y−" : "chanfro X+ Y−";
            string band = HasBand
                ? $"Faixa: Z {BandBaseZmm:0.0}→{BlockBaseZmm:0.0} mm (5 mm, gap {(BandBaseZmm - SurfacesTopZmm):0.0} mm acima da superfície) + {orientKey}\r\n"
                : "Faixa: (desligada)\r\n";
            string s =
                $"Pegada: {FootprintXmm:0.0} × {FootprintYmm:0.0} mm  (fonte: {SurfaceSource})\r\n" +
                $"Blank: {blk}\r\n" +
                band +
                $"Bloco: {BlockXmm:0.0} × {BlockYmm:0.0} × {BlockHmm:0.0} mm, parte de Z = {BlockBaseZmm:0.0} mm";
            if (Warnings.Count > 0) s += "\r\n⚠ " + string.Join("; ", Warnings);
            return s;
        }
    }

    /// <summary>Resultado da modelagem — inclui os handles p/ o Preview limpar.</summary>
    public sealed class BlockOverSurfacesResult
    {
        public BlockOverSurfacesPlan Plan;
        public bool BlockCreated, BandCreated, SurfacesOffset, SurfacesUnited, FixationApplied, SwitchedToOrdered;
        /// <summary>Vãos laterais (X,Y) fechados automaticamente com "Limite" nesta rodada.</summary>
        public int SideGapsPatched;
        /// <summary>Features criadas, na ordem de criação (o Cleanup apaga em ordem reversa).</summary>
        public readonly List<object> CreatedFeatures = new List<object>();
        /// <summary>Contagens ANTES do build (o Cleanup apaga o que passou disso, via doc RE-ADQUIRIDO —
        /// os handles morrem quando os furos desconectam a peça, então deletar por handle não basta).</summary>
        public int ModelsBaseline = -1;
        public int CopySurfacesBaseline = -1;
        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Cria um BLOCO sobre as superfícies de queima JÁ COPIADAS (manualmente pelo Carlos)
    /// numa PEÇA (.par), estende as superfícies até o bloco, fecha-as e une ao bloco —
    /// um sólido único = bloco em cima + forma embaixo. Opera no documento de PEÇA
    /// ativo (não na montagem), então NÃO precisa da cópia inter-part (bloqueada por COM).
    ///
    /// Reusa a receita validada de bloco (<see cref="BlankModeler"/>), o catálogo de blanks
    /// (<see cref="StandardBlankLibrary"/>) e a leitura de bbox de face
    /// (<see cref="FaceGeometry"/>). As operações de SUPERFÍCIE (estender/fechar/unir) usam
    /// APIs do SE ainda não exercitadas neste projeto — por isso a 1ª execução emite um
    /// PROBE de introspecção (uma vez) para confirmar as assinaturas antes de ligar as
    /// chamadas definitivas.
    /// </summary>
    public sealed class SurfaceBlockBuilder
    {
        private static bool _apiProbed;
        private readonly IBlankLibrary _blanks;

        public SurfaceBlockBuilder(IBlankLibrary blanks = null)
        {
            _blanks = blanks ?? new StandardBlankLibrary();
        }

        // ================================================================= PLAN

        /// <summary>Dimensiona (sem modelar): pegada, blanks elegíveis, blank escolhido e dims do bloco.</summary>
        public BlockOverSurfacesPlan Plan(dynamic partDoc, BlockOverSurfacesOptions opt)
        {
            opt = opt ?? new BlockOverSurfacesOptions();
            var plan = new BlockOverSurfacesPlan();

            var faces = CollectSurfaceFaces(partDoc, out string source);
            plan.SurfaceSource = source;
            plan.SurfaceFaceCount = faces.Count;
            plan.SurfacesFound = faces.Count > 0;
            if (!plan.SurfacesFound)
            {
                plan.Warnings.Add("Nenhuma superfície de queima encontrada — selecione a superfície copiada (ou veja o log do probe).");
                return plan;
            }

            if (!TryFootprint(faces, out BoundingBox box))
            {
                plan.Warnings.Add("Não foi possível ler a bounding box das superfícies.");
                return plan;
            }

            // Caixa EXATA (GetExactRange) em toda a leitura de Z deste arquivo (2026-12-08): o GetRange
            // devolve caixa folgada — no EE03 do 15428.100 a borda da superfície estava em Z=2,5006 e o
            // GetRange dava 2,5429, então a faixa nascia 0,042 mm ACIMA da superfície e nunca encostava
            // nela ("quase nunca toca a ponto de eu conseguir unir", Carlos).
            // Rede de segurança (achado 2026-07-17): o bbox por-FACE perde qualquer face cuja
            // leitura de range falhe por completo (visto numa face curva sem Vertices) — isso
            // subestimou o topo real de uma superfície com calota/nariz arredondado, e a faixa de
            // medição saiu cortando 0,2mm DENTRO da geometria. O bbox do CORPO inteiro
            // (Body.GetRange) não depende de nenhuma face individual, então expande (nunca
            // encolhe) o bbox por-face com o range de cada item de superfície.
            foreach (var item in CollectSurfaceItems(partDoc))
            {
                if (!FaceGeometry.TryGetExactRangeMm(item, out double[] bmin, out double[] bmax)) continue;
                if (bmin[0] < box.MinX) box.MinX = bmin[0]; if (bmax[0] > box.MaxX) box.MaxX = bmax[0];
                if (bmin[1] < box.MinY) box.MinY = bmin[1]; if (bmax[1] > box.MaxY) box.MaxY = bmax[1];
                if (bmin[2] < box.MinZ) box.MinZ = bmin[2]; if (bmax[2] > box.MaxZ) box.MaxZ = bmax[2];
            }

            // A faixa apoia no ponto MAIS BAIXO da borda (rim) da superfície quando a borda está no topo e
            // varia pouco (2026-12-08). Apoiar no topo da caixa deixava fresta: no EE03 do 15428.100 a borda
            // plana estava em 2,5000 e a caixa exata em 2,5006 (face curva passando da borda); no EE05 a
            // borda ia de 8,1228 a 8,1409 (degrau de 0,018 mm num canto) e o bloco nascia em 8,1409. Com a
            // base no ponto mais baixo o bloco cobre o rim inteiro — entra no máximo RimDipMm na superfície,
            // o mesmo que estender a superfície à mão.
            double[] rim = RimZRangeMm(partDoc);
            if (rim != null && rim[1] >= box.MaxZ - RimSnapMm && rim[1] - rim[0] <= RimDipMm && rim[0] < box.MaxZ)
            {
                Log.Info($"Criar Base: faixa apoiada no ponto mais baixo da borda da superfície (Z={rim[0]:0.0000}; borda até {rim[1]:0.0000}, topo da caixa {box.MaxZ:0.0000}).");
                box.MaxZ = rim[0];
            }
            FillPlanFromBox(plan, box, opt);
            return plan;
        }

        /// <summary>
        /// Dimensiona a base para uma PEGADA informada (caixa em mm, no referencial da peça), sem
        /// depender de superfícies copiadas: é a entrada do "Criar Eletrodos" automático, em que a
        /// ponta do eletrodo já é um sólido e a caixa vem do plano. MaxZ = onde a faixa começa.
        /// </summary>
        public BlockOverSurfacesPlan PlanForFootprint(BoundingBox box, BlockOverSurfacesOptions opt, string source = "pegada informada")
        {
            opt = opt ?? new BlockOverSurfacesOptions();
            var plan = new BlockOverSurfacesPlan { SurfaceSource = source, SurfacesFound = true };
            FillPlanFromBox(plan, box, opt);
            return plan;
        }

        private void FillPlanFromBox(BlockOverSurfacesPlan plan, BoundingBox box, BlockOverSurfacesOptions opt)
        {
            plan.Footprint = box;
            plan.FootprintXmm = box.SizeX;
            plan.FootprintYmm = box.SizeY;
            plan.FootprintCenterXmm = (box.MinX + box.MaxX) / 2.0; // centro da PEGADA (pode estar deslocado)
            plan.FootprintCenterYmm = (box.MinY + box.MaxY) / 2.0;
            // O bloco/faixa/fixação são CENTRADOS NA ORIGEM da peça (0,0) — a referência de
            // fixação / zero-máquina (Carlos, 2026-07-16: bloco fora do centro em X,Y gera
            // problema de fabricação), NÃO no centro da pegada.
            plan.CenterXmm = 0.0;
            plan.CenterYmm = 0.0;
            plan.SurfacesTopZmm = box.MaxZ;
            plan.SurfacesBottomZmm = box.MinZ;

            // Formas de usar o blank — EM PÉ (altura livre) ou DEITADO (corte da barra vira a
            // pegada, altura = seção). O pop-up escolhe; auto = o mais compacto.
            double footLong = Math.Max(box.SizeX, box.SizeY);
            double footShort = Math.Min(box.SizeX, box.SizeY);

            // O blank é escolhido/cortado para a pegada + 2·crescimento por lado, satisfazendo
            // as DUAS regras: (a) o BLOCO ultrapassa a pegada por BlockOversizeMm — sobremetal
            // de usinagem (Carlos, 2026-07-15: o bloco vinha exatamente nos limites das
            // superfícies); (b) a FAIXA (bloco − 2·margem) CONTÉM a pegada (Carlos: "elas
            // precisam estar dentro da faixa"). Crescimento = o MAIOR entre sobremetal e margem
            // da faixa → bloco ⩾ pegada + 2·sobremetal e faixa ⩾ pegada.
            double bandM = opt.AddMeasurementBand ? opt.BandMarginMm : 0.0;
            double growPerSide = Math.Max(opt.BlockOversizeMm, bandM);
            // needBox CENTRADO NA ORIGEM cobrindo a pegada: meia-largura = distância da origem à
            // borda MAIS LONGE da pegada + crescimento. Assim o bloco centrado em (0,0) contém a
            // queima mesmo deslocada da origem (Carlos, 2026-07-16). Pegada centrada → igual ao antigo.
            double halfX = Math.Max(Math.Abs(box.MinX), Math.Abs(box.MaxX)) + growPerSide;
            double halfY = Math.Max(Math.Abs(box.MinY), Math.Abs(box.MaxY)) + growPerSide;
            BoundingBox needBox = new BoundingBox
            {
                MinX = -halfX, MaxX = halfX,
                MinY = -halfY, MaxY = halfY,
                MinZ = box.MinZ, MaxZ = box.MaxZ
            };
            plan.EligibleBlanks = _blanks.BlankChoices(needBox, opt.Material, opt.BarMaxLengthMm, opt.BandHeightMm);

            BlankChoice choice = opt.ChosenBlank ?? plan.EligibleBlanks.FirstOrDefault();
            plan.ChosenBlank = choice;

            if (choice == null)
            {
                plan.Warnings.Add($"Pegada {footLong:0.0}×{footShort:0.0} mm não cabe em nenhuma barra de '{opt.Material}' (nem cortada) — comprar material (bloco cru = pegada + faixa).");
                plan.RoundBlank = false;
                plan.BlockXmm = needBox.SizeX; // pegada + 2·margem da faixa (faixa contém a pegada)
                plan.BlockYmm = needBox.SizeY;
                plan.BlockHmm = opt.BlockHeightMm;
            }
            else
            {
                plan.RoundBlank = choice.Round;
                plan.BlockXmm = choice.BlockXmm;
                plan.BlockYmm = choice.BlockYmm;
                // Altura: DEITADO impõe a altura da seção (contém faixa + bloco); EM PÉ = livre (param do usuário).
                plan.BlockHmm = choice.TotalHeightMm.HasValue
                    ? Math.Max(choice.TotalHeightMm.Value - (opt.AddMeasurementBand ? opt.BandHeightMm : 0.0), 3.0)
                    : opt.BlockHeightMm;
            }

            // Empilhamento em Z (Carlos, Log 2026-07-14): topo das superfícies → AFASTAMENTO
            // (gap) → FAIXA de medição (5 mm) → BLOCO (parte do topo da faixa). Sem faixa, o
            // bloco parte direto do gap. A faixa é modelada a partir da base (gap acima da
            // superfície); o bloco é levantado pela altura da faixa.
            plan.HasBand = opt.AddMeasurementBand;
            plan.BandBaseZmm = box.MaxZ + opt.GapMm;
            plan.BlockBaseZmm = plan.BandBaseZmm + (plan.HasBand ? opt.BandHeightMm : 0.0);
        }

        // ================================================================ BUILD

        /// <summary>
        /// Modela: bloco + faixa + offset/estende/une as superfícies + fixação. Devolve os
        /// handles p/ Preview. <paramref name="preview"/>=true mantém a peça em SÍNCRONO (para
        /// re-preview/Cancel deletarem fácil); a troca para ORDENADO (item 7) só ocorre no
        /// build FINAL (OK) — ver <see cref="FinalizeToOrdered"/>.
        /// </summary>
        public BlockOverSurfacesResult Build(dynamic partDoc, BlockOverSurfacesOptions opt, bool preview = false)
        {
            opt = opt ?? new BlockOverSurfacesOptions();
            var result = new BlockOverSurfacesResult();

            ProbeSurfaceApi(partDoc); // 1ª vez: loga a API de superfície p/ confirmar as assinaturas

            var plan = Plan(partDoc, opt);
            result.Plan = plan;
            foreach (var w in plan.Warnings) { Log.Warn(w); result.Warnings.Add(w); }
            if (!plan.SurfacesFound) return result;
            return BuildOnPlan(partDoc, opt, plan, preview, result);
        }

        /// <summary>
        /// Modela bloco + faixa + fixação para um plano já pronto (de <see cref="Plan"/> ou de
        /// <see cref="PlanForFootprint"/>). Com <paramref name="preview"/> a peça fica em síncrono.
        /// </summary>
        public BlockOverSurfacesResult BuildOnPlan(dynamic partDoc, BlockOverSurfacesOptions opt, BlockOverSurfacesPlan plan,
            bool preview, BlockOverSurfacesResult result = null)
        {
            opt = opt ?? new BlockOverSurfacesOptions();
            result = result ?? new BlockOverSurfacesResult { Plan = plan };

            Log.Info($"Criar Base: pegada {plan.FootprintXmm:0.0}×{plan.FootprintYmm:0.0} mm, centro da pegada " +
                     $"({plan.FootprintCenterXmm:0.0},{plan.FootprintCenterYmm:0.0}), topo Z={plan.SurfacesTopZmm:0.0}; " +
                     $"blank {(plan.ChosenBlank?.Describe() ?? "(cru=pegada)")}; " +
                     $"bloco {plan.BlockXmm:0.0}×{plan.BlockYmm:0.0}×{plan.BlockHmm:0.0} CENTRADO NA ORIGEM (0,0), base Z={plan.BlockBaseZmm:0.0} " +
                     $"(gap {opt.GapMm:0.0}, sobremetal {opt.BlockOversizeMm:0.0}/lado).");

            // Baselines p/ o Cleanup (apaga o que passar disto, via doc re-adquirido).
            result.ModelsBaseline = ModelsCount(partDoc);
            result.CopySurfacesBaseline = CopySurfacesCount(partDoc);

            // (1) BLOCO — base do bloco = topo das superfícies + gap (lift a partir da origem).
            try
            {
                object ext = plan.RoundBlank
                    ? (object)BlankModeler.CreateCylinder(partDoc, plan.BlockXmm, plan.BlockHmm, 1, 2, plan.BlockBaseZmm, plan.CenterXmm, plan.CenterYmm)
                    : (object)BlankModeler.CreateBox(partDoc, plan.BlockXmm, plan.BlockYmm, plan.BlockHmm, 1, 2, plan.BlockBaseZmm, plan.CenterXmm, plan.CenterYmm);
                if (ext != null) result.CreatedFeatures.Add(ext);
                result.BlockCreated = true;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao criar o bloco.", ex);
                result.Warnings.Add("bloco: " + ex.GetBaseException().Message);
                return result; // sem bloco não há o que estender/unir
            }

            // Agora que existe um sólido (o bloco), sonda as operações de UNIR/estender que
            // só aparecem no Model (Replace Face, booleana, Thicken) — 1x, para ligar o
            // passo definitivo de "unir superfícies ao bloco" no próximo run.
            ProbeModelApi(partDoc);

            // (1b) FAIXA DE MEDIÇÃO (item 5): degrau menor + orientação, sob o bloco (topo da
            // faixa = base do bloco). Funde com o bloco (protrusão). Blank QUAD/RET -> faixa
            // retangular + chanfro no canto X+ Y−; blank REDONDO -> faixa REDONDA + flat em Y−
            // (Carlos, 2026-07-17: a faixa precisa acompanhar a forma do blank).
            if (opt.AddMeasurementBand)
            {
                try
                {
                    object band = plan.RoundBlank
                        ? BlankModeler.AddMeasurementBandRound(partDoc, plan.BlockXmm,
                            plan.BlockBaseZmm, opt.BandHeightMm, opt.BandMarginMm, opt.ChamferLegMm,
                            plan.CenterXmm, plan.CenterYmm)
                        : BlankModeler.AddMeasurementBand(partDoc, plan.BlockXmm, plan.BlockYmm,
                            plan.BlockBaseZmm, opt.BandHeightMm, opt.BandMarginMm, opt.ChamferLegMm,
                            plan.CenterXmm, plan.CenterYmm);
                    if (band != null) { result.CreatedFeatures.Add(band); result.BandCreated = true; }
                }
                catch (Exception ex) { Log.Warn("Faixa de medição (bloco preservado): " + ex.GetBaseException().Message); }
            }

            // (2) O trabalho de SUPERFÍCIE (engrossar/unir a queima ao bloco) foi ISOLADO num
            // botão separado ("Unir superfícies", CmdUnirSuperficies) — Carlos, 2026-07-15: o
            // thicken rodando aqui, ao falhar, ENVENENAVA o doc e derrubava os furos (todos E_FAIL).
            // Este botão faz só o que funciona bem: bloco + faixa + fixação. Ver [[autoedm-decisions]].

            // (3) FIXAÇÃO (Carlos: incluir).
            if (opt.ApplyFixation)
            {
                try
                {
                    double blockTopZ = plan.BlockBaseZmm + plan.BlockHmm;
                    if (BlankModeler.FixationHolesFit(plan.BlockXmm, plan.BlockYmm, opt.Fixation))
                    {
                        Log.Info("Fixação por FUROS (M6 + 2×Ø4).");
                        var holes = BlankModeler.AddFixationHoles(partDoc, plan.BlockXmm, plan.BlockYmm, plan.BlockHmm,
                            plan.BlockBaseZmm, opt.Fixation, plan.CenterXmm, plan.CenterYmm);
                        if (holes != null) result.CreatedFeatures.AddRange(holes);
                    }
                    else
                    {
                        Log.Info($"Furos não cabem no bloco {plan.BlockXmm:0.0}×{plan.BlockYmm:0.0} — EIXO no topo.");
                        object shaft = BlankModeler.AddShaft(partDoc, plan.BlockXmm, plan.BlockYmm, blockTopZ,
                            opt.Fixation, plan.CenterXmm, plan.CenterYmm);
                        if (shaft != null) result.CreatedFeatures.Add(shaft);
                    }
                    result.FixationApplied = true;
                }
                catch (Exception ex) { Log.Warn("Fixação (bloco preservado): " + ex.GetBaseException().Message); }
            }

            // (4) ALTERNAR PARA ORDENADO (item 7) — só no build FINAL (OK); no preview a peça
            // fica em síncrono para o re-preview/Cancel deletarem fácil.
            if (!preview) FinalizeToOrdered(partDoc, result, opt);

            Log.Info($"Concluído: bloco={result.BlockCreated}, faixa={result.BandCreated}, " +
                     $"ordenado={result.SwitchedToOrdered}, fixação={result.FixationApplied}. " +
                     $"Features criadas: {result.CreatedFeatures.Count}.");
            return result;
        }

        // ============================================================== CLEANUP

        /// <summary>
        /// Apaga a geometria de um preview — usado no re-preview e no Cancel. Os handles das
        /// features criadas antes dos furos ficam DESCONECTADOS (os furos re-adquirem o doc e
        /// o AddSync desconecta o proxy anterior), então deletar por handle NÃO basta. Solução:
        /// RE-ADQUIRE o documento fresco de Application.ActiveDocument e apaga tudo que passou
        /// das baselines (Models = bloco+faixa+furos; CopySurfaces = superfície criada), em
        /// ordem reversa, com o doc vivo.
        /// </summary>
        public void Cleanup(dynamic partDoc, BlockOverSurfacesResult result)
        {
            if (result == null) return;

            dynamic doc = null;
            try { doc = partDoc?.Application?.ActiveDocument; } catch { }
            if (doc == null) doc = partDoc;
            if (doc == null) { result.CreatedFeatures.Clear(); return; }

            int ok = 0, fail = 0;
            ok += DeleteBeyond(SafeCollection(() => doc.Models), result.ModelsBaseline, "Model (sólido)", ref fail);
            ok += DeleteBeyond(SafeCollection(() => doc.Constructions.CopySurfaces), result.CopySurfacesBaseline, "CopySurface", ref fail);

            result.CreatedFeatures.Clear();
            result.BlockCreated = result.BandCreated = result.SurfacesOffset =
                result.SurfacesUnited = result.FixationApplied = result.SwitchedToOrdered = false;
            Log.Info($"Preview limpo (doc re-adquirido): {ok} feature(s) removida(s)" + (fail > 0 ? $", {fail} falha(s)" : "") + ".");
        }

        private static object SafeCollection(Func<object> get) { try { return get(); } catch { return null; } }

        /// <summary>Apaga (ordem reversa) os itens da coleção COM com índice &gt; baseline.</summary>
        private static int DeleteBeyond(object collection, int baseline, string label, ref int fail)
        {
            if (collection == null || baseline < 0) return 0;
            int ok = 0;
            try
            {
                dynamic c = collection;
                int n = 0; try { n = (int)c.Count; } catch { }
                for (int i = n; i > baseline; i--)
                {
                    try { c.Item(i).Delete(); ok++; }
                    catch (Exception e) { fail++; Log.Warn($"Cleanup: {label}[{i}] não removido — {e.GetBaseException().Message}"); }
                }
            }
            catch { }
            return ok;
        }

        private static int CopySurfacesCount(dynamic partDoc)
        {
            try { return (int)partDoc.Constructions.CopySurfaces.Count; } catch { return 0; }
        }

        // ============================================================ superfícies

        /// <summary>
        /// Junta as FACES das superfícies de queima já presentes na peça. Ordem de busca:
        /// (1) SelectSet — o usuário selecionou a superfície copiada antes de clicar;
        /// (2) Constructions.StitchSurfaces — a queima já fechada e costurada;
        /// (3) Constructions.CopySurfaces — a cópia manual mais comum. Cada item pode ser
        /// uma superfície/corpo (tem .Faces) ou já uma Face.
        /// </summary>
        private static List<object> CollectSurfaceFaces(dynamic partDoc, out string source)
        {
            var faces = new List<object>();

            int selN = 0, unreadable = 0;
            string firstErr = null;
            try
            {
                dynamic ss = partDoc.SelectSet;
                try { selN = (int)ss.Count; } catch { selN = 0; }
                for (int i = 1; i <= selN; i++)
                {
                    object item;
                    try { item = ss.Item(i); }
                    catch (Exception e) { unreadable++; firstErr = firstErr ?? e.GetBaseException().Message; continue; }
                    AddFacesFrom(item, faces);
                }
            }
            catch { }
            // Visto 2026-09-21: "2 face(s) via SelectSet (19 sel.)" — 17 itens sumiram aqui em silêncio.
            if (unreadable > 0)
                Log.Warn($"SelectSet: {unreadable}/{selN} item(ns) ilegível(is) em SelectSet.Item(i) — ignorado(s). 1º erro: {firstErr}");
            if (faces.Count > 0) { source = $"SelectSet ({selN} sel.)"; return faces; }

            // (2) A superfície COSTURADA: é a queima já tratada (cópia + 'Limite'), e a costura
            // consome as CopySurfaces — sem isto o "Criar Base" não achava nada depois que o
            // Carlos fechava e costurava a superfície (EE01 do 14973.102, 2026-10-19).
            int stN = 0;
            try
            {
                dynamic st = partDoc.Constructions.StitchSurfaces;
                try { stN = (int)st.Count; } catch { stN = 0; }
                for (int i = 1; i <= stN; i++)
                {
                    object item; try { item = st.Item(i); } catch { continue; }
                    AddFacesFrom(item, faces);
                }
            }
            catch { }
            if (faces.Count > 0) { source = $"StitchSurfaces ({stN})"; return faces; }

            int csN = 0;
            try
            {
                dynamic cs = partDoc.Constructions.CopySurfaces;
                try { csN = (int)cs.Count; } catch { csN = 0; }
                for (int i = 1; i <= csN; i++)
                {
                    object item; try { item = cs.Item(i); } catch { continue; }
                    AddFacesFrom(item, faces);
                }
            }
            catch { }
            if (faces.Count > 0) { source = $"CopySurfaces ({csN})"; return faces; }

            source = "(nenhuma)";
            return faces;
        }

        /// <summary>Os ITENS de superfície (não as faces) p/ o estender/costurar — SelectSet ou CopySurfaces.</summary>
        private static List<object> CollectSurfaceItems(dynamic partDoc)
        {
            var items = new List<object>();
            try
            {
                dynamic ss = partDoc.SelectSet;
                int n = 0; try { n = (int)ss.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object item; try { item = ss.Item(i); } catch { continue; }
                    if (HasFaces(item)) items.Add(item);
                }
            }
            catch { }
            if (items.Count > 0) return items;

            try
            {
                dynamic st = partDoc.Constructions.StitchSurfaces;
                int n = 0; try { n = (int)st.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object item; try { item = st.Item(i); } catch { continue; }
                    items.Add(item);
                }
            }
            catch { }
            if (items.Count > 0) return items;

            try
            {
                dynamic cs = partDoc.Constructions.CopySurfaces;
                int n = 0; try { n = (int)cs.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object item; try { item = cs.Item(i); } catch { continue; }
                    items.Add(item);
                }
            }
            catch { }
            return items;
        }

        /// <summary>Adiciona as faces de um item (superfície/corpo -> suas faces; senão o próprio item é uma Face).</summary>
        private static void AddFacesFrom(object item, List<object> acc)
        {
            if (item == null) return;
            try
            {
                dynamic d = item;
                dynamic fc = d.Faces[1]; // 1 = igQueryAll
                int count = (int)fc.Count;
                if (count > 0)
                {
                    for (int i = 1; i <= count; i++) acc.Add(fc.Item(i));
                    return;
                }
            }
            catch { /* não é superfície/corpo: cai p/ tratar como Face */ }
            acc.Add(item); // provavelmente já é uma Face
        }

        private static bool HasFaces(object item)
        {
            try { dynamic d = item; var _ = d.Faces[1].Count; return true; }
            catch { return false; }
        }

        private static bool TryFootprint(List<object> faces, out BoundingBox box)
        {
            box = new BoundingBox
            {
                MinX = double.MaxValue, MinY = double.MaxValue, MinZ = double.MaxValue,
                MaxX = double.MinValue, MaxY = double.MinValue, MaxZ = double.MinValue
            };
            bool any = false;
            foreach (var f in faces)
            {
                if (FaceGeometry.TryGetExactRangeMm(f, out double[] min, out double[] max))
                {
                    any = true;
                    box.MinX = Math.Min(box.MinX, min[0]); box.MaxX = Math.Max(box.MaxX, max[0]);
                    box.MinY = Math.Min(box.MinY, min[1]); box.MaxY = Math.Max(box.MaxY, max[1]);
                    box.MinZ = Math.Min(box.MinZ, min[2]); box.MaxZ = Math.Max(box.MaxZ, max[2]);
                }
            }
            return any;
        }

        /// <summary>
        /// Botão ISOLADO "Unir superfícies": une a superfície de queima (faces SELECIONADAS
        /// ou CopySurface existente) ao bloco → um sólido único, via o comando "Unir"
        /// (<c>Model.Unions.Add</c>) DIRETO na superfície crua, em SÍNCRONO — SEM costurar
        /// (Carlos, 2026-07-20: "Unir superfícies" estava tentando costurar as superfícies pra
        /// unir ao bloco, esse não é o recurso correto; o comando certo é só "Unir", no síncrono,
        /// não no ordenado — Costurar junta múltiplas superfícies numa só, "Unir" já é a booleana
        /// que funde a superfície ao sólido). SEPARADO do "Criar Base" porque o thicken, ao
        /// falhar, ENVENENA o doc e derruba a fixação (Carlos, 2026-07-15) — aqui o experimento
        /// de superfície fica isolado do fluxo (bloco+faixa+furos) que já funciona. Requer o
        /// BLOCO já criado (Models.Item(1)) e as faces de queima selecionadas na peça.
        /// </summary>
        public BlockOverSurfacesResult UniteSurfacesToBlock(dynamic partDoc, BlockOverSurfacesOptions opt)
        {
            opt = opt ?? new BlockOverSurfacesOptions();
            var result = new BlockOverSurfacesResult { Plan = new BlockOverSurfacesPlan() };
            result.ModelsBaseline = ModelsCount(partDoc);
            result.CopySurfacesBaseline = CopySurfacesCount(partDoc);

            ProbeModelApi(partDoc); // diagnóstico das ops reais do Model (Thicken/Unions/…)

            // Topo/fundo das superfícies (p/ o overshoot do thicken).
            var faces = CollectSurfaceFaces(partDoc, out string src);
            BoundingBox box = default(BoundingBox);
            if (faces.Count > 0 && TryFootprint(faces, out box))
            {
                result.Plan.SurfacesTopZmm = box.MaxZ; result.Plan.SurfacesBottomZmm = box.MinZ;
                Log.Info($"Unir superfícies: {faces.Count} face(s) de queima ({src}), topo Z={box.MaxZ:0.0} mm.");
            }
            else Log.Warn("Unir superfícies: sem faces de queima — selecione as faces na peça (ou tenha uma CopySurface).");
            result.Plan.BlockHmm = opt.BlockHeightMm;

            int mode0 = 1; try { mode0 = (int)partDoc.ModelingMode; } catch { }
            Log.Info($"Unir superfícies: ModelingMode = {mode0} (1=síncrono, 2=ordenado). " +
                     (opt.AutoCloseSideGaps
                        ? "Vãos laterais X,Y: FECHAMENTO AUTOMÁTICO ligado (um 'Limite' por contorno aberto)."
                        : "Vãos laterais X,Y: fechamento automático DESLIGADO — só diagnóstico."));

            TryExtendStitchUnite(partDoc, result.Plan, result, opt);
            return result;
        }

        // Processo de superfície (Carlos, 2026-07-20 — CORRIGE o processo de 2026-07-16/17
        // abaixo): diagnostica vãos VERTICAIS (X,Y, ainda fechados manualmente com "Limite") →
        // UNE direto ao bloco com o comando "Unir" (Model.Unions.Add), SEM costurar, em
        // SÍNCRONO. "Costurar" (StitchSurfaces) NÃO é o recurso certo aqui — junta múltiplas
        // superfícies numa só; o que fecha a superfície de queima ao bloco é a booleana "Unir"
        // agindo direto entre o sólido do bloco e a superfície crua (encostada nele, GapMm=0).
        //
        // SEPARADO do GAP/cor (Carlos, 2026-07-21): "Unir superfícies" só faz a união — quando
        // ela falha, o Carlos tem a opção de unir NA MÃO no SE (não precisa que o AutoEDM
        // consiga); o botão "Aplicar GAP" (<see cref="ApplyGapToUnitedSurfaces"/>) entra depois,
        // igual funcione o corpo mesclado tenha vindo daqui ou de uma união manual.
        //
        // FECHAMENTO AUTOMÁTICO DOS VÃOS (2026-09-02): o "Limite" que o Carlos fazia à mão entre
        // o diagnóstico e a união agora é tentado pelo código — <see cref="TryCloseSideGaps"/>
        // encadeia as arestas abertas em contornos (<see cref="OpenEdgeLoops"/>) e cria um
        // `SurfaceByBoundaries.Add` por vão. O patch nasce como superfície de construção SEPARADA,
        // então a CopySurface continua com as MESMAS arestas laminares — quem realmente fecha o
        // conjunto é a COSTURA (superfície + patches), e é a costura que vale re-diagnosticar.
        // Por isso a costura saiu de dentro de TryUniteToBlock e virou passo próprio aqui.
        private static void TryExtendStitchUnite(
            dynamic partDoc, BlockOverSurfacesPlan plan, BlockOverSurfacesResult result,
            BlockOverSurfacesOptions opt)
        {
            dynamic blockModel;
            try { blockModel = partDoc.Models.Item(1); }
            catch (Exception e) { Log.Warn("Unir: sem sólido do bloco — " + e.GetBaseException().Message); return; }

            // Face INFERIOR do bloco = alvo da extensão da superfície.
            object bottomFace = FindExtremePlanarFace(blockModel, false, out double blockBottomZmm);
            if (bottomFace == null) { Log.Warn("Unir: não achei a face inferior do bloco (alvo da extensão)."); return; }
            Log.Info($"Unir: face inferior do bloco em Z≈{blockBottomZmm:0.0}mm (alvo).");

            // Superfície de queima: usa a CopySurface existente OU cria uma das faces selecionadas.
            dynamic surf = GetBurnCopySurface(partDoc, out string surfSrc, out bool surfCreated);
            if (surf == null)
            {
                Log.Warn("Unir: sem superfície de queima (nem CopySurface, nem faces selecionadas). Selecione as faces de queima e rode de novo.");
                return;
            }
            if (surfCreated) result.CreatedFeatures.Add(surf);
            Log.Info($"Unir: superfície de queima = {surfSrc}.");

            // Costurar/anexar/booleana são operações SÍNCRONAS (e o patch de "Limite" também) —
            // força o modo ANTES de mexer em geometria, não só na hora de unir.
            AssertSynchronous(partDoc);

            OpenEdgeScan scan = CollectOpenEdges(surf);
            bool readyToUnite = DiagnoseOpenEdges(scan, blockBottomZmm, result, "diagnóstico", out List<OpenEdgeLoop> holes);

            var patches = new List<object>();
            if (!readyToUnite)
            {
                if (!opt.AutoCloseSideGaps)
                {
                    Log.Info("Unir: fechamento automático DESLIGADO (AutoCloseSideGaps=false) — feche com 'Limite' na peça e rode de novo.");
                    result.Warnings.Add("Regiões abertas e fechamento automático desligado — feche com 'Limite' e rode de novo.");
                    return;
                }

                result.SideGapsPatched = TryCloseHoles(partDoc, holes, patches);
                result.CreatedFeatures.AddRange(patches);

                if (patches.Count == 0)
                {
                    // Sem nenhum patch a costura não fecharia nada — e costurar CONSOME as
                    // superfícies de entrada, o que só atrapalharia a próxima tentativa manual.
                    if (holes.Count > 0)
                    {
                        Log.Warn("Unir: não consegui fechar nenhuma região aberta automaticamente — feche com 'Limite' na peça e rode de novo (nada foi alterado).");
                        result.Warnings.Add("Regiões abertas que o fechamento automático não resolveu — feche com 'Limite' (ver log) e rode de novo.");
                    }
                    return;
                }
            }

            // A costura consolida superfície + patches num corpo só; é ela que fecha de verdade.
            var intermediates = new List<object>();
            // Superfície que JÁ é uma costura e sem patch novo: costurar de novo não fecha nada.
            bool alreadyStitched = surfSrc.StartsWith("StitchSurface existente", StringComparison.Ordinal);
            dynamic tool = alreadyStitched && patches.Count == 0
                ? surf
                : TryConsolidateStitch(partDoc, surf, patches, intermediates);
            result.CreatedFeatures.AddRange(intermediates);

            if (!readyToUnite)
            {
                // Vale re-diagnosticar SÓ o que a costura produziu (na CopySurface crua as
                // arestas seguiriam laminares mesmo com os patches criados, ver nota acima).
                if (ReferenceEquals((object)tool, (object)surf))
                {
                    Log.Warn("Unir: os vãos foram fechados com 'Limite', mas a COSTURA falhou — os patches ficam na peça. " +
                             "Costure/una na mão no SE e use 'Aplicar GAP' depois.");
                    result.Warnings.Add($"{patches.Count} região(ões) fechada(s) com 'Limite', mas a costura falhou — termine a união na mão.");
                    return;
                }
                readyToUnite = DiagnoseOpenEdges(CollectOpenEdges(tool), blockBottomZmm, result, "após fechar + costurar", out List<OpenEdgeLoop> left);
                if (!readyToUnite)
                {
                    result.Warnings.Add($"Ainda há região(ões) aberta(s) depois de fechar {patches.Count} contorno(s) — ver log; feche o restante com 'Limite' e rode de novo.");
                    return;
                }
                Log.Info($"Unir: {patches.Count} região(ões) aberta(s) fechada(s) automaticamente — superfície pronta p/ unir.");
            }

            // A costura NOVA consome as superfícies de entrada: a original vira proxy morto
            // (0x80010114 — e até passá-la numa chamada `dynamic` derruba, porque o binder
            // inspeciona o objeto; EE01 do 14973.102, 2026-10-19). Só segue adiante se ela própria
            // for a ferramenta. O bloco é relido: houve recurso novo desde a leitura.
            object surfAlive = ReferenceEquals((object)tool, (object)surf) ? (object)surf : null;
            try { blockModel = partDoc.Models.Item(1); } catch { }
            bool united = TryUniteToBlock(partDoc, (object)blockModel, (object)tool, surfAlive);
            if (!united)
            {
                Log.Warn("Unir: União automática falhou — bloco/faixa/furos preservados, nada foi perdido. " +
                         "Pode unir NA MÃO no SE e usar 'Aplicar GAP' depois no corpo já mesclado.");
                return;
            }
            result.SurfacesUnited = true;
            Log.Info("Unir: superfície unida ao bloco ✓ — use 'Aplicar GAP' para o offset/cor/nome.");
        }

        /// <summary>
        /// Botão "Aplicar GAP" (Carlos, 2026-07-21): separado da união em si — roda tanto
        /// depois de um "Unir superfícies" bem-sucedido quanto depois de uma união MANUAL feita
        /// pelo Carlos direto no SE (o botão não precisa saber qual dos dois aconteceu). Aplica
        /// o offset de faísca (<see cref="TryApplyGapOffset"/>), pinta a cor do Ra
        /// (<see cref="TryPaintSurface"/>/<see cref="PaintFaces"/>), nomeia a feature
        /// (<see cref="TryNameGapFeature"/>) e grava/atualiza o Ra na variável da peça
        /// (<see cref="RaVariableStore"/> — usado depois por "Duplicar eletrodo").
        ///
        /// Fonte das faces de queima: (1) SELEÇÃO do usuário no corpo já mesclado (robusto —
        /// funciona igual após união automática ou manual, sem depender de nenhuma heurística de
        /// geometria); (2) se nada selecionado, cai no heurístico antigo (Z ≤ base do bloco no
        /// corpo mesclado) — só serve de atalho quando este botão roda LOGO depois de um "Unir
        /// superfícies" automático bem-sucedido na MESMA sessão.
        /// </summary>
        public BlockOverSurfacesResult ApplyGapToUnitedSurfaces(dynamic partDoc, RaGapPresets.Choice choice)
        {
            if (choice == null) throw new ArgumentNullException(nameof(choice));
            var result = new BlockOverSurfacesResult { Plan = new BlockOverSurfacesPlan() };

            dynamic blockModel;
            try { blockModel = partDoc.Models.Item(1); }
            catch (Exception e) { Log.Warn("Aplicar GAP: sem sólido na peça — " + e.GetBaseException().Message); return result; }

            List<object> burnFaces = CollectSurfaceFaces(partDoc, out string src);
            if (burnFaces.Count > 0)
            {
                Log.Info($"Aplicar GAP: {burnFaces.Count} face(s) de queima via {src}.");
            }
            else
            {
                object bottomFace = FindExtremePlanarFace(blockModel, false, out double blockBottomZmm);
                if (bottomFace != null)
                {
                    burnFaces = CollectBodyFacesAtOrBelowZ(blockModel, blockBottomZmm);
                    Log.Info($"Aplicar GAP: nada selecionado — {burnFaces.Count} face(s) via heurístico (Z ≤ {blockBottomZmm:0.0}mm, base do bloco).");
                }
            }
            if (burnFaces.Count == 0)
            {
                result.Warnings.Add("Nenhuma face de queima achada — selecione, no corpo já unido, as faces que vieram da superfície de queima e tente de novo.");
                Log.Warn("Aplicar GAP: " + result.Warnings[0]);
                return result;
            }

            // FaceOffsets só existe em modelagem ORDENADA (síncrono não permite reeditar o GAP
            // depois). ATÉ 2026-09-08 este trecho TROCAVA o documento para ordenado sozinho — e
            // era esse o bug do "Aplicar GAP no síncrono dá erro": as `burnFaces` acima já foram
            // lidas, e trocar o modo faz a SE reconstruir o corpo; da troca em diante toda
            // Face/Edge coletada antes é um proxy morto, e pintar/offsetar erra sem explicar.
            // Agora o comando EXIGE ordenado (o botão fica cinza no ambiente errado, ver
            // ElectrodeRibbon.Specs) e nunca troca nada.
            if (!ModelingEnvironment.Require(partDoc, ModelingEnv.Ordered, "Aplicar GAP"))
            {
                result.Warnings.Add("Troque a peça para modelagem ORDENADA no Solid Edge e clique de novo — " +
                                    "o GAP (Model.FaceOffsets) não existe em síncrono, e o AutoEDM não troca o " +
                                    "ambiente sozinho (a troca invalida as faces já selecionadas).");
                return result;
            }

            // A seleção pode trazer item que não é Face (visto em quase todo log: "1/N") — filtra
            // UMA vez aqui, para a pintura e o offset trabalharem sobre as mesmas faces.
            burnFaces = FaceColorPainter.OnlyFaces(burnFaces, "Aplicar GAP").ConvertAll(f => (object)f);
            if (burnFaces.Count == 0)
            {
                result.Warnings.Add("Nada na seleção é FACE — selecione as faces de queima (não o corpo/recurso) e tente de novo.");
                Log.Warn("Aplicar GAP: " + result.Warnings[result.Warnings.Count - 1]);
                return result;
            }

            FaceColorPainter.Paint(partDoc, burnFaces, choice.Color, choice.Ra);

            object offsetFeature = TryApplyGapOffset(burnFaces, choice, blockModel);
            if (offsetFeature != null) { result.CreatedFeatures.Add(offsetFeature); result.SurfacesOffset = true; }

            RaVariableStore.TryWrite(partDoc, choice.Ra);
            return result;
        }

        /// <summary>
        /// Une a superfície de queima ao SÓLIDO do bloco, em SÍNCRONO. NUNCA lança — se falhar,
        /// bloco/faixa/furos ficam intactos e o log dá o material p/ corrigir. Devolve TRUE se
        /// uniu (não há um "feature" novo pra devolver — ver CORREÇÃO #3 abaixo).
        ///
        /// CORREÇÃO 2026-07-20 #1 (Carlos): o botão estava tentando `StitchSurfaces` como HACK pra
        /// satisfazer o União (costurando a superfície + um patch sintético do rim) — esse NÃO é o
        /// recurso certo. O União roda em SÍNCRONO, sem alternar para Ordenado antes (só o GAP
        /// depois exige Ordenado — ver o chamador).
        ///
        /// CORREÇÃO #2: `Model.Unions.Add` (booleana ORDENADA) SEMPRE deu E_FAIL em síncrono, com
        /// alvo/ferramenta corretamente tipados (2 testes reais, log `082048`/`083010`).
        ///
        /// CORREÇÃO #3, com dado real (Carlos gravou o processo manual dele, log `083010`,
        /// 08:32:35): depois do "Unir" manual + GAP, NENHUMA feature nova de união/booleana
        /// apareceu em nenhuma coleção — a CopySurface original só passou a aparecer em
        /// `Model.Features` (antes só em `Constructions.CopySurfaces`). Bate com
        /// `Model.Attach(NumOfObjects, psaObjects, bAdd, fpcSide) -> void` (RETORNA void = não
        /// cria feature) — o "anexar" que o Carlos já tinha descrito (existe na UI, NÃO é feature
        /// registrada). `Model.BooleanFeatures.Add` (`Function=3`=`seBooleanUnite`) fica de
        /// FALLBACK. Ambos via `InvokeMember` (não cast/acesso dinâmico) porque nenhum dos dois
        /// está confirmado na PIA estática do projeto (`Interop.SolidEdge` 219.0.0, mais velha que
        /// o SE 223 rodando).
        ///
        /// CORREÇÃO #4 (log `092656`): (a) `Attach` deu `DISP_E_PARAMNOTOPTIONAL` — `fpcSide` NÃO
        /// é opcional (a sondagem não tem `[opt]` nesse parâmetro, ao contrário do `PlaneSide` do
        /// `BooleanFeatures`); tenta os 2 valores conhecidos de lado (`igRight=2`, `igLeft=1`,
        /// mesma convenção já usada em `BlankModeler`). (b) NESSA gravação, com uma superfície de
        /// 7 faces soltas (via SelectSet, não uma CopySurface pronta), o processo manual do Carlos
        /// (que "funciona perfeitamente") voltou a incluir `StitchSurfaces` — bate com
        /// [[real-edm-workflow]] ("...trata/fecha/costura → gera a base → anexa..."): costurar as
        /// PRÓPRIAS faces da superfície (sem patch de rim nenhum) consolida um CopySurface de
        /// várias faces soltas numa ÚNICA superfície coesa ANTES de anexar — diferente do HACK da
        /// CORREÇÃO #1 (que costurava com um patch sintético só pra enganar o União). Por isso essa
        /// costura de auto-consolidação volta como 1º passo, opcional (segue com a superfície crua
        /// se falhar).
        ///
        /// CORREÇÃO 2026-07-20 #5 (Carlos): "se o botão for usado no ordenado ele cria uma feature
        /// de costura apenas" — o documento pode chegar aqui JÁ em Ordenado (sobrou de um run
        /// anterior que trocou de modo p/ o GAP). `Attach` parece ser operação SÍNCRONA (mesmo
        /// padrão do `AddThickenFeature`, que virava no-op silencioso em peça síncrona quando a
        /// feature era só-Ordenada) — então força SÍNCRONO aqui, ANTES de costurar/anexar, mesmo
        /// que o doc já esteja em Ordenado; só volta pra Ordenado DEPOIS, para o GAP (ver chamador).
        ///
        /// CORREÇÃO 2026-07-21 (Carlos): "Anexar" (`Model.Attach`) na prática falha com frequência
        /// — inverteu a prioridade: `Model.BooleanFeatures.Add` (booleana REGISTRADA na árvore,
        /// `Function=3`=`seBooleanUnite`) agora é a 1ª tentativa (<see cref="TryUniteViaBooleanFeature"/>),
        /// `Attach` vira ALTERNATIVA só se a booleana falhar (<see cref="TryUniteViaAttach"/>). Também
        /// passou a CONFERIR o `.Status` da feature devolvida em vez de assumir sucesso só por não
        /// ter lançado — mesma armadilha do GAP (`FaceOffsets.AddEx`): a booleana pode "funcionar"
        /// (não lança) e ainda assim marcar a feature como FALHOU.
        /// </summary>
        private static bool TryUniteToBlock(dynamic partDoc, object blockModel, object tool,
            object surf)
        {
            AssertSynchronous(partDoc);

            object model = (object)blockModel;

            // SAFEARRAY(IDispatch) — precisa ser TIPADO, não `object[]` (vira SAFEARRAY(VARIANT) →
            // DISP_E_TYPEMISMATCH, achado no teste real 2026-07-20, log `091655`). `tool` pode ser
            // StitchSurface (se a costura funcionou) ou a CopySurface crua (se falhou).
            string toolType;
            System.Array tools = ToTypedSurfaceArray(new List<object> { (object)tool }, out toolType);
            if (tools == null || tools.Length == 0)
            {
                Log.Warn("Unir: ferramenta não tipável (nem StitchSurface, nem CopySurface, nem SurfaceByBoundary — E_NOINTERFACE).");
                return false;
            }

            bool united = TryUniteViaBooleanFeature(model, tools);
            if (!united)
            {
                Log.Warn("Unir: Model.BooleanFeatures.Add sem sucesso — tentando Model.Attach como alternativa.");
                united = TryUniteViaAttach(model, (object)tool, tools);
            }
            if (!united) return false;

            // As superfícies usadas como FERRAMENTA ficam como estão: nem excluídas, nem escondidas. O
            // Model.Attach põe o corpo da superfície DENTRO do sólido, então mexer nela mexe no sólido —
            // excluir a StitchSurface apagou a forma unida (log AutoEDM_20261208_094743, 11:10:43) e
            // escondê-la (Visible = false) ocultou o sólido inteiro (log AutoEDM_20261208_113220, 11:46:24).
            // Carlos, 2026-12-08.
            return true;
        }

        /// <summary>
        /// CONFERE que a peça está em modelagem SÍNCRONA antes de qualquer operação de
        /// superfície ("Limite", Costurar, Anexar, booleana) — nenhuma delas funciona em
        /// Ordenado. Até 2026-09-08 este método TROCAVA o modo (`ModelingMode = 1`); não troca
        /// mais. Trocar de ambiente no meio do caminho é o que deixava esboço órfão entre os
        /// dois ambientes e proxy de face morto — ver <see cref="ModelingEnvironment"/>. Quem
        /// impede o uso no ambiente errado é o botão (ElectrodeRibbon.Specs); aqui fica só o
        /// aviso no log, para quem chamar o núcleo por fora da ribbon.
        /// </summary>
        private static void AssertSynchronous(dynamic partDoc)
        {
            ModelingEnvironment.Require(partDoc, ModelingEnv.Synchronous, "Unir superfícies");
        }

        /// <summary>
        /// Costura de consolidação: junta a superfície de queima com os patches dos vãos
        /// (<see cref="TryCloseSideGaps"/>) num corpo de superfície só. Sem patch nenhum, é a
        /// mesma costura de sempre (consolida as próprias faces soltas da CopySurface — passo do
        /// processo manual do Carlos, ver CORREÇÃO #4 em <see cref="TryUniteToBlock"/>).
        /// Devolve a StitchSurface ou, se a costura falhar, a própria <paramref name="surf"/>.
        /// </summary>
        private static dynamic TryConsolidateStitch(dynamic partDoc, dynamic surf, List<object> patches,
            List<object> intermediates)
        {
            var pieces = new List<object> { (object)surf };
            if (patches != null) pieces.AddRange(patches);

            // StitchSurfaces.Add quer os CORPOS das superfícies, não as features (medido 2026-10-19
            // numa peça descartável: array de CopySurface — PIA ou IDispatch — dá E_NOINTERFACE;
            // array dos Body, OK). O array vai como SAFEARRAY(IDispatch) pela interface do próprio
            // IDispatch, que aceita qualquer mistura (costura do usuário + 'Limite' novos) e não
            // depende dos IIDs da PIA 219.
            var bodies = new List<object>();
            foreach (object piece in pieces)
            {
                object body = null;
                try { body = ((dynamic)piece).Faces[1].Item(1).Body; } catch { }
                if (body == null) { Log.Warn("Unir: uma das superfícies não deu o corpo (Face.Body) — costura não montada."); return surf; }
                bodies.Add(body);
            }

            try
            {
                AutoEDM.Com.IDispatchItem[] arr = AutoEDM.Com.DispatchArray.From(bodies);
                object stitchCol = (object)partDoc.Constructions.StitchSurfaces;
                object[] args = { arr.Length, arr, true, Type.Missing };
                var mod = new ParameterModifier(args.Length);
                mod[1] = true; // SurfaceArray é SAFEARRAY by-ref
                object stitched = stitchCol.GetType().InvokeMember("Add", BindingFlags.InvokeMethod,
                    null, stitchCol, args, new[] { mod }, CultureInfo.InvariantCulture, null);

                if (stitched == null) { Log.Warn("Unir: costura devolveu null — seguindo com a superfície crua."); return surf; }
                Log.Info($"Unir: {pieces.Count} superfície(s) costurada(s) pelos corpos ({FeatureStatusText(stitched)}).");
                return stitched;
            }
            catch (Exception e)
            {
                Log.Warn("Unir: costura de consolidação falhou (seguindo com a superfície crua) — " + e.GetBaseException().Message);
                return surf;
            }
        }

        /// <summary>
        /// Uma CopySurface nova com TODAS as faces das superfícies dadas — usada quando o array
        /// misto (CopySurface + SurfaceByBoundary) não pode ser tipado. Best-effort: devolve null
        /// e loga se não der.
        /// </summary>
        private static dynamic TryCopySurfaceOfAllFaces(dynamic partDoc, List<object> pieces)
        {
            var faces = new List<object>();
            foreach (object p in pieces) AddFacesFrom(p, faces);
            if (faces.Count == 0) { Log.Warn("Unir: superfície + patches não deram faces p/ a CopySurface de consolidação."); return null; }

            try
            {
                var col = (SolidEdgePart.CopySurfaces)partDoc.Constructions.CopySurfaces;
                System.Array farr = ToTypedFaceArray(faces);
                if (farr.Length == 0) return null;
                object copy = col.Add(farr.Length, ref farr, Type.Missing, Type.Missing);
                if (copy != null) Log.Info($"Unir: CopySurface de consolidação criada com {farr.Length} face(s) (superfície + patches).");
                return copy;
            }
            catch (Exception e)
            {
                Log.Warn("Unir: CopySurface de consolidação (superfície + patches) falhou — " + e.GetBaseException().Message);
                return null;
            }
        }

        /// <summary>
        /// Booleana "Unir" REGISTRADA na árvore — método PREFERIDO (Carlos, 2026-07-21: "Anexar"
        /// muitas vezes não funciona; o ideal é usar BooleanFeatures.Add). `Model.BooleanFeatures.Add
        /// (NumberOfTools:int, Tools:VARIANT, Function:seBooleanUnite=3, [opt]PlaneSide)` — assinatura
        /// CONFIRMADA no dump da typelib SE 2023 (`_IBooleanFeaturesAuto.Add`, 4 params + o [out] de
        /// retorno). Ao contrário do `Attach` (retorna void, sem feature nenhuma), isso cria uma
        /// `BooleanFeature` de verdade — dá p/ achar/nomear na árvore depois. Pega a coleção via
        /// `InvokeMember` (GetProperty), NÃO acesso dinâmico (`blockModel.BooleanFeatures`) — achado
        /// 2026-07-20 (log `091655`): o acesso dinâmico tenta QueryInterface p/ um tipo da PIA estática
        /// do projeto (`Interop.SolidEdge` 219.0.0, mais velha que o SE 223 rodando) e dá E_NOINTERFACE;
        /// `InvokeMember` passa direto pelo IDispatch ao vivo. CONFERE o `.Status` da feature devolvida
        /// (mesma armadilha do GAP — `AddEx` não lança em feature que falha, só marca `.Status`; aqui
        /// aplica-se o mesmo cuidado) — só conta como sucesso se o Status não vier FALHOU.
        /// </summary>
        private static bool TryUniteViaBooleanFeature(object model, System.Array tools)
        {
            const int seBooleanUnite = 3; // SolidEdgePart.BooleanFeatureConstants
            try
            {
                object boolFeatures = model.GetType().InvokeMember(
                    "BooleanFeatures", BindingFlags.GetProperty, null, model, null);
                object[] args = { tools.Length, tools, seBooleanUnite, Type.Missing };
                object feature = boolFeatures.GetType().InvokeMember(
                    "Add", BindingFlags.InvokeMethod, null, boolFeatures, args);
                string status = FeatureStatusText(feature);
                if (status == "FALHOU")
                {
                    Log.Warn("Unir: Model.BooleanFeatures.Add criou a feature, mas o Status voltou FALHOU — não conto como união bem-sucedida.");
                    return false;
                }
                Log.Info($"Unir: superfície UNIDA ao bloco (Model.BooleanFeatures.Add, seBooleanUnite) — Status {status}.");
                return true;
            }
            catch (Exception e)
            {
                // O tipo do array de ferramentas entra no log: o E_NOINTERFACE recorrente aqui
                // (que joga a união pro `Attach`) ainda não tem causa confirmada, e saber COM QUE
                // tipo ele acontece é o que falta pra fechar o diagnóstico numa rodada real.
                Log.Warn($"Unir: Model.BooleanFeatures.Add falhou (ferramenta = {tools.Length}× {tools.GetType().GetElementType()?.Name ?? "?"}) — " + e.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>
        /// "Anexar" (`Model.Attach`) — ALTERNATIVA (Carlos, 2026-07-21: deixou de ser a 1ª tentativa
        /// porque costuma falhar). Não cria feature registrada (retorna `void`) — se unir por aqui,
        /// não há o que nomear/conferir depois na árvore. `fpcSide` NÃO é opcional (achado
        /// 2026-07-20, log `092656`) — tenta os 2 valores conhecidos de lado.
        ///
        /// CORREÇÃO 2026-09-21 (sondagem ao vivo, peça EE03): o `Attach` quer o CORPO da
        /// superfície (`SolidEdgeGeometry.Body[]`), não o feature. Com o `StitchSurface[]` deu
        /// E_FAIL nos dois lados (igual ao log de 09-11); com o `Body[]` da MESMA superfície,
        /// na MESMA peça, anexou de primeira (fpcSide=2: corpo 20→37 faces, Z 6→0). O array do
        /// feature continua como segunda tentativa — foi com ele que o Attach passou em 09-10.
        /// </summary>
        private static bool TryUniteViaAttach(object model, object tool, System.Array featureTools)
        {
            object body = SurfBodyOf(tool);
            System.Array bodyTools = body != null ? ToTypedBodyArray(body) : null;
            if (bodyTools == null || bodyTools.Length == 0)
                Log.Warn("Unir: não li o Body da superfície (Faces.Item(1).Body) — tentando o Attach só com o feature.");

            var attempts = new List<KeyValuePair<string, System.Array>>();
            if (bodyTools != null && bodyTools.Length > 0) attempts.Add(new KeyValuePair<string, System.Array>("Body", bodyTools));
            attempts.Add(new KeyValuePair<string, System.Array>(featureTools.GetType().GetElementType()?.Name ?? "feature", featureTools));

            foreach (var attempt in attempts)
            {
                foreach (var side in new[] { 2 /* igRight */, 1 /* igLeft */ })
                {
                    try
                    {
                        // psaObjects é SAFEARRAY(IDispatch)* — by-ref, como no teste que anexou.
                        object[] attachArgs = { attempt.Value.Length, attempt.Value, true, side };
                        var mod = new ParameterModifier(attachArgs.Length);
                        mod[1] = true;
                        model.GetType().InvokeMember("Attach", BindingFlags.InvokeMethod, null, model, attachArgs,
                            new[] { mod }, CultureInfo.InvariantCulture, null);
                        Log.Info($"Unir: superfície ANEXADA ao bloco (Model.Attach com {attempt.Key}[], bAdd=true, fpcSide={side}).");
                        return true;
                    }
                    catch (Exception e) { Log.Warn($"Unir: Model.Attach com {attempt.Key}[] (fpcSide={side}) falhou — " + e.GetBaseException().Message); }
                }
            }
            return false;
        }

        /// <summary>
        /// GAP (offset de faísca) no sólido já unido — `Model.FaceOffsets.AddEx`. NÃO existe na
        /// PIA estática do projeto (Interop.SolidEdge.dll só tem o `Add` de 8 params — versão
        /// antiga do SDK) — por isso via `InvokeMember` direto no objeto COM vivo, igual
        /// `AddFiniteExtrudedProtrusion`. Valores confirmados 2026-07-17 pela leitura de volta de
        /// um offset real feito pelo Carlos na UI: FaceOffsetType=1
        /// (igFaceOffsetBySynchronousOffset), BlendRecreation=194 (igIgnoreBlends),
        /// AlongOrReverseVector=20 (igNormal), AlongOrReverseDirectionToKeyPoint=44 (igNone, sem
        /// keypoint). offsetDistance NEGATIVO em metros = encolhe. NUNCA lança — GAP é secundário
        /// à união (já concluída nesse ponto).
        ///
        /// CORREÇÃO 2026-07-20 (log `095906`): mesmo com faces REAQUIRIDAS FRESCAS do corpo já
        /// mesclado (não mais as antigas, capturadas antes do União), `AddEx` continua com
        /// `DISP_E_TYPEMISMATCH` idêntico — NÃO é staleness de face, é outro argumento. Como o
        /// `NumOfLiveRules=0` sugere "nenhum array", tenta primeiro com `LiveRules`/`LiveRulesOnOff`
        /// = `null` (SAFEARRAY nulo — mais idiomático em COM p/ "nenhum elemento" que um array
        /// TIPADO de tamanho 0) antes do array vazio; se as duas falharem, loga o TIPO .NET de cada
        /// argumento p/ o próximo round não precisar adivinhar de novo.
        /// </summary>
        internal static object TryApplyGapOffset(List<object> burnFaces, RaGapPresets.Choice choice, dynamic blockModel,
            int faceOffsetType = 1, int blendRecreation = 194)
        {
            double gapMm = choice.GapMm;
            System.Array farr = ToTypedFaceArray(burnFaces);
            if (farr.Length == 0) { Log.Warn("Unir (GAP): sem faces tipáveis — offset pulado."); return null; }

            object faceOffsets;
            try { faceOffsets = (object)blockModel.FaceOffsets; }
            catch (Exception e) { Log.Warn("Unir (GAP): Model.FaceOffsets inacessível — " + e.GetBaseException().Message); return null; }
            try { ComDiagnostics.LogSignatures(faceOffsets, "AddEx", "Add"); } catch { }

            double offsetM = -Units.MmToM(Math.Abs(gapMm));
            object lastArgs = null;
            Exception lastEx = null;
            // As 2 variantes de LiveRules (null vs array vazio tipado) deram o MESMO
            // DISP_E_TYPEMISMATCH no teste real 2026-07-20 (log `101852`) — não era isso. O dump
            // por-argumento do MESMO log revelou o real culpado: `arg[9]`/`arg[10]`
            // (ToReferenceEntity/ToKeyPoint) eram `null` PURO. Armadilha clássica do COM Interop:
            // um `null` cru num `object[]` passado a `Type.InvokeMember` vira VARIANT `VT_EMPTY`,
            // não `VT_DISPATCH` com ponteiro nulo — e um parâmetro `IDispatch` tipado (não VARIANT)
            // rejeita VT_EMPTY como tipo incompatível. Fix: `DispatchWrapper(null)` força o VARIANT
            // certo (`VT_DISPATCH`, ponteiro nulo) p/ "sem referência".
            object noRef = new DispatchWrapper(null);
            foreach (var liveRules in new[] { new object[] { new int[0], new bool[0] }, new object[] { null, null } })
            {
                object[] args =
                {
                    farr.Length, farr,
                    faceOffsetType,             // FaceOffsetType: 1 = igFaceOffsetBySynchronousOffset (padrão), 2 = igFaceOffsetByOffset
                    0, liveRules[0], liveRules[1], // NumOfLiveRules=0, sem regras ativas
                    blendRecreation,            // BlendRecreation: 194 = igIgnoreBlends (padrão), 193 = igRecreateBlends
                    20,                         // AlongOrReverseVector = igNormal
                    offsetM,                    // offsetDistance (m) — negativo encolhe
                    noRef, noRef,               // ToReferenceEntity, ToKeyPoint — sem referência
                    0.0,                        // DistanceFromKeyPoint
                    44                          // AlongOrReverseDirectionToKeyPoint = igNone
                };
                try
                {
                    object result = faceOffsets.GetType().InvokeMember(
                        "AddEx", BindingFlags.InvokeMethod, null, faceOffsets, args);
                    Log.Info($"Unir (GAP): offset {gapMm:0.00}mm aplicado (Ordenado — editável na árvore) — Status {FeatureStatusText(result)}.");
                    TryNameGapFeature(result, choice);
                    return result;
                }
                catch (Exception e)
                {
                    lastEx = e; lastArgs = args;
                    Log.Warn($"Unir (GAP): AddEx (LiveRules={(liveRules[0] == null ? "null" : "array vazio tipado")}) falhou — " + e.GetBaseException().Message);
                }
            }

            if (lastEx != null && lastArgs is object[] argsArr)
            {
                for (int i = 0; i < argsArr.Length; i++)
                    Log.Info($"  Unir (GAP) arg[{i}] = {(argsArr[i] == null ? "null" : argsArr[i].GetType().FullName)}");
            }
            return null;
        }

        /// <summary>
        /// Nomeia a feature do GAP na árvore (ex.: "GAP: 0,10 - Ra: 1,6") em vez de deixar o
        /// nome genérico "FaceOffset1" (Carlos, 2026-07-20). `FaceOffset.Name` tem `put` (dump
        /// confirma — não é só `DisplayName`, que é read-only), mas via `InvokeMember`
        /// (`BindingFlags.SetProperty`) em vez de acesso dinâmico — mesmo motivo do
        /// `BooleanFeatures` acima: `result` vem de outro `InvokeMember`, então não há garantia
        /// de que o binder dinâmico resolva pela mesma interface. NUNCA lança — nome é
        /// cosmético, não pode derrubar um GAP que já foi aplicado com sucesso.
        /// </summary>
        private static void TryNameGapFeature(object feature, RaGapPresets.Choice choice)
        {
            if (feature == null) return;
            string name = $"GAP: {choice.GapMm:0.00} - Ra: {choice.Ra:0.0}";
            try
            {
                feature.GetType().InvokeMember(
                    "Name", BindingFlags.SetProperty, null, feature, new object[] { name });
                Log.Info($"Unir (GAP): feature renomeada p/ \"{name}\".");
            }
            catch (Exception e) { Log.Warn($"Unir (GAP): renomear feature p/ \"{name}\" falhou (segue com o nome padrão) — " + e.GetBaseException().Message); }
        }

        /// <summary>
        /// Diagnóstico (Carlos): reporta as arestas ABERTAS (não-costuradas) da superfície de
        /// queima — as que pertencem a UMA só face (fronteira/laminar). Classifica em VERTICAIS
        /// (Z varia = vãos laterais X,Y, ainda fechados manualmente com "Limite" na peça antes de
        /// rodar) e horizontais (rim de topo/fundo — informativo só, o rim encostando no bloco
        /// (GapMm=0) é o que o comando "Unir" (booleana) espera; não precisa virar patch — ver
        /// <see cref="TryUniteToBlock"/>). Equivale a "Exibir Arestas Não-Costuradas". Não modela.
        /// Devolve TRUE se não há vãos VERTICAIS (X,Y).
        /// </summary>
        /// <summary>Até quanto a superfície pode passar do ponto mais alto da borda para a borda ainda contar como topo (mm).</summary>
        private const double RimSnapMm = 0.01;

        /// <summary>Variação máxima de Z da borda para a faixa apoiar no ponto mais baixo dela (mm).</summary>
        private const double RimDipMm = 0.05;

        /// <summary>
        /// (Z mín, Z máx) da borda (rim) da superfície de queima, mm, quando há uma só superfície e o rim é
        /// achado; null nos outros casos.
        /// </summary>
        private static double[] RimZRangeMm(dynamic partDoc)
        {
            try
            {
                List<object> items = CollectSurfaceItems(partDoc);
                if (items.Count != 1) return null;
                OpenEdgeScan scan = CollectOpenEdges((dynamic)items[0]);
                List<OpenEdgeSegment> segments = ToSegments(scan.Edges);
                if (segments.Count == 0) return null;
                OpenEdgeAnalysis a = OpenEdgeLoops.Analyze(segments, OpenEdgeLoops.DefaultJoinToleranceMm);
                if (a.Rim == null) return null;
                return new[] { a.Rim.ZMinMm, a.Rim.ZMaxMm };
            }
            catch (Exception e) { Log.Warn("Criar Base: borda da superfície não lida — " + e.GetBaseException().Message); return null; }
        }

        private static List<OpenEdgeSegment> ToSegments(List<OpenEdge> open)
        {
            var segments = new List<OpenEdgeSegment>();
            foreach (OpenEdge e in open)
            {
                if (e.StartMm == null || e.EndMm == null) continue;
                segments.Add(new OpenEdgeSegment
                {
                    Com = e.Com, StartMm = e.StartMm, EndMm = e.EndMm,
                    ZMinMm = e.MinMm[2], ZMaxMm = e.MaxMm[2], IsVertical = e.IsVertical,
                    MinMm = e.MinMm, MaxMm = e.MaxMm
                });
            }
            return segments;
        }

        private static bool DiagnoseOpenEdges(OpenEdgeScan scan, double blockBottomZmm,
            BlockOverSurfacesResult result, string phase, out List<OpenEdgeLoop> holes)
        {
            holes = new List<OpenEdgeLoop>();
            List<OpenEdge> open = scan.Edges;
            if (open.Count == 0)
            {
                // REGRESSÃO CORRIGIDA (2026-09-02): sem aresta classificável o diagnóstico é
                // INCONCLUSIVO, não um veto — quem decide se a geometria serve é a própria união.
                Log.Info($"Unir ({phase}): nenhuma aresta aberta classificada ({scan.Visited} visitada(s), {scan.UnknownFaceCount} sem contagem de faces) — seguindo para a união (base do bloco Z≈{blockBottomZmm:0.0}mm).");
                return true;
            }

            var segments = new List<OpenEdgeSegment>();
            int noEnds = 0;
            foreach (OpenEdge e in open)
            {
                if (e.StartMm == null || e.EndMm == null) { noEnds++; continue; }
                segments.Add(new OpenEdgeSegment
                {
                    Com = e.Com, StartMm = e.StartMm, EndMm = e.EndMm,
                    ZMinMm = e.MinMm[2], ZMaxMm = e.MaxMm[2], IsVertical = e.IsVertical,
                    MinMm = e.MinMm, MaxMm = e.MaxMm
                });
            }

            // Rim / furos / costura não fechada / contornos abertos (2026-10-19, EE01 do 14973.102):
            // a classificação antiga ("tem aresta vertical?") deixava um furo de pino no PISO como
            // "rim" e tratava pares coincidentes da costura como vão — e a união desistia nos dois.
            OpenEdgeAnalysis a = OpenEdgeLoops.Analyze(segments, OpenEdgeLoops.DefaultJoinToleranceMm);
            if (a.Rim != null) Log.Info($"  rim (boca, encosta no bloco): {a.Rim.Describe()}.");
            foreach (OpenEdgeLoop h in a.Holes) Log.Info($"  REGIÃO ABERTA a fechar: {h.Describe()}.");
            foreach (OpenEdgeLoop o in a.OpenLoops) Log.Info($"  contorno que NÃO fecha: {o.Describe()} (pontas a {o.GapMm:0.000} mm).");
            Log.Info($"Unir ({phase}): {open.Count} aresta(s) aberta(s) — rim {(a.Rim == null ? "não achado" : a.Rim.Segments.Count + " aresta(s)")}, " +
                     $"{a.Holes.Count} região(ões) a fechar, {a.SeamEdges.Count / 2} par(es) de costura não fechada, {a.OpenLoops.Count} contorno(s) aberto(s)" +
                     (noEnds > 0 ? $", {noEnds} sem extremidades" : "") + ".");

            bool ready = true;
            // O Attach precisa do rim EM CIMA da face do bloco; abaixo dela, falta estender (o
            // ExtendSurfaces via COM deu E_FAIL em síncrono — por ora é passo manual).
            if (a.Rim != null && a.Rim.ZMinMm < blockBottomZmm - 0.01)
            {
                // onde: a caixa XY das arestas do rim que ficam abaixo da base (no EE05 do 15428.100 era um
                // degrau de 0,018 mm num canto só — "abaixo da base" sem lugar não dizia onde estender)
                var low = a.Rim.Segments.Where(sg => sg.ZMinMm < blockBottomZmm - 0.01 && sg.MinMm != null && sg.MaxMm != null).ToList();
                string where = low.Count == 0 ? "" : string.Format(CultureInfo.InvariantCulture,
                    " em X {0:0.0}…{1:0.0}, Y {2:0.0}…{3:0.0} mm ({4} aresta(s))",
                    low.Min(sg => sg.MinMm[0]), low.Max(sg => sg.MaxMm[0]), low.Min(sg => sg.MinMm[1]), low.Max(sg => sg.MaxMm[1]), low.Count);
                string msg = $"O rim da superfície desce até Z≈{a.Rim.ZMinMm:0.000} mm{where}, abaixo da base do bloco (Z≈{blockBottomZmm:0.000} mm) — " +
                             "estenda o rim até o bloco ('Estender superfície') ali, ou recrie a base, que agora apoia no ponto mais baixo do rim.";
                Log.Warn("Unir: " + msg);
                result.Warnings.Add(msg);
            }
            if (a.SeamEdges.Count > 0)
            {
                string msg = $"{a.SeamEdges.Count / 2} par(es) de arestas coincidentes que a costura NÃO juntou (não é buraco) — " +
                             "refaça 'Costurar' com uma tolerância um pouco maior e rode de novo.";
                Log.Warn("Unir: " + msg);
                result.Warnings.Add(msg);
                ready = false;
            }
            if (a.OpenLoops.Count > 0)
                result.Warnings.Add($"{a.OpenLoops.Count} contorno(s) de arestas abertas que não fecham — ver log (linhas 'contorno que NÃO fecha').");
            if (a.Holes.Count > 0)
            {
                holes.AddRange(a.Holes);
                result.Warnings.Add($"{a.Holes.Count} região(ões) aberta(s) na superfície (ver log).");
                ready = false;
            }
            if (ready) Log.Info($"Unir: superfície fechada exceto o rim — pronta p/ unir ao bloco (base Z≈{blockBottomZmm:0.0}mm).");
            return ready;
        }

        /// <summary>
        /// Resultado da varredura das arestas: as abertas achadas + o que NÃO deu para ler. Os
        /// contadores importam tanto quanto a lista — "0 arestas abertas" pode significar
        /// "superfície fechada" ou "não consegui classificar nada", e o diagnóstico precisa
        /// distinguir os dois (ver <see cref="DiagnoseOpenEdges"/>).
        /// </summary>
        private sealed class OpenEdgeScan
        {
            public readonly List<OpenEdge> Edges = new List<OpenEdge>();
            public int Visited, UnknownFaceCount, NoRange, NoEndPoints;
        }

        /// <summary>Uma aresta ABERTA da superfície de queima + a geometria já lida do COM.</summary>
        private sealed class OpenEdge
        {
            public object Com;
            public double[] MinMm, MaxMm;     // bbox (mm)
            public double[] StartMm, EndMm;   // extremidades (mm) — null se GetEndPoints falhou
            public bool IsVertical;
        }

        /// <summary>
        /// Arestas ABERTAS (laminares) da superfície: as que pertencem a UMA só face. A
        /// CopySurface não expõe `.Body` (Log 2026-07-16), então varre as FACES (surf.Faces[1],
        /// que já funciona) e, de cada face, suas arestas — uma aresta de fronteira aparece UMA
        /// vez (sem dupla contagem); as internas (costuradas, 2 faces) aparecem 2× mas são
        /// filtradas por <see cref="EdgeFaceCount"/> != 1.
        /// </summary>
        private static OpenEdgeScan CollectOpenEdges(dynamic surf)
        {
            var scan = new OpenEdgeScan();
            var faces = new List<object>();
            AddFacesFrom((object)surf, faces);
            if (faces.Count == 0) { Log.Warn("Unir: a superfície não deu faces p/ analisar as arestas."); return scan; }

            const double zTol = 0.05; // mm — abaixo disso a aresta é "horizontal"
            var seenIds = new HashSet<int>();

            foreach (var f in faces)
            {
                dynamic fedges; try { fedges = ((dynamic)f).Edges; } catch { continue; }
                int ne = 0; try { ne = (int)fedges.Count; } catch { }
                for (int i = 1; i <= ne; i++)
                {
                    object e; try { e = fedges.Item(i); } catch { continue; }
                    scan.Visited++;
                    int nf = EdgeFaceCount(e);
                    if (nf < 0) { scan.UnknownFaceCount++; continue; }
                    if (nf != 1) continue;

                    // Rede contra dupla contagem quando o Edge.ID está disponível (aresta que
                    // apareça por 2 caminhos entraria 2× e quebraria o encadeamento do contorno).
                    int id;
                    if (TryEdgeId(e, out id) && !seenIds.Add(id)) continue;

                    double[] mn, mx;
                    if (!FaceGeometry.TryGetExactRangeMm(e, out mn, out mx)) { scan.NoRange++; continue; }

                    var oe = new OpenEdge
                    {
                        Com = e,
                        MinMm = mn,
                        MaxMm = mx,
                        IsVertical = (mx[2] - mn[2]) > zTol
                    };

                    double[] s, en; string err;
                    if (EdgeGeometry.TryGetEndPointsMm(e, out s, out en, out err)) { oe.StartMm = s; oe.EndMm = en; }
                    else scan.NoEndPoints++;

                    scan.Edges.Add(oe);
                }
            }

            Log.Info($"Unir: {faces.Count} face(s), {scan.Visited} aresta(s) visitada(s), {scan.Edges.Count} ABERTA(s)." +
                     (scan.UnknownFaceCount > 0 ? $" ({scan.UnknownFaceCount} sem contagem de faces)" : "") +
                     (scan.NoRange > 0 ? $" ({scan.NoRange} sem bbox)" : "") +
                     (scan.NoEndPoints > 0 ? $" ({scan.NoEndPoints} sem extremidades — não entram no fechamento automático)" : ""));
            return scan;
        }

        private static bool TryEdgeId(object edge, out int id)
        {
            id = 0;
            try { id = (int)((dynamic)edge).ID; return true; }
            catch { return false; }
        }

        /// <summary>
        /// Fecha as REGIÕES ABERTAS sozinho — o "Limite" que o Carlos fazia à mão antes de cada
        /// união. Os contornos já vêm classificados por <see cref="OpenEdgeLoops.Analyze"/>: um
        /// <c>Constructions.SurfaceByBoundaries.Add</c> por furo; o RIM (a boca, onde o bloco
        /// encosta) nunca entra — fechá-lo taparia a superfície de queima.
        ///
        /// Assinatura confirmada no dump da typelib SE 2023 (`_ISurfaceByBoundariesAuto.Add`):
        /// <c>Add(NumberOfEdges:int, [in,out] EdgesArray:SAFEARRAY(IDispatch), [opt]NumberOfExcludeEdges,
        /// [opt]ExcludeEdgesArray, [opt]Tangent) → SurfaceByBoundary</c>. Chamada por
        /// <c>InvokeMember</c> com <see cref="ParameterModifier"/> by-ref DE PROPÓSITO: a PIA
        /// estática (Interop.SolidEdge 219, mais velha que o SE 223) declara o array de arestas
        /// como `out Array&amp;` — parâmetro só-de-saída, que NÃO levaria as arestas para dentro
        /// da chamada. O by-ref do late binding serve para [in,out] e [out].
        ///
        /// NUNCA lança: qualquer vão que não feche vira log + aviso, e o caminho manual continua
        /// valendo (o Carlos fecha o resto com 'Limite' e roda de novo).
        /// </summary>
        private static int TryCloseHoles(dynamic partDoc, List<OpenEdgeLoop> holes, List<object> patches)
        {
            int patched = 0;
            foreach (OpenEdgeLoop loop in holes)
                if (TryPatchLoop(partDoc, loop, patches)) patched++;
            if (holes.Count > 0) Log.Info($"Unir: {patched}/{holes.Count} região(ões) aberta(s) fechada(s) com 'Limite'.");
            return patched;
        }

        /// <summary>Cria UM patch ("Limite") sobre o contorno. Devolve false (com log) se falhar.</summary>
        private static bool TryPatchLoop(dynamic partDoc, OpenEdgeLoop loop, List<object> patches)
        {
            object col;
            try { col = (object)partDoc.Constructions.SurfaceByBoundaries; }
            catch (Exception e) { Log.Warn("Unir: Constructions.SurfaceByBoundaries indisponível — " + e.GetBaseException().Message); return false; }

            // ARMADILHA do array `ref`: reusar o MESMO System.Array em duas chamadas corrompe a
            // segunda ("não foi possível converter argumento 0"). Um array NOVO por patch.
            var edges = new List<object>();
            foreach (OpenEdgeSegment s in loop.Segments) if (s.Com != null) edges.Add(s.Com);
            System.Array arr = ToTypedEdgeArray(edges);
            if (arr.Length == 0) { Log.Warn("Unir: as arestas do vão não expõem a interface Edge (E_NOINTERFACE) — patch não criado."); return false; }

            object patch = TryAddSurfaceByBoundary(col, arr, useExplicitOptionals: false);
            if (patch == null)
            {
                // 2ª tentativa com os opcionais EXPLÍCITOS: o `Attach` já mostrou que "opcional"
                // no dump nem sempre é opcional na prática (DISP_E_PARAMNOTOPTIONAL).
                patch = TryAddSurfaceByBoundary(col, ToTypedEdgeArray(edges), useExplicitOptionals: true);
            }
            if (patch == null) return false;

            string status = FeatureStatusText(patch);
            if (status == "FALHOU")
            {
                Log.Warn($"Unir: patch do vão criado mas com Status FALHOU ({loop.Describe()}) — apagando.");
                TryDeleteFeature(patch);
                return false;
            }
            patches.Add(patch);
            Log.Info($"Unir: vão fechado com 'Limite' ({arr.Length} aresta(s), Status {status}).");
            return true;
        }

        private static object TryAddSurfaceByBoundary(object col, System.Array edgeArr, bool useExplicitOptionals)
        {
            object[] args = useExplicitOptionals
                ? new object[] { edgeArr.Length, edgeArr, 0, new SolidEdgeGeometry.Edge[0], false }
                : new object[] { edgeArr.Length, edgeArr, Type.Missing, Type.Missing, Type.Missing };
            var mod = new ParameterModifier(args.Length);
            mod[1] = true; // EdgesArray é [in,out] — precisa ir by-ref, senão não entra na chamada
            try
            {
                return col.GetType().InvokeMember("Add", BindingFlags.InvokeMethod, null, col, args,
                    new[] { mod }, CultureInfo.InvariantCulture, null);
            }
            catch (Exception e)
            {
                Log.Warn($"Unir: SurfaceByBoundaries.Add ({(useExplicitOptionals ? "opcionais explícitos" : "opcionais omitidos")}) falhou — " + e.GetBaseException().Message);
                return null;
            }
        }

        /// <summary>Maior Z (mm) entre os corpos criados ALÉM da baseline (topo do corpo novo).</summary>
        private static double NewBodyMaxZmm(dynamic partDoc, int baselineCount)
            => NewBodyExtremeZmm(partDoc, baselineCount, wantMax: true);

        /// <summary>Menor Z (mm) entre os corpos criados ALÉM da baseline (fundo do corpo novo).</summary>
        private static double NewBodyMinZmm(dynamic partDoc, int baselineCount)
            => NewBodyExtremeZmm(partDoc, baselineCount, wantMax: false);

        private static double NewBodyExtremeZmm(dynamic partDoc, int baselineCount, bool wantMax)
        {
            double best = wantMax ? double.NegativeInfinity : double.PositiveInfinity;
            try
            {
                int n = ModelsCount(partDoc);
                for (int i = baselineCount + 1; i <= n; i++)
                {
                    dynamic m; try { m = partDoc.Models.Item(i); } catch { continue; }
                    double z = wantMax ? BodyMaxZmm(m) : BodyMinZmm(m);
                    best = wantMax ? Math.Max(best, z) : Math.Min(best, z);
                }
            }
            catch { }
            return best;
        }

        /// <summary>Maior/menor Z (mm) do corpo de um Model (varre as faces).</summary>
        private static double BodyMaxZmm(dynamic model) => BodyExtremeZmm(model, wantMax: true);
        private static double BodyMinZmm(dynamic model) => BodyExtremeZmm(model, wantMax: false);

        private static double BodyExtremeZmm(dynamic model, bool wantMax)
        {
            double best = wantMax ? double.NegativeInfinity : double.PositiveInfinity;
            try
            {
                dynamic faces = model.Body.Faces[1];
                int fn = 0; try { fn = (int)faces.Count; } catch { }
                for (int j = 1; j <= fn; j++)
                {
                    object f; try { f = faces.Item(j); } catch { continue; }
                    if (FaceGeometry.TryGetExactRangeMm(f, out double[] mn, out double[] mx))
                        best = wantMax ? Math.Max(best, mx[2]) : Math.Min(best, mn[2]);
                }
            }
            catch { }
            return best;
        }

        /// <summary>Apaga uma feature recém-criada (best-effort) — p/ desfazer o engrosso do lado errado.</summary>
        private static void TryDeleteFeature(object feature)
        {
            if (feature == null) return;
            try { ((dynamic)feature).Delete(); } catch { }
        }

        /// <summary>Nº de faces do corpo de um Model (p/ detectar se o engrosso fundiu nele).</summary>
        private static int BodyFaceCount(dynamic model)
        {
            try { dynamic faces = model.Body.Faces[1]; return (int)faces.Count; } catch { return -1; }
        }

        /// <summary>
        /// Nº de faces adjacentes a uma aresta: 1 = fronteira (aberta/não-costurada); 2 = costurada.
        ///
        /// CORREÇÃO 2026-09-21 (sondagem ao vivo, peça EE03): a `Edge` NÃO tem propriedade `Faces`
        /// — só o método `GetFaces([out] NumFaces, [out] Faces)`. A versão anterior lia `e.Faces`,
        /// que falhava SEMPRE: todo log do "Unir" dizia "N sem contagem de faces" e nenhuma aresta
        /// aberta jamais foi achada (o fechamento automático nunca rodou). O array de saída precisa
        /// ser TIPADO (`Face[]`): `object[]` vira SAFEARRAY(VARIANT) → DISP_E_TYPEMISMATCH.
        /// </summary>
        private static int EdgeFaceCount(object edge)
        {
            try
            {
                object[] args = { 0, new SolidEdgeGeometry.Face[0] };
                var mod = new ParameterModifier(2);
                mod[0] = true;
                mod[1] = true;
                edge.GetType().InvokeMember("GetFaces", BindingFlags.InvokeMethod, null, edge, args,
                    new[] { mod }, CultureInfo.InvariantCulture, null);
                return Convert.ToInt32(args[0], CultureInfo.InvariantCulture);
            }
            catch { return -1; }
        }

        /// <summary>
        /// Texto do Status de uma feature (se existir). CORREÇÃO 2026-07-20: o valor mágico
        /// antigo (`0x4877F5D6`) estava ERRADO — nunca batia com nada, então todo log dessa
        /// função sempre imprimia o hex cru em vez de "OK"/"FALHOU", escondendo o real
        /// resultado. O valor CERTO (`FeatureFailed` em `BlankModeler.cs`, decimal
        /// 1216476310/11): `igFeatureOK=1216476310=0x4881F496`,
        /// `igFeatureFailed=1216476311=0x4881F497` (achado revendo o log real `102744`: o GAP
        /// de 0,30mm/Ra 6,3 voltou 0x4881F497 = FALHOU, apesar do `AddEx` não ter lançado —
        /// SE não lança em feature que falha, só marca o Status).
        /// </summary>
        private static string FeatureStatusText(object feature)
        {
            if (feature == null) return "null";
            try
            {
                long s = Convert.ToInt64(((dynamic)feature).Status);
                switch (s)
                {
                    case 1216476310L: return "OK";
                    case 1216476311L: return "FALHOU";
                    case 1216476312L: return "AVISO";
                    case 1216476313L: return "SUPRIMIDA";
                    case 1216476314L: return "REVERTIDA (rolled back)";
                    default: return $"0x{s:X8}";
                }
            }
            catch { return "n/a"; }
        }

        /// <summary>Menor/maior face PLANAR do corpo (topo ou fundo) + seu Z (mm).</summary>
        private static object FindExtremePlanarFace(dynamic model, bool wantTop, out double zmm)
        {
            zmm = 0; object best = null;
            double bestZ = wantTop ? double.NegativeInfinity : double.PositiveInfinity;
            try
            {
                dynamic planar = model.Body.Faces[6]; // 6 = igQueryPlane
                int n = 0; try { n = (int)planar.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object f; try { f = planar.Item(i); } catch { continue; }
                    if (!FaceGeometry.TryGetExactRangeMm(f, out double[] mn, out double[] mx)) continue;
                    if (Math.Abs(mx[2] - mn[2]) > 0.01) continue; // face não-horizontal
                    double z = wantTop ? mx[2] : mn[2];
                    if (wantTop ? z > bestZ : z < bestZ) { bestZ = z; best = f; zmm = z; }
                }
            }
            catch (Exception e) { Log.Warn("Unir: FindExtremePlanarFace — " + e.GetBaseException().Message); }
            return best;
        }

        /// <summary>
        /// Faces do corpo do bloco (JÁ mesclado com a queima, pós-`Attach`) cujo Z MÁXIMO fica em
        /// ou abaixo de <paramref name="zMaxMm"/> (a base do bloco) — usado p/ REAQUIRIR as faces
        /// de queima DEPOIS do União: as referências capturadas ANTES (`surf.Faces`) ficam
        /// obsoletas porque a superfície original foi CONSUMIDA pelo `Attach` (achado 2026-07-20,
        /// log `094346`: `FaceOffsets.AddEx` deu `DISP_E_TYPEMISMATCH` usando as faces antigas).
        /// As faces do BLOCO em si (caixa/cilindro) ficam inteiramente ACIMA dessa linha, então não
        /// entram — só a geometria da queima (que ficava abaixo/na base) e agora é parte do mesmo
        /// corpo.
        /// </summary>
        private static List<object> CollectBodyFacesAtOrBelowZ(dynamic model, double zMaxMm, double tolMm = 0.05)
        {
            var faces = new List<object>();
            try
            {
                dynamic all = model.Body.Faces[1]; // 1 = igQueryAll
                int n = 0; try { n = (int)all.Count; } catch { }
                for (int i = 1; i <= n; i++)
                {
                    object f; try { f = all.Item(i); } catch { continue; }
                    if (!FaceGeometry.TryGetExactRangeMm(f, out double[] mn, out double[] mx)) continue;
                    if (mx[2] <= zMaxMm + tolMm) faces.Add(f);
                }
            }
            catch (Exception e) { Log.Warn("Unir: CollectBodyFacesAtOrBelowZ — " + e.GetBaseException().Message); }
            return faces;
        }

        /// <summary>
        /// A superfície de queima como CopySurface. Se a peça já tem uma, usa-a; SENÃO CRIA
        /// uma a partir das faces de queima SELECIONADAS (o Carlos seleciona as faces e clica —
        /// não precisa fazer Surface→Copy à mão). <paramref name="created"/>=true quando a
        /// criamos (o chamador rastreia p/ o Cleanup).
        /// </summary>
        ///
        /// CORREÇÃO 2026-09-21 (Teste.par, Carlos: "mesmo estendendo manualmente, o botão não
        /// uniu"): a superfície preparada à mão é uma StitchSurface (costura + Extend), e este
        /// método só conhecia CopySurface — sem nenhuma, COPIAVA as faces da seleção e tentava
        /// anexar a cópia, deitada exatamente em cima da original (Attach E_FAIL). No 2º clique
        /// reusava essa cópia e "unia" o duplicado, deixando a superfície do Carlos solta. A
        /// StitchSurface existente agora vem PRIMEIRO; anexar o Body dela uniu de primeira
        /// (14→27 faces).
        private static dynamic GetBurnCopySurface(dynamic partDoc, out string src, out bool created)
        {
            src = null; created = false;

            // (0) Superfície já costurada pelo Carlos — a ÚLTIMA é a mais recente.
            try
            {
                object ss = ((object)partDoc.Constructions).GetType().InvokeMember(
                    "StitchSurfaces", BindingFlags.GetProperty, null, (object)partDoc.Constructions, null);
                int n = Convert.ToInt32(ss.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, ss, null));
                if (n > 0)
                {
                    src = $"StitchSurface existente ({n}ª de {n})";
                    return ss.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, ss, new object[] { n });
                }
            }
            catch (Exception e) { Log.Warn("Unir: não li Constructions.StitchSurfaces — " + e.GetBaseException().Message); }

            // (1) Já existe uma CopySurface na peça?
            try
            {
                dynamic cs = partDoc.Constructions.CopySurfaces;
                int n = 0; try { n = (int)cs.Count; } catch { }
                if (n > 0) { src = $"CopySurface existente (de {n})"; return cs.Item(1); }
            }
            catch { }

            // (2) Senão, CRIA uma CopySurface das faces de queima selecionadas.
            var faces = CollectSurfaceFaces(partDoc, out string fsrc);
            if (faces.Count == 0) return null;
            try
            {
                var col = (SolidEdgePart.CopySurfaces)partDoc.Constructions.CopySurfaces;
                // O FaceArray é SAFEARRAY(IDispatch de Face): o array TEM de ser tipado
                // `SolidEdgeGeometry.Face[]` (object[] vira SAFEARRAY(VARIANT) → "não foi
                // possível converter argumento 2", Log 2026-07-15). Ver [[autoedm-decisions]].
                System.Array farr = ToTypedFaceArray(faces);
                if (farr.Length == 0)
                {
                    Log.Warn("Unir: as faces selecionadas não expõem a interface Face p/ criar a CopySurface automaticamente. " +
                             "CAMINHO CONFIÁVEL: faça 'Superfície → Copiar' nas faces de queima (cria a superfície de CONSTRUÇÃO) e rode o botão de novo — ele usa a CopySurface existente sem depender da seleção crua.");
                    return null;
                }
                object copy = col.Add(farr.Length, ref farr, Type.Missing, Type.Missing);
                if (copy != null)
                {
                    created = true;
                    src = $"CopySurface criada de {faces.Count} face(s) ({fsrc})";
                    return copy;
                }
            }
            catch (Exception e) { Log.Warn("Unir: criar CopySurface das faces selecionadas falhou — " + e.GetBaseException().Message); }
            return null;
        }

        /// <summary>Arestas da superfície que o SE aceita ESTENDER (boundary/laminar, ValidEdge).
        /// Um CopySurface pode expor as arestas de fontes diferentes (o próprio feature `.Edges`,
        /// o `.Body.Edges`, ou por face) — tenta as fontes em ordem e usa a 1ª não-vazia,
        /// logando qual funcionou (para o SPY não ser necessário no 1º run real).</summary>
        private static List<object> CollectExtendableEdges(dynamic surf, SolidEdgePart.ExtendSurfaces extCol)
        {
            foreach (var src in new[] { "Edges", "Body.Edges", "Faces[*].Edges" })
            {
                var raw = ReadEdges(surf, src);
                if (raw.Count == 0) continue;
                var valid = new List<object>();
                foreach (var e in raw) { try { if (extCol.ValidEdge(e)) valid.Add(e); } catch { } }
                Log.Info($"Unir: arestas via '{src}': {raw.Count} lida(s), {valid.Count} extensível(is) (ValidEdge).");
                if (valid.Count > 0) return valid;
            }
            Log.Warn("Unir: nenhuma fonte de arestas da superfície deu arestas extensíveis (inspecione a CopySurface pelo SPY).");
            return new List<object>();
        }

        /// <summary>Lê as arestas cruas da superfície por uma das fontes possíveis (best-effort).</summary>
        private static List<object> ReadEdges(dynamic surf, string source)
        {
            var edges = new List<object>();
            try
            {
                if (source == "Edges") AddFromCollection(surf.Edges, edges);
                else if (source == "Body.Edges") AddFromCollection(surf.Body.Edges, edges);
                else // por face
                {
                    dynamic faces = surf.Faces; int nf = 0; try { nf = (int)faces.Count; } catch { }
                    for (int i = 1; i <= nf; i++)
                    { try { AddFromCollection(faces.Item(i).Edges, edges); } catch { } }
                }
            }
            catch { /* fonte indisponível nesse tipo de superfície — tenta a próxima */ }
            return edges;
        }

        private static void AddFromCollection(dynamic ec, List<object> into)
        {
            int n = 0; try { n = (int)ec.Count; } catch { }
            for (int i = 1; i <= n; i++) { try { into.Add(ec.Item(i)); } catch { } }
        }

        // ---- Arrays TIPADOS p/ os SAFEARRAY(IDispatch) das APIs de superfície/booleana ----
        // As `Add*` recebem `ref Array` cujo SAFEARRAY é de um tipo COM específico (Face/Edge/
        // Body). Passar object[] gera SAFEARRAY(VARIANT) → "não foi possível converter
        // argumento N" (Log 2026-07-15). O array TEM de ter o tipo de elemento do interop.

        private static System.Array ToTypedFaceArray(List<object> faces)
        {
            var list = new List<SolidEdgeGeometry.Face>(faces.Count);
            int fail = 0;
            foreach (var f in faces) { try { list.Add((SolidEdgeGeometry.Face)f); } catch { fail++; } }
            if (fail > 0) Log.Warn($"Unir: {fail}/{faces.Count} face(s) não expõem a interface Face (E_NOINTERFACE) — ignoradas.");
            return list.ToArray();
        }

        /// <summary>Array TIPADO de arestas p/ o `SurfaceByBoundaries.Add` (mesma regra das faces).</summary>
        private static System.Array ToTypedEdgeArray(List<object> edges)
        {
            var list = new List<SolidEdgeGeometry.Edge>(edges.Count);
            int fail = 0;
            foreach (var e in edges) { try { list.Add((SolidEdgeGeometry.Edge)e); } catch { fail++; } }
            if (fail > 0) Log.Warn($"Unir: {fail}/{edges.Count} aresta(s) não expõem a interface Edge (E_NOINTERFACE) — ignoradas.");
            return list.ToArray();
        }

        /// <summary>
        /// Array TIPADO de SUPERFÍCIES de construção. Cada tipo de superfície é uma interface
        /// interop DIFERENTE e sem base comum (CopySurface, StitchSurface, SurfaceByBoundary),
        /// então um SAFEARRAY(IDispatch) misto não existe: aqui procura-se UM tipo que sirva para
        /// TODOS os itens. Devolve null quando não há (o chamador tem plano B — ver
        /// <see cref="TryConsolidateStitch"/>).
        /// </summary>
        private static System.Array ToTypedSurfaceArray(List<object> surfaces, out string elementType)
        {
            elementType = null;
            if (surfaces == null || surfaces.Count == 0) return null;

            foreach (string type in new[] { "CopySurface", "StitchSurface", "SurfaceByBoundary" })
            {
                System.Array arr = TryBuildSurfaceArray(surfaces, type);
                if (arr != null) { elementType = type; return arr; }
            }
            Log.Warn($"Unir: as {surfaces.Count} superfície(s) não cabem num array de um tipo só (mistura de CopySurface/StitchSurface/SurfaceByBoundary).");
            return null;
        }

        private static System.Array TryBuildSurfaceArray(List<object> surfaces, string type)
        {
            try
            {
                if (type == "CopySurface")
                {
                    var a = new SolidEdgePart.CopySurface[surfaces.Count];
                    for (int i = 0; i < surfaces.Count; i++) a[i] = (SolidEdgePart.CopySurface)surfaces[i];
                    return a;
                }
                if (type == "StitchSurface")
                {
                    var a = new SolidEdgePart.StitchSurface[surfaces.Count];
                    for (int i = 0; i < surfaces.Count; i++) a[i] = (SolidEdgePart.StitchSurface)surfaces[i];
                    return a;
                }
                var b = new SolidEdgePart.SurfaceByBoundary[surfaces.Count];
                for (int i = 0; i < surfaces.Count; i++) b[i] = (SolidEdgePart.SurfaceByBoundary)surfaces[i];
                return b;
            }
            catch { return null; } // E_NOINTERFACE: esse tipo não serve p/ todos — tenta o próximo
        }

        private static System.Array ToTypedBodyArray(object body)
        {
            try { return new SolidEdgeGeometry.Body[] { (SolidEdgeGeometry.Body)body }; }
            catch (Exception e) { Log.Warn("Unir: corpo não expõe a interface Body (E_NOINTERFACE) — " + e.GetBaseException().Message); return new SolidEdgeGeometry.Body[0]; }
        }

        /// <summary>
        /// O CORPO (Body) de uma superfície de construção. CopySurface/StitchSurface/
        /// SurfaceByBoundary NÃO expõem `.Body` (dump da typelib) — o caminho é pela face:
        /// <c>surf.Faces[igQueryAll].Item(1).Body</c>. Null se não der.
        /// </summary>
        private static object SurfBodyOf(object surf)
        {
            var faces = new List<object>();
            AddFacesFrom(surf, faces);
            if (faces.Count == 0 || ReferenceEquals(faces[0], surf)) return null;
            try { return ((dynamic)faces[0]).Body; } catch { return null; }
        }

        private static int ModelsCount(dynamic partDoc)
        {
            try { return (int)partDoc.Models.Count; } catch { return 0; }
        }

        // ================================================================ PROBE

        private static void ProbeSurfaceApi(dynamic partDoc)
        {
            if (_apiProbed) return;
            _apiProbed = true;
            Log.Info("[PROBE] Introspecção das APIs de superfície (1x) — para ligar estender/fechar/unir sem adivinhar.");
            try { ComDiagnostics.LogMembers("Constructions", (object)partDoc.Constructions); }
            catch (Exception e) { Log.Warn("[PROBE] Constructions: " + e.GetBaseException().Message); }
            try { ComDiagnostics.LogMembers("Models", (object)partDoc.Models); } catch { }
            try { ComDiagnostics.LogMembers("Models.Item(1)", (object)partDoc.Models.Item(1)); }
            catch (Exception e) { Log.Info("[PROBE] (sem sólido ainda) Models.Item(1): " + e.GetBaseException().Message); }

            foreach (var name in new[] { "CopySurfaces", "ExtendSurfaces", "StitchSurfaces",
                                         "OffsetSurfaces", "TrimSurfaces", "BoundedSurfaces", "DivideParts" })
                ProbeSub((object)partDoc.Constructions, "Constructions", name);
        }

        private static bool _modelProbed;

        /// <summary>
        /// Sonda (1x) o Model (sólido) recém-criado procurando as operações de UNIR as
        /// superfícies ao bloco: Replace Face, booleana (Combine/Unite/Subtract), Thicken.
        /// Roda DEPOIS do bloco (Model.Item(1) já existe). É o que faltava para ligar o
        /// passo definitivo dos itens 3/4 (estender/fechar/unir) sem adivinhar assinatura.
        /// </summary>
        private static void ProbeModelApi(dynamic partDoc)
        {
            if (_modelProbed) return;
            _modelProbed = true;
            try
            {
                object model = (object)partDoc.Models.Item(1);
                ComDiagnostics.LogMembers("Model (unir superfícies)", model);
                // Nomes REAIS confirmados pelo SPY (log 2026-07-15): as operações de estender/
                // unir/booleana vivem no MODEL/Body, não em Constructions.
                foreach (var name in new[] { "Unions", "Subtracts", "Intersects", "ExtendSurfaces",
                                             "TrimSurfaces", "IntersectSurfaces", "RedefineFaces",
                                             "ReplaceBody", "HoleGeometries",
                                             // 2026-07-20: `Model.Unions.Add` deu E_FAIL em SÍNCRONO
                                             // (com o cast certo pra CopySurface) — `BooleanFeatures`
                                             // apareceu na lista de membros do Model e nunca foi
                                             // sondado; nome sugere ser o equivalente SÍNCRONO das
                                             // booleanas (como `SyncLinearMove`/`SyncRotate` são o
                                             // par síncrono de outras operações).
                                             "BooleanFeatures" })
                    ProbeSub(model, "Model", name);
                ComDiagnostics.LogSignatures((object)partDoc.Models, "AddThickenFeature");
                // `Attach`/`Detach` (métodos do Model, não coleções) — candidatos ao "anexar"
                // que o Carlos descreveu (comando que existe na UI mas NÃO é feature registrada
                // na árvore, ver [[autoedm-decisions]]).
                ComDiagnostics.LogSignatures(model, "Attach", "Detach");
            }
            catch (Exception e) { Log.Info("[PROBE] Model (sem sólido ainda?): " + e.GetBaseException().Message); }
        }

        private static void ProbeSub(object owner, string ownerName, string subCollection)
        {
            try
            {
                object col = owner.GetType().InvokeMember(subCollection, BindingFlags.GetProperty, null, owner, null);
                if (col == null) return;
                ComDiagnostics.LogMembers($"{ownerName}.{subCollection}", col);
                ComDiagnostics.LogSignatures(col, "Add", "Add2", "AddSimple", "AddByFaces");
            }
            catch { /* sub-coleção inexistente nesta versão do SE — ok */ }
        }

        // ================================================================ ordenado

        /// <summary>
        /// AVISA que o próximo passo (o GAP) pede modelagem ORDENADA — NÃO troca mais o modo
        /// (2026-09-08). Trocava até então, para deixar a feature de união editável na árvore;
        /// só que a troca automática, somada à que o "Aplicar GAP" fazia por conta própria,
        /// jogava a peça de um ambiente para o outro no meio do fluxo. É essa vaivém que
        /// deixava esboços presos entre síncrono e ordenado. Quem troca de ambiente é o
        /// usuário, quando quiser — ver <see cref="ModelingEnvironment"/>. Nunca aborta.
        /// </summary>
        public void FinalizeToOrdered(dynamic partDoc, BlockOverSurfacesResult result, BlockOverSurfacesOptions opt)
        {
            if (opt == null || !opt.SwitchToOrdered) return;
            if (result != null && !(result.SurfacesUnited || result.SurfacesOffset)) return; // nada de superfície criado
            Log.Info("Superfície unida em SÍNCRONO. Para o GAP (Model.FaceOffsets, editável na árvore) " +
                     "troque a peça para ORDENADO no Solid Edge e use \"Aplicar GAP\" — o AutoEDM não troca " +
                     "o ambiente sozinho.");
        }

        // ================================================================ infra

        private static readonly int[] StaleBackoffMs = { 200, 400, 800, 1500 };

        private static T Retry<T>(Func<T> action, string what)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return action(); }
                catch (Exception ex) when (IsStale(ex) && attempt < StaleBackoffMs.Length)
                {
                    Log.Warn($"  {what}: 0x80010114 (modelo regenerando) — tentativa {attempt + 2}/{StaleBackoffMs.Length + 1} em {StaleBackoffMs[attempt]}ms...");
                    System.Threading.Thread.Sleep(StaleBackoffMs[attempt]);
                }
            }
        }

        private static bool IsStale(Exception ex)
            => ex.GetBaseException() is COMException ce && unchecked((uint)ce.ErrorCode) == 0x80010114u;
    }
}
