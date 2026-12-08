using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Selection;

namespace AutoEDM.Drawing
{
    /// <summary>
    /// Lê o corpo de uma PEÇA e o descreve como peça torneada (<see cref="TurnedProfile"/>): cada face vira
    /// uma <see cref="TurnedFaceSample"/> (geometria analítica, arestas circulares, normal no meio, cor) e o
    /// <see cref="TurnedFaceClassifier"/> decide o que é perfil de torno, chato, furo do CDT ou detalhe que não
    /// se cota. SÓ LEITURA.
    ///
    /// Caminhos COM validados ao vivo no SE 2023 (15142.101-CDT, 2026-10-19), todos com os [out]
    /// marcados por <see cref="ParameterModifier"/>:
    ///   Face.Geometry → Cylinder.GetCylinderData / Cone.GetConeData / Torus.GetTorusData /
    ///   Plane.GetPlaneData; Edge.Geometry → Circle.GetCircleData; Face.GetParamRange +
    ///   GetPointAtParam + GetNormal (a normal sai do MATERIAL — é o que diz se a face é de eixo
    ///   ou de furo). Edge.IsClosed (14862.100, 2026-12-08): furo tem círculo fechado, canto de bolsão
    ///   tem arco. Unidades em metros, convertidas para mm aqui.
    /// </summary>
    public static class TurnedProfileReader
    {
        public static TurnedProfile Read(object partDoc, FinishCatalog catalog, TurningMode mode = TurningMode.Lathe)
        {
            dynamic doc = partDoc;
            dynamic body = doc.Models.Item(1).Body;
            dynamic faces = body.Faces[1]; // igQueryAll

            Dictionary<int, FaceLook> featureLook = FaceLookReader.ReadFeatureStyles((object)doc);

            var samples = new List<TurnedFaceSample>();
            int n = (int)faces.Count;
            for (int i = 1; i <= n; i++)
            {
                object face = faces.Item(i);
                samples.Add(ReadSample(face, featureLook));
            }

            TurnedProfile profile = TurnedFaceClassifier.Classify(samples, catalog, mode);
            LogProfile(profile);
            return profile;
        }

        private static void LogProfile(TurnedProfile profile)
        {
            Log.Info($"Peça torneada ({(profile.Mode == TurningMode.TurningCenter ? "CDT" : "torno")}): {profile.Faces.Count} face(s) de revolução, " +
                     $"{profile.Flats.Count} chato(s), {profile.Holes.Count} furo(s), {profile.FaceMilled.Count} fresada(s) na face, " +
                     $"{profile.OutOfLimits.Count} fora dos limites, {profile.Ignored.Count} ignorada(s); " +
                     $"eixo ({Fmt(profile.AxisDir)}) por ({Fmt(profile.AxisPoint)}) mm; comprimento {profile.Length:0.###} mm, Ø máx {2 * profile.RMax:0.###} mm.");
            foreach (RevolvedFace f in profile.Faces.OrderBy(x => x.Z0)) Log.Info("  " + f);
            foreach (FlatFace f in profile.Flats) Log.Info("  " + f);
            foreach (CdtHole h in profile.Holes) Log.Info("  " + h);
            foreach (string r in profile.FaceMilled) Log.Info("  fresada na face: " + r);
            foreach (string r in profile.OutOfLimits) Log.Warn("  fora dos limites do CDT: " + r);
            foreach (string r in profile.Ignored) Log.Info("  ignorada (torno): " + r);
            foreach (string r in profile.Rejected) Log.Warn("  recusada: " + r);
        }

        // ------------------------------------------------------------------ leitura crua

