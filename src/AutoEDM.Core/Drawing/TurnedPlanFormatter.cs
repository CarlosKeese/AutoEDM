using System.Globalization;
using System.Linq;
using System.Text;

namespace AutoEDM.Drawing
{
    /// <summary>Texto legível do plano de cotas — para o log, a janela de conferência e o agente.</summary>
    public static class TurnedPlanFormatter
    {
        private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

        /// <param name="zero">Face zero das cotas no eixo (<see cref="TurnedZeroFace"/>); null = a ponta de menor Z.</param>
        public static string Describe(TurnedProfile profile, TurnedDimensionPlan plan, RevolvedFace zero = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Modo: {(profile.Mode == TurningMode.TurningCenter ? "CDT (centro de torneamento, sem eixo Y)" : "Torno (só o concêntrico ao eixo)")}");
            sb.AppendLine($"Peça torneada: comprimento {N(profile.Length)} mm, Ø máx {N(2 * profile.RMax)} mm, {profile.Faces.Count} faces.");

            double origin = zero?.Z0 ?? (plan.Stations.Count > 0 ? plan.Stations[0].Z : 0);
            sb.AppendLine(zero != null
                ? $"Cotas no eixo (a partir da face zero {zero.Id}): {plan.Stations.Count}"
                : $"Cotas no eixo (a partir da ponta Z={N(origin)}): {plan.Stations.Count}");
            foreach (AxialStation s in plan.Stations.OrderBy(st => System.Math.Abs(st.Z - origin)))
                sb.AppendLine($"  {N(System.Math.Abs(s.Z - origin)),8}{Tol(s.Finish, s.External)}{Why(s.Plane == null ? "transição" : "plano", s.Finish)}");

            sb.AppendLine($"Diâmetros: {plan.Diameters.Count}");
            foreach (DiameterSpec d in plan.Diameters)
                sb.AppendLine($"  {(d.Count > 1 ? d.Count + "x " : "")}Ø{N(d.Diameter)}{Tol(d.Finish, d.Face.External)}" +
                              Why(d.Face.Kind == RevolvedKind.Cone ? "ponta do cone" : (d.Face.External ? "eixo" : "furo"), d.Finish));

            sb.AppendLine($"Raios: {plan.Radii.Count}");
            foreach (RadiusSpec r in plan.Radii)
                sb.AppendLine($"  {(r.Count > 1 ? r.Count + "x " : "")}R{N(r.Radius)}{Tol(r.Finish, r.Face.External)}{Why("arredondamento", r.Finish)}");

            sb.AppendLine($"Chanfros: {plan.Chamfers.Count}");
            foreach (ChamferSpec c in plan.Chamfers) sb.AppendLine($"  {(c.Count > 1 ? c.Count + "x " : "")}{N(c.Leg)} x 45°");

            sb.AppendLine($"Ângulos de cone: {plan.Angles.Count}");
            foreach (AngleSpec a in plan.Angles) sb.AppendLine($"  {N(a.IncludedDeg)}°{Why("cone de saída", a.Face.Finish)}");

            if (profile.Flats.Count > 0)
            {
                var flats = FlatPlan.Build(profile);
                sb.AppendLine($"Chatos: {profile.Flats.Count} face(s), {flats.Count} cota(s) na vista de topo");
                foreach (FlatSpec f in flats)
                    sb.AppendLine($"  {N(f.Value)}{Tol(f.Finish, f.External)}" +
                                  Why(f.B == null ? $"eixo até o chato, face {f.A.Id}" : $"{(f.External ? "entre chatos" : "rasgo")}, faces {f.A.Id} e {f.B.Id}", f.Finish));
            }

            if (profile.Holes.Count > 0)
            {
                var holes = CdtHolePlan.Build(profile);
                sb.AppendLine($"Furos (CDT): {profile.Holes.Count} furo(s) em {holes.Count} grupo(s)");
                foreach (CdtHoleGroup g in holes) sb.AppendLine($"  {g.Describe()}{Tol(g.Rep.Finish, false)}");
            }

            var inner = profile.InternalFaces.ToList();
            if (inner.Count > 0)
            {
                sb.AppendLine($"Interno (furo/alojamento no eixo): {inner.Count} face(s) — vão para a vista em corte (a fazer; hoje saem em aresta oculta)");
                foreach (RevolvedFace f in inner.OrderBy(x => x.Z0))
                    sb.AppendLine($"  {(f.Kind == RevolvedKind.Torus ? "R" + N(f.MinorRadius) : "Ø" + N(2 * f.RMax))} {f.Kind} z=[{N(f.Z0)};{N(f.Z1)}]");
            }

            Section(sb, "Fresamento na face (C+X) — ainda sem cota automática, conforme 3D", profile.FaceMilled);
            Section(sb, "FORA DOS LIMITES DO CDT (sem eixo Y) — conforme 3D / outro processo", profile.OutOfLimits);
            Section(sb, "Não cotado no modo Torno (não concêntrico ao eixo)", profile.Ignored);

            GdtPlan gdt = GdtPlan.Build(profile);
            sb.AppendLine($"GD&T (posição 0,01 — nota da tabela): {gdt.Frames.Count} quadro(s)");
            if (gdt.DatumA != null) sb.AppendLine($"  referência A = eixo do Ø{N(2 * gdt.DatumA.R0)} ({gdt.DatumA.Finish.ColorName})");
            if (gdt.DatumB != null) sb.AppendLine($"  referência B = face plana em Z={N(gdt.DatumB.Z0)} ({gdt.DatumB.Finish.ColorName})");
            foreach (GdtFrame f in gdt.Frames) sb.AppendLine($"  {Feature(f.Face)}: {f}");

            if (plan.Skipped.Count > 0)
            {
                sb.AppendLine($"Sem regra (ficam para cotar à mão): {plan.Skipped.Count}");
                foreach (RevolvedFace f in plan.Skipped) sb.AppendLine("  " + f);
            }

            var finishes = profile.Faces.Select(f => f.Finish).Concat(profile.Flats.Select(f => f.Finish)).ToList();
            var colors = finishes.Where(f => f != null).GroupBy(f => f.ToString());
            sb.AppendLine("Cores encontradas:");
            foreach (var g in colors) sb.AppendLine($"  {g.Key}: {g.Count()} face(s)");
            int plain = finishes.Count(f => f == null);
            if (plain > 0) sb.AppendLine($"  sem cor da tabela: {plain} face(s) — tolerância geral do carimbo");
            return sb.ToString();
        }

