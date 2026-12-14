using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using AutoEDM.Com;
using AutoEDM.Diagnostics;
using AutoEDM.Electrode;
using AutoEDM.Interaction;
using AutoEDM.Mold.PocketClose;
using AutoEDM.Selection;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// Janela do botão "Fechar alojamento" (grupo Desenho, PEÇA ORDENADA). Antes o botão exigia a parede
    /// PRÉ-SELECIONADA, mas em peça IMPORTADA no ordenado a Seleção nativa só pega o corpo (Carlos, 2026-12-14).
    /// Agora o botão abre esta janela e ela assume o mouse da SE (<see cref="SePicker"/>): cada clique soma uma
    /// parede, clicar de novo tira. Quem decide a face é o raio de visão pelo pixel do cursor
    /// (<see cref="VisibleFacePicker.PickNearestInPart"/>); a face que a SE localizar fica de reserva.
    /// Modeless pelo motivo de sempre: modal congela a SE na hora de clicar. A regra mora no Core
    /// (<see cref="PocketCloseModeler"/>), igual à ferramenta MCP.
    /// </summary>
    public sealed class PocketCloseForm : Form
    {
        private sealed class Pick
        {
            public object Face;
            public string Key;              // Face.ID — detecta o 2º clique na mesma face
        }

        /// <summary>Último Ø digitado, lembrado na sessão da SE ("o processista digita o valor", 2026-12-09).</summary>
        private static decimal _lastDia = 4m;
        /// <summary>Furar ou só fechar (Carlos, 2026-12-14: "nesse caso só fechamos o alojamento"), lembrado na sessão.</summary>
        private static bool _lastDrill = true;

        private readonly object _app;
        private readonly List<Pick> _picks = new List<Pick>();
        private List<PocketPlan> _plans = new List<PocketPlan>();

        private SePicker _picker;
        private bool _picking;
        private object _highlight;

        private readonly System.Windows.Forms.Timer _hoverTimer = new System.Windows.Forms.Timer { Interval = 30 };
        private object _hoverWindow;
        private bool _hoverPending, _hoverOff;
        private object _hoverHighlight;
        private string _hoverKey;

        private Button _btnPick, _btnUndo, _btnClear, _btnCreate, _btnClose;
        private ListBox _list;
        private Label _lblSummary;
        private NumericUpDown _numDia;
        private CheckBox _chkDrill;
        private TextBox _txtReport;
        private readonly ToolTip _tips = new ToolTip();

        public PocketCloseForm(object app)
        {
            _app = app;
            BuildUi();
        }

        private object Doc() => SeDocument.Active(_app);

        // ------------------------------------------------------------------ interface

        private void BuildUi()
        {
            Text = "AutoEDM — Fechar alojamento";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Font = new Font("Segoe UI", 9F);

            int y = 12;
            Add(new Label
            {
                Left = 12, Top = y, Width = 456, Height = 48,
                Text = "Clique numa PAREDE de cada alojamento passante a fechar (a face lateral do encaixe, não o chanfro " +
                       "nem o topo). Clicar de novo numa face escolhida a retira; Esc pausa a seleção."
            });
            y += 52;

            _btnPick = Button("Selecionar faces", 12, y, 140, (s, e) => StartPicking());
            _tips.SetToolTip(_btnPick, "Assume o mouse do Solid Edge para escolher as paredes no modelo. Esc encerra; clicar aqui retoma.");
            _btnUndo = Button("Remover última", 160, y, 110, (s, e) => RemoveLast());
            _btnClear = Button("Limpar", 278, y, 80, (s, e) => ClearPicks());
            y += 34;

            _list = Add(new ListBox
            {
                Left = 12, Top = y, Width = 456, Height = 110,
                Font = new Font("Consolas", 9F), IntegralHeight = false, HorizontalScrollbar = true
            });
            y += 116;

            _lblSummary = Add(new Label { Left = 12, Top = y, Width = 456, Height = 20, ForeColor = Color.Firebrick });
            y += 24;

            _chkDrill = Add(new CheckBox { Left = 12, Top = y + 2, Width = 150, Text = "Furar o fio, Ø (mm):", Checked = _lastDrill });
            _tips.SetToolTip(_chkDrill, "Desmarcado: só fecha o alojamento, sem o furo de passagem do fio.");
            _numDia = Add(new NumericUpDown
            {
                Left = 166, Top = y, Width = 70, DecimalPlaces = 2, Increment = 0.5m,
                Minimum = (decimal)PocketClosePlanner.MinWireHoleMm, Maximum = (decimal)PocketClosePlanner.MaxWireHoleMm,
            });
            _numDia.Value = Math.Max(_numDia.Minimum, Math.Min(_numDia.Maximum, _lastDia));
            Add(new Label { Left = 244, Top = y + 4, Width = 224, Text = "passante, no centro de cada um", ForeColor = Color.DimGray });
            _numDia.Enabled = _chkDrill.Checked;
            _chkDrill.CheckedChanged += (s, e) => _numDia.Enabled = _chkDrill.Checked;
            y += 32;

            _txtReport = Add(new TextBox
            {
                Left = 12, Top = y, Width = 456, Height = 110,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White
            });
            y += 118;

            _btnCreate = Button("Fechar alojamentos", 222, y, 150, (s, e) => Create());
            _btnClose = Button("Sair", 378, y, 90, (s, e) => Close());
            AcceptButton = _btnCreate;
            ClientSize = new Size(480, y + 26 + 12);
            RefreshList();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Right - Width - 8, Math.Max(area.Top + 8, area.Top + (area.Height - Height) / 2));
        }

        /// <summary>Abre já coletando. O que estava selecionado antes do clique no botão entra na lista (o jeito antigo continua valendo).</summary>
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LoadFromSelectSet();
            _hoverTimer.Tick += (s, a) => HoverTick();
            _hoverTimer.Start();
            StartPicking();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _hoverTimer.Stop();
            _hoverTimer.Dispose();
            StopPicking();
            ClearHighlight();
            if (_picker != null) { _picker.Dispose(); _picker = null; }
            base.OnFormClosed(e);
        }

        private T Add<T>(T c) where T : Control { Controls.Add(c); return c; }

        private Button Button(string text, int left, int top, int width, EventHandler onClick)
        {
            var b = Add(new Button { Text = text, Left = left, Top = top, Width = width, Height = 26 });
            b.Click += onClick;
            return b;
        }

        private void Report(string text) { _txtReport.Text = text; }

        // ------------------------------------------------------------------ seleção

        /// <remarks>SmartLocate com clique aceito sem geometria, como a janela de faces da montagem: quem decide a
        /// face é o raio de visão, e nesse modo a SE não acende nada que engane.</remarks>
        private void StartPicking()
        {
            StopPicking();
            _hoverOff = false;
            if (Picker() != null && _picker.StartAnyFace("AutoEDM — clique numa PAREDE de cada alojamento (de novo na mesma face para tirar; Esc encerra)."))
            {
                _picking = true;
                UpdatePickButton();
                return;
            }
            Report("Não deu para assumir o mouse do Solid Edge (o log diz por quê). Selecione as paredes no Solid Edge e reabra a janela.");
        }

        private void StopPicking()
        {
            _picker?.Stop();
            _picking = false;
            _hoverPending = false;
            ClearHover();
            UpdatePickButton();
        }

        private void UpdatePickButton()
        {
            if (_btnPick == null) return;
            _btnPick.Text = _picking ? "Clique nas paredes…" : "Selecionar faces";
            _btnPick.BackColor = _picking ? Color.FromArgb(255, 244, 205) : SystemColors.Control;
            _btnPick.UseVisualStyleBackColor = !_picking;
        }

        private SePicker Picker()
        {
            if (_picker != null) return _picker;
            try
            {
                _picker = new SePicker(_app) { AcceptEmptyClicks = true, TrackHover = true };
                _picker.Hovered += w => { _hoverWindow = w; _hoverPending = true; };
                _picker.Picked += OnPicked;
                _picker.Cancelled += () =>
                {
                    try { BeginInvoke(new Action(() => { _picking = false; UpdatePickButton(); })); } catch { /* janela fechando */ }
                };
            }
            catch (Exception e)
            {
                Log.Warn("Fechar alojamento: seleção indisponível — " + e.GetBaseException().Message);
                _picker = null;
            }
            return _picker;
        }

        /// <summary>Sai do evento COM antes de mexer em qualquer coisa (parar o comando dentro do próprio clique dá problema).</summary>
        private void OnPicked(object graphic)
        {
            object window = _picker?.LastWindow;
            Point screen = _picker?.LastScreenPoint ?? Point.Empty;
            try { BeginInvoke(new Action(() => Accept(graphic, window, screen))); }
            catch (Exception e) { Log.Error("Fechar alojamento: clique não pôde ser processado.", e); }
        }

        private void Accept(object graphic, object window, Point screen)
        {
            StopPicking();
            try
            {
                Cursor = Cursors.WaitCursor;
                VisiblePick seen = PickByView(window, screen, quiet: false);
                if (seen?.Face != null) Toggle(seen.Face.Face, "clique (vista)");
                else if (graphic != null)
                {
                    Log.Warn("Fechar alojamento: raio de visão sem resultado — usando a face que a SE localizou.");
                    PickedFace f = ElectrodeBuilder.TryUnwrapFace(graphic, "clique");
                    if (f != null) Toggle(f.Face, "clique");
                    else Report("O que foi clicado não é uma face (o log mostra o que veio). Clique numa parede do alojamento.");
                }
                else Report("Nenhuma face sob o cursor. Clique sobre uma parede do alojamento.");
            }
            finally
            {
                Cursor = Cursors.Default;
                StartPicking();
            }
        }

        private VisiblePick PickByView(object window, Point screen, bool quiet)
        {
            try
            {
                if (!VisibleFacePicker.TryScreenToModel(window, screen.X, screen.Y, out double[] pointM, quiet)) return null;
                if (!VisibleFacePicker.TryReadCamera(window, out double[] eye, out double[] target, out bool perspective)) return null;
                if (!RayMath.TryViewRay(eye, target, perspective, pointM, out double[] origin, out double[] dir)) return null;
                object doc = Doc();
                if (doc == null || SeDocument.TypeOf(doc) != 1) return null;   // 1 = igPartDocument
                return VisibleFacePicker.PickNearestInPart(doc, origin, dir, quiet);
            }
            catch (Exception e)
            {
                if (!quiet) Log.Warn("Fechar alojamento: raio de visão falhou — " + e.GetBaseException().Message);
                return null;
            }
        }

        /// <summary>Acende a face que o clique pegaria (amarelo). No SmartLocate a SE não acende nada.</summary>
        private void HoverTick()
        {
            if (!_hoverPending || !_picking || _hoverOff) return;
            _hoverPending = false;
            VisiblePick seen;
            try { seen = PickByView(_hoverWindow, Cursor.Position, quiet: true); }
            catch { seen = null; }
            string key = seen?.Face != null ? KeyOf(seen.Face.Face) : null;
            if (key != null && _picks.Exists(p => p.Key == key)) key = null;
            if (key == _hoverKey) return;
            _hoverKey = key;
            if (key == null) { ClearHover(); return; }
            try { SeHighlight.Add(Doc(), ref _hoverHighlight, SeHighlight.Hover, seen.HighlightItem, append: false); }
            catch (Exception e)
            {
                _hoverOff = true;
                Log.Warn("Fechar alojamento: destaque ao passar o mouse desligado — " + e.GetBaseException().Message);
            }
        }

        private void ClearHover()
        {
            _hoverKey = null;
            SeHighlight.Delete(ref _hoverHighlight);
        }

        private void LoadFromSelectSet()
        {
            object doc = Doc();
            if (doc == null) return;
            try
            {
                foreach (PickedFace f in ElectrodeBuilder.ReadSelectedFaces(doc, out int _)) Toggle(f.Face, "SelectSet", addOnly: true);
                if (_picks.Count > 0) Report($"{_picks.Count} face(s) que já estavam selecionadas entraram na lista. Continue clicando no modelo.");
            }
            catch (Exception e) { Log.Warn("Fechar alojamento: SelectSet ilegível — " + e.GetBaseException().Message); }
        }

        private void Toggle(object face, string where, bool addOnly = false)
        {
            string key = KeyOf(face);
            int existing = key == null ? -1 : _picks.FindIndex(k => k.Key == key);
            if (existing >= 0)
            {
                if (addOnly) return;
                _picks.RemoveAt(existing);
                Log.Info($"Fechar alojamento: −face {key} ({where}).");
            }
            else
            {
                _picks.Add(new Pick { Face = face, Key = key });
                Log.Info($"Fechar alojamento: +face {key ?? "(sem ID)"} ({where}).");
            }
            Replan();
        }

        private void RemoveLast()
        {
            if (_picks.Count == 0) return;
            _picks.RemoveAt(_picks.Count - 1);
            Replan();
        }

        private void ClearPicks()
        {
            _picks.Clear();
            Replan();
        }

        private static string KeyOf(object face)
        {
            try { object id = face?.GetType().InvokeMember("ID", BindingFlags.GetProperty, null, face, null); return id == null ? null : Convert.ToString(id); }
            catch { return null; }
        }

        // ------------------------------------------------------------------ plano (só leitura)

        /// <summary>Planeja de novo a cada mudança: a lista diz na hora qual parede serve e qual foi recusada.</summary>
        private void Replan()
        {
            _plans = new List<PocketPlan>();
            var problems = new List<string>();
            if (_picks.Count > 0)
            {
                Cursor = Cursors.WaitCursor;
                try { _plans = PocketCloseModeler.PlanSelected(Doc(), _picks.Select(p => p.Face).ToList(), out problems); }
                catch (Exception e)
                {
                    Log.Error("Fechar alojamento: falha ao ler os alojamentos.", e);
                    problems = new List<string> { "não deu para ler as faces da peça (detalhes no log)." };
                }
                finally { Cursor = Cursors.Default; }
            }
            RefreshList();
            RebuildHighlight();
            if (_picks.Count == 0) return;
            var lines = _plans.Select((p, i) => $"Alojamento {i + 1}: {p.Describe()}").ToList();
            lines.AddRange(problems.Select(p => "RECUSADA — " + p));
            Report(string.Join("\r\n", lines));
        }

        private void RefreshList()
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                for (int i = 0; i < _picks.Count; i++) _list.Items.Add($"{i + 1,2}. face {_picks[i].Key ?? "?"}");
            }
            finally { _list.EndUpdate(); }

            if (_picks.Count == 0) { _lblSummary.ForeColor = Color.Firebrick; _lblSummary.Text = "— nenhuma parede escolhida —"; }
            else
            {
                _lblSummary.ForeColor = _plans.Count > 0 ? Color.DarkGreen : Color.Firebrick;
                _lblSummary.Text = $"{_picks.Count} face(s) → {_plans.Count} alojamento(s) a fechar.";
            }
            _btnCreate.Enabled = _plans.Count > 0;
            _btnUndo.Enabled = _btnClear.Enabled = _picks.Count > 0;
        }

        // ------------------------------------------------------------------ fechar

        private void Create()
        {
            if (_plans.Count == 0) return;
            StopPicking();
            object doc = Doc();
            if (doc == null || SeDocument.TypeOf(doc) != 1 || ModelingEnvironment.Read(doc) != ModelingEnv.Ordered)
            {
                Report("O documento ativo não é mais a PEÇA em ORDENADO. Volte para ela e clique em \"Fechar alojamentos\" de novo.");
                return;
            }

            _lastDia = _numDia.Value;
            _lastDrill = _chkDrill.Checked;
            double dia = _chkDrill.Checked ? (double)_numDia.Value : 0;   // 0 = só fecha
            ClearHighlight();                       // as faces realçadas morrem com o fechamento
            PocketCloseResult r;
            Cursor = Cursors.WaitCursor;
            try
            {
                Log.Info($"===== FECHAR ALOJAMENTO (janela): {_picks.Count} face(s), " + (dia > 0 ? $"Ø{dia}" : "sem furo do fio") + " =====");
                r = PocketCloseModeler.Close(_app, _picks.Select(p => p.Face).ToList(), dia);
            }
            catch (Exception e)
            {
                Log.Error("Fechar alojamento: falhou.", e);
                Report("Não foi possível fechar. Detalhes no log:\r\n" + AddInSession.LogPath);
                StartPicking();
                return;
            }
            finally { Cursor = Cursors.Default; }

            // As faces lidas morreram com o fechamento: a próxima coleta começa do zero.
            _picks.Clear();
            _plans.Clear();
            RefreshList();
            Report(r.Summary().Replace("\r\n", "\n").Replace("\n", "\r\n") +
                   "\r\n\r\nA peça NÃO foi salva (Ctrl+Z desfaz). Pronto para os próximos: clique nas paredes.");
            StartPicking();
        }

        // ------------------------------------------------------------------ realce

        private void RebuildHighlight()
        {
            ClearHighlight();
            if (_picks.Count == 0) return;
            try { _highlight = SeHighlight.Create(Doc(), SeHighlight.Picked, _picks.Select(p => p.Face)); }
            catch (Exception e) { Log.Warn("Fechar alojamento: realce não aplicado — " + e.GetBaseException().Message); }
        }

        private void ClearHighlight() => SeHighlight.Delete(ref _highlight);
    }
}
