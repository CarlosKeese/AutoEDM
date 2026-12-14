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
        /// Alojamento passante com rebaixo cego na boca (14862.201, Carlos, 2026-12-14): cota do piso do rebaixo mais perto do
        /// fim do vão. Só as paredes que atravessam fecham; o rebaixo fica e o piso dele se estende sobre o vão. NaN = sem degrau.
        /// </summary>
        public double StepMm = double.NaN;
        public bool Stepped => !double.IsNaN(StepMm);
        /// <summary>Faixa do eixo que tem de ficar sem parede depois de fechar: o vão todo, ou do piso do rebaixo ao fim.</summary>
        public double CheckMinMm => Stepped ? Math.Max(AxisMinMm, Math.Min(StepMm, StepFarMm)) : AxisMinMm;
        public double CheckMaxMm => Stepped ? Math.Min(AxisMaxMm, Math.Max(StepMm, StepFarMm)) : AxisMaxMm;
        /// <summary>Fim do vão do lado oposto à boca (só com degrau).</summary>
        public double StepFarMm = double.NaN;
        /// <summary>
        /// Profundidade do furo do fio: da boca de cima até 1 mm além do lado de baixo do CORPO. Parar no fim das paredes
        /// (<see cref="DepthMm"/>) deixava o fundo do furo coincidindo com a face de baixo e a SE mantinha uma película
        /// (botão na 14862.100 e num alojamento Ø13,17 em Z, 2026-12-09: furo com 2 faces, cilindro + fundo).
        /// </summary>
        public double WireDepthMm;
        /// <summary>
        /// Furo redondo inclinado (eixo fora de X, Y e Z): direção unitária do eixo, da boca de baixo para a de cima. Fecha
        /// por tampão de superfícies (limite nas bocas + cópia da parede, costuradas e unidas ao corpo). O fio é vertical:
        /// <see cref="WireAxis"/> (espessura da placa), de <see cref="CenterMm"/> (abaixo da boca de baixo) a
        /// <see cref="EndMm"/> (acima da de cima); <see cref="Axis"/> fica -1 e <see cref="AxisMinMm"/>/<see cref="AxisMaxMm"/>
        /// são as cotas no eixo do fio. Os vãos são os Ø das bocas.
        /// </summary>
        public double[] TiltDir;
        public double[] EndMm;
        public int WireAxis = -1;
        /// <summary>As duas bocas do furo inclinado (caixas das arestas): os discos do tampão nascem nelas.</summary>
        public List<PocketEdge> Mouths;
        /// <summary>Maior Ø de fio que passa vertical pelas duas bocas (só no inclinado).</summary>
        public double MaxWireMm;
        /// <summary>Furo inclinado sem passagem vertical pelas duas bocas: o fio vai entre elas (atravessa aço).</summary>
        public bool WireBetween;
        /// <summary>A alternativa "entre as bocas", calculada sempre para furo inclinado (ver <see cref="PocketClosePlanner.FitWire"/>).</summary>
        public double[] BetweenCenterMm, BetweenEndMm;
        public double BetweenMaxWireMm;
        public bool Inclined => TiltDir != null;
        public double MinSpanMm => Math.Min(SpanAMm, SpanBMm);
        public string AxisName => Inclined ? "inclinado" : Axis < 0 ? "?" : "XYZ"[Axis].ToString();

        public string Describe()
        {
            if (!Ok) return Error;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            if (Inclined)
                return string.Format(pt, "furo inclinado Ø{0:0.##}/Ø{1:0.##}, eixo ({2:0.####}; {3:0.####}; {4:0.####}); fio em {5} de ({6:0.###}; {7:0.###}; {8:0.###}) a ({9:0.###}; {10:0.###}; {11:0.###}){13}, Ø máx. {12:0.##}",
                    SpanAMm, SpanBMm, TiltDir[0], TiltDir[1], TiltDir[2], "XYZ"[WireAxis], CenterMm[0], CenterMm[1], CenterMm[2], EndMm[0], EndMm[1], EndMm[2], MaxWireMm,
                    WireBetween ? " entre as bocas" : "");
            return string.Format(pt, "{0} parede(s), vão {1:0.##} × {2:0.##} mm, eixo {3} de {4:0.###} a {5:0.###} ({6:0.###} mm), centro ({7:0.###}; {8:0.###}; {9:0.###}){10}",
                WallIds.Count, SpanAMm, SpanBMm, AxisName, AxisMinMm, AxisMaxMm, DepthMm, CenterMm[0], CenterMm[1], CenterMm[2],
                Stepped ? string.Format(pt, "; rebaixo cego da boca fica (piso em {0:0.###})", StepMm) : "");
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

        /// <summary>
        /// Faixa de reserva quando a de 1 mm não fecha: contorno recortado com trechos estreitos (14862.201, Carlos à mão em
        /// 2026-12-14 com 0,1 mm). Com 1 mm as faixas de paredes vizinhas se encontravam: 36 paredes davam 28 faces.
        /// </summary>
        public const double ThinBandMm = 0.1;

        /// <summary>
        /// Uma face da espessura, paralela ao eixo: +1 = face interna da faixa, do lado do vão (paralela a uma parede plana, à
        /// distância da faixa, normal igual); -1 = face da faixa do lado errado (dentro do material: normal oposta, do outro
        /// lado da parede); 0 = não decide (face curva, ou sem parede plana que bata). A caixa do vão não serve para isso em
        /// contorno recortado: a faixa de um lóbulo passa da caixa encolhida (14862.201: 22 dentro e 6 "fora", 2026-12-14).
        /// </summary>
        /// <summary>
        /// Tampa da ponta da faixa: face plana paralela ao eixo cuja largura fora do eixo não passa da faixa. Nasce onde a
        /// parede passante encontra o rebaixo cego (14862.201: 6 tampas de 1 mm e 4 de 0,1 mm, 2026-12-14); não é parede do
        /// vão e não decide o lado.
        /// </summary>
        public static bool IsBandCap(PocketFace f, int ax, double bandMm)
        {
            if (f?.Normal == null || f.MinMm == null || f.MaxMm == null || f.AxisDir != null) return false;
            int a = (ax + 1) % 3, b = (ax + 2) % 3;
            const double tol = 0.02;
            return f.MaxMm[a] - f.MinMm[a] <= bandMm + tol && f.MaxMm[b] - f.MinMm[b] <= bandMm + tol;
        }

        public static int ClassifyBandFace(PocketFace f, IEnumerable<PocketFace> walls, double bandMm)
        {
            if (f?.Normal == null || f.MinMm == null || f.AxisDir != null) return 0;
            const double tol = 0.02;
            double[] pf = f.MidMm;
            foreach (PocketFace w in walls)
            {
                if (w?.Normal == null || w.MinMm == null || w.AxisDir != null) continue;
                double dot = f.Normal[0] * w.Normal[0] + f.Normal[1] * w.Normal[1] + f.Normal[2] * w.Normal[2];
                if (Math.Abs(dot) < 0.999) continue;
                double[] pw = w.MidMm;
                double off = w.Normal[0] * (pf[0] - pw[0]) + w.Normal[1] * (pf[1] - pw[1]) + w.Normal[2] * (pf[2] - pw[2]);
                if (dot > 0 && Math.Abs(off - bandMm) < tol) return 1;
                if (dot < 0 && Math.Abs(off + bandMm) < tol) return -1;
            }
            return 0;
        }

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
            if (seed.AxisDir != null && !IsPrincipal(seed.AxisDir)) return PlanInclined(plan, seed, bodyMinMm, bodyMaxMm);

            int ax = ChooseAxis(seed, bodyMinMm, bodyMaxMm, out string axisWhy);
            if (seed.AxisDir != null)   // furo redondo: o eixo é o da própria face
                return ax < 0 ? Fail(plan, axisWhy) : PlanOnAxis(plan, faces, seed, ax, bodyMinMm, bodyMaxMm, out _);

            // Parede plana: primeiro a espessura da peça (placa); se ali não sai alojamento, os outros eixos
            // perpendiculares à parede. Peça que não é placa (postiço alto da 14862.201, Carlos, 2026-12-14): o vão
            // atravessa pelo lado MAIS COMPRIDO e a espessura dava "topo ou fundo" e "abre para fora".
            PocketPlan best = null;
            int bestStage = -1;
            if (ax >= 0)
            {
                PocketPlan p = PocketOnAxis(faces, seed, ax, bodyMinMm, bodyMaxMm, out int stage);
                if (p.Ok) return p;
                best = p; bestStage = stage;
            }
            else best = Fail(new PocketPlan { SeedMinMm = seed.MinMm, SeedMaxMm = seed.MaxMm }, axisWhy);
            int thin = ThinAxis(bodyMinMm, bodyMaxMm);
            for (int k = 0; k < 3; k++)
            {
                if (k == thin || Math.Abs(seed.Normal[k]) >= WallTol) continue;
                PocketPlan p = PocketOnAxis(faces, seed, k, bodyMinMm, bodyMaxMm, out int stage);
                if (p.Ok) return p;
                // Só troca o motivo da espessura quando o outro eixo chegou mais longe (contorno fechado por dentro):
                // senão o chanfro, que é perpendicular a um dos outros eixos, ganharia um motivo que confunde.
                if (stage >= StageClosed && stage > bestStage && p.WallIds?.Count > 1) { best = p; bestStage = stage; }
            }
            return best;
        }

        /// <summary>Até onde uma tentativa chegou: parede/contorno (0) ou contorno fechado e longe da borda (1).</summary>
        private const int StageWalls = 0, StageClosed = 1;

        private static PocketPlan PocketOnAxis(IList<PocketFace> faces, PocketFace seed, int ax, double[] bodyMinMm, double[] bodyMaxMm, out int stage)
        {
            var plan = new PocketPlan { SeedMinMm = seed.MinMm, SeedMaxMm = seed.MaxMm };
            return PlanOnAxis(plan, faces, seed, ax, bodyMinMm, bodyMaxMm, out stage);
        }

        private static PocketPlan PlanOnAxis(PocketPlan plan, IList<PocketFace> faces, PocketFace seed, int ax, double[] bodyMinMm, double[] bodyMaxMm, out int stage)
        {
            stage = StageWalls;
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
            stage = StageClosed;

            plan.AxisMinMm = walls.Min(w => w.MinMm[ax]);
            plan.AxisMaxMm = walls.Max(w => w.MaxMm[ax]);
            if (walls.Any(w => Math.Abs(w.MinMm[ax] - plan.AxisMinMm) > SameLevelMm || Math.Abs(w.MaxMm[ax] - plan.AxisMaxMm) > SameLevelMm))
            {
                walls = ThroughWalls(plan, faces, walls, byEdge, ax, out string stepWhy);
                if (walls == null)
                    return Fail(plan, string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                        "as paredes não têm a mesma altura no eixo {0} (de {1:0.###} a {2:0.###}) e {3}",
                        "XYZ"[ax], plan.AxisMinMm, plan.AxisMaxMm, stepWhy));
                plan.WallIds = walls.Select(w => w.Id).ToList();
                plan.AxisMinMm = walls.Min(w => w.MinMm[ax]);
                plan.AxisMaxMm = walls.Max(w => w.MaxMm[ax]);
            }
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

            // Alojamento = material do lado de FORA das paredes: as normais apontam para o centro do vão. Votam todas as
            // paredes, pesadas pelo tamanho: num contorno recortado (H da 14862.201) a parede de um recorte aponta para fora
            // do centro, e só a clicada decidia errado.
            double vote = 0;
            foreach (PocketFace w in walls)
            {
                double[] mid = w.MidMm;
                double da = plan.CenterMm[a] - mid[a], db = plan.CenterMm[b] - mid[b];
                double len = Math.Sqrt(da * da + db * db);
                if (len < 1e-9) continue;
                double size = Math.Max(w.MaxMm[a] - w.MinMm[a], w.MaxMm[b] - w.MinMm[b]) + 0.01;
                vote += size * (w.Normal[a] * da + w.Normal[b] * db) / len;
            }
            if (vote <= 0)
                return Fail(plan, "a face clicada é de um ressalto (o material está do lado de dentro), não de um alojamento");

            if (plan.MinSpanMm <= 2 * BandMm + 0.5)
                return Fail(plan, string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                    "alojamento estreito demais ({0:0.##} mm) para a faixa de {1:0.#} mm", plan.MinSpanMm, BandMm));
            return plan;
        }

        /// <summary>
        /// Alojamento passante com rebaixo cego na boca (14862.201, à mão pelo Carlos em 2026-12-14): o vão atravessa, e na boca
        /// um rebaixo mais largo tem piso próprio. Fecha só o que atravessa; o rebaixo fica e o piso dele se estende. Os pisos
        /// (faces perpendiculares ao eixo, ligadas às paredes, entre as pontas) apontam para a boca; as paredes que chegam ao
        /// fim do outro lado são as do vão passante. Null = não é esse caso (motivo em <paramref name="why"/>).
        /// </summary>
        private static List<PocketFace> ThroughWalls(PocketPlan plan, IList<PocketFace> faces, List<PocketFace> walls,
            Dictionary<int, List<PocketFace>> byEdge, int ax, out string why)
        {
            why = null;
            double lo = plan.AxisMinMm, hi = plan.AxisMaxMm;
            var wallEdges = new HashSet<int>(walls.SelectMany(w => w.EdgeIds.Distinct()));
            List<PocketFace> floors = faces.Where(f => f.Normal != null && f.MinMm != null && f.EdgeIds != null &&
                                                       Math.Abs(f.Normal[ax]) > 0.99 &&
                                                       f.MinMm[ax] > lo + SameLevelMm && f.MaxMm[ax] < hi - SameLevelMm &&
                                                       f.EdgeIds.Any(wallEdges.Contains)).ToList();
            if (floors.Count == 0) { why = "não há piso de rebaixo entre elas — alojamento com degrau ou rebaixo lateral"; return null; }
            bool mouthLow = floors.All(f => f.Normal[ax] < 0);
            if (!mouthLow && !floors.All(f => f.Normal[ax] > 0)) { why = "há degraus virados para os dois lados"; return null; }
            double far = mouthLow ? hi : lo;
            var levels = floors.Select(f => (f.MinMm[ax] + f.MaxMm[ax]) / 2).ToList();

            var through = new List<PocketFace>();
            foreach (PocketFace w in walls)
            {
                double farEnd = mouthLow ? w.MaxMm[ax] : w.MinMm[ax];
                if (Math.Abs(farEnd - far) <= SameLevelMm) { through.Add(w); continue; }
                // Parede do rebaixo: tem de parar num piso.
                if (!levels.Any(l => Math.Abs(farEnd - l) <= SameLevelMm)) { why = "uma parede para fora de um piso — alojamento com degrau ou rebaixo lateral"; return null; }
            }
            if (through.Count == 0) { why = "nenhuma parede atravessa até o fim — é um alojamento cego"; return null; }
            var ids = new HashSet<int>(through.Select(w => w.Id));
            int shared = byEdge.Count(kv => kv.Value.Count(f => ids.Contains(f.Id)) >= 2);
            if (through.Count > 1 && shared < through.Count) { why = "o contorno do que atravessa não fecha"; return null; }

            plan.StepMm = mouthLow ? levels.Max() : levels.Min();   // o piso mais perto do fim
            plan.StepFarMm = far;
            return through;
        }

        /// <summary>O eixo é X, Y ou Z (dentro de <see cref="AxisAlignTol"/>)?</summary>
        public static bool IsPrincipal(double[] dir) => dir != null && dir.Any(v => Math.Abs(v) > AxisAlignTol);

        /// <summary>
        /// Furo redondo inclinado (15428.102 e o bloco de teste do Carlos, 2026-12-10). Fecha pelo tampão de superfícies
        /// (as bocas viram fundos planos rente às arestas da parede). O fio da WEDM é VERTICAL — na direção da espessura da
        /// placa, não no eixo do furo (Carlos, processo manual na Peça1: furo Ø4 em Z no meio da sobreposição dos dois fundos
        /// vistos de cima, do fundo de baixo até sair no de cima). O centro é o meio da sobreposição das caixas das bocas no
        /// plano perpendicular ao fio; o Ø máximo sai das elipses inscritas nessas caixas (<see cref="WireFits"/>).
        /// </summary>
        /// <summary>Eixo principal (0 = X, 1 = Y, 2 = Z) de maior componente da direção.</summary>
        public static int NearestAxis(double[] dir)
        {
            int k = 0;
            for (int i = 1; i < 3; i++) if (Math.Abs(dir[i]) > Math.Abs(dir[k])) k = i;
            return k;
        }

        /// <summary>Eixo principal em que as duas bocas somam a menor extensão (o das faces onde estão); empate (até
        /// 0,05 mm) fica com o eixo mais perto do eixo do furo.</summary>
        public static int MouthAxis(IList<PocketEdge> mouths, double[] axisDir)
        {
            int near = NearestAxis(axisDir), best = near;
            double Ext(int k) => mouths.Sum(m => m.MaxMm[k] - m.MinMm[k]);
            for (int k = 0; k < 3; k++)
                if (Ext(k) < Ext(best) - 0.05) best = k;
            return best;
        }

        private static PocketPlan PlanInclined(PocketPlan plan, PocketFace seed, double[] bodyMinMm, double[] bodyMaxMm)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            double[] n = Unit(seed.AxisDir);
            List<PocketEdge> mouths = seed.Edges ?? new List<PocketEdge>();
            if (mouths.Count != 2)
                return Fail(plan, $"o furo inclinado tem {mouths.Count} aresta(s), e não as 2 bocas — o tampão só fecha furo inclinado com duas bocas");
            if (mouths.Any(m => m.MinMm == null)) return Fail(plan, "as bocas do furo inclinado não puderam ser medidas");

            // O fio vai no eixo em que as duas bocas são mais achatadas: as faces onde elas estão (numa placa, a espessura).
            // Vale também para furo deitado além de 45°. O eixo mais fino do corpo errava: o GetRange é folgado e, num bloco
            // 56,9 × 27,8 × 25,4, deu Y para um furo que atravessa em Z (2026-12-10).
            int t = MouthAxis(mouths, n), a = (t + 1) % 3, b = (t + 2) % 3;
            double[][] c = { mouths[0].MidMm, mouths[1].MidMm };
            int lo = c[0][t] <= c[1][t] ? 0 : 1, hi = 1 - lo;
            PocketEdge low = mouths[lo], high = mouths[hi];
            double[] d = Sub(c[hi], c[lo]);
            double len = Math.Abs(Dot(d, n));
            if (len < 0.1) return Fail(plan, "as duas bocas do furo inclinado estão no mesmo lugar");
            double[] dir = Dot(d, n) > 0 ? n : new[] { -n[0], -n[1], -n[2] };
            double[] r = { SpanRadius(mouths[0], n), SpanRadius(mouths[1], n) };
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

            // Passagem vertical: sobreposição das bocas vistas pelo eixo do fio.
            double a0 = Math.Max(low.MinMm[a], high.MinMm[a]), a1 = Math.Min(low.MaxMm[a], high.MaxMm[a]);
            double b0 = Math.Max(low.MinMm[b], high.MinMm[b]), b1 = Math.Min(low.MaxMm[b], high.MaxMm[b]);
            var wire = new double[3];
            double rMax = 0;
            if (a1 - a0 >= 0.3 && b1 - b0 >= 0.3)
            {
                wire[a] = (a0 + a1) / 2;
                wire[b] = (b0 + b1) / 2;
                for (double step = 1; step > 0.001; step /= 2)
                    while (WireFits(mouths, a, b, wire[a], wire[b], rMax + step)) rMax += step;
            }
            wire[t] = low.MinMm[t];

            plan.TiltDir = dir;
            plan.WireAxis = t;
            plan.Mouths = mouths.ToList();
            plan.MaxWireMm = 2 * rMax;
            plan.CenterMm = wire;
            plan.EndMm = (double[])wire.Clone();
            plan.EndMm[t] = high.MaxMm[t];
            plan.AxisMinMm = low.MinMm[t];
            plan.AxisMaxMm = high.MaxMm[t];
            plan.SpanAMm = 2 * r[lo];
            plan.SpanBMm = 2 * r[hi];
            plan.WireDepthMm = plan.DepthMm + 0.5;

            // Alternativa "entre as bocas": o fio fura vertical no meio do eixo do furo e corta aço fora do tampão.
            // Furar vertical é mais fácil que inclinado (Carlos, 2026-12-10). Atravessa o corpo todo na espessura, de
            // fora a fora, e o Ø máximo é o do furo fechado. Vale sem sobreposição e quando o Ø pedido não cabe nela.
            var between = new double[3];
            between[a] = (c[lo][a] + c[hi][a]) / 2;
            between[b] = (c[lo][b] + c[hi][b]) / 2;
            between[t] = bodyMinMm != null ? Math.Min(bodyMinMm[t], low.MinMm[t]) : low.MinMm[t];
            plan.BetweenCenterMm = between;
            plan.BetweenEndMm = (double[])between.Clone();
            plan.BetweenEndMm[t] = bodyMaxMm != null ? Math.Max(bodyMaxMm[t], high.MaxMm[t]) : high.MaxMm[t];
            plan.BetweenMaxWireMm = 2 * Math.Min(r[0], r[1]);
            if (plan.MaxWireMm < 0.3) UseBetween(plan);
            plan.WallIds = new List<int> { seed.Id };
            if (plan.MaxWireMm < 0.3)
                return Fail(plan, string.Format(pt, "a passagem vertical pelo furo inclinado é estreita demais (Ø{0:0.##})", plan.MaxWireMm));
            return plan;
        }

        /// <summary>
        /// O círculo de raio <paramref name="rMm"/> em (pa; pb) cabe nas duas bocas vistas pelo eixo do fio? Cada boca é a
        /// elipse inscrita na caixa dela (exata quando o furo inclina num plano principal); teste conservador pelo canto do
        /// quadrado que envolve o círculo.
        /// </summary>
        public static bool WireFits(IList<PocketEdge> mouths, int a, int b, double pa, double pb, double rMm)
        {
            foreach (PocketEdge m in mouths)
            {
                double sa = (m.MaxMm[a] - m.MinMm[a]) / 2, sb = (m.MaxMm[b] - m.MinMm[b]) / 2;
                if (sa <= rMm || sb <= rMm) return false;
                double ea = (Math.Abs(pa - (m.MinMm[a] + m.MaxMm[a]) / 2) + rMm) / sa;
                double eb = (Math.Abs(pb - (m.MinMm[b] + m.MaxMm[b]) / 2) + rMm) / sb;
                if (ea * ea + eb * eb > 1) return false;
            }
            return true;
        }

        /// <summary>Raio aproximado de uma boca qualquer: a meia caixa na direção mais perpendicular ao eixo.</summary>
        private static double SpanRadius(PocketEdge e, double[] n)
        {
            int best = 0;
            for (int k = 1; k < 3; k++) if (n[k] * n[k] < n[best] * n[best]) best = k;
            return (e.MaxMm[best] - e.MinMm[best]) / 2 / Math.Sqrt(1 - n[best] * n[best]);
        }

        private static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        private static double[] Unit(double[] v) { double m = Math.Sqrt(Dot(v, v)); return new[] { v[0] / m, v[1] / m, v[2] / m }; }

        private static void UseBetween(PocketPlan plan)
        {
            plan.WireBetween = true;
            plan.CenterMm = (double[])plan.BetweenCenterMm.Clone();
            plan.EndMm = (double[])plan.BetweenEndMm.Clone();
            plan.MaxWireMm = plan.BetweenMaxWireMm;
            plan.WireDepthMm = plan.EndMm[plan.WireAxis] - plan.CenterMm[plan.WireAxis] + 0.5;
        }

        /// <summary>
        /// Furo inclinado: se o Ø pedido não passa pela sobreposição das bocas, o fio vai entre elas (Carlos, 2026-12-10:
        /// sobreposição de Ø2,2 recusou um fio Ø2). Chamar antes de <see cref="CheckHole"/>. true = trocou.
        /// </summary>
        public static bool FitWire(PocketPlan plan, double diameterMm)
        {
            if (plan == null || !plan.Ok || !plan.Inclined || plan.WireBetween || plan.BetweenCenterMm == null) return false;
            if (diameterMm <= plan.MaxWireMm - 0.2) return false;
            UseBetween(plan);
            return true;
        }

        /// <summary>Ø do furo do fio cabe no alojamento? null = sim; senão o motivo.</summary>
        public static string CheckHole(PocketPlan plan, double diameterMm)
        {
            if (diameterMm <= 0) return "Ø do furo tem de ser maior que zero";
            if (plan.Ok && plan.Inclined)
                return diameterMm > plan.MaxWireMm - 0.2
                    ? string.Format(CultureInfo.GetCultureInfo("pt-BR"), plan.WireBetween
                        ? "o furo Ø{0:0.##} é maior que o furo inclinado fechado (Ø máx. {1:0.##})"
                        : "o furo Ø{0:0.##} não passa vertical pelas bocas do furo inclinado (Ø máx. {1:0.##})", diameterMm, plan.MaxWireMm - 0.2)
                    : null;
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
