using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AutoEDM.Assembly;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Electrode;
using AutoEDM.Model;
using AutoEDM.Selection;

namespace AutoEDM.Mold
{
    /// <summary>Para que a peça é montada.</summary>
    public enum SetupKind
    {
        /// <summary>Erosão por penetração: fechamento em Z = 0, o eletrodo desce de cima.</summary>
        Edm,
        /// <summary>Corte a fio: base em Z = 0 (o plano principal da máquina), a altura para cima.</summary>
        Wedm,
    }

    /// <summary>Onde a montagem de erosão ou de fio vai e o que já existe — só olha o disco.</summary>
    public sealed class ProcessSetupPlan
    {
        public SetupKind Kind { get; set; }
        public string SourcePath { get; set; }
        /// <summary>Código do item ("15428.204"), sem o sufixo de processo (_CDU/_CDT).</summary>
        public string Code { get; set; }
        public string ProcessRoot { get; set; }
        public string Folder { get; set; }
        /// <summary>Subpasta "Eletrodos" (só EDM).</summary>
        public string ElectrodesFolder { get; set; }
        public string AssemblyPath { get; set; }
        /// <summary>A peça de corte vazia que nasce junto (só WEDM): &lt;código&gt;_WEDM.CUT01.par.</summary>
        public string CutPartPath { get; set; }
        public bool AssemblyExists { get; set; }
        /// <summary>
        /// &lt;código&gt;.asm na pasta do item, quando não há _EDM/_WEDM: pode ser a montagem que o usuário já fez à mão
        /// (13069.106, com os CUT01 a CUT03). Null = não há. Só o usuário sabe se é ela: ver <see cref="UseOther"/>.
        /// </summary>
        public string OtherAssemblyPath { get; set; }
        public string Error { get; set; }
        public bool Ready => Error == null;

        /// <summary>O usuário escolheu a montagem que já tinha: ela é só aberta, nada nasce.</summary>
        public void UseOther()
        {
            if (OtherAssemblyPath == null) return;
            AssemblyPath = OtherAssemblyPath;
            Folder = Path.GetDirectoryName(OtherAssemblyPath);
            AssemblyExists = true;
        }
    }

    /// <summary>Como a peça fica na montagem. Tudo vazio = automático, X e Y no centro do bloco.</summary>
    public sealed class ProcessSetupOptions
    {
        /// <summary>Lado escolhido na lista; null = automático (EDM: a face de fechamento pintada; senão +Z).</summary>
        public UpSide? Side { get; set; }
        /// <summary>O plano clicado no modelo; vale mais que <see cref="Side"/>.</summary>
        public UpperPlane Plane { get; set; }
        /// <summary>Ponto da peça (mm) que vai para X0 Y0; null = centro do bloco.</summary>
        public double[] ZeroPointMm { get; set; }
        /// <summary>Altura do calço embaixo da peça (mm, só WEDM; Carlos, 2026-12-16): o Z = 0 fica na base do calço. 0 = sem calço.</summary>
        public double ShimMm { get; set; }
    }

    /// <summary>
    /// A montagem em que a peça é erodida (EDM) ou cortada a fio (WEDM): opções do "Desenho de processo" e do "Novo
    /// plano EDM", e a montagem que o "Criar Eletrodos" abre a partir de uma peça (um construtor só desde 2026-12-16).
    /// Entra a peça ORIGINAL, aterrada, com o lado escolhido para cima:
    /// EDM em <c>02 - PROCESSO\&lt;código&gt;\&lt;código&gt;_EDM\</c> com a subpasta "Eletrodos"; WEDM em
    /// <c>02 - PROCESSO\&lt;código&gt;\WEDM\</c> com uma peça de corte vazia já com o nome que o "Programa CUT 20" lê.
    /// Montagem que já existe é só aberta.
    /// </summary>
    public static class ProcessSetupBuilder
    {
        public const string ElectrodesFolderName = "Eletrodos";
        private static readonly string[] ProcessSuffixes = { "_CDU", "_CDT", "_WP" };

