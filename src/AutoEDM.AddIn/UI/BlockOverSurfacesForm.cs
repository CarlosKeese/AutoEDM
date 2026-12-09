using System;
using System.Drawing;
using System.Windows.Forms;
using AutoEDM.Diagnostics;
using AutoEDM.Electrode;
using AutoEDM.Interaction;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// Janela do botão "Criar Base" (ambiente de PEÇA). Configura os parâmetros (material,
    /// base/blank, gap, altura, fixação), mostra um resumo ao vivo (pegada + bloco escolhido)
    /// e permite PREVIEW: constrói de verdade e, ao re-visualizar ou cancelar, desfaz o
    /// preview anterior (<see cref="PreviewUndo"/>: Undo(n), plano B apagar pelo nome).
    ///
    /// SEM GAP/offset por cor (Carlos, 2026-07-17): as superfícies copiadas na peça NÃO
    /// carregam a cor original de queima, então detectar Ra por cor aqui não funciona — essa
    /// folga entra depois, no botão "Unir superfícies" (sobre o sólido já unido, em modelagem
    /// ORDENADA). Ver [[autoedm-decisions]].
    ///
    /// Roda na thread STA do Solid Edge (a ribbon abre esta janela modal), então as
    /// chamadas COM do <see cref="SurfaceBlockBuilder"/> acontecem no contexto certo —
    /// sem thread extra.
    /// </summary>
    public sealed class BlockOverSurfacesForm : Form
    {
        private readonly SurfaceBlockBuilder _builder;
        private readonly object _app;       // Application do add-in — NUNCA desconecta
        private readonly object _partDoc;   // fallback

        private ComboBox _cboMaterial;
        private ComboBox _cboBase;
        private NumericUpDown _numGap;
        private NumericUpDown _numHeight;
        private CheckBox _chkFix;
        private CheckBox _chkBand;
        private TextBox _txtSummary;
        private Button _btnPreview, _btnOk, _btnCancel;
        private readonly ToolTip _tips = new ToolTip();

        private BlockOverSurfacesResult _preview; // geometria atual do preview (null = nada aplicado)
        private PreviewUndo _undo;                // como tirar o preview (null = nada a desfazer)
        private string _previewKey;               // parâmetros com que o preview foi feito (UiKey)
        private bool _loading;

        public BlockOverSurfacesForm(SurfaceBlockBuilder builder, object app, object partDoc)
        {
            _builder = builder ?? new SurfaceBlockBuilder();
            _app = app;
            _partDoc = partDoc;
            BuildUi();
            Load += (s, e) => FullRecompute();
            FormClosing += OnClosing;
        }

        /// <summary>Documento FRESCO a cada operação: os furos re-adquirem o doc e o AddSync
        /// desconecta o proxy anterior, então guardar um único partDoc quebraria o 2º preview.</summary>
        private object Doc() => SeDocument.Active(_app) ?? _partDoc;

        // ------------------------------------------------------------------ UI

        private void BuildUi()
        {
            Text = "AutoEDM — Criar Base";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(440, 386);
            Font = new Font("Segoe UI", 9f);

            int lx = 14, cx = 150, cw = 270, y = 16, dy = 34;

            AddLabel("Material:", lx, y + 3);
            _cboMaterial = new ComboBox { Left = cx, Top = y, Width = cw, DropDownStyle = ComboBoxStyle.DropDownList };
            _cboMaterial.Items.AddRange(new object[] { "Cobre", "CuW80" });
            _cboMaterial.SelectedIndex = 0;
            _cboMaterial.SelectedIndexChanged += (s, e) => { if (!_loading) FullRecompute(); };
            Controls.Add(_cboMaterial);
            y += dy;

            AddLabel("Base (blank):", lx, y + 3);
            _cboBase = new ComboBox { Left = cx, Top = y, Width = cw, DropDownWidth = 420, DropDownStyle = ComboBoxStyle.DropDownList };
            _tips.SetToolTip(_cboBase, "Barra do catálogo. 'Em pé' = seção vira a pegada, altura livre. 'Deitado' = corte da barra vira uma medida da pegada, altura = a seção (medida variável).");
            _cboBase.SelectedIndexChanged += (s, e) => { if (!_loading) UpdateSummary(); };
            Controls.Add(_cboBase);
            y += dy;

            AddLabel("Afastamento (mm):", lx, y + 3);
            _numGap = new NumericUpDown { Left = cx, Top = y, Width = 90, DecimalPlaces = 1, Increment = 0.5M, Minimum = 0, Maximum = 100, Value = 0M };
            _numGap.ValueChanged += (s, e) => { if (!_loading) UpdateSummary(); };
            _tips.SetToolTip(_numGap, "Afastamento vertical entre a base do bloco e o topo das superfícies de queima (mm). Default 0 — a base toca a superfície, pronta p/ unir sem precisar estender.");
            Controls.Add(_numGap);
            y += dy;

            AddLabel("Altura do bloco (mm):", lx, y + 3);
            _numHeight = new NumericUpDown { Left = cx, Top = y, Width = 90, DecimalPlaces = 1, Increment = 1M, Minimum = 3, Maximum = 200, Value = 15 };
            _numHeight.ValueChanged += (s, e) => { if (!_loading) UpdateSummary(); };
            Controls.Add(_numHeight);
            y += dy;

            _chkFix = new CheckBox { Left = cx, Top = y, Width = cw, Text = "Aplicar fixação (furos / eixo)", Checked = true };
            Controls.Add(_chkFix);
            y += dy;

            _chkBand = new CheckBox { Left = cx, Top = y, Width = cw, Text = "Faixa de medição (5 mm + orientação)", Checked = true };
            _tips.SetToolTip(_chkBand, "Degrau de medição um pouco menor que o bloco, 5 mm de altura, com uma referência de orientação (chanfro 1×45° no canto X+ Y− p/ blank QUAD/RET; flat em Y− p/ blank REDONDO). Fica ENTRE o afastamento e o bloco (o bloco parte do topo da faixa).");
            _chkBand.CheckedChanged += (s, e) => { if (!_loading) UpdateSummary(); };
            Controls.Add(_chkBand);
            y += dy;

            _txtSummary = new TextBox
            {
                Left = lx, Top = y, Width = 412, Height = 92,
                Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(245, 245, 245), Font = new Font("Consolas", 8.5f)
            };
            Controls.Add(_txtSummary);
            y += 100;

            _btnPreview = new Button { Text = "Preview", Left = lx, Top = y, Width = 100, Height = 30 };
            _btnPreview.Click += (s, e) => DoPreview();
            _btnOk = new Button { Text = "OK (manter)", Left = 232, Top = y, Width = 100, Height = 30 };
            _btnOk.Click += (s, e) => DoOk();
            _btnCancel = new Button { Text = "Cancelar", Left = 338, Top = y, Width = 88, Height = 30 };
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnPreview);
            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);

            AcceptButton = _btnPreview;
            CancelButton = _btnCancel;
        }

        private void AddLabel(string text, int x, int y)
            => Controls.Add(new Label { Text = text, Left = x, Top = y, Width = 134, ForeColor = Color.DimGray });

        // ------------------------------------------------------------ recompute

        private BlockOverSurfacesOptions OptionsFromUi()
        {
            return new BlockOverSurfacesOptions
            {
                Material = _cboMaterial.SelectedItem?.ToString() ?? "Cobre",
                ChosenBlank = _cboBase.SelectedItem is BlankItem bi ? bi.Blank : null, // null = auto
                GapMm = (double)_numGap.Value,
                BlockHeightMm = (double)_numHeight.Value,
                ApplyFixation = _chkFix.Checked,
                AddMeasurementBand = _chkBand.Checked,
            };
        }

        /// <summary>Recalcula tudo (repopula o combo de blanks) — no load e ao trocar material.</summary>
        private void FullRecompute()
        {
            try
            {
                var plan = _builder.Plan(Doc(), OptionsFromUi());
                RebuildBlankCombo(plan);
                _txtSummary.Text = plan.Summary();
                _btnPreview.Enabled = _btnOk.Enabled = plan.SurfacesFound;
            }
            catch (Exception ex) { ShowError("recalcular", ex); }
        }

        /// <summary>Só atualiza o resumo (gap/altura/blank/fixação não mudam a lista de blanks).</summary>
        private void UpdateSummary()
        {
            try
            {
                var plan = _builder.Plan(Doc(), OptionsFromUi());
                _txtSummary.Text = plan.Summary();
            }
            catch (Exception ex) { ShowError("atualizar o resumo", ex); }
        }

        private void RebuildBlankCombo(BlockOverSurfacesPlan plan)
        {
            _loading = true;
            _cboBase.Items.Clear();
            _cboBase.Items.Add(new BlankItem(null,
                plan.EligibleBlanks.Count > 0 ? $"Auto — mais compacto ({plan.EligibleBlanks[0].Describe()})" : "Auto (nenhuma barra serve — comprar material)"));
            foreach (var b in plan.EligibleBlanks) _cboBase.Items.Add(new BlankItem(b, b.Describe()));
            _cboBase.SelectedIndex = 0;
            _loading = false;
        }

        /// <summary>Item do combo de blanks (Tag = BlankChoice em pé/deitado; null = auto).</summary>
        private sealed class BlankItem
        {
            public readonly BlankChoice Blank;
            private readonly string _text;
            public BlankItem(BlankChoice blank, string text) { Blank = blank; _text = text; }
            public override string ToString() => _text;
        }

        // -------------------------------------------------------------- actions

        private void DoPreview()
        {
            SetBusy(true);
            try
            {
                if (!CleanupPreview()) return;                      // tira o preview anterior; se não deu, não empilha outro
                _undo = PreviewUndo.Begin(Doc());
                _previewKey = UiKey();
                try { _preview = _builder.Build(Doc(), OptionsFromUi(), preview: true); }
                finally { _undo?.Finish(Doc()); }                   // mesmo se o build parou no meio: o que entrou sai no Cancelar
                _txtSummary.Text = _preview.Plan.Summary() +
                    $"\r\n[preview: bloco={YesNo(_preview.BlockCreated)}, superfícies unidas={YesNo(_preview.SurfacesUnited)}, " +
                    $"fixação={YesNo(_preview.FixationApplied)} — confira no modelo" +
                    (_undo == null ? "; ATENÇÃO: esta peça não deixa desfazer o preview pela API, Cancelar não o apaga]" : "]");
            }
            catch (Exception ex) { ShowError("gerar o preview", ex); }
            finally { SetBusy(false); }
        }

        private void DoOk()
        {
            SetBusy(true);
            try
            {
                var opt = OptionsFromUi();
                if ((_preview != null || _undo != null) && (_preview == null || UiKey() != _previewKey))
                {
                    // Parâmetros mudaram depois do preview (ou ele parou no meio): não vale mais — sai, e a base é refeita.
                    Log.Info($"Criar Base: preview não serve ({_previewKey} → {UiKey()}) — refazendo.");
                    if (!CleanupPreview()) { SetBusy(false); return; }
                }
                if (_preview == null)                               // OK sem preview: constrói agora (build final)
                    _preview = _builder.Build(Doc(), opt, preview: false);
                else                                                // preview já existe (síncrono): só finaliza p/ ordenado
                    _builder.FinalizeToOrdered(Doc(), _preview, opt);
                _preview = null;                                    // "solta" — não apagar no closing
                _undo = null;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { ShowError("criar o bloco", ex); SetBusy(false); }
        }

        /// <summary>
        /// Tira o preview pelo histórico de desfazer (ou, se ele não registrou, apagando as features
        /// novas pelo nome) — ver <see cref="PreviewUndo"/>. False se não deu: nada do usuário é apagado.
        /// </summary>
        private bool CleanupPreview()
        {
            if (_undo == null && (_preview == null || !_preview.BlockCreated))
            {
                _preview = null;                                    // nada foi modelado
                return true;
            }

            string problem;
            bool ok;
            if (_undo == null) { ok = false; problem = "esta peça não deixa desfazer o preview pela API"; }
            else
            {
                try { ok = _undo.Revert(Doc(), out problem); }
                catch (Exception ex) { ok = false; problem = ex.GetBaseException().Message; }
            }
            if (ok)
            {
                _preview = null;
                _undo = null;
                Log.Info("Criar Base: preview desfeito.");
                return true;
            }

            // Fica marcado como preview presente: um novo Preview ou um OK com outros parâmetros não
            // empilham outra base em cima dele.
            Log.Warn("Criar Base: preview NÃO desfeito — " + problem);
            MessageBox.Show(this, "O preview NÃO foi desfeito: " + problem + ".\r\n\r\nPara não apagar o que você fez, " +
                "nada foi apagado — use Ctrl+Z no Solid Edge ou apague à mão. Para ficar com ele, volte os parâmetros " +
                "aos do preview e clique OK.",
                "AutoEDM — Criar Base", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        /// <summary>Retrato dos parâmetros da janela: muda → o preview não vale mais.</summary>
        private string UiKey() =>
            string.Join("|", _cboMaterial.SelectedItem, _cboBase.SelectedItem, _numGap.Value, _numHeight.Value,
                _chkFix.Checked, _chkBand.Checked);

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            // Fechou por Cancelar / X sem confirmar -> remove a geometria do preview.
            if (DialogResult != DialogResult.OK) CleanupPreview();
        }

        // ---------------------------------------------------------------- infra

        private void SetBusy(bool busy)
        {
            _btnPreview.Enabled = _btnOk.Enabled = _btnCancel.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (busy) { Update(); }
        }

        private static string YesNo(bool b) => b ? "sim" : "não";

        private void ShowError(string what, Exception ex)
        {
            Log.Error($"Falha ao {what} (Criar Base).", ex);
            MessageBox.Show(this, ex.GetBaseException().Message, "AutoEDM — erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
