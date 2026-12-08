using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Furos iguais do CDT (mesmo Ø, raio, profundidade e lado): uma cota de Ø com "Nx" e uma de posição.</summary>
    public sealed class CdtHoleGroup
    {
        public List<CdtHole> Members { get; } = new List<CdtHole>();
        public CdtHole Rep => Members[0];
        public int Count => Members.Count;
        public bool Radial => Rep.Radial;

        /// <summary>Ângulos (C) de cada furo, em ordem.</summary>
        public IEnumerable<double> Angles => Members.Select(h => h.AngleDeg).OrderBy(a => a);

        /// <summary>Furos a passo igual na volta toda (4 a 90°, 6 a 60°...).</summary>
        public bool EvenlySpaced
        {
            get
            {
                if (Count < 2) return false;
                List<double> a = Angles.ToList();
                double step = 360.0 / Count;
                for (int i = 0; i < a.Count; i++)
                {
                    double next = i + 1 < a.Count ? a[i + 1] : a[0] + 360.0;
                    if (Math.Abs(next - a[i] - step) > 0.1) return false;
                }
                return true;
            }
        }

        public string Describe()
        {
            CdtHole h = Rep;
            string n = Count > 1 ? Count + "x " : "";
            string dia = string.Join(" / ", h.Diameters.Select(d => "Ø" + N(d)));
            string depth = h.Through ? "passante" : $"prof. {N(h.Depth)}{(h.DrillTip ? " + ponta" : "")}";
            string angles = EvenlySpaced ? $"{Count} a {N(360.0 / Count)}°" : "C = " + string.Join(", ", Angles.Select(a => N(a) + "°"));
            if (h.Radial)
                return $"{n}{dia} radial, {depth}, em Z={N(h.Z0)}, {angles}";
            string side = h.EntrySide < 0 ? ", entra pela ponta de Z mínimo" : h.EntrySide > 0 ? ", entra pela ponta de Z máximo" : "";
            return $"{n}{dia} axial, {depth}, a R{N(h.AxisDistance)} (Ø{N(2 * h.AxisDistance)} de furação), {angles}{side}";
        }

        private static string N(double v) => v.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
    }

    /// <summary>Agrupa os furos do CDT para cotar uma vez cada tipo.</summary>
    public static class CdtHolePlan
    {
        public static List<CdtHoleGroup> Build(TurnedProfile profile)
        {
            var groups = new List<CdtHoleGroup>();
            foreach (CdtHole h in profile.Holes.OrderBy(x => x.Radial).ThenByDescending(x => x.Diameter).ThenBy(x => x.AngleDeg))
            {
                CdtHoleGroup g = groups.FirstOrDefault(x => Same(x.Rep, h));
                if (g == null) { g = new CdtHoleGroup(); groups.Add(g); }
                g.Members.Add(h);
            }
            return groups;
        }

        private static bool Same(CdtHole a, CdtHole b)
        {
            if (a.Radial != b.Radial || a.Through != b.Through || a.DrillTip != b.DrillTip) return false;
            if (a.Diameters.Count != b.Diameters.Count) return false;
            for (int i = 0; i < a.Diameters.Count; i++) if (Math.Abs(a.Diameters[i] - b.Diameters[i]) > 0.005) return false;
            if (Math.Abs(a.Depth - b.Depth) > 0.01) return false;
            if (a.Radial) return Math.Abs(a.Z0 - b.Z0) < 0.01;
            return a.EntrySide == b.EntrySide && Math.Abs(a.AxisDistance - b.AxisDistance) < 0.01 && Math.Abs(a.Z0 - b.Z0) < 0.01;
        }
    }
}