        public static string NameOf(SetupKind kind) => kind == SetupKind.Wedm ? "WEDM" : "EDM";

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
        /// <paramref name="besidePart"/>: sem pasta de processo, a montagem vai para o lado da peça em vez de dar erro
        /// ("Criar Eletrodos", que também roda sem janela pelo MCP).
        /// </summary>
        public static ProcessSetupPlan Plan(SetupKind kind, string sourcePartPath, string processRoot = null, bool besidePart = false)
        {
            var plan = new ProcessSetupPlan { Kind = kind, SourcePath = sourcePartPath };
            if (string.IsNullOrWhiteSpace(sourcePartPath)) { plan.Error = "a peça ainda não foi salva — salve-a antes."; return plan; }
            if (!File.Exists(sourcePartPath)) { plan.Error = $"o arquivo da peça não foi encontrado: {sourcePartPath}"; return plan; }
            string ext = Path.GetExtension(sourcePartPath);
            if (!ext.Equals(".par", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".psm", StringComparison.OrdinalIgnoreCase))
            { plan.Error = "a montagem parte de uma PEÇA (.par)."; return plan; }

            plan.Code = CodeOf(sourcePartPath);
            string partFolder = Path.GetDirectoryName(sourcePartPath);
            plan.ProcessRoot = processRoot ?? ProcessDrawingBuilder.FindProcessRoot(partFolder);
            if (plan.ProcessRoot == null && !besidePart)
            {
                plan.Error = ProcessDrawingBuilder.MissingProcessRoot(sourcePartPath);
                return plan;
            }

            string name = plan.Code + "_" + NameOf(kind);
            string found = ExistingCandidates(plan.ProcessRoot, plan.Code, partFolder, kind)
                .Select(d => Path.Combine(d, name + ".asm")).FirstOrDefault(File.Exists);
            if (found != null)
            {
                plan.AssemblyExists = true;
                plan.AssemblyPath = found;
                plan.Folder = Path.GetDirectoryName(found);
            }
            else
            {
                plan.Folder = plan.ProcessRoot == null ? partFolder
                    : Path.Combine(plan.ProcessRoot, plan.Code, kind == SetupKind.Wedm ? "WEDM" : name);
                plan.AssemblyPath = Path.Combine(plan.Folder, name + ".asm");
                // Só na pasta do item: na da peça, <código>.asm costuma ser a montagem do molde.
                string other = plan.ProcessRoot == null ? null : Path.Combine(plan.ProcessRoot, plan.Code, plan.Code + ".asm");
                if (other != null && File.Exists(other)) plan.OtherAssemblyPath = other;
            }
            if (kind == SetupKind.Edm) plan.ElectrodesFolder = Path.Combine(plan.Folder, ElectrodesFolderName);
            else plan.CutPartPath = Path.Combine(plan.Folder, name + ".CUT01.par");
            return plan;
        }

        /// <summary>
        /// As pastas em que a casa já guardou essa montagem: <c>&lt;código&gt;_EDM\</c> (15428.204), <c>EDM\</c>
        /// (15335.100), a pasta do item (15335.211) e a da peça (onde o "Criar Eletrodos" salvava até 2026-12-16).
        /// </summary>
        private static IEnumerable<string> ExistingCandidates(string processRoot, string code, string partFolder, SetupKind kind)
        {
            if (processRoot != null)
            {
                string item = Path.Combine(processRoot, code);
                yield return Path.Combine(item, code + "_" + NameOf(kind));
                yield return Path.Combine(item, NameOf(kind));
                yield return item;
            }
            yield return partFolder;
        }

        // ---------------------------------------------------------------- COM

        /// <summary>
        /// Cria as pastas, a montagem nova com a peça posicionada e aterrada (e, no fio, a peça de corte vazia), e
        /// salva. A montagem fica aberta. Se ela já existe, só abre. False com o motivo em <paramref name="error"/>.
        /// </summary>
        public static bool Build(object application, ProcessSetupPlan plan, ProcessSetupOptions options, out string error,
            List<string> notes, FaceSelector selector = null)
        {
            object ignore;
            return Build(application, plan, options, out error, notes, selector, out ignore);
        }

