using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AutoEDM.Assembly;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Model;
using AutoEDM.Mold;
using AutoEDM.Selection;

namespace AutoEDM.Electrode
{
    /// <summary>O plano de fechamento pintado na peça (normal para FORA do aço e um ponto, mm, espaço da peça).</summary>
    public sealed class ClosingPlane
    {
        public double[] Normal;
        public double[] PointMm;
        public string Source;
        public double AreaMm2;
    }

    public sealed class EdmAssemblyResult
    {
        public object Assembly;
        public string Path;
        public bool Created;
        public bool Opened;
        public string Failure;
        public readonly List<string> Notes = new List<string>();
    }

    /// <summary>
    /// A montagem de EROSÃO de uma peça (regra do Carlos, 2026-11-10): quando o "Criar Eletrodos" é usado numa PEÇA,
    /// nasce (ou é aberta) a <c>&lt;código&gt;_EDM.asm</c> com o zero-máquina NA FACE DE FECHAMENTO em Z e no CENTRO da
    /// peça em X e Y, o fechamento virado para +Z (o eletrodo desce de cima). Pasta, pose e montagem são do
    /// <see cref="ProcessSetupBuilder"/> (2026-12-16); aqui fica a leitura do fechamento pela cor.
    /// </summary>
    public static class EdmAssemblyBuilder
    {
        /// <summary>Cor do estilo da casa "10 - FECHAM." (fechamentos e regiões de ajuste).</summary>
        public static readonly Color ClosingColor = Color.FromArgb(0, 178, 178);

        /// <summary>Cores de CAVIDADE da casa ("17" erodida, "16" usinada): dizem de que lado a peça abre.</summary>
        public static readonly Color[] CavityColors = { Color.FromArgb(176, 0, 178), Color.FromArgb(116, 54, 178) };

        /// <summary>
        /// Entre as direções candidatas a fechamento (cada uma com a altura do seu plano mais alto e a área
        /// pintada), escolhe a do lado em que a CAVIDADE abre: aquela cujo plano fica mais perto das faces de
        /// cavidade. Um postiço costuma ter a face de baixo pintada como fechamento também, e ela é MAIOR que
        /// a de cima (que tem o bolsão recortado) — escolher pela área virava a peça de cabeça para baixo
        /// (medido no 15428.100 em 2026-11-11). Sem faces de cavidade, vale a maior área. Lógica pura.
        /// </summary>
        /// <param name="candidates">normal (unitária, para fora), altura do plano (n·p, mm), área (mm²).</param>
        /// <param name="cavityCentersMm">centros das faces de cavidade, no referencial da peça.</param>
        public static int ChooseClosingDirection(IList<Tuple<double[], double, double>> candidates, IList<double[]> cavityCentersMm)
        {
            if (candidates == null || candidates.Count == 0) return -1;
            int best = -1;
            if (cavityCentersMm != null && cavityCentersMm.Count > 0)
            {
                double bestDepth = double.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    double[] n = candidates[i].Item1;
                    double h = candidates[i].Item2;
                    var depths = cavityCentersMm.Select(c => h - (n[0] * c[0] + n[1] * c[1] + n[2] * c[2])).OrderBy(d => d).ToList();
                    double median = depths[depths.Count / 2];
                    if (median < -1.0) continue;                 // cavidade ACIMA do plano: não é o fechamento dela
                    if (median < bestDepth) { bestDepth = median; best = i; }
                }
                if (best >= 0) return best;
            }
            double bestArea = -1;
            for (int i = 0; i < candidates.Count; i++)
                if (candidates[i].Item3 > bestArea) { bestArea = candidates[i].Item3; best = i; }
            return best;
        }

        /// <summary>
        /// Se <paramref name="activeDoc"/> já é montagem, devolve-a. Se é peça, abre a <c>_EDM.asm</c> que já
        /// existe ou cria uma, na pasta de processo do molde (sem ela, ao lado da peça), com a peça no zero-máquina.
        /// </summary>
        public static EdmAssemblyResult Ensure(object application, object activeDoc, FaceSelector faceSelector = null)
        {
            var res = new EdmAssemblyResult();
            dynamic doc = activeDoc;
            try
            {
                int type = (int)doc.Type;
                if (type == 3) { res.Assembly = activeDoc; res.Path = Safe(() => (string)doc.FullName); return res; }
                if (type != 1) { res.Failure = "o documento ativo não é peça nem montagem."; return res; }

                string partPath = Safe(() => (string)doc.FullName);
                if (string.IsNullOrEmpty(partPath) || !System.IO.File.Exists(partPath))
                { res.Failure = "a peça ainda não foi salva em disco — salve antes (a montagem de erosão referencia o arquivo)."; return res; }

                ProcessSetupPlan plan = ProcessSetupBuilder.Plan(SetupKind.Edm, partPath, besidePart: true);
                res.Path = plan.AssemblyPath;
                if (!ProcessSetupBuilder.Build(application, plan, new ProcessSetupOptions(), out string error, res.Notes, faceSelector, out object asm))
                {
                    res.Failure = error;
                    Log.Warn("Montagem de erosão: falhou — " + error);
                    return res;
                }
                res.Assembly = asm;
                res.Opened = plan.AssemblyExists;
                res.Created = !plan.AssemblyExists;
                res.Notes.Add((res.Opened ? "a montagem de erosão já existia e foi aberta: " : "montagem de erosão criada: ") + plan.AssemblyPath + ".");
                if (res.Created && plan.OtherAssemblyPath != null)
                    res.Notes.Add($"ATENÇÃO: a pasta do item também tem {System.IO.Path.GetFileName(plan.OtherAssemblyPath)}. Se ela já era a montagem de erosão, feche a nova e use o botão com ela aberta.");
                return res;
            }
            catch (Exception ex)
            {
                res.Failure = ex.GetBaseException().Message;
                Log.Warn("Montagem de erosão: falhou — " + res.Failure);
                return res;
            }
        }

