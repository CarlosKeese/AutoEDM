using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Mold.PocketClose
{
    /// <summary>Uma face do corpo como o planejador a vê: ID, IDs das arestas, normal para fora do material e caixa.</summary>
    public sealed class PocketFace
    {
        public int Id;
        public int[] EdgeIds = new int[0];
        /// <summary>Normal unitária para FORA do material no meio da face; null = ilegível.</summary>
        public double[] Normal;
        public double[] MinMm, MaxMm;
        /// <summary>Ponto NA face onde a <see cref="Normal"/> foi lida; null = usa o meio da caixa (que, num furo redondo,
        /// cai no eixo e não serve para saber de que lado está o material).</summary>
        public double[] PointMm;

        public double[] MidMm => PointMm ?? new[] { (MinMm[0] + MaxMm[0]) / 2, (MinMm[1] + MaxMm[1]) / 2, (MinMm[2] + MaxMm[2]) / 2 };
    }

    /// <summary>Um alojamento a fechar: as paredes, o eixo do fio e onde vai o furo.</summary>
    public sealed class PocketPlan
    {
        public string Error;
        public bool Ok => Error == null;
        /// <summary>Eixo do alojamento (e do fio): 0 = X, 1 = Y, 2 = Z (hoje sempre Z, ver <see cref="PocketClosePlanner.ChooseAxis"/>).</summary>
        public int Axis = -1;
        public List<int> WallIds = new List<int>();
        /// <summary>Caixa da face clicada (para reachá-la depois que a SE recriar o corpo).</summary>
        public double[] SeedMinMm, SeedMaxMm;
        public double AxisMinMm, AxisMaxMm;
        /// <summary>Centro do vão na boca de cima (no eixo: <see cref="AxisMaxMm"/>).</summary>
        public double[] CenterMm;
        /// <summary>Vão nas duas direções perpendiculares ao eixo, em ordem (eixo+1, eixo+2).</summary>
        public double SpanAMm, SpanBMm;

        public double DepthMm => AxisMaxMm - AxisMinMm;
        public double MinSpanMm => Math.Min(SpanAMm, SpanBMm);
        public string AxisName => Axis < 0 ? "?" : "XYZ"[Axis].ToString();

        public string Describe()
        {
            if (!Ok) return Error;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            return string.Format(pt, "{0} parede(s), vão {1:0.##} × {2:0.##} mm, eixo {3} de {4:0.###} a {5:0.###} ({6:0.###} mm), centro ({7:0.###}; {8:0.###}; {9:0.###})",
                WallIds.Count, SpanAMm, SpanBMm, AxisName, AxisMinMm, AxisMaxMm, DepthMm, CenterMm[0], CenterMm[1], CenterMm[2]);
        }
    }

    /// <summary>
    /// Acha um alojamento passante a partir de UMA parede clicada (Carlos, 2026-12-09): as paredes são as faces
    /// paralelas ao eixo ligadas à clicada por arestas, o chanfro (inclinado) e as faces de topo/fundo (normal no
    /// eixo) ficam de fora. O processo manual que o botão repete, lido no 15428.200_CDU: Adicionar espessura 1 mm
    /// nas paredes → Excluir face nas faces internas da faixa (fecha, o chanfro fica) → furo do fio no meio, na
    /// altura da faixa. Sem COM aqui: a leitura das faces é do <see cref="PocketCloseModeler"/>.
    /// </summary>
    public static class PocketClosePlanner
    {
        /// <summary>Espessura da faixa do "Adicionar espessura" (Carlos: fixa, 1 mm).</summary>
        public const double BandMm = 1.0;

        private const double ParallelTol = 0.01;   // |n·eixo| abaixo disso = face paralela ao eixo (parede)
        private const double SameLevelMm = 0.05;   // paredes da mesma altura

        /// <summary>
        /// Eixo do alojamento: Z, a placa deitada como nas peças de processo (o fio da WEDM atravessa a espessura).
        /// X e Y ficam de fora de propósito: uma face de topo (normal em Z) é perpendicular a X e viraria "parede" de
        /// um alojamento deitado. -1 = a face não é parede vertical.
        /// </summary>
        public static int ChooseAxis(double[] seedNormal) =>
            seedNormal != null && Math.Abs(seedNormal[2]) < ParallelTol ? 2 : -1;

        public static bool IsWall(PocketFace f, int axis) => f?.Normal != null && f.MinMm != null && Math.Abs(f.Normal[axis]) < ParallelTol;

        /// <summary>
        /// O alojamento da parede <paramref name="seedId"/>. <paramref name="bodyMinMm"/>/<paramref name="bodyMaxMm"/>
        /// = caixa do corpo (parede na borda dela = alojamento aberto para fora).
        /// </summary>
        public static PocketPlan Plan(IList<PocketFace> faces, int seedId, double[] bodyMinMm, double[] bodyMaxMm)
        {
            var plan = new PocketPlan();
            PocketFace seed = faces.FirstOrDefault(f => f.Id == seedId);
            if (seed == null) return Fail(plan, "a face clicada não foi achada no corpo");
            if (seed.Normal == null || seed.MinMm == null) return Fail(plan, "a geometria da face clicada não pôde ser lida");
            plan.SeedMinMm = seed.MinMm;
            plan.SeedMaxMm = seed.MaxMm;

            int ax = ChooseAxis(seed.Normal);
            if (ax < 0)
                return Fail(plan, Math.Abs(seed.Normal[2]) > 0.99
                    ? "a face clicada é de topo ou de fundo — clique numa PAREDE do alojamento"
                    : "a face clicada não é parede vertical (o chanfro, por exemplo) — clique numa parede paralela ao eixo Z");
            plan.Axis = ax;
            int a = (ax + 1) % 3, b = (ax + 2) % 3;

            // Paredes ligadas à clicada por arestas (mesmo Edge.ID).
            var byEdge = new Dictionary<int, List<PocketFace>>();
            foreach (PocketFace f in faces.Where(f => IsWall(f, ax)))
                foreach (int e in f.EdgeIds.Distinct())
                {
                    if (!byEdge.TryGetValue(e, out List<PocketFace> list)) byEdge[e] = list = new List<PocketFace>();
                    list.Add(f);
                }
            var walls = new List<PocketFace> { seed };
            var seen = new HashSet<int> { seed.Id };
            var queue = new Queue<PocketFace>(walls);
            int shared = 0;
            while (queue.Count > 0)
            {
                PocketFace f = queue.Dequeue();
                foreach (int e in f.EdgeIds.Distinct())
                {
                    if (!byEdge.TryGetValue(e, out List<PocketFace> list)) continue;
                    foreach (PocketFace n in list)
                    {
                        if (n.Id == f.Id) continue;
                        if (seen.Add(n.Id)) { walls.Add(n); queue.Enqueue(n); }
                    }
                }
            }
            // Arestas entre duas paredes do conjunto: um contorno fechado de n faces tem pelo menos n.
            var wallIds = new HashSet<int>(walls.Select(w => w.Id));
            foreach (var kv in byEdge)
                if (kv.Value.Count(f => wallIds.Contains(f.Id)) >= 2) shared++;
            plan.WallIds = walls.Select(w => w.Id).ToList();

            if (walls.Count > 1 && shared < walls.Count)
                return Fail(plan, $"o contorno das paredes não fecha ({walls.Count} paredes, {shared} aresta(s) entre elas) — o alojamento abre para um lado");
            if (bodyMinMm != null && bodyMaxMm != null &&
                walls.Any(w => w.MinMm[a] <= bodyMinMm[a] + 0.01 || w.MaxMm[a] >= bodyMaxMm[a] - 0.01 ||
                               w.MinMm[b] <= bodyMinMm[b] + 0.01 || w.MaxMm[b] >= bodyMaxMm[b] - 0.01))
                return Fail(plan, "uma das paredes está na borda da peça — o alojamento abre para fora");

            plan.AxisMinMm = walls.Min(w => w.MinMm[ax]);
            plan.AxisMaxMm = walls.Max(w => w.MaxMm[ax]);
            if (walls.Any(w => Math.Abs(w.MinMm[ax] - plan.AxisMinMm) > SameLevelMm || Math.Abs(w.MaxMm[ax] - plan.AxisMaxMm) > SameLevelMm))
                return Fail(plan, string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                    "as paredes não têm a mesma altura no eixo {0} (de {1:0.###} a {2:0.###}) — alojamento com degrau ou rebaixo lateral",
                    "XYZ"[ax], plan.AxisMinMm, plan.AxisMaxMm));
            if (plan.DepthMm < 0.1) return Fail(plan, "parede sem altura no eixo do alojamento");

            double minA = walls.Min(w => w.MinMm[a]), maxA = walls.Max(w => w.MaxMm[a]);
            double minB = walls.Min(w => w.MinMm[b]), maxB = walls.Max(w => w.MaxMm[b]);
            plan.SpanAMm = maxA - minA;
            plan.SpanBMm = maxB - minB;
            plan.CenterMm = new double[3];
            plan.CenterMm[a] = (minA + maxA) / 2;
            plan.CenterMm[b] = (minB + maxB) / 2;
            plan.CenterMm[ax] = plan.AxisMaxMm;

            // Alojamento = material do lado de FORA das paredes: a normal da clicada aponta para o centro do vão.
            double[] mid = seed.MidMm;
            double toCenter = seed.Normal[a] * (plan.CenterMm[a] - mid[a]) + seed.Normal[b] * (plan.CenterMm[b] - mid[b]);
            if (toCenter <= 0)
                return Fail(plan, "a face clicada é de um ressalto (o material está do lado de dentro), não de um alojamento");

            if (plan.MinSpanMm <= 2 * BandMm + 0.5)
                return Fail(plan, string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                    "alojamento estreito demais ({0:0.##} mm) para a faixa de {1:0.#} mm", plan.MinSpanMm, BandMm));
            return plan;
        }

        /// <summary>Ø do furo do fio cabe no alojamento? null = sim; senão o motivo.</summary>
        public static string CheckHole(PocketPlan plan, double diameterMm)
        {
            if (diameterMm <= 0) return "Ø do furo tem de ser maior que zero";
            if (plan.Ok && diameterMm >= plan.MinSpanMm - 0.2)
                return string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                    "o furo Ø{0:0.##} não cabe no vão de {1:0.##} mm", diameterMm, plan.MinSpanMm);
            return null;
        }

        /// <summary>Duas faces clicadas do mesmo alojamento viram um só.</summary>
        public static bool SamePocket(PocketPlan x, PocketPlan y) =>
            x.Ok && y.Ok && x.WallIds.Intersect(y.WallIds).Any();

        private static PocketPlan Fail(PocketPlan p, string why) { p.Error = why; return p; }
    }
}
