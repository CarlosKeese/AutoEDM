using System;
using System.IO;
using System.Linq;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;
using AutoEDM.WireCam.Post;
using Xunit;

namespace AutoEDM.Core.Tests
{
    /// <summary>
    /// Fase F1 do CAM de fio (docs/PLANO_WEDM_CAM.md): ler e reescrever o ISO da CUT 20.
    /// A amostra é um furo cônico (Ø4 em Z0, Ø7,67 a 70 mm), 3 passadas, ponte de 1 mm na 1ª,
    /// gerada e pós-processada no Pitágoras em 2026-12-01 (cabeçalho sem os dados do cliente).
    /// </summary>
    public class IsoProgramTests
    {
        const string Sample = "furo_conico_3passadas.ISO";

        static string GoldenPath(string name)
        {
            return Path.Combine(AppContext.BaseDirectory, "Wedm", "Golden", name);
        }

        static IsoProgram ReadSample(PostProfile profile)
        {
            return IsoReader.ReadFile(GoldenPath(Sample), profile.GetEncoding());
        }

        [Fact]
        public void Sample_RoundTrip_IsByteIdentical()
        {
            var profile = PostProfile.Cut20Pitagoras();
            var original = File.ReadAllBytes(GoldenPath(Sample));

            var rewritten = IsoWriter.ToBytes(ReadSample(profile), profile);

            Assert.Equal(original, rewritten);
        }

        [Fact]
        public void Sample_Structure()
        {
            var program = ReadSample(PostProfile.Cut20Pitagoras());

            Assert.Equal(57, program.Lines.Count);
            var regs = program.Lines.OfType<IsoRegisterLine>().ToList();
            Assert.Equal(Enumerable.Range(0, 7), regs.Select(r => r.Index));
            Assert.All(regs, r => Assert.Equal(0.0, r.Value));

            var blocks = program.Blocks.ToList();
            Assert.Equal(41, blocks.Count);
            Assert.Equal(Enumerable.Range(1, 41), blocks.Select(b => b.Number.Value));
            Assert.Equal(" USINAGEM 0002 ", blocks[2].Comment);

            var leadIn = blocks[6]; // N0007 G01 X-0.4714 Y1.3333 : G01 X-0.4943 Y3.26
            Assert.True(leadIn.HasUpper);
            Assert.Equal(-0.4714, leadIn.Find('X').Value);
            Assert.Equal(3.26, leadIn.UpperWords.Single(w => w.Address == 'Y').Value);
        }

        [Fact]
        public void Sample_Path_MatchesTheMeasuredGeometry()
        {
            var path = IsoInterpreter.Interpret(ReadSample(PostProfile.Cut20Pitagoras()));

            Assert.Empty(path.Warnings);
            Assert.True(path.Ended);
            Assert.Empty(IsoInterpreter.CheckArcs(path));

            // 3 passadas, cada uma com o offset H e o regime C da própria passada
            var cutting = path.Moves.Where(m => m.Compensation == Compensation.Right).ToList();
            Assert.Equal(new[] { 1, 2, 3 }, cutting.Select(m => m.OffsetRegister).Distinct());

            // entrada: reta tangente ao arco R0,5 a partir do centro do furo (√(1,5² − 0,5²) na base)
            var first = path.Moves[0];
            Assert.Equal(SegmentKind.Line, first.Lower.Kind);
            Assert.Equal(Math.Sqrt(2), first.Lower.Length, 3);
            var entry = path.Moves[1];
            Assert.Equal(0.5, entry.Lower.Radius, 3);
            Assert.Equal(0.5, entry.Upper.Radius, 3);

            // contorno: R2 na base e R3,835 em cima, horário
            var contour = path.Moves[2];
            Assert.Equal(SegmentKind.ArcCw, contour.Lower.Kind);
            Assert.Equal(2.0, contour.Lower.Radius, 4);
            Assert.Equal(3.835, contour.Upper.Radius, 4);

            // ponte: 1 parada (M00) só na 1ª passada, e o trecho depois dela mede 1 mm em cima
            var stops = path.Moves.Where(m => m.StopBefore).ToList();
            var bridge = Assert.Single(stops);
            Assert.Equal(1, bridge.OffsetRegister);
            Assert.Equal(1.0, bridge.Upper.Length, 2);
        }

