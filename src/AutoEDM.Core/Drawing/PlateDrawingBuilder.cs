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
    public sealed class PlateDrawingOptions
    {
        /// <summary>Template de desenho. Null/inexistente = o da casa (<see cref="HouseTemplates"/>).</summary>
        public string TemplatePath { get; set; }

        /// <summary>Quantidade de peças (vai nas notas e no nome do arquivo de corte citado).</summary>
        public int Quantity { get; set; } = 1;

        /// <summary>Preenche Título e Nº do desenho da PEÇA quando estão vazios/genéricos (a peça fica alterada).</summary>
        public bool FillPartProperties { get; set; } = true;
    }

    public sealed class PlateDrawingResult
    {
        public bool Ok { get; set; }
        public object Document { get; set; }
        public double Scale { get; set; }
        public int Created { get; set; }
        public int Holes { get; set; }
        public bool PartChanged { get; set; }
        public string Title { get; set; }
        public List<string> Lines { get; } = new List<string>();
        public List<string> Failed { get; } = new List<string>();
        public string Summary { get; set; }
    }

    /// <summary>
    /// Regras puras do desenho de chapa plana (testáveis sem a Solid Edge): escala, título e notas —
    /// o padrão dos desenhos que o Carlos mandou cortar no SaltSpray (2026-12-04: 102, 104, 105, 108,
    /// 109, 201.01, 402, 403…).
    /// </summary>
    public static class PlateDrawingRules
    {
        /// <summary>Escalas da casa, da maior para a menor (1:3, 1:6 e 1:8 entram: a 102 de 730 x 1030 saiu em 1:6).</summary>
        public static readonly double[] Scales =
            { 5, 2, 1, 1.0 / 2, 1.0 / 3, 1.0 / 4, 1.0 / 5, 1.0 / 6, 1.0 / 8, 1.0 / 10, 1.0 / 15, 1.0 / 20, 1.0 / 25, 1.0 / 30, 1.0 / 40, 1.0 / 50 };

        /// <summary>Fração da folha para a vista principal: largura (comprimento da chapa) e altura (largura da chapa).</summary>
        public const double MainWidthFraction = 0.55, MainHeightFraction = 0.50;

        /// <summary>A maior escala em que a vista principal (comprimento deitado) cabe no quadro dela. Medidas em METROS.</summary>
        public static double ChooseScale(double lengthM, double widthM, double sheetW, double sheetH)
        {
            foreach (double s in Scales)
                if (lengthM * s <= MainWidthFraction * sheetW && widthM * s <= MainHeightFraction * sheetH)
                    return s;
            return Scales[Scales.Length - 1];
        }

        /// <summary>
        /// Como <see cref="ChooseScale(double, double, double, double)"/>, mas deixando lugar para as fileiras de cota
        /// de cada lado (furos e recortes em linha de base, <see cref="SheetDimPlan"/>).
        /// </summary>
        public static double ChooseScale(double lengthM, double widthM, int rowsAbove, int rowsBelow, int rowsLeft, int rowsRight,
                                         double sheetW, double sheetH)
        {
            foreach (double s in Scales)
                if (lengthM * s + SheetMetalDrawingRules.Room(rowsLeft) + SheetMetalDrawingRules.Room(rowsRight) <= 0.62 * sheetW &&
                    widthM * s + SheetMetalDrawingRules.Room(rowsAbove) + SheetMetalDrawingRules.Room(rowsBelow) <= 0.58 * sheetH)
                    return s;
            return Scales[Scales.Length - 1];
        }

        /// <summary>A maior escala da lista que não passa de <paramref name="max"/>.</summary>
        public static double StandardAtMost(double max)
        {
            foreach (double s in Scales) if (s <= max * (1 + 1e-9)) return s;
            return Scales[Scales.Length - 1];
        }

        /// <summary>"CHAPA 6 x 520 x 567 mm ACRÍLICO" — espessura x largura x comprimento.</summary>
        public static string Title(double thicknessMm, double widthMm, double lengthMm, string materialLabel) =>
            $"CHAPA {N(thicknessMm)} x {N(widthMm)} x {N(lengthMm)} mm {materialLabel}";

        /// <summary>
        /// Título que pode ser trocado pelo da chapa: vazio, o genérico do template ("COMPONENTE") ou um
        /// "CHAPA …" antigo (a espessura mudou, como na revisão de 2026-12-02). Qualquer outro é do Carlos.
        /// </summary>
        public static bool TitleIsReplaceable(string title)
        {
            string t = (title ?? "").Trim();
            return t.Length == 0 || string.Equals(t, "COMPONENTE", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("CHAPA ", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Título para a peça: o NOME do arquivo quando ele já descreve a peça ("BASE", "TAMPA DO TANQUE"), senão a
        /// descrição da chapa (arquivo só com código, como "102" ou "15428.105").
        /// </summary>
        public static string PartTitle(string code, string description)
        {
            string c = (code ?? "").Trim();
            return c.Any(char.IsLetter) ? c.ToUpperInvariant() : description;
        }

        /// <summary>Código que serve de Nº do desenho: tem algarismo ("102", "15428.105"); "BASE" não serve.</summary>
        public static bool CodeIsNumber(string code) => (code ?? "").Any(char.IsDigit);

        /// <summary>Nº do desenho genérico do template ("000", "0", vazio).</summary>
        public static bool NumberIsPlaceholder(string number)
        {
            string n = (number ?? "").Trim();
            return n.Length == 0 || n.All(c => c == '0');
        }

        /// <summary>"5x Ø40 / 1x Ø52" — furos redondos passantes, do maior número para o menor.</summary>
        public static string HoleSummary(IEnumerable<double> diametersMm)
        {
            var groups = diametersMm.GroupBy(d => Math.Round(d, 1)).OrderBy(g => g.Key).ToList();
            return string.Join(" / ", groups.Select(g => $"{g.Count()}x Ø{N(g.Key)}"));
        }

        /// <summary>As linhas da caixa NOTAS (a primeira é o cabeçalho "NOTAS:").</summary>
        public static List<string> Notes(string materialLabel, double thicknessMm, int quantity, string cutFile,
                                         string holes, IEnumerable<double> grooveDepthsMm)
        {
            var l = new List<string> { "NOTAS:" };
            int q = Math.Max(1, quantity);
            bool plastic = PlateCncDxf.IsPlastic(materialLabel);
            l.Add($"MATERIAL: {materialLabel} {N(thicknessMm)} mm - QTD {q} PC.");
            l.Add(plastic ? "CORTE EM FRESADORA CNC." : "CORTE A LASER.");
            l.Add("FUROS E RECORTES CONFORME ARQUIVO DE CORTE: " + cutFile);
            if (!string.IsNullOrEmpty(holes)) l.Add("FUROS PASSANTES: " + holes + ".");
            var depths = (grooveDepthsMm ?? Enumerable.Empty<double>()).Select(d => Math.Round(d, 1)).Distinct().OrderBy(d => d).ToList();
            if (depths.Count > 0)
                l.Add("CANAIS DE ENCAIXE: PROFUNDIDADE " + string.Join(" / ", depths.Select(d => N(d) + " mm")) + " (CAMADAS CANAL_PROF DO DXF).");
            l.Add("REMOVER REBARBAS. TOLERÂNCIA GERAL CONFORME CARIMBO.");
            string m = PlateCncDxf.RemoveAccents(materialLabel ?? "").ToUpperInvariant();
            if (m == "ACRILICO" || m == "POLICARBONATO") l.Add("MANTER O FILME DE PROTEÇÃO ATÉ A MONTAGEM.");
            for (int i = 1; i < l.Count; i++) l[i] = i + ". " + l[i];
            return l;
        }

        /// <summary>As linhas da caixa NOTAS da chapa DOBRADA (a primeira é o cabeçalho "NOTAS:").</summary>
        public static List<string> BentNotes(string materialLabel, double thicknessMm, int quantity, string holes, bool weldCorners,
                                             string bendNote = null)
        {
            var l = new List<string> { "NOTAS:" };
            l.Add($"MATERIAL: {materialLabel} {N(thicknessMm)} mm - QTD {Math.Max(1, quantity)} PC.");
            l.Add("CORTE A LASER. DOBRAS CONFORME TABELA (RAIO INTERNO E ÂNGULO).");
            if (!string.IsNullOrEmpty(bendNote)) l.Add(bendNote);
            if (!string.IsNullOrEmpty(holes)) l.Add("FUROS PASSANTES: " + holes + ".");
            if (weldCorners) l.Add("PREENCHER AS FOLGAS DOS CANTOS COM SOLDA.");
            l.Add("REMOVER REBARBAS. TOLERÂNCIA GERAL CONFORME CARIMBO.");
            for (int i = 1; i < l.Count; i++) l[i] = i + ". " + l[i];
            return l;
        }

        internal static string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
    }

    /// <summary>
    /// Desenho de chapa plana de corte CNC (botão "Des. 2D" › Chapa plana, Carlos, 2026-12-04) — a receita
    /// dos desenhos do SaltSpray feita à mão pelo Claude: vista principal pelo lado dos canais com o
    /// comprimento deitado, vista da espessura logo abaixo, isométrica à direita, escala da casa que
    /// aproveita a folha, cotas de comprimento/largura/espessura conferidas, caixa NOTAS (material,
    /// espessura, quantidade, arquivo de corte, furos, canais) e carimbo com título e Nº preenchidos.
    ///
    /// RECEITA COM (medida ao vivo no SE 2023 v223, 2026-12-04, peças 402 / 403 / 109 do SaltSpray):
    /// • <c>AddPartView(link, 4, escala, x, y, 0)</c> + <c>SetViewOrientation(olhar, X local)</c> + <c>Update</c>:
    ///   "para cima" = olhar × X local. Principal: olhar = normal da chapa (lado dos canais), X = comprimento.
    ///   Espessura: olhar = X × normal → a espessura fica na vertical. Sem isso a 403 (em pé no modelo)
    ///   saiu com as duas vistas mostrando o lado de 6 mm.
    /// • "SCALE" do carimbo A3 é texto fixo do fundo → <see cref="TurnedDrawingBuilder.SetScaleText"/>.
    /// • Título/Nº do carimbo vêm das propriedades da PEÇA (Título; ProjectInformation "Document Number").
    /// • NOTAS: <c>sheet.TextBoxes.Add(x, y, 0).Text</c>, linhas separadas por CR; caixa no canto inferior
    ///   esquerdo (22, 58 mm), Bahnschrift 3 mm como as dos desenhos entregues.
    /// O desenho fica aberto e SEM salvar, como nas outras opções do Des. 2D.
    /// </summary>
    public static class PlateDrawingBuilder
    {
        private const int ViewFront = 4, ViewIso = 9;

        /// <summary>
        /// A peça parece chapa plana? Maior face plana × menor lado da caixa ≈ volume (±15 %): vale com
        /// furos passantes e canais rasos; uma chapa dobrada ou um bloco ficam fora. Só lê.
        /// </summary>
        public static bool LooksFlat(object partDocument)
        {
            try
            {
                dynamic body = ((dynamic)partDocument).Models.Item(1).Body;
                double[] mn, mx;
                if (!FaceGeometry.TryGetBodyRangeMm((object)body, out mn, out mx)) return false;
                double[] d = { mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2] };
                double t = d.Min(), w = d.OrderBy(v => v).ElementAt(1);
                if (t <= 0 || t > w / 3.0) return false;
                dynamic faces = body.Faces(6);   // igQueryPlane
                double area = 0;
                for (int i = 1; i <= (int)faces.Count; i++) area = Math.Max(area, (double)faces.Item(i).Area);
                double vol = (double)body.Volume;
                if (vol <= 0) return false;
                double ratio = area * (t / 1000.0) / vol;
                return ratio > 0.85 && ratio < 1.15;
            }
            catch { return false; }
        }

        public static PlateDrawingResult Create(object app, object partDocument, PlateDrawingOptions options = null)
        {
            options = options ?? new PlateDrawingOptions();
            var r = new PlateDrawingResult();
            dynamic seApp = app;
            dynamic part = partDocument;
            string path = (string)part.FullName;
            int qty = Math.Max(1, options.Quantity);

            // --- a chapa (a mesma leitura do DXF CNC: espessura, eixos, lado dos canais, laços)
            PlateCncPart p = PlateCncDxfExporter.Analyze(partDocument, path, qty);
            if (p.Issue != null) { r.Summary = "A peça não é chapa plana: " + p.Issue + "."; return r; }
            double lo, wo;
            List<CncEntity> ents = PlateCncDxfExporter.Entities(p, out lo, out wo);
            string material = PlateCncDxf.MaterialLabel(p.Material);
            string cutFile = PlateCncDxf.FileName(p.Code, p.Material, p.ThicknessMm, qty);
            string holes = PlateDrawingRules.HoleSummary(ents.Where(e => e.Layer == PlateCncDxf.CutLayer && e.Kind == CncEntityKind.Circle).Select(e => 2 * e.V[2]));

            // --- título e Nº da peça (o carimbo lê da peça)
            r.Title = PlateDrawingRules.PartTitle(p.Code, PlateDrawingRules.Title(p.ThicknessMm, p.WidthMm, p.LengthMm, material));
            if (options.FillPartProperties) r.PartChanged = FillPartProperties(part, p.Code, r.Title, r.Lines, r.Failed);

            // --- documento
            dynamic draft = File.Exists(options.TemplatePath)
                ? seApp.Documents.Add("SolidEdge.DraftDocument", options.TemplatePath)
                : HouseTemplates.Add((object)seApp, HouseDocumentKind.Draft);
            r.Document = (object)draft;
            dynamic sheet = draft.ActiveSheet;
            double W = (double)sheet.SheetSetup.SheetWidth, H = (double)sheet.SheetSetup.SheetHeight;
            double scale = PlateDrawingRules.ChooseScale(p.LengthMm / 1000, p.WidthMm / 1000, W, H);
            r.Scale = scale;
            dynamic link = draft.ModelLinks.Add(path);
            dynamic views = sheet.DrawingViews;
            var dims = new SheetMetalDrawingBuilder.DimWriter((object)sheet, r.Lines, r.Failed, () => r.Created++);

            double[] n = new double[3]; n[p.Axis] = p.ViewSide;
            double[] x = new double[3]; x[p.LengthAxis] = 1;
            double[] v2 = Cross(x, n);

            // --- vista principal: canto superior esquerdo em (45, 268 mm) na A3, como nos desenhos entregues
            dynamic main = views.AddPartView(link, ViewFront, scale, 0.30 * W, 0.65 * H, 0);
            main.SetViewOrientation(n[0], n[1], n[2], x[0], x[1], x[2]);
            main.Update();
            List<SheetLine> ml = SheetMetalDrawingBuilder.Lines((object)main);
            SheetMetalDrawingBuilder.Box me = SheetMetalDrawingBuilder.Box.Of(ml);
            // furos (Ø e posição) e recortes em linha de base a partir das bordas, como na planificada da dobra;
            // as fileiras de cota entram na escolha da escala
            SheetDimPlan.Plan plan = SheetDimPlan.Flat(ml, SheetMetalDrawingBuilder.Circles((object)main), scale);
            int rA = plan.Rows(SheetDimRow.Above), rB = plan.Rows(SheetDimRow.Below), rL = plan.Rows(SheetDimRow.Left), rR = plan.Rows(SheetDimRow.Right);
            double fitted = PlateDrawingRules.ChooseScale(p.LengthMm / 1000, p.WidthMm / 1000, rA, Math.Max(rB, 1), rL, rR, W, H);
            if (Math.Abs(fitted - scale) > 1e-9)
            {
                scale = fitted; r.Scale = scale;
                main.ScaleFactor = scale;
                try { main.Update(); } catch { }
                try { seApp.DoIdle(); } catch { }
                ml = SheetMetalDrawingBuilder.Lines((object)main); me = SheetMetalDrawingBuilder.Box.Of(ml);
            }
            double shift = SheetMetalDrawingRules.ShiftRight(me.W + SheetMetalDrawingRules.Room(Math.Max(rL, 1)) + SheetMetalDrawingRules.Room(rR), W);
            Move((object)main, SheetMetalDrawingRules.FrameLeft * W + shift + SheetMetalDrawingRules.Room(Math.Max(rL, 1)) - me.X0,
                               SheetMetalDrawingRules.FrameTop * H - SheetMetalDrawingRules.Room(Math.Max(rA, 1)) - me.Y1);
            ml = SheetMetalDrawingBuilder.Lines((object)main); me = SheetMetalDrawingBuilder.Box.Of(ml);
            List<SheetCircle> mc = SheetMetalDrawingBuilder.Circles((object)main);
            plan = SheetDimPlan.Flat(ml, mc, scale);
            r.Holes = mc.Count;
            if (plan.Dims.Count > 0) dims.Apply(plan, ml, mc, me);
            else
            {
                // sem borda reta (disco, contorno curvo): só as totais, pelos extremos
                var mx = SheetMetalDrawingBuilder.Extremes.Of(ml, me);
                if (mx.Left != null && mx.Right != null)
                    dims.Between(mx.Left, mx.Right, me.W / scale, SheetMetalDrawingBuilder.Side.Below, me.Y0 - 0.010, "comprimento");
                else r.Failed.Add("comprimento: sem aresta reta nas pontas — cotar à mão");
                if (mx.Bottom != null && mx.Top != null)
                    dims.Between(mx.Bottom, mx.Top, me.H / scale, SheetMetalDrawingBuilder.Side.Left, me.X0 - 0.010, "largura");
                else r.Failed.Add("largura: sem aresta reta nas pontas — cotar à mão");
            }
            if (plan.Skipped > 0) r.Failed.Add($"{plan.Skipped} aresta(s) inclinada(s)/curva(s) sem cota automática — conferir");
            double belowDims = me.Y0 - SheetMetalDrawingRules.Room(Math.Max(rB, 1));

            // --- espessura, logo abaixo (deixa 35 mm para a cota de comprimento)
            try
            {
                dynamic ev = views.AddPartView(link, ViewFront, scale, me.X0 + me.W / 2, me.Y0 - 0.040, 0);
                ev.SetViewOrientation(v2[0], v2[1], v2[2], x[0], x[1], x[2]);
                ev.Update();
                List<SheetLine> el = SheetMetalDrawingBuilder.Lines((object)ev);
                SheetMetalDrawingBuilder.Box eb = SheetMetalDrawingBuilder.Box.Of(el);
                Move((object)ev, me.X0 - eb.X0, belowDims - 0.012 - eb.Y1);
                el = SheetMetalDrawingBuilder.Lines((object)ev); eb = SheetMetalDrawingBuilder.Box.Of(el);
                var ex = SheetMetalDrawingBuilder.Extremes.Of(el, eb);
                if (ex.Bottom != null && ex.Top != null)
                    dims.Between(ex.Bottom, ex.Top, eb.H / scale, SheetMetalDrawingBuilder.Side.Left, eb.X0 - 0.010, "espessura");
                else r.Failed.Add("espessura: cotar à mão");
            }
            catch (Exception ex) { r.Failed.Add("vista da espessura: " + Msg(ex)); }

            // --- isométrica embaixo à direita, logo acima do carimbo (mesmo arranjo da Chaparia)
            SheetMetalDrawingBuilder.PlaceIso((object)seApp, (object)views, link, scale, SheetMetalDrawingRules.IsoBox(W, H, 0.70 * H), false, r.Failed);

            // --- notas no canto inferior esquerdo
            SheetMetalDrawingBuilder.Notes(sheet, PlateDrawingRules.Notes(material, p.ThicknessMm, qty, cutFile, holes, p.Grooves.Select(g => g.DepthMm)), r.Lines, r.Failed);

            // --- carimbo
            try { draft.UpdatePropertyTextCacheAndDisplay(); } catch { }
            TurnedDrawingBuilder.SetScaleText((object)sheet, scale);
            TurnedDrawingBuilder.FitWindow((object)seApp);

            r.Ok = true;
            r.Summary = Summarize(r, p, material, qty);
            Log.Info(r.Summary);
            return r;
        }

        /// <summary>
        /// Título "CHAPA …" e Nº do desenho = código do arquivo, quando estão vazios/genéricos. Devolve
        /// true se a peça mudou (fica ALTERADA, sem salvar). Usado também pela Chaparia.
        /// </summary>
        internal static bool FillPartProperties(dynamic part, string code, string title, List<string> lines, List<string> failed)
        {
            bool changed = false;
            try
            {
                string cur = PlateCncDxfExporter.ReadProperty(part, "SummaryInformation", "Title") ??
                             PlateCncDxfExporter.ReadProperty(part, "SummaryInformation", "Título");
                if (PlateDrawingRules.TitleIsReplaceable(cur))
                {
                    if (!string.Equals((cur ?? "").Trim(), title, StringComparison.Ordinal) &&
                        PlateCncDxfExporter.WriteProperty(part, "SummaryInformation", "Title|Título", title))
                    { changed = true; lines.Add($"título da peça: \"{cur}\" → \"{title}\""); }
                }
                else lines.Add($"título da peça mantido: \"{cur}\"");

                string num = PlateCncDxfExporter.ReadProperty(part, "ProjectInformation", "Document Number");
                if (PlateDrawingRules.NumberIsPlaceholder(num) && PlateDrawingRules.CodeIsNumber(code) &&
                    PlateCncDxfExporter.WriteProperty(part, "ProjectInformation", "Document Number", code))
                { changed = true; lines.Add($"Nº do desenho: \"{num}\" → \"{code}\""); }
            }
            catch (Exception ex) { failed.Add("propriedades da peça: " + Msg(ex)); }
            return changed;
        }

        private static void Move(object view, double dx, double dy)
        {
            object[] o = TurnedDrawingBuilder.Call(view, "GetOrigin", new object[] { 0.0, 0.0 }, 0, 1);
            ((dynamic)view).SetOrigin(Convert.ToDouble(o[0]) + dx, Convert.ToDouble(o[1]) + dy);
        }

        private static double[] ViewRange(object view)
        {
            object[] a = TurnedDrawingBuilder.Call(view, "Range", new object[] { 0.0, 0.0, 0.0, 0.0 }, 0, 1, 2, 3);
            return a.Select(Convert.ToDouble).ToArray();
        }

        private static double[] Cross(double[] a, double[] b) =>
            new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

        private static string Summarize(PlateDrawingResult r, PlateCncPart p, string material, int qty)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Desenho de chapa plana criado: {r.Title}, QTD {qty}, escala {TurnedDrawingBuilder.ScaleText(r.Scale)}, " +
                          $"{r.Created} cota(s) conferida(s).");
            if (r.PartChanged) sb.AppendLine("A peça recebeu título/Nº do desenho e ficou ALTERADA, sem salvar.");
            foreach (string l in r.Lines) sb.AppendLine("  • " + l);
            if (r.Failed.Count > 0)
            {
                sb.AppendLine($"Não saíram ({r.Failed.Count}):");
                foreach (string f in r.Failed) sb.AppendLine("  • " + f);
            }
            return sb.ToString();
        }

        private static string Msg(Exception ex) => (ex.InnerException ?? ex).Message;
    }
}