        private static TurnedFaceSample ReadSample(object face, Dictionary<int, FaceLook> featureLook)
        {
            dynamic f = face;
            var r = new TurnedFaceSample();
            try { r.Id = (int)f.ID; } catch { }

            object geo = null;
            try { geo = f.Geometry; } catch { }
            if (geo != null)
            {
                object[] a;
                if ((a = TryCall(geo, "GetCylinderData", new object[] { new double[3], new double[3], 0.0 }, 0, 1, 2)) != null)
                {
                    r.Kind = RevolvedKind.Cylinder; r.AxisOrigin = Mm(a[0]); r.Axis = Arr(a[1]);
                    r.Radius = Convert.ToDouble(a[2]) * 1000.0;
                }
                else if ((a = TryCall(geo, "GetConeData", new object[] { new double[3], new double[3], 0.0, 0.0, false }, 0, 1, 2, 3, 4)) != null)
                {
                    r.Kind = RevolvedKind.Cone; r.AxisOrigin = Mm(a[0]); r.Axis = Arr(a[1]);
                    r.HalfAngleDeg = Convert.ToDouble(a[3]) * 180.0 / Math.PI;
                }
                else if ((a = TryCall(geo, "GetTorusData", new object[] { new double[3], new double[3], 0.0, 0.0 }, 0, 1, 2, 3)) != null)
                {
                    r.Kind = RevolvedKind.Torus; r.AxisOrigin = Mm(a[0]); r.Axis = Arr(a[1]);
                    r.MajorRadius = Convert.ToDouble(a[2]) * 1000.0;
                    r.MinorRadius = Convert.ToDouble(a[3]) * 1000.0;
                }
                else if ((a = TryCall(geo, "GetPlaneData", new object[] { new double[3], new double[3] }, 0, 1)) != null)
                {
                    r.Kind = RevolvedKind.Plane; r.PlaneRoot = Mm(a[0]); r.PlaneNormal = Arr(a[1]);
                }
                ComLifetime.Release(geo);
            }

            // Arestas circulares: dão o raio e a posição no eixo de cada ponta da face.
            try
            {
                dynamic edges = f.Edges;
                int ne = (int)edges.Count;
                r.ClosedEdges = 0;
                for (int i = 1; i <= ne; i++)
                {
                    object e = edges.Item(i);
                    bool closed = false;
                    try { closed = (bool)((dynamic)e).IsClosed; } catch { }
                    if (closed) r.ClosedEdges++;
                    // Edge.GetEndPoints([in,out] SAFEARRAY(double) ×2) — dump SolidEdgeGeometry, dispid 267
                    object[] ep = TryCall(e, "GetEndPoints", new object[] { new double[3], new double[3] }, 0, 1);
                    if (ep != null) { r.EdgePoints.Add(Mm(ep[0])); r.EdgePoints.Add(Mm(ep[1])); }
                    object eg = null;
                    try { eg = ((dynamic)e).Geometry; } catch { }
                    object[] c = eg == null ? null
                        : TryCall(eg, "GetCircleData", new object[] { new double[3], new double[3], 0.0 }, 0, 1, 2);
                    if (c != null)
                    {
                        r.Circles.Add(new CircleEdge
                        {
                            Center = Mm(c[0]), Axis = Arr(c[1]), Radius = Convert.ToDouble(c[2]) * 1000.0, Closed = closed,
                        });
                    }
                    ComLifetime.Release(eg);
                    ComLifetime.Release(e);
                }
            }
            catch (Exception ex) { Log.Warn($"Face {r.Id}: arestas ilegíveis ({ex.GetBaseException().Message})."); }

            // Normal no meio da face (sai do material).
            object[] pr = TryCall(face, "GetParamRange", new object[] { new double[2], new double[2] }, 0, 1);
            if (pr != null)
            {
                double[] mn = Arr(pr[0]), mx = Arr(pr[1]);
                var par = new[] { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2 };
                object[] pt = TryCall(face, "GetPointAtParam", new object[] { 1, par, new double[3] }, 1, 2);
                object[] nr = TryCall(face, "GetNormal", new object[] { 1, (double[])par.Clone(), new double[3] }, 1, 2);
                if (pt != null) r.MidPoint = Mm(pt[2]);
                if (nr != null) r.MidNormal = Arr(nr[2]);
            }

            // Cor: estilo POR FACE primeiro; sem ele, o da feature (pintura padrão do SE).
            FaceLook look = FaceLookReader.Resolve(face, featureLook);
            if (look != null) { r.StyleName = look.StyleName; r.Color = look.Color; }
            return r;
        }

        // ------------------------------------------------------------------ COM

        /// <summary>Chama um método com [out] by-ref. Null quando o objeto não tem o método.</summary>
        internal static object[] TryCall(object obj, string method, object[] args, params int[] outIdx)
        {
            try
            {
                var pm = new ParameterModifier(args.Length);
                foreach (int i in outIdx) pm[i] = true;
                obj.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, obj, args,
                    new[] { pm }, CultureInfo.InvariantCulture, null);
                return args;
            }
            catch { return null; }
        }

        private static double[] Arr(object o)
        {
            var a = o as Array;
            if (a == null) return new double[3];
            var d = new double[a.Length];
            for (int i = 0; i < a.Length; i++) d[i] = Convert.ToDouble(a.GetValue(i));
            return d;
        }

        private static double[] Mm(object o) => Arr(o).Select(v => v * 1000.0).ToArray();

        private static string Fmt(double[] v) =>
            string.Join("; ", v.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture)));
    }
}
