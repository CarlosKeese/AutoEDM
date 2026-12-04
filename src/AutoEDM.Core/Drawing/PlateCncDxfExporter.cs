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
        public List<PlateCncFile> Files { get; } = new List<PlateCncFile>();
        /// <summary>"código: motivo" das peças que não viraram DXF.</summary>
        public List<string> Skipped { get; } = new List<string>();
    }

    /// <summary>
    /// DXF de corte CNC de chapas plásticas (PVC, policarbonato…) com canais de encaixe — trazido da revisão
    /// do SaltSpray (2026-11-24), onde gerou os 29 arquivos de "4- CORTES CNC". Só LÊ o modelo e grava .dxf.
    ///
    /// PEÇA ativa (.par/.psm): um DXF, quantidade 1. MONTAGEM ativa: as peças das ocorrências SELECIONADAS
    /// (subconjunto selecionado = todas as peças dele), com a quantidade contada na montagem inteira.
    /// Pasta: "CORTES CNC" ao lado do documento ativo. Nome: "código - MATERIAL - esp mm - N pc.dxf".
    /// </summary>
    public static class PlateCncDxfExporter
    {
        public const string FolderName = "CORTES CNC";
        private const int DocAssembly = 3;   // igAssemblyDocument
        private const int QueryAll = 1;      // igQueryAll

        public static PlateCncDxfResult ExportActive(object activeDocument)
        {
            var result = new PlateCncDxfResult();
            dynamic doc = activeDocument;
            string full = null;
            try { full = (string)doc.FullName; } catch { }
            if (string.IsNullOrEmpty(full) || !Path.IsPathRooted(full))
            {
                result.Message = "Salve o documento antes: o DXF vai para a pasta dele.";
                return result;
            }
            result.Folder = Path.Combine(Path.GetDirectoryName(full), FolderName);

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
                    PlateCncPart part = Analyze(t.Key, t.Value, qty);
                    if (part.Issue != null) { result.Skipped.Add($"{code}: {part.Issue}"); continue; }
                    result.Files.Add(Write(part, result.Folder));
                }
                catch (Exception ex)
                {
                    result.Skipped.Add($"{code}: {ex.GetBaseException().Message}");
                    Log.Error($"DXF CNC {code}", ex);
                }
            }
            result.Ok = result.Files.Count > 0;
            if (!result.Ok && result.Message == null) result.Message = "Nenhuma peça virou DXF.";
            return result;
        }

        /// <summary>Lê a chapa: espessura, face inteira (contorno + passantes) e o fundo de cada canal.</summary>
        public static PlateCncPart Analyze(object partDocument, string file, int quantity)
        {
            dynamic doc = partDocument;
            var p = new PlateCncPart { File = file, Code = Path.GetFileNameWithoutExtension(file), Quantity = quantity };
            try { p.Material = ReadProperty(doc, "MechanicalModeling", "Material"); } catch { }

            dynamic models = doc.Models;
            if ((int)models.Count < 1) { p.Issue = "peça sem corpo"; return p; }
            dynamic body = models.Item(1).Body;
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
                p.Issue = $"não é chapa plana ({Units.MToMm(dim[0]):0.#} x {Units.MToMm(dim[1]):0.#} x {Units.MToMm(dim[2]):0.#} mm)";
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
            foreach (var f in parallel.Where(x => Math.Abs(x.Value[0][ax] - zFull) < 1e-6))
            {
                dynamic loops = ((dynamic)f.Key).Loops;
                int nl = loops.Count;
                for (int l = 1; l <= nl; l++)
                {
                    dynamic edges = loops.Item(l).Edges;
                    int ne = edges.Count;
                    for (int e = 1; e <= ne; e++) p.CutEdges.Add(Sample(edges.Item(e)));
                }
            }
            Log.Info($"DXF CNC {p.Code}: {p.ThicknessMm:0.##} x {p.WidthMm:0.##} x {p.LengthMm:0.##} mm, " +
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
            outlineLengthMm = cutPts.Count == 0 ? 0 : cutPts.Max(q => q[0]) - cutPts.Min(q => q[0]);
            outlineWidthMm = cutPts.Count == 0 ? 0 : cutPts.Max(q => q[1]) - cutPts.Min(q => q[1]);
            return ents;
        }

        public static PlateCncFile Write(PlateCncPart p, string folder)
        {
            double l, w;
            List<CncEntity> ents = Entities(p, out l, out w);
            string path = Path.Combine(folder, PlateCncDxf.FileName(p.Code, p.Material, p.ThicknessMm, p.Quantity));
            var f = new PlateCncFile
            {
                Code = p.Code, Path = path, Replaced = File.Exists(path),
                CutEntities = ents.Count(e => e.Layer == PlateCncDxf.CutLayer),
                GrooveEntities = ents.Count(e => e.Layer != PlateCncDxf.CutLayer),
                OutlineLengthMm = l, OutlineWidthMm = w,
                OutlineMatches = Math.Abs(l - p.LengthMm) < 0.05 && Math.Abs(w - p.WidthMm) < 0.05,
            };
            f.GrooveLayers.AddRange(ents.Select(e => e.Layer).Where(x => x != PlateCncDxf.CutLayer).Distinct());
            File.WriteAllText(path, PlateCncDxf.Write(ents), System.Text.Encoding.ASCII);   // conteúdo só ASCII (camadas e números)
            Log.Info($"DXF CNC {p.Code}: {path} — contorno {l:0.##} x {w:0.##} mm ({(f.OutlineMatches ? "confere" : "DIFERE")} do 3D), " +
                     $"{f.CutEntities} de corte, {f.GrooveEntities} de canal");
            return f;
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
