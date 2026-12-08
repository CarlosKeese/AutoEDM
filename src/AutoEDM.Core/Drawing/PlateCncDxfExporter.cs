using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoEDM.Diagnostics;
using AutoEDM.Model;

namespace AutoEDM.Drawing
{
    /// <summary>Um canal/rebaixo de profundidade parcial: as arestas de parede do fundo (pontos 3D em metros).</summary>
    public sealed class PlateCncGroove
    {
        public double DepthMm { get; set; }
        /// <summary>+1 = abre para o lado +eixo da espessura; -1 = para o lado -eixo.</summary>
        public int OpenSide { get; set; }
        public List<List<double[]>> Edges { get; } = new List<List<double[]>>();
        /// <summary>Laços do fundo que são furo passante (ficam no CORTE, não no canal).</summary>
        public int ThroughLoops { get; set; }
    }

    /// <summary>A chapa lida do modelo, pronta para virar DXF.</summary>
    public sealed class PlateCncPart
    {
        public string File { get; set; }
        public string Code { get; set; }
        public string Material { get; set; }
        public int Quantity { get; set; } = 1;
        public double ThicknessMm { get; set; }
        public double LengthMm { get; set; }
        public double WidthMm { get; set; }
        public int Axis { get; set; }
        public int LengthAxis { get; set; }
        public double[] Min { get; set; }
        public double[] Max { get; set; }
        /// <summary>Arestas de todos os laços da face inteira (contorno + recortes passantes), pontos 3D em metros.</summary>
        public List<List<double[]>> CutEdges { get; } = new List<List<double[]>>();
        public List<PlateCncGroove> Grooves { get; } = new List<PlateCncGroove>();
        /// <summary>Lado de onde a vista olha: o dos canais (+1/-1 no eixo da espessura).</summary>
        public int ViewSide { get; set; } = 1;
        /// <summary>Lida da planificada (chapa dobrada): o contorno é o do padrão plano.</summary>
        public bool FromFlatPattern { get; set; }
        /// <summary>O padrão plano não existia e foi criado (a peça ficou alterada, sem salvar).</summary>
        public bool FlatPatternCreated { get; set; }
        /// <summary>Linha de centro de cada zona de dobra da planificada (2 pontos 3D em metros).</summary>
        public List<List<double[]>> BendLines { get; } = new List<List<double[]>>();
        /// <summary>(área interna, área externa) mm² de cada dobra do modelo dobrado; null fora da planificada.</summary>
        public List<double[]> BendAreas { get; set; }
        /// <summary>Preenchido quando a peça não é chapa plana — nada é gravado.</summary>
        public string Issue { get; set; }
    }

    public sealed class PlateCncFile
    {
        public string Code { get; set; }
        public string Path { get; set; }
        public bool Replaced { get; set; }
        public int CutEntities { get; set; }
        public int GrooveEntities { get; set; }
        public List<string> GrooveLayers { get; } = new List<string>();
        public string Material { get; set; }
        public double ThicknessMm { get; set; }
        public int BendLines { get; set; }
        public bool FromFlatPattern { get; set; }
        public bool FlatPatternCreated { get; set; }
        /// <summary>Ø dos furos abaixo do mínimo do processo, marcados na camada FURAR.</summary>
        public List<double> DrillDiameters { get; } = new List<double>();
        /// <summary>Canais que ficaram fora do arquivo (processo térmico).</summary>
        public List<string> DroppedGrooveLayers { get; } = new List<string>();
        /// <summary>Material que não combina com o processo; null se combina.</summary>
        public string MaterialWarning { get; set; }
        /// <summary>Contorno de corte medido no DXF (mm), conferido contra a caixa da peça.</summary>
        public double OutlineLengthMm { get; set; }
        public double OutlineWidthMm { get; set; }
        public bool OutlineMatches { get; set; }
    }

