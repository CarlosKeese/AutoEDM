using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AutoEDM.Diagnostics;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Simulation;
using AutoEDM.WireCam.Toolpath;

namespace AutoEDM.Wedm
{
    public sealed class WedmProgramResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; }

        /// <summary>A peça de corte lida (nome e caminho do .par).</summary>
        public string PartName { get; set; }
        public string PartPath { get; set; }

        /// <summary>As figuras extraídas (com o furo de partida de cada uma, nas coordenadas da peça).</summary>
        public WedmContourResult Contour { get; set; }

        public string IsoText { get; set; }
        public byte[] IsoBytes { get; set; }
        /// <summary>Onde o programa vai (ou foi) gravado: ao lado do .par.</summary>
        public string IsoPath { get; set; }
        public bool Written { get; set; }
        public bool Replaced { get; set; }

        /// <summary>O próprio ISO relido: passadas, comprimento, inclinação e avisos de leitura (auto-conferência).</summary>
        public WireSimulation Check { get; set; }
        /// <summary>De onde veio o perfil da máquina.</summary>
        public string ProfileSource { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// F5 do CAM de fio (docs/PLANO_WEDM_CAM.md): da peça de corte <c>&lt;peça&gt;_WEDM.CUTnn.par</c> ao programa da CUT 20.
    /// O Carlos modela essa peça já montada como vai na máquina (bordas da superfície = planos), sozinha ou como
    /// ocorrência da montagem <c>&lt;peça&gt;_WEDM.asm</c>. Uma ou várias figuras, cada uma com o seu furo de partida
    /// (círculo desenhado ou centro de área), em coordenadas absolutas da peça. O programa é relido pelo interpretador antes de sair, e o arquivo vai ao lado do .par com o nome
    /// da amostra + sufixo (<c>&lt;peça&gt;_wedm.cutNN_autoedm.ISO</c>). Só lê o modelo.
    /// </summary>
    public static class WedmProgram
    {
        const int IgPartDocument = 1, IgAssemblyDocument = 3;

        static readonly Regex CutName = new Regex(@"^(.*)_WEDM\.CUT(\d+)$", RegexOptions.IgnoreCase);

        /// <summary>
        /// "15335.109_WEDM.CUT01.par" → "15335.109_wedm.cut01_autoedm.ISO". O nome da amostra SEM o sufixo é o que o
        /// próprio Pitágoras grava na mesma pasta (visto na pasta WEDM da 15335.109 em 02/12): o sufixo impede o AutoEDM de
        /// substituir o programa do Pitágoras enquanto não for validado na máquina.
        /// </summary>
        public static string IsoFileName(string partPathOrName)
        {
            string name = Path.GetFileNameWithoutExtension(partPathOrName ?? "");
            var m = CutName.Match(name);
            return (m.Success ? m.Groups[1].Value + "_wedm.cut" + m.Groups[2].Value : name) + Suffix + ".ISO";
        }

        public const string Suffix = "_autoedm";

        /// <summary>Perfil da máquina: a cópia real em %LOCALAPPDATA%\AutoEDM\wedm\cut20.json, ou o modelo embutido.</summary>
        public static PostProfile LoadProfile(out string source)
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoEDM", "wedm", "cut20.json");
            if (File.Exists(path))
            {
                source = path;
                return PostProfile.Load(path);
            }
            source = "modelo embutido (formato da amostra do Pitágoras)";
            return PostProfile.Cut20Pitagoras();
        }

        /// <summary>
        /// Monta o programa a partir das figuras já extraídas. Lógica pura. Coordenadas absolutas da peça, como o Pitágoras
        /// grava (amostras 15335.201/203): cada figura vai ao seu furo e refaz o G92 lá; furo na origem, sem deslocamento.
        /// </summary>
        public static WedmProgramResult Generate(WedmContourResult contour, string partName, string partPath, PostProfile profile, DateTime now,
            int? passes = null)
        {
            var res = new WedmProgramResult { Contour = contour, PartName = partName, PartPath = partPath };
            if (contour == null || !contour.Ok)
                return Fail(res, contour?.Message ?? "Contorno não extraído.");
            res.Warnings.AddRange(contour.Warnings);

            try
            {
                var figures = new List<WireFigure>();
                foreach (var f in contour.Figures)
                {
                    var cut = profile.Cut ?? new CutParameters();
                    var mine = new CutParameters
                    {
                        StartX = f.Start.X, StartY = f.Start.Y, Side = f.Side,
                        LeadRadius = cut.LeadRadius, BridgeLength = cut.BridgeLength,
                        MaxArcSweepDegrees = cut.MaxArcSweepDegrees, FullCircleParts = cut.FullCircleParts,
                        OpenLeadLength = cut.OpenLeadLength, OpenLeadWithoutOffset = cut.OpenLeadWithoutOffset,
                        Passes = PassList(cut.Passes, passes),
                    };
                    figures.Add(new WireFigure { Path = WirePathBuilder.Build(f.Contour, mine), TwoPlane = contour.TwoPlane, Open = f.Open });
                }
                var job = new WireJob
                {
                    Title = Path.GetFileNameWithoutExtension(partName ?? "PECA") + " - 1",
                    SourcePath = partPath ?? partName ?? "",
                    Created = now,
                    MainPlaneHeight = contour.LowerZ,
                    PartHeight = contour.Height,
                };
                var program = Cut20Post.Generate(figures, job, profile);
                res.IsoBytes = IsoWriter.ToBytes(program, profile);
                res.IsoText = profile.GetEncoding().GetString(res.IsoBytes);
            }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            // auto-conferência: o que vai para a máquina é relido como a simulação lê
            res.Check = WireSimulation.Build(IsoReader.Parse(res.IsoText));
            if (res.Check.Problems.Count > 0)
                return Fail(res, "O programa gerado não passou na releitura:\n" + string.Join("\n", res.Check.Problems.Take(10)));

            res.Ok = true;
            return res;
        }

        /// <summary>
        /// As <paramref name="count"/> primeiras passadas do perfil; a mais, Cn/Hn em sequência. O número de passadas é escolha
        /// por peça (1 na 15335.211 cut01, 2 nas 2D, 3 na 109), perguntado no botão.
        /// </summary>
        public static List<PassParameters> PassList(List<PassParameters> profilePasses, int? count)
        {
            var list = new List<PassParameters>(profilePasses ?? new List<PassParameters>());
            if (!count.HasValue) return list;
            if (count.Value < 1) throw new ArgumentException("O programa precisa de pelo menos uma passada.");
            while (list.Count > count.Value) list.RemoveAt(list.Count - 1);
            while (list.Count < count.Value) list.Add(new PassParameters { Condition = list.Count + 1, Offset = list.Count + 1, Bridge = list.Count == 0 });
            return list;
        }

        /// <summary>"3 figuras: (59; -15) matriz, (10; 2) macho" — para as mensagens.</summary>
        public static string DescribeStarts(WedmContourResult contour)
        {
            if (contour == null || contour.Figures.Count == 0) return "";
            return string.Join(", ", contour.Figures.Select(f => f.Start + (f.Open ? " perfil aberto" : f.Punch ? " macho" : " matriz")));
        }

        // ------------------------------------------------------------------ COM

        /// <summary>Lê a peça de corte e monta o programa, SEM gravar.</summary>
        public static WedmProgramResult Plan(object doc, int? passes = null)
        {
            string why;
            object part = ResolveCutPart(doc, out why);
            if (part == null) return new WedmProgramResult { Message = why };

            dynamic p = part;
            string name = null, full = null;
            try { name = (string)p.Name; } catch { }
            try { full = (string)p.FullName; } catch { }

            WedmContourResult contour = WedmContourExtractor.Extract(part);
            string source;
            PostProfile profile = LoadProfile(out source);
            var res = Generate(contour, name, full, profile, DateTime.Now, passes);
            res.ProfileSource = source;
            if (!string.IsNullOrWhiteSpace(full) && File.Exists(full))
                res.IsoPath = Path.Combine(Path.GetDirectoryName(full), IsoFileName(full));
            else if (res.Ok)
                res.Warnings.Add("A peça de corte ainda não foi salva: o programa só pode ser gravado depois de salvar o .par.");
            Log.Info("WEDM programa: " + (res.Ok
                ? $"'{name}' → {IsoFileName(name)}, {res.Check.Moves.Count} movimento(s), {res.Check.PassCount} passada(s), caminho {res.Check.Length:0.###} mm."
                : "recusado — " + res.Message));
            return res;
        }

        /// <summary>Lê, monta e grava o .ISO ao lado do .par.</summary>
        public static WedmProgramResult Write(object doc, int? passes = null)
        {
            var res = Plan(doc, passes);
            if (!res.Ok) return res;
            if (res.IsoPath == null) return Fail(res, "Salve a peça de corte (.par) antes: o programa é gravado ao lado dela.");
            res.Replaced = File.Exists(res.IsoPath);
            File.WriteAllBytes(res.IsoPath, res.IsoBytes);
            res.Written = true;
            Log.Info($"WEDM programa: gravado '{res.IsoPath}'{(res.Replaced ? " (substituído)" : "")}.");
            return res;
        }

        /// <summary>
        /// A peça de corte: a PEÇA ativa; numa MONTAGEM, a ocorrência selecionada ou, sem seleção, a única ocorrência
        /// <c>*_WEDM.CUTnn</c>. Só leitura em contexto: nada de abrir, salvar ou fechar a peça (memória do projeto).
        /// </summary>
        public static object ResolveCutPart(object doc, out string why)
        {
            why = null;
            dynamic d = doc;
            int type = -1;
            try { type = (int)d.Type; } catch { }
            if (type == IgPartDocument) return doc;
            if (type != IgAssemblyDocument)
            {
                why = "Abra a peça de corte (<peça>_WEDM.CUTnn.par) ou a montagem WEDM com ela.";
                return null;
            }

            var picked = new List<dynamic>();
            try
            {
                dynamic ss = d.SelectSet;
                int n = ss.Count;
                for (int i = 1; i <= n; i++)
                {
                    dynamic item = ss.Item(i);
                    dynamic occ = AsOccurrence(item);
                    if (occ != null) picked.Add(occ);
                }
            }
            catch { }

            if (picked.Count == 0)
            {
                try
                {
                    dynamic occs = d.Occurrences;
                    int n = occs.Count;
                    for (int i = 1; i <= n; i++)
                    {
                        dynamic occ = occs.Item(i);
                        string f = null;
                        try { f = (string)occ.OccurrenceFileName; } catch { }
                        if (f != null && CutName.IsMatch(Path.GetFileNameWithoutExtension(f))) picked.Add(occ);
                    }
                }
                catch { }
                if (picked.Count == 0)
                {
                    why = "Nenhuma peça de corte (<peça>_WEDM.CUTnn.par) na montagem. Selecione a ocorrência da peça de corte.";
                    return null;
                }
                if (picked.Count > 1)
                {
                    why = $"A montagem tem {picked.Count} peças de corte (CUTnn). Selecione a do programa a gerar.";
                    return null;
                }
            }
            else if (picked.Count > 1)
            {
                why = "Selecione UMA ocorrência (a peça de corte).";
                return null;
            }

            object part = null;
            try { part = picked[0].OccurrenceDocument; } catch { }
            int ptype = -1;
            try { ptype = (int)((dynamic)part).Type; } catch { }
            if (part == null || ptype != IgPartDocument)
            {
                why = "A ocorrência escolhida não é uma peça (.par).";
                return null;
            }
            return part;
        }

        /// <summary>Item da seleção como ocorrência (direto, ou o pai de uma face/aresta selecionada dentro dela).</summary>
        static dynamic AsOccurrence(dynamic item)
        {
            try { string f = (string)item.OccurrenceFileName; return item; } catch { }
            try { dynamic parent = item.ImmediateParent; string f = (string)parent.OccurrenceFileName; return parent; } catch { }
            return null;
        }

        static WedmProgramResult Fail(WedmProgramResult res, string message)
        {
            res.Ok = false;
            res.Message = message;
            return res;
        }
    }
}
