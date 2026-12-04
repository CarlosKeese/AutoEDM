using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AutoEDM.WireCam.Fitting;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.Wedm
{
    /// <summary>Uma figura do programa: o contorno nos dois planos e o furo de partida.</summary>
    public sealed class WedmFigure
    {
        public TwoPlaneContour Contour { get; set; }
        /// <summary>Furo de partida (coordenadas da peça).</summary>
        public Point2 Start { get; set; }
        /// <summary>
        /// Macho: o furo fica FORA da figura e o fio corta por fora. Anti-horário com G42, a convenção do Pitágoras no corte
        /// externo da 15335.211 (perfil aberto); macho FECHADO ainda sem amostra.
        /// </summary>
        public bool Punch { get; set; }
        /// <summary>Perfil aberto (corte a partir da borda da chapa): entra e sai além das pontas, sem furo nem ponte.</summary>
        public bool Open { get; set; }
        /// <summary>O furo veio de um círculo desenhado na peça de corte (senão é o centro de área da figura).</summary>
        public bool StartFromCircle { get; set; }
        public TwoPlaneReport Report { get; set; }
        /// <summary>Sempre à direita (G42), como em todas as amostras com material a manter: o sentido decide o lado.</summary>
        public Compensation Side { get { return Compensation.Right; } }
    }

    /// <summary>Figuras de dois planos tiradas das curvas de perfil da peça de corte, prontas para o gerador de caminho.</summary>
    public sealed class WedmContourResult
    {
        public bool Ok { get; set; }
        /// <summary>Por que não saiu, em português, com o lugar do problema.</summary>
        public string Message { get; set; }

        /// <summary>As figuras na ordem de corte (vizinho mais próximo a partir da origem da peça).</summary>
        public List<WedmFigure> Figures { get; } = new List<WedmFigure>();

        /// <summary>
        /// Z do plano principal (base) e do plano de cima (mm). A peça de corte é modelada já montada como vai na máquina
        /// (Carlos, 02/12: "sempre vou criar uma nova peça com a peça montada corretamente"), então as extremidades da
        /// parede SÃO os planos: nada de virar a peça nem prolongar a parede aqui.
        /// </summary>
        public double LowerZ { get; set; }
        public double UpperZ { get; set; }
        public double Height { get { return UpperZ - LowerZ; } }
        /// <summary>Base e topo diferentes: programa de dois planos (cônico). Um nível só = corte reto (2D).</summary>
        public bool TwoPlane { get { return Height > 1e-9; } }

        /// <summary>Atalhos para a 1ª figura (o caso de uma figura só).</summary>
        public TwoPlaneContour Contour { get { return Figures.Count > 0 ? Figures[0].Contour : null; } }
        public Point2? SuggestedStart { get { return Figures.Count > 0 ? Figures[0].Start : (Point2?)null; } }
        public TwoPlaneReport Report { get { return Figures.Count > 0 ? Figures[0].Report : null; } }

        public List<string> Warnings { get; } = new List<string>();

        public string Summary()
        {
            if (!Ok) return Message;
            var inv = CultureInfo.InvariantCulture;
            int punches = Figures.Count(f => f.Punch);
            string s = TwoPlane
                ? string.Format(inv, "Plano principal Z {0:0.###}, plano de cima Z {1:0.###} (altura {2:0.###} mm)", LowerZ, UpperZ, Height)
                : string.Format(inv, "Corte reto (2D) em Z {0:0.###}", LowerZ);
            int open = Figures.Count(f => f.Open);
            var kinds = new List<string>();
            if (punches > 0) kinds.Add($"{punches} macho(s)");
            if (open > 0) kinds.Add($"{open} perfil(is) aberto(s)");
            s += string.Format(inv, "; {0} figura(s){1}, {2} elemento(s) por plano", Figures.Count,
                kinds.Count == 0 ? "" : " (" + string.Join(", ", kinds) + ")", Figures.Sum(f => f.Contour.Count));
            int fitted = Figures.Sum(f => f.Report.Fit.Curves);
            if (fitted > 0)
                s += string.Format(inv, "; {0} curva(s) livre(s) ajustada(s), desvio máx. {1:0.####} mm",
                    fitted, Figures.Max(f => f.Report.Fit.MaxDeviation));
            if (Figures.Count == 1) s += "; partida em " + Figures[0].Start + (Figures[0].StartFromCircle ? " (círculo)" : " (centro da figura)");
            return s + ".";
        }
    }

    /// <summary>
    /// F3/F6 do CAM de fio (docs/PLANO_WEDM_CAM.md): das curvas de perfil da peça de corte (as que o botão 17 exporta em
    /// IGES, ou as extremidades das superfícies/faces) às figuras de dois planos. O nível de Z MÍNIMO é o plano principal
    /// e o de Z MÁXIMO o de cima; os do meio são ignorados com aviso. Um nível só = corte reto (2D). Lógica pura, sem COM.
    ///
    /// Furo de partida (Carlos, 2026-12-02): um CÍRCULO pequeno (até <see cref="MaxStartHoleDiameter"/>) desenhado na base
    /// da peça de corte, que não contém nada. Dentro de uma figura = matriz (G42, horário, como nas amostras); fora de
    /// todas = macho da figura mais próxima (G41, horário: hipótese, ainda sem amostra de punção). Figura sem círculo
    /// parte do centro de área, se ele cair dentro dela (furos das amostras 15335.201/203).
    /// </summary>
    public static class WedmContours
    {
        /// <summary>Maior diâmetro de um círculo que conta como furo de partida (mm).</summary>
        public const double MaxStartHoleDiameter = 3.0;

        public static WedmContourResult Build(IEnumerable<WireCurve> curves, TwoPlaneOptions options = null)
        {
            var res = new WedmContourResult();
            var opt = options ?? new TwoPlaneOptions();

            List<WedmLevel> levels = WedmLevels.Group(curves, out List<WireCurve> notHorizontal);
            foreach (var c in notHorizontal)
                res.Warnings.Add($"Curva '{c.Source}' fora de plano horizontal: ignorada.");
            if (levels.Count == 0)
                return Fail(res, "Nenhuma curva de perfil em plano horizontal. Crie as curvas (botão \"Curvas das superfícies\") antes.");

            WedmLevel lowLevel = levels[0], highLevel = levels[levels.Count - 1];
            if (levels.Count > 2)
                res.Warnings.Add($"{levels.Count - 2} nível(is) intermediário(s) ignorado(s) (Z " +
                                 string.Join(", ", levels.Skip(1).Take(levels.Count - 2).Select(l => l.Label)) + ").");
            res.LowerZ = lowLevel.Z;
            res.UpperZ = highLevel.Z;

            List<Contour> baseFigures, topFigures, starts, topStarts, baseOpen, topOpen;
            try
            {
                Split(Chains(lowLevel, opt.JoinTolerance, out baseOpen), out baseFigures, out starts);
                if (levels.Count == 1) { topFigures = baseFigures; topOpen = baseOpen; }
                else Split(Chains(highLevel, opt.JoinTolerance, out topOpen), out topFigures, out topStarts);
            }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            if (baseOpen.Count != topOpen.Count)
                return Fail(res, $"A base (Z = {lowLevel.Label}) tem {baseOpen.Count} perfil(is) aberto(s) e o topo (Z = {highLevel.Label}) {topOpen.Count}.");
            if (baseFigures.Count != topFigures.Count)
                return Fail(res, $"A base (Z = {lowLevel.Label}) tem {baseFigures.Count} figura(s) e o topo (Z = {highLevel.Label}) " +
                                 $"{topFigures.Count}. Cada figura precisa estar nos dois níveis.");

            // casa cada figura da base com a do topo de centro mais perto
            var freeTop = new List<Contour>(topFigures);
            var pairs = new List<KeyValuePair<Contour, Contour>>();
            foreach (var b in baseFigures)
            {
                var cb = b.Centroid;
                var t = freeTop.OrderBy(x => x.Centroid.DistanceTo(cb)).First();
                freeTop.Remove(t);
                pairs.Add(new KeyValuePair<Contour, Contour>(b, t));
            }

            // furos: dentro da figura = matriz; os de fora vão para o macho mais perto que ainda não tem furo
            var figStart = new Dictionary<Contour, Point2>();
            var punch = new HashSet<Contour>();
            var outside = new List<Point2>();
            foreach (var s in starts)
            {
                var center = s.Centroid;
                var owners = baseFigures.Where(f => f.Contains(center)).ToList();
                if (owners.Count == 0) { outside.Add(center); continue; }
                var owner = owners.OrderBy(f => Math.Abs(f.SignedArea)).First(); // a figura mais interna
                if (figStart.ContainsKey(owner))
                    return Fail(res, $"Dois furos de partida dentro da mesma figura (em {figStart[owner]} e {center}).");
                figStart[owner] = center;
            }
            foreach (var center in outside)
            {
                var target = baseFigures.Where(f => !figStart.ContainsKey(f))
                                        .OrderBy(f => f.Polygon(32).Min(p => p.DistanceTo(center))).FirstOrDefault();
                if (target == null) { res.Warnings.Add($"Furo de partida em {center} sem figura: ignorado."); continue; }
                figStart[target] = center;
                punch.Add(target);
            }

            var figures = new List<WedmFigure>();
            int index = 0;
            foreach (var pair in pairs)
            {
                index++;
                var b = pair.Key;
                var fig = new WedmFigure { Report = new TwoPlaneReport() };
                if (figStart.ContainsKey(b))
                {
                    fig.Start = figStart[b];
                    fig.StartFromCircle = true;
                    fig.Punch = punch.Contains(b);
                }
                else
                {
                    var centroid = b.Centroid;
                    if (!b.Contains(centroid))
                        return Fail(res, $"Figura {index} (perto de {centroid}): o centro de área cai fora dela. Desenhe o furo de partida " +
                                         $"(um círculo até Ø{MaxStartHoleDiameter:0.#} na base da peça de corte).");
                    fig.Start = centroid;
                    // furo redondo partindo do centro é o caso das amostras; outra forma sem furo desenhado pode ser um
                    // corte externo (Carlos, 02/12: a 15335.211 saiu cortada por dentro) — avisa em vez de supor calado
                    var only = b.Count == 1 ? b.Curves[0] as ArcCurve : null;
                    if (only == null || !only.IsFull)
                        res.Warnings.Add($"Figura {index} (centro em {centroid}): sem furo de partida desenhado, foi cortada como MATRIZ " +
                                         "(por dentro), partindo do centro. Se for corte externo (macho), desenhe um círculo até " +
                                         $"Ø{MaxStartHoleDiameter:0.#} FORA da figura, onde o fio entra.");
                }
                // macho: anti-horário com G42 (o fio à direita do avanço fica por fora), como o Pitágoras faz por fora
                var figOpt = fig.Punch
                    ? new TwoPlaneOptions { FitTolerance = opt.FitTolerance, JoinTolerance = opt.JoinTolerance, Clockwise = false, CircleEntryAngleDeg = opt.CircleEntryAngleDeg }
                    : opt;
                try { fig.Contour = TwoPlaneBuilder.Build(b, pair.Value, figOpt, fig.Report); }
                catch (ArgumentException ex) { return Fail(res, (pairs.Count + baseOpen.Count > 1 ? $"Figura {index}: " : "") + ex.Message); }
                figures.Add(fig);
            }

            // perfis abertos: cada um com o do topo de centro mais perto; a 1ª ponta (depois de orientado) é a partida
            var freeOpen = new List<Contour>(topOpen);
            foreach (var b in baseOpen)
            {
                index++;
                var cb = b.Centroid;
                var t = freeOpen.OrderBy(x => x.Centroid.DistanceTo(cb)).First();
                freeOpen.Remove(t);
                var fig = new WedmFigure { Report = new TwoPlaneReport(), Open = true };
                try { fig.Contour = TwoPlaneBuilder.BuildOpen(b, t, opt, fig.Report); }
                catch (ArgumentException ex) { return Fail(res, (pairs.Count + baseOpen.Count > 1 ? $"Figura {index}: " : "") + ex.Message); }
                fig.Start = fig.Contour.Lower[0].Start;
                figures.Add(fig);
            }

            // ordem de corte: vizinho mais próximo, a partir da origem da peça (o Pitágoras deixa o usuário escolher)
            var here = new Point2(0, 0);
            while (figures.Count > 0)
            {
                // empate (mesma distância): menor Y, depois menor X — a 15335.203 começou pelo furo de baixo
                var next = figures.OrderBy(f => Math.Round(f.Start.DistanceTo(here), 6)).ThenBy(f => f.Start.Y).ThenBy(f => f.Start.X).First();
                figures.Remove(next);
                res.Figures.Add(next);
                here = next.Start;
            }

            if (levels.Count == 1)
                res.Warnings.Add($"Um nível só (Z = {lowLevel.Label}): corte reto (2D).");
            if (res.Figures.Any(f => f.Punch))
                res.Warnings.Add("Macho fechado (furo fora da figura): anti-horário com G42 como o corte externo da 15335.211, mas ainda sem um programa de punção fechada do Pitágoras para comparar.");
            res.Ok = true;
            return res;
        }

        /// <summary>
        /// Contornos do nível: os fechados (devolvidos) e os abertos (<paramref name="open"/>). Contorno aberto é PERFIL ABERTO
        /// (Carlos, 02/12: o perfil do corte a partir da borda da chapa é desenhado sem a linha da borda).
        /// </summary>
        static List<Contour> Chains(WedmLevel level, double tolerance, out List<Contour> open)
        {
            var chain = ContourChainer.Chain(level.Curves.Select(ToPlaneCurve), tolerance);
            open = chain.Open;
            if (chain.Closed.Count == 0 && chain.Open.Count == 0)
                throw new ArgumentException($"Nível Z = {level.Label}: nenhum contorno.");
            return chain.Closed;
        }

        /// <summary>
        /// Separa os furos de partida (círculo completo até <see cref="MaxStartHoleDiameter"/> que não contém nenhum outro
        /// contorno) das figuras. Se só sobrarem círculos pequenos, eles mesmos são as figuras (furo pequeno sem marcação).
        /// </summary>
        static void Split(List<Contour> closed, out List<Contour> figures, out List<Contour> starts)
        {
            starts = new List<Contour>();
            figures = new List<Contour>();
            foreach (var c in closed)
            {
                var arc = c.Count == 1 ? c.Curves[0] as ArcCurve : null;
                bool small = arc != null && arc.IsFull && 2 * arc.Radius <= MaxStartHoleDiameter + 1e-9;
                bool holdsSomething = closed.Any(o => !ReferenceEquals(o, c) && c.Contains(o.Start));
                if (small && !holdsSomething) starts.Add(c);
                else figures.Add(c);
            }
            if (figures.Count == 0 && closed.Count > 0)
            {
                figures.AddRange(starts);
                starts.Clear();
            }
        }

        /// <summary>Curva de perfil (mm, coordenadas da peça) projetada no plano XY.</summary>
        public static PlaneCurve ToPlaneCurve(WireCurve c)
        {
            PlaneCurve pc;
            switch (c.Kind)
            {
                case WireCurveKind.Line:
                    pc = new LineCurve(XY(c.Start), XY(c.End));
                    break;
                case WireCurveKind.Arc:
                {
                    // WireCurve.Arc é sempre anti-horário visto de +Z (convenção do IGES)
                    var center = XY(c.Center);
                    double a0 = Math.Atan2(c.Start[1] - c.Center[1], c.Start[0] - c.Center[0]);
                    double sweep;
                    if (c.FullCircle) sweep = 2 * Math.PI;
                    else
                    {
                        double a1 = Math.Atan2(c.End[1] - c.Center[1], c.End[0] - c.Center[0]);
                        sweep = a1 - a0;
                        while (sweep <= 0) sweep += 2 * Math.PI;
                    }
                    pc = new ArcCurve(center, c.Radius, a0, sweep);
                    break;
                }
                case WireCurveKind.BSpline:
                {
                    var spline = c;
                    pc = new FreeCurve(t =>
                    {
                        double[] p = spline.Evaluate(t);
                        return new Point2(p[0], p[1]);
                    }, c.ParamStart, c.ParamEnd);
                    break;
                }
                default:
                    pc = FreeCurve.Polyline(c.Points.Select(XY).ToList());
                    break;
            }
            pc.Source = c.Source;
            return pc;
        }

        static Point2 XY(double[] p) { return new Point2(p[0], p[1]); }

        static WedmContourResult Fail(WedmContourResult res, string message)
        {
            res.Ok = false;
            res.Message = message;
            return res;
        }
    }
}
