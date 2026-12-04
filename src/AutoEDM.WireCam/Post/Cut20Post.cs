using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Toolpath;

namespace AutoEDM.WireCam.Post
{
    /// <summary>Uma figura do programa: o caminho do fio (com o furo de partida) e se é de dois planos (cônica).</summary>
    public sealed class WireFigure
    {
        public WirePath Path { get; set; }
        /// <summary>Dois planos (base e topo diferentes): blocos com ':' e G61/G60. Falso = corte reto, um plano só.</summary>
        public bool TwoPlane { get; set; }
        /// <summary>Perfil aberto: abre com <see cref="ProgramFormat.FigureTravelOpen"/>.</summary>
        public bool Open { get; set; }
    }

    /// <summary>
    /// Pós da CUT 20 no formato do Pitágoras: transforma as figuras num <see cref="IsoProgram"/>.
    /// Ordem de uma passada (amostras de 2026-11-26 a 2026-12-01):
    /// regime da entrada, G42/G41 H, reta e arco de entrada, [regime da passada], contorno, [M00 + regime + ponte],
    /// arco de saída, [código de saída da 1ª passada], G40, reta de volta ao furo.
    /// Coordenadas absolutas da peça: o G92 X0 Y0 do prólogo é a origem da peça e cada figura refaz o G92 no seu furo.
    /// </summary>
    public static class Cut20Post
    {
        /// <summary>Uma figura de dois planos (a forma da 1ª versão, amostra 15335.109).</summary>
        public static IsoProgram Generate(WirePath path, WireJob job, PostProfile profile)
        {
            return Generate(new[] { new WireFigure { Path = path, TwoPlane = true } }, job, profile);
        }

        public static IsoProgram Generate(IList<WireFigure> figures, WireJob job, PostProfile profile)
        {
            if (figures == null || figures.Count == 0) throw new ArgumentException("Nenhuma figura para o programa.");
            var fmt = profile.Program ?? new ProgramFormat();
            var program = new IsoProgram();
            int n = 0;
            Func<IsoBlock, IsoBlock> numbered = b => { b.Number = ++n; program.Lines.Add(b); return b; };

            char reg = string.IsNullOrEmpty(fmt.RegisterAddress) ? 'H' : fmt.RegisterAddress[0];
            for (int i = 0; i < fmt.Registers; i++)
                program.Lines.Add(new IsoRegisterLine { Address = reg, Index = i, Value = 0 });

            var first = figures[0].Path;
            var header = new List<string>(fmt.Header);
            if (figures.Any(f => f.TwoPlane)) header.AddRange(fmt.HeaderTaper ?? new List<string>());
            foreach (var h in header)
            {
                if (h.Contains("{SourcePath}") && string.IsNullOrEmpty(job.SourcePath))
                    continue;
                program.Lines.Add(new IsoCommentLine { Text = Fill(h, job, first, true, fmt, profile, 1) });
            }

            AddFixed(fmt.Prologue, program, numbered, job, first, true, fmt, profile, 1);

            for (int f = 0; f < figures.Count; f++)
            {
                var fig = figures[f];
                bool atOrigin = fig.Path.Start.Length < 1e-9;
                var opening = fig.Open && fmt.FigureTravelOpen != null && fmt.FigureTravelOpen.Count > 0 ? fmt.FigureTravelOpen
                            : atOrigin ? fmt.FigureAtOrigin : fmt.FigureTravel;
                AddFixed(opening, program, numbered, job, fig.Path, f == 0, fmt, profile, f + 1);
                if (fig.TwoPlane && !string.IsNullOrEmpty(fmt.TaperOn)) numbered(Parse(fmt.TaperOn));
                for (int p = 0; p < fig.Path.Passes.Count; p++)
                    AddPass(fig.Path.Passes[p], p == 0, fig.TwoPlane, fmt, numbered);
                if (fig.TwoPlane && !string.IsNullOrEmpty(fmt.TaperOff)) numbered(Parse(fmt.TaperOff));
            }

            AddFixed(fmt.Epilogue, program, numbered, job, first, true, fmt, profile, figures.Count);
            return program;
        }

