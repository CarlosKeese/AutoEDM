using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Um círculo (furo) de uma vista, em coordenadas da FOLHA (metros).</summary>
    public sealed class SheetCircle
    {
        public object Com;
        public double CX, CY, R;
    }

    public enum SheetDimKind { LineToLine, LineToCenter, Diameter }

    /// <summary>Lado da vista onde a cota fica; <see cref="Level"/> 0 = a fileira mais perto da peça.</summary>
    public enum SheetDimRow { Above, Below, Left, Right }

    /// <summary>Uma cota planejada: índices nas listas de linhas/círculos da vista, valor esperado em METROS.</summary>
    public sealed class SheetDimSpec
    {
        public SheetDimKind Kind;
        /// <summary>Linha de referência (aresta da borda) ou, em <see cref="SheetDimKind.Diameter"/>, o círculo.</summary>
        public int A;
        /// <summary>Linha alvo (<see cref="SheetDimKind.LineToLine"/>) ou círculo (<see cref="SheetDimKind.LineToCenter"/>).</summary>
        public int B;
        public double ExpectedM;
        /// <summary>Valor alternativo aceito (furo medido a partir da borda OPOSTA: L − x); 0 = nenhum.</summary>
        public double AlternateM;
        public SheetDimRow Row;
        public int Level;
        public int Count = 1;
        public string Name;
    }

    /// <summary>
    /// Plano das cotas de uma vista PLANA de chapa (planificada da dobra ou vista principal da chapa plana),
    /// pedido do Carlos em 2026-12-07 ("faltam furos, recortes, especificações"): regra pura, testável sem a
    /// Solid Edge. Tudo medido em linha de base a partir das bordas, como nos desenhos de corte:
    /// <list type="bullet">
    /// <item>ACIMA: posição de cada dobra vertical e de cada degrau vertical do contorno (recorte/entalhe),
    ///   a partir da borda ESQUERDA; o comprimento total por fora.</item>
    /// <item>DIREITA: dobras horizontais e degraus horizontais, a partir da borda de BAIXO.</item>
    /// <item>ESQUERDA: altura do centro de cada furo (valores distintos) a partir de baixo; a largura total por fora.</item>
    /// <item>ABAIXO: posição do centro de cada furo a partir da esquerda.</item>
    /// <item>Ø: uma cota por diâmetro, com "Nx " quando há N furos iguais.</item>
    /// </list>
    /// Coordenada repetida (dois furos na mesma linha, dobra e degrau no mesmo lugar) vira UMA cota. Degrau a menos
    /// de <see cref="ReliefMm"/> de uma dobra é alívio de dobra e não é cotado.
    /// </summary>
    public static class SheetDimPlan
    {
        public const int EdgeBend = 6;
        /// <summary>Coordenadas a menos disto (mm) são a mesma.</summary>
        public const double SameMm = 0.1;
        /// <summary>Degrau do contorno até esta distância (mm) de uma dobra = alívio de dobra.</summary>
        public const double ReliefMm = 3.0;
        /// <summary>Segmento de contorno mais curto que isto (mm) não define degrau.</summary>
        public const double MinStepMm = 0.5;

        public sealed class Plan
        {
            public List<SheetDimSpec> Dims { get; } = new List<SheetDimSpec>();
            public int Rows(SheetDimRow r) => Dims.Where(d => d.Row == r && d.Kind != SheetDimKind.Diameter)
                                                  .Select(d => d.Level + 1).DefaultIfEmpty(0).Max();
            /// <summary>Linhas/círculos inclinados ou curvos que a regra não cota (o resumo avisa).</summary>
            public int Skipped;
        }

        /// <param name="lines">Linhas da vista (contorno e, na planificada, as de dobra com EdgeType 6).</param>
        /// <param name="circles">Círculos completos da vista (furos).</param>
        /// <param name="scale">Escala da vista: divide as distâncias da folha para chegar no tamanho real.</param>
        public static Plan Flat(IList<SheetLine> lines, IList<SheetCircle> circles, double scale)
        {
            var plan = new Plan();
            if (lines == null || lines.Count == 0) return plan;
            circles = circles ?? new List<SheetCircle>();
            double tol = SameMm / 1000 * scale;
            double x0 = lines.Min(l => Math.Min(l.X1, l.X2)), x1 = lines.Max(l => Math.Max(l.X1, l.X2));
            double y0 = lines.Min(l => Math.Min(l.Y1, l.Y2)), y1 = lines.Max(l => Math.Max(l.Y1, l.Y2));
            double L = (x1 - x0) / scale, Wd = (y1 - y0) / scale;

            int Edge(Func<SheetLine, bool> on) => Enumerable.Range(0, lines.Count)
                .Where(i => lines[i].EdgeType != EdgeBend && on(lines[i]))
                .OrderByDescending(i => lines[i].Length).DefaultIfEmpty(-1).First();
            int left = Edge(l => l.Vertical && Math.Abs(l.MX - x0) < tol);
            int right = Edge(l => l.Vertical && Math.Abs(l.MX - x1) < tol);
            int bottom = Edge(l => l.Horizontal && Math.Abs(l.MY - y0) < tol);
            int top = Edge(l => l.Horizontal && Math.Abs(l.MY - y1) < tol);

            var bendX = new List<double>(); var bendY = new List<double>();
            for (int i = 0; i < lines.Count; i++)
            {
                SheetLine l = lines[i];
                if (l.EdgeType == EdgeBend) { if (l.Vertical) bendX.Add(l.MX); else if (l.Horizontal) bendY.Add(l.MY); }
                else if (!l.Vertical && !l.Horizontal) plan.Skipped++;
            }

            // ACIMA / DIREITA: dobras e degraus do contorno, em linha de base a partir da esquerda / de baixo
            if (left >= 0)
            {
                var xs = Steps(lines, true, x0, x1, bendX, tol, scale);
                int k = 0;
                foreach (var s in xs)
                    plan.Dims.Add(new SheetDimSpec
                    {
                        Kind = SheetDimKind.LineToLine, A = left, B = s.Index, ExpectedM = (s.Pos - x0) / scale,
                        Row = SheetDimRow.Above, Level = k++, Name = (s.Bend ? "dobra a " : "recorte a ") + Mm((s.Pos - x0) / scale),
                    });
                if (right >= 0)
                    plan.Dims.Add(new SheetDimSpec { Kind = SheetDimKind.LineToLine, A = left, B = right, ExpectedM = L, Row = SheetDimRow.Above, Level = k, Name = "comprimento" });
            }
            if (bottom >= 0)
            {
                var ys = Steps(lines, false, y0, y1, bendY, tol, scale);
                int k = 0;
                foreach (var s in ys)
                    plan.Dims.Add(new SheetDimSpec
                    {
                        Kind = SheetDimKind.LineToLine, A = bottom, B = s.Index, ExpectedM = (s.Pos - y0) / scale,
                        Row = SheetDimRow.Right, Level = k++, Name = (s.Bend ? "dobra a " : "recorte a ") + Mm((s.Pos - y0) / scale),
                    });
            }

            // FUROS: posição do centro (valores distintos) e um Ø por diâmetro
            var holes = Enumerable.Range(0, circles.Count).ToList();
            if (left >= 0)
            {
                int k = 0;
                foreach (int c in Distinct(holes, i => circles[i].CX, tol))
                {
                    double x = (circles[c].CX - x0) / scale;
                    plan.Dims.Add(new SheetDimSpec
                    {
                        Kind = SheetDimKind.LineToCenter, A = left, B = c, ExpectedM = x, AlternateM = L - x,
                        Row = SheetDimRow.Below, Level = k++, Name = "furo a " + Mm(x) + " da esquerda",
                    });
                }
            }
            int levelLeft = 0;
            if (bottom >= 0)
                foreach (int c in Distinct(holes, i => circles[i].CY, tol))
                {
                    double y = (circles[c].CY - y0) / scale;
                    plan.Dims.Add(new SheetDimSpec
                    {
                        Kind = SheetDimKind.LineToCenter, A = bottom, B = c, ExpectedM = y, AlternateM = Wd - y,
                        Row = SheetDimRow.Left, Level = levelLeft++, Name = "furo a " + Mm(y) + " de baixo",
                    });
                }
            if (bottom >= 0 && top >= 0)
                plan.Dims.Add(new SheetDimSpec { Kind = SheetDimKind.LineToLine, A = bottom, B = top, ExpectedM = Wd, Row = SheetDimRow.Left, Level = levelLeft, Name = "largura" });

            foreach (var g in holes.GroupBy(i => Math.Round(2 * circles[i].R / scale * 1000, 1)).OrderBy(g => g.Key))
            {
                int rep = g.OrderBy(i => circles[i].CY).ThenBy(i => circles[i].CX).First();   // o mais baixo e à esquerda
                plan.Dims.Add(new SheetDimSpec
                {
                    Kind = SheetDimKind.Diameter, A = rep, ExpectedM = 2 * circles[rep].R / scale, Count = g.Count(),
                    Name = (g.Count() > 1 ? g.Count() + "x " : "") + "Ø" + Mm(2 * circles[rep].R / scale),
                });
            }
            return plan;
        }

        private struct Step { public int Index; public double Pos; public bool Bend; }

        /// <summary>
        /// Posições distintas das linhas de dobra e dos degraus do contorno numa direção (vertical = X), em
        /// ordem crescente, sem as bordas, sem alívios de dobra e sem segmentos minúsculos. Dobra vence
        /// degrau na mesma posição (a cota diz "dobra").
        /// </summary>
        private static List<Step> Steps(IList<SheetLine> lines, bool vertical, double lo, double hi,
                                        List<double> bends, double tol, double scale)
        {
            double relief = ReliefMm / 1000 * scale, minLen = MinStepMm / 1000 * scale;
            var all = new List<Step>();
            for (int i = 0; i < lines.Count; i++)
            {
                SheetLine l = lines[i];
                if (vertical ? !l.Vertical : !l.Horizontal) continue;
                double p = vertical ? l.MX : l.MY;
                if (p - lo < tol || hi - p < tol) continue;
                bool bend = l.EdgeType == EdgeBend;
                if (!bend)
                {
                    if (l.Length < minLen) continue;
                    if (bends.Any(b => Math.Abs(b - p) <= relief)) continue;
                }
                all.Add(new Step { Index = i, Pos = p, Bend = bend });
            }
            var result = new List<Step>();
            foreach (Step s in all.OrderBy(s => s.Pos).ThenByDescending(s => s.Bend).ThenByDescending(s => lines[s.Index].Length))
                if (result.Count == 0 || s.Pos - result[result.Count - 1].Pos >= tol) result.Add(s);
            return result;
        }

        private static IEnumerable<int> Distinct(IEnumerable<int> items, Func<int, double> key, double tol)
        {
            double last = double.NegativeInfinity;
            foreach (int i in items.OrderBy(key))
            {
                double v = key(i);
                if (v - last < tol) continue;
                last = v;
                yield return i;
            }
        }

        internal static string Mm(double meters) => (meters * 1000).ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
    }
}
