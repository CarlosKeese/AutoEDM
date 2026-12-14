using System;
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
            Assert.Equal(21, p.WireDepthMm, 6);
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
            Assert.Contains("não é parede", p.Error);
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
        public void Furo_conico_na_placa_com_espessura_em_X()
        {
            // 14862.100 (2026-12-09): placa Ø52 × 14 com a espessura em X; furo da bucha cônico (1,25°) de X 6,841 a 14,
            // Ø3,5 → Ø4,336. Medidas lidas na peça; o eixo vem do cone, não do Z.
            double[] bodyMin = { 0, -26, -26 }, bodyMax = { 14, 26, 26 };
            var cone = new PocketFace
            {
                Id = 68874, Normal = new[] { -0.022, 0, -1 }, PointMm = new[] { 10.4, 0, 1.95 }, AxisDir = new double[] { 1, 0, 0 },
                MinMm = new[] { 6.841, -2.168, -2.168 }, MaxMm = new[] { 14, 2.168, 2.168 }, EdgeIds = new[] { 1933, 1937 },
            };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { cone }, 68874, bodyMin, bodyMax);
            Assert.True(p.Ok, p.Error);
            Assert.Equal(0, p.Axis);
            Assert.Equal(new[] { 14, 0, 0.0 }, p.CenterMm);
            Assert.Equal(7.159, p.DepthMm, 3);
            Assert.Equal(4.336, p.MinSpanMm, 3);
            // O furo do fio atravessa a placa toda (X 14 → 0) e passa 1 mm: parar em 6,841 deixou fundo no botão.
            Assert.Equal(15, p.WireDepthMm, 6);
        }

        // 15428.102: furo Ø10 do pino inclinado 18° no plano YZ, boca de baixo em (0; 13,0554; 5,2371) (lida na cópia,
        // 2026-12-10), 18 mm entre as bocas.
        private static readonly double[] TiltAxis = { 0, Math.Sin(18 * Math.PI / 180), Math.Cos(18 * Math.PI / 180) };
        private static readonly double[] LowMouth = { 0, 13.0554, 5.2371 };
        private static double[] HighMouth => new[] { LowMouth[0] + 18 * TiltAxis[0], LowMouth[1] + 18 * TiltAxis[1], LowMouth[2] + 18 * TiltAxis[2] };

        /// <summary>Círculo de raio r perpendicular a n: a caixa ocupa r·√(1−n_k²) para cada lado.</summary>
        private static PocketEdge Circle(int id, double[] c, double[] n, double r, double squashY = 1)
        {
            double[] h = { r * Math.Sqrt(1 - n[0] * n[0]), r * Math.Sqrt(1 - n[1] * n[1]) * squashY, r * Math.Sqrt(1 - n[2] * n[2]) };
            return new PocketEdge { Id = id, IsCircle = true, MinMm = new[] { c[0] - h[0], c[1] - h[1], c[2] - h[2] }, MaxMm = new[] { c[0] + h[0], c[1] + h[1], c[2] + h[2] } };
        }

        private static PocketFace TiltedHole(double[] normal, params PocketEdge[] mouths) => new PocketFace
        {
            Id = 1, Normal = normal, PointMm = new double[] { 0, 21, 14 }, AxisDir = TiltAxis, IsCylinder = true,
            MinMm = new double[] { -5, 8.3, 3.692 }, MaxMm = new[] { 5, 24.255, 23.525 }, EdgeIds = new[] { 1, 2 },
            Edges = mouths.ToList(),
        };

        private static readonly double[] BodyMin102 = { -21.34, -7, 0 }, BodyMax102 = { 21.34, 33, 24 };

        [Fact]
        public void Furo_inclinado_vai_pelo_tampao_e_o_fio_passa_vertical()
        {
            // Medidas da 15428.102 (2026-12-10): eixo lido como (0; -0,309; -0,951); a boca de cima é a elipse do topo.
            // O fio da WEDM é vertical (Z, espessura da placa) no meio da sobreposição das bocas vistas de cima.
            var top = new PocketEdge { Id = 2, IsCircle = false, MinMm = new[] { -5, 13.73996, 23.49764 }, MaxMm = new[] { 5, 24.25458, 23.52461 } };
            var bottom = new PocketEdge { Id = 1, IsCircle = true, MinMm = new[] { -5, 8.30007, 3.69206 }, MaxMm = new[] { 5, 17.81064, 6.78223 } };
            PocketFace hole = TiltedHole(new[] { 0, -0.951, 0.309 }, top, bottom);
            hole.AxisDir = new[] { 0, -0.309016994374944, -0.951056516295155 };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, BodyMin102, BodyMax102);
            Assert.True(p.Ok, p.Error);
            Assert.True(p.Inclined);
            Assert.Equal(-1, p.Axis);
            Assert.Equal(2, p.WireAxis);
            for (int k = 0; k < 3; k++) Assert.Equal(TiltAxis[k], p.TiltDir[k], 6);
            Assert.Equal(new[] { 0, 15.7753, 3.6921 }, p.CenterMm.Select(v => Math.Round(v, 4)));
            Assert.Equal(23.5246, p.EndMm[2], 4);
            Assert.Equal(20.333, p.WireDepthMm, 2);
            Assert.InRange(p.MaxWireMm, 3.3, 3.5);
            Assert.Equal(10, p.MinSpanMm, 2);
            Assert.Equal(new List<int> { 1 }, p.WallIds);
            Assert.Null(PocketClosePlanner.CheckHole(p, 1));
            Assert.Contains("não passa vertical", PocketClosePlanner.CheckHole(p, 3.5));
            Assert.Contains("inclinado", p.Describe());
        }

        [Fact]
        public void Furo_inclinado_com_duas_bocas_elipticas_do_bloco_do_Carlos()
        {
            // Peça1 do Carlos (2026-12-10), furo a 20° entre o fundo de um rebaixo inclinado e a face de baixo; as caixas são
            // as dos fundos planos que ele deixou à mão. Ele furou Ø4 em Z em (-24,389; 0,731), de Z 1,329 para cima.
            var low = new PocketEdge { Id = 1, MinMm = new[] { -30.126, -1.993, 1.329 }, MaxMm = new[] { -18.652, 10.094, 1.329 } };
            var high = new PocketEdge { Id = 2, MinMm = new[] { -32.747, -12.254, 22.126 }, MaxMm = new[] { -16.03, 3.455, 27.844 } };
            var hole = new PocketFace
            {
                Id = 1, Normal = new double[] { -1, 0, 0 }, PointMm = new[] { -18.652, 0.63, 10.73 }, AxisDir = new[] { 0, -0.342, 0.94 }, IsCylinder = true,
                MinMm = new[] { -30.126, -12.254, 1.329 }, MaxMm = new[] { -18.652, 10.094, 27.844 }, Edges = new List<PocketEdge> { high, low },
            };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, new[] { -55.075, -30.98, 0 }, new[] { 55.075, 30.98, 32.083 });
            Assert.True(p.Ok, p.Error);
            Assert.Equal(2, p.WireAxis);
            Assert.Equal(new[] { -24.389, 0.731, 1.329 }, p.CenterMm.Select(v => Math.Round(v, 3)));
            Assert.Null(PocketClosePlanner.CheckHole(p, 4));
        }

        [Fact]
        public void Fio_do_furo_inclinado_segue_o_eixo_do_furo_e_nao_o_lado_mais_fino_do_corpo()
        {
            // Peça1 do Carlos (2026-12-10): bloco mais fino em Y (30) do que em Z (32); o furo atravessa em Z.
            // Pelo eixo mais fino o fio ia em Y e o botão recusava ("não se sobrepõem vistas pelo eixo Y").
            var low = new PocketEdge { Id = 1, MinMm = new[] { -30.126, -1.993, 1.329 }, MaxMm = new[] { -18.652, 10.094, 1.329 } };
            var high = new PocketEdge { Id = 2, MinMm = new[] { -32.747, -12.254, 22.126 }, MaxMm = new[] { -16.03, 3.455, 27.844 } };
            var hole = new PocketFace
            {
                Id = 1, Normal = new double[] { -1, 0, 0 }, PointMm = new[] { -18.652, 0.63, 10.73 }, AxisDir = new[] { 0, -0.342, 0.94 }, IsCylinder = true,
                MinMm = new[] { -30.126, -12.254, 1.329 }, MaxMm = new[] { -18.652, 10.094, 27.844 }, Edges = new List<PocketEdge> { high, low },
            };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, new[] { -55.075, -15.0, 0 }, new[] { 55.075, 15.0, 32.083 });
            Assert.True(p.Ok, p.Error);
            Assert.Equal(2, p.WireAxis);
            Assert.Equal(new[] { -24.389, 0.731, 1.329 }, p.CenterMm.Select(v => Math.Round(v, 3)));
        }

        [Fact]
        public void Furo_inclinado_sem_passagem_vertical_fura_o_fio_entre_as_bocas()
        {
            // Furo longo e deitado: vistas de cima, as bocas não se sobrepõem. O Carlos quer o fio vertical mesmo assim,
            // entre as duas bocas (furar vertical é mais fácil que inclinado), e o Ø máximo é o do furo fechado.
            double[] far = { LowMouth[0] + 60 * TiltAxis[0], LowMouth[1] + 60 * TiltAxis[1], LowMouth[2] + 60 * TiltAxis[2] };
            PocketFace hole = TiltedHole(new[] { 0, -0.951, 0.309 }, Circle(1, LowMouth, TiltAxis, 5), Circle(2, far, TiltAxis, 5));
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, BodyMin102, BodyMax102);
            Assert.True(p.Ok, p.Error);
            Assert.True(p.WireBetween);
            Assert.Equal(2, p.WireAxis);
            Assert.Equal(0, p.CenterMm[0], 3);
            Assert.Equal((LowMouth[1] + far[1]) / 2, p.CenterMm[1], 3);
            Assert.Equal(10, p.MaxWireMm, 2);
            Assert.Equal(BodyMin102[2], p.CenterMm[2], 3);   // de fora a fora do corpo na espessura
            Assert.Equal(p.EndMm[2] - p.CenterMm[2] + 0.5, p.WireDepthMm, 3);
            Assert.Null(PocketClosePlanner.CheckHole(p, 4));
            Assert.Contains("maior que o furo inclinado", PocketClosePlanner.CheckHole(p, 10));
            Assert.Contains("entre as bocas", p.Describe());
        }

        [Fact]
        public void Fio_maior_que_a_sobreposicao_das_bocas_vai_entre_as_bocas()
        {
            // 15428.102: a sobreposição dá Ø máx. ~3,4. Um fio Ø4 não passa por ela: em vez de recusar, vai entre as bocas
            // (Carlos, 2026-12-10, sobreposição Ø2,2 recusou um fio Ø2).
            var top = new PocketEdge { Id = 2, IsCircle = false, MinMm = new[] { -5, 13.73996, 23.49764 }, MaxMm = new[] { 5, 24.25458, 23.52461 } };
            var bottom = new PocketEdge { Id = 1, IsCircle = true, MinMm = new[] { -5, 8.30007, 3.69206 }, MaxMm = new[] { 5, 17.81064, 6.78223 } };
            PocketFace hole = TiltedHole(new[] { 0, -0.951, 0.309 }, top, bottom);
            hole.AxisDir = new[] { 0, -0.309016994374944, -0.951056516295155 };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, BodyMin102, BodyMax102);
            Assert.True(p.Ok, p.Error);
            Assert.False(p.WireBetween);
            Assert.False(PocketClosePlanner.FitWire(p, 1));        // cabe na sobreposição: nada muda
            Assert.False(p.WireBetween);
            Assert.True(PocketClosePlanner.FitWire(p, 4));         // não cabe: entre as bocas
            Assert.True(p.WireBetween);
            Assert.Null(PocketClosePlanner.CheckHole(p, 4));
            Assert.Equal(BodyMin102[2], p.CenterMm[2], 3);
            Assert.Equal(BodyMax102[2] - BodyMin102[2] + 0.5, p.WireDepthMm, 3);
        }

        [Fact]
        public void Furo_deitado_alem_de_45_graus_numa_placa_fura_o_fio_na_espessura()
        {
            // Furo Ø6 a 60° da vertical numa placa de 10 mm: as bocas são elipses nas faces de cima e de baixo (achatadas
            // em Z). O eixo mais perto do furo seria X; o fio tem de ir em Z, entre as bocas, de fora a fora.
            double[] axis = { Math.Sin(60 * Math.PI / 180), 0, Math.Cos(60 * Math.PI / 180) };
            var low = new PocketEdge { Id = 1, MinMm = new double[] { -6, -3, 0 }, MaxMm = new double[] { 6, 3, 0 } };
            var high = new PocketEdge { Id = 2, MinMm = new[] { 11.32, -3, 10.0 }, MaxMm = new[] { 23.32, 3, 10.0 } };
            var hole = new PocketFace
            {
                Id = 1, Normal = new double[] { 0, -1, 0 }, PointMm = new double[] { 8.66, 3, 5 }, AxisDir = axis, IsCylinder = true,
                MinMm = new double[] { -6, -3, 0 }, MaxMm = new[] { 23.32, 3, 10.0 }, Edges = new List<PocketEdge> { low, high },
            };
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { hole }, 1, new double[] { -30, -20, 0 }, new double[] { 40, 20, 10 });
            Assert.True(p.Ok, p.Error);
            Assert.Equal(2, p.WireAxis);
            Assert.True(p.WireBetween);
            Assert.Equal(new[] { 8.66, 0, 0 }, p.CenterMm.Select(v => Math.Round(v, 2)));
            Assert.Equal(10.5, p.WireDepthMm, 3);
        }

        [Fact]
        public void Pino_inclinado_e_recusado()
        {
            // Mesma geometria com a normal para fora do eixo: material do lado de dentro.
            PocketFace pin = TiltedHole(new[] { 0, 0.951, -0.309 }, Circle(1, LowMouth, TiltAxis, 5), Circle(2, HighMouth, TiltAxis, 5));
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { pin }, 1, BodyMin102, BodyMax102);
            Assert.False(p.Ok);
            Assert.Contains("pino", p.Error);
        }

        [Fact]
        public void Furo_inclinado_sem_as_duas_bocas_e_recusado()
        {
            PocketPlan p = PocketClosePlanner.Plan(new List<PocketFace> { TiltedHole(new[] { 0, -0.951, 0.309 }, Circle(1, LowMouth, TiltAxis, 5)) }, 1, BodyMin102, BodyMax102);
            Assert.False(p.Ok);
            Assert.Contains("2 bocas", p.Error);
        }

        [Fact]
        public void Parede_plana_usa_a_espessura_da_placa()
        {
            Assert.Equal(0, PocketClosePlanner.ThinAxis(new double[] { 0, -26, -26 }, new double[] { 14, 26, 26 }));
            Assert.Equal(2, PocketClosePlanner.ThinAxis(BodyMin, BodyMax));
            Assert.Equal(2, PocketClosePlanner.ThinAxis(new double[] { 0, 0, 0 }, new double[] { 10, 10, 10 }));   // empate = Z
            Assert.Equal(2, PocketClosePlanner.ThinAxis(null, null));

            // O mesmo vão retangular com a placa em pé (espessura em Y): a parede X = +10 vira parede de um vão em Y.
            var faces = new List<PocketFace>
            {
                Wall(1, new double[] { -1, 0, 0 }, new double[] { 10, 0, -15 }, new double[] { 10, 20, 15 }, 101, 102),
                Wall(2, new double[] { 0, 0, -1 }, new double[] { -10, 0, 15 }, new double[] { 10, 20, 15 }, 102, 103),
                Wall(3, new double[] { 1, 0, 0 }, new double[] { -10, 0, -15 }, new double[] { -10, 20, 15 }, 103, 104),
                Wall(4, new double[] { 0, 0, 1 }, new double[] { -10, 0, -15 }, new double[] { 10, 20, -15 }, 104, 101),
            };
            PocketPlan p = PocketClosePlanner.Plan(faces, 1, new double[] { -30, 0, -30 }, new double[] { 30, 20, 30 });
            Assert.True(p.Ok, p.Error);
            Assert.Equal(1, p.Axis);
            Assert.Equal(new double[] { 0, 20, 0 }, p.CenterMm);
        }

        /// <summary>
        /// Postiço alto da 14862.201 (Carlos, 2026-12-14): o corpo é mais fino em Z, mas o vão atravessa em X, o lado
        /// mais comprido. Pela espessura, a parede de normal Z era "topo ou fundo" e a de normal Y "abre para fora".
        /// </summary>
        [Fact]
        public void Vao_pelo_lado_comprido_de_peca_que_nao_e_placa()
        {
            double[] bodyMin = { -43.75, -15, -10 }, bodyMax = { 0, 15, 10 };
            var faces = new List<PocketFace>
            {
                Wall(1, new double[] { 0, -1, 0 }, new double[] { -43.75, 5, -4 }, new double[] { 0, 5, 4 }, 101, 102),   // Y = +5
                Wall(2, new double[] { 0, 0, -1 }, new double[] { -43.75, -5, 4 }, new double[] { 0, 5, 4 }, 102, 103),   // Z = +4
                Wall(3, new double[] { 0, 1, 0 }, new double[] { -43.75, -5, -4 }, new double[] { 0, -5, 4 }, 103, 104),  // Y = -5
                Wall(4, new double[] { 0, 0, 1 }, new double[] { -43.75, -5, -4 }, new double[] { 0, 5, -4 }, 104, 101),  // Z = -4
                new PocketFace { Id = 5, Normal = new double[] { -1, 0, 0 }, MinMm = new double[] { -43.75, -15, -10 }, MaxMm = new double[] { -43.75, 15, 10 } },  // topo
            };
            Assert.Equal(2, PocketClosePlanner.ThinAxis(bodyMin, bodyMax));
            foreach (int seed in new[] { 1, 2 })
            {
                PocketPlan p = PocketClosePlanner.Plan(faces, seed, bodyMin, bodyMax);
                Assert.True(p.Ok, p.Error);
                Assert.Equal(0, p.Axis);
                Assert.Equal(new[] { 1, 2, 3, 4 }, p.WallIds.OrderBy(i => i).ToArray());
                Assert.Equal(43.75, p.DepthMm, 6);
            }
            Assert.False(PocketClosePlanner.Plan(faces, 5, bodyMin, bodyMax).Ok);   // o topo continua recusado
        }

        /// <summary>
        /// Vão passante X ±5 com rebaixo cego X ±8 na boca (Z 15 a 20), como a 14862.201 (Carlos, 2026-12-14): as paredes
        /// em Y = ±10 vão de ponta a ponta; as de X = ±8 param no piso em Z 15, que aponta para a boca (+Z).
        /// </summary>
        private static List<PocketFace> SteppedPocket() => new List<PocketFace>
        {
            Wall(1, new double[] { -1, 0, 0 }, new double[] { 5, -10, 0 }, new double[] { 5, 10, 15 }, 11, 12, 31, 41),
            Wall(2, new double[] { 1, 0, 0 }, new double[] { -5, -10, 0 }, new double[] { -5, 10, 15 }, 13, 14, 32, 42),
            Wall(3, new double[] { -1, 0, 0 }, new double[] { 8, -10, 15 }, new double[] { 8, 10, 20 }, 21, 22, 33, 43),
            Wall(4, new double[] { 1, 0, 0 }, new double[] { -8, -10, 15 }, new double[] { -8, 10, 20 }, 23, 24, 34, 44),
            Wall(5, new double[] { 0, -1, 0 }, new double[] { -8, 10, 0 }, new double[] { 8, 10, 20 }, 11, 13, 21, 23, 51, 52, 45, 46),
            Wall(6, new double[] { 0, 1, 0 }, new double[] { -8, -10, 0 }, new double[] { 8, -10, 20 }, 12, 14, 22, 24, 53, 54, 47, 48),
            new PocketFace { Id = 7, Normal = new double[] { 0, 0, 1 }, MinMm = new double[] { 5, -10, 15 }, MaxMm = new double[] { 8, 10, 15 }, EdgeIds = new[] { 31, 33, 51, 53 } },
            new PocketFace { Id = 8, Normal = new double[] { 0, 0, 1 }, MinMm = new double[] { -8, -10, 15 }, MaxMm = new double[] { -5, 10, 15 }, EdgeIds = new[] { 32, 34, 52, 54 } },
        };

        [Fact]
        public void Vao_passante_com_rebaixo_cego_na_boca_fecha_so_o_que_atravessa()
        {
            foreach (int seed in new[] { 1, 3, 5 })   // parede do vão, do rebaixo e a de ponta a ponta
            {
                PocketPlan p = PocketClosePlanner.Plan(SteppedPocket(), seed, BodyMin, BodyMax);
                Assert.True(p.Ok, p.Error);
                Assert.Equal(2, p.Axis);
                Assert.Equal(new[] { 1, 2, 5, 6 }, p.WallIds.OrderBy(i => i).ToArray());   // o rebaixo (3, 4) fica
                Assert.True(p.Stepped);
                Assert.Equal(15, p.StepMm, 6);
                Assert.Equal(0, p.CheckMinMm, 6);    // a conferência do fechamento olha só do piso ao fim
                Assert.Equal(15, p.CheckMaxMm, 6);
                Assert.Contains("rebaixo", p.Describe());
            }
        }

        [Fact]
        public void Degrau_sem_piso_ou_com_pisos_para_os_dois_lados_e_recusado()
        {
            List<PocketFace> semPiso = SteppedPocket().Where(f => f.Id <= 6).ToList();
            Assert.Contains("mesma altura", PocketClosePlanner.Plan(semPiso, 1, BodyMin, BodyMax).Error);

            List<PocketFace> doisLados = SteppedPocket();
            doisLados.First(f => f.Id == 8).Normal = new double[] { 0, 0, -1 };
            Assert.Contains("dois lados", PocketClosePlanner.Plan(doisLados, 1, BodyMin, BodyMax).Error);
        }

        [Fact]
        public void Face_da_faixa_e_reconhecida_pelo_deslocamento_da_parede()
        {
            List<PocketFace> walls = RectPocket().Where(f => f.Id <= 4).ToList();   // parede X = +10, normal -X
            // lado do vão: 0,1 mm para dentro (X = 9,9), mesma normal — mesmo fora da caixa do vão nas pontas
            var inner = new PocketFace { Id = 90, Normal = new double[] { -1, 0, 0 }, MinMm = new double[] { 9.9, -16, 0 }, MaxMm = new double[] { 9.9, 16, 20 } };
            Assert.Equal(1, PocketClosePlanner.ClassifyBandFace(inner, walls, 0.1));
            // lado errado: dentro do material (X = 10,1), normal oposta
            var wrong = new PocketFace { Id = 91, Normal = new double[] { 1, 0, 0 }, MinMm = new double[] { 10.1, -15, 0 }, MaxMm = new double[] { 10.1, 15, 20 } };
            Assert.Equal(-1, PocketClosePlanner.ClassifyBandFace(wrong, walls, 0.1));
            // com a faixa de 1 mm a mesma face não bate com parede nenhuma
            Assert.Equal(0, PocketClosePlanner.ClassifyBandFace(inner, walls, 1.0));
            // face curva: não decide
            Assert.Equal(0, PocketClosePlanner.ClassifyBandFace(new PocketFace { Normal = new double[] { -1, 0, 0 }, MinMm = new double[3], MaxMm = new double[3], AxisDir = new double[] { 0, 0, 1 } }, walls, 0.1));
        }

        [Fact]
        public void Tampa_da_ponta_da_faixa_nao_decide_o_lado()
        {
            // 14862.201: tampa de 0,1 mm onde a parede passante encontra o rebaixo (eixo X, normal Y)
            var cap = new PocketFace { Id = 92, Normal = new double[] { 0, -1, 0 }, MinMm = new double[] { -43.75, -7.411, 3.723 }, MaxMm = new double[] { -36, -7.411, 3.823 } };
            Assert.True(PocketClosePlanner.IsBandCap(cap, 0, 0.1));
            Assert.True(PocketClosePlanner.IsBandCap(cap, 0, 1.0));
            // parede de verdade, mais larga que a faixa
            var wall = new PocketFace { Id = 93, Normal = new double[] { 0, -1, 0 }, MinMm = new double[] { -43.75, -7.411, 2.823 }, MaxMm = new double[] { -36, -7.411, 3.823 } };
            Assert.False(PocketClosePlanner.IsBandCap(wall, 0, 0.1));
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