        [Theory]
        [InlineData(0.0, "0.")]
        [InlineData(-0.00001, "0.")]
        [InlineData(2.0, "2.")]
        [InlineData(-2.0, "-2.")]
        [InlineData(3.26, "3.26")]
        [InlineData(-0.4714, "-0.4714")]
        [InlineData(1.33333, "1.3333")]
        [InlineData(0.00005, "0.0001")]
        public void Decimal_FollowsTheMachineFormat(double value, string expected)
        {
            Assert.Equal(expected, IsoNumber.FormatDecimal(value, 4));
        }

        [Fact]
        public void Words_UseTheProfileDigits()
        {
            var p = PostProfile.Cut20Pitagoras();
            Assert.Equal("C096", IsoWriter.FormatWord(new IsoWord('C', 96), p));
            Assert.Equal("H001", IsoWriter.FormatWord(new IsoWord('H', 1), p));
            Assert.Equal("G02", IsoWriter.FormatWord(new IsoWord('G', 2), p));
            Assert.Equal("M00", IsoWriter.FormatWord(new IsoWord('M', 0), p));
            Assert.Equal("X-0.4714", IsoWriter.FormatWord(new IsoWord('X', -0.4714), p));
        }

        [Fact]
        public void Comparer_IgnoresHeaderAndNoiseBelowTolerance()
        {
            var p = PostProfile.Cut20Pitagoras();
            var a = ReadSample(p);
            var text = File.ReadAllText(GoldenPath(Sample), p.GetEncoding())
                .Replace("( 01/12/2026 14:11:32 )", "( 02/12/2026 08:00:00 )")
                .Replace("N0010 G02 X0. Y-2. I0. J-2.", "N0010 G02 X0.00004 Y-2. I0. J-2.");

            Assert.Empty(IsoComparer.Compare(a, IsoReader.Parse(text)));
        }

        [Fact]
        public void Comparer_ReportsARealDifference()
        {
            var p = PostProfile.Cut20Pitagoras();
            var a = ReadSample(p);
            var text = File.ReadAllText(GoldenPath(Sample), p.GetEncoding())
                .Replace("N0015 G02 X0.4714 Y1.3333 I0. J-0.5 : G02 X0.4943 Y3.26", "N0015 G02 X0.4714 Y1.3333 I0. J-0.5 : G02 X0.4953 Y3.26");

            var diffs = IsoComparer.Compare(a, IsoReader.Parse(text));

            var d = Assert.Single(diffs);
            Assert.Contains("topo", d);
            Assert.Contains("X0.4943", d);
        }

        [Fact]
        public void ArcCheck_CatchesAWrongCenter()
        {
            // centro em (0,3; 0,1): raio 1,92 no início e 2,12 no fim (um centro deslocado só em X seria
            // equidistante das duas pontas e passaria)
            var text = "N0001 G92 X0. Y0. ;\r\nN0002 G01 X0. Y2. ;\r\nN0003 G02 X0. Y-2. I0.3 J-1.9 ;\r\n";

            var problems = IsoInterpreter.CheckArcs(IsoInterpreter.Interpret(IsoReader.Parse(text)));

            // bloco sem ':' é corte reto: o topo repete a base, e o defeito aparece nos dois planos
            Assert.Equal(2, problems.Count);
            Assert.Contains(problems, p => p.StartsWith("Linha 3 (base)"));
            Assert.Contains(problems, p => p.StartsWith("Linha 3 (topo)"));
        }

        [Theory]
        [InlineData("N0001 G01 X1. Y2.", "não termina em ';'")]
        [InlineData("N0001 G01 X1. * Y2. ;", "caractere inesperado")]
        [InlineData("N0001 G01 X1. : ;", "plano de cima vazio")]
        [InlineData("N0001 ( a ) G01 ;", "depois do comentário")]
        public void Reader_RejectsWhatTheFormatDoesNotForesee(string line, string message)
        {
            var ex = Assert.Throws<FormatException>(() => IsoReader.Parse(line + "\r\n"));
            Assert.Contains("linha 1", ex.Message);
            Assert.Contains(message, ex.Message);
        }

        [Fact]
        public void Profile_DefaultLoads()
        {
            var p = PostProfile.Cut20Pitagoras();
            Assert.Equal(4, p.Decimals);
            Assert.Equal(" : ", p.PlaneSeparator);
            Assert.Equal(3, p.DigitsOf('c'));
            Assert.Equal(-1, p.DigitsOf('X'));
        }
    }
}