        /// <summary>
        /// O plano de fechamento pela cor "10 - FECHAM.": as faces planas pintadas são agrupadas pela direção da
        /// normal, vence a do lado em que a cavidade abre (<see cref="ChooseClosingDirection"/>) e, nela, o plano mais
        /// ALTO (o fechamento é a face de cima do postiço). <paramref name="side"/> = só serve o fechamento virado para
        /// esse lado. Null = nenhuma face pintada que sirva.
        /// </summary>
        public static ClosingPlane ReadClosingPlane(object app, object partDoc, FaceSelector selector, double[] side = null)
        {
            var byDir = new Dictionary<string, List<Tuple<double[], double[], double>>>();
            var cavityCenters = new List<double[]>();
            foreach (SelectedFace sf in selector.EnumerateColoredFaces((dynamic)partDoc, (dynamic)app))
            {
                try
                {
                    if (CavityColors.Any(c => OleColor.Matches(sf.DetectedColor, c, 8)))
                    {
                        if (FaceGeometry.TryGetRangeMm((object)sf.ComFace, out double[] cmn, out double[] cmx))
                            cavityCenters.Add(new[] { (cmn[0] + cmx[0]) / 2, (cmn[1] + cmx[1]) / 2, (cmn[2] + cmx[2]) / 2 });
                        continue;
                    }
                    if (!OleColor.Matches(sf.DetectedColor, ClosingColor, 8)) continue;
                    object face = sf.ComFace;
                    if (!IsPlane(face)) continue;
                    if (!TryOutwardNormal(face, out double[] n)) continue;
                    if (side != null && n[0] * side[0] + n[1] * side[1] + n[2] * side[2] < 0.99999) continue;
                    if (!FaceGeometry.TryGetRangeMm(face, out double[] mn, out double[] mx)) continue;
                    double area = (double)((dynamic)face).Area * 1e6;
                    double[] point = { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2, (mn[2] + mx[2]) / 2 };
                    string key = $"{Math.Round(n[0], 2)}|{Math.Round(n[1], 2)}|{Math.Round(n[2], 2)}";
                    if (!byDir.TryGetValue(key, out var list)) byDir[key] = list = new List<Tuple<double[], double[], double>>();
                    list.Add(Tuple.Create(n, point, area));
                }
                catch { }
            }
            if (byDir.Count == 0) return null;

            var groups = byDir.Values.ToList();
            var candidates = groups.Select(g =>
            {
                double[] gn = g[0].Item1;
                return Tuple.Create(gn, g.Max(t => gn[0] * t.Item2[0] + gn[1] * t.Item2[1] + gn[2] * t.Item2[2]), g.Sum(t => t.Item3));
            }).ToList();
            var best = groups[ChooseClosingDirection(candidates, cavityCenters)];
            double[] normal = best[0].Item1;
            return new ClosingPlane
            {
                Normal = normal,
                PointMm = best.OrderByDescending(t => normal[0] * t.Item2[0] + normal[1] * t.Item2[1] + normal[2] * t.Item2[2]).First().Item2,
                Source = cavityCenters.Count > 0
                    ? "cor \"10 - FECHAM.\", do lado em que a cavidade abre"
                    : "cor \"10 - FECHAM.\", maior área (peça sem cor de cavidade)",
                AreaMm2 = best.Sum(t => t.Item3),
            };
        }

        private const int igPlane = -1909484335; // GNTTypePropertyConstants.igPlane (índice da typelib; -114972029 é igCylinder)

        internal static bool IsPlane(object face)
        {
            try { return Convert.ToInt32(((dynamic)face).Geometry.Type) == igPlane; } catch { return false; }
        }

        /// <summary>Normal para FORA do material no meio da face: Face.GetParamRange + Face.GetNormal ([in,out]).</summary>
        internal static bool TryOutwardNormal(object face, out double[] normal)
        {
            normal = null;
            try
            {
                object[] range = { new double[2], new double[2] };
                var m2 = new ParameterModifier(2); m2[0] = true; m2[1] = true;
                face.GetType().InvokeMember("GetParamRange", BindingFlags.InvokeMethod, null, face, range, new[] { m2 }, CultureInfo.InvariantCulture, null);
                double[] lo = (double[])range[0], hi = (double[])range[1];
                object[] args = { 1, new[] { (lo[0] + hi[0]) / 2.0, (lo[1] + hi[1]) / 2.0 }, new double[3] };
                var m3 = new ParameterModifier(3); m3[1] = true; m3[2] = true;
                face.GetType().InvokeMember("GetNormal", BindingFlags.InvokeMethod, null, face, args, new[] { m3 }, CultureInfo.InvariantCulture, null);
                double[] n = (double[])args[2];
                if (n == null || n.Length < 3 || Math.Abs(n[0]) + Math.Abs(n[1]) + Math.Abs(n[2]) < 1e-9) return false;
                normal = n;
                return true;
            }
            catch { return false; }
        }

        private static string Safe(Func<string> read) { try { return read(); } catch { return null; } }
    }
}
