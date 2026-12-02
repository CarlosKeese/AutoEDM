using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using AutoEDM.WireCam.Geometry;
using AutoEDM.WireCam.Iso;

namespace AutoEDM.WireCam.Simulation
{
    /// <summary>Posição do fio: ponto na base (plano principal) e no plano de cima, numa distância do caminho.</summary>
    public struct WireSample
    {
        public Point2 Lower;
        public Point2 Upper;
        /// <summary>Índice em <see cref="WireSimulation.Moves"/>.</summary>
        public int Move;
        /// <summary>Distância percorrida desde o início do programa (mm, no plano de trecho mais longo).</summary>
        public double Distance;
    }

    /// <summary>Um movimento do ISO já pronto para desenhar.</summary>
    public sealed class SimMove
    {
        public IsoMove Source { get; set; }
        /// <summary>Passada (1, 2, 3…) pelo registrador H; 0 = antes da 1ª passada.</summary>
        public int Pass { get; set; }
        public bool Rapid { get; set; }
        /// <summary>Com compensação (G41/G42) ativa: é corte de verdade. Sem ela, entrada/saída do furo.</summary>
        public bool Compensated { get; set; }
        public double Length { get; set; }
        public double StartDistance { get; set; }
        public int FirstSample { get; set; }
        public int LastSample { get; set; }
    }

    /// <summary>
    /// F4 do CAM de fio (docs/PLANO_WEDM_CAM.md): o caminho do fio lido DO ISO (não do modelo), amostrado para desenhar e
    /// animar. Base e topo de cada bloco são percorridos na MESMA fração (o controle interpola os dois planos juntos),
    /// então cada amostra é uma posição do fio: uma reta da base ao topo. As alturas dos planos vêm dos comentários do
    /// cabeçalho ("Altura do Plano Principal", "Altura da Peça"), o único lugar onde o programa as leva.
    /// O caminho é o PROGRAMADO: a compensação do fio (H, preenchido na máquina) não é aplicada.
    /// </summary>
    public sealed class WireSimulation
    {
        /// <summary>Passo angular máximo da amostragem dos arcos.</summary>
        const double ArcStepRad = 4 * Math.PI / 180;

        public IsoPath Path { get; private set; }
        public List<SimMove> Moves { get; } = new List<SimMove>();
        public List<WireSample> Samples { get; } = new List<WireSample>();
        public double Length { get; private set; }

        public double MainPlaneHeight { get; private set; }
        public double PartHeight { get; private set; }
        /// <summary>As alturas vieram do cabeçalho; false = não achadas (desenha com 0 e 1/3 do tamanho do caminho).</summary>
        public bool HeightsFromProgram { get; private set; }
        public double UpperZ { get { return MainPlaneHeight + PartHeight; } }

        public int PassCount { get; private set; }
        /// <summary>
        /// Maior inclinação do fio em todo o programa (graus), entradas e saídas incluídas: é o que se compara com o
        /// limite de conicidade da máquina. Na entrada R0,5 o fio inclina mais que no contorno (planos com raios diferentes).
        /// </summary>
        public double MaxTaperDeg { get; private set; }
        public int StopCount { get; private set; }

        /// <summary>O programa tem blocos de dois planos (cônico). Falso = corte reto (2D).</summary>
        public bool TwoPlane { get; private set; }

        /// <summary>Avisos do interpretador + arcos que não fecham.</summary>
        public List<string> Problems { get; } = new List<string>();

        public double MinX { get; private set; }
        public double MinY { get; private set; }
        public double MaxX { get; private set; }
        public double MaxY { get; private set; }

        static readonly Regex MainPlaneRx = new Regex(@"Altura do Plano Principal\s*=\s*(-?[\d.]+)", RegexOptions.IgnoreCase);
        static readonly Regex PartRx = new Regex(@"Altura da Pe\S*a\s*=\s*(-?[\d.]+)", RegexOptions.IgnoreCase);

        public static WireSimulation Build(IsoProgram program)
        {
            var sim = new WireSimulation { Path = IsoInterpreter.Interpret(program) };
            sim.ReadHeights(program);
            sim.Problems.AddRange(sim.Path.Warnings);
            sim.Problems.AddRange(IsoInterpreter.CheckArcs(sim.Path));
            if (!sim.Path.Ended) sim.Problems.Add("O programa não termina em M02/M30.");
            sim.Sample();
            sim.TwoPlane = program.Blocks.Any(b => b.HasUpper);
            if (!sim.HeightsFromProgram)
            {
                double size = Math.Max(sim.MaxX - sim.MinX, sim.MaxY - sim.MinY);
                sim.PartHeight = size > 0 ? size / 3 : 10;
                // no 2D o Pitágoras não grava as alturas (amostra 15335.201): só é problema no programa cônico
                if (sim.TwoPlane)
                    sim.Problems.Add("Alturas dos planos não achadas no cabeçalho: a vista 3D usa uma altura de desenho.");
            }
            sim.MeasureTaper();
            return sim;
        }

