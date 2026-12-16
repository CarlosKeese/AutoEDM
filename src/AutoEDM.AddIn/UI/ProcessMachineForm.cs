using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AutoEDM.Assembly;
using AutoEDM.Diagnostics;
using AutoEDM.Interaction;
using AutoEDM.Model;
using AutoEDM.Mold;
using AutoEDM.Selection;

namespace AutoEDM.AddIn.UI
{
    /// <summary>O que a janela do "Desenho de processo" pediu. Partes não marcadas ficam nulas.</summary>
    public sealed class ProcessRequest
    {
        /// <summary>Peças CDU/CDT e a montagem _WP.</summary>
        public ProcessDrawingPlan Machines;
        public ProcessSetupPlan Edm;
        public ProcessSetupOptions EdmOptions;
        public ProcessSetupPlan Wedm;
        public ProcessSetupOptions WedmOptions;
    }

    /// <summary>
    /// Janela do "Desenho de processo" (e do "Novo plano EDM", que a abre só com EDM marcado): em que máquinas a peça
    /// vai ser trabalhada. CDU e CDT (Carlos, 2026-10-22) viram uma peça _CDU / _CDT vinculada à original; EDM e WEDM
    /// (Carlos, 2026-12-16) viram uma montagem com a original já posicionada. No EDM e no fio o plano superior pode
    /// ser clicado no modelo e, no fio, o X0 Y0 pode ser um ponto em vez do centro do bloco.
    /// Modeless porque uma janela modal congela a SE na hora de clicar. O plano é refeito a cada mudança e mostrado
    /// antes de criar. Não grava nada: entrega o pedido em <see cref="Confirmed"/>.
    /// </summary>
    public sealed class ProcessMachineForm : Form
    {
        private enum PickTarget { None, EdmPlane, WedmPlane, WedmPoint }

        /// <summary>Um item da lista "lado de cima": um eixo, o automático (os dois nulos) ou o plano clicado.</summary>
        private sealed class SideItem
        {
            public UpSide? Side;
            public UpperPlane Plane;
            public string Text;
            public override string ToString() => Text;
        }

        private readonly object _app;
        private readonly string _source;
        private readonly string _processRoot;

        private readonly CheckBox _cdu, _cdt, _edm, _wedm, _edmOther, _wedmOther;
        private readonly ComboBox _edmSide, _wedmSide, _wedmZero;
        private readonly NumericUpDown _wedmShim;
        private readonly Button _edmPick, _wedmPick, _pointPick, _ok;
        private readonly Label _status;
        private readonly TextBox _summary;

        private ProcessRequest _request;
        private SnapPoint _zero;

        private SePicker _picker;
        private PickTarget _target;
        private VisibleScene _scene;
        private readonly System.Windows.Forms.Timer _hoverTimer = new System.Windows.Forms.Timer { Interval = 40 };
        private object _hoverWindow, _hoverSet;
        private bool _hoverPending, _hoverOff;
        private int _hoverId = -1;

        /// <summary>O usuário clicou em Criar/Abrir: a janela já fechou e devolveu o mouse da SE.</summary>
        public event Action<ProcessRequest> Confirmed;

