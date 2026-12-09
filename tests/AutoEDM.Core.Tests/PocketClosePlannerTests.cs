using System.Collections.Generic;
using System.Linq;
using AutoEDM.Mold.PocketClose;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// "Fechar alojamento": quem é parede, quando o contorno fecha, e onde vai o furo. As faces imitam a placa de
    /// rascunho do teste no SE (2026-12-09): bloco 60 × 60 × 20 com vão passante 20 × 30 no meio.
    /// </summary>
    public class PocketClosePlannerTests
    {
        private static readonly double[] BodyMin = { -30, -30, 0 }, BodyMax = { 30, 30, 20 };

        // Paredes do vão (normal para FORA do material = para dentro do vão). Arestas verticais: 101..104;
        // arestas de cima/baixo: 201..208 (com as faces de topo/fundo).
        private static PocketFace Wall(int id, double[] n, double[] min, double[] max, params int[] edges) =>
            new PocketFace { Id = id, Normal = n, MinMm = min, MaxMm = max, EdgeIds = edges };

        private static List<PocketFace> RectPocket(double zTop = 20) => new List<PocketFace>
        {
            Wall(1, new double[] { -1, 0, 0 }, new double[] { 10, -15, 0 }, new[] { 10, 15, zTop }, 101, 102, 201, 202),   // X = +10
            Wall(2, new double[] { 0, -1, 0 }, new double[] { -10, 15, 0 }, new[] { 10, 15, zTop }, 102, 103, 203, 204),   // Y = +15
            Wall(3, new double[] { 1, 0, 0 }, new double[] { -10, -15, 0 }, new[] { -10, 15, zTop }, 103, 104, 205, 206),  // X = -10
            Wall(4, new double[] { 0, 1, 0 }, new double[] { -10, -15, 0 }, new[] { 10, -15, zTop }, 104, 101, 207, 208),  // Y = -15
            new PocketFace { Id = 5, Normal = new double[] { 0, 0, 1 }, MinMm = new double[] { -30, -30, 20 }, MaxMm = new double[] { 30, 30, 20 } },  // topo
            new PocketFace { Id = 6, Normal = new double[] { 1, 0, 0 }, MinMm = new double[] { 30, -30, 0 }, MaxMm = new double[] { 30, 30, 20 }, EdgeIds = new[] { 301, 302 } }, // lateral
        };

        [Fact]
        public void Vao_retangular_quatro_paredes_centro_e_altura()
        {
            PocketPlan p = PocketClosePlanner.Plan(RectPocket(), 1, BodyMin, BodyMax);
            Assert.True(p.Ok, p.Error);
            Assert.Equal(2, p.Axis);
            Assert.Equal(new[] { 1, 2, 3, 4 }, p.WallIds.OrderBy(i => i).ToArray());
            Assert.Equal(20, p.SpanAMm, 6);   // X
            Assert.Equal(30, p.SpanBMm, 6);   // Y
            Assert.Equal(new double[] { 0, 0, 20 }, p.CenterMm);
            Assert.Equal(20, p.DepthMm, 6);
        }

        [Fact]
        public void Qualquer_parede_do_mesmo_vao_da_o_mesmo_alojamento()
        {
            PocketPlan a = PocketClosePlanner.Plan(RectPocket(), 1, BodyMin, BodyMax);
            PocketPlan b = PocketClosePlanner.Plan(RectPocket(), 3, BodyMin, BodyMax);
            Assert.True(PocketClosePlanner.SamePocket(a, b));
        }

        [Fact]
        public void Topo_e_recusado_com_mensagem_de_topo()
        {
            PocketPlan p = PocketClosePlanner.Plan(RectPocket(), 5, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("topo", p.Error);
        }

        [Fact]
        public void Chanfro_inclinado_nao_e_parede()
        {
            var faces = RectPocket();
            faces.Add(new PocketFace { Id = 9, Normal = new[] { -0.7071, 0, 0.7071 }, MinMm = new double[] { 10, -16, 19 }, MaxMm = new double[] { 11, 16, 20 }, EdgeIds = new[] { 201 } });
            PocketPlan p = PocketClosePlanner.Plan(faces, 9, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("não é parede vertical", p.Error);
            // e o chanfro, ligado à parede, não entra no conjunto de paredes
            Assert.Equal(4, PocketClosePlanner.Plan(faces, 1, BodyMin, BodyMax).WallIds.Count);
        }

        [Fact]
        public void Parede_na_borda_da_peca_e_alojamento_aberto()
        {
            PocketPlan p = PocketClosePlanner.Plan(RectPocket(), 6, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("borda", p.Error);
        }

        [Fact]
        public void Contorno_em_U_nao_fecha()
        {
            List<PocketFace> faces = RectPocket().Where(f => f.Id != 4).ToList();   // sem a parede Y = -15
            PocketPlan p = PocketClosePlanner.Plan(faces, 2, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("não fecha", p.Error);
        }

        [Fact]
        public void Ressalto_e_recusado()
        {
            // As mesmas paredes com a normal invertida: o material está do lado de dentro.
            List<PocketFace> faces = RectPocket();
            foreach (PocketFace f in faces.Where(f => f.Id <= 4)) f.Normal = f.Normal.Select(v => -v).ToArray();
            PocketPlan p = PocketClosePlanner.Plan(faces, 1, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("ressalto", p.Error);
        }

        [Fact]
        public void Paredes_de_alturas_diferentes_sao_recusadas()
        {
            List<PocketFace> faces = RectPocket();
            faces.First(f => f.Id == 2).MaxMm[2] = 15;
            PocketPlan p = PocketClosePlanner.Plan(faces, 1, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("mesma altura", p.Error);
        }

        [Fact]
        public void Furo_redondo_de_uma_face_so_vale_pelo_ponto_na_face()
        {
            // Alojamento de extrator Ø12 passante: um cilindro só, normal radial lida no ponto (6; 0) da parede.
            // O meio da CAIXA é o eixo (0; 0) e não diz de que lado está o material: quem decide é o ponto na face.
            var hole = new PocketFace
            {
                Id = 1, Normal = new double[] { -1, 0, 0 }, PointMm = new double[] { 6, 0, 10 },
                MinMm = new double[] { -6, -6, 0 }, MaxMm = new double[] { 6, 6, 20 }, EdgeIds = new[] { 201, 202 },
            };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, BodyMin, BodyMax);
            Assert.True(p.Ok, p.Error);
            Assert.Equal(new double[] { 0, 0, 20 }, p.CenterMm);
            Assert.Equal(12, p.MinSpanMm, 6);

            // O mesmo cilindro como pino (normal para fora do eixo) é ressalto.
            hole.Normal = new double[] { 1, 0, 0 };
            Assert.Contains("ressalto", PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, BodyMin, BodyMax).Error);
        }

        [Fact]
        public void Furo_do_fio_tem_de_caber_no_vao()
        {
            PocketPlan p = PocketClosePlanner.Plan(RectPocket(), 1, BodyMin, BodyMax);
            Assert.Null(PocketClosePlanner.CheckHole(p, 4));
            Assert.NotNull(PocketClosePlanner.CheckHole(p, 20));
            Assert.NotNull(PocketClosePlanner.CheckHole(p, 0));
        }

        [Fact]
        public void Vao_estreito_demais_para_a_faixa()
        {
            var faces = new List<PocketFace>
            {
                Wall(1, new double[] { -1, 0, 0 }, new double[] { 1, -5, 0 }, new double[] { 1, 5, 20 }, 101, 102),
                Wall(2, new double[] { 0, -1, 0 }, new double[] { -1, 5, 0 }, new double[] { 1, 5, 20 }, 102, 103),
                Wall(3, new double[] { 1, 0, 0 }, new double[] { -1, -5, 0 }, new double[] { -1, 5, 20 }, 103, 104),
                Wall(4, new double[] { 0, 1, 0 }, new double[] { -1, -5, 0 }, new double[] { 1, -5, 20 }, 104, 101),
            };
            PocketPlan p = PocketClosePlanner.Plan(faces, 1, BodyMin, BodyMax);
            Assert.False(p.Ok);
            Assert.Contains("estreito", p.Error);
        }
    }
}
