using System;
using System.Collections.Generic;
using System.Globalization;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Toolpath;

namespace AutoEDM.WireCam.Post
{
    /// <summary>
    /// Pós da CUT 20 no formato do Pitágoras: transforma o <see cref="WirePath"/> num <see cref="IsoProgram"/>.
    /// Ordem de uma passada (amostra de 2026-12-01):
    /// regime da entrada, G42 H, reta e arco de entrada, [regime da passada], contorno, [M00 + regime + ponte],
    /// arco de saída, [código de saída da 1ª passada], G40, reta de volta ao furo.
    /// </summary>
    public static class Cut20Post
    {
        public static IsoProgram Generate(WirePath path, WireJob job, PostProfile profile)
        {
            var fmt = profile.Program ?? new ProgramFormat();
            var program = new IsoProgram();
            int n = 0;
            Func<IsoBlock, IsoBlock> numbered = b => { b.Number = ++n; program.Lines.Add(b); return b; };

            char reg = string.IsNullOrEmpty(fmt.RegisterAddress) ? 'H' : fmt.RegisterAddress[0];
            for (int i = 0; i < fmt.Registers; i++)
                program.Lines.Add(new IsoRegisterLine { Address = reg, Index = i, Value = 0 });

            foreach (var h in fmt.Header)
            {
                if (h.Contains("{SourcePath}") && string.IsNullOrEmpty(job.SourcePath))
                    continue;
                program.Lines.Add(new IsoCommentLine { Text = Fill(h, job, path, fmt, profile) });
            }

            AddFixed(fmt.Prologue, program, numbered, job, path, fmt, profile);

            for (int p = 0; p < path.Passes.Count; p++)
                AddPass(path.Passes[p], p == 0, fmt, numbered, profile);

            AddFixed(fmt.Epilogue, program, numbered, job, path, fmt, profile);
            return program;
        }

        static void AddPass(WirePass pass, bool first, ProgramFormat fmt, Func<IsoBlock, IsoBlock> numbered, PostProfile profile)
        {
            var condition = new IsoWord('C', pass.Parameters.Condition);
            bool specialEntry = first && !string.IsNullOrEmpty(fmt.FirstPassEntry);

            numbered(specialEntry ? Parse(fmt.FirstPassEntry) : Words(condition));
            numbered(Words(new IsoWord('G', pass.Side == Compensation.Left ? 41 : 42), new IsoWord('H', pass.Parameters.Offset)));

            foreach (var mv in pass.LeadIn)
                numbered(Motion(mv));
            if (specialEntry)
                numbered(Words(condition));

            for (int i = 0; i < pass.Contour.Count; i++)
            {
                if (i == pass.BridgeStart)
                {
                    numbered(Parse(fmt.Stop));
                    numbered(Words(condition));
                }
                numbered(Motion(pass.Contour[i]));
            }

            foreach (var mv in pass.LeadOut)
                numbered(Motion(mv));
            if (first && !string.IsNullOrEmpty(fmt.FirstPassExit))
                numbered(Parse(fmt.FirstPassExit));
            numbered(Words(new IsoWord('G', 40)));
            numbered(Motion(pass.Return));
        }

        static IsoBlock Motion(WireMove mv)
        {
            var b = new IsoBlock();
            AddMotion(b.Words, mv.Lower);
            b.UpperWords = new List<IsoWord>();
            AddMotion(b.UpperWords, mv.Upper);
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
            WireJob job, WirePath path, ProgramFormat fmt, PostProfile profile)
        {
            if (lines == null) return;
            foreach (var l in lines)
            {
                if (l.Comment != null)
                    program.Lines.Add(new IsoCommentLine { Text = Fill(l.Comment, job, path, fmt, profile) });
                else if (l.Block != null)
                    numbered(Parse(Fill(l.Block, job, path, fmt, profile)));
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

        static string Fill(string template, WireJob job, WirePath path, ProgramFormat fmt, PostProfile profile)
        {
            var inv = CultureInfo.InvariantCulture;
            return template
                .Replace("{Title}", job.Title ?? "")
                .Replace("{SourcePath}", job.SourcePath ?? "")
                .Replace("{Created}", job.Created.ToString(fmt.DateFormat, inv))
                .Replace("{MainPlaneHeight}", job.MainPlaneHeight.ToString(fmt.HeightFormat, inv))
                .Replace("{PartHeight}", job.PartHeight.ToString(fmt.HeightFormat, inv))
                .Replace("{Operation}", job.Operation.ToString(fmt.OperationFormat, inv))
                .Replace("{StartX}", IsoNumber.FormatDecimal(path.Start.X, profile.Decimals))
                .Replace("{StartY}", IsoNumber.FormatDecimal(path.Start.Y, profile.Decimals));
        }
    }
}
