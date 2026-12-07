using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Selection;

namespace AutoEDM.Drawing
{
    public sealed class SheetMetalDrawingOptions
    {
        /// <summary>Template de desenho. Null/inexistente = o da casa (<see cref="HouseTemplates"/>).</summary>
        public string TemplatePath { get; set; }

        /// <summary>Cria o padrão plano quando a peça não tem (a peça fica alterada, sem salvar).</summary>
        public bool CreateFlatPatternIfMissing { get; set; } = true;

        /// <summary>Quantidade de peças (vai na caixa NOTAS).</summary>
        public int Quantity { get; set; } = 1;

        /// <summary>Preenche Título e Nº do desenho da PEÇA quando estão vazios/genéricos (a peça fica alterada).</summary>
        public bool FillPartProperties { get; set; } = true;
    }

    public sealed class SheetMetalDrawingResult
    {
        public bool Ok { get; set; }
        public object Document { get; set; }
        public double Scale { get; set; }
        public int Bends { get; set; }
        public int Created { get; set; }
        public bool FlatPatternCreated { get; set; }
        public double FlatLengthMm { get; set; }
        public double FlatWidthMm { get; set; }
        public double ThicknessMm { get; set; }
        public string Material { get; set; }
        public int Holes { get; set; }
        /// <summary>Dobras perpendiculares (paredes que se encontram num canto): saiu a nota de solda.</summary>
        public bool WeldCorners { get; set; }
        /// <summary>Título/Nº gravados na peça: ficou ALTERADA, sem salvar.</summary>
        public bool PartChanged { get; set; }
        public List<string> Lines { get; } = new List<string>();
        public List<string> Failed { get; } = new List<string>();
        public string Summary { get; set; }
    }