        private static string N(double v) => v.ToString("0.###", Br);

        /// <summary>Lista agrupada pelo motivo (o texto depois de "face N (Tipo): "), com até 4 faces de exemplo.</summary>
        private static void Section(StringBuilder sb, string title, System.Collections.Generic.List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine($"{title}: {items.Count}");
            foreach (string line in Grouped(items)) sb.AppendLine("  " + line);
        }

        /// <summary>"Nx motivo (faces 1, 2, ...)" por motivo, do mais frequente para o menos.</summary>
        public static System.Collections.Generic.IEnumerable<string> Grouped(System.Collections.Generic.IEnumerable<string> items)
        {
            foreach (var g in items.GroupBy(Reason).OrderByDescending(g => g.Count()))
            {
                var ids = g.Select(FaceTag).Where(t => t != null).Take(4).ToList();
                yield return $"{g.Count()}x {g.Key}{(ids.Count > 0 ? " (faces " + string.Join(", ", ids) + (g.Count() > ids.Count ? ", ..." : "") + ")" : "")}";
            }
        }

        private static string Reason(string item)
        {
            int i = item.IndexOf("): ", System.StringComparison.Ordinal);
            return i >= 0 ? item.Substring(i + 3) : item;
        }

        private static string FaceTag(string item)
        {
            if (!item.StartsWith("face ", System.StringComparison.Ordinal)) return null;
            int sp = item.IndexOf(' ', 5);
            return sp > 5 ? item.Substring(5, sp - 5) : null;
        }

        private static string Feature(RevolvedFace f) =>
            f.Kind == RevolvedKind.Plane ? $"face Z={N(f.Z0)}" : $"Ø{N(2 * f.RMax)} ({(f.External ? "eixo" : "furo")})";

        private static string Tol(FinishClass f, bool external)
        {
            if (f == null) return "";
            if (f.NeedsReview) return "  [VERIFICAR]";
            ToleranceBand b = f.For(external);
            return b == null ? "" : "  " + b;
        }

        private static string Why(string what, FinishClass f) =>
            "   (" + what + (f != null ? ", " + f.ColorName : "") + ")";
    }
}