        void ReadHeights(IsoProgram program)
        {
            bool main = false, part = false;
            foreach (var c in program.Lines.OfType<IsoCommentLine>())
            {
                var m = MainPlaneRx.Match(c.Text ?? "");
                if (m.Success) { MainPlaneHeight = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); main = true; }
                m = PartRx.Match(c.Text ?? "");
                if (m.Success) { PartHeight = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); part = true; }
            }
            HeightsFromProgram = main && part;
        }

        void Sample()
        {
            MinX = MinY = double.MaxValue;
            MaxX = MaxY = double.MinValue;
            int pass = 0;
            double distance = 0;
            for (int i = 0; i < Path.Moves.Count; i++)
            {
                var m = Path.Moves[i];
                if (m.OffsetRegister > 0) pass = m.OffsetRegister;
                if (m.StopBefore) StopCount++;
                double len = Math.Max(m.Lower.Length, m.Upper.Length);
                var sm = new SimMove
                {
                    Source = m, Pass = pass, Rapid = m.Lower.Kind == SegmentKind.Rapid,
                    Compensated = m.Compensation != Compensation.None,
                    Length = len, StartDistance = distance, FirstSample = Samples.Count,
                };
                int n = Math.Max(1, (int)Math.Ceiling(Math.Max(Sweep(m.Lower), Sweep(m.Upper)) / ArcStepRad));
                for (int k = 0; k <= n; k++)
                {
                    if (k == 0 && Samples.Count > 0 && Samples[Samples.Count - 1].Distance == distance &&
                        Samples[Samples.Count - 1].Lower.DistanceTo(m.Lower.Start) < 1e-9 &&
                        Samples[Samples.Count - 1].Upper.DistanceTo(m.Upper.Start) < 1e-9)
                    {
                        // continua do fim do movimento anterior: a 1ª amostra é a mesma, não repete
                        sm.FirstSample = Samples.Count - 1;
                        continue;
                    }
                    double t = (double)k / n;
                    var s = new WireSample { Lower = m.Lower.PointAt(t), Upper = m.Upper.PointAt(t), Move = i, Distance = distance + len * t };
                    Samples.Add(s);
                    Grow(s.Lower);
                    Grow(s.Upper);
                }
                sm.LastSample = Samples.Count - 1;
                Moves.Add(sm);
                distance += len;
            }
            Length = distance;
            PassCount = Moves.Count == 0 ? 0 : Moves.Max(x => x.Pass);
            if (Samples.Count == 0) { MinX = MinY = MaxX = MaxY = 0; }
        }

        static double Sweep(Segment s) { return s.IsArc ? s.Sweep : 0; }

        void Grow(Point2 p)
        {
            MinX = Math.Min(MinX, p.X); MaxX = Math.Max(MaxX, p.X);
            MinY = Math.Min(MinY, p.Y); MaxY = Math.Max(MaxY, p.Y);
        }

        void MeasureTaper()
        {
            if (PartHeight <= 0) return;
            foreach (var m in Moves)
                for (int k = m.FirstSample; k <= m.LastSample; k++)
                {
                    double off = Samples[k].Lower.DistanceTo(Samples[k].Upper);
                    MaxTaperDeg = Math.Max(MaxTaperDeg, Math.Atan2(off, PartHeight) * 180 / Math.PI);
                }
        }

        /// <summary>Posição EXATA do fio a <paramref name="distance"/> mm do início (no próprio elemento, não nas amostras).</summary>
        public WireSample At(double distance)
        {
            if (Moves.Count == 0) return new WireSample();
            distance = Math.Max(0, Math.Min(Length, distance));
            int lo = 0, hi = Moves.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Moves[mid].StartDistance <= distance) lo = mid; else hi = mid - 1;
            }
            // movimento de comprimento zero no mesmo ponto: fica com o último que começa ali
            var m = Moves[lo];
            double t = m.Length <= 0 ? 1 : Math.Min(1, (distance - m.StartDistance) / m.Length);
            return new WireSample { Lower = m.Source.Lower.PointAt(t), Upper = m.Source.Upper.PointAt(t), Move = lo, Distance = distance };
        }

        /// <summary>
        /// Projeção da vista 3D: gira <paramref name="yawDeg"/> em torno de Z e inclina <paramref name="pitchDeg"/> (0 = de
        /// lado, 90 = de cima). Devolve a coordenada horizontal e a vertical da tela (vertical para CIMA) e a profundidade.
        /// </summary>
        public static void Project(double x, double y, double z, double yawDeg, double pitchDeg, out double u, out double v, out double depth)
        {
            double yaw = yawDeg * Math.PI / 180, pitch = pitchDeg * Math.PI / 180;
            double xr = x * Math.Cos(yaw) - y * Math.Sin(yaw);
            double yr = x * Math.Sin(yaw) + y * Math.Cos(yaw);
            u = xr;
            v = z * Math.Cos(pitch) + yr * Math.Sin(pitch);
            depth = yr * Math.Cos(pitch) - z * Math.Sin(pitch);
        }
    }
}
