using System.Collections.Generic;
using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Modos Torno e CDT do "Des. 2D" (Carlos, 2026-12-08, peça 14862.100): Torno cota só o concêntrico e ignora o
    /// resto; CDT (sem eixo Y) aceita furo axial, furo radial pelo centro, chatos e fresamento na face, e aponta o
    /// que fica fora dos limites. Eixo Ø20 × 30 em Z.
    /// </summary>
    public class TurnedFaceClassifierTests
    {
        private static CircleEdge Circle(double x, double y, double z, double r, double ax = 0, double ay = 0, double az = 1) =>
            new CircleEdge { Center = new[] { x, y, z }, Axis = new[] { ax, ay, az }, Radius = r, Closed = true };

        private static TurnedFaceSample Cyl(int id, double[] o, double[] a, double r, double[] mid, double[] normal, params CircleEdge[] circles)
        {
            var s = new TurnedFaceSample { Id = id, Kind = RevolvedKind.Cylinder, AxisOrigin = o, Axis = a, Radius = r, MidPoint = mid, MidNormal = normal };
            s.Circles.AddRange(circles);
            return s;
        }

        private static TurnedFaceSample Plane(int id, double[] root, double[] n, params CircleEdge[] circles)
        {
            var s = new TurnedFaceSample { Id = id, Kind = RevolvedKind.Plane, PlaneRoot = root, PlaneNormal = n, MidNormal = n };
            s.Circles.AddRange(circles);
            return s;
        }

        private static double[] V(double x, double y, double z) => new[] { x, y, z };

        /// <summary>Eixo Ø20 × 30 com: furo axial Ø4 a R6 (5 de prof. + ponta, pela ponta z=30), furo radial Ø3 passante
        /// em z=10, plano inclinado, superfície livre e furo radial deslocado do centro. O furo axial vem PRIMEIRO
        /// na lista: o eixo da peça tem de sair do Ø de fora, não do primeiro cilindro.</summary>
        private static List<TurnedFaceSample> Shaft()
        {
            var tipCone = new TurnedFaceSample { Id = 6, Kind = RevolvedKind.Cone, AxisOrigin = V(6, 0, 24), Axis = V(0, 0, 1), HalfAngleDeg = 59 };
            tipCone.Circles.Add(Circle(6, 0, 25, 2));
            return new List<TurnedFaceSample>
            {
                Cyl(5, V(6, 0, 25), V(0, 0, 1), 2, V(8, 0, 27.5), V(-1, 0, 0), Circle(6, 0, 30, 2), Circle(6, 0, 25, 2)),
                tipCone,
                Cyl(1, V(0, 0, 0), V(0, 0, -1), 10, V(10, 0, 15), V(1, 0, 0), Circle(0, 0, 0, 10), Circle(0, 0, 30, 10)),
                Plane(2, V(0, 0, 0), V(0, 0, -1), Circle(0, 0, 0, 10)),
                Plane(3, V(0, 0, 30), V(0, 0, 1), Circle(0, 0, 30, 10), Circle(6, 0, 30, 2)),
                // radial passante: a entrada no Ø de fora é curva de sela, sem círculo
                Cyl(7, V(0, 0, 10), V(1, 0, 0), 1.5, V(5, 1.5, 10), V(0, -1, 0)),
                new TurnedFaceSample { Id = 8, Kind = RevolvedKind.Plane, PlaneRoot = V(0, 9, 20), PlaneNormal = V(0, 0.7071, 0.7071) },
                new TurnedFaceSample { Id = 9, Kind = RevolvedKind.Other },
                // radial deslocado 3 mm do centro: precisaria de eixo Y
                Cyl(10, V(0, 3, 20), V(1, 0, 0), 1, V(5, 4, 20), V(0, -1, 0)),
            };
        }

        [Fact]
        public void Eixo_vem_do_maior_cilindro()
        {
            TurnedProfile p = TurnedFaceClassifier.Classify(Shaft(), null, TurningMode.Lathe);
            Assert.Equal(1, p.AxisDir[2], 6);
            Assert.Equal(0, p.AxisPoint[0], 6);
            Assert.Equal(30, p.Length, 3);
            Assert.Equal(10, p.RMax, 3);
        }

        [Fact]
        public void Torno_cota_so_o_concentrico_e_ignora_o_resto_sem_recusar()
        {
            TurnedProfile p = TurnedFaceClassifier.Classify(Shaft(), null, TurningMode.Lathe);
            Assert.True(p.IsTurned);
            Assert.Equal(new[] { 1, 2, 3 }, p.Faces.Select(f => f.Id).OrderBy(i => i));
            Assert.Empty(p.Holes);
            Assert.Empty(p.Flats);
            Assert.Empty(p.OutOfLimits);
            Assert.Equal(5, p.Ignored.Count);   // 2 furos + inclinado + livre + radial deslocado
            Assert.True(p.HasUndrawn);
            // a face da ponta z=30 tem o círculo do furo axial, mas o anel dela vem só do círculo no eixo
            RevolvedFace end = p.Faces.Single(f => f.Id == 3);
            Assert.Equal(0, end.R0, 3);
            Assert.Equal(10, end.R1, 3);
        }

        [Fact]
        public void CDT_acha_furo_axial_e_radial_e_aponta_o_fora_dos_limites()
        {
            TurnedProfile p = TurnedFaceClassifier.Classify(Shaft(), null, TurningMode.TurningCenter);
            Assert.True(p.IsTurned);

            CdtHole axial = p.Holes.Single(h => !h.Radial);
            Assert.Equal(4, axial.Diameter, 3);
            Assert.Equal(6, axial.AxisDistance, 3);
            Assert.Equal(5, axial.Depth, 3);
            Assert.True(axial.DrillTip);
            Assert.Equal(1, axial.EntrySide);
            Assert.False(axial.Through);

            CdtHole radial = p.Holes.Single(h => h.Radial);
            Assert.Equal(3, radial.Diameter, 3);
            Assert.Equal(10, radial.Z0, 3);
            Assert.True(radial.Through);
            Assert.Equal(20, radial.Depth, 3);

            Assert.Equal(3, p.OutOfLimits.Count);
            Assert.Contains(p.OutOfLimits, s => s.StartsWith("face 8 ") && s.Contains("inclinado"));
            Assert.Contains(p.OutOfLimits, s => s.StartsWith("face 9 "));
            Assert.Contains(p.OutOfLimits, s => s.StartsWith("face 10 ") && s.Contains("eixo Y"));
            Assert.Empty(p.Ignored);
        }

        [Fact]
        public void Fundo_de_bolsao_e_fresamento_na_face_e_fundo_de_furo_fica_no_furo()
        {
            List<TurnedFaceSample> s = Shaft();
            // fundo de bolsão a 2 mm da ponta, sem círculo no eixo
            s.Add(Plane(20, V(0, 0, 28), V(0, 0, 1)));
            // furo axial de fundo chato Ø3 a R6 do outro lado, com o plano do fundo
            s.Add(Cyl(21, V(-6, 0, 0), V(0, 0, 1), 1.5, V(-7.5, 0, 2), V(1, 0, 0), Circle(-6, 0, 0, 1.5), Circle(-6, 0, 4, 1.5)));
            s.Add(Plane(22, V(-6, 0, 4), V(0, 0, -1), Circle(-6, 0, 4, 1.5)));
            // canto arredondado de bolsão: cilindro paralelo com ARCO (não fechado)
            var corner = Cyl(23, V(3, 3, 28), V(0, 0, 1), 1, V(2.3, 2.3, 29), V(0.707, 0.707, 0));
            corner.Circles.Add(new CircleEdge { Center = V(3, 3, 28), Axis = V(0, 0, 1), Radius = 1, Closed = false });
            s.Add(corner);

            TurnedProfile p = TurnedFaceClassifier.Classify(s, null, TurningMode.TurningCenter);
            Assert.Contains(p.FaceMilled, x => x.StartsWith("face 20 "));
            Assert.Contains(p.FaceMilled, x => x.StartsWith("face 23 "));
            CdtHole flatBottom = p.Holes.Single(h => h.FaceIds.Contains(21));
            Assert.Contains(22, flatBottom.FaceIds);
            Assert.Equal(-1, flatBottom.EntrySide);
            Assert.Equal(4, flatBottom.Depth, 3);
            Assert.DoesNotContain(p.Faces, f => f.Id == 20 || f.Id == 22);
        }

        [Fact]
        public void Arredondamento_reto_no_fundo_do_bolsao_nao_e_furo_radial()
        {
            // 14862.100: cilindro de eixo perpendicular, fora do centro, sem aresta fechada = arredondamento
            List<TurnedFaceSample> s = Shaft();
            var fillet = Cyl(30, V(0, 3, 28.5), V(1, 0, 0), 0.25, V(0, 2.8, 28.3), V(0.0, 0.7, 0.7));
            fillet.ClosedEdges = 0;
            s.Add(fillet);
            TurnedProfile p = TurnedFaceClassifier.Classify(s, null, TurningMode.TurningCenter);
            Assert.Contains(p.FaceMilled, x => x.StartsWith("face 30 ") && x.Contains("arredondamento"));
            Assert.DoesNotContain(p.OutOfLimits, x => x.StartsWith("face 30 "));
        }

        [Fact]
        public void Face_partida_no_mesmo_Z_da_um_quadro_de_GDT_so()
        {
            var band = new ToleranceBand(0.01, 0);
            var finish = new FinishClass("10", "Azul Claro", "", System.Drawing.Color.LightBlue, band, band);
            var p = new TurnedProfile();
            p.Faces.Add(new RevolvedFace { Id = 1, Kind = RevolvedKind.Cylinder, Z0 = 0, Z1 = 14, R0 = 26, R1 = 26, Finish = new FinishClass("11", "Verde", "", System.Drawing.Color.Green, band, band) });
            for (int i = 0; i < 4; i++)
                p.Faces.Add(new RevolvedFace { Id = 10 + i, Kind = RevolvedKind.Plane, Z0 = 0, Z1 = 0, R0 = 0, R1 = 26 - i, Finish = finish });
            p.Faces.Add(new RevolvedFace { Id = 20, Kind = RevolvedKind.Plane, Z0 = 14, Z1 = 14, R0 = 2, R1 = 25, Finish = finish });
            p.Faces.Add(new RevolvedFace { Id = 21, Kind = RevolvedKind.Plane, Z0 = 14, Z1 = 14, R0 = 2, R1 = 20, Finish = finish });

            GdtPlan g = GdtPlan.Build(p);
            Assert.Equal(10, g.DatumB.Id);
            Assert.Single(g.Frames, f => f.Face.Kind == RevolvedKind.Plane);
        }

        [Fact]
        public void Plano_sem_circulo_na_ponta_do_perfil_continua_perfil()
        {
            List<TurnedFaceSample> s = Shaft();
            s.RemoveAll(x => x.Id == 2);
            s.Add(Plane(2, V(0, 0, 0), V(0, 0, -1)));   // ponta toda recortada: sem aresta circular
            TurnedProfile p = TurnedFaceClassifier.Classify(s, null, TurningMode.TurningCenter);
            Assert.Contains(p.Faces, f => f.Id == 2);
        }

        [Fact]
        public void Furos_iguais_a_passo_igual_viram_um_grupo()
        {
            var s = new List<TurnedFaceSample>
            {
                Cyl(1, V(0, 0, 0), V(0, 0, 1), 26, V(26, 0, 7), V(1, 0, 0), Circle(0, 0, 0, 26), Circle(0, 0, 14, 26)),
                Plane(2, V(0, 0, 0), V(0, 0, -1), Circle(0, 0, 0, 26)),
                Plane(3, V(0, 0, 14), V(0, 0, 1), Circle(0, 0, 14, 26)),
            };
            int id = 10;
            foreach (double[] c in new[] { V(21, 0, 0), V(0, 21, 0), V(-21, 0, 0), V(0, -21, 0) })
                s.Add(Cyl(id++, c, V(0, 0, 1), 2.1, V(c[0] + 2.1, c[1], 1.5), V(-1, 0, 0),
                          Circle(c[0], c[1], 0, 2.1), Circle(c[0], c[1], 3, 2.1)));

            TurnedProfile p = TurnedFaceClassifier.Classify(s, null, TurningMode.TurningCenter);
            CdtHoleGroup g = Assert.Single(CdtHolePlan.Build(p));
            Assert.Equal(4, g.Count);
            Assert.True(g.EvenlySpaced);
            Assert.Contains("4x Ø4,2 axial", g.Describe());
            Assert.Contains("4 a 90°", g.Describe());
        }

        [Fact]
        public void Sem_face_de_revolucao_recusa()
        {
            var s = new List<TurnedFaceSample> { Plane(1, V(0, 0, 0), V(0, 0, 1)) };
            TurnedProfile p = TurnedFaceClassifier.Classify(s, null, TurningMode.Lathe);
            Assert.False(p.IsTurned);
            Assert.NotEmpty(p.Rejected);
        }
    }
}
