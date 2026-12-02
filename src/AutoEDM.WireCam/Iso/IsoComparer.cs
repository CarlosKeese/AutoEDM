using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoEDM.WireCam.Iso
{
    /// <summary>
    /// Compara dois programas (o nosso contra o do Pitágoras) bloco a bloco, com tolerância nos números.
    /// Comentários e linhas vazias ficam de fora por padrão: o cabeçalho traz data, nome e caminho, que
    /// sempre diferem e não mudam o corte.
    /// </summary>
    public static class IsoComparer
    {
        public static List<string> Compare(IsoProgram expected, IsoProgram actual, double tolerance = 0.0001, bool ignoreComments = true)
        {
            var a = Relevant(expected, ignoreComments);
            var b = Relevant(actual, ignoreComments);
            var diffs = new List<string>();
            int n = Math.Min(a.Count, b.Count);
            for (int k = 0; k < n; k++)
            {
                string d = CompareLine(a[k], b[k], tolerance, ignoreComments);
                if (d != null)
                    diffs.Add("Esperado linha " + a[k].SourceLine + ", obtido linha " + b[k].SourceLine + ": " + d);
            }
            if (a.Count != b.Count)
                diffs.Add("Esperado " + a.Count + " linhas relevantes, obtido " + b.Count + ".");
            return diffs;
        }

        static List<IsoLine> Relevant(IsoProgram p, bool ignoreComments)
        {
            return p.Lines.Where(l => !(l is IsoBlankLine) && !(ignoreComments && l is IsoCommentLine)).ToList();
        }

        static string CompareLine(IsoLine x, IsoLine y, double tol, bool ignoreComments)
        {
            if (x.GetType() != y.GetType())
                return "tipo de linha diferente (" + x.GetType().Name + " x " + y.GetType().Name + ")";

            var rx = x as IsoRegisterLine;
            if (rx != null)
            {
                var ry = (IsoRegisterLine)y;
                if (rx.Address != ry.Address || rx.Index != ry.Index || Math.Abs(rx.Value - ry.Value) > tol)
                    return "registrador " + rx.Address + rx.Index + "=" + rx.Value + " x " + ry.Address + ry.Index + "=" + ry.Value;
                return null;
            }

            var cx = x as IsoCommentLine;
            if (cx != null)
                return cx.Text == ((IsoCommentLine)y).Text ? null : "comentário diferente";

            var bx = (IsoBlock)x;
            var by = (IsoBlock)y;
            if (bx.Number != by.Number)
                return "número do bloco N" + bx.Number + " x N" + by.Number;
            string d = CompareWords(bx.Words, by.Words, tol, "base");
            if (d != null) return d;
            if (bx.HasUpper != by.HasUpper)
                return bx.HasUpper ? "falta o plano de cima" : "plano de cima a mais";
            if (bx.HasUpper)
            {
                d = CompareWords(bx.UpperWords, by.UpperWords, tol, "topo");
                if (d != null) return d;
            }
            if (!ignoreComments && bx.Comment != by.Comment)
                return "comentário do bloco diferente";
            return null;
        }

        static string CompareWords(List<IsoWord> x, List<IsoWord> y, double tol, string plane)
        {
            if (x.Count != y.Count)
                return plane + ": " + Join(x) + " x " + Join(y);
            for (int i = 0; i < x.Count; i++)
                if (x[i].Address != y[i].Address || Math.Abs(x[i].Value - y[i].Value) > tol)
                    return plane + ": " + x[i] + " x " + y[i];
            return null;
        }

        /// <summary>
        /// Compara FIGURA a FIGURA, casando pelo furo de partida (o G92 X Y de cada figura): para programas de várias figuras
        /// em que a ordem foi escolhida à mão no Pitágoras (amostra 15335.203). Uma figura vai do G92 do furo até o M50
        /// seguinte (ou o fim); ignora números de bloco e comentários. Figura sem par vira uma diferença.
        /// </summary>
        public static List<string> CompareFigures(IsoProgram expected, IsoProgram actual, double tolerance = 0.0001)
        {
            var a = Figures(expected);
            var b = Figures(actual);
            var diffs = new List<string>();
            var free = new List<KeyValuePair<double[], List<IsoBlock>>>(b);
            foreach (var fa in a)
            {
                var match = free.FirstOrDefault(fb => Math.Abs(fb.Key[0] - fa.Key[0]) <= tolerance && Math.Abs(fb.Key[1] - fa.Key[1]) <= tolerance);
                string where = "figura do furo X" + fa.Key[0] + " Y" + fa.Key[1];
                if (match.Value == null) { diffs.Add(where + ": não existe no obtido."); continue; }
                free.Remove(match);
                int n = Math.Min(fa.Value.Count, match.Value.Count);
                for (int k = 0; k < n; k++)
                {
                    string d = CompareWords(fa.Value[k].Words, match.Value[k].Words, tolerance, "base");
                    if (d == null && (fa.Value[k].HasUpper || match.Value[k].HasUpper))
                        d = fa.Value[k].HasUpper != match.Value[k].HasUpper ? "plano de cima só num dos dois"
                            : CompareWords(fa.Value[k].UpperWords, match.Value[k].UpperWords, tolerance, "topo");
                    if (d != null) { diffs.Add(where + ", bloco " + (k + 1) + " (linha " + fa.Value[k].SourceLine + "): " + d); break; }
                }
                if (fa.Value.Count != match.Value.Count)
                    diffs.Add(where + ": " + fa.Value.Count + " blocos esperados, " + match.Value.Count + " obtidos.");
            }
            foreach (var fb in free)
                diffs.Add("figura do furo X" + fb.Key[0] + " Y" + fb.Key[1] + ": a mais no obtido.");
            return diffs;
        }

        static List<KeyValuePair<double[], List<IsoBlock>>> Figures(IsoProgram p)
        {
            var result = new List<KeyValuePair<double[], List<IsoBlock>>>();
            List<IsoBlock> current = null;
            foreach (var blk in p.Blocks)
            {
                if (blk.Has('M', 50)) { current = null; continue; }
                if (blk.Has('G', 92) && blk.Find('X').Address == 'X' && current == null)
                {
                    current = new List<IsoBlock>();
                    result.Add(new KeyValuePair<double[], List<IsoBlock>>(new[] { blk.Find('X').Value, blk.Find('Y').Value }, current));
                    continue;
                }
                if (current != null && (blk.Words.Count > 0 || blk.HasUpper)) current.Add(blk);
            }
            return result;
        }

        static string Join(List<IsoWord> words)
        {
            return string.Join(" ", words.Select(w => w.ToString()));
        }
    }
}