        /// <summary>Igual, devolvendo a montagem (nova ou aberta) em <paramref name="assembly"/>.</summary>
        public static bool Build(object application, ProcessSetupPlan plan, ProcessSetupOptions options, out string error,
            List<string> notes, FaceSelector selector, out object assembly)
        {
            error = null; assembly = null;
            notes = notes ?? new List<string>();
            options = options ?? new ProcessSetupOptions();
            dynamic app = application;
            if (plan == null || !plan.Ready) { error = plan?.Error ?? "plano incompleto."; return false; }
            string tag = "[montagem " + NameOf(plan.Kind) + "] ";

            if (plan.AssemblyExists)
            {
                try { assembly = (object)app.Documents.Open(plan.AssemblyPath); }
                catch (Exception e) { error = "a montagem existente não abriu: " + e.GetBaseException().Message; return false; }
                Log.Info(tag + "já existia, só aberta: " + plan.AssemblyPath);
                return true;
            }

            try { Directory.CreateDirectory(plan.ElectrodesFolder ?? plan.Folder); }
            catch (Exception e) { error = "a pasta não pôde ser criada: " + e.GetBaseException().Message; return false; }

            dynamic asm;
            try { asm = HouseTemplates.Add((object)app, HouseDocumentKind.Assembly); }
            catch (Exception e) { error = "a montagem não pôde ser criada: " + e.GetBaseException().Message; return false; }

            dynamic occ;
            try { occ = asm.Occurrences.AddByFilename(plan.SourcePath); }
            catch (Exception e) { error = "a peça não entrou na montagem: " + e.GetBaseException().Message; return false; }

            double[] r, tMm;
            string how;
            try { ReadPose((object)app, (object)occ.OccurrenceDocument, plan.Kind, options, selector, notes, out r, out tMm, out how); }
            catch (Exception e) { error = "não consegui medir a peça: " + e.GetBaseException().Message; return false; }

            // layout da matriz detectado ao vivo: origem conhecida, lê a matriz, vale a arrumação que bate
            MatrixLayout layout;
            try
            {
                occ.PutOrigin(0.011, 0.022, 0.033);
                OccurrenceTransform read = OccurrenceTransform.FromMatrix(ReadMatrix((object)occ), ReadOrigin((object)occ));
                layout = read.Layout;
                Log.Info(tag + "matriz: " + read.LayoutEvidence);
            }
            catch (Exception e) { error = "não consegui ler a posição da peça na montagem: " + e.GetBaseException().Message; return false; }

            OccurrenceTransform pose = OccurrenceTransform.FromRotation(r, tMm.Select(v => Units.MmToM(v)).ToArray(), layout);
            try { PutMatrix((object)occ, pose); }
            catch (Exception e) { error = "a peça não pôde ser posicionada: " + e.GetBaseException().Message; return false; }

            // conferência: a matriz lida de volta tem de ser a pedida
            try
            {
                double[] m2 = ReadMatrix((object)occ);
                double[] want = pose.ToMatrix();
                double diff = Enumerable.Range(0, 16).Max(i => Math.Abs(m2[i] - want[i]));
                if (diff > 1e-6) notes.Add($"ATENÇÃO: a posição lida de volta difere da pedida ({diff * 1000:0.###} mm/rad) — confira a peça.");
            }
            catch { }

            try { asm.Relations3d.AddGround(occ); }
            catch (Exception e) { notes.Add("A peça ficou posicionada mas não aterrada: " + e.GetBaseException().Message); }

            if (plan.Kind == SetupKind.Wedm) AddCutPart(app, asm, plan.CutPartPath, layout, notes);

            try { asm.SaveAs(plan.AssemblyPath); }
            catch (Exception e) { error = "a montagem foi montada mas não pôde ser salva: " + e.GetBaseException().Message; return false; }
            assembly = (object)asm;
            Log.Info(string.Format(CultureInfo.InvariantCulture, "{0}{1}: {2}, {3}, translação ({4:0.###}; {5:0.###}; {6:0.###}) mm",
                tag, plan.AssemblyPath, Path.GetFileName(plan.SourcePath), how, tMm[0], tMm[1], tMm[2]));
            return true;
        }

