using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AutoEDM.Drawing
{
    /// <summary>Aresta circular (círculo inteiro ou arco) de uma face, no modelo (mm).</summary>
    public sealed class CircleEdge
    {
        public double[] Center { get; set; }
        public double[] Axis { get; set; }
        public double Radius { get; set; }
        /// <summary>Círculo fechado (<c>Edge.IsClosed</c>): furo tem, canto de bolsão (arco) não.</summary>
        public bool Closed { get; set; }
    }

    /// <summary>Uma face como o Solid Edge a descreve (mm), antes de decidir o que ela é na peça torneada.</summary>
    public sealed class TurnedFaceSample
    {
        public int Id { get; set; }
        public RevolvedKind Kind { get; set; }
        /// <summary>Cilindro/cone/toro: direção (unitária ou não) e um ponto do eixo próprio (mm).</summary>
        public double[] Axis { get; set; }
        public double[] AxisOrigin { get; set; }
        /// <summary>Cilindro: raio (mm).</summary>
        public double Radius { get; set; }
        public double[] PlaneNormal { get; set; }
        public double[] PlaneRoot { get; set; }
        public double HalfAngleDeg { get; set; }
        public double MinorRadius { get; set; }
        public double MajorRadius { get; set; }
        public List<CircleEdge> Circles { get; } = new List<CircleEdge>();
        /// <summary>Pontas das arestas (mm): dão o trecho do eixo que um chato ocupa.</summary>
        public List<double[]> EdgePoints { get; } = new List<double[]>();
        /// <summary>
        /// Arestas fechadas de qualquer tipo (círculo, curva de sela do furo radial no Ø de fora); −1 = não lido.
        /// Furo tem; arredondamento de aresta reta (fundo de bolsão) não.
        /// </summary>
        public int ClosedEdges { get; set; } = -1;
        /// <summary>Ponto e normal no meio da face (a normal sai do MATERIAL).</summary>
        public double[] MidPoint { get; set; }
        public double[] MidNormal { get; set; }
        public string StyleName { get; set; }
        public Color? Color { get; set; }
    }

    /// <summary>
    /// Decide o que cada face é na peça torneada (Carlos, 2026-12-08, peça 14862.100):
    /// <list type="bullet">
    /// <item>concêntrica ao eixo (cilindro/cone/toro no eixo; plano perpendicular com aresta circular no eixo) =
    /// perfil de torno, nos dois modos;</item>
    /// <item>CDT, sem eixo Y: plano paralelo ao eixo = chato/rasgo; furo axial (cilindro paralelo com círculo fechado,
    /// voltado para dentro) em qualquer raio; furo radial cuja linha passa pelo centro; fundo/canto de fresamento
    /// na face (C+X);</item>
    /// <item>o resto (plano inclinado, superfície livre, furo radial deslocado, furo inclinado) = fora dos limites do CDT.</item>
    /// </list>
    /// No modo Torno tudo que não é perfil vai para <see cref="TurnedProfile.Ignored"/>, sem recusar a peça.
    /// Puro (sem COM): testável com amostras montadas à mão.
    /// </summary>
    public static class TurnedFaceClassifier
    {
        private const double AxisTol = 1e-4;     // paralelismo (cos)
        private const double PerpTol = 1e-3;     // perpendicularidade (cos)
        private const double PointTolMm = 0.01;
        private const double EndTolMm = 0.05;

        public static TurnedProfile Classify(IList<TurnedFaceSample> raw, FinishCatalog catalog, TurningMode mode)
        {
            if (catalog == null) catalog = new FinishCatalog();
            var p = new TurnedProfile { Mode = mode };

            // Eixo: o do MAIOR cilindro (o Ø de fora). O primeiro cilindro que aparece pode ser um furo fora do centro.
            TurnedFaceSample seed = raw.Where(r => r.Kind == RevolvedKind.Cylinder && r.Axis != null && r.AxisOrigin != null)
                                       .OrderByDescending(RadiusOf).FirstOrDefault()
                                 ?? raw.FirstOrDefault(r => r.Axis != null && r.AxisOrigin != null && r.Kind != RevolvedKind.Plane);
            if (seed == null)
            {
                p.Rejected.Add("nenhuma face cilíndrica, cônica ou toroidal — não é peça torneada");
                return p;
            }
            // Sentido estável: componente dominante positivo. Senão o Z do eixo sairia invertido
            // conforme a face que por acaso veio primeiro (cone dá +Z, cilindro dá −Z nesta peça).
            double[] dir = Normalize(seed.Axis);
            int dom = Math.Abs(dir[0]) >= Math.Abs(dir[1]) && Math.Abs(dir[0]) >= Math.Abs(dir[2]) ? 0
                    : Math.Abs(dir[1]) >= Math.Abs(dir[2]) ? 1 : 2;
            if (dir[dom] < 0) dir = new[] { -dir[0], -dir[1], -dir[2] };
            p.AxisDir = dir;
            p.AxisPoint = seed.AxisOrigin;
            p.RefDir = RefDirFor(dir);

            var outside = new List<string>();          // vira OutOfLimits (CDT) ou Ignored (torno)
            var pendingPlanes = new List<TurnedFaceSample>();
            var axial = new List<TurnedFaceSample>();
            var radial = new List<TurnedFaceSample>();

            // 1) perfil: revolução no eixo e planos perpendiculares com aresta circular no eixo
            foreach (TurnedFaceSample r in raw)
            {
                switch (r.Kind)
                {
                    case RevolvedKind.Plane:
                    {
                        if (r.PlaneNormal == null || r.PlaneRoot == null) { outside.Add(Describe(r, "plano sem normal")); break; }
                        double c = Math.Abs(Dot(Normalize(r.PlaneNormal), dir));
                        if (c < AxisTol)
                        {
                            FlatFace flat = ToFlat(r, p);
                            flat.Finish = catalog.Resolve(r.StyleName, r.Color);
                            p.Flats.Add(flat);
                        }
                        else if (Math.Abs(c - 1) <= AxisTol) pendingPlanes.Add(r);   // decidido depois das faces de revolução
                        else outside.Add(Describe(r, "plano inclinado em relação ao eixo (saída ou ângulo)"));
                        break;
                    }
                    case RevolvedKind.Cylinder:
                    case RevolvedKind.Cone:
                    case RevolvedKind.Torus:
                    {
                        if (r.Axis == null || r.AxisOrigin == null) { outside.Add(Describe(r, "sem eixo legível")); break; }
                        double c = Math.Abs(Dot(Normalize(r.Axis), dir));
                        if (Math.Abs(c - 1) <= AxisTol)
                        {
                            if (DistToAxis(r.AxisOrigin, p) > PointTolMm) axial.Add(r);
                            else if (Concentric(r, p).Count == 0) outside.Add(Describe(r, "face de revolução sem aresta circular no eixo"));
                            else AddProfile(r, p, catalog);
                        }
                        else if (c <= PerpTol) radial.Add(r);
                        else outside.Add(Describe(r, r.ClosedEdges == 0 ? "superfície curva inclinada (parede com saída)" : "furo inclinado em relação ao eixo da peça"));
                        break;
                    }
                    default:
                        outside.Add(Describe(r, "superfície que não é de revolução (livre)"));
                        break;
                }
            }

            // Plano perpendicular é perfil só na altura onde termina uma face de revolução no eixo (encosto, ponta).
            // Ter arco no Ø de fora não basta: fundo de rasgo radial e degrau de chato também têm (14862.100,
            // z = 0,1 e z = 7). Os outros são fundo de furo ou de bolsão.
            var stations = p.Faces.SelectMany(f => new[] { f.Z0, f.Z1 }).ToList();
            foreach (TurnedFaceSample r in pendingPlanes.ToList())
            {
                double z = AxialZ(r.PlaneRoot, p);
                if (stations.Any(s => Math.Abs(s - z) < PointTolMm))
                {
                    AddProfile(r, p, catalog);
                    pendingPlanes.Remove(r);
                }
            }

            double zMin = p.ZMin, zMax = p.ZMax;

            // 2) furos axiais: faces paralelas fora do centro, agrupadas pela linha do eixo
            foreach (var g in axial.GroupBy(r => AxialKey(r.AxisOrigin, p)))
            {
                List<TurnedFaceSample> faces = g.ToList();
                bool hole = faces.Any(r => r.Kind == RevolvedKind.Cylinder && r.Circles.Any(c => c.Closed) && FacesOwnAxis(r) == false);
                if (!hole)
                {
                    foreach (TurnedFaceSample r in faces) p.FaceMilled.Add(Describe(r, "parede curva de fresamento na face (C+X)"));
                    continue;
                }
                p.Holes.Add(AxialHole(faces, p, catalog, zMin, zMax));
            }

            // 3) furos radiais: eixo perpendicular; só os que passam pelo centro (sem eixo Y)
            var radialThrough = new List<TurnedFaceSample>();
            foreach (TurnedFaceSample r in radial)
            {
                if (r.ClosedEdges == 0)
                    p.FaceMilled.Add(Describe(r, "arredondamento de aresta reta (fresa de ponta)"));
                else if (LineDistanceToAxis(r.AxisOrigin, Normalize(r.Axis), p) > PointTolMm)
                    outside.Add(Describe(r, "furo radial fora do centro (precisaria de eixo Y)"));
                else if (r.Kind == RevolvedKind.Torus || FacesOwnAxis(r) != false)
                    outside.Add(Describe(r, "saliência/arredondamento radial"));
                else radialThrough.Add(r);
            }
            foreach (var g in radialThrough.GroupBy(r => RadialKey(r, p)))
                p.Holes.Add(RadialHole(g.ToList(), p, catalog));

            // 4) planos perpendiculares que sobraram: fundo de furo axial ou de fresamento na face
            foreach (TurnedFaceSample r in pendingPlanes)
            {
                CdtHole owner = r.Circles.Count == 0 ? null
                    : p.Holes.FirstOrDefault(h => !h.Radial && r.Circles.All(c => DistToHoleAxis(c.Center, h, p) < 0.02));
                if (owner != null) owner.FaceIds.Add(r.Id);
                else p.FaceMilled.Add(Describe(r, $"fundo de fresamento na face em Z={N(AxialZ(r.PlaneRoot, p))}"));
            }

            p.OutOfLimits.AddRange(outside);

            if (mode == TurningMode.Lathe)
            {
                // Torno: só o concêntrico ao eixo; o resto não é cotado (nem recusa a peça).
                FlatFace facing = p.Flats.Where(f => f.Offset > 0).OrderBy(f => f.Id).FirstOrDefault()
                                  ?? p.Flats.OrderBy(f => f.Id).FirstOrDefault();
                if (facing != null) p.PreferredView = facing.Normal;
                p.Ignored.AddRange(p.Flats.Select(f => $"face {f.Id} (Plane): chato a {N(f.Distance)} mm do eixo"));
                p.Ignored.AddRange(p.Holes.Select(h => h.ToString()));
                p.Ignored.AddRange(p.FaceMilled);
                p.Ignored.AddRange(p.OutOfLimits);
                p.Flats.Clear(); p.Holes.Clear(); p.FaceMilled.Clear(); p.OutOfLimits.Clear();
            }

            if (p.Faces.Count == 0)
                p.Rejected.Add("nenhuma face de revolução no eixo da peça");
            return p;
        }

        // ------------------------------------------------------------------ perfil

        private static void AddProfile(TurnedFaceSample r, TurnedProfile p, FinishCatalog catalog)
        {
            RevolvedFace f = ToAxisFrame(r, p);
            f.Finish = catalog.Resolve(r.StyleName, r.Color);
            p.Faces.Add(f);
        }

        /// <summary>Arestas circulares centradas no eixo da peça e perpendiculares a ele: (z, r) no sistema do eixo.</summary>
        private static List<double[]> Concentric(TurnedFaceSample r, TurnedProfile p) =>
            r.Circles.Where(c => c.Center != null && c.Axis != null &&
                                 Math.Abs(Math.Abs(Dot(Normalize(c.Axis), p.AxisDir)) - 1) <= AxisTol &&
                                 DistToAxis(c.Center, p) <= PointTolMm)
                     .Select(c => new[] { AxialZ(c.Center, p), c.Radius }).ToList();

        /// <summary>
        /// Plano PARALELO ao eixo = chato (normal perpendicular ao eixo). A normal vem do meio da face (sai do
        /// material); sem ela, a do plano.
        /// </summary>
        private static FlatFace ToFlat(TurnedFaceSample r, TurnedProfile p)
        {
            double[] n = Normalize(r.MidNormal ?? r.PlaneNormal);
            var f = new FlatFace
            {
                Id = r.Id, Normal = n, StyleName = r.StyleName,
                Offset = Dot(Sub(r.PlaneRoot, p.AxisPoint), n),
            };
            if (r.EdgePoints.Count > 0)
            {
                f.Z0 = r.EdgePoints.Min(q => AxialZ(q, p));
                f.Z1 = r.EdgePoints.Max(q => AxialZ(q, p));
            }
            return f;
        }

        private static RevolvedFace ToAxisFrame(TurnedFaceSample r, TurnedProfile p)
        {
            var f = new RevolvedFace
            {
                Id = r.Id, Kind = r.Kind, StyleName = r.StyleName,
                HalfAngleDeg = r.HalfAngleDeg, MinorRadius = r.MinorRadius, MajorRadius = r.MajorRadius,
            };
            if (r.Kind == RevolvedKind.Torus) f.CenterZ = AxialZ(r.AxisOrigin, p);

            // Pontas pelas arestas circulares NO EIXO (as de furo axial ou rasgo que cortam a face não contam).
            List<double[]> ends = Concentric(r, p);

            if (r.Kind == RevolvedKind.Plane)
            {
                double z = AxialZ(r.PlaneRoot, p);
                f.Z0 = f.Z1 = z;
                if (ends.Count == 0) { f.R0 = 0; f.R1 = 0; }
                else if (ends.Count == 1) { f.R0 = 0; f.R1 = ends[0][1]; }
                else { f.R0 = ends.Min(e => e[1]); f.R1 = ends.Max(e => e[1]); }
                if (r.MidNormal != null)
                {
                    double along = Dot(r.MidNormal, p.AxisDir);
                    f.AxialFacing = along > 1e-6 ? 1 : along < -1e-6 ? -1 : 0;
                }
            }
            else
            {
                double[] lo = ends.OrderBy(e => e[0]).First();
                double[] hi = ends.OrderBy(e => e[0]).Last();
                f.Z0 = lo[0]; f.R0 = lo[1];
                f.Z1 = hi[0]; f.R1 = hi[1];
                if (r.Kind == RevolvedKind.Cylinder) { double rr = (f.R0 + f.R1) / 2; f.R0 = f.R1 = rr; }
            }

            // Eixo ou furo: a normal (que sai do material) aponta para longe do eixo?
            if (r.Kind != RevolvedKind.Plane && r.MidPoint != null && r.MidNormal != null)
            {
                double[] radialV = RadialVector(r.MidPoint, p);
                f.External = Dot(radialV, r.MidNormal) >= 0;
            }
            return f;
        }

        // ------------------------------------------------------------------ furos do CDT

        private static CdtHole AxialHole(List<TurnedFaceSample> faces, TurnedProfile p, FinishCatalog catalog, double zMin, double zMax)
        {
            TurnedFaceSample main = faces.Where(r => r.Kind == RevolvedKind.Cylinder).OrderByDescending(RadiusOf).First();
            var h = new CdtHole { Radial = false, Point = main.AxisOrigin, Dir = p.AxisDir };
            foreach (double d in faces.Where(r => r.Kind == RevolvedKind.Cylinder).Select(r => Math.Round(2 * RadiusOf(r), 3)).Distinct().OrderByDescending(d => d))
            {
                h.Diameters.Add(d);
                // trecho do eixo das faces deste Ø (círculos das pontas): 5,05 do rebaixo Ø13 no 14862.100
                var dz = faces.Where(r => r.Kind == RevolvedKind.Cylinder && Math.Abs(2 * RadiusOf(r) - d) < 0.002)
                              .SelectMany(r => r.Circles).Where(c => c.Center != null).Select(c => AxialZ(c.Center, p)).ToList();
                // chanfro de entrada (cone mais largo que este Ø, encostado numa ponta) conta na profundidade:
                // o desenhista mede da face da peça (5,05 = 4,65 + 0,4 no 14862.100, Carlos)
                if (dz.Count > 1)
                {
                    double lo = dz.Min(), hi = dz.Max();
                    foreach (TurnedFaceSample cone in faces.Where(r => r.Kind == RevolvedKind.Cone && r.Circles.Count > 1 &&
                                                                       r.Circles.All(c => c.Center != null && c.Radius >= d / 2 - 0.001)))
                    {
                        var cz = cone.Circles.Select(c => AxialZ(c.Center, p)).ToList();
                        if (cz.Any(z => Math.Abs(z - lo) < 0.01) || cz.Any(z => Math.Abs(z - hi) < 0.01))
                        { lo = Math.Min(lo, cz.Min()); hi = Math.Max(hi, cz.Max()); }
                    }
                    h.DiameterDepths.Add(hi - lo);
                }
                else h.DiameterDepths.Add(0);
            }
            double[] v = RadialVector(main.AxisOrigin, p);
            h.AxisDistance = Math.Sqrt(Dot(v, v));
            h.AngleDeg = AngleOf(v, p);
            var zs = faces.SelectMany(r => r.Circles).Where(c => c.Center != null).Select(c => AxialZ(c.Center, p)).ToList();
            h.Z0 = zs.Count > 0 ? zs.Min() : 0;
            h.Z1 = zs.Count > 0 ? zs.Max() : 0;
            h.DrillTip = faces.Any(r => r.Kind == RevolvedKind.Cone && r.Circles.Count == 1);
            bool atMin = Math.Abs(h.Z0 - zMin) < EndTolMm, atMax = Math.Abs(h.Z1 - zMax) < EndTolMm;
            h.Through = atMin && atMax;
            h.EntrySide = h.Through ? 0 : atMin ? -1 : atMax ? 1 : 0;
            h.FaceIds.AddRange(faces.Select(r => r.Id));
            h.Finish = catalog.Resolve(main.StyleName, main.Color);
            return h;
        }

        private static CdtHole RadialHole(List<TurnedFaceSample> faces, TurnedProfile p, FinishCatalog catalog)
        {
            TurnedFaceSample main = faces.Where(r => r.Kind == RevolvedKind.Cylinder).OrderByDescending(RadiusOf).FirstOrDefault() ?? faces[0];
            double[] d = Normalize(main.Axis);
            double z = AxialZ(main.AxisOrigin, p);
            // A entrada no Ø de fora é curva de sela (sem círculo); círculo só no fundo (antes da ponta) ou num
            // rebaixo. Distâncias com sinal, ao longo do eixo do furo, dos centros desses círculos ao eixo da peça.
            var s = faces.SelectMany(r => r.Circles).Where(c => c.Center != null)
                         .Select(c => Dot(RadialVector(c.Center, p), d)).ToList();
            bool tip = faces.Any(r => r.Kind == RevolvedKind.Cone && r.Circles.Count == 1);
            // sentido para FORA: pelo meio da parede do furo (sem círculo nenhum, pelo ponto do meio da face)
            double side = s.Count > 0 ? s.Average()
                        : main.MidPoint != null ? Dot(RadialVector(main.MidPoint, p), d) : 1;
            if (side < 0) { d = new[] { -d[0], -d[1], -d[2] }; s = s.Select(x => -x).ToList(); }
            double rOut = p.Faces.Where(f => f.External && f.Kind == RevolvedKind.Cylinder && f.Z0 - EndTolMm <= z && z <= f.Z1 + EndTolMm)
                                 .Select(f => f.RMax).DefaultIfEmpty(p.RMax).Max();
            bool blind = tip || s.Any(x => x > PointTolMm);
            var h = new CdtHole
            {
                Radial = true, Dir = d, Z0 = z,
                AngleDeg = AngleOf(d, p),
                RIn = blind ? Math.Max(0, s.Where(x => x > PointTolMm).DefaultIfEmpty(0).Min()) : 0,
                ROut = rOut,
                Through = !blind,
                DrillTip = tip,
            };
            if (h.Through) h.RIn = -rOut;   // atravessa: de um lado ao outro
            h.Z1 = h.Z0;
            h.Point = Add(p.AxisPoint, Mul(p.AxisDir, h.Z0));
            foreach (double dd in faces.Where(r => r.Kind == RevolvedKind.Cylinder).Select(r => Math.Round(2 * RadiusOf(r), 3)).Distinct().OrderByDescending(x => x))
                h.Diameters.Add(dd);
            h.FaceIds.AddRange(faces.Select(r => r.Id));
            h.Finish = catalog.Resolve(main.StyleName, main.Color);
            return h;
        }

        /// <summary>
        /// A normal no meio da face aponta para longe do eixo PRÓPRIO dela (true = saliência), para ele (false = furo)
        /// ou não dá para saber (null).
        /// </summary>
        private static bool? FacesOwnAxis(TurnedFaceSample r)
        {
            if (r.MidPoint == null || r.MidNormal == null || r.Axis == null || r.AxisOrigin == null) return null;
            double[] a = Normalize(r.Axis);
            double[] v = Sub(r.MidPoint, r.AxisOrigin);
            double t = Dot(v, a);
            double[] radialV = { v[0] - t * a[0], v[1] - t * a[1], v[2] - t * a[2] };
            return Dot(radialV, r.MidNormal) >= 0;
        }

        private static string AxialKey(double[] originMm, TurnedProfile p)
        {
            double[] v = RadialVector(originMm, p);
            double x = Dot(v, p.RefDir), y = Dot(v, Cross(p.AxisDir, p.RefDir));
            return Math.Round(x, 2).ToString(CultureInfo.InvariantCulture) + ";" + Math.Round(y, 2).ToString(CultureInfo.InvariantCulture);
        }

        private static string RadialKey(TurnedFaceSample r, TurnedProfile p)
        {
            double z = AxialZ(r.AxisOrigin, p);
            double a = AngleOf(Normalize(r.Axis), p) % 180.0;
            if (a > 179.95) a = 0;
            return Math.Round(z, 2).ToString(CultureInfo.InvariantCulture) + "@" + Math.Round(a, 1).ToString(CultureInfo.InvariantCulture);
        }

        private static double DistToHoleAxis(double[] ptMm, CdtHole h, TurnedProfile p)
        {
            double[] v = Sub(ptMm, h.Point);
            double t = Dot(v, p.AxisDir);
            double[] w = { v[0] - t * p.AxisDir[0], v[1] - t * p.AxisDir[1], v[2] - t * p.AxisDir[2] };
            return Math.Sqrt(Dot(w, w));
        }

        /// <summary>Distância entre a linha (ponto, direção) e o eixo da peça (mm).</summary>
        private static double LineDistanceToAxis(double[] ptMm, double[] d, TurnedProfile p)
        {
            double[] n = Cross(d, p.AxisDir);
            double len = Math.Sqrt(Dot(n, n));
            if (len < 1e-9) return DistToAxis(ptMm, p);
            return Math.Abs(Dot(Sub(ptMm, p.AxisPoint), n)) / len;
        }

        /// <summary>Ângulo (graus, 0–360) do vetor em torno do eixo, a partir de <see cref="TurnedProfile.RefDir"/>.</summary>
        internal static double AngleOf(double[] v, TurnedProfile p)
        {
            double x = Dot(v, p.RefDir), y = Dot(v, Cross(p.AxisDir, p.RefDir));
            double a = Math.Atan2(y, x) * 180.0 / Math.PI;
            if (a < 0) a += 360.0;
            if (a > 359.95) a = 0;
            return a;
        }

        /// <summary>C = 0°: o eixo do modelo mais perpendicular ao da peça, projetado no plano da ponta.</summary>
        private static double[] RefDirFor(double[] axis)
        {
            double[][] world = { new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 } };
            double[] w = world.OrderBy(e => Math.Abs(Dot(e, axis))).First();
            double t = Dot(w, axis);
            return Normalize(new[] { w[0] - t * axis[0], w[1] - t * axis[1], w[2] - t * axis[2] });
        }

        // ------------------------------------------------------------------ vetores

        private static double RadiusOf(TurnedFaceSample r) =>
            r.Radius > 0 ? r.Radius : (r.Circles.Count > 0 ? r.Circles.Max(c => c.Radius) : 0);

        private static string Describe(TurnedFaceSample r, string why) => $"face {r.Id} ({r.Kind}): {why}";

        internal static double AxialZ(double[] ptMm, TurnedProfile p) => Dot(Sub(ptMm, p.AxisPoint), p.AxisDir);

        private static double DistToAxis(double[] ptMm, TurnedProfile p)
        {
            double[] v = RadialVector(ptMm, p);
            return Math.Sqrt(Dot(v, v));
        }

        private static double[] RadialVector(double[] ptMm, TurnedProfile p)
        {
            double[] v = Sub(ptMm, p.AxisPoint);
            double t = Dot(v, p.AxisDir);
            return new[] { v[0] - t * p.AxisDir[0], v[1] - t * p.AxisDir[1], v[2] - t * p.AxisDir[2] };
        }

        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        private static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        private static double[] Add(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        private static double[] Mul(double[] a, double k) => new[] { a[0] * k, a[1] * k, a[2] * k };
        private static double[] Cross(double[] a, double[] b) =>
            new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

        private static double[] Normalize(double[] v)
        {
            double n = Math.Sqrt(Dot(v, v));
            return n < 1e-12 ? new double[] { 0, 0, 1 } : new[] { v[0] / n, v[1] / n, v[2] / n };
        }

        private static string N(double v) => v.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
    }
}
