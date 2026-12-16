using System;
using System.Globalization;
using System.Linq;
using AutoEDM.Com;
using AutoEDM.Drawing;

namespace AutoEDM.Tools.DrawingProbe
{
    /// <summary>
    /// Sonda externa do "Desenho 2D automático". Por padrão SÓ LÊ: descreve a peça torneada e o
    /// plano de cotas. Com <c>--gerar</c> cria um desenho NOVO, sem salvar, a partir da peça —
    /// nunca mexe no desenho nem na peça que já existem.
    ///
    /// Aceita como documento ativo a PEÇA ou um DESENHO dela (usa o 1º ModelLink), para poder
    /// comparar com o desenho feito à mão sem trocar de janela.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            bool generate = args.Any(a => a.Equals("--gerar", StringComparison.OrdinalIgnoreCase));

            using (var connector = new SolidEdgeConnector())
            {
                dynamic app = connector.Connect(startIfNotRunning: false, makeVisible: false);
                if (app == null) { Console.WriteLine("Nenhuma Solid Edge aberta."); return 1; }
                // --peca=NOME escolhe um documento ABERTO pelo nome (sem mexer na janela ativa).
                string wanted = args.Where(a => a.StartsWith("--peca=", StringComparison.OrdinalIgnoreCase))
                                    .Select(a => a.Substring(7)).FirstOrDefault();
                // --chapa=NOME: desenho de chaparia (dobra) ou, com --plana, de chapa plana, do documento
                // aberto NOME (peça, ou desenho dela pelo 1º ModelLink). Cria desenho NOVO e o deixa aberto.
                string sheetName = args.Where(a => a.StartsWith("--chapa=", StringComparison.OrdinalIgnoreCase))
                                       .Select(a => a.Substring(8)).FirstOrDefault();
                if (sheetName != null) return RunSheet(app, sheetName, args);
                // --plano-edm=CAMINHO.par [--fio] [--lado=PlusZ|MinusZ|PlusX|MinusX|PlusY|MinusY] [--zero=x,y,z] [--calco=mm]: as montagens
                // EDM e WEDM do "Desenho de processo" de fora (use uma cópia numa pasta de teste com "02 - PROCESSO": a
                // montagem é criada e salva). Sem --lado, o automático.
                string edmPart = args.Where(a => a.StartsWith("--plano-edm=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(12)).FirstOrDefault();
                if (edmPart != null)
                {
                    string side = args.Where(a => a.StartsWith("--lado=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(7)).FirstOrDefault();
                    string shim = args.Where(a => a.StartsWith("--calco=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(8)).FirstOrDefault();
                    string zero = args.Where(a => a.StartsWith("--zero=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(7)).FirstOrDefault();
                    var options = new AutoEDM.Mold.ProcessSetupOptions
                    {
                        Side = side == null ? (AutoEDM.Mold.UpSide?)null : (AutoEDM.Mold.UpSide)Enum.Parse(typeof(AutoEDM.Mold.UpSide), side, true),
                        ShimMm = shim == null ? 0 : double.Parse(shim, System.Globalization.CultureInfo.InvariantCulture),
                        ZeroPointMm = zero?.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
                    };
                    var kind = args.Contains("--fio") ? AutoEDM.Mold.SetupKind.Wedm : AutoEDM.Mold.SetupKind.Edm;
                    AutoEDM.Mold.ProcessSetupPlan edmPlan = AutoEDM.Mold.ProcessSetupBuilder.Plan(kind, edmPart);
                    if (!edmPlan.Ready) { Console.WriteLine("Plano: " + edmPlan.Error); return 1; }
                    var notes = new System.Collections.Generic.List<string>();
                    bool ok2 = AutoEDM.Mold.ProcessSetupBuilder.Build((object)app, edmPlan, options, out string err, notes);
                    Console.WriteLine($"{(ok2 ? "OK" : "FALHOU: " + err)} — {edmPlan.AssemblyPath}");
                    foreach (string n in notes) Console.WriteLine("  " + n);
                    if (ok2)
                    {
                        dynamic asm = app.ActiveDocument;
                        dynamic occ = asm.Occurrences.Item(1);
                        double x0 = 0, y0 = 0, z0 = 0, x1 = 0, y1 = 0, z1 = 0;
                        occ.Range(out x0, out y0, out z0, out x1, out y1, out z1);
                        Console.WriteLine($"  ocorrência na montagem: min ({x0 * 1000:0.###}, {y0 * 1000:0.###}, {z0 * 1000:0.###}) max ({x1 * 1000:0.###}, {y1 * 1000:0.###}, {z1 * 1000:0.###}) mm");
                        Console.WriteLine($"  relações: {(int)asm.Relations3d.Count}");
                    }
                    return ok2 ? 0 : 2;
                }
                if (args.Any(a => a.Equals("--teste-furo", StringComparison.OrdinalIgnoreCase))) return HoleDimTest(app);
                if (args.Any(a => a.Equals("--layout", StringComparison.OrdinalIgnoreCase))) return Layout(app);
                if (args.Any(a => a.Equals("--vistas", StringComparison.OrdinalIgnoreCase)))
                {
                    // linhas de cada vista do desenho ATIVO, em mm reais a partir do canto inferior esquerdo da vista
                    dynamic vs = app.ActiveDocument.ActiveSheet.DrawingViews;
                    for (int i = 1; i <= (int)vs.Count; i++)
                    {
                        dynamic v = vs.Item(i);
                        var ls = SheetMetalDrawingBuilder.Lines((object)v);
                        if (ls.Count == 0) continue;
                        double sc = (double)v.ScaleFactor, x0 = ls.Min(l => Math.Min(l.X1, l.X2)), y0 = ls.Min(l => Math.Min(l.Y1, l.Y2));
                        Console.WriteLine($"vista {i} ({(string)v.Name}) escala {sc:0.###}, {ls.Count} linhas, arcos {(int)v.DVArcs2d.Count}");
                        foreach (var l in ls.OrderBy(l => Math.Min(l.X1, l.X2)).ThenBy(l => Math.Min(l.Y1, l.Y2)))
                        {
                            string M(double a, double o) => ((a - o) / sc * 1000).ToString("0.##");
                            string hidden = ""; try { hidden = (bool)((dynamic)l.Com).Visible ? "" : " oculta"; } catch { }
                            Console.WriteLine($"  ({M(l.X1, x0)};{M(l.Y1, y0)})-({M(l.X2, x0)};{M(l.Y2, y0)}) t={l.EdgeType}{hidden}");
                        }
                    }
                    return 0;
                }
                dynamic doc = null;
                string testPlane = args.Where(a => a.StartsWith("--peca-teste=", StringComparison.OrdinalIgnoreCase))
                                       .Select(a => a.Substring(13)).FirstOrDefault();
                if (testPlane != null)
                {
                    doc = BuildTestPart(app, int.Parse(testPlane));
                    if (doc == null) return 5;
                }
                else if (wanted != null)
                {
                    foreach (dynamic d in app.Documents)
                        if (((string)d.Name).IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0 && (int)d.Type == 1) doc = d;
                }
                else doc = connector.GetActiveDocument();
                if (doc == null) { Console.WriteLine("Documento não encontrado."); return 1; }

                int type = (int)doc.Type;
                dynamic part = type == 2 ? doc.ModelLinks.Item(1).ModelDocument : doc;
                Console.WriteLine($"Peça: {(string)part.FullName}");

                // --cdt: modo centro de torneamento (furos, chatos, fora dos limites); sem ele, Torno
                TurningMode mode = args.Any(a => a.Equals("--cdt", StringComparison.OrdinalIgnoreCase)) ? TurningMode.TurningCenter : TurningMode.Lathe;
                TurnedProfile profile = TurnedProfileReader.Read((object)part, new FinishCatalog(), mode);
                if (!profile.IsTurned) { Console.WriteLine("Não é peça torneada."); return 3; }

                TurnedDimensionPlan plan = TurnedDimensionPlan.Build(profile);
                Console.WriteLine();
                Console.WriteLine(TurnedPlanFormatter.Describe(profile, plan));
                // a lista da janela de face zero, na ordem em que aparece (a 1ª vem marcada)
                Console.WriteLine();
                Console.WriteLine("Faces zero (ordem da janela):");
                foreach (RevolvedFace f in TurnedZeroFace.Candidates(profile))
                    Console.WriteLine("  • " + TurnedZeroFace.Describe(profile, f));

                if (!generate) return 0;

                bool keep = args.Any(a => a.Equals("--manter", StringComparison.OrdinalIgnoreCase));
                string pdf = args.Where(a => a.StartsWith("--pdf=", StringComparison.OrdinalIgnoreCase))
                                 .Select(a => a.Substring(6)).FirstOrDefault();

                TurnedDrawingResult result;
                // --zero=<Face.ID>: a face zero, como a janela do botão escolhe
                string zeroArg = args.Where(a => a.StartsWith("--zero=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(7)).FirstOrDefault();
                var opts = new TurnedDrawingOptions();
                if (int.TryParse(zeroArg, out int zeroId)) opts.ZeroFaceId = zeroId;
                try { result = TurnedDrawingBuilder.Create((object)app, (object)part, profile, plan, opts); }
                catch (Exception ex) { Console.WriteLine("ERRO ao gerar: " + ex); return 4; }
                Console.WriteLine();
                Console.WriteLine(result.Summary);

                dynamic draft = result.Document;
                if (pdf != null)
                {
                    try { draft.SaveAs(pdf); Console.WriteLine("PDF: " + pdf); }
                    catch (Exception ex) { Console.WriteLine("PDF falhou: " + ex.GetBaseException().Message); }
                }
                // Sonda não deixa documento órfão: o desenho de teste fecha SEM salvar.
                if (!keep) { try { draft.Close(false); } catch { } }
                if (testPlane != null && !keep) { try { part.Close(false); } catch { } }
                return result.Ok ? 0 : 4;
            }
        }

        /// <summary>Só lê: posição (mm na folha) de vistas, cotas, balões, caixas de texto e tabelas do desenho ATIVO.</summary>
        private static int Layout(dynamic app)
        {
            dynamic sheet = app.ActiveDocument.ActiveSheet;
            string R(dynamic o)
            {
                try { double a = 0, b = 0, c = 0, d = 0; o.Range(ref a, ref b, ref c, ref d); return $"[{a * 1000:0.#};{b * 1000:0.#} – {c * 1000:0.#};{d * 1000:0.#}]"; }
                catch (Exception ex) { return "[range: " + ex.Message + "]"; }
            }
            string P(dynamic o, params string[] names)
            {
                var sb = new System.Text.StringBuilder();
                foreach (string n in names)
                {
                    try
                    {
                        object v = o.GetType().InvokeMember(n, System.Reflection.BindingFlags.GetProperty, null, (object)o, null);
                        sb.Append(' ').Append(n).Append('=').Append(v is double dv ? dv.ToString("0.#####") : Convert.ToString(v));
                    }
                    catch { }
                }
                return sb.ToString();
            }
            Console.WriteLine($"folha {(double)sheet.SheetSetup.SheetWidth * 1000:0} x {(double)sheet.SheetSetup.SheetHeight * 1000:0}");
            dynamic vs = sheet.DrawingViews;
            for (int i = 1; i <= (int)vs.Count; i++) { dynamic v = vs.Item(i); Console.WriteLine($"vista {i} {R(v)}{P(v, "Name", "ScaleFactor", "DrawingViewType")}"); }
            dynamic ds = sheet.Dimensions;
            for (int i = 1; i <= (int)ds.Count; i++)
            {
                dynamic d = ds.Item(i);
                if ((int)d.DimensionType == 4)
                {
                    int kc = 0; try { kc = (int)d.KeyPointCount; } catch { }
                    for (int k = 1; k <= kc; k++)
                    {
                        try
                        {
                            object[] a = { k, 0.0, 0.0, 0.0, 0, 0 };
                            var pm = new System.Reflection.ParameterModifier(6); for (int q = 1; q < 6; q++) pm[q] = true;
                            ((object)d).GetType().InvokeMember("GetKeyPoint", System.Reflection.BindingFlags.InvokeMethod, null, (object)d, a, new[] { pm }, null, null);
                            Console.WriteLine($"   key {k}: {Convert.ToDouble(a[1]) * 1000:0.##};{Convert.ToDouble(a[2]) * 1000:0.##} tipo {a[4]} handle {a[5]}");
                        }
                        catch (Exception ex) { Console.WriteLine($"   key {k}: {ex.Message}"); }
                    }
                }
                Console.WriteLine($"cota {i} {R(d)}{P(d, "Value", "DimensionType", "PrefixString", "TrackDistance", "BreakPosition", "BreakDistance", "TerminatorPosition", "TextPosition", "Leader", "LeaderDistance", "LeaderLineLength", "PulledOutText", "PulledOutTextPosition", "PrimaryDecimalRoundOff", "PrimaryTrailingZeros", "MeasurementAxisDirection")}");
            }
            dynamic bs = sheet.Balloons;
            for (int i = 1; i <= (int)bs.Count; i++) { dynamic b = bs.Item(i); Console.WriteLine($"balão {i} {R(b)}{P(b, "BalloonText", "Callout", "VertexCount", "BreakLine", "BreakLineDirection")}"); }
            dynamic ts = sheet.TextBoxes;
            for (int i = 1; i <= (int)ts.Count; i++) { dynamic t = ts.Item(i); string tx = ""; try { tx = ((string)t.Text).Split('\r')[0]; } catch { } Console.WriteLine($"texto {i} {R(t)} '{tx}'{P(t, "TextSize", "Width", "Height")}"); }
            try
            {
                dynamic bt = sheet.DraftBendTables;
                for (int i = 1; i <= (int)bt.Count; i++) { dynamic t = bt.Item(i); Console.WriteLine($"tabela de dobras {i} {R(t)}{P(t, "Name")}"); }
            }
            catch (Exception ex) { Console.WriteLine("tabelas: " + ex.Message); }
            return 0;
        }

        /// <summary>
        /// Experimento: no desenho ATIVO (1ª vista = planificada), cota da borda esquerda até o centro de cada
        /// furo por várias formas de chamada; imprime o valor e apaga a cota. Não deixa nada no desenho.
        /// </summary>
        private static int HoleDimTest(dynamic app)
        {
            dynamic draft = app.ActiveDocument;
            dynamic sheet = draft.ActiveSheet;
            dynamic fv = sheet.DrawingViews.Item(1);
            var ls = SheetMetalDrawingBuilder.Lines((object)fv);
            var cs = SheetMetalDrawingBuilder.Circles((object)fv);
            double x0 = ls.Min(l => Math.Min(l.X1, l.X2)), sc = (double)fv.ScaleFactor;
            var left = ls.Where(l => l.Vertical && Math.Abs(l.MX - x0) < 1e-5).OrderByDescending(l => l.Length).First();
            Console.WriteLine($"borda esquerda x={left.MX:0.#####} y=[{Math.Min(left.Y1, left.Y2):0.#####};{Math.Max(left.Y1, left.Y2):0.#####}] tipo={left.EdgeType}");
            foreach (var c in cs)
            {
                double want = (c.CX - x0) / sc * 1000;
                Console.WriteLine($"furo centro ({c.CX:0.#####};{c.CY:0.#####}) R={c.R / sc * 1000:0.##} esperado {want:0.##}");
                var tries = new (string, Func<object>)[]
                {
                    ("linha,ponto-meio / circ,centro(kp)", () => sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)left.Com).Reference, left.MX, left.MY, 0.0, false, ((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true)),
                    ("linha,mesmo Y / circ,centro(kp)", () => sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)left.Com).Reference, left.MX, c.CY, 0.0, false, ((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true)),
                    ("circ,centro(kp) / linha,mesmo Y", () => sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true, ((dynamic)left.Com).Reference, left.MX, c.CY, 0.0, false)),
                    ("linha COM / circ COM centro(kp)", () => sheet.Dimensions.AddDistanceBetweenObjects(left.Com, left.MX, c.CY, 0.0, false, c.Com, c.CX, c.CY, 0.0, true)),
                    ("circ COM centro(kp) / linha COM", () => sheet.Dimensions.AddDistanceBetweenObjects(c.Com, c.CX, c.CY, 0.0, true, left.Com, left.MX, c.CY, 0.0, false)),
                };
                foreach (var (name, f) in tries)
                {
                    try
                    {
                        dynamic d = f();
                        Console.WriteLine($"   {name}: {(double)d.Value * 1000:0.##}");
                        d.Delete();
                    }
                    catch (Exception ex) { Console.WriteLine($"   {name}: ERRO {ex.GetBaseException().Message}"); }
                }
            }
            // linha 2D DA FOLHA em cima da borda esquerda e da de baixo: referência sem ambiguidade com o modelo
            double y0 = ls.Min(l => Math.Min(l.Y1, l.Y2)), y1 = ls.Max(l => Math.Max(l.Y1, l.Y2)), x1 = ls.Max(l => Math.Max(l.X1, l.X2));
            dynamic vl = sheet.Lines2d.AddBy2Points(x0, y0, x0, y1);
            dynamic hl = sheet.Lines2d.AddBy2Points(x0, y0, x1, y0);
            foreach (var c in cs)
            {
                double wx = (c.CX - x0) / sc * 1000, wy = (c.CY - y0) / sc * 1000;
                string Try(dynamic line, double px, double py)
                {
                    try
                    {
                        dynamic d = sheet.Dimensions.AddDistanceBetweenObjects(line, px, py, 0.0, false, ((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true);
                        string v = ((double)d.Value * 1000).ToString("0.##"); d.Delete(); return v;
                    }
                    catch (Exception ex) { return "ERRO " + ex.GetBaseException().Message; }
                }
                Console.WriteLine($"furo ({wx:0.##};{wy:0.##}) Ø{2 * c.R / sc * 1000:0.##}: linha-folha vertical → {Try(vl, x0, (y0 + y1) / 2)}; horizontal → {Try(hl, (x0 + x1) / 2, y0)}");
                // eixo: a borda esquerda (vertical) mede na HORIZONTAL; testa trocar a direção e o eixo explícito
                try
                {
                    dynamic d = sheet.Dimensions.AddDistanceBetweenObjects(((dynamic)left.Com).Reference, left.MX, left.MY, 0.0, false, ((dynamic)c.Com).Reference, c.CX, c.CY, 0.0, true);
                    string a0 = ((double)d.Value * 1000).ToString("0.##");
                    bool dir = false; try { dir = (bool)d.MeasurementAxisDirection; } catch { }
                    string a1; try { d.MeasurementAxisDirection = !dir; a1 = ((double)d.Value * 1000).ToString("0.##"); } catch (Exception ex) { a1 = "ERRO " + ex.GetBaseException().Message; }
                    string a2; try { d.MeasurementAxisEx = 3; d.Axis = hl; a2 = ((double)d.Value * 1000).ToString("0.##"); } catch (Exception ex) { a2 = "ERRO " + ex.GetBaseException().Message; }
                    string a3; try { d.Axis = vl; a3 = ((double)d.Value * 1000).ToString("0.##"); } catch (Exception ex) { a3 = "ERRO " + ex.GetBaseException().Message; }
                    Console.WriteLine($"   borda→centro: {a0} (dir={dir}); trocando direção: {a1}; eixo explícito horizontal: {a2}; vertical: {a3}");
                    d.Delete();
                }
                catch (Exception ex) { Console.WriteLine("   eixo: ERRO " + ex.GetBaseException().Message); }
            }
            vl.Delete(); hl.Delete();
            return 0;
        }

        private static int RunSheet(dynamic app, string name, string[] args)
        {
            dynamic part = null;
            foreach (dynamic d in app.Documents)
            {
                if (((string)d.Name).IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                part = (int)d.Type == 2 ? d.ModelLinks.Item(1).ModelDocument : d;
                break;
            }
            if (part == null) { Console.WriteLine("Documento não encontrado: " + name); return 1; }
            Console.WriteLine($"Peça: {(string)part.FullName}");
            int qty = args.Where(a => a.StartsWith("--qtd=", StringComparison.OrdinalIgnoreCase))
                          .Select(a => int.Parse(a.Substring(6))).DefaultIfEmpty(1).First();
            // --dxf=cnc|laser|plasma|oxicorte [--saida=PASTA]: DXF de corte gravado FORA da pasta da peça (padrão: %TEMP%);
            // não cria padrão plano (só lê)
            string dxf = args.Where(a => a.StartsWith("--dxf=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(6)).FirstOrDefault();
            if (dxf != null)
            {
                AutoEDM.Drawing.CutProcess? proc = AutoEDM.Drawing.CutProcessRules.Parse(dxf);
                if (proc == null) { Console.WriteLine("Processo desconhecido: " + dxf); return 1; }
                string outDir = args.Where(a => a.StartsWith("--saida=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(8)).FirstOrDefault()
                                ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "autoedm-dxf");
                outDir = System.IO.Path.Combine(outDir, AutoEDM.Drawing.CutProcessRules.FolderName(proc.Value));
                System.IO.Directory.CreateDirectory(outDir);
                string mat; double esp;
                bool peek = AutoEDM.Drawing.PlateCncDxfExporter.Peek((object)part, out mat, out esp);
                Console.WriteLine($"Peek: {peek} {mat} {esp:0.##} mm → sugerido {(peek ? AutoEDM.Drawing.CutProcessRules.Suggest(mat, esp).ToString() : "?")}");
                AutoEDM.Drawing.PlateCncPart pp = AutoEDM.Drawing.PlateCncDxfExporter.Analyze((object)part, (string)part.FullName, qty, true, false);
                if (pp.Issue != null) { Console.WriteLine("Pulada: " + pp.Issue); return 2; }
                AutoEDM.Drawing.PlateCncFile f = AutoEDM.Drawing.PlateCncDxfExporter.Write(pp, outDir, proc.Value);
                Console.WriteLine($"{f.Path}\n contorno {f.OutlineLengthMm:0.##} x {f.OutlineWidthMm:0.##} ({(f.OutlineMatches ? "confere" : "DIFERE")}), " +
                                  $"corte {f.CutEntities}, canal {f.GrooveEntities}, dobras {f.BendLines} (planificada {f.FromFlatPattern}), " +
                                  $"furar [{AutoEDM.Drawing.CutProcessRules.DrillSummary(f.DrillDiameters)}], canais ignorados [{string.Join(", ", f.DroppedGrooveLayers)}], " +
                                  $"aviso: {f.MaterialWarning ?? "-"}");
                return 0;
            }
            string summary; bool ok;
            try
            {
                if (args.Any(a => a.Equals("--plana", StringComparison.OrdinalIgnoreCase)))
                {
                    var r = PlateDrawingBuilder.Create((object)app, (object)part,
                        new PlateDrawingOptions { Quantity = qty, FillPartProperties = false });
                    summary = r.Summary; ok = r.Ok;
                }
                else
                {
                    var r = SheetMetalDrawingBuilder.Create((object)app, (object)part,
                        new SheetMetalDrawingOptions { Quantity = qty, FillPartProperties = false });
                    summary = r.Summary; ok = r.Ok;
                }
            }
            catch (Exception ex) { Console.WriteLine("ERRO ao gerar: " + ex); return 4; }
            Console.WriteLine();
            Console.WriteLine(summary);
            return ok ? 0 : 4;
        }

        /// <summary>
        /// Peça de TESTE (nova, salva só na pasta temporária): eixo escalonado no RefPlane
        /// <paramref name="planeIndex"/> — então o eixo da peça é a normal desse plano — com o centro
        /// fora da origem, e as faces pintadas com os estilos da tabela. Serve para provar o desenho
        /// em orientação que as peças reais não têm.
        /// </summary>
        private static dynamic BuildTestPart(dynamic app, int planeIndex)
        {
            dynamic part = app.Documents.Add("SolidEdge.PartDocument");
            try { if ((int)part.ModelingMode != 1) part.ModelingMode = 1; } catch { }  // se-allow: modelingmode-set — sonda/experimento
            var prims = new System.Collections.Generic.List<AutoEDM.Modeling.Primitive>
            {
                new AutoEDM.Modeling.Primitive { Kind = "cilindro", Name = "flange", DiameterMm = 30, HeightMm = 5,  PlaneIndex = planeIndex, LiftMm = 0,  CenterXMm = 30, CenterYMm = -20 },
                new AutoEDM.Modeling.Primitive { Kind = "cilindro", Name = "corpo",  DiameterMm = 20, HeightMm = 40, PlaneIndex = planeIndex, LiftMm = 5,  CenterXMm = 30, CenterYMm = -20 },
                new AutoEDM.Modeling.Primitive { Kind = "cilindro", Name = "ponta",  DiameterMm = 12, HeightMm = 15, PlaneIndex = planeIndex, LiftMm = 45, CenterXMm = 30, CenterYMm = -20 },
            };
            var built = AutoEDM.Modeling.PrimitiveModeler.Build(part, prims);
            Console.WriteLine("Peça de teste: " + built.Message);
            if (!built.Ok) return null;

            TurnedProfile p = TurnedProfileReader.Read((object)part, new FinishCatalog());
            Console.WriteLine($"Eixo da peça de teste: ({string.Join("; ", p.AxisDir.Select(v => v.ToString("0.###")))})");
            Paint(part, p.Faces.Where(f => f.Kind == RevolvedKind.Cylinder && Math.Abs(f.R0 - 10) < 0.01), "11 - MED CALIB (F H7 / E g6)");
            Paint(part, p.Faces.Where(f => f.Kind == RevolvedKind.Cylinder && Math.Abs(f.R0 - 6) < 0.01), "16 - USI. CAVIDADES (±0,005)");
            Paint(part, p.Faces.Where(f => f.Kind == RevolvedKind.Plane && Math.Abs(f.R1 - 15) < 0.01 && Math.Abs(f.R0) < 0.01), "10 - FECHAM. (F -0,01 / E +0,01)");
            Paint(part, p.Faces.Where(f => f.Kind == RevolvedKind.Plane && Math.Abs(f.R0 - 10) < 0.01), "20 - VEDAÇÃO (±0,1)");

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "claude", "u--Code-AutoEDM",
                "f1d6bd47-5bee-4af4-b7eb-39eecfdbf7e3", "scratchpad", $"teste_plano{planeIndex}.par");
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            part.SaveAs(path);
            Console.WriteLine("Peça de teste salva: " + path);
            return part;
        }

        private static void Paint(dynamic part, System.Collections.Generic.IEnumerable<RevolvedFace> faces, string style)
        {
            var ids = new System.Collections.Generic.HashSet<int>(faces.Select(f => f.Id));
            var list = new System.Collections.Generic.List<object>();
            dynamic all = part.Models.Item(1).Body.Faces[1];
            for (int i = 1; i <= (int)all.Count; i++) { dynamic f = all.Item(i); if (ids.Contains((int)f.ID)) list.Add((object)f); }
            string got = AutoEDM.Electrode.FaceColorPainter.PaintWithNamedStyle((object)part, list, new[] { style }, style, System.Drawing.Color.Gray);
            Console.WriteLine($"  pintura {style}: {list.Count} face(s) -> {got}");
        }
    }
}
