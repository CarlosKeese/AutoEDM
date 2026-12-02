using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AutoEDM.WireCam.Fitting;
using AutoEDM.WireCam.Geometry;

namespace AutoEDM.Wedm
{
    /// <summary>Contorno de dois planos tirado das curvas de perfil da peça, pronto para o gerador de caminho.</summary>
    public sealed class WedmContourResult
    {
        public bool Ok { get; set; }
        /// <summary>Por que não saiu, em português, com o lugar do problema.</summary>
        public string Message { get; set; }

        public TwoPlaneContour Contour { get; set; }
        /// <summary>
        /// Z do plano principal (base) e do plano de cima (mm). A peça de corte é modelada já montada como vai na máquina
        /// (Carlos, 02/12: "sempre vou criar uma nova peça com a peça montada corretamente"), então as extremidades da
        /// parede SÃO os planos: nada de virar a peça nem prolongar a parede aqui.
        /// </summary>
        public double LowerZ { get; set; }
        public double UpperZ { get; set; }
        public double Height { get { return UpperZ - LowerZ; } }

        /// <summary>Sugestão de furo de partida: centro de área da base, quando cai dentro do contorno.</summary>
        public Point2? SuggestedStart { get; set; }

        public TwoPlaneReport Report { get; set; }
        public List<string> Warnings { get; } = new List<string>();

        public string Summary()
        {
            if (!Ok) return Message;
            var inv = CultureInfo.InvariantCulture;
            string s = string.Format(inv, "Plano principal Z {0:0.###}, plano de cima Z {1:0.###} (altura {2:0.###} mm), {3} elemento(s) por plano",
                LowerZ, UpperZ, Height, Contour.Count);
            if (Report != null && Report.Fit.Curves > 0)
                s += string.Format(inv, "; {0} curva(s) livre(s) ajustada(s) em {1} elemento(s), desvio máx. {2:0.####} mm",
                    Report.Fit.Curves, Report.Fit.Pieces, Report.Fit.MaxDeviation);
            if (SuggestedStart.HasValue) s += "; partida sugerida em " + SuggestedStart.Value;
            return s + ".";
        }
    }

    /// <summary>
    /// F3 do CAM de fio (docs/PLANO_WEDM_CAM.md): das curvas de perfil da peça de corte (as que o botão 17 exporta em
    /// IGES, ou as extremidades das superfícies/faces) ao contorno de dois planos. O nível de Z MÍNIMO é o plano principal
    /// e o de Z MÁXIMO o de cima; os do meio são ignorados com aviso. Um nível só = corte reto. Lógica pura, sem COM.
    /// </summary>
    public static class WedmContours
    {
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

            Contour lower, upper;
            try
            {
                lower = SingleClosed(lowLevel, opt.JoinTolerance);
                upper = levels.Count == 1 ? lower : SingleClosed(highLevel, opt.JoinTolerance);
            }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            if (levels.Count == 1)
                res.Warnings.Add($"Um nível só (Z = {lowLevel.Label}): corte reto, com o topo igual à base.");

            res.LowerZ = lowLevel.Z;
            res.UpperZ = highLevel.Z;
            res.Report = new TwoPlaneReport();
            try { res.Contour = TwoPlaneBuilder.Build(lower, upper, opt, res.Report); }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            var centroid = lower.Centroid;
            if (lower.Contains(centroid)) res.SuggestedStart = centroid;
            else res.Warnings.Add("O centro de área da base cai fora do contorno: escolha o furo de partida à mão.");

            res.Ok = true;
            return res;
        }

        /// <summary>O nível tem de dar exatamente UM contorno fechado (uma figura por programa na 1ª versão).</summary>
        static Contour SingleClosed(WedmLevel level, double tolerance)
        {
            var chain = ContourChainer.Chain(level.Curves.Select(ToPlaneCurve), tolerance);
            if (chain.Open.Count > 0)
                throw new ArgumentException($"Nível Z = {level.Label}: {chain.Open.Count} contorno(s) aberto(s). Pontas soltas: " +
                                            string.Join("; ", chain.Open.Select(c => c.Start + " e " + c.End)) +
                                            $" (encadeamento com folga de até {tolerance} mm). Feche o perfil no modelo.");
            if (chain.Closed.Count != 1)
                throw new ArgumentException($"Nível Z = {level.Label}: {chain.Closed.Count} contornos fechados. " +
                                            "A 1ª versão corta uma figura por programa; deixe visíveis só as curvas de uma figura.");
            return chain.Closed[0];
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
