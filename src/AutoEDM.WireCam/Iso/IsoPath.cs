using System;
using System.Collections.Generic;

namespace AutoEDM.WireCam.Iso
{
    public struct Point2
    {
        public Point2(double x, double y) { X = x; Y = y; }
        public double X { get; }
        public double Y { get; }

        public double DistanceTo(Point2 o)
        {
            double dx = X - o.X, dy = Y - o.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public override string ToString()
        {
            return "(" + X.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "; " +
                   Y.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + ")";
        }
    }

    public enum SegmentKind { Rapid, Line, ArcCw, ArcCcw }

    public enum Compensation { None, Left, Right }

    /// <summary>Um trecho do caminho num plano. Arco: centro absoluto (o ISO dá I/J incrementais ao início).</summary>
    public sealed class IsoSegment
    {
        public SegmentKind Kind { get; set; }
        public Point2 Start { get; set; }
        public Point2 End { get; set; }
        public Point2 Center { get; set; }

        public bool IsArc { get { return Kind == SegmentKind.ArcCw || Kind == SegmentKind.ArcCcw; } }

        /// <summary>Raio no início; num arco bem formado é igual ao do fim (ver <see cref="IsoInterpreter.CheckArcs"/>).</summary>
        public double Radius { get { return Start.DistanceTo(Center); } }

        public double Length
        {
            get
            {
                if (!IsArc) return Start.DistanceTo(End);
                double a0 = Math.Atan2(Start.Y - Center.Y, Start.X - Center.X);
                double a1 = Math.Atan2(End.Y - Center.Y, End.X - Center.X);
                double sweep = Kind == SegmentKind.ArcCcw ? a1 - a0 : a0 - a1;
                while (sweep <= 1e-12) sweep += 2 * Math.PI; // início = fim: volta inteira
                return sweep * Radius;
            }
        }
    }

    /// <summary>Um movimento do fio: o trecho na base e o trecho em cima, com o estado da máquina naquele ponto.</summary>
    public sealed class IsoMove
    {
        public int SourceLine { get; set; }
        public int? BlockNumber { get; set; }
        public IsoSegment Lower { get; set; }
        public IsoSegment Upper { get; set; }
        public Compensation Compensation { get; set; }
        /// <summary>Registrador do offset em uso (H001 → 1), ou -1.</summary>
        public int OffsetRegister { get; set; } = -1;
        /// <summary>Último código C em vigor (regime de corte; hipótese, ver o plano), ou -1.</summary>
        public int Condition { get; set; } = -1;
        /// <summary>Houve M00 (parada para o operador) desde o movimento anterior.</summary>
        public bool StopBefore { get; set; }
    }

    /// <summary>O caminho do fio interpretado a partir do ISO.</summary>
    public sealed class IsoPath
    {
        public List<IsoMove> Moves { get; } = new List<IsoMove>();

        /// <summary>Códigos que o interpretador não conhece ou situações fora do formato previsto. Não param a leitura.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>O programa terminou em M02/M30.</summary>
        public bool Ended { get; set; }
    }
}
