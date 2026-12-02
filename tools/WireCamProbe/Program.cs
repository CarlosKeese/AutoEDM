using System;
using System.Globalization;
using System.IO;
using System.Linq;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Wedm;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Toolpath;

namespace AutoEDM.Tools.WireCamProbe
{
    /// <summary>
    /// F3 do CAM de fio: peça ATIVA → contorno de dois planos → caminho → ISO da CUT 20. SÓ LEITURA no modelo; o ISO vai
    /// para a pasta temporária. Com um ISO de referência no argumento, compara bloco a bloco (sem comentários),
    /// com a origem do programa no furo de partida, como o Pitágoras faz.
    /// Uso: WireCamProbe [referencia.ISO] [--ocorrencia=N] [--faces]  ·  WireCamProbe --simular arquivo.ISO
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Log.OnMessage += (level, msg) => Console.WriteLine("[" + level + "] " + msg);

            // --simular arquivo.ISO: a janela da F4, sem Solid Edge
            int sim = Array.IndexOf(args, "--simular");
            if (sim >= 0)
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                var form = new AutoEDM.AddIn.UI.WireSimulationForm(sim + 1 < args.Length ? args[sim + 1] : null);
                // --png=arquivo.png[,fração]: desenha a janela num arquivo sem mostrar (conferência sem tela)
                string png = args.FirstOrDefault(a => a.StartsWith("--png="));
                if (png != null)
                {
                    string[] parts = png.Substring(6).Split(',');
                    form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    form.Location = new System.Drawing.Point(-5000, -5000);
                    form.ShowInTaskbar = false;
                    form.Show();
                    System.Windows.Forms.Application.DoEvents();
                    if (parts.Length > 1) form.SetFraction(double.Parse(parts[1], CultureInfo.InvariantCulture));
                    using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(parts[0], System.Drawing.Imaging.ImageFormat.Png);
                    }
                    form.Close();
                    return 0;
                }
                System.Windows.Forms.Application.Run(form);
                return 0;
            }

            using (var connector = new SolidEdgeConnector())
            {
                dynamic app = connector.Connect(startIfNotRunning: false, makeVisible: false);
                if (app == null) { Console.WriteLine("Nenhuma Solid Edge aberta."); return 1; }
                dynamic doc = app.ActiveDocument;
                // --ocorrencia=N: a peça de corte dentro da montagem WEDM (só leitura, nada de abrir/salvar em contexto)
                foreach (string a in args)
                    if (a.StartsWith("--ocorrencia="))
                        doc = doc.Occurrences.Item(int.Parse(a.Substring(13))).OccurrenceDocument;
                string name = (string)doc.Name;
                Console.WriteLine("Peça ativa: " + name);
                if (Array.IndexOf(args, "--faces") >= 0) return ListFaces(doc);
                if (Array.IndexOf(args, "--plano") >= 0) return PlanProgram(doc, args);
                if (Array.IndexOf(args, "--ordem") >= 0)
                {
                    // ordem das curvas como o leitor as entrega (a ordem do CAD), pelo centro de cada círculo
                    var read = WedmCurveReader.Read((object)doc);
                    int k = 0;
                    foreach (var wc in read.Curves)
                        Console.WriteLine("  " + (++k) + ": " + (wc.Center != null ? wc.Center[0].ToString("0.####", CultureInfo.InvariantCulture) + " " + wc.Center[1].ToString("0.####", CultureInfo.InvariantCulture) : wc.Kind.ToString()));
                    return 0;
                }

                WedmContourResult res = WedmContourExtractor.Extract((object)doc);
                Console.WriteLine();
                Console.WriteLine(res.Summary());
                foreach (var w in res.Warnings) Console.WriteLine("  aviso: " + w);
                if (res.Report != null) foreach (var n in res.Report.Notes) Console.WriteLine("  nota: " + n);
                if (!res.Ok) return 2;

                var c = res.Contour;
                Console.WriteLine();
                Console.WriteLine("Elementos (base | topo):");
                for (int i = 0; i < c.Count; i++)
                    Console.WriteLine("  " + (i + 1) + ". " + Describe(c.Lower[i]) + "  |  " + Describe(c.Upper[i]));

                // origem no furo de partida (centro de área), como na amostra do Pitágoras
                var start = res.SuggestedStart ?? new Point2(0, 0);
                var shifted = new TwoPlaneContour(c.Lower.Select(s => Shift(s, start)), c.Upper.Select(s => Shift(s, start)));

                var profile = PostProfile.Cut20Pitagoras();
                var path = WirePathBuilder.Build(shifted, profile.Cut);
                var job = new WireJob
                {
                    Title = Path.GetFileNameWithoutExtension(name) + "_WEDM.CUT01 - 1",
                    SourcePath = (string)doc.FullName,
                    MainPlaneHeight = res.LowerZ,
                    PartHeight = res.Height,
                    Operation = 2,
                };
                var program = Cut20Post.Generate(path, job, profile);
                var bytes = IsoWriter.ToBytes(program, profile);
                string outPath = Path.Combine(Path.GetTempPath(), Path.GetFileNameWithoutExtension(name) + "_autoedm.cut01.ISO");
                File.WriteAllBytes(outPath, bytes);
                Console.WriteLine();
                Console.WriteLine("Origem do programa (partida) na peça: " + start);
                Console.WriteLine("ISO gerado: " + outPath);

                var interpreted = IsoInterpreter.Interpret(IsoReader.Parse(profile.GetEncoding().GetString(bytes)));
                foreach (var w in interpreted.Warnings) Console.WriteLine("  interpretador: " + w);
                foreach (var p in IsoInterpreter.CheckArcs(interpreted)) Console.WriteLine("  arco: " + p);

                if (args.Length > 0 && File.Exists(args[0]))
                {
                    var enc = profile.GetEncoding();
                    var reference = IsoReader.Parse(enc.GetString(File.ReadAllBytes(args[0])));
                    var diffs = IsoComparer.Compare(reference, program);
                    Console.WriteLine();
                    Console.WriteLine(diffs.Count == 0
                        ? "IGUAL à referência (bloco a bloco, tolerância 0,0001 mm, sem comentários)."
                        : diffs.Count + " diferença(s) com a referência:\n  " + string.Join("\n  ", diffs.Take(40)));
                    return diffs.Count == 0 ? 0 : 3;
                }
                return 0;
            }
        }

        /// <summary>O botão "Programa CUT 20" sem gravar: resolve a peça de corte (peça ou montagem WEDM) e monta o ISO.</summary>
        static int PlanProgram(dynamic doc, string[] args)
        {
            // --passadas=N: o número de passadas do programa de referência (o Pitágoras escolhe por peça)
            string passArg = args.FirstOrDefault(a => a.StartsWith("--passadas="));
            WedmProgramResult r;
            if (passArg == null) r = WedmProgram.Plan((object)doc);
            else
            {
                int passes = int.Parse(passArg.Substring(11));
                string why;
                object part = WedmProgram.ResolveCutPart((object)doc, out why);
                if (part == null) { Console.WriteLine("RECUSADO: " + why); return 2; }
                string source;
                var profile = WedmProgram.LoadProfile(out source);
                while (profile.Cut.Passes.Count > passes) profile.Cut.Passes.RemoveAt(profile.Cut.Passes.Count - 1);
                r = WedmProgram.Generate(WedmContourExtractor.Extract(part), (string)((dynamic)part).Name, (string)((dynamic)part).FullName, profile, DateTime.Now);
                r.ProfileSource = source + ", " + passes + " passada(s)";
            }
            Console.WriteLine();
            if (!r.Ok) { Console.WriteLine("RECUSADO: " + r.Message); return 2; }
            Console.WriteLine("Peça de corte: " + r.PartName + "  (" + r.PartPath + ")");
            Console.WriteLine(r.Contour.Summary());
            Console.WriteLine("Seria gravado em: " + (r.IsoPath ?? "(peça não salva)"));
            Console.WriteLine("Perfil: " + r.ProfileSource);
            Console.WriteLine("Releitura: " + r.Check.Moves.Count + " movimento(s), " + r.Check.PassCount + " passada(s), " +
                              r.Check.StopCount + " M00, " + r.Check.Problems.Count + " problema(s).");
            string reference = args.FirstOrDefault(a => a.EndsWith(".ISO", StringComparison.OrdinalIgnoreCase) && File.Exists(a));
            if (reference != null)
            {
                var enc = PostProfile.Cut20Pitagoras().GetEncoding();
                var expected = IsoReader.Parse(enc.GetString(File.ReadAllBytes(reference)));
                var actual = IsoReader.Parse(r.IsoText);
                var diffs = IsoComparer.Compare(expected, actual);
                Console.WriteLine(diffs.Count == 0 ? "IGUAL à referência, bloco a bloco." : diffs.Count + " diferença(s) bloco a bloco (1ª: " + diffs[0] + ")");
                // figura a figura, casando pelo furo: a ordem do Pitágoras é escolhida à mão
                var byFigure = IsoComparer.CompareFigures(expected, actual);
                Console.WriteLine(byFigure.Count == 0 ? "IGUAL à referência, figura a figura." : byFigure.Count + " diferença(s) figura a figura:");
                foreach (var d in byFigure.Take(15)) Console.WriteLine("  " + d);
            }
            return 0;
        }

        /// <summary>Faces do 1º corpo: tipo da geometria e faixa exata (mm), para escolher a parede a cortar.</summary>
        static int ListFaces(dynamic doc)
        {
            dynamic faces = doc.Models.Item(1).Body.Faces[1];
            int n = faces.Count;
            for (int i = 1; i <= n; i++)
            {
                dynamic f = faces.Item(i);
                string type = ComDiagnostics.TypeNameOf((object)f.Geometry) ?? "?";
                double[] min, max;
                string box = AutoEDM.Selection.FaceGeometry.TryGetExactRangeMm((object)f, out min, out max)
                    ? string.Format(CultureInfo.InvariantCulture, "X {0:0.###}..{1:0.###}  Y {2:0.###}..{3:0.###}  Z {4:0.###}..{5:0.###}",
                        min[0], max[0], min[1], max[1], min[2], max[2])
                    : "sem faixa";
                Console.WriteLine("  face " + i + ": " + type + "  " + box);
            }
            return 0;
        }

        static Segment Shift(Segment s, Point2 o)
        {
            return new Segment { Kind = s.Kind, Start = s.Start - o, End = s.End - o, Center = s.Center - o };
        }

        static string Describe(Segment s)
        {
            return s.IsArc
                ? (s.Clockwise ? "G02" : "G03") + " " + s.Start + "→" + s.End + " R" + s.Radius.ToString("0.####") + " C" + s.Center
                : "G01 " + s.Start + "→" + s.End;
        }
    }
}
