using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AutoEDM.Electrode;
using AutoEDM.Interaction;
using AutoEDM.Model;
using AutoEDM.Selection;

namespace AutoEDM.Mold
{
    /// <summary>O plano que o usuário indicou como lado de cima, no espaço da PEÇA.</summary>
    public sealed class UpperPlane
    {
        /// <summary>Normal para fora do material.</summary>
        public double[] Normal;
        /// <summary>Um ponto do plano (mm).</summary>
        public double[] PointMm;

        public string Describe()
        {
            UpSide? axis = ProcessPose.AxisOf(Normal);
            return axis != null
                ? "face " + ProcessPose.Label(axis.Value)
                : string.Format(CultureInfo.InvariantCulture, "face inclinada ({0:0.###}; {1:0.###}; {2:0.###})", Normal[0], Normal[1], Normal[2]);
        }
    }

    /// <summary>Um ponto da peça que pode virar o zero em X e Y.</summary>
    public sealed class SnapPoint
    {
        public double[] PointMm;
        public string Label;
        /// <summary>Raio do círculo inteiro de que o ponto é o centro: clicar na borda também vale. 0 = só o ponto.</summary>
        public double RadiusMm;

        public string Describe() => string.Format(CultureInfo.InvariantCulture,
            "{0} ({1:0.###}; {2:0.###}; {3:0.###})", Label, PointMm[0], PointMm[1], PointMm[2]);
    }

    /// <summary>
    /// O que se clica no modelo para montar a peça no fio ou na erosão (Carlos, 2026-12-16): o plano superior e,
    /// quando o zero não é o centro do bloco, um ponto. O ponto é o mais próximo do clique entre os vértices, os
    /// meios das arestas retas e os centros dos círculos da face clicada. Só leitura.
    /// </summary>
    public static class ProcessSetupPick
    {
        private const int igLine = 167551109, igCircle = 167551105;   // GNTTypePropertyConstants

        /// <summary>O plano da face (normal para fora + um ponto dela); null se ela não é plana ou não dá para ler.</summary>
        public static UpperPlane ReadPlane(object face)
        {
            if (face == null || !EdmAssemblyBuilder.IsPlane(face)) return null;
            if (!EdmAssemblyBuilder.TryOutwardNormal(face, out double[] n)) return null;
            double[] point = null;
            try
            {
                // Um ponto da borda está no plano também quando a face é inclinada (o meio da caixa dela, não).
                foreach (object e in SeDocument.EdgesOf(face))
                    if (EdgeGeometry.TryGetEndPointsMm(e, out double[] a, out _, out _)) { point = a; break; }
            }
            catch { }
            if (point == null && ProcessPose.AxisOf(n) != null && FaceGeometry.TryGetRangeMm(face, out double[] mn, out double[] mx))
                point = new[] { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2, (mn[2] + mx[2]) / 2 };
            return point == null ? null : new UpperPlane { Normal = n, PointMm = point };
        }

        /// <summary>O plano da única face selecionada na PEÇA ativa; null sem seleção útil. Na montagem não sugere.</summary>
        public static UpperPlane FromSelection(object activeDoc)
        {
            try
            {
                if (SeDocument.TypeOf(activeDoc) != 1) return null;   // igPartDocument
                List<object> items = SeDocument.SelectedItems(activeDoc);
                return items.Count == 1 ? ReadPlane(SeDocument.Unwrap(items[0])) : null;
            }
            catch { return null; }
        }

        /// <summary>A face clicada é da peça do arquivo <paramref name="partPath"/>? (ocorrência na montagem, ou o documento ativo)</summary>
        public static bool BelongsTo(PickedFace face, object activeDoc, string partPath)
        {
            string file = null;
            try
            {
                file = face.Occurrence != null
                    ? (string)((dynamic)face.Occurrence).OccurrenceFileName
                    : (string)((dynamic)activeDoc).FullName;
            }
            catch { }
            return string.Equals(file, partPath, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Os pontos notáveis da face (mm, espaço da peça).</summary>
        public static List<SnapPoint> ReadSnapPoints(object face)
        {
            var list = new List<SnapPoint>();
            List<object> edges;
            try { edges = SeDocument.EdgesOf(face); } catch { return list; }
            foreach (object e in edges)
            {
                int type = 0;
                object geo = null;
                try { geo = (object)((dynamic)e).Geometry; type = Convert.ToInt32(((dynamic)geo).Type); } catch { }
                bool ends = EdgeGeometry.TryGetEndPointsMm(e, out double[] a, out double[] b, out _);
                bool closed = !ends || Distance(a, b) < 1e-4;
                if (type == igCircle && TryCircle(geo, out double[] c, out double rad))
                    list.Add(new SnapPoint
                    {
                        PointMm = c, RadiusMm = closed ? rad : 0,
                        Label = string.Format(CultureInfo.InvariantCulture, "centro do {0} Ø{1:0.###}", closed ? "círculo" : "arco", rad * 2),
                    });
                if (closed) continue;   // o "vértice" de um círculo inteiro é só a emenda dele
                list.Add(new SnapPoint { PointMm = a, Label = "vértice" });
                list.Add(new SnapPoint { PointMm = b, Label = "vértice" });
                if (type == igLine)
                    list.Add(new SnapPoint { PointMm = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 }, Label = "meio da aresta" });
            }
            return list;
        }

        /// <summary>O ponto mais próximo do clique; no círculo inteiro vale a menor distância, ao centro ou à borda. Lógica pura.</summary>
        public static SnapPoint Nearest(IEnumerable<SnapPoint> points, double[] hitMm) =>
            points.OrderBy(p =>
            {
                double d = Distance(p.PointMm, hitMm);
                return p.RadiusMm > 0 ? Math.Min(d, Math.Abs(d - p.RadiusMm)) : d;
            }).FirstOrDefault();

        private static bool TryCircle(object circle, out double[] centerMm, out double radiusMm)
        {
            centerMm = null; radiusMm = 0;
            try
            {
                if (!FaceGeometry.TryOneArrayOut(circle, "GetCenterPoint", out double[] c, out _) || c == null || c.Length < 3) return false;
                centerMm = c.Take(3).Select(v => Units.MToMm(v)).ToArray();
                radiusMm = Units.MToMm(Convert.ToDouble(((dynamic)circle).Radius));
                return radiusMm > 0;
            }
            catch { return false; }
        }

        private static double Distance(double[] a, double[] b) =>
            Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
    }
}
