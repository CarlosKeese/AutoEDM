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
    /// Uso: WireCamProbe [referencia.ISO]
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Log.OnMessage += (level, msg) => Console.WriteLine("[" + level + "] " + msg);

            using (var connector = new SolidEdgeConnector())
            {
                dynamic app = connector.Connect(startIfNotRunning: false, makeVisible: false);
                if (app == null) { Console.WriteLine("Nenhuma Solid Edge aberta."); return 1; }
                dynamic doc = app.ActiveDocument;
                string name = (string)doc.Name;
                Console.WriteLine("Peça ativa: " + name);
                if (Array.IndexOf(args, "--faces") >= 0) return ListFaces(doc);

                // --virada  --principal=Z (peça)  --altura=H (mm acima do principal)
                var setup = new WedmSetup { UpsideDown = Array.IndexOf(args, "--virada") >= 0 };
                foreach (string a in args)
                {
                    if (a.StartsWith("--principal=")) setup.MainPlaneZ = double.Parse(a.Substring(12), CultureInfo.InvariantCulture);
                    if (a.StartsWith("--altura=")) setup.UpperHeight = double.Parse(a.Substring(9), CultureInfo.InvariantCulture);
                }
                WedmContourResult res = WedmContourExtractor.Extract((object)doc, null, setup);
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
                    MainPlaneHeight = 0,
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
