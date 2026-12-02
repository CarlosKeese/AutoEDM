using System;
using System.IO;
using System.Linq;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using AutoEDM.WireCam.Toolpath;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Fase F2 do CAM de fio (docs/PLANO_WEDM_CAM.md): gerar o caminho e o programa da CUT 20 a partir do contorno.
    /// A prova de ouro é o furo cônico da amostra do Pitágoras: R2 em Z0, R3,835 a 70 mm, partida no centro.
    /// </summary>
    public class WirePathTests
    {
        static string GoldenPath(string name)
        {
            return Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", name);
        }

        static TwoPlaneContour ConicalHole()
        {
            return TwoPlaneContour.Circles(new Point2(0, 0), 2.0, new Point2(0, 0), 3.835);
        }

        static WireJob SampleJob()
        {
            return new WireJob
            {
                Title = "PECA_WEDM.CUT01 - 1",
                SourcePath = @"X:\PROJETO\WEDM\PECA_WEDM.CUT01.PTG",
                Created = new DateTime(2026, 12, 1, 14, 11, 32),
                MainPlaneHeight = 0,
                PartHeight = 70,
                Operation = 2,
            };
        }

        [Fact]
        public void ConicalHole_GeneratesThePitagorasProgram_ByteForByte()
        {
            var profile = WedmTestProfiles.Sample109();
            var path = WirePathBuilder.Build(ConicalHole(), profile.Cut);

            var bytes = IsoWriter.ToBytes(Cut20Post.Generate(path, SampleJob(), profile), profile);

            var expected = File.ReadAllBytes(GoldenPath("furo_conico_3passadas.ISO"));
            if (!expected.SequenceEqual(bytes))
            {
                // mensagem útil: as diferenças bloco a bloco
                var enc = profile.GetEncoding();
                var diffs = IsoComparer.Compare(IsoReader.Parse(enc.GetString(expected)), IsoReader.Parse(enc.GetString(bytes)),
                    ignoreComments: false);
                Assert.Fail("Programa diferente da amostra:\n" + string.Join("\n", diffs) + "\n---\n" + enc.GetString(bytes));
            }
        }

        [Fact]
        public void ConicalHole_BridgeIsOneMillimetreOnTheLargerPlane()
        {
            var path = WirePathBuilder.Build(ConicalHole(), WedmTestProfiles.Sample109().Cut);

            var first = path.Passes[0];
            Assert.Equal(3, first.Contour.Count); // meia-volta + meia-volta cortada na ponte
            var bridge = first.Contour.Skip(first.BridgeStart).ToList();
            Assert.Equal(1.0, bridge.Sum(m => m.Upper.Length), 9);
            // mesma fração nos dois planos: mesmo ângulo, comprimento proporcional ao raio
            Assert.Equal(2.0 / 3.835, bridge.Sum(m => m.Lower.Length), 9);
            // só a 1ª passada para na ponte, mas todas mantêm a divisão
            Assert.All(path.Passes.Skip(1), p => Assert.Equal(-1, p.BridgeStart));
            Assert.All(path.Passes, p => Assert.Equal(3, p.Contour.Count));
        }

        [Theory]
        [InlineData(true, Compensation.Right)]   // furo, horário
        [InlineData(false, Compensation.Left)]   // furo, anti-horário
        public void Path_IsContinuousAndTangentAtTheEntry(bool clockwise, Compensation side)
        {
            var contour = TwoPlaneContour.Circles(new Point2(1, -2), 4.0, new Point2(1.5, -2), 5.0, entryAngleDeg: 30, clockwise: clockwise);
            var cut = new CutParameters { StartX = 1, StartY = -2, Side = side, LeadRadius = 0.8, BridgeLength = 2.5 };

            var path = WirePathBuilder.Build(contour, cut);

            foreach (var pass in path.Passes)
            {
                var moves = pass.LeadIn.Concat(pass.Contour).Concat(pass.LeadOut).Concat(new[] { pass.Return }).ToList();
                foreach (Func<WireMove, Segment> plane in new Func<WireMove, Segment>[] { m => m.Lower, m => m.Upper })
                {
                    Assert.Equal(0, plane(moves[0]).Start.DistanceTo(path.Start), 9);
                    for (int i = 1; i < moves.Count; i++)
                        Assert.Equal(0, plane(moves[i - 1]).End.DistanceTo(plane(moves[i]).Start), 9);
                    Assert.Equal(0, plane(moves[moves.Count - 1]).End.DistanceTo(path.Start), 9);

                    // reta tangente ao arco de entrada, arco tangente ao contorno, saída tangente à reta de volta
                    AssertTangent(plane(pass.LeadIn[0]).TangentAt(1), plane(pass.LeadIn[1]).TangentAt(0));
                    AssertTangent(plane(pass.LeadIn[1]).TangentAt(1), plane(pass.Contour[0]).TangentAt(0));
                    AssertTangent(plane(pass.Contour[pass.Contour.Count - 1]).TangentAt(1), plane(pass.LeadOut[0]).TangentAt(0));
                    AssertTangent(plane(pass.LeadOut[0]).TangentAt(1), plane(pass.Return).TangentAt(0));
                }
            }
        }

        static void AssertTangent(Point2 a, Point2 b)
        {
            Assert.Equal(1.0, Point2.Dot(a, b), 6);
        }

        [Fact]
        public void GeneratedProgram_ReadsBackClean()
        {
            var profile = WedmTestProfiles.Sample109();
            var contour = TwoPlaneContour.Circles(new Point2(0, 0), 3.0, new Point2(0, 0), 3.0);
            var text = IsoWriter.Write(Cut20Post.Generate(WirePathBuilder.Build(contour, profile.Cut), SampleJob(), profile), profile);

            var path = IsoInterpreter.Interpret(IsoReader.Parse(text));

            Assert.Empty(path.Warnings);
            Assert.Empty(IsoInterpreter.CheckArcs(path));
            Assert.True(path.Ended);
            Assert.Single(path.Moves, m => m.StopBefore);
        }

        [Fact]
        public void StartHoleInsideTheLeadArc_IsRefused()
        {
            // entrada R0,5 no topo de um furo R0,6: o centro do arco fica a 0,1 mm do furo de partida
            var contour = TwoPlaneContour.Circles(new Point2(0, 0), 0.6, new Point2(0, 0), 0.6);
            var ex = Assert.Throws<ArgumentException>(() => WirePathBuilder.Build(contour, new CutParameters()));
            Assert.Contains("Furo de partida dentro do arco de entrada", ex.Message);
        }

        [Fact]
        public void DifferentElementCounts_AreRefused()
        {
            var a = new Point2(0, 2);
            var ex = Assert.Throws<ArgumentException>(() => new TwoPlaneContour(
                new[] { Segment.Arc(a, a, new Point2(0, 0), true) },
                new[] { Segment.Arc(new Point2(0, 3), new Point2(0, -3), new Point2(0, 0), true),
                        Segment.Arc(new Point2(0, -3), new Point2(0, 3), new Point2(0, 0), true) }));
            Assert.Contains("números de elementos diferentes", ex.Message);
        }
    }
}
