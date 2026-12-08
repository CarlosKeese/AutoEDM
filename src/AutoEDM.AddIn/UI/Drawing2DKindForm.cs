using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AutoEDM.AddIn.UI
{
    /// <summary>Que desenho o "Des. 2D" faz.</summary>
    public enum Drawing2DKind { Turned, TurningCenter, SheetMetal, Plate }

    /// <summary>
    /// A escolha do botão "Des. 2D" (Carlos, 2026-11-12; Chapa plana e quantidade em 2026-12-07; CDT em 2026-12-08):
    /// Torno (só o concêntrico ao eixo, cotado pelas cores das faces), CDT (centro de torneamento sem eixo Y: também
    /// chatos e furos axiais/radiais; aponta o que a máquina não faz), Chaparia (chapa dobrada: planificada com dobras, recortes e
    /// furos, tabela de dobras) ou Chapa plana (corte CNC/laser). Vem marcada a opção que serve para o documento
    /// ativo; a que não serve fica desabilitada com o motivo. A quantidade vai nas NOTAS dos desenhos de chapa.
    /// </summary>
    public sealed class Drawing2DKindForm : Form
    {
        private readonly RadioButton _turned, _cdt, _sheet, _plate;
        private readonly NumericUpDown _qty;

        public Drawing2DKind Kind => _sheet.Checked ? Drawing2DKind.SheetMetal : _plate.Checked ? Drawing2DKind.Plate
                                   : _cdt.Checked ? Drawing2DKind.TurningCenter : Drawing2DKind.Turned;
        public int Quantity => (int)_qty.Value;

        /// <param name="isPart">Peça (.par) ativa: Torno.</param>
        /// <param name="isSheetMetal">Chapa (.psm) ou peça com padrão plano/recursos de chapa: Chaparia.</param>
        /// <param name="looksFlat">Peça ou chapa que é uma placa plana: Chapa plana.</param>
        public Drawing2DKindForm(string documentName, bool isPart, bool isSheetMetal, bool looksFlat)
        {
            Text = "AutoEDM — Des. 2D";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(470, 400);

            Controls.Add(new Label
            {
                Left = 12, Top = 10, Width = 446, Height = 36,
                Text = "Documento: " + Path.GetFileName(documentName ?? "") + Environment.NewLine + "Que desenho criar?",
            });

            _turned = Option(52, "Torno — só o que é concêntrico ao eixo", isPart,
                "Vista lateral como no torno, face zero escolhida na próxima janela, tolerâncias e GD&T pela cor. Furos fora do centro, chatos e fresados não são cotados.",
                "Precisa de uma PEÇA (.par) ativa.", 32);

            _cdt = Option(110, "CDT — centro de torneamento (sem eixo Y)", isPart,
                "Torno + chatos, furos axiais (posição pelo C) e radiais pelo centro. O que a máquina não faz é listado antes de desenhar.",
                "Precisa de uma PEÇA (.par) ativa.", 32);

            _sheet = Option(168, "Chaparia (dobra) — chapa dobrada", isSheetMetal,
                "Planificada com dobras, recortes e furos cotados, tabela de dobras, vistas dobradas, isométrica (com a solda dos cantos) e NOTAS com o material. Sem padrão plano, ele é criado.",
                "Precisa de uma CHAPA (.psm) ou peça com recursos de chapa.", 46);

            _plate = Option(240, "Chapa plana — corte CNC/laser", looksFlat,
                "Vista deitada com recortes e furos cotados, espessura, isométrica e NOTAS com o material e o arquivo de corte.",
                "A peça ativa não é uma chapa plana.", 32);

            Controls.Add(new Label { Left = 24, Top = 312, Width = 80, Height = 20, Text = "Quantidade:", TextAlign = ContentAlignment.MiddleLeft });
            _qty = new NumericUpDown { Left = 108, Top = 312, Width = 70, Minimum = 1, Maximum = 9999, Value = 1 };
            Controls.Add(_qty);

            // Torno vem marcado em toda peça (Carlos, 2026-12-08: um disco como o 14862.100 parecia chapa plana);
            // chapa (.psm ou com padrão plano) fica com Chaparia/Chapa plana
            _turned.Checked = isPart && !isSheetMetal;
            _sheet.Checked = !_turned.Checked && isSheetMetal && !looksFlat;
            _plate.Checked = !_turned.Checked && !_sheet.Checked && looksFlat;
            if (!_turned.Checked && !_sheet.Checked && !_plate.Checked) _turned.Checked = isPart;

            void Sync(object s, EventArgs e) => _qty.Enabled = !_turned.Checked && !_cdt.Checked;
            _turned.CheckedChanged += Sync; _cdt.CheckedChanged += Sync; _sheet.CheckedChanged += Sync; _plate.CheckedChanged += Sync;
            Sync(null, EventArgs.Empty);

            var ok = new Button { Text = "Continuar", Left = 282, Top = 362, Width = 85, DialogResult = DialogResult.OK, Enabled = isPart || isSheetMetal || looksFlat };
            var cancel = new Button { Text = "Cancelar", Left = 373, Top = 362, Width = 85, DialogResult = DialogResult.Cancel };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private RadioButton Option(int top, string text, bool enabled, string help, string why, int helpHeight)
        {
            var rb = new RadioButton { Left = 24, Top = top, Width = 420, Text = text, Enabled = enabled };
            Controls.Add(rb);
            Controls.Add(new Label
            {
                Left = 42, Top = top + 22, Width = 410, Height = helpHeight, ForeColor = enabled ? SystemColors.GrayText : Color.DarkRed,
                Text = enabled ? help : why,
            });
            return rb;
        }
    }
}
