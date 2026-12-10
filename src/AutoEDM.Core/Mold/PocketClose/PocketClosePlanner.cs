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
        /// <summary>Eixo unitário do cilindro ou cone; null = face plana (ou outra): o eixo sai da espessura da placa.</summary>
        public double[] AxisDir;
        /// <summary>Cilindro (raio constante): o único que aceita o tampão extrudado quando a SE recusa a espessura.</summary>
        public bool IsCylinder;
        /// <summary>Arestas com forma e caixa: só lidas nos furos redondos inclinados (as bocas do tampão).</summary>
        public List<PocketEdge> Edges;

        public double[] MidMm => PointMm ?? new[] { (MinMm[0] + MaxMm[0]) / 2, (MinMm[1] + MaxMm[1]) / 2, (MinMm[2] + MaxMm[2]) / 2 };
    }

    /// <summary>Uma aresta de furo redondo: círculo ou não, e a caixa exata (o centro da caixa de um círculo é o centro dele).</summary>
    public sealed class PocketEdge
    {
        public int Id;
        public bool IsCircle;
        public double[] MinMm, MaxMm;
        public double[] MidMm => new[] { (MinMm[0] + MaxMm[0]) / 2, (MinMm[1] + MaxMm[1]) / 2, (MinMm[2] + MaxMm[2]) / 2 };
    }

    /// <summary>Um alojamento a fechar: as paredes, o eixo do fio e onde vai o furo.</summary>
    public sealed class PocketPlan
    {
        public string Error;
        public bool Ok => Error == null;
        /// <summary>Eixo do alojamento (e do fio): 0 = X, 1 = Y, 2 = Z (ver <see cref="PocketClosePlanner.ChooseAxis"/>).</summary>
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
        /// <summary>
        /// Profundidade do furo do fio: da boca de cima até 1 mm além do lado de baixo do CORPO. Parar no fim das paredes
        /// (<see cref="DepthMm"/>) deixava o fundo do furo coincidindo com a face de baixo e a SE mantinha uma película
        /// (botão na 14862.100 e num alojamento Ø13,17 em Z, 2026-12-09: furo com 2 faces, cilindro + fundo).
        /// </summary>
        public double WireDepthMm;
        /// <summary>
        /// Furo redondo inclinado (eixo fora de X, Y e Z): direção unitária da boca de baixo (<see cref="CenterMm"/>) para a
        /// de cima (<see cref="EndMm"/>). Fecha por tampão de superfícies (limite nas bocas + cópia da parede, costuradas e
        /// unidas ao corpo); <see cref="Axis"/> fica -1, o eixo vai de 0 a <see cref="DepthMm"/> e os vãos são os Ø das bocas.
        /// </summary>
        public double[] TiltDir;
        public double[] EndMm;
        public bool Inclined => TiltDir != null;
        public double MinSpanMm => Math.Min(SpanAMm, SpanBMm);
        public string AxisName => Inclined ? "inclinado" : Axis < 0 ? "?" : "XYZ"[Axis].ToString();

        public string Describe()
        {
            if (!Ok) return Error;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (Inclined)
                return string.Format(pt, "furo inclinado Ø{0:0.##}/Ø{1:0.##}, eixo ({2:0.####}; {3:0.####}; {4:0.####}), {5:0.###} mm entre as bocas, de ({6:0.###}; {7:0.###}; {8:0.###}) a ({9:0.###}; {10:0.###}; {11:0.###})",
                    SpanAMm, SpanBMm, TiltDir[0], TiltDir[1], TiltDir[2], DepthMm, CenterMm[0], CenterMm[1], CenterMm[2], EndMm[0], EndMm[1], EndMm[2]);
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

        /// <summary>Faixa aceita para o Ø do furo do fio (a janela do botão e a ferramenta MCP usam a mesma).</summary>
        public const double MinWireHoleMm = 0.1, MaxWireHoleMm = 100.0;

        /// <summary>
        /// |n·eixo| abaixo disso = parede. Aceita saída ou conicidade até ~15° (o furo da bucha da 14862.100 tem 1,25°);
        /// o chanfro de 45° (0,707) e o degrau cônico do alívio de extrator (0,86) ficam de fora.
        /// </summary>
        public const double WallTol = 0.26;
        private const double AxisAlignTol = 0.9999;   // eixo do furo alinhado com X, Y ou Z
        private const double SameLevelMm = 0.05;   // paredes da mesma altura

        /// <summary>
        /// Eixo do alojamento (o fio da WEDM atravessa por ele). Furo redondo (cilindro ou cone): o eixo da própria face,
        /// se for X, Y ou Z. Parede plana: a ESPESSURA da placa (o menor lado do corpo) — a 14862.100 tem a espessura em X.
        /// Só a espessura vale para parede plana porque um chanfro é perpendicular a um dos outros dois eixos e viraria
        /// "parede" de um alojamento deitado. -1 = recusa, com o motivo em <paramref name="why"/>.
        /// </summary>
        public static int ChooseAxis(PocketFace seed, double[] bodyMinMm, double[] bodyMaxMm, out string why)
        {
            why = null;
            if (seed?.AxisDir != null)
            {
                for (int k = 0; k < 3; k++)
                    if (Math.Abs(seed.AxisDir[k]) > AxisAlignTol) return k;
                why = "o furo é inclinado (o eixo não é X, Y nem Z) — vai pelo tampão de superfícies, não pela faixa";
                return -1;
            }
            int t = ThinAxis(bodyMinMm, bodyMaxMm);
            double nt = Math.Abs(seed.Normal[t]);
            if (nt < WallTol) return t;
            why = nt > 0.99
                ? "a face clicada é de topo ou de fundo — clique numa PAREDE do alojamento"
                : $"a face clicada não é parede (o chanfro, por exemplo) — clique numa parede paralela à espessura da placa (eixo {"XYZ"[t]})";
            return -1;
        }

        /// <summary>O eixo em que o corpo é mais fino (a espessura da placa); empate ou corpo ilegível = Z.</summary>
        public static int ThinAxis(double[] bodyMinMm, double[] bodyMaxMm)
        {
            if (bodyMinMm == null || bodyMaxMm == null) return 2;
            int best = 2;
            for (int k = 1; k >= 0; k--)
                if (bodyMaxMm[k] - bodyMinMm[k] < bodyMaxMm[best] - bodyMinMm[best] - 0.01) best = k;
            return best;
        }

        public static bool IsWall(PocketFace f, int axis) => f?.Normal != null && f.MinMm != null && Math.Abs(f.Normal[axis]) < WallTol;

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
            if (seed.AxisDir != null && !IsPrincipal(seed.AxisDir)) return PlanInclined(plan, seed);

            int ax = ChooseAxis(seed, bodyMinMm, bodyMaxMm, out string axisWhy);
            if (ax < 0) return Fail(plan, axisWhy);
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
            plan.WireDepthMm = (bodyMinMm != null ? plan.AxisMaxMm - bodyMinMm[ax] : plan.DepthMm) + 1.0;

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

        /// <summary>O eixo é X, Y ou Z (dentro de <see cref="AxisAlignTol"/>)?</summary>
        public static bool IsPrincipal(double[] dir) => dir != null && dir.Any(v => Math.Abs(v) > AxisAlignTol);

        /// <summary>
        /// Furo redondo inclinado (15428.102, pino ~18°; Carlos, 2026-12-10: "crio superfícies de limite e faço união para
        /// fechar o furo, depois crio o furo de passagem entre os dois círculos"). A superfície de limite fecha qualquer boca
        /// (na 15428.102 a de cima é a elipse do topo da placa, Z variando 0,027 mm), mas o furo do fio sai de uma boca em
        /// círculo perpendicular ao eixo (o plano dele é paralelo ao disco que a fecha): sem nenhuma assim, recusa. Duas
        /// assim: sai da de baixo (menor Z). Vai pelo eixo até 1 mm além do centro da outra boca.
        /// </summary>
        private static PocketPlan PlanInclined(PocketPlan plan, PocketFace seed)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            double[] n = Unit(seed.AxisDir);
            List<PocketEdge> mouths = seed.Edges ?? new List<PocketEdge>();
            if (mouths.Count != 2)
                return Fail(plan, $"o furo inclinado tem {mouths.Count} aresta(s), e não as 2 bocas — o tampão só fecha furo inclinado com duas bocas");
            if (mouths.Any(m => m.MinMm == null)) return Fail(plan, "as bocas do furo inclinado não puderam ser medidas");
            var c = new double[2][];
            var r = new double[2];
            var round = new bool[2];
            for (int i = 0; i < 2; i++)
            {
                c[i] = mouths[i].MidMm;
                round[i] = mouths[i].IsCircle && CircleRadius(mouths[i], n, out r[i]);
                if (!round[i]) r[i] = SpanRadius(mouths[i], n);
            }
            if (!round[0] && !round[1])
                return Fail(plan, "nenhuma boca do furo inclinado é um círculo perpendicular ao eixo — o furo do fio não tem de onde sair");
            int lo = round[0] && round[1] ? (c[0][2] <= c[1][2] ? 0 : 1) : round[0] ? 0 : 1, hi = 1 - lo;
            double[] d = Sub(c[hi], c[lo]);
            double len = Math.Abs(Dot(d, n));
            if (len < 0.1) return Fail(plan, "as duas bocas do furo inclinado estão no mesmo lugar");
            double[] dir = Dot(d, n) > 0 ? n : new[] { -n[0], -n[1], -n[2] };
            double off = Math.Sqrt(Math.Max(0, Dot(d, d) - len * len));
            if (off > r[lo] / 2)
                return Fail(plan, string.Format(pt, "o centro da outra boca está {0:0.##} mm fora do eixo do furo", off));

            // Furo, não pino: a normal (sai do material) aponta para o eixo, ao contrário do raio.
            if (seed.PointMm != null)
            {
                double[] rel = Sub(seed.PointMm, c[lo]);
                double along = Dot(rel, dir);
                double[] radial = { rel[0] - along * dir[0], rel[1] - along * dir[1], rel[2] - along * dir[2] };
                if (Dot(radial, seed.Normal) >= 0)
                    return Fail(plan, "a face clicada é de um pino (o material está do lado de dentro), não de um furo");
            }

            plan.TiltDir = dir;
            plan.CenterMm = c[lo];
            plan.EndMm = new[] { c[lo][0] + len * dir[0], c[lo][1] + len * dir[1], c[lo][2] + len * dir[2] };
            plan.AxisMinMm = 0;
            plan.AxisMaxMm = len;
            plan.SpanAMm = 2 * r[lo];
            plan.SpanBMm = 2 * r[hi];
            plan.WireDepthMm = len + 1.0;
            plan.WallIds = new List<int> { seed.Id };
            if (plan.MinSpanMm < 0.3)
                return Fail(plan, string.Format(pt, "furo inclinado estreito demais (Ø{0:0.##})", plan.MinSpanMm));
            return plan;
        }

        /// <summary>
        /// Raio do círculo pela caixa: um círculo de raio r perpendicular a n ocupa r·√(1−n_k²) para cada lado no eixo k.
        /// Falso se alguma direção não bater (elipse, círculo fora do plano perpendicular).
        /// </summary>
        private static bool CircleRadius(PocketEdge e, double[] n, out double r)
        {
            r = 0;
            int best = 0;
            for (int k = 1; k < 3; k++) if (n[k] * n[k] < n[best] * n[best]) best = k;
            double sb = Math.Sqrt(1 - n[best] * n[best]);
            if (sb < 1e-6) return false;
            r = (e.MaxMm[best] - e.MinMm[best]) / 2 / sb;
            if (r < 0.05) return false;
            for (int k = 0; k < 3; k++)
                if (Math.Abs((e.MaxMm[k] - e.MinMm[k]) / 2 - r * Math.Sqrt(Math.Max(0, 1 - n[k] * n[k]))) > CircleTolMm) return false;
            return true;
        }

        /// <summary>Raio aproximado de uma boca qualquer: a meia caixa na direção mais perpendicular ao eixo.</summary>
        private static double SpanRadius(PocketEdge e, double[] n)
        {
            int best = 0;
            for (int k = 1; k < 3; k++) if (n[k] * n[k] < n[best] * n[best]) best = k;
            return (e.MaxMm[best] - e.MinMm[best]) / 2 / Math.Sqrt(1 - n[best] * n[best]);
        }

        private const double CircleTolMm = 0.02;
        private static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        private static double[] Unit(double[] v) { double m = Math.Sqrt(Dot(v, v)); return new[] { v[0] / m, v[1] / m, v[2] / m }; }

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
