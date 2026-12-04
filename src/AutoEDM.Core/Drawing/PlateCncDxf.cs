using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AutoEDM.Drawing
{
    public enum CncEntityKind { Line, Arc, Circle }

    /// <summary>
    /// Uma entidade do DXF de corte, em MILÍMETROS no plano da vista.
    /// Line: x1 y1 x2 y2 · Arc: cx cy r a0 a1 (graus, anti-horário de a0 a a1) · Circle: cx cy r.
    /// </summary>
    public sealed class CncEntity
    {
        public string Layer { get; }
        public CncEntityKind Kind { get; }
        public double[] V { get; }

        public CncEntity(string layer, CncEntityKind kind, params double[] v)
        {
            Layer = layer;
            Kind = kind;
            V = v;
        }
    }

    /// <summary>
    /// Regras puras do DXF de corte CNC de chapa plástica (testáveis sem a Solid Edge).
    ///
    /// Por que o DXF não sai do <c>SaveAsFlatDXFEx</c> (medido na revisão PVC/PC do SaltSpray, 2026-11-24):
    /// com canais de profundidade parcial, a face do lado dos canais vem partida em tiras quando o canal
    /// atravessa a peça (a 301.03 virava uma tira de 204 x 133 em vez de 204 x 300); do lado inteiro as
    /// camadas da SE misturam furo passante com parede de canal (UP_FEATURES/DOWN_FEATURES) e ainda trazem
    /// linhas de centro. Para a fresadora isso corta o que era para rebaixar. Por isso o DXF é escrito a
    /// partir dos laços do modelo, em duas famílias de camada:
    ///   CORTE              = contorno + recortes passantes (todos os laços da face inteira)
    ///   CANAL_PROF_&lt;d&gt;MM   = cada canal/rebaixo, contorno fechado, profundidade d a partir da face vista
    /// </summary>
    public static class PlateCncDxf
    {
        public const string CutLayer = "CORTE";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly CultureInfo Pt = new CultureInfo("pt-BR");

        /// <summary>Camada de um canal: "CANAL_PROF_3MM", "CANAL_PROF_2_5MM"; do lado oposto ao visto, "CANAL_VERSO_PROF_…".</summary>
        public static string GrooveLayer(double depthMm, bool backSide)
        {
            string d = Math.Round(depthMm, 1).ToString("0.#", Inv).Replace('.', '_');
            return (backSide ? "CANAL_VERSO_PROF_" : "CANAL_PROF_") + d + "MM";
        }

        /// <summary>
        /// Material como vai no nome do arquivo: o nome em português de <see cref="MaterialLabel"/>, sem
        /// acento ("PC" → "POLICARBONATO", "Acrylic, high impact grade" → "ACRILICO"); vazio → "SEM MATERIAL".
        /// </summary>
        public static string MaterialName(string material) => RemoveAccents(MaterialLabel(material));

        /// <summary>
        /// Nome do material em português, como no título da peça e nas notas do desenho ("ACRÍLICO",
        /// "POLICARBONATO", "PVC", "PEAD"…). A biblioteca da SE traz nomes em inglês ("Acrylic, high
        /// impact grade") — no SaltSpray (2026-12-04) cada DXF de acrílico teve de ser renomeado à mão.
        /// Material que não está na lista vai como veio, em maiúsculas.
        /// </summary>
        public static string MaterialLabel(string material)
        {
            string m = (material ?? "").Trim();
            if (m.Length == 0) return "SEM MATERIAL";
            string k = RemoveAccents(m).ToUpperInvariant();
            if (k == "PC" || k.Contains("POLYCARBONATE") || k.Contains("POLICARBONATO")) return "POLICARBONATO";
            if (k.Contains("ACRYL") || k.Contains("ACRIL") || k.Contains("PMMA")) return "ACRÍLICO";
            if (k == "PVC" || k.StartsWith("PVC ") || k.Contains("POLYVINYL") || k.Contains("POLIVINIL")) return "PVC";
            if (k.Contains("PEAD") || k.Contains("HDPE") || k.Contains("HIGH DENSITY POLYETHYLENE") || k.Contains("POLYETHYLENE, HIGH DENSITY")) return "PEAD";
            if (k.Contains("POLYPROPYLENE") || k.Contains("POLIPROPILENO")) return "POLIPROPILENO";
            if (k.Contains("NYLON") || k.Contains("POLYAMIDE") || k.Contains("POLIAMIDA")) return "NYLON";
            if (k.Contains("ACETAL") || k == "POM") return "POLIACETAL";
            return m.ToUpperInvariant();
        }

        /// <summary>Plástico (corte em fresadora CNC) ou não (metal, corte a laser)?</summary>
        public static bool IsPlastic(string materialLabel)
        {
            switch (RemoveAccents(materialLabel ?? "").ToUpperInvariant())
            {
                case "POLICARBONATO": case "ACRILICO": case "PVC": case "PEAD": case "POLIPROPILENO":
                case "NYLON": case "POLIACETAL": return true;
                default: return false;
            }
        }

        public static string RemoveAccents(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>"301.03 - POLICARBONATO - 8,0 mm - 1 pc.dxf" (o padrão dos arquivos de corte da casa).</summary>
        public static string FileName(string code, string material, double thicknessMm, int quantity)
        {
            string name = $"{code} - {MaterialName(material)} - {thicknessMm.ToString("0.0", Pt)} mm - {Math.Max(1, quantity)} pc.dxf";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        /// <summary>
        /// Aresta do fundo de um canal é PAREDE de canal quando existe face lateral que a cobre e que SOBE
        /// do fundo para o lado da abertura. Furo passante no fundo desce (para a outra face) e a lateral
        /// externa de um rebaixo de borda também desce — esses laços não são canal. Sem esta regra, ficar
        /// só com o laço externo do fundo rebaixaria 618 x 504 mm num canal que é um anel de 4 mm (201.01).
        /// </summary>
        /// <param name="p0">início da aresta (m, coordenadas da peça)</param>
        /// <param name="p1">fim da aresta</param>
        /// <param name="sideRanges">caixa envolvente (min, max) de cada face NÃO paralela à chapa</param>
        /// <param name="axis">eixo da espessura (0, 1 ou 2)</param>
        /// <param name="floorZ">cota do fundo no eixo da espessura</param>
        /// <param name="openSide">+1 = o canal abre para o lado +eixo; -1 = para o lado -eixo</param>
        public static bool IsGrooveWall(double[] p0, double[] p1, IEnumerable<double[][]> sideRanges, int axis, double floorZ, int openSide, double tol = 1e-6)
        {
            foreach (double[][] r in sideRanges)
            {
                double[] a = r[0], b = r[1];
                bool covers = true;
                for (int k = 0; k < 3 && covers; k++)
                    covers = Math.Min(p0[k], p1[k]) >= a[k] - tol && Math.Max(p0[k], p1[k]) <= b[k] + tol;
                if (!covers) continue;
                bool rises = openSide > 0
                    ? Math.Abs(a[axis] - floorZ) < tol && b[axis] > floorZ + tol
                    : Math.Abs(b[axis] - floorZ) < tol && a[axis] < floorZ - tol;
                if (rises) return true;
            }
            return false;
        }

        /// <summary>
        /// Aresta amostrada (pontos 2D em mm) vira entidade: 2 pontos = LINE; pontos sobre um círculo =
        /// CIRCLE (fechada) ou ARC; senão, polilinha de LINEs.
        /// </summary>
        public static List<CncEntity> FromSamples(string layer, IList<double[]> q)
        {
            var r = new List<CncEntity>();
            if (q == null || q.Count < 2) return r;
            if (q.Count == 2)
            {
                r.Add(new CncEntity(layer, CncEntityKind.Line, q[0][0], q[0][1], q[1][0], q[1][1]));
                return r;
            }
            double[] a = q[0], m = q[q.Count / 2], b = q[q.Count - 1];
            bool closed = Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) < 1e-4;
            double[] c = Circle(a, q[q.Count / 3], q[2 * q.Count / 3]);
            if (c != null && q.All(t => Math.Abs(Hyp(t[0] - c[0], t[1] - c[1]) - c[2]) < 1e-3))
            {
                if (closed)
                {
                    r.Add(new CncEntity(layer, CncEntityKind.Circle, c[0], c[1], c[2]));
                    return r;
                }
                double a0 = Norm(Ang(a, c)), am = Norm(Ang(m, c)), a1 = Norm(Ang(b, c));
                bool ccw = Norm(am - a0) < Norm(a1 - a0);   // de a0 a a1 no sentido anti-horário passa pelo meio?
                r.Add(ccw ? new CncEntity(layer, CncEntityKind.Arc, c[0], c[1], c[2], a0, a1)
                          : new CncEntity(layer, CncEntityKind.Arc, c[0], c[1], c[2], a1, a0));
                return r;
            }
            for (int i = 0; i + 1 < q.Count; i++)
                r.Add(new CncEntity(layer, CncEntityKind.Line, q[i][0], q[i][1], q[i + 1][0], q[i + 1][1]));
            return r;
        }

        /// <summary>DXF R12 (AC1009), milímetros, CORTE em branco/preto e cada camada de canal numa cor.</summary>
        public static string Write(IList<CncEntity> entities)
        {
            var layers = entities.Select(e => e.Layer).Distinct()
                                 .OrderBy(l => l == CutLayer ? 0 : 1).ThenBy(l => l, StringComparer.Ordinal).ToList();
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            if (entities.Count > 0)
            {
                x0 = entities.Min(e => MinX(e)); x1 = entities.Max(e => MaxX(e));
                y0 = entities.Min(e => MinY(e)); y1 = entities.Max(e => MaxY(e));
            }
            var sb = new StringBuilder();
            Action<int, string> g = (code, v) => sb.Append(code.ToString(Inv).PadLeft(3)).Append("\r\n").Append(v).Append("\r\n");
            g(0, "SECTION"); g(2, "HEADER");
            g(9, "$ACADVER"); g(1, "AC1009");
            g(9, "$INSUNITS"); g(70, "4");
            g(9, "$EXTMIN"); g(10, F(x0)); g(20, F(y0));
            g(9, "$EXTMAX"); g(10, F(x1)); g(20, F(y1));
            g(0, "ENDSEC");
            g(0, "SECTION"); g(2, "TABLES");
            g(0, "TABLE"); g(2, "LTYPE"); g(70, "1");
            g(0, "LTYPE"); g(2, "CONTINUOUS"); g(70, "0"); g(3, "Solid line"); g(72, "65"); g(73, "0"); g(40, "0.0");
            g(0, "ENDTAB");
            g(0, "TABLE"); g(2, "LAYER"); g(70, (layers.Count + 1).ToString(Inv));
            g(0, "LAYER"); g(2, "0"); g(70, "0"); g(62, "7"); g(6, "CONTINUOUS");
            int color = 1;
            foreach (string l in layers)
            {
                g(0, "LAYER"); g(2, l); g(70, "0");
                g(62, (l == CutLayer ? 7 : color++).ToString(Inv)); g(6, "CONTINUOUS");
            }
            g(0, "ENDTAB"); g(0, "ENDSEC");
            g(0, "SECTION"); g(2, "ENTITIES");
            foreach (CncEntity e in entities)
            {
                double[] v = e.V;
                switch (e.Kind)
                {
                    case CncEntityKind.Line:
                        g(0, "LINE"); g(8, e.Layer);
                        g(10, F(v[0])); g(20, F(v[1])); g(30, "0.0"); g(11, F(v[2])); g(21, F(v[3])); g(31, "0.0");
                        break;
                    case CncEntityKind.Arc:
                        g(0, "ARC"); g(8, e.Layer);
                        g(10, F(v[0])); g(20, F(v[1])); g(30, "0.0"); g(40, F(v[2])); g(50, F(v[3])); g(51, F(v[4]));
                        break;
                    default:
                        g(0, "CIRCLE"); g(8, e.Layer);
                        g(10, F(v[0])); g(20, F(v[1])); g(30, "0.0"); g(40, F(v[2]));
                        break;
                }
            }
            g(0, "ENDSEC"); g(0, "EOF");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- auxiliares

        private static double MinX(CncEntity e) => e.Kind == CncEntityKind.Line ? Math.Min(e.V[0], e.V[2]) : e.V[0] - e.V[2];
        private static double MaxX(CncEntity e) => e.Kind == CncEntityKind.Line ? Math.Max(e.V[0], e.V[2]) : e.V[0] + e.V[2];
        private static double MinY(CncEntity e) => e.Kind == CncEntityKind.Line ? Math.Min(e.V[1], e.V[3]) : e.V[1] - e.V[2];
        private static double MaxY(CncEntity e) => e.Kind == CncEntityKind.Line ? Math.Max(e.V[1], e.V[3]) : e.V[1] + e.V[2];

        private static double Hyp(double x, double y) => Math.Sqrt(x * x + y * y);
        private static double Ang(double[] p, double[] c) => Math.Atan2(p[1] - c[1], p[0] - c[0]) * 180 / Math.PI;
        private static double Norm(double a) { a %= 360; if (a < 0) a += 360; return a; }
        private static string F(double v) => Math.Round(v, 4).ToString("0.0###", Inv);

        /// <summary>Círculo pelos 3 pontos (cx, cy, r) ou null se colineares.</summary>
        private static double[] Circle(double[] p1, double[] p2, double[] p3)
        {
            double ax = p1[0], ay = p1[1], bx = p2[0], by = p2[1], cx = p3[0], cy = p3[1];
            double d = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            if (Math.Abs(d) < 1e-9) return null;
            double ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay) + (cx * cx + cy * cy) * (ay - by)) / d;
            double uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx) + (cx * cx + cy * cy) * (bx - ax)) / d;
            return new[] { ux, uy, Hyp(ax - ux, ay - uy) };
        }
    }
}