        public ProcessMachineForm(object app, string sourcePath, bool unsaved, string processRoot, bool edmOnly, UpperPlane preselected)
        {
            _app = app; _source = sourcePath; _processRoot = processRoot;
            Text = "AutoEDM — Desenho de processo";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.Manual;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            Font = new Font("Segoe UI", 9F);

            Add(new Label { Left = 12, Top = 10, Width = 536, Height = 36, Text = "Peça: " + Path.GetFileName(sourcePath) + Environment.NewLine + "Em que máquina ela vai ser trabalhada?" });

            _cdu = Check("CDU — centro de usinagem (_CDU)", 50, false);
            _cdt = Check("CDT — centro de torneamento (_CDT)", 74, false);

            _edm = Check("EDM — erosão por penetração (montagem _EDM)", 106, edmOnly);
            _edmOther = OtherCheck(106);
            _edmSide = Combo("Lado de cima:", 130, 250);
            _edmPick = PickButton("Clicar face…", 130, PickTarget.EdmPlane);
            _edmSide.Items.Add(new SideItem { Text = "Automático (face de fechamento pintada)" });

            _wedm = Check("WEDM — corte a fio (montagem _WEDM)", 166, false);
            _wedmOther = OtherCheck(166);
            _wedmSide = Combo("Lado de cima:", 190, 250);
            _wedmPick = PickButton("Clicar face…", 190, PickTarget.WedmPlane);
            _wedmZero = Combo("X0 Y0 em:", 218, 250);
            _pointPick = PickButton("Clicar ponto…", 218, PickTarget.WedmPoint);
            _wedmZero.Items.Add("Centro do bloco");
            _wedmZero.SelectedIndex = 0;

            Add(new Label { Left = 44, Top = 250, Width = 90, Text = "Calço (mm):" });
            _wedmShim = Add(new NumericUpDown { Left = 136, Top = 246, Width = 80, DecimalPlaces = 2, Minimum = 0, Maximum = 500 });
            Add(new Label { Left = 224, Top = 250, Width = 320, Text = "altura embaixo da peça; 0 = sem calço", ForeColor = Color.DimGray });

            foreach (UpSide up in ProcessPose.All)
            {
                _edmSide.Items.Add(new SideItem { Side = up, Text = ProcessPose.Label(up) });
                _wedmSide.Items.Add(new SideItem { Side = up, Text = ProcessPose.Label(up) });
            }
            _edmSide.SelectedIndex = 0;
            _wedmSide.SelectedIndex = 0;
            if (preselected != null) { SetPlane(_edmSide, preselected); SetPlane(_wedmSide, preselected); }

            _status = Add(new Label { Left = 12, Top = 278, Width = 536, Height = 34, ForeColor = Color.Firebrick });
            _summary = Add(new TextBox { Left = 12, Top = 316, Width = 536, Height = 190, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, TabStop = false });
            if (unsaved) _status.Text = "A peça tem alterações NÃO SALVAS: tudo é feito do arquivo — salve antes para levá-las.";

            _ok = Add(new Button { Text = "Criar", Left = 372, Top = 516, Width = 85, Height = 26 });
            var cancel = Add(new Button { Text = "Cancelar", Left = 463, Top = 516, Width = 85, Height = 26 });
            _ok.Click += (s, e) => Confirm();
            cancel.Click += (s, e) => Close();
            AcceptButton = _ok;
            CancelButton = cancel;
            ClientSize = new Size(560, 554);

            foreach (CheckBox c in new[] { _cdu, _cdt, _edm, _wedm, _edmOther, _wedmOther }) c.CheckedChanged += (s, e) => UpdatePlan();
            foreach (ComboBox c in new[] { _edmSide, _wedmSide, _wedmZero }) c.SelectedIndexChanged += (s, e) => UpdatePlan();
            _wedmShim.ValueChanged += (s, e) => UpdatePlan();
            _hoverTimer.Tick += (s, e) => HoverTick();
            UpdatePlan();
        }

        // ------------------------------------------------------------------ interface

        private T Add<T>(T c) where T : Control { Controls.Add(c); return c; }

        private CheckBox Check(string text, int top, bool on) => Add(new CheckBox { Left = 24, Top = top, Width = 300, Text = text, Checked = on });

        /// <summary>"Abrir a &lt;código&gt;.asm" em vez de criar outra: aparece só quando ela existe, já marcada (nada duplica sem o usuário pedir).</summary>
        private CheckBox OtherCheck(int top)
        {
            CheckBox c = Add(new CheckBox { Left = 330, Top = top, Width = 222, AutoEllipsis = true, Checked = true, Visible = false, ForeColor = Color.Firebrick });
            return c;
        }

        private static void ShowOther(CheckBox check, ProcessSetupPlan plan)
        {
            check.Visible = plan?.OtherAssemblyPath != null;
            if (!check.Visible) return;
            check.Text = "Abrir " + Path.GetFileName(plan.OtherAssemblyPath);
            if (check.Checked) plan.UseOther();
        }

        private ComboBox Combo(string label, int top, int width)
        {
            Add(new Label { Left = 44, Top = top + 4, Width = 90, Text = label });
            return Add(new ComboBox { Left = 136, Top = top, Width = width, DropDownStyle = ComboBoxStyle.DropDownList });
        }

        private Button PickButton(string text, int top, PickTarget target)
        {
            var b = Add(new Button { Text = text, Left = 396, Top = top - 1, Width = 110, Height = 25 });
            b.Click += (s, e) => { if (_target == target) StopPicking(); else StartPicking(target); };
            return b;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Right - Width - 8, Math.Max(area.Top + 8, area.Top + (area.Height - Height) / 2));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopPicking();
            _hoverTimer.Dispose();
            if (_picker != null) { _picker.Dispose(); _picker = null; }
            base.OnFormClosed(e);
        }

