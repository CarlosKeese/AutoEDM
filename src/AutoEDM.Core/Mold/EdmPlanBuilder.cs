using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AutoEDM.Assembly;
using AutoEDM.Com;
using AutoEDM.Diagnostics;

namespace AutoEDM.Mold
{
    /// <summary>Lado da peça que fica para cima no plano EDM (vai para o plano XY, Z = 0).</summary>
    public enum EdmUp { PlusZ, MinusZ, PlusX, MinusX, PlusY, MinusY }

    /// <summary>Onde o plano EDM vai e o que já existe — só olha o disco.</summary>
    public sealed class EdmPlan
    {
        public string SourcePath { get; set; }
        /// <summary>Código do item ("15428.204"), sem o sufixo de processo (_CDU/_CDT).</summary>
        public string Code { get; set; }
        public string ProcessRoot { get; set; }
        /// <summary>02 - PROCESSO\&lt;código&gt;\&lt;código&gt;_EDM</summary>
        public string Folder { get; set; }
        public string ElectrodesFolder { get; set; }
        public string AssemblyPath { get; set; }
        public bool AssemblyExists { get; set; }
        public string Error { get; set; }
        public bool Ready => Error == null;
    }

    /// <summary>
    /// Botão "Novo plano EDM" (Carlos, 2026-12-08): a peça ativa (ou a ocorrência selecionada na montagem do
    /// molde) entra numa montagem NOVA com o lado escolhido para cima, o topo no plano XY (Z = 0) e a origem
    /// no centro do bloco (caixa envolvente) — salva em
    /// <c>&lt;molde&gt;\02 - PROCESSO\&lt;código&gt;\&lt;código&gt;_EDM\&lt;código&gt;_EDM.asm</c>, com a
    /// subpasta "Eletrodos" criada junto (exemplo real: 15428.204). Montagem que já existe é só aberta.
    /// </summary>
    public static class EdmPlanBuilder
    {
        public const string Suffix = "_EDM";
        public const string ElectrodesFolderName = "Eletrodos";
        private static readonly string[] ProcessSuffixes = { "_CDU", "_CDT", "_WP" };

        public static readonly EdmUp[] All = { EdmUp.PlusZ, EdmUp.MinusZ, EdmUp.PlusX, EdmUp.MinusX, EdmUp.PlusY, EdmUp.MinusY };

        public static string Label(EdmUp up)
        {
            switch (up)
            {
                case EdmUp.MinusZ: return "−Z";
                case EdmUp.PlusX: return "+X";
                case EdmUp.MinusX: return "−X";
                case EdmUp.PlusY: return "+Y";
                case EdmUp.MinusY: return "−Y";
                default: return "+Z";
            }
        }

        /// <summary>Código do item pelo nome do arquivo: "15428.204_CDU" → "15428.204".</summary>
        public static string CodeOf(string partPath)
        {
            string n = Path.GetFileNameWithoutExtension(partPath ?? "");
            foreach (string s in ProcessSuffixes)
                if (n.EndsWith(s, StringComparison.OrdinalIgnoreCase)) return n.Substring(0, n.Length - s.Length);
            return n;
        }

        /// <summary>
        /// O plano da peça. <paramref name="processRoot"/> = a pasta de processo escolhida pelo usuário (pode ainda
        /// não existir: nasce no Build); null = procura subindo a partir da pasta da peça.
        /// </summary>
        public static EdmPlan Plan(string sourcePartPath, string processRoot = null)
        {
            var plan = new EdmPlan { SourcePath = sourcePartPath };
            if (string.IsNullOrWhiteSpace(sourcePartPath)) { plan.Error = "a peça ainda não foi salva — salve-a antes."; return plan; }
            if (!File.Exists(sourcePartPath)) { plan.Error = $"o arquivo da peça não foi encontrado: {sourcePartPath}"; return plan; }
            string ext = Path.GetExtension(sourcePartPath);
            if (!ext.Equals(".par", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".psm", StringComparison.OrdinalIgnoreCase))
            { plan.Error = "o plano EDM parte de uma PEÇA (.par)."; return plan; }

            plan.Code = CodeOf(sourcePartPath);
            plan.ProcessRoot = processRoot ?? ProcessDrawingBuilder.FindProcessRoot(Path.GetDirectoryName(sourcePartPath));
            if (plan.ProcessRoot == null)
            {
                plan.Error = ProcessDrawingBuilder.MissingProcessRoot(sourcePartPath);
                return plan;
            }
            plan.Folder = Path.Combine(plan.ProcessRoot, plan.Code, plan.Code + Suffix);
            plan.ElectrodesFolder = Path.Combine(plan.Folder, ElectrodesFolderName);
            plan.AssemblyPath = Path.Combine(plan.Folder, plan.Code + Suffix + ".asm");
            plan.AssemblyExists = File.Exists(plan.AssemblyPath);
            return plan;
        }