    public sealed class PlateCncDxfResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public string Folder { get; set; }
        public CutProcess Process { get; set; }
        public List<PlateCncFile> Files { get; } = new List<PlateCncFile>();
        /// <summary>"código: motivo" das peças que não viraram DXF.</summary>
        public List<string> Skipped { get; } = new List<string>();
    }

    /// <summary>
    /// DXF de corte de chapa — nasceu para a fresadora CNC (chapas plásticas com canais de encaixe, revisão do
    /// SaltSpray, 2026-11-24) e desde 2026-12-08 serve a qualquer processo (<see cref="CutProcess"/>): chapa
    /// plana ou dobrada (pela planificada, com as linhas de dobra na camada DOBRA). Só LÊ o modelo e grava
    /// .dxf — a exceção é a CHAPA (.psm) ativa sem padrão plano, que ganha um (fica alterada, sem salvar).
    ///
    /// PEÇA ativa (.par/.psm): um DXF, quantidade 1. MONTAGEM ativa: as peças das ocorrências SELECIONADAS
    /// (subconjunto selecionado = todas as peças dele), com a quantidade contada na montagem inteira.
    /// Pasta por processo ("CORTES CNC", "CORTES LASER"…) ao lado do documento ativo. Nome:
    /// "código - MATERIAL - esp mm - N pc.dxf".
    /// </summary>
    public static class PlateCncDxfExporter
    {
        private const int DocAssembly = 3;   // igAssemblyDocument
        private const int QueryAll = 1;      // igQueryAll

        /// <summary>
        /// Material e espessura para sugerir o processo: da peça ativa ou, na montagem, da 1ª ocorrência
        /// selecionada. Espessura = menor lado da planificada (se houver) ou do corpo. False se não deu para ler.
        /// </summary>
        public static bool Peek(object activeDocument, out string materialLabel, out double thicknessMm)
        {
            materialLabel = null; thicknessMm = 0;
            try
            {
                dynamic doc = activeDocument;
                int type = 0; try { type = (int)doc.Type; } catch { }
                if (type == DocAssembly)
                {
                    dynamic ss = doc.SelectSet;
                    if ((int)ss.Count < 1) return false;
                    dynamic item = ss.Item(1);
                    object d = null;
                    try { d = item.OccurrenceDocument; } catch { }
                    if (d == null) { try { d = item.ImmediateParent.OccurrenceDocument; } catch { } }
                    if (d == null) return false;
                    doc = d;
                    try { if ((int)doc.Type == DocAssembly) return false; } catch { }
                }
                materialLabel = PlateCncDxf.MaterialLabel(ReadProperty(doc, "MechanicalModeling", "Material"));
                dynamic body = null;
                try { if ((int)doc.FlatPatternModels.Count > 0) body = doc.FlatPatternModels.Item(1).Body; } catch { }
                if (body == null) body = doc.Models.Item(1).Body;
                double[] a, b;
                Range(body, out a, out b);
                thicknessMm = Units.MToMm(Enumerable.Range(0, 3).Min(k => b[k] - a[k]));
                return thicknessMm > 0;
            }
            catch { return false; }
        }

        public static PlateCncDxfResult ExportActive(object activeDocument, CutProcess process = CutProcess.Cnc)
        {
            var result = new PlateCncDxfResult { Process = process };
            dynamic doc = activeDocument;
            string full = null;
            try { full = (string)doc.FullName; } catch { }
            if (string.IsNullOrEmpty(full) || !Path.IsPathRooted(full))
            {
                result.Message = "Salve o documento antes: o DXF vai para a pasta dele.";
                return result;
            }
            result.Folder = Path.Combine(Path.GetDirectoryName(full), CutProcessRules.FolderName(process));

            int type = 0;
            try { type = (int)doc.Type; } catch { }
            var targets = new List<KeyValuePair<object, string>>();   // (documento da peça, arquivo)
            var quantity = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (type == DocAssembly)
            {
                var docs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                CountOccurrences(doc, 1, quantity, docs);
                foreach (string file in SelectedPartFiles(doc, docs))
                    targets.Add(new KeyValuePair<object, string>(docs[file], file));
                if (targets.Count == 0)
                {
                    result.Message = "Na MONTAGEM, selecione as peças (ou um subconjunto) que viram DXF e clique de novo.";
                    return result;
                }
            }
            else
            {
                targets.Add(new KeyValuePair<object, string>(activeDocument, full));
                quantity[full] = 1;
            }

            Directory.CreateDirectory(result.Folder);
            foreach (var t in targets.OrderBy(x => x.Value, StringComparer.OrdinalIgnoreCase))
            {
                string code = Path.GetFileNameWithoutExtension(t.Value);
                try
                {
                    int qty;
                    if (!quantity.TryGetValue(t.Value, out qty)) qty = 1;
                    // a chapa (.psm) aberta sozinha e sem padrão plano ganha um; na montagem, não se mexe na peça
                    bool mayCreate = type != DocAssembly;
                    PlateCncPart part = Analyze(t.Key, t.Value, qty, true, mayCreate);
                    if (part.Issue != null) { result.Skipped.Add($"{code}: {part.Issue}"); continue; }
                    result.Files.Add(Write(part, result.Folder, process));
                }
                catch (Exception ex)
                {
                    result.Skipped.Add($"{code}: {ex.GetBaseException().Message}");
                    Log.Error($"DXF {code}", ex);
                }
            }
            result.Ok = result.Files.Count > 0;
            if (!result.Ok && result.Message == null) result.Message = "Nenhuma peça virou DXF.";
            return result;
        }

        /// <summary>
        /// Lê a chapa: espessura, face inteira (contorno + passantes) e o fundo de cada canal.
        /// <paramref name="useFlatPattern"/>: peça com padrão plano é lida pela planificada, com as dobras.
        /// <paramref name="mayCreateFlatPattern"/>: CHAPA (.psm) dobrada sem padrão plano ganha um (fica alterada).
        /// </summary>
        public static PlateCncPart Analyze(object partDocument, string file, int quantity,
                                           bool useFlatPattern = false, bool mayCreateFlatPattern = false)
        {
            dynamic doc = partDocument;
            var p = new PlateCncPart { File = file, Code = Path.GetFileNameWithoutExtension(file), Quantity = quantity };
            try { p.Material = ReadProperty(doc, "MechanicalModeling", "Material"); } catch { }

            dynamic models = doc.Models;
            if ((int)models.Count < 1) { p.Issue = "peça sem corpo"; return p; }
            dynamic body = models.Item(1).Body;
            List<double[]> foldedCyl = null;
            if (useFlatPattern)
            {
                int nfp = 0; try { nfp = (int)doc.FlatPatternModels.Count; } catch { }
                if (nfp == 0 && mayCreateFlatPattern && IsSheetMetalDoc(doc) && !LooksLikePlate(body))
                {
                    string err = SheetMetalDrawingBuilder.CreateFlatPattern(doc);
                    if (err != null) { p.Issue = "chapa dobrada sem padrão plano, e não consegui criar: " + err; return p; }
                    p.FlatPatternCreated = true;
                    nfp = 1;
                }
                if (nfp > 0)
                {
                    dynamic fpm = doc.FlatPatternModels.Item(1);
                    bool upToDate = true; try { upToDate = (bool)fpm.IsUpToDate; } catch { }
                    if (!upToDate) { p.Issue = "padrão plano desatualizado: atualize-o na Solid Edge e gere de novo"; return p; }
                    p.FromFlatPattern = true;
                    foldedCyl = FoldedCylinders(body);
                    body = fpm.Body;
                }
            }
            double[] mn, mx;
            Range(body, out mn, out mx);
            double[] dim = { mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2] };
            int ax = Array.IndexOf(dim, dim.Min());
            int[] others = new[] { 0, 1, 2 }.Where(k => k != ax).OrderByDescending(k => dim[k]).ToArray();
            p.Axis = ax; p.LengthAxis = others[0]; p.Min = mn; p.Max = mx;
            p.ThicknessMm = Units.MToMm(dim[ax]);
            p.LengthMm = Units.MToMm(dim[others[0]]);
            p.WidthMm = Units.MToMm(dim[others[1]]);
            if (p.ThicknessMm > p.WidthMm / 3.0)
            {
                p.Issue = $"não é chapa plana ({Units.MToMm(dim[0]):0.#} x {Units.MToMm(dim[1]):0.#} x {Units.MToMm(dim[2]):0.#} mm)" +
                          (useFlatPattern ? "; se for chapa dobrada, crie o padrão plano" : "");
                return p;
            }

            // faces: paralelas à chapa (caixa sem espessura no eixo) e laterais (as que decidem a parede de canal)
            var parallel = new List<KeyValuePair<object, double[][]>>();
            var sides = new List<double[][]>();
            dynamic faces = body.Faces(QueryAll);
            int nf = faces.Count;
            for (int i = 1; i <= nf; i++)
            {
                dynamic f = faces.Item(i);
                double[] a, b;
                Range(f, out a, out b);
                if (b[ax] - a[ax] > 1e-6) sides.Add(new[] { a, b });
                else parallel.Add(new KeyValuePair<object, double[][]>((object)f, new[] { a, b }));
            }
            if (parallel.Count == 0) { p.Issue = "sem face plana paralela à espessura"; return p; }
            double zLo = parallel.Min(f => f.Value[0][ax]), zHi = parallel.Max(f => f.Value[0][ax]);
            // a caixa do corpo pode vir com folga (301.05: 500,01 num corpo de 500): a espessura e os
            // extremos que valem são os das faces planas
            if (Math.Abs((zHi - zLo) - dim[ax]) > 5e-5) { p.Issue = "as faces extremas não estão nas duas pontas da espessura"; return p; }
            mn[ax] = zLo; mx[ax] = zHi;
            p.ThicknessMm = Units.MToMm(zHi - zLo);
            if (foldedCyl != null) p.BendAreas = CutProcessRules.PairBends(foldedCyl, p.ThicknessMm);

            // fundos de canal: faces paralelas entre as duas faces extremas
            foreach (var f in parallel)
            {
                double z = f.Value[0][ax];
                if (Math.Abs(z - zLo) < 1e-6 || Math.Abs(z - zHi) < 1e-6) continue;
                dynamic face = f.Key;
                double[] n = Normal(face);
                int side = n[ax] > 0 ? 1 : -1;
                var g = new PlateCncGroove { OpenSide = side, DepthMm = Units.MToMm(side > 0 ? zHi - z : z - zLo) };
                dynamic loops = face.Loops;
                int nl = loops.Count;
                for (int l = 1; l <= nl; l++)
                {
                    dynamic edges = loops.Item(l).Edges;
                    var polys = new List<List<double[]>>();
                    bool wall = false;
                    int ne = edges.Count;
                    for (int e = 1; e <= ne; e++)
                    {
                        List<double[]> s = Sample(edges.Item(e));
                        polys.Add(s);
                        if (!wall && PlateCncDxf.IsGrooveWall(s[0], s[s.Count - 1], sides, ax, z, side)) wall = true;
                    }
                    if (wall) g.Edges.AddRange(polys); else g.ThroughLoops++;
                }
                if (g.Edges.Count > 0) p.Grooves.Add(g);
            }

            // vista pelo lado dos canais (maioria); contorno pela face INTEIRA, a do lado oposto
            p.ViewSide = p.Grooves.Count == 0 ? 1
                : (p.Grooves.Count(x => x.OpenSide > 0) >= p.Grooves.Count(x => x.OpenSide < 0) ? 1 : -1);
            double zFull;
            if (p.Grooves.Count > 0) zFull = p.ViewSide > 0 ? zLo : zHi;
            else
            {
                double aLo = parallel.Where(f => Math.Abs(f.Value[0][ax] - zLo) < 1e-6).Sum(f => (double)((dynamic)f.Key).Area);
                double aHi = parallel.Where(f => Math.Abs(f.Value[0][ax] - zHi) < 1e-6).Sum(f => (double)((dynamic)f.Key).Area);
                zFull = aHi >= aLo ? zHi : zLo;
            }
            // a face inteira pode vir em várias faces coplanares (na planificada: abas + zonas de dobra); a aresta
            // que duas delas dividem não é corte — e as que uma zona de dobra divide dão a linha de dobra
            var full = new List<KeyValuePair<bool, List<List<double[]>>>>();   // (é zona de dobra, arestas)
            foreach (var f in parallel.Where(x => Math.Abs(x.Value[0][ax] - zFull) < 1e-6))
            {
                dynamic face = f.Key;
                var es = new List<List<double[]>>();
                dynamic loops = face.Loops;
                int nl = loops.Count;
                for (int l = 1; l <= nl; l++)
                {
                    dynamic edges = loops.Item(l).Edges;
                    int ne = edges.Count;
                    for (int e = 1; e <= ne; e++) es.Add(Sample(edges.Item(e)));
                }
                bool bend = false;
                if (p.BendAreas != null && p.BendAreas.Count > 0)
                {
                    double area = 0; try { area = (double)face.Area * 1e6; } catch { }
                    bend = CutProcessRules.IsBendZone(area, p.BendAreas);
                }
                full.Add(new KeyValuePair<bool, List<List<double[]>>>(bend, es));
            }
            var count = new Dictionary<string, int>();
            foreach (var f in full)
                foreach (string k in f.Value.Select(EdgeKey).Distinct())
                { int c; count.TryGetValue(k, out c); count[k] = c + 1; }
            foreach (var f in full)
            {
                var shared = new List<List<double[]>>();
                foreach (List<double[]> e in f.Value)
                {
                    if (count[EdgeKey(e)] < 2) p.CutEdges.Add(e);
                    else if (f.Key && e.Count == 2) shared.Add(e);
                }
                List<double[]> mid = BendCenterLine(shared);
                if (mid != null) p.BendLines.Add(mid);
            }
            Log.Info($"DXF {p.Code}: {p.ThicknessMm:0.##} x {p.WidthMm:0.##} x {p.LengthMm:0.##} mm" +
                     (p.FromFlatPattern ? $" (planificada, {p.BendLines.Count} dobra(s))" : "") + ", " +
                     $"{p.CutEdges.Count} aresta(s) de corte, {p.Grooves.Count} canal(is) " +
                     string.Join(" ", p.Grooves.Select(x => $"[prof {x.DepthMm:0.##}, {x.Edges.Count} arestas, {x.ThroughLoops} passante(s)]")));
            return p;
        }

        /// <summary>Projeta na vista pelo lado dos canais e monta as entidades (sem COM).</summary>
        public static List<CncEntity> Entities(PlateCncPart p, out double outlineLengthMm, out double outlineWidthMm)
        {
            double[] n = new double[3]; n[p.Axis] = p.ViewSide;
            double[] x = new double[3]; x[p.LengthAxis] = 1;
            double[] y = { n[1] * x[2] - n[2] * x[1], n[2] * x[0] - n[0] * x[2], n[0] * x[1] - n[1] * x[0] };
            var corners = new List<double[]>();
            foreach (double a in new[] { p.Min[0], p.Max[0] })
                foreach (double b in new[] { p.Min[1], p.Max[1] })
                    foreach (double c in new[] { p.Min[2], p.Max[2] })
                        corners.Add(new[] { a, b, c });
            double ox = corners.Min(c => Dot(c, x)), oy = corners.Min(c => Dot(c, y));
            Func<double[], double[]> to2 = q => new[] { Units.MToMm(Dot(q, x) - ox), Units.MToMm(Dot(q, y) - oy) };

            var ents = new List<CncEntity>();
            var cutPts = new List<double[]>();
            foreach (List<double[]> e in p.CutEdges)
            {
                List<double[]> q = e.Select(to2).ToList();
                cutPts.AddRange(q);
                ents.AddRange(PlateCncDxf.FromSamples(PlateCncDxf.CutLayer, q));
            }
            foreach (PlateCncGroove g in p.Grooves)
            {
                string layer = PlateCncDxf.GrooveLayer(g.DepthMm, g.OpenSide != p.ViewSide);
                foreach (List<double[]> e in g.Edges) ents.AddRange(PlateCncDxf.FromSamples(layer, e.Select(to2).ToList()));
            }
            foreach (List<double[]> b in p.BendLines)
                ents.AddRange(PlateCncDxf.FromSamples(CutProcessRules.BendLayer, b.Select(to2).ToList()));
            outlineLengthMm = cutPts.Count == 0 ? 0 : cutPts.Max(q => q[0]) - cutPts.Min(q => q[0]);
            outlineWidthMm = cutPts.Count == 0 ? 0 : cutPts.Max(q => q[1]) - cutPts.Min(q => q[1]);
            return ents;
        }

        public static PlateCncFile Write(PlateCncPart p, string folder, CutProcess process = CutProcess.Cnc)
        {
            double l, w;
            var adj = new CutProcessRules.Adjustment();
            List<CncEntity> ents = CutProcessRules.Apply(Entities(p, out l, out w), process, p.ThicknessMm, l, w, adj);
            string path = Path.Combine(folder, PlateCncDxf.FileName(p.Code, p.Material, p.ThicknessMm, p.Quantity));
            Func<string, bool> groove = x => x.StartsWith(CutProcessRules.GroovePrefix, StringComparison.Ordinal);
            var f = new PlateCncFile
            {
                Code = p.Code, Path = path, Replaced = File.Exists(path),
                Material = PlateCncDxf.MaterialLabel(p.Material), ThicknessMm = p.ThicknessMm,
                CutEntities = ents.Count(e => e.Layer == PlateCncDxf.CutLayer),
                GrooveEntities = ents.Count(e => groove(e.Layer)),
                BendLines = p.BendLines.Count, FromFlatPattern = p.FromFlatPattern, FlatPatternCreated = p.FlatPatternCreated,
                OutlineLengthMm = l, OutlineWidthMm = w,
                OutlineMatches = Math.Abs(l - p.LengthMm) < 0.05 && Math.Abs(w - p.WidthMm) < 0.05,
            };
            f.MaterialWarning = CutProcessRules.MaterialWarning(process, f.Material);
            f.GrooveLayers.AddRange(ents.Select(e => e.Layer).Where(groove).Distinct());
            f.DrillDiameters.AddRange(adj.DrillDiameters);
            f.DroppedGrooveLayers.AddRange(adj.DroppedGrooveLayers);
            File.WriteAllText(path, PlateCncDxf.Write(ents), System.Text.Encoding.ASCII);   // conteúdo só ASCII (camadas e números)
            Log.Info($"DXF {CutProcessRules.Label(process)} {p.Code}: {path} — contorno {l:0.##} x {w:0.##} mm ({(f.OutlineMatches ? "confere" : "DIFERE")} do 3D), " +
                     $"{f.CutEntities} de corte, {f.GrooveEntities} de canal, {f.BendLines} dobra(s), {f.DrillDiameters.Count} a furar, " +
                     $"{f.DroppedGrooveLayers.Count} canal(is) ignorado(s)");
            return f;
        }

        /// <summary>Chave da aresta pelas pontas e pelo meio (0,001 mm), igual nos dois sentidos.</summary>
        public static string EdgeKey(List<double[]> e)
        {
            Func<double[], string> k = q => string.Join(",", q.Select(v => Math.Round(v * 1e6).ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
            string a = k(e[0]), b = k(e[e.Count - 1]), m = k(e[e.Count / 2]);
            if (e.Count == 2) m = k(new[] { (e[0][0] + e[1][0]) / 2, (e[0][1] + e[1][1]) / 2, (e[0][2] + e[1][2]) / 2 });
            return string.CompareOrdinal(a, b) <= 0 ? a + "|" + m + "|" + b : b + "|" + m + "|" + a;
        }

        /// <summary>
        /// Linha de centro da zona de dobra: o meio das duas retas que ela divide com as abas (as mais longas,
        /// paralelas). Null se a zona não tem esse par.
        /// </summary>
        public static List<double[]> BendCenterLine(List<List<double[]>> shared)
        {
            if (shared.Count < 2) return null;
            Func<List<double[]>, double> len = e => Dist(e[0], e[1]);
            var two = shared.OrderByDescending(len).Take(2).ToList();
            double[] a0 = two[0][0], a1 = two[0][1], b0 = two[1][0], b1 = two[1][1];
            if (Math.Abs(len(two[0]) - len(two[1])) > 1e-5) return null;
            if (Dist(a0, b0) > Dist(a0, b1)) { double[] t = b0; b0 = b1; b1 = t; }
            Func<double[], double[], double[]> mid = (u, v) => new[] { (u[0] + v[0]) / 2, (u[1] + v[1]) / 2, (u[2] + v[2]) / 2 };
            return new List<double[]> { mid(a0, b0), mid(a1, b1) };
        }

        /// <summary>(raio mm, área mm²) das faces cilíndricas parciais do dobrado (as de furo são inteiras, 2 arestas).</summary>
        private static List<double[]> FoldedCylinders(dynamic body)
        {
            var cyl = new List<double[]>();
            dynamic faces = body.Faces(QueryAll);
            int n = faces.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic f = faces.Item(i);
                double r;
                try { r = (double)f.Geometry.Radius; } catch { continue; }
                int ne = 0; try { ne = (int)f.Edges.Count; } catch { }
                if (ne < 4) continue;
                cyl.Add(new[] { Units.MToMm(r), (double)f.Area * 1e6 });
            }
            return cyl;
        }

        private static bool IsSheetMetalDoc(dynamic doc)
        {
            try { int t = (int)doc.Type; return t == 4 || t == 9; } catch { return false; }
        }

        /// <summary>Corpo com cara de placa (espessura ≤ 1/3 da largura)? Igual ao teste do <see cref="Analyze"/>.</summary>
        private static bool LooksLikePlate(dynamic body)
        {
            double[] a, b;
            Range(body, out a, out b);
            double[] d = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
            Array.Sort(d);
            return d[0] <= d[1] / 3.0;
        }

        // ---------------------------------------------------------------- montagem

        /// <summary>
        /// Quantidade total de cada arquivo na montagem: as ocorrências dentro de um subconjunto contam
        /// tantas vezes quantas o subconjunto aparece (filho × pai, em cada nível).
        /// </summary>
        private static void CountOccurrences(dynamic top, int mult, Dictionary<string, int> qty, Dictionary<string, object> docs)
        {
            var children = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            ReadChildren(top, "", children, docs);
            Accumulate("", mult, children, qty);
        }

        private static void ReadChildren(dynamic asm, string key, Dictionary<string, Dictionary<string, int>> children, Dictionary<string, object> docs)
        {
            var mine = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            children[key] = mine;
            dynamic occs = asm.Occurrences;
            int n = occs.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic o = occs.Item(i);
                string f; try { f = (string)o.OccurrenceFileName; } catch { continue; }
                int c; mine.TryGetValue(f, out c); mine[f] = c + 1;
                if (docs.ContainsKey(f)) continue;
                object d = null; try { d = o.OccurrenceDocument; } catch { }
                if (d == null) continue;
                docs[f] = d;
                if (f.EndsWith(".asm", StringComparison.OrdinalIgnoreCase) && !children.ContainsKey(f)) ReadChildren(d, f, children, docs);
            }
        }

        private static void Accumulate(string key, int mult, Dictionary<string, Dictionary<string, int>> children, Dictionary<string, int> qty)
        {
            Dictionary<string, int> mine;
            if (!children.TryGetValue(key, out mine)) return;
            foreach (var kv in mine)
            {
                int c; qty.TryGetValue(kv.Key, out c); qty[kv.Key] = c + kv.Value * mult;
                if (kv.Key.EndsWith(".asm", StringComparison.OrdinalIgnoreCase)) Accumulate(kv.Key, kv.Value * mult, children, qty);
            }
        }

        /// <summary>Arquivos de peça das ocorrências selecionadas; subconjunto selecionado = todas as peças dele.</summary>
        private static List<string> SelectedPartFiles(dynamic asm, Dictionary<string, object> docs)
        {
            var files = new List<string>();
            dynamic ss; try { ss = asm.SelectSet; } catch { return files; }
            int n; try { n = ss.Count; } catch { return files; }
            for (int i = 1; i <= n; i++)
            {
                dynamic item; try { item = ss.Item(i); } catch { continue; }
                string f = null;
                try { f = (string)item.OccurrenceFileName; } catch { }
                if (f == null) { try { f = (string)item.ImmediateParent.OccurrenceFileName; } catch { } }   // seleção embrulhada
                if (f == null) continue;
                AddPartFiles(f, docs, files);
            }
            return files;
        }

        private static void AddPartFiles(string file, Dictionary<string, object> docs, List<string> files)
        {
            if (!file.EndsWith(".asm", StringComparison.OrdinalIgnoreCase))
            {
                if (docs.ContainsKey(file) && !files.Contains(file, StringComparer.OrdinalIgnoreCase)) files.Add(file);
                return;
            }
            object d; if (!docs.TryGetValue(file, out d)) return;
            dynamic occs = ((dynamic)d).Occurrences;
            int n = occs.Count;
            for (int i = 1; i <= n; i++)
            {
                string f; try { f = (string)occs.Item(i).OccurrenceFileName; } catch { continue; }
                AddPartFiles(f, docs, files);
            }
        }

        // ---------------------------------------------------------------- COM

        /// <summary>Caixa EXATA quando o objeto tem (a de <c>GetRange</c> pode vir com folga); senão a comum.</summary>
        private static void Range(dynamic o, out double[] a, out double[] b)
        {
            a = new double[3]; b = new double[3];
            try { o.GetExactRange(ref a, ref b); return; }
            catch { a = new double[3]; b = new double[3]; }
            o.GetRange(ref a, ref b);
        }

        private static double[] Normal(dynamic face)
        {
            double[] mn = new double[2], mx = new double[2];
            face.GetParamRange(ref mn, ref mx);
            double[] uv = { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2 };
            double[] n = new double[3];
            face.GetNormal(1, ref uv, ref n);
            return n;
        }

        /// <summary>Reta = 2 pontos; curva = 24 segmentos (a parte pura reconhece círculo e arco).</summary>
        private static List<double[]> Sample(dynamic edge)
        {
            double p0 = 0, p1 = 0;
            edge.GetParamExtents(out p0, out p1);
            Func<double, double[]> at = t =>
            {
                double[] prm = { t };
                double[] q = new double[3];
                edge.GetPointAtParam(1, ref prm, ref q);
                return q;
            };
            double[] a = at(p0), b = at(p1), m = at((p0 + p1) / 2);
            double[] mid = { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 };
            if (Dist(m, mid) < 1e-7 && Dist(a, b) > 1e-7) return new List<double[]> { a, b };
            var r = new List<double[]>();
            const int n = 24;
            for (int i = 0; i <= n; i++) r.Add(at(p0 + (p1 - p0) * i / n));
            return r;
        }

        internal static string ReadProperty(dynamic doc, string set, string name)
        {
            dynamic pr = FindProperty(doc, set, name);
            return pr == null ? null : Convert.ToString(pr.Value);
        }

        /// <summary>
        /// A propriedade pelo nome — aceita nomes alternativos separados por '|' porque alguns vêm
        /// traduzidos pela SE ("Título" na SE em português, "Title" em inglês). Null se não existir.
        /// </summary>
        internal static object FindProperty(dynamic doc, string set, string names)
        {
            string[] alt = names.Split('|');
            dynamic sets = doc.Properties;
            int ns = sets.Count;
            for (int i = 1; i <= ns; i++)
            {
                dynamic s = sets.Item(i);
                if ((string)s.Name != set) continue;
                int np = s.Count;
                for (int j = 1; j <= np; j++)
                {
                    dynamic pr = s.Item(j);
                    string n = null;
                    try { n = (string)pr.Name; } catch { }
                    if (n != null && alt.Contains(n)) return (object)pr;
                }
            }
            return null;
        }

        /// <summary>Grava a propriedade (só no documento aberto: ele fica alterado, sem salvar).</summary>
        internal static bool WriteProperty(dynamic doc, string set, string names, string value)
        {
            string[] alt = names.Split('|');
            dynamic sets = doc.Properties;
            int ns = sets.Count;
            for (int i = 1; i <= ns; i++)
            {
                dynamic s = sets.Item(i);
                if ((string)s.Name != set) continue;
                int np = s.Count;
                for (int j = 1; j <= np; j++)
                {
                    dynamic pr = s.Item(j);
                    string n = null;
                    try { n = (string)pr.Name; } catch { }
                    if (n == null || !alt.Contains(n)) continue;
                    pr.Value = value;
                    s.Save();
                    return true;
                }
            }
            return false;
        }

        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        private static double Dist(double[] a, double[] b) =>
            Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
    }
}