        private void SetPlane(ComboBox combo, UpperPlane plane)
        {
            foreach (SideItem old in combo.Items.Cast<SideItem>().Where(i => i.Plane != null).ToList()) combo.Items.Remove(old);
            combo.SelectedIndex = combo.Items.Add(new SideItem { Plane = plane, Text = "Plano clicado: " + plane.Describe() });
        }

        private static ProcessSetupOptions OptionsOf(ComboBox combo)
        {
            var item = (SideItem)combo.SelectedItem;
            return new ProcessSetupOptions { Side = item?.Side, Plane = item?.Plane };
        }

        private void UpdatePlan()
        {
            if (_ok == null) return;   // ainda montando a janela
            var req = new ProcessRequest();
            var machines = (_cdu.Checked ? ProcessMachine.Cdu : ProcessMachine.None) | (_cdt.Checked ? ProcessMachine.Cdt : ProcessMachine.None);
            if (machines != ProcessMachine.None) req.Machines = ProcessDrawingBuilder.Plan(_source, machines, _processRoot);
            if (_edm.Checked)
            {
                req.Edm = ProcessSetupBuilder.Plan(SetupKind.Edm, _source, _processRoot);
                req.EdmOptions = OptionsOf(_edmSide);
            }
            if (_wedm.Checked)
            {
                req.Wedm = ProcessSetupBuilder.Plan(SetupKind.Wedm, _source, _processRoot);
                req.WedmOptions = OptionsOf(_wedmSide);
                req.WedmOptions.ShimMm = (double)_wedmShim.Value;
                if (_wedmZero.SelectedIndex > 0) req.WedmOptions.ZeroPointMm = _zero?.PointMm;
            }
            ShowOther(_edmOther, req.Edm);
            ShowOther(_wedmOther, req.Wedm);
            _request = req;

            bool edmNew = req.Edm != null && !req.Edm.AssemblyExists, wedmNew = req.Wedm != null && !req.Wedm.AssemblyExists;
            _edmSide.Enabled = _edmPick.Enabled = edmNew;
            _wedmSide.Enabled = _wedmPick.Enabled = _wedmZero.Enabled = _pointPick.Enabled = _wedmShim.Enabled = wedmNew;

            string error = req.Machines?.Error ?? req.Edm?.Error ?? req.Wedm?.Error;
            bool any = req.Machines != null || req.Edm != null || req.Wedm != null;
            bool creates = (req.Machines != null && req.Machines.Ready) || edmNew || wedmNew;
            _ok.Enabled = any && error == null;
            _ok.Text = any && error == null && !creates ? "Abrir" : "Criar";
            _summary.Text = !any ? "Marque pelo menos uma máquina." : error ?? OtherNote(req) + Describe(req);
        }

        /// <summary>O aviso da montagem com o nome do item, que pode ser a que o usuário já fez.</summary>
        private static string OtherNote(ProcessRequest req)
        {
            string other = req.Wedm?.OtherAssemblyPath ?? req.Edm?.OtherAssemblyPath;
            return other == null ? "" : "ATENÇÃO: a pasta do item já tem " + Path.GetFileName(other) +
                ". Se for a montagem deste processo, deixe \"Abrir\" marcado; para criar outra, desmarque." + Environment.NewLine + Environment.NewLine;
        }

