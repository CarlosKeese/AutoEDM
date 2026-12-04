using System.Linq;
using AutoEDM.Drawing;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Chatos no "Des. 2D (Torno)" (Carlos, 2026-12-04): o 15428.309-CDT tem dois chatos no flange
    /// (faces 775 e 930, a 13 mm do eixo, verdes) e era recusado como "não torneada".
    /// </summary>
    public class FlatPlanTests
    {
        private static FlatFace Flat(int id, double nx, double ny, double offset) =>
            new FlatFace { Id = id, Normal = new[] { nx, ny, 0.0 }, Offset = offset };

        [Fact]
        public void Dois_chatos_opostos_viram_uma_cota_entre_chatos()
        {
            var p = new TurnedProfile();
            p.Flats.Add(Flat(775, 1, 0, 13));
            p.Flats.Add(Flat(930, -1, 0, 13));

            var specs = FlatPlan.Build(p);

            FlatSpec s = Assert.Single(specs);
            Assert.Equal(26, s.Value, 3);
            Assert.True(s.External);
            Assert.NotNull(s.B);
        }

        [Fact]
        public void Paredes_de_rasgo_viram_largura_com_coluna_de_furo()
        {
            // Rasgo de 4 mm: paredes em ±2, normais (saindo do material) apontando para dentro do rasgo.
            var p = new TurnedProfile();
            p.Flats.Add(Flat(1, 1, 0, -2));
            p.Flats.Add(Flat(2, -1, 0, -2));

            FlatSpec s = Assert.Single(FlatPlan.Build(p));
            Assert.Equal(4, s.Value, 3);
            Assert.False(s.External);
        }

        [Fact]
        public void Chato_sozinho_cota_do_eixo()
        {
            var p = new TurnedProfile();
            p.Flats.Add(Flat(5, 0, 1, 9.5));

            FlatSpec s = Assert.Single(FlatPlan.Build(p));
            Assert.Null(s.B);
            Assert.Equal(9.5, s.Value, 3);
        }

        [Fact]
        public void Sextavado_sai_com_uma_cota_so()
        {
            var p = new TurnedProfile();
            for (int i = 0; i < 6; i++)
            {
                double a = i * System.Math.PI / 3;
                p.Flats.Add(Flat(10 + i, System.Math.Cos(a), System.Math.Sin(a), 8.5));
            }

            var specs = FlatPlan.Build(p);

            FlatSpec s = Assert.Single(specs);
            Assert.Equal(17, s.Value, 3);
        }

        [Fact]
        public void Faces_partidas_pelo_chato_contam_uma_vez()
        {
            // O chato corta o cilindro do flange e os chanfros dele em duas faces iguais.
            var p = new TurnedProfile();
            p.Faces.Add(new RevolvedFace { Id = 868, Kind = RevolvedKind.Cylinder, Z0 = -0.5, Z1 = 4.5, R0 = 15, R1 = 15 });
            p.Faces.Add(new RevolvedFace { Id = 68, Kind = RevolvedKind.Cylinder, Z0 = -0.5, Z1 = 4.5, R0 = 15, R1 = 15 });
            p.Faces.Add(new RevolvedFace { Id = 1497, Kind = RevolvedKind.Cone, Z0 = -1, Z1 = -0.5, R0 = 14.5, R1 = 15, HalfAngleDeg = 45 });
            p.Faces.Add(new RevolvedFace { Id = 1519, Kind = RevolvedKind.Cone, Z0 = -1, Z1 = -0.5, R0 = 14.5, R1 = 15, HalfAngleDeg = 45 });

            TurnedDimensionPlan plan = TurnedDimensionPlan.Build(p);

            Assert.Equal(1, Assert.Single(plan.Diameters).Count);
            Assert.Equal(1, Assert.Single(plan.Chamfers).Count);
        }

        [Fact]
        public void Chatos_nao_impedem_a_peca_de_ser_torneada()
        {
            var p = new TurnedProfile();
            p.Faces.Add(new RevolvedFace { Id = 1, Kind = RevolvedKind.Cylinder, Z0 = 0, Z1 = 10, R0 = 15, R1 = 15 });
            p.Flats.Add(Flat(775, 1, 0, 13));

            Assert.True(p.IsTurned);
            Assert.Equal(15, p.RMax);
        }
    }
}