    /// <summary>Uma aresta 2D de uma vista do desenho, em coordenadas da FOLHA (metros).</summary>
    public sealed class SheetLine
    {
        public object Com;
        public double X1, Y1, X2, Y2;
        public int EdgeType;
        public double BendAngle;
        public double MX => (X1 + X2) / 2;
        public double MY => (Y1 + Y2) / 2;
        public bool Vertical => Math.Abs(X1 - X2) < 1e-6;
        public bool Horizontal => Math.Abs(Y1 - Y2) < 1e-6;
        public double Length => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));
    }

    /// <summary>Uma cota da vista dobrada a partir da borda esquerda: a linha alvo e a distância real (mm).</summary>
    public sealed class FoldStep
    {
        public SheetLine Line;
        public double Mm;
        public string Name;
    }

    /// <summary>Um par de cliques para <c>Dimensions.AddDistanceBetweenObjects</c>.</summary>
    public struct DimPick
    {
        public double AX, AY, BX, BY;
        public bool AKey, BKey;
    }

    /// <summary>
    /// Regras puras do desenho de chapa (testáveis sem a Solid Edge): escala e a ordem dos cliques
    /// de uma cota entre duas linhas paralelas.
    /// </summary>
    public static class SheetMetalDrawingRules
    {
        /// <summary>Escalas da casa (as mesmas da chapa plana: 1:3, 1:6 e 1:8 entram).</summary>
        public static double[] Scales => PlateDrawingRules.Scales;

        /// <summary>Margem útil da folha (fração): à esquerda, em cima e embaixo da moldura.</summary>
        public const double FrameLeft = 0.04, FrameTop = 0.95, FrameBottom = 0.05;

        /// <summary>Altura reservada (m) para a caixa NOTAS embaixo da peça dobrada.</summary>
        public const double NotesHeight = 0.034;

        /// <summary>
        /// Layout que o Carlos afinou no BASE (2026-12-07), em metros na folha: tabela de dobras presa pelo canto
        /// superior direito a <see cref="RightMarginM"/> da borda; isométrica alinhada à direita logo acima do
        /// carimbo (<see cref="IsoBottom"/> × altura); NOTAS no canto inferior esquerdo (<see cref="NotesCornerM"/>).
        /// </summary>
        public const double RightMarginM = 0.015, IsoBottom = 0.222, NotesCornerM = 0.014, TableTop = 0.86, TableRowM = 0.0086;

        /// <summary>Quanto empurrar o conjunto para a direita: metade da sobra da coluna esquerda, no máximo 25 mm.</summary>
        public static double ShiftRight(double groupWidth, double sheetW) =>
            Math.Max(0, Math.Min(0.025, (0.64 * sheetW - FrameLeft * sheetW - groupWidth) / 2));

        /// <summary>Base estimada da tabela de dobras (cabeçalho + uma linha por dobra).</summary>
        public static double TableBottom(int bends, double sheetH) => TableTop * sheetH - (bends + 1) * TableRowM;

        /// <summary>
        /// Caixa da isométrica {x0, y0, x1, y1}: coluna da direita (deixa à esquerda lugar para a nota de solda), do
        /// carimbo até a tabela de dobras (<paramref name="topLimit"/>).
        /// </summary>
        public static double[] IsoBox(double sheetW, double sheetH, double topLimit) =>
            new[] { 0.66 * sheetW, IsoBottom * sheetH, sheetW - RightMarginM, Math.Max(IsoBottom * sheetH + 0.04, topLimit - 0.008) };

        /// <summary>Espaço (m) que <paramref name="rows"/> fileiras de cota ocupam fora da vista, com o texto.</summary>
        public static double Room(int rows) => rows <= 0 ? 0.006 : 0.010 + 0.007 * (rows - 1) + 0.006;

        /// <summary>
        /// A maior escala da casa em que a planificada deitada, com as fileiras de cota de cada lado, cabe na
        /// coluna da esquerda (até a tabela de dobras / isométrica, 64 % da largura) e, abaixo dela, a peça
        /// dobrada com a vista lateral (até o carimbo, 56 %). Medidas em METROS. A vista dobrada principal mostra
        /// o perfil (<paramref name="foldLong"/> × <paramref name="foldHeight"/>) e a lateral a profundidade
        /// (<paramref name="foldDepth"/> × altura); ver <see cref="FoldProfile"/>.
        /// </summary>
        public static double ChooseScale(double flatLong, double flatShort, double foldLong, double foldHeight, double foldDepth,
                                         int rowsAbove, int rowsBelow, int rowsLeft, int rowsRight,
                                         double sheetW, double sheetH)
        {
            double usableH = (FrameTop - FrameBottom) * sheetH;
            foreach (double s in Scales)
            {
                bool flatFits = flatLong * s + Room(rowsLeft) + Room(rowsRight) <= 0.64 * sheetW - FrameLeft * sheetW;
                bool foldFits = foldLong * s + foldDepth * s + 0.035 + Room(1) * 2 <= 0.56 * sheetW - FrameLeft * sheetW;
                bool heightFits = flatShort * s + Room(rowsAbove) + Room(rowsBelow) + 0.012 +
                                  foldHeight * s + Room(3) + NotesHeight <= usableH;
                if (flatFits && foldFits && heightFits) return s;
            }
            return Scales[Scales.Length - 1];
        }

        /// <summary>
        /// Altura do perfil e profundidade da peça dobrada, a partir das medidas médias/menores do envelope
        /// (<paramref name="foldMid"/>, <paramref name="foldShort"/>) e da linha de dobra mais comprida da
        /// planificada: a profundidade (o que a vista lateral mostra de largura) é o lado do envelope mais perto do
        /// comprimento da dobra. Perfil U 118 × 42 × 30 com dobras de 30 → altura 42, profundidade 30; caixa
        /// 178 × 178 × 63 com dobras de ~172 → altura 63, profundidade 178. Sem dobra: altura = o menor.
        /// </summary>
        public static void FoldProfile(double foldMid, double foldShort, double longestBend, out double height, out double depth)
        {
            bool depthIsMid = longestBend > 0 && Math.Abs(longestBend - foldMid) < Math.Abs(longestBend - foldShort);
            height = depthIsMid ? foldShort : foldMid;
            depth = depthIsMid ? foldMid : foldShort;
        }

        /// <summary>
        /// Cliques a tentar, em ordem, para cotar a distância entre duas linhas paralelas.
        /// A Solid Edge escolhe o EIXO da cota pela posição dos cliques (medido em 2026-11-12: a mesma linha
        /// de dobra deu o valor certo por um ponto e 25 mm por outro): linhas verticais clicadas na MESMA
        /// altura, horizontais na MESMA abscissa, no meio da sobreposição. Depois, linha até o PONTO FINAL
        /// da outra (keyPoint) — distância perpendicular à linha, logo no eixo certo. Nunca ponto com ponto
        /// (sairia inclinada). Quem chama aceita só o par cujo valor bate com o esperado.
        /// </summary>
        public static List<DimPick> PickOrder(SheetLine a, SheetLine b)
        {
            var list = new List<DimPick>();
            if (a.Vertical && b.Vertical)
            {
                double lo = Math.Max(Math.Min(a.Y1, a.Y2), Math.Min(b.Y1, b.Y2));
                double hi = Math.Min(Math.Max(a.Y1, a.Y2), Math.Max(b.Y1, b.Y2));
                double y = hi > lo ? (lo + hi) / 2 : a.MY;
                list.Add(new DimPick { AX = a.MX, AY = y, BX = b.MX, BY = y });
            }
            else if (a.Horizontal && b.Horizontal)
            {
                double lo = Math.Max(Math.Min(a.X1, a.X2), Math.Min(b.X1, b.X2));
                double hi = Math.Min(Math.Max(a.X1, a.X2), Math.Max(b.X1, b.X2));
                double x = hi > lo ? (lo + hi) / 2 : a.MX;
                list.Add(new DimPick { AX = x, AY = a.MY, BX = x, BY = b.MY });
            }
            list.Add(new DimPick { AX = a.MX, AY = a.MY, BX = b.X1, BY = b.Y1, BKey = true });
            list.Add(new DimPick { AX = a.MX, AY = a.MY, BX = b.X2, BY = b.Y2, BKey = true });
            list.Add(new DimPick { AX = a.X1, AY = a.Y1, AKey = true, BX = b.MX, BY = b.MY });
            list.Add(new DimPick { AX = a.X2, AY = a.Y2, AKey = true, BX = b.MX, BY = b.MY });
            return list;
        }

        /// <summary>"Down" → "Para baixo", "Up" → "Para cima"; null se não for um dos dois (não mexe).</summary>
        public static string DirectionPt(string v)
        {
            string t = (v ?? "").Trim();
            if (t.Equals("Down", StringComparison.OrdinalIgnoreCase)) return "Para baixo";
            if (t.Equals("Up", StringComparison.OrdinalIgnoreCase)) return "Para cima";
            return null;
        }

        /// <summary>
        /// Nota do sentido das dobras: todas iguais → "TODAS AS DOBRAS PARA BAIXO." (a coluna sai da tabela);
        /// misturadas → a tradução de Up/Down (a coluna fica). Null sem dobras ou com valor desconhecido.
        /// </summary>
        public static string DirectionNote(IEnumerable<string> directions)
        {
            var pt = (directions ?? Enumerable.Empty<string>()).Select(DirectionPt).ToList();
            if (pt.Count == 0 || pt.Any(p => p == null)) return null;
            if (pt.Distinct().Count() == 1) return "TODAS AS DOBRAS " + pt[0].ToUpperInvariant() + ".";
            return "SENTIDO NA TABELA: DOWN = PARA BAIXO, UP = PARA CIMA.";
        }

        /// <summary>
        /// Cotas da vista DOBRADA em linha de base a partir da borda esquerda (Carlos, 2026-12-07: "abas nas vistas
        /// dobradas"): a ESPESSURA (linha vertical a t da borda) e a ponta de cada aba curta (retorno) na metade
        /// esquerda — linha vertical visível com até 25 % da altura da vista, além da região da dobra (2 t).
        /// Peça simétrica: a metade direita repetiria as mesmas medidas. Até 4, em ordem crescente.
        /// </summary>
        public static List<FoldStep> FoldSteps(IList<SheetLine> lines, SheetMetalDrawingBuilder.Box e, double scale, double thicknessMm)
        {
            var found = new List<FoldStep>();
            foreach (SheetLine l in lines)
            {
                if (!l.Vertical || l.EdgeType != 1) continue;
                double mm = (l.MX - e.X0) / scale * 1000;
                if (mm < 0.05 || l.MX - e.X0 > e.W / 2) continue;
                if (thicknessMm > 0 && Math.Abs(mm - thicknessMm) <= 0.05)
                    found.Add(new FoldStep { Line = l, Mm = mm, Name = "dobrada: espessura" });
                else if (mm > 2 * thicknessMm + 0.1 && l.Length <= 0.25 * e.H)
                    found.Add(new FoldStep { Line = l, Mm = mm, Name = "dobrada: aba a " + mm.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) });
            }
            var result = new List<FoldStep>();
            foreach (FoldStep f in found.OrderBy(f => f.Mm).ThenByDescending(f => f.Line.Length))
                if (result.Count == 0 || f.Mm - result[result.Count - 1].Mm >= 0.1) result.Add(f);
            return result.Take(4).ToList();
        }

        /// <summary>
        /// Paredes que se encontram num canto (bandeja, caixa): há linhas de dobra verticais E horizontais na
        /// planificada. Um perfil em U ou L de dobras paralelas não tem canto fechado para soldar.
        /// </summary>
        public static bool HasClosedCorners(IEnumerable<SheetLine> bends)
        {
            var list = (bends ?? Enumerable.Empty<SheetLine>()).ToList();
            return list.Any(l => l.Vertical) && list.Any(l => l.Horizontal);
        }

        /// <summary>Linhas paralelas à direção dada que se sobrepõem no eixo perpendicular?</summary>
        public static bool OverlapAcross(SheetLine a, SheetLine b)
        {
            if (a.Horizontal && b.Horizontal)
                return Math.Min(Math.Max(a.X1, a.X2), Math.Max(b.X1, b.X2)) > Math.Max(Math.Min(a.X1, a.X2), Math.Min(b.X1, b.X2));
            if (a.Vertical && b.Vertical)
                return Math.Min(Math.Max(a.Y1, a.Y2), Math.Max(b.Y1, b.Y2)) > Math.Max(Math.Min(a.Y1, a.Y2), Math.Min(b.Y1, b.Y2));
            return false;
        }
    }

    /// <summary>
    /// Desenho de chapa dobrada (botão "Des. 2D" › Chaparia, Carlos, 2026-11-12): planificada deitada e
    /// cotada (comprimento, largura e posição de cada dobra a partir da ponta), tabela de dobras em
    /// português (sequência, raio, ângulo, sentido), peça dobrada na vista que mostra as dobras de perfil
    /// (comprimento e largura) e na lateral (altura), isométrica, carimbo PanFlight com a escala certa.
    ///
    /// RECEITA COM (medida ao vivo no SE 2023 v223, 2026-11-12, peças 502.02 / 501.02 / 502.01 do SaltSpray):
    /// • Sem padrão plano a vista planificada não existe: <c>FlatPatternModels.Add(Models.Item(1))</c> →
    ///   <c>FlatPatterns.Add(aresta, face, vértice, 0)</c> (maior face plana, a aresta reta mais longa dela,
    ///   o vértice inicial dessa aresta) → <c>Update()</c>. O corpo plano bateu com o DXF ao centésimo.
    /// • <c>AddSheetMetalView(link, 1, escala, x, y, 2 = seSheetMetalFlatView)</c>; deitada com
    ///   <c>SetRotationAngle(π/2)</c> + <c>Update</c> + <c>SetOrigin</c>.
    /// • Linha de dobra = <c>DVLine2d</c> com <c>EdgeType = 6</c> e <c>BendAngle</c> preenchido; contorno = 1.
    /// • <c>DraftBendTables.Add(vista plana, "", 1, 1)</c>: cabeçalhos em inglês → <c>HeaderRowValue</c>;
    ///   coluna inútil → <c>Show = false</c>; <c>Update()</c>; <c>SetOrigin</c> (canto superior esquerdo).
    /// • Vista principal da dobrada = a orientação padrão (4, 1 ou 2) com mais <c>DVArcs2d</c>.
    /// • Cotas: ver <see cref="SheetMetalDrawingRules.PickOrder"/>; aceitas só com |valor − esperado| ≤ 0,02 mm
    ///   e posicionadas (TrackDistance a partir do ponto-chave 1; k4/k5 no alvo E alinhados) — a cota que
    ///   mede certo mas sai desenhada no eixo errado é apagada e tenta-se o próximo par.
    /// • Altura de perfil em U (abas que não se sobrepõem em X à base) não sai na principal
    ///   (<c>MeasurementAxis</c> não muda nada) — vai na lateral, onde topo e base se sobrepõem.
    /// O desenho fica aberto e SEM salvar, como no Des. 2D do torno.
    /// </summary>
    public static class SheetMetalDrawingBuilder
    {
        private const int ViewTop = 1, ViewRight = 2, ViewFront = 4, ViewIso = 9;
        private const int FlatView = 2, DesignedView = 0;
        private const int FoldRight = 3;
        private const int EdgeBend = 6;
        private const double CheckTolM = 0.00002;

        public static SheetMetalDrawingResult Create(object app, object psm, SheetMetalDrawingOptions options = null)
        {
            options = options ?? new SheetMetalDrawingOptions();
            var r = new SheetMetalDrawingResult();
            dynamic seApp = app;
            dynamic part = psm;
            string path = (string)part.FullName;
            int qty = Math.Max(1, options.Quantity);

            // --- padrão plano
            dynamic fpms = part.FlatPatternModels;
            if ((int)fpms.Count == 0)
            {
                if (!options.CreateFlatPatternIfMissing) { r.Summary = "A peça não tem padrão plano."; return r; }
                string err = CreateFlatPattern(part);
                if (err != null) { r.Summary = "Não consegui criar o padrão plano: " + err; return r; }
                r.FlatPatternCreated = true;
            }
            double[] flatMin, flatMax, foldMin, foldMax;
            if (!FaceGeometry.TryGetBodyRangeMm((object)part.FlatPatternModels.Item(1).Body, out flatMin, out flatMax) ||
                !FaceGeometry.TryGetBodyRangeMm((object)part.Models.Item(1).Body, out foldMin, out foldMax))
            { r.Summary = "Não consegui medir a peça (envelope do corpo)."; return r; }
            double[] flat = Enumerable.Range(0, 3).Select(i => (flatMax[i] - flatMin[i]) / 1000).OrderByDescending(v => v).ToArray();
            double[] fold = Enumerable.Range(0, 3).Select(i => (foldMax[i] - foldMin[i]) / 1000).OrderByDescending(v => v).ToArray();

            // --- material, espessura (menor lado da planificada) e título/Nº da peça (o carimbo lê da peça)
            r.ThicknessMm = flat[2] * 1000;
            string code = Path.GetFileNameWithoutExtension(path);
            r.Material = PlateCncDxf.MaterialLabel(PlateCncDxfExporter.ReadProperty(part, "MechanicalModeling", "Material"));
            if (options.FillPartProperties)
                r.PartChanged = PlateDrawingBuilder.FillPartProperties(part, code,
                    PlateDrawingRules.PartTitle(code, $"CHAPA DOBRADA {PlateDrawingRules.N(r.ThicknessMm)} mm {r.Material}"), r.Lines, r.Failed);

            // --- documento
            dynamic draft = File.Exists(options.TemplatePath)
                ? seApp.Documents.Add("SolidEdge.DraftDocument", options.TemplatePath)
                : HouseTemplates.Add((object)seApp, HouseDocumentKind.Draft);
            r.Document = (object)draft;
            dynamic sheet = draft.ActiveSheet;
            double W = (double)sheet.SheetSetup.SheetWidth, H = (double)sheet.SheetSetup.SheetHeight;
            dynamic link = draft.ModelLinks.Add(path);
            dynamic views = sheet.DrawingViews;
            var dims = new DimWriter((object)sheet, r);

            // --- planificada deitada: primeiro em 1:1, só para contar as fileiras de cota de cada lado
            dynamic fv = views.AddSheetMetalView(link, ViewTop, 1.0, 0.30 * W, 0.70 * H, FlatView);
            List<SheetLine> ls = Lines((object)fv);
            Box e = Box.Of(ls);
            if (e.H > e.W) { fv.SetRotationAngle(Math.PI / 2); fv.Update(); ls = Lines((object)fv); }
            SheetDimPlan.Plan plan = SheetDimPlan.Flat(ls, Circles((object)fv), 1.0);
            int rA = plan.Rows(SheetDimRow.Above), rB = plan.Rows(SheetDimRow.Below), rL = plan.Rows(SheetDimRow.Left), rR = plan.Rows(SheetDimRow.Right);
            // em 1:1 as linhas da folha estão em tamanho real
            double longestBend = ls.Where(l => l.EdgeType == EdgeBend).Select(l => l.Length).DefaultIfEmpty(0).Max();
            double foldH, foldD;
            SheetMetalDrawingRules.FoldProfile(fold[1], fold[2], longestBend, out foldH, out foldD);
            double scale = SheetMetalDrawingRules.ChooseScale(flat[0], flat[1], fold[0], foldH, foldD, rA, rB, rL, rR, W, H);
            r.Scale = scale;
            fv.ScaleFactor = scale;
            try { fv.Update(); } catch { }
            try { seApp.DoIdle(); } catch { }
            ls = Lines((object)fv); e = Box.Of(ls);
            double shift = SheetMetalDrawingRules.ShiftRight(e.W + SheetMetalDrawingRules.Room(rL) + SheetMetalDrawingRules.Room(rR), W);
            Move((object)fv, SheetMetalDrawingRules.FrameLeft * W + shift + SheetMetalDrawingRules.Room(rL) - e.X0,
                             SheetMetalDrawingRules.FrameTop * H - SheetMetalDrawingRules.Room(rA) - e.Y1);
            ls = Lines((object)fv); e = Box.Of(ls);
            List<SheetCircle> holes = Circles((object)fv);
            plan = SheetDimPlan.Flat(ls, holes, scale);
            List<SheetLine> bends = ls.Where(l => l.EdgeType == EdgeBend).ToList();
            r.Bends = bends.Count;
            r.Holes = holes.Count;
            r.FlatLengthMm = e.W / scale * 1000; r.FlatWidthMm = e.H / scale * 1000;
            dims.Apply(plan, ls, holes, e);
            if (plan.Skipped > 0) r.Failed.Add($"{plan.Skipped} aresta(s) inclinada(s) na planificada — conferir se precisam de cota");
            double flatBottom = e.Y0 - SheetMetalDrawingRules.Room(plan.Rows(SheetDimRow.Below));

            // --- tabela de dobras, no canto superior direito
            string bendNote = BendTable(draft, (object)fv, W, H, r);

            // --- dobrada: a orientação que mostra as dobras de perfil, logo abaixo das cotas da planificada
            dynamic main = null; int bestArcs = -1; int bestOrient = 0;
            foreach (int o in new[] { ViewFront, ViewTop, ViewRight })
            {
                dynamic v = views.AddSheetMetalView(link, o, scale, 0.22 * W, 0.25 * H, DesignedView);
                // só arcos de RAIO DE DOBRA (≤ 3 mm): recortes ondulados (R5/R15 no 701.03) enganavam a escolha
                int arcs = 0;
                try { dynamic dva = v.DVArcs2d; for (int q = 1; q <= (int)dva.Count; q++) { try { if ((double)dva.Item(q).Radius <= 0.003) arcs++; } catch { } } } catch { }
                if (arcs > bestArcs) { if (main != null) main.Delete(); main = v; bestArcs = arcs; bestOrient = o; }
                else v.Delete();
            }
            List<SheetLine> ml = Lines((object)main); Box me = Box.Of(ml);
            Move((object)main, SheetMetalDrawingRules.FrameLeft * W + shift + SheetMetalDrawingRules.Room(1) - me.X0, flatBottom - 0.012 - me.Y1);
            ml = Lines((object)main); me = Box.Of(ml); Extremes mx = Extremes.Of(ml, me);
            double foldBottom = me.Y0 - SheetMetalDrawingRules.Room(0);
            if (mx.Left != null && mx.Right != null)
            {
                // pontas das abas curtas (retornos) em linha de base a partir da esquerda; comprimento por fora.
                // A espessura não é cotada aqui: ficava espremida junto da parede e já está nas NOTAS e no título.
                int lv = 0;
                foreach (FoldStep st in SheetMetalDrawingRules.FoldSteps(ml, me, scale, r.ThicknessMm).Where(f => !f.Name.EndsWith("espessura")))
                    if (dims.Between(mx.Left, st.Line, st.Mm / 1000, Side.Below, me.Y0 - DimWriter.Offset(lv), st.Name)) lv++;
                dims.Between(mx.Left, mx.Right, me.W / scale, Side.Below, me.Y0 - DimWriter.Offset(lv), "dobrada: comprimento");
                foldBottom = me.Y0 - SheetMetalDrawingRules.Room(lv + 1);
            }
            bool heightDone = mx.Bottom != null && mx.Top != null && SheetMetalDrawingRules.OverlapAcross(mx.Bottom, mx.Top) &&
                              dims.Between(mx.Bottom, mx.Top, me.H / scale, Side.Left, me.X0 - 0.010, "dobrada: altura");
            try
            {
                dynamic side = views.AddByFold(main, FoldRight, me.X1 + 0.035 + foldD * scale / 2, (me.Y0 + me.Y1) / 2);
                List<SheetLine> sl = Lines((object)side); Box se = Box.Of(sl); Extremes sx = Extremes.Of(sl, se);
                if (sx.Left != null && sx.Right != null)
                    dims.Between(sx.Left, sx.Right, se.W / scale, Side.Below, se.Y0 - 0.010, "dobrada: largura");
                foldBottom = Math.Min(foldBottom, se.Y0 - SheetMetalDrawingRules.Room(1));
                if (!heightDone && sx.Bottom != null && sx.Top != null)
                    dims.Between(sx.Bottom, sx.Top, se.H / scale, Side.Right, se.X1 + 0.010, "dobrada: altura (lateral)");
            }
            catch (Exception ex) { r.Failed.Add("vista lateral: " + Msg(ex)); }

            // --- isométrica embaixo à direita, alinhada à direita logo acima do carimbo, na maior escala da casa
            //     que caiba entre o carimbo e a tabela de dobras
            dynamic iso = PlaceIso((object)seApp, (object)views, link, scale,
                SheetMetalDrawingRules.IsoBox(W, H, SheetMetalDrawingRules.TableBottom(bends.Count, H)), true, r.Failed);

            // --- solda nos cantos: dobras perpendiculares na planificada = paredes que se encontram num canto
            r.WeldCorners = SheetMetalDrawingRules.HasClosedCorners(bends);
            if (r.WeldCorners && iso != null) WeldNote(sheet, (object)iso, r);

            // --- notas no canto inferior esquerdo
            string holeText = PlateDrawingRules.HoleSummary(holes.Select(c => 2 * c.R / scale * 1000));
            dynamic notesBox = Notes(sheet, PlateDrawingRules.BentNotes(r.Material, r.ThicknessMm, qty, holeText, r.WeldCorners, bendNote), r.Lines, r.Failed);
            double notesTop = notesBox != null ? Range((object)notesBox)[3] : 0;
            if (notesTop > foldBottom) r.Failed.Add("as NOTAS encostam na peça dobrada — conferir o espaço");

            // --- carimbo
            try { draft.UpdatePropertyTextCacheAndDisplay(); } catch { }
            TurnedDrawingBuilder.SetScaleText((object)sheet, scale);
            TurnedDrawingBuilder.FitWindow((object)seApp);

            r.Ok = true;
            r.Summary = Summarize(r, bestOrient);
            Log.Info(r.Summary);
            return r;
        }

        /// <summary>
        /// Tabela de dobras no canto superior direito, cabeçalhos em português (<c>HeaderRowValue</c>). O SENTIDO
        /// a Solid Edge escreve "Up"/"Down" mesmo em português, e a célula NÃO aceita sobrescrita
        /// (<c>AllowCellOverrides</c> + <c>value</c> fica "Down"; medido no SE 2023 em 2026-12-07). Então: sentido
        /// único → a coluna some e devolve a nota "TODAS AS DOBRAS PARA BAIXO."; misto → a coluna fica e a nota
        /// traduz. Null se não deu para ler.
        /// </summary>
        private static string BendTable(dynamic draft, object flatView, double W, double H, SheetMetalDrawingResult r)
        {
            try
            {
                dynamic bt = draft.DraftBendTables.Add(flatView, "", 1, 1);
                var names = new Dictionary<string, string>
                { { "Sequence", "SEQ." }, { "Feature", null }, { "Radius", "RAIO" }, { "Angle", "ÂNGULO" }, { "Direction", "SENTIDO" }, { "Included Angle", null } };
                dynamic dirColumn = null; int dirCol = 0;
                for (int c = 1; c <= (int)bt.Columns.Count; c++)
                {
                    dynamic col = bt.Columns.Item(c);
                    string hdr = (string)col.Header;
                    string pt;
                    if (hdr == "Direction") { dirCol = c; dirColumn = col; }
                    if (hdr != null && names.TryGetValue(hdr, out pt)) { if (pt != null) col.HeaderRowValue = pt; else col.Show = false; }
                }
                bt.Update();
                string note = null;
                if (dirCol > 0)
                {
                    var dirs = new List<string>();
                    for (int i = 1; i <= (int)bt.Rows.Count; i++) { try { dirs.Add((string)bt.Cell(i, dirCol).value); } catch { } }
                    note = SheetMetalDrawingRules.DirectionNote(dirs);
                    if (note != null && dirs.Select(d => (d ?? "").Trim().ToUpperInvariant()).Distinct().Count() == 1)
                    {
                        try { dirColumn.Show = false; bt.Update(); } catch { }
                    }
                }
                try { bt.AnchorPoint = 1; } catch { }   // igUpperRight: a origem é o canto superior direito
                bt.SetOrigin(W - SheetMetalDrawingRules.RightMarginM, SheetMetalDrawingRules.TableTop * H);
                return note;
            }
            catch (Exception ex) { r.Failed.Add("tabela de dobras: " + Msg(ex)); return null; }
        }

        /// <summary>
        /// Chamada "PREENCHER FOLGAS\rCOM SOLDA" na isométrica, como o Carlos fez à mão no BASE.dft (balão em
        /// modo chamada, ponta na aresta do canto): ponta na aresta mais à ESQUERDA da isométrica (um canto
        /// vertical numa bandeja/caixa), texto à esquerda dela. SetTerminator por último (receita do Torno).
        /// </summary>
        private static void WeldNote(dynamic sheet, object iso, SheetMetalDrawingResult r)
        {
            try
            {
                List<SheetLine> il = Lines(iso);
                SheetLine corner = il.Where(l => Math.Abs(l.X1 - l.X2) < 0.25 * Math.Abs(l.Y1 - l.Y2) && l.Length > 0.003)
                                     .OrderBy(l => l.MX).FirstOrDefault() ?? il.OrderBy(l => l.MX).FirstOrDefault();
                if (corner == null) { r.Failed.Add("nota de solda: isométrica sem arestas"); return; }
                double px = corner.MX, py = corner.MY;
                double[] ir = ViewRange(iso);
                // como a do Carlos: texto com patamar (BreakLine) à esquerda da isométrica, seta no canto.
                // Medido (2026-12-07): o vértice 1 é a SETA e o último é onde o texto se prende; o texto vai à
                // direita do patamar. SetTerminator desloca o balão inteiro, por isso os vértices são repostos depois.
                double tx = Math.Min(ir[0], px) - 0.055, ty = Math.Min(py + 0.012, ir[3]);
                dynamic b = sheet.Balloons.Add(tx, ty, 0.0);
                try { b.Callout = 1; } catch { }
                try { b.BalloonType = 0; } catch { }
                b.BalloonText = "PREENCHER FOLGAS" + "\r" + "COM SOLDA";
                try { b.Leader = true; } catch { }
                b.AddVertex(px, py, 0.0);
                try { b.SetTerminator((object)((dynamic)corner.Com).Reference, px, py, 0.0, false); } catch { }
                b.SetVertex(1, px, py, 0.0);
                b.SetVertex((int)b.VertexCount, tx, ty, 0.0);
                try { b.BreakLine = true; } catch { }
                try { b.BreakLineDistance = 0.0045; } catch { }
                r.Lines.Add("nota de solda nos cantos (isométrica)");
            }
            catch (Exception ex) { r.Failed.Add("nota de solda: " + Msg(ex)); }
        }

        /// <summary>
        /// Caixa NOTAS (Bahnschrift 3 mm) no canto inferior esquerdo da folha, a <see cref="SheetMetalDrawingRules.NotesCornerM"/>
        /// das bordas — onde o Carlos a pôs no BASE (2026-12-07). Usada também pela chapa plana. Devolve a caixa ou null.
        /// </summary>
        internal static object Notes(dynamic sheet, List<string> notes, List<string> lines, List<string> failed)
        {
            try
            {
                double c = SheetMetalDrawingRules.NotesCornerM;
                dynamic tb = sheet.TextBoxes.Add(c, 0.06, 0.0);
                tb.Text = string.Join("\r", notes);
                try
                {
                    dynamic ed = tb.Edit;
                    ed.SetSelect(0, ((string)tb.Text).Length, 5);   // seTextSelectAll
                    ed.TextSize = 0.003;
                }
                catch { }
                double[] g = Range((object)tb);
                tb.Move(g[0], g[1], c, c);
                lines.Add($"notas: {notes.Count - 1} itens");
                return (object)tb;
            }
            catch (Exception ex) { failed.Add("notas: " + Msg(ex)); return null; }
        }

        internal static double[] Range(object o)
        {
            object[] g = TurnedDrawingBuilder.Call(o, "Range", new object[] { 0.0, 0.0, 0.0, 0.0 }, 0, 1, 2, 3);
            return new[] { Convert.ToDouble(g[0]), Convert.ToDouble(g[1]), Convert.ToDouble(g[2]), Convert.ToDouble(g[3]) };
        }

        /// <summary>
        /// Isométrica na maior escala da casa que caiba em <paramref name="box"/> {x0, y0, x1, y1}, alinhada à direita e
        /// embaixo da caixa. <paramref name="sheetMetal"/>: vista de chapa (dobrada) em vez de vista de peça.
        /// </summary>
        internal static dynamic PlaceIso(object app, object views, object link, double scale, double[] box, bool sheetMetal, List<string> failed)
        {
            try
            {
                dynamic vs = views;
                dynamic iso = sheetMetal ? vs.AddSheetMetalView(link, ViewIso, scale, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2, DesignedView)
                                         : vs.AddPartView(link, ViewIso, scale, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2, 0);
                double[] ir = ViewRange((object)iso);
                double iw = ir[2] - ir[0], ih = ir[3] - ir[1];
                if (iw > 0 && ih > 0)
                {
                    iso.ScaleFactor = PlateDrawingRules.StandardAtMost(scale * Math.Min((box[2] - box[0]) / iw, (box[3] - box[1]) / ih));
                    try { ((dynamic)app).DoIdle(); } catch { }
                    ir = ViewRange((object)iso);
                }
                Move((object)iso, box[2] - ir[2], box[1] - ir[1]);
                return iso;
            }
            catch (Exception ex) { failed.Add("isométrica: " + Msg(ex)); return null; }
        }

        internal static void Move(object view, double dx, double dy)
        {
            object[] o = TurnedDrawingBuilder.Call(view, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
            ((dynamic)view).SetOrigin(Convert.ToDouble(o[0]) + dx, Convert.ToDouble(o[1]) + dy);
        }

        internal static double[] ViewRange(object view)
        {
            object[] a = TurnedDrawingBuilder.Call(view, "Range", new object[] { 0.0, 0.0, 0.0, 0.0 }, 0, 1, 2, 3);
            return a.Select(Convert.ToDouble).ToArray();
        }

        /// <summary>Padrão plano pela maior face plana; devolve null se deu certo, ou o erro.</summary>
        internal static string CreateFlatPattern(dynamic part)
        {
            try
            {
                dynamic body = part.Models.Item(1).Body;
                dynamic faces = body.Faces(6);                 // igQueryPlane
                dynamic best = null; double area = 0;
                for (int i = 1; i <= (int)faces.Count; i++) { dynamic f = faces.Item(i); double a = (double)f.Area; if (a > area) { area = a; best = f; } }
                if (best == null) return "nenhuma face plana";
                dynamic edge = null; double len = 0;
                dynamic edges = best.Edges;
                for (int i = 1; i <= (int)edges.Count; i++)
                {
                    dynamic ed = edges.Item(i);
                    double[] p0 = Point((object)ed.StartVertex), p1 = Point((object)ed.EndVertex);
                    if (p0 == null || p1 == null) continue;
                    if (!IsLine((object)ed)) continue;
                    double l = Math.Sqrt(Enumerable.Range(0, 3).Sum(k => (p1[k] - p0[k]) * (p1[k] - p0[k])));
                    if (l > len) { len = l; edge = ed; }
                }
                if (edge == null) return "a maior face plana não tem aresta reta";
                dynamic fpm = part.FlatPatternModels.Add(part.Models.Item(1));
                fpm.FlatPatterns.Add(edge, best, edge.StartVertex, 0);
                fpm.Update();
                Log.Info($"Chaparia: padrão plano criado (face de {area * 1e6:0} mm², aresta de {len * 1000:0.#} mm).");
                return null;
            }
            catch (Exception ex) { return Msg(ex); }
        }

        private const int IgLine = 167551109;   // Edge.Geometry.Type de reta (mesmo valor do SharpCornerProbe)

        private static bool IsLine(object edge)
        {
            try { return (int)((dynamic)edge).Geometry.Type == IgLine; }
            catch { return false; }
        }

        private static double[] Point(object vertex)
        {
            try
            {
                object[] a = TurnedDrawingBuilder.Call(vertex, "GetPointData", new object[] { new double[3] }, 0);
                var arr = a[0] as Array;
                return arr == null ? null : new[] { Convert.ToDouble(arr.GetValue(0)), Convert.ToDouble(arr.GetValue(1)), Convert.ToDouble(arr.GetValue(2)) };
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ geometria das vistas

        public static List<SheetLine> Lines(object view)
        {
            var list = new List<SheetLine>();
            dynamic v = view;
            dynamic ls = v.DVLines2d;
            int n = (int)ls.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic l = ls.Item(i);
                object[] s = TurnedDrawingBuilder.Call((object)l, "GetStartPoint", new object[] { 0.0, 0.0 }, 0, 1);
                object[] t = TurnedDrawingBuilder.Call((object)l, "GetEndPoint", new object[] { 0.0, 0.0 }, 0, 1);
                double[] a = ToSheet(view, Convert.ToDouble(s[0]), Convert.ToDouble(s[1]));
                double[] b = ToSheet(view, Convert.ToDouble(t[0]), Convert.ToDouble(t[1]));
                int edge = 0; try { edge = (int)l.EdgeType; } catch { }
                double ang = 0; try { ang = (double)l.BendAngle; } catch { }
                list.Add(new SheetLine { Com = (object)l, X1 = a[0], Y1 = a[1], X2 = b[0], Y2 = b[1], EdgeType = edge, BendAngle = ang });
            }
            return list;
        }

        /// <summary>Círculos completos da vista (furos), centro em coordenadas da folha.</summary>
        public static List<SheetCircle> Circles(object view)
        {
            var list = new List<SheetCircle>();
            dynamic cs;
            try { cs = ((dynamic)view).DVCircles2d; } catch { return list; }
            double scale = 1; try { scale = (double)((dynamic)view).ScaleFactor; } catch { }
            for (int i = 1; i <= (int)cs.Count; i++)
            {
                try
                {
                    dynamic c = cs.Item(i);
                    object[] p = TurnedDrawingBuilder.Call((object)c, "GetCenterPoint", new object[] { 0.0, 0.0 }, 0, 1);
                    double[] s = ToSheet(view, Convert.ToDouble(p[0]), Convert.ToDouble(p[1]));
                    // Radius vem em coordenadas da VISTA (tamanho real); na folha é × escala, como as linhas.
                    list.Add(new SheetCircle { Com = (object)c, CX = s[0], CY = s[1], R = (double)c.Radius * scale });
                }
                catch { }
            }
            return list;
        }

        private static double[] ToSheet(object view, double x, double y)
        {
            object[] r = TurnedDrawingBuilder.Call(view, "ViewToSheet", new object[] { x, y, 0.0, 0.0 }, 2, 3);
            return new[] { Convert.ToDouble(r[2]), Convert.ToDouble(r[3]) };
        }

        public struct Box
        {
            public double X0, X1, Y0, Y1;
            public double W => X1 - X0;
            public double H => Y1 - Y0;
            public static Box Of(List<SheetLine> ls) => new Box
            {
                X0 = ls.Min(l => Math.Min(l.X1, l.X2)), X1 = ls.Max(l => Math.Max(l.X1, l.X2)),
                Y0 = ls.Min(l => Math.Min(l.Y1, l.Y2)), Y1 = ls.Max(l => Math.Max(l.Y1, l.Y2)),
            };
        }

        /// <summary>As linhas de contorno nas quatro bordas da vista (a mais longa de cada lado).</summary>
        internal sealed class Extremes
        {
            public SheetLine Left, Right, Bottom, Top;
            public static Extremes Of(List<SheetLine> ls, Box e)
            {
                const double tol = 1e-5;
                return new Extremes
                {
                    Left = ls.Where(l => l.Vertical && Math.Abs(l.MX - e.X0) < tol).OrderByDescending(l => l.Length).FirstOrDefault(),
                    Right = ls.Where(l => l.Vertical && Math.Abs(l.MX - e.X1) < tol).OrderByDescending(l => l.Length).FirstOrDefault(),
                    Bottom = ls.Where(l => l.Horizontal && Math.Abs(l.MY - e.Y0) < tol).OrderByDescending(l => l.Length).FirstOrDefault(),
                    Top = ls.Where(l => l.Horizontal && Math.Abs(l.MY - e.Y1) < tol).OrderByDescending(l => l.Length).FirstOrDefault(),
                };
            }
        }

        internal enum Side { Above, Below, Left, Right }

        /// <summary>
        /// Cria a cota, confere o valor e o posicionamento; o que não bate é apagado e relatado.
        /// Usado também pelo desenho de chapa plana (<see cref="PlateDrawingBuilder"/>).
        /// </summary>
        internal sealed class DimWriter
        {
            private readonly dynamic _sheet;
            private readonly Counter _r;
            public DimWriter(object sheet, SheetMetalDrawingResult r) : this(sheet, r.Lines, r.Failed, () => r.Created++) { }
            public DimWriter(object sheet, List<string> lines, List<string> failed, Action created)
            { _sheet = sheet; _r = new Counter { Lines = lines, Failed = failed, Created = created }; }

            private sealed class Counter
            {
                public List<string> Lines, Failed;
                public Action Created;
            }

            public bool Between(SheetLine a, SheetLine b, double expectedM, Side side, double target, string name)
            {
                var seen = new List<string>();
                foreach (DimPick p in SheetMetalDrawingRules.PickOrder(a, b))
                {
                    dynamic d;
                    try
                    {
                        d = _sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)a.Com).Reference, p.AX, p.AY, 0.0, p.AKey,
                                                                        ((dynamic)b.Com).Reference, p.BX, p.BY, 0.0, p.BKey);
                    }
                    catch { continue; }
                    double v = Measure(d, expectedM, 0);
                    if (Math.Abs(v - expectedM) > CheckTolM) { seen.Add(Mm(v)); TryDelete(d); continue; }
                    if (!Place(d, side, target)) { seen.Add(Mm(v) + "(posição)"); TryDelete(d); continue; }
                    bool horiz = side == Side.Above || side == Side.Below;
                    TextOutside(d, horiz ? Math.Abs(a.MX - b.MX) : Math.Abs(a.MY - b.MY), horiz ? a.MX < b.MX : a.MY < b.MY);
                    _r.Created();
                    _r.Lines.Add($"{name} = {Mm(v)}");
                    return true;
                }
                _r.Failed.Add($"{name}: esperado {Mm(expectedM)}, mediu {(seen.Count == 0 ? "nada" : string.Join("/", seen))} — cotar à mão");
                return false;
            }

            /// <summary>
            /// Distância de uma aresta da borda ao CENTRO de um furo (receita da skill: aresta sem keypoint,
            /// círculo com keypoint = centro). A Solid Edge às vezes mede da borda OPOSTA (L − x): também vale.
            /// </summary>
            public bool ToCenter(SheetLine edge, SheetCircle c, double expectedM, double alternateM, Side side, double target, string name)
            {
                // clique no MEIO da borda: na altura do furo a Solid Edge pegou a linha de tangência da dobra
                // mais próxima (BASE, 2026-12-07: 27,43 em vez de 98,25)
                double ex = edge.MX, ey = edge.MY;
                dynamic d;
                try
                {
                    d = _sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)edge.Com).Reference, ex, ey, 0.0, false,
                                                                    ((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true);
                }
                catch (Exception ex2) { _r.Failed.Add($"{name}: {Msg(ex2)} — cotar à mão"); return false; }
                double v = Measure(d, expectedM, alternateM);
                bool ok = Math.Abs(v - expectedM) <= CheckTolM || (alternateM > 0 && Math.Abs(v - alternateM) <= CheckTolM);
                if (!ok) { TryDelete(d); _r.Failed.Add($"{name}: esperado {Mm(expectedM)}, mediu {Mm(v)} — cotar à mão"); return false; }
                if (!Place(d, side, target)) { TryDelete(d); _r.Failed.Add($"{name}: = {Mm(v)}, mas não ficou no lugar — cotar à mão"); return false; }
                bool hz = side == Side.Above || side == Side.Below;
                TextOutside(d, hz ? Math.Abs(edge.MX - c.CX) : Math.Abs(edge.MY - c.CY), hz ? edge.MX < c.CX : edge.MY < c.CY);
                _r.Created();
                _r.Lines.Add($"{name} = {Mm(v)}");
                return true;
            }

            /// <summary>
            /// Valor da cota; se não bate, inverte <c>MeasurementAxisDirection</c> e lê de novo. A Solid Edge escolhe
            /// sozinha medir na horizontal ou na vertical (medido no BASE em 2026-12-07: furo a 98,25 da borda saiu
            /// 140,57 — o eixo errado, contado de outra linha; invertendo, 98,25 nos 5 furos). Se a inversão não
            /// ajuda, volta como estava.
            /// </summary>
            private static double Measure(dynamic d, double expectedM, double alternateM)
            {
                double v = 0; try { v = (double)d.Value; } catch { }
                bool Ok(double x) => Math.Abs(x - expectedM) <= CheckTolM || (alternateM > 0 && Math.Abs(x - alternateM) <= CheckTolM);
                if (Ok(v)) return v;
                try
                {
                    bool dir = (bool)d.MeasurementAxisDirection;
                    d.MeasurementAxisDirection = !dir;
                    double w = (double)d.Value;
                    if (Ok(w)) return w;
                    d.MeasurementAxisDirection = dir;
                }
                catch { }
                return v;
            }

            /// <summary>Ø do furo, com "Nx " quando há furos iguais.</summary>
            public bool Diameter(SheetCircle c, double expectedM, int count, string name, double[] knee = null)
            {
                dynamic d;
                try
                {
                    // com chamada para fora: Ø RADIAL (tipo 4), como o Carlos refez à mão; sem: Ø circular
                    d = knee != null ? _sheet.Dimensions.AddRadialDiameter(((dynamic)c.Com).Reference)
                                     : _sheet.Dimensions.AddCircularDiameter(((dynamic)c.Com).Reference);
                }
                catch (Exception ex) { _r.Failed.Add($"{name}: {Msg(ex)} — cotar à mão"); return false; }
                double v = 0; try { v = (double)d.Value; } catch { }
                if (Math.Abs(v - expectedM) > CheckTolM) { TryDelete(d); _r.Failed.Add($"{name}: esperado {Mm(expectedM)}, mediu {Mm(v)} — cotar à mão"); return false; }
                if (count > 1) { try { d.PrefixString = count + "x "; } catch { } }
                if (knee != null) PullOut(d, knee);
                _r.Created();
                _r.Lines.Add(name);
                return true;
            }

            /// <summary>
            /// Ø fora da peça, com linha de chamada até <paramref name="knee"/> (Carlos afinou assim no BASE, 2026-12-07).
            /// Medido no SE 2023: Ø RADIAL (<c>AddRadialDiameter</c>), <c>TerminatorPosition = false</c>,
            /// <c>BreakPosition = 3</c> e <c>SetKeyPoint(3, …)</c> leva o texto até o ponto (o SE recalcula
            /// <c>TrackDistance</c> = ângulo da chamada e <c>BreakDistance</c> = comprimento). O patamar com texto
            /// horizontal (<c>Leader = true</c>) só sai arrastando na tela: a propriedade é só leitura pela API.
            /// </summary>
            private void PullOut(dynamic d, double[] knee)
            {
                try
                {
                    try { d.TerminatorPosition = false; } catch { }
                    try { d.BreakPosition = 3; } catch { }
                    d.SetKeyPoint(3, knee[0], knee[1], 0.0);
                }
                catch (Exception ex) { _r.Failed.Add("Ø: não consegui levar o texto para fora (" + Msg(ex) + ") — ajustar à mão"); }
            }

            /// <summary>Chamada de Ø mais longa que isto no papel (m) não vai ao canto da vista: sai curta, perto do furo.</summary>
            public const double MaxLeaderM = 0.065;

            /// <summary>Cota mais curta que isto no papel (m) leva texto e setas para fora (não cabem entre as linhas de chamada).</summary>
            public const double TightM = 0.008;

            /// <summary>
            /// Cota apertada: texto e setas por fora, do lado da borda de referência (Carlos afinou assim o 10,56 e o
            /// 13 do BASE, 2026-12-07: <c>BreakPosition</c> 3 = esquerda, <c>TerminatorPosition = true</c>,
            /// <c>BreakDistance</c> 4,5 mm).
            /// </summary>
            private static void TextOutside(dynamic d, double paperGap, bool referenceFirst)
            {
                if (paperGap >= TightM) return;
                try { d.TerminatorPosition = true; } catch { }
                try { d.BreakPosition = referenceFirst ? 3 : 1; } catch { }
                try { d.BreakDistance = 0.0045; } catch { }
            }

            /// <summary>Distância da fileira <paramref name="level"/> até a peça: 10 mm a primeira, +7 mm cada uma.</summary>
            public static double Offset(int level) => 0.010 + 0.007 * level;

            /// <summary>Executa um <see cref="SheetDimPlan.Plan"/> na vista cujo envelope é <paramref name="e"/>.</summary>
            public void Apply(SheetDimPlan.Plan plan, IList<SheetLine> lines, IList<SheetCircle> circles, Box e)
            {
                // Ø fora da peça, nos cantos à DIREITA (alto/baixo), passando a fileira de cotas da direita
                int rr = plan.Rows(SheetDimRow.Right);
                double kx = e.X1 + (rr > 0 ? Offset(rr - 1) : 0.008);
                var corners = new List<double[]>();
                foreach (SheetDimSpec s in plan.Dims)
                {
                    if (s.Kind != SheetDimKind.Diameter) continue;
                    bool upper = circles[s.A].CY > (e.Y0 + e.Y1) / 2;
                    int nTop = corners.Count(k => k[1] > e.Y1), nBot = corners.Count(k => k[1] < e.Y0);
                    if (upper ? nTop > nBot : nBot >= nTop && nBot > 0) upper = !upper;
                    double[] kn = upper ? new[] { kx, e.Y1 + 0.005 + 0.008 * nTop } : new[] { kx, e.Y0 - 0.006 - 0.008 * nBot };
                    SheetCircle c = circles[s.A];
                    if (Math.Sqrt((kn[0] - c.CX) * (kn[0] - c.CX) + (kn[1] - c.CY) * (kn[1] - c.CY)) > MaxLeaderM)
                    {
                        // canto longe demais (furo do outro lado da chapa): chamada curta a 45°, para cima à direita
                        // se o furo está na metade de baixo, senão para baixo
                        double l = (c.R + 0.012) / Math.Sqrt(2), dir = c.CY < (e.Y0 + e.Y1) / 2 ? 1 : -1;
                        kn = new[] { c.CX + l, c.CY + dir * l };
                    }
                    corners.Add(kn);
                }
                int di = 0;
                foreach (SheetDimSpec s in plan.Dims)
                {
                    Side side = s.Row == SheetDimRow.Above ? Side.Above : s.Row == SheetDimRow.Below ? Side.Below
                              : s.Row == SheetDimRow.Left ? Side.Left : Side.Right;
                    double t = Offset(s.Level);
                    double target = side == Side.Above ? e.Y1 + t : side == Side.Below ? e.Y0 - t
                                  : side == Side.Left ? e.X0 - t : e.X1 + t;
                    switch (s.Kind)
                    {
                        case SheetDimKind.LineToLine: Between(lines[s.A], lines[s.B], s.ExpectedM, side, target, s.Name); break;
                        case SheetDimKind.LineToCenter: ToCenter(lines[s.A], circles[s.B], s.ExpectedM, s.AlternateM, side, target, s.Name); break;
                        case SheetDimKind.Diameter: Diameter(circles[s.A], s.ExpectedM, s.Count, s.Name, corners[di++]); break;
                    }
                }
            }

            private static bool Place(dynamic d, Side side, double target)
            {
                bool horiz = side == Side.Above || side == Side.Below;
                foreach (int sign in new[] { 1, -1 })
                {
                    double[] k1 = Key(d, 1);
                    d.TrackDistance = sign * (horiz ? target - k1[1] : target - k1[0]);
                    double[] k4 = Key(d, 4), k5 = Key(d, 5);
                    bool ok = horiz
                        ? Math.Abs(k4[1] - target) < 0.002 && Math.Abs(k4[1] - k5[1]) < 1e-5
                        : Math.Abs(k4[0] - target) < 0.002 && Math.Abs(k4[0] - k5[0]) < 1e-5;
                    if (ok) return true;
                }
                return false;
            }

            private static double[] Key(dynamic d, int i)
            {
                object[] a = TurnedDrawingBuilder.Call((object)d, "GetKeyPoint", new object[] { i, 0.0, 0.0, 0.0, 0, 0 }, 1, 2, 3, 4, 5);
                return new[] { Convert.ToDouble(a[1]), Convert.ToDouble(a[2]) };
            }

            private static void TryDelete(dynamic d) { try { d.Delete(); } catch { } }
        }

        private static string Summarize(SheetMetalDrawingResult r, int orientation)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Desenho de chapa criado: escala {TurnedDrawingBuilder.ScaleText(r.Scale)}, planificada {Mm(r.FlatLengthMm / 1000)} × {Mm(r.FlatWidthMm / 1000)} mm, " +
                          $"{r.Bends} dobra(s), {r.Created} cota(s) conferida(s).");
            if (r.FlatPatternCreated) sb.AppendLine("A peça não tinha padrão plano: ele foi criado e a peça ficou ALTERADA, sem salvar.");
            foreach (string l in r.Lines) sb.AppendLine("  • " + l);
            if (r.Failed.Count > 0)
            {
                sb.AppendLine($"Não saíram ({r.Failed.Count}):");
                foreach (string f in r.Failed) sb.AppendLine("  • " + f);
            }
            return sb.ToString();
        }

        private static string Mm(double meters) => (meters * 1000).ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
        private static string Msg(Exception ex) => (ex.InnerException ?? ex).Message;
    }
}
