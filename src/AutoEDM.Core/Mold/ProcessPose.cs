using System;
using System.Linq;

namespace AutoEDM.Mold
{
    /// <summary>Lado da peça que fica para cima (+Z) na montagem de processo.</summary>
    public enum UpSide { PlusZ, MinusZ, PlusX, MinusX, PlusY, MinusY }

    /// <summary>
    /// A pose da peça na montagem de erosão ou de corte a fio: rotação própria linha a linha (<c>p' = R · p + t</c>)
    /// e translação. Lógica pura: serve qualquer unidade, desde que seja a mesma em tudo.
    /// </summary>
    public static class ProcessPose
    {
        public static readonly UpSide[] All = { UpSide.PlusZ, UpSide.MinusZ, UpSide.PlusX, UpSide.MinusX, UpSide.PlusY, UpSide.MinusY };

        public static string Label(UpSide up)
        {
            switch (up)
            {
                case UpSide.MinusZ: return "−Z";
                case UpSide.PlusX: return "+X";
                case UpSide.MinusX: return "−X";
                case UpSide.PlusY: return "+Y";
                case UpSide.MinusY: return "−Y";
                default: return "+Z";
            }
        }

        public static double[] NormalOf(UpSide up)
        {
            switch (up)
            {
                case UpSide.MinusZ: return new double[] { 0, 0, -1 };
                case UpSide.PlusX: return new double[] { 1, 0, 0 };
                case UpSide.MinusX: return new double[] { -1, 0, 0 };
                case UpSide.PlusY: return new double[] { 0, 1, 0 };
                case UpSide.MinusY: return new double[] { 0, -1, 0 };
                default: return new double[] { 0, 0, 1 };
            }
        }

        /// <summary>O eixo da peça em que a normal está (tolerância de 0,01°); null = face inclinada.</summary>
        public static UpSide? AxisOf(double[] n)
        {
            double[] u = Unit(n);
            if (u == null) return null;
            int k = Enumerable.Range(0, 3).OrderByDescending(i => Math.Abs(u[i])).First();
            double off = Math.Sqrt(Enumerable.Range(0, 3).Where(i => i != k).Sum(i => u[i] * u[i]));
            if (off > 1.75e-4) return null;
            bool plus = u[k] > 0;
            return k == 0 ? (plus ? UpSide.PlusX : UpSide.MinusX) : k == 1 ? (plus ? UpSide.PlusY : UpSide.MinusY) : (plus ? UpSide.PlusZ : UpSide.MinusZ);
        }

        /// <summary>Rotação própria que leva o lado escolhido para +Z.</summary>
        public static double[] Rotation(UpSide up)
        {
            switch (up)
            {
                case UpSide.MinusZ: return new double[] { 1, 0, 0, 0, -1, 0, 0, 0, -1 };   // 180° em X
                case UpSide.PlusX: return new double[] { 0, 0, -1, 0, 1, 0, 1, 0, 0 };     // +X → +Z (giro em Y)
                case UpSide.MinusX: return new double[] { 0, 0, 1, 0, 1, 0, -1, 0, 0 };    // −X → +Z
                case UpSide.PlusY: return new double[] { 1, 0, 0, 0, 0, -1, 0, 1, 0 };     // +Y → +Z (giro em X)
                case UpSide.MinusY: return new double[] { 1, 0, 0, 0, 0, 1, 0, -1, 0 };    // −Y → +Z
                default: return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
            }
        }

        /// <summary>
        /// Rotação própria que leva uma normal qualquer para +Z. Num eixo da peça é a de <see cref="Rotation"/>; numa
        /// face inclinada, o X da montagem é o eixo da peça menos alinhado com a normal, projetado no plano.
        /// </summary>
        public static double[] RotationFor(double[] normal)
        {
            double[] n = Unit(normal);
            if (n == null) throw new ArgumentException("normal nula.", nameof(normal));
            UpSide? axis = AxisOf(n);
            if (axis != null) return Rotation(axis.Value);

            double[] seed = Math.Abs(n[0]) < 0.9 ? new[] { 1.0, 0.0, 0.0 } : new[] { 0.0, 1.0, 0.0 };
            double d = Dot(seed, n);
            double[] x = Unit(new[] { seed[0] - d * n[0], seed[1] - d * n[1], seed[2] - d * n[2] });
            double[] y = { n[1] * x[2] - n[2] * x[1], n[2] * x[0] - n[0] * x[2], n[0] * x[1] - n[1] * x[0] };
            return new[] { x[0], x[1], x[2], y[0], y[1], y[2], n[0], n[1], n[2] };
        }

        /// <summary>Os 8 cantos da caixa, em sequência x,y,z — entrada de <see cref="Extents"/>.</summary>
        public static double[] Corners(double[] boxMin, double[] boxMax)
        {
            var pts = new double[24];
            for (int c = 0; c < 8; c++)
            {
                pts[c * 3] = (c & 1) == 0 ? boxMin[0] : boxMax[0];
                pts[c * 3 + 1] = (c & 2) == 0 ? boxMin[1] : boxMax[1];
                pts[c * 3 + 2] = (c & 4) == 0 ? boxMin[2] : boxMax[2];
            }
            return pts;
        }

        /// <summary>Caixa dos pontos (x,y,z em sequência) depois da rotação.</summary>
        public static void Extents(double[] r, double[] points, out double[] lo, out double[] hi)
        {
            lo = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            hi = new[] { double.MinValue, double.MinValue, double.MinValue };
            for (int p = 0; p + 2 < points.Length; p += 3)
                for (int i = 0; i < 3; i++)
                {
                    double v = r[i * 3] * points[p] + r[i * 3 + 1] * points[p + 1] + r[i * 3 + 2] * points[p + 2];
                    if (v < lo[i]) lo[i] = v;
                    if (v > hi[i]) hi[i] = v;
                }
        }

        /// <summary>
        /// Translação depois da rotação. X e Y: o centro da caixa na origem, ou <paramref name="zeroXY"/> (ponto da
        /// peça). Z: <paramref name="baseAtZero"/> = a base da peça em Z = <paramref name="shim"/>, a altura do calço
        /// embaixo dela, 0 sem calço (corte a fio); senão o topo, ou o plano que passa por <paramref name="planePoint"/>
        /// (erosão: a face de fechamento).
        /// </summary>
        public static double[] Translation(double[] r, double[] lo, double[] hi, bool baseAtZero, double[] planePoint, double[] zeroXY, double shim = 0)
        {
            double x = -(lo[0] + hi[0]) / 2, y = -(lo[1] + hi[1]) / 2;
            if (zeroXY != null)
            {
                x = -(r[0] * zeroXY[0] + r[1] * zeroXY[1] + r[2] * zeroXY[2]);
                y = -(r[3] * zeroXY[0] + r[4] * zeroXY[1] + r[5] * zeroXY[2]);
            }
            double z = baseAtZero ? shim - lo[2]
                : planePoint != null ? -(r[6] * planePoint[0] + r[7] * planePoint[1] + r[8] * planePoint[2])
                : -hi[2];
            return new[] { x, y, z };
        }

        private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        private static double[] Unit(double[] v)
        {
            if (v == null || v.Length < 3) return null;
            double len = Math.Sqrt(Dot(v, v));
            return len < 1e-9 ? null : new[] { v[0] / len, v[1] / len, v[2] / len };
        }
    }
}