        private static string Describe(ProcessRequest req)
        {
            string nl = Environment.NewLine;
            var blocks = new List<string>();
            if (req.Machines != null)
            {
                string t = "CDU / CDT, em " + req.Machines.Folder + ":";
                foreach (ProcessCopy c in req.Machines.Copies)
                    t += nl + "  • " + Path.GetFileName(c.Path) + (c.Exists ? " — já existe, é reaproveitada" : " — peça nova com Cópia de peça VINCULADA à original (ordenado)");
                t += nl + "  • " + Path.GetFileName(req.Machines.AssemblyPath) + (req.Machines.AssemblyExists
                    ? " — já existe: é aberta e recebe só o que faltar" : " — montagem nova com a original e as peças acima, na origem");
                blocks.Add(t);
            }
            if (req.Edm != null)
                blocks.Add("EDM, em " + req.Edm.Folder + ":" + nl + "  • " + Path.GetFileName(req.Edm.AssemblyPath) + (req.Edm.AssemblyExists
                    ? " — já existe: é só aberta, sem mudar nada"
                    : " — montagem nova com a original aterrada, X0 Y0 no centro do bloco e Z0 " + (req.EdmOptions.Plane != null
                        ? "no plano clicado" : "na face de fechamento pintada (sem ela, no topo)") + nl + "  • subpasta " + ProcessSetupBuilder.ElectrodesFolderName));
            if (req.Wedm != null)
                blocks.Add("WEDM, em " + req.Wedm.Folder + ":" + nl + "  • " + Path.GetFileName(req.Wedm.AssemblyPath) + (req.Wedm.AssemblyExists
                    ? " — já existe: é só aberta, sem mudar nada"
                    : " — montagem nova com a original aterrada, X0 Y0 " + (req.WedmOptions.ZeroPointMm != null ? "no ponto clicado" : "no centro do bloco") +
                      (req.WedmOptions.ShimMm > 0 ? $" e Z0 na base do calço (a peça começa em Z {req.WedmOptions.ShimMm:0.##})" : " e Z0 na base da peça") + nl + "  • " + Path.GetFileName(req.Wedm.CutPartPath) + " — peça de corte vazia, para modelar a superfície do fio"));
            return string.Join(nl + nl, blocks) + nl + nl + "Nada é sobrescrito.";
        }

        private void Confirm()
        {
            UpdatePlan();
            if (!_ok.Enabled) return;
            ProcessRequest req = _request;
            Close();   // devolve o mouse da SE antes de criar
            Confirmed?.Invoke(req);
        }

        // ------------------------------------------------------------------ clique no modelo

        private void StartPicking(PickTarget target)
        {
            StopPicking();
            string prompt = target == PickTarget.WedmPoint
                ? "AutoEDM — clique perto do ponto do X0 Y0: vértice, meio de aresta ou centro de círculo (Esc encerra)."
                : "AutoEDM — clique na face plana que fica para CIMA (Esc encerra).";
            if (Picker() == null || !_picker.StartAnyFace(prompt)) { Say("Não deu para assumir o mouse do Solid Edge (o log diz por quê)."); return; }
            _target = target;
            _hoverOff = false;
            _hoverTimer.Start();
            Say(target == PickTarget.WedmPoint
                ? "Clique numa face, perto do ponto: vértice, meio de aresta reta ou centro de círculo."
                : "Clique no modelo a face plana que fica para cima.");
            PaintButtons();
        }

        private void StopPicking()
        {
            _picker?.Stop();
            _target = PickTarget.None;
            _scene = null;
            _hoverTimer.Stop();
            _hoverPending = false;
            ClearHover();
            PaintButtons();
        }

        private void PaintButtons()
        {
            foreach (var p in new[] { Tuple.Create(_edmPick, PickTarget.EdmPlane), Tuple.Create(_wedmPick, PickTarget.WedmPlane), Tuple.Create(_pointPick, PickTarget.WedmPoint) })
            {
                if (p.Item1 == null) continue;
                bool on = _target == p.Item2;
                p.Item1.BackColor = on ? Color.FromArgb(255, 244, 205) : SystemColors.Control;
                p.Item1.UseVisualStyleBackColor = !on;
            }
        }

        private void Say(string text) { _status.Text = text; }

        private SePicker Picker()
        {
            if (_picker != null) return _picker;
            try
            {
                _picker = new SePicker(_app) { AcceptEmptyClicks = true, TrackHover = true };
                _picker.Hovered += w => { _hoverWindow = w; _hoverPending = true; };
                _picker.Picked += graphic =>
                {
                    // Sai do evento COM antes de parar o comando.
                    object window = _picker?.LastWindow;
                    Point screen = _picker?.LastScreenPoint ?? Point.Empty;
                    try { BeginInvoke(new Action(() => Accept(window, screen))); }
                    catch (Exception e) { Log.Error("Desenho de processo: clique não pôde ser processado.", e); }
                };
                _picker.Cancelled += () => { try { BeginInvoke(new Action(StopPicking)); } catch { /* janela fechando */ } };
            }
            catch (Exception e)
            {
                Log.Warn("Desenho de processo: seleção indisponível — " + e.GetBaseException().Message);
                _picker = null;
            }
            return _picker;
        }