        /// <summary>Rotação própria (linha-a-linha, <c>p' = R · p</c>) que leva o lado escolhido para +Z.</summary>
        public static double[] Rotation(EdmUp up)
        {
            switch (up)
            {
                case EdmUp.MinusZ: return new double[] { 1, 0, 0, 0, -1, 0, 0, 0, -1 };   // 180° em X
                case EdmUp.PlusX: return new double[] { 0, 0, -1, 0, 1, 0, 1, 0, 0 };     // +X → +Z (giro em Y)
                case EdmUp.MinusX: return new double[] { 0, 0, 1, 0, 1, 0, -1, 0, 0 };    // −X → +Z
                case EdmUp.PlusY: return new double[] { 1, 0, 0, 0, 0, -1, 0, 1, 0 };     // +Y → +Z (giro em X)
                case EdmUp.MinusY: return new double[] { 1, 0, 0, 0, 0, 1, 0, -1, 0 };    // −Y → +Z
                default: return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
            }
        }

        /// <summary>
        /// Translação (mesma unidade da caixa) que, depois da rotação, põe o centro XY do bloco na origem e o
        /// topo em Z = 0.
        /// </summary>
        public static double[] Translation(double[] r, double[] boxMin, double[] boxMax)
        {
            double[] lo = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] hi = { double.MinValue, double.MinValue, double.MinValue };
            foreach (double x in new[] { boxMin[0], boxMax[0] })
                foreach (double y in new[] { boxMin[1], boxMax[1] })
                    foreach (double z in new[] { boxMin[2], boxMax[2] })
                        for (int i = 0; i < 3; i++)
                        {
                            double v = r[i * 3] * x + r[i * 3 + 1] * y + r[i * 3 + 2] * z;
                            lo[i] = Math.Min(lo[i], v); hi[i] = Math.Max(hi[i], v);
                        }
            return new[] { -(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -hi[2] };
        }

        /// <summary>Lado mais próximo de uma normal (null se ela não está a menos de ~8° de um eixo).</summary>
        public static EdmUp? FromNormal(double[] n)
        {
            if (n == null || n.Length < 3) return null;
            int k = Enumerable.Range(0, 3).OrderByDescending(i => Math.Abs(n[i])).First();
            double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
            if (len < 1e-9 || Math.Abs(n[k]) / len < 0.99) return null;
            bool plus = n[k] > 0;
            return k == 0 ? (plus ? EdmUp.PlusX : EdmUp.MinusX) : k == 1 ? (plus ? EdmUp.PlusY : EdmUp.MinusY) : (plus ? EdmUp.PlusZ : EdmUp.MinusZ);
        }

        // ---------------------------------------------------------------- COM

