using System;
using System.Collections.Generic;
using System.Linq;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>
    /// Transforma o ISO em movimentos do fio (base e topo), para simular e para conferir o pós.
    /// Só o que a amostra da CUT 20 mostrou é interpretado; o resto vira aviso em <see cref="IsoPath.Warnings"/>.
    ///
    /// Hipóteses (docs/PLANO_WEDM_CAM.md, seção 2), até o manual ou mais amostras confirmarem:
    /// - G92 X Y fixa o ponto de partida nos DOIS planos; U/V do G92 não são interpretados (avisa se não forem zero).
    /// - Bloco de movimento sem ':' move os dois planos juntos (corte reto, 2 eixos).
    /// - I/J são incrementais ao início do arco (confirmado na amostra: todos os raios fecham).
    /// </summary>
    public static class IsoInterpreter
    {
        static readonly HashSet<int> KnownG = new HashSet<int> { 0, 1, 2, 3, 21, 40, 41, 42, 60, 61, 90, 92 };
        static readonly HashSet<int> KnownM = new HashSet<int> { 0, 2, 30, 50, 60 }; // M50 corta o fio, M60 passa (hipótese)

        public static IsoPath Interpret(IsoProgram program)
        {
            var path = new IsoPath();
            var lower = new PlaneState();
            var upper = new PlaneState();
            var comp = Compensation.None;
            int offset = -1, condition = -1;
            bool stopPending = false;

            foreach (var block in program.Blocks)
            {
                if (path.Ended)
                {
                    path.Warnings.Add("Linha " + block.SourceLine + ": bloco depois do fim do programa.");
                    continue;
                }

                // códigos não ligados a movimento, no plano principal
                foreach (var w in block.Words)
                {
                    switch (w.Address)
                    {
                        case 'G':
                            int g = (int)w.Value;
                            if (!KnownG.Contains(g))
                                path.Warnings.Add("Linha " + block.SourceLine + ": G" + g + " não interpretado.");
                            if (g == 40) { comp = Compensation.None; offset = -1; }
                            else if (g == 41) comp = Compensation.Left;
                            else if (g == 42) comp = Compensation.Right;
                            else if (g == 91) path.Warnings.Add("Linha " + block.SourceLine + ": G91 (incremental) não suportado.");
                            break;
                        case 'M':
                            int m = (int)w.Value;
                            if (!KnownM.Contains(m))
                                path.Warnings.Add("Linha " + block.SourceLine + ": M" + m + " não interpretado.");
                            if (m == 0) stopPending = true;
                            if (m == 2 || m == 30) path.Ended = true;
                            break;
                        case 'H':
                            offset = (int)w.Value;
                            break;
                        case 'C':
                            condition = (int)w.Value;
                            break;
                    }
                }

                if (block.Has('G', 92))
                {
                    var x = block.Find('X'); var y = block.Find('Y');
                    var p = new Point2(x.Address == 'X' ? x.Value : lower.Pos.X, y.Address == 'Y' ? y.Value : lower.Pos.Y);
                    lower.Pos = p;
                    upper.Pos = p;
                    foreach (var uv in block.Words.Where(u => (u.Address == 'U' || u.Address == 'V') && u.Value != 0))
                        path.Warnings.Add("Linha " + block.SourceLine + ": G92 com " + uv + " não interpretado.");
                    continue;
                }

                var lowerSeg = lower.Apply(block.Words, block.SourceLine, path.Warnings);
                Segment upperSeg;
                if (block.HasUpper)
                    upperSeg = upper.Apply(block.UpperWords, block.SourceLine, path.Warnings);
                else
                    upperSeg = lowerSeg == null ? null : upper.Follow(lowerSeg);

                if (lowerSeg == null && upperSeg == null)
                    continue;
                if (lowerSeg == null || upperSeg == null)
                {
                    path.Warnings.Add("Linha " + block.SourceLine + ": movimento em um plano só.");
                    if (lowerSeg == null) lowerSeg = Stay(lower.Pos);
                    if (upperSeg == null) upperSeg = Stay(upper.Pos);
                }

                path.Moves.Add(new IsoMove
                {
                    SourceLine = block.SourceLine,
                    BlockNumber = block.Number,
                    Lower = lowerSeg,
                    Upper = upperSeg,
                    Compensation = comp,
                    OffsetRegister = comp == Compensation.None ? -1 : offset,
                    Condition = condition,
                    StopBefore = stopPending,
                });
                stopPending = false;
            }
            return path;
        }

        /// <summary>
        /// Arcos cujo raio no fim difere do raio no início além de <paramref name="tolerance"/> (mm).
        /// É o defeito típico de um pós errado (I/J trocados, sentido trocado, arredondamento).
        /// </summary>
        public static List<string> CheckArcs(IsoPath path, double tolerance = 0.001)
        {
            var problems = new List<string>();
            foreach (var mv in path.Moves)
            {
                Check(mv.Lower, "base", mv, tolerance, problems);
                Check(mv.Upper, "topo", mv, tolerance, problems);
            }
            return problems;
        }

        static void Check(Segment s, string plane, IsoMove mv, double tol, List<string> problems)
        {
            if (!s.IsArc) return;
            double r0 = s.Start.DistanceTo(s.Center), r1 = s.End.DistanceTo(s.Center);
            if (Math.Abs(r0 - r1) > tol)
                problems.Add("Linha " + mv.SourceLine + " (" + plane + "): raio " + r0.ToString("0.####") +
                             " no início e " + r1.ToString("0.####") + " no fim.");
        }

        static Segment Stay(Point2 p)
        {
            return new Segment { Kind = SegmentKind.Line, Start = p, End = p, Center = p };
        }

        sealed class PlaneState
        {
            public Point2 Pos;
            int motion = -1; // G00..G03 modal

            public Segment Apply(List<IsoWord> words, int line, List<string> warnings)
            {
                bool hasCoord = false;
                double x = Pos.X, y = Pos.Y;
                double? i = null, j = null;
                foreach (var w in words)
                {
                    switch (w.Address)
                    {
                        case 'G':
                            int g = (int)w.Value;
                            if (g >= 0 && g <= 3) motion = g;
                            break;
                        case 'X': x = w.Value; hasCoord = true; break;
                        case 'Y': y = w.Value; hasCoord = true; break;
                        case 'I': i = w.Value; break;
                        case 'J': j = w.Value; break;
                    }
                }
                if (!hasCoord)
                    return null;
                if (motion < 0)
                {
                    warnings.Add("Linha " + line + ": coordenada sem G00/G01/G02/G03 em vigor.");
                    motion = 1;
                }

                var start = Pos;
                var end = new Point2(x, y);
                var seg = new Segment { Start = start, End = end, Center = start };
                switch (motion)
                {
                    case 0: seg.Kind = SegmentKind.Rapid; break;
                    case 1: seg.Kind = SegmentKind.Line; break;
                    default:
                        seg.Kind = motion == 2 ? SegmentKind.ArcCw : SegmentKind.ArcCcw;
                        if (!i.HasValue && !j.HasValue)
                            warnings.Add("Linha " + line + ": arco sem I/J.");
                        seg.Center = new Point2(start.X + (i ?? 0), start.Y + (j ?? 0));
                        break;
                }
                Pos = end;
                return seg;
            }

            /// <summary>Corte reto: o topo repete o trecho da base.</summary>
            public Segment Follow(Segment lower)
            {
                Pos = lower.End;
                return new Segment { Kind = lower.Kind, Start = lower.Start, End = lower.End, Center = lower.Center };
            }
        }
    }
}