        static void AddPass(WirePass pass, bool first, bool twoPlane, ProgramFormat fmt, Func<IsoBlock, IsoBlock> numbered)
        {
            var condition = new IsoWord('C', pass.Parameters.Condition);
            bool specialEntry = first && !string.IsNullOrEmpty(fmt.FirstPassEntry);

            var g = new IsoWord('G', pass.Side == Compensation.Left ? 41 : 42);
            numbered(specialEntry ? Parse(fmt.FirstPassEntry) : Words(condition));
            numbered(Words(g, new IsoWord('H', pass.LeadWithoutOffset ? 0 : pass.Parameters.Offset)));

            foreach (var mv in pass.LeadIn)
                numbered(Motion(mv, twoPlane));
            if (specialEntry)
                numbered(Words(condition));
            if (pass.LeadWithoutOffset)
                numbered(Words(g, new IsoWord('H', pass.Parameters.Offset))); // o offset entra só no perfil (15335.211 cut01)

            for (int i = 0; i < pass.Contour.Count; i++)
            {
                if (i == pass.BridgeStart)
                {
                    numbered(Parse(fmt.Stop));
                    numbered(Words(condition));
                }
                numbered(Motion(pass.Contour[i], twoPlane));
            }

            foreach (var mv in pass.LeadOut)
                numbered(Motion(mv, twoPlane));
            if (first && !string.IsNullOrEmpty(fmt.FirstPassExit))
                numbered(Parse(fmt.FirstPassExit));
            numbered(pass.LeadWithoutOffset ? Words(new IsoWord('G', 40), new IsoWord('H', 0)) : Words(new IsoWord('G', 40)));
            numbered(Motion(pass.Return, twoPlane));
        }

        static IsoBlock Motion(WireMove mv, bool twoPlane)
        {
            var b = new IsoBlock();
            AddMotion(b.Words, mv.Lower);
            if (twoPlane)
            {
                b.UpperWords = new List<IsoWord>();
                AddMotion(b.UpperWords, mv.Upper);
            }
            return b;
        }

        static void AddMotion(List<IsoWord> words, Segment s)
        {
            int g;
            switch (s.Kind)
            {
                case SegmentKind.Rapid: g = 0; break;
                case SegmentKind.Line: g = 1; break;
                case SegmentKind.ArcCw: g = 2; break;
                default: g = 3; break;
            }
            words.Add(new IsoWord('G', g));
            words.Add(new IsoWord('X', s.End.X));
            words.Add(new IsoWord('Y', s.End.Y));
            if (s.IsArc)
            {
                words.Add(new IsoWord('I', s.Center.X - s.Start.X));
                words.Add(new IsoWord('J', s.Center.Y - s.Start.Y));
            }
        }

        static void AddFixed(List<ProgramLine> lines, IsoProgram program, Func<IsoBlock, IsoBlock> numbered,
            WireJob job, WirePath path, bool firstFigure, ProgramFormat fmt, PostProfile profile, int figure)
        {
            if (lines == null) return;
            foreach (var l in lines)
            {
                if (l.Comment != null)
                    program.Lines.Add(new IsoCommentLine { Text = Fill(l.Comment, job, path, firstFigure, fmt, profile, figure) });
                else if (l.Block != null)
                    numbered(Parse(Fill(l.Block, job, path, firstFigure, fmt, profile, figure)));
            }
        }

        static IsoBlock Words(params IsoWord[] words)
        {
            var b = new IsoBlock();
            b.Words.AddRange(words);
            return b;
        }

        static IsoBlock Parse(string text)
        {
            return IsoReader.ParseBlockText(text);
        }

        /// <summary>Uma casa, sem "-0.0" (o centro calculado pode sair -1e-16).</summary>
        static string OneDecimal(double v)
        {
            double r = Math.Round(v, 1, MidpointRounding.AwayFromZero);
            if (r == 0) r = 0;
            return r.ToString("0.0", CultureInfo.InvariantCulture);
        }

        static string Fill(string template, WireJob job, WirePath path, bool firstFigure, ProgramFormat fmt, PostProfile profile, int figure)
        {
            var inv = CultureInfo.InvariantCulture;
            return template
                .Replace("{Title}", job.Title ?? "")
                .Replace("{SourcePath}", job.SourcePath ?? "")
                .Replace("{Created}", job.Created.ToString(fmt.DateFormat, inv))
                .Replace("{MainPlaneHeight}", job.MainPlaneHeight.ToString(fmt.HeightFormat, inv))
                .Replace("{PartHeight}", job.PartHeight.ToString(fmt.HeightFormat, inv))
                .Replace("{Operation}", job.Operation.ToString(fmt.OperationFormat, inv))
                .Replace("{StartX1}", OneDecimal(path.Start.X))
                .Replace("{StartY1}", OneDecimal(path.Start.Y))
                .Replace("{StartX}", IsoNumber.FormatDecimal(path.Start.X, profile.Decimals))
                .Replace("{StartY}", IsoNumber.FormatDecimal(path.Start.Y, profile.Decimals))
                .Replace("{G40}", firstFigure ? "G40 " : "")
                .Replace("{Figure}", figure.ToString(fmt.OperationFormat, inv));
        }
    }
}