        /// <summary>
        /// Lado sugerido pela face plana selecionada na PEÇA ativa (normal para fora do material); null sem
        /// seleção útil. Na montagem a normal vem no espaço dela, então não sugere.
        /// </summary>
        public static EdmUp? SuggestFromSelection(object activeDoc)
        {
            try
            {
                dynamic doc = activeDoc;
                if ((int)doc.Type != 1) return null;
                dynamic ss = doc.SelectSet;
                if ((int)ss.Count != 1) return null;
                dynamic face = ss.Item(1);
                double[] mn = new double[2], mx = new double[2];
                face.GetParamRange(ref mn, ref mx);
                double[] uv = { (mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2 };
                double[] n = new double[3];
                face.GetNormal(1, ref uv, ref n);
                return FromNormal(n);
            }
            catch { return null; }
        }

        /// <summary>
        /// Cria as pastas, a montagem nova com a peça posicionada e aterrada, e salva. A montagem fica aberta.
        /// Se ela já existe, só abre. False com o motivo em <paramref name="error"/>.
        /// </summary>
        public static bool Build(object application, EdmPlan plan, EdmUp up, out string error, List<string> notes)
        {
            error = null;
            dynamic app = application;
            if (plan == null || !plan.Ready) { error = plan?.Error ?? "plano incompleto."; return false; }
            try { Directory.CreateDirectory(plan.ElectrodesFolder); }
            catch (Exception e) { error = "a pasta não pôde ser criada: " + e.GetBaseException().Message; return false; }

            if (plan.AssemblyExists)
            {
                try { app.Documents.Open(plan.AssemblyPath); }
                catch (Exception e) { error = "a montagem existente não abriu: " + e.GetBaseException().Message; return false; }
                notes?.Add("A montagem já existia: foi só aberta, nada mudou.");
                return true;
            }

            dynamic asm;
            try { asm = HouseTemplates.Add((object)app, HouseDocumentKind.Assembly); }
            catch (Exception e) { error = "a montagem não pôde ser criada: " + e.GetBaseException().Message; return false; }

            dynamic occ;
            try { occ = asm.Occurrences.AddByFilename(plan.SourcePath); }
            catch (Exception e) { error = "a peça não entrou na montagem: " + e.GetBaseException().Message; return false; }

            // caixa da peça no espaço dela (metros)
            double[] bMin, bMax;
            try
            {
                dynamic body = occ.OccurrenceDocument.Models.Item(1).Body;
                bMin = new double[3]; bMax = new double[3];
                try { body.GetExactRange(ref bMin, ref bMax); }
                catch { bMin = new double[3]; bMax = new double[3]; body.GetRange(ref bMin, ref bMax); }
            }
            catch (Exception e) { error = "não consegui medir a peça: " + e.GetBaseException().Message; return false; }

            // layout da matriz detectado ao vivo: origem conhecida, lê a matriz, vale a arrumação que bate
            MatrixLayout layout;
            try
            {
                occ.PutOrigin(0.011, 0.022, 0.033);
                OccurrenceTransform read = OccurrenceTransform.FromMatrix(ReadMatrix((object)occ), ReadOrigin((object)occ));
                layout = read.Layout;
                Log.Info("[plano EDM] matriz: " + read.LayoutEvidence);
            }
            catch (Exception e) { error = "não consegui ler a posição da peça na montagem: " + e.GetBaseException().Message; return false; }

            double[] r = Rotation(up);
            double[] t = Translation(r, bMin, bMax);
            OccurrenceTransform pose = OccurrenceTransform.FromRotation(r, t, layout);
            try
            {
                object o = occ;
                o.GetType().InvokeMember("PutMatrix", BindingFlags.InvokeMethod, null, o,
                    new object[] { pose.ToMatrix(), true }, null, CultureInfo.InvariantCulture, null);
            }
            catch (Exception e) { error = "a peça não pôde ser posicionada: " + e.GetBaseException().Message; return false; }

            // conferência: a matriz lida de volta tem de ser a pedida
            try
            {
                double[] m2 = ReadMatrix((object)occ);
                double[] want = pose.ToMatrix();
                double diff = Enumerable.Range(0, 16).Max(i => Math.Abs(m2[i] - want[i]));
                if (diff > 1e-6) notes?.Add($"ATENÇÃO: a posição lida de volta difere da pedida ({diff * 1000:0.###} mm/rad) — confira a peça.");
            }
            catch { }

            try { asm.Relations3d.AddGround(occ); }
            catch (Exception e) { notes?.Add("A peça ficou posicionada mas não aterrada: " + e.GetBaseException().Message); }

            try { asm.SaveAs(plan.AssemblyPath); }
            catch (Exception e) { error = "a montagem foi montada mas não pôde ser salva: " + e.GetBaseException().Message; return false; }
            Log.Info($"[plano EDM] {plan.AssemblyPath}: {Path.GetFileName(plan.SourcePath)} com {Label(up)} para cima, " +
                     $"bloco {(bMax[0] - bMin[0]) * 1000:0.##} x {(bMax[1] - bMin[1]) * 1000:0.##} x {(bMax[2] - bMin[2]) * 1000:0.##} mm, " +
                     $"translação ({t[0] * 1000:0.###}, {t[1] * 1000:0.###}, {t[2] * 1000:0.###}) mm");
            return true;
        }

        /// <summary><c>Occurrence.GetMatrix([in,out] SAFEARRAY(double))</c> — mesmo caminho de <see cref="AssemblyContext.TryGetPose"/>.</summary>
        private static double[] ReadMatrix(object occ)
        {
            var matrix = new double[16];
            object[] args = { matrix };
            var mod = new ParameterModifier(1);
            mod[0] = true;
            occ.GetType().InvokeMember("GetMatrix", BindingFlags.InvokeMethod, null, occ, args, new[] { mod }, CultureInfo.InvariantCulture, null);
            double[] read = args[0] as double[];
            return read != null && read.Length >= 16 ? read : matrix;
        }

        /// <summary>Origem pelo <c>GetTransform</c> (6 saídas), metros.</summary>
        private static double[] ReadOrigin(object occ)
        {
            object[] args = { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
            var mod = new ParameterModifier(6);
            for (int i = 0; i < 6; i++) mod[i] = true;
            occ.GetType().InvokeMember("GetTransform", BindingFlags.InvokeMethod, null, occ, args, new[] { mod }, CultureInfo.InvariantCulture, null);
            return new[] { Convert.ToDouble(args[0]), Convert.ToDouble(args[1]), Convert.ToDouble(args[2]) };
        }
    }
}