        /// <summary>
        /// A pose pedida, medida na peça: plano clicado, lado da lista ou, no automático, a face de fechamento
        /// pintada (EDM). No EDM o Z = 0 é esse plano; sem ele, o topo. No fio é a base, ou a base do calço informado.
        /// </summary>
        private static void ReadPose(object app, object partDoc, SetupKind kind, ProcessSetupOptions o, FaceSelector selector,
            List<string> notes, out double[] r, out double[] tMm, out string how)
        {
            object body = (object)((dynamic)partDoc).Models.Item(1).Body;
            if (!FaceGeometry.TryGetExactRangeMm(body, out double[] bMin, out double[] bMax))
                throw new InvalidOperationException("a caixa do corpo está ilegível.");

            UpperPlane plane = o.Plane;
            if (plane != null) how = plane.Describe() + " clicada para cima";
            else
            {
                double[] side = o.Side == null ? null : ProcessPose.NormalOf(o.Side.Value);
                string label = ProcessPose.Label(o.Side ?? UpSide.PlusZ);
                how = label + " para cima";
                if (kind == SetupKind.Edm)
                {
                    ClosingPlane closing = EdmAssemblyBuilder.ReadClosingPlane(app, partDoc, selector ?? new FaceSelector(), side);
                    if (closing != null)
                    {
                        plane = new UpperPlane { Normal = closing.Normal, PointMm = closing.PointMm };
                        how = string.Format(CultureInfo.InvariantCulture, "fechamento em Z = 0 ({0}, {1:0.#} mm²)", closing.Source, closing.AreaMm2);
                    }
                    else notes.Add("Nenhuma face plana na cor de fechamento (\"10 - FECHAM.\")" + (side == null ? "" : " desse lado") +
                                   ": o Z = 0 ficou no topo da peça em " + label + " — confira.");
                }
                if (plane == null) plane = new UpperPlane { Normal = side ?? ProcessPose.NormalOf(UpSide.PlusZ) };
            }

            r = ProcessPose.RotationFor(plane.Normal);
            double[] pts = ProcessPose.Corners(bMin, bMax);
            if (ProcessPose.AxisOf(plane.Normal) == null)
            {
                // Face inclinada: a caixa da peça, girada, é maior que a peça. A malha dá a base e o centro certos.
                Reverse.MeshData mesh = Reverse.MeshReader.Read(body, 0.01);
                if (!mesh.Ok) throw new InvalidOperationException("a malha do corpo está ilegível (" + mesh.Error + ").");
                pts = mesh.PointsMm;
            }
            ProcessPose.Extents(r, pts, out double[] lo, out double[] hi);
            tMm = ProcessPose.Translation(r, lo, hi, kind == SetupKind.Wedm, plane.PointMm, o.ZeroPointMm, o.ShimMm);
            if (kind == SetupKind.Wedm && o.ShimMm > 0) how += string.Format(CultureInfo.InvariantCulture, ", sobre calço de {0:0.###} mm", o.ShimMm);
            how += string.Format(CultureInfo.InvariantCulture, ", bloco {0:0.##} x {1:0.##} x {2:0.##} mm", hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]);
        }

        /// <summary>
        /// A peça de corte vazia, na origem da montagem: o usuário entra nela e modela a superfície do fio. Uma que já
        /// existe na pasta só entra na montagem. Falhar aqui não derruba a montagem.
        /// </summary>
        private static void AddCutPart(dynamic app, dynamic asm, string path, MatrixLayout layout, List<string> notes)
        {
            dynamic part = null;
            try
            {
                if (File.Exists(path)) notes.Add(Path.GetFileName(path) + " já existia na pasta: entrou na montagem como estava.");
                else
                {
                    part = HouseTemplates.Add((object)app, HouseDocumentKind.Part);
                    part.SaveAs(path);
                    part.Close();
                    part = null;
                }
                dynamic cut = asm.Occurrences.AddByFilename(path);
                PutMatrix((object)cut, OccurrenceTransform.Identity(layout));
                try { asm.Relations3d.AddGround(cut); }
                catch (Exception e) { notes.Add("A peça de corte não ficou aterrada: " + e.GetBaseException().Message); }
            }
            catch (Exception e)
            {
                notes.Add($"A peça de corte {Path.GetFileName(path)} não entrou na montagem: {e.GetBaseException().Message}");
                if (part != null) { try { part.Close(false); } catch { } }
            }
        }

        private static void PutMatrix(object occ, OccurrenceTransform pose) =>
            occ.GetType().InvokeMember("PutMatrix", BindingFlags.InvokeMethod, null, occ,
                new object[] { pose.ToMatrix(), true }, null, CultureInfo.InvariantCulture, null);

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