        private void Accept(object window, Point screen)
        {
            PickTarget target = _target;
            if (target == PickTarget.None) return;
            string retry = null;
            try
            {
                Cursor = Cursors.WaitCursor;
                VisiblePick seen = PickByView(window, screen, false, out double[] hitMm);
                if (seen?.Face == null) retry = "Nenhuma face sob o cursor. Clique de novo.";
                else if (!ProcessSetupPick.BelongsTo(seen.Face, SeDocument.Active(_app), _source)) retry = "Essa face não é de " + Path.GetFileName(_source) + ". Clique na peça do processo.";
                else if (target == PickTarget.WedmPoint)
                {
                    SnapPoint p = ProcessSetupPick.Nearest(ProcessSetupPick.ReadSnapPoints(seen.Face.Face), hitMm);
                    if (p == null) retry = "Essa face não tem vértice, aresta reta nem círculo. Clique em outra.";
                    else
                    {
                        _zero = p;
                        while (_wedmZero.Items.Count > 1) _wedmZero.Items.RemoveAt(1);
                        _wedmZero.SelectedIndex = _wedmZero.Items.Add("Ponto: " + p.Describe());
                        Say("X0 Y0: " + p.Describe() + ", nas coordenadas da peça.");
                    }
                }
                else
                {
                    UpperPlane plane = ProcessSetupPick.ReadPlane(seen.Face.Face);
                    if (plane == null) retry = "Essa face não é plana. Clique na face que fica para cima.";
                    else { SetPlane(target == PickTarget.EdmPlane ? _edmSide : _wedmSide, plane); Say("Para cima: " + plane.Describe() + "."); }
                }
            }
            catch (Exception e)
            {
                retry = "O clique não pôde ser lido (o log diz por quê).";
                Log.Error("Desenho de processo: leitura do clique falhou.", e);
            }
            finally { Cursor = Cursors.Default; }

            StopPicking();
            UpdatePlan();
            if (retry != null) { StartPicking(target); Say(retry); }
        }

        /// <summary>A face à vista sob o pixel e o ponto do impacto no espaço da PEÇA (mm); vale na peça e na montagem do molde.</summary>
        private VisiblePick PickByView(object window, Point screen, bool quiet, out double[] hitMm)
        {
            hitMm = null;
            if (!VisibleFacePicker.TryScreenToModel(window, screen.X, screen.Y, out double[] pointM, quiet)) return null;
            if (!VisibleFacePicker.TryReadCamera(window, out double[] eye, out double[] target, out bool perspective)) return null;
            if (!RayMath.TryViewRay(eye, target, perspective, pointM, out double[] o, out double[] d)) return null;
            object doc = SeDocument.Active(_app);
            int type = SeDocument.TypeOf(doc);
            VisiblePick seen = type == 1 ? VisibleFacePicker.PickNearestInPart(doc, o, d, quiet)
                : type == 3 ? VisibleFacePicker.PickNearest(doc, o, d, _scene ?? (_scene = VisibleScene.Build(doc)), quiet) : null;
            if (seen?.Face == null) return seen;

            double t = Units.MmToM(seen.DistanceMm);
            double x = o[0] + t * d[0], y = o[1] + t * d[1], z = o[2] + t * d[2];
            if (seen.Face.Occurrence != null)
            {
                OccurrenceTransform pose = AssemblyContext.TryGetPose(new OccurrenceInfo(seen.Face.Occurrence, seen.Face.OccurrenceName, null));
                if (pose == null) return null;
                pose.InverseTransformPointM(x, y, z, out x, out y, out z);
            }
            hitMm = new[] { Units.MToMm(x), Units.MToMm(y), Units.MToMm(z) };
            return seen;
        }

        /// <summary>Acende a face que o clique pegaria (no SmartLocate a SE não acende nada).</summary>
        private void HoverTick()
        {
            if (!_hoverPending || _target == PickTarget.None || _hoverOff) return;
            _hoverPending = false;
            try
            {
                VisiblePick seen = PickByView(_hoverWindow, Cursor.Position, true, out _);
                int id = seen?.Face != null && seen.HighlightItem != null ? SeDocument.IdOf(seen.Face.Face) : -1;
                if (id == _hoverId) return;
                ClearHover();
                _hoverId = id;
                if (id != -1) SeHighlight.Add(SeDocument.Active(_app), ref _hoverSet, SeHighlight.Hover, seen.HighlightItem, append: false);
            }
            catch (Exception e)
            {
                _hoverOff = true;
                Log.Warn("Desenho de processo: destaque ao passar o mouse desligado — " + e.GetBaseException().Message);
            }
        }

        private void ClearHover()
        {
            _hoverId = -1;
            SeHighlight.Delete(ref _hoverSet);
        }
    }
}
