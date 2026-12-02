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

        /// <summary>Contorno já nos planos da máquina: base no plano principal (altura 0), topo a <see cref="Height"/>.</summary>
        public TwoPlaneContour Contour { get; set; }
        /// <summary>Z (coordenadas da PEÇA) das extremidades lidas: a do lado da mesa (base) e a outra.</summary>
        public double LowerZ { get; set; }
        public double UpperZ { get; set; }
        /// <summary>Z (peça) do plano principal, a face apoiada na mesa.</summary>
        public double MainPlaneZ { get; set; }
        /// <summary>Altura do plano de cima acima do principal (mm): a "Altura da Peça" do programa.</summary>
        public double Height { get; set; }
        public bool UpsideDown { get; set; }

        /// <summary>Sugestão de furo de partida: centro de área da base, quando cai dentro do contorno.</summary>
        public Point2? SuggestedStart { get; set; }

        public TwoPlaneReport Report { get; set; }
        public List<string> Warnings { get; } = new List<string>();

        public string Summary()
        {
            if (!Ok) return Message;
            var inv = CultureInfo.InvariantCulture;
            string s = string.Format(inv, "Parede lida de Z {0:0.###} a Z {1:0.###} da peça{2}; plano principal em Z {3:0.###}, " +
                                          "plano de cima a {4:0.###} mm; {5} elemento(s) por plano",
                LowerZ, UpperZ, UpsideDown ? " (peça virada)" : "", MainPlaneZ, Height, Contour.Count);
            if (Report != null && Report.Fit.Curves > 0)
                s += string.Format(inv, "; {0} curva(s) livre(s) ajustada(s) em {1} elemento(s), desvio máx. {2:0.####} mm",
                    Report.Fit.Curves, Report.Fit.Pieces, Report.Fit.MaxDeviation);
            if (SuggestedStart.HasValue) s += "; partida sugerida em " + SuggestedStart.Value;
            return s + ".";
        }
    }

    /// <summary>
    /// Como a peça vai na máquina. Padrão: como está no modelo, plano principal na extremidade de Z mínimo da parede e
    /// plano de cima na outra extremidade.
    /// </summary>
    public sealed class WedmSetup
    {
        /// <summary>
        /// Peça virada na mesa: o lado de Z MÁXIMO fica embaixo. Hipótese até o Carlos confirmar: giro de 180° em torno
        /// do eixo X (Y e Z trocam de sinal). Amostra 15335.109: o furo afina para cima no modelo e o Pitágoras cortou
        /// com o lado estreito no plano principal.
        /// </summary>
        public bool UpsideDown { get; set; }

        /// <summary>Z (peça) do plano principal, a face apoiada na mesa. null = a extremidade da parede do lado da mesa.</summary>
        public double? MainPlaneZ { get; set; }

        /// <summary>Altura do plano de cima acima do principal (mm). null = até a outra extremidade da parede.</summary>
        public double? UpperHeight { get; set; }
    }

    /// <summary>
    /// F3 do CAM de fio (docs/PLANO_WEDM_CAM.md): das curvas de perfil da peça (as mesmas que o botão 17 exporta em
    /// IGES, ou as extremidades das superfícies/faces) ao contorno de dois planos. A extremidade do lado da mesa é a base,
    /// a outra o topo; níveis do meio são ignorados com aviso. A parede é prolongada até o plano principal e o de cima
    /// (<see cref="WedmSetup"/>). Um nível só = corte reto, topo igual à base. Lógica pura, sem COM.
    /// </summary>
    public static class WedmContours
    {
        public static WedmContourResult Build(IEnumerable<WireCurve> curves, TwoPlaneOptions options = null, WedmSetup setup = null)
        {
            var res = new WedmContourResult();
            var opt = options ?? new TwoPlaneOptions();
            var su = setup ?? new WedmSetup();
            res.UpsideDown = su.UpsideDown;

            List<WedmLevel> levels = WedmLevels.Group(curves, out List<WireCurve> notHorizontal);
            foreach (var c in notHorizontal)
                res.Warnings.Add($"Curva '{c.Source}' fora de plano horizontal: ignorada.");
            if (levels.Count == 0)
                return Fail(res, "Nenhuma curva de perfil em plano horizontal. Crie as curvas (botão \"Curvas das superfícies\") antes.");

            // a base é a extremidade que fica do lado da mesa
            WedmLevel lowLevel = levels[0], highLevel = levels[levels.Count - 1];
            if (su.UpsideDown) { var t = lowLevel; lowLevel = highLevel; highLevel = t; }
            if (levels.Count > 2)
                res.Warnings.Add($"{levels.Count - 2} nível(is) intermediário(s) ignorado(s) (Z " +
                                 string.Join(", ", levels.Skip(1).Take(levels.Count - 2).Select(l => l.Label)) + ").");

            Contour lower, upper;
            try
            {
                lower = SingleClosed(lowLevel, opt.JoinTolerance, su.UpsideDown);
                upper = levels.Count == 1 ? lower : SingleClosed(highLevel, opt.JoinTolerance, su.UpsideDown);
            }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            if (levels.Count == 1)
                res.Warnings.Add($"Um nível só (Z = {lowLevel.Label}): corte reto, com o topo igual à base.");

            res.LowerZ = lowLevel.Z;
            res.UpperZ = highLevel.Z;
            res.MainPlaneZ = su.MainPlaneZ ?? lowLevel.Z;
            Func<double, double> machineZ = z => su.UpsideDown ? res.MainPlaneZ - z : z - res.MainPlaneZ;
            double z0 = machineZ(lowLevel.Z), z1 = machineZ(highLevel.Z);
            res.Height = su.UpperHeight ?? z1;
            if (res.Height <= 0 && levels.Count > 1)
                return Fail(res, $"O plano de cima ({res.Height:0.###} mm) não fica acima do principal: confira se a peça está virada.");

            res.Report = new TwoPlaneReport();
            try
            {
                var read = TwoPlaneBuilder.Build(lower, upper, opt, res.Report);
                res.Contour = TwoPlaneBuilder.Restack(read, z0, z1, 0, res.Height);
            }
            catch (ArgumentException ex) { return Fail(res, ex.Message); }

            var basePlane = new Contour(res.Contour.Lower.Select(SegmentCurve), true);
            var centroid = basePlane.Centroid;
            if (basePlane.Contains(centroid)) res.SuggestedStart = centroid;
            else res.Warnings.Add("O centro de área da base cai fora do contorno: escolha o furo de partida à mão.");

            res.Ok = true;
            return res;
        }

        /// <summary>O nível tem de dar exatamente UM contorno fechado (uma figura por programa na 1ª versão).</summary>
        static Contour SingleClosed(WedmLevel level, double tolerance, bool upsideDown)
        {
            var curves = level.Curves.Select(ToPlaneCurve);
            if (upsideDown) curves = curves.Select(PlaneCurve.MirrorY);
            var chain = ContourChainer.Chain(curves, tolerance);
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

        /// <summary>Elemento do ISO de volta a curva (só para medir área e centro do plano principal).</summary>
        static PlaneCurve SegmentCurve(Segment s)
        {
            if (!s.IsArc) return new LineCurve(s.Start, s.End);
            double a0 = (s.Start - s.Center).Angle;
            return new ArcCurve(s.Center, s.Radius, a0, s.Clockwise ? -s.Sweep : s.Sweep);
        }

        static WedmContourResult Fail(WedmContourResult res, string message)
        {
            res.Ok = false;
            res.Message = message;
            return res;
        }
    }
}
