using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AutoEDM.Drawing;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// A escolha do botão "DXF de corte" (Carlos, 2026-12-08): fresadora CNC, laser, plasma ou oxicorte. Vem
    /// marcado o processo provável pelo material e pela espessura (<see cref="CutProcessRules.Suggest"/>); cada
    /// opção diz o que muda no arquivo (canais, furo mínimo) e a pasta para onde ele vai.
    /// </summary>
    public sealed class CutProcessForm : Form
    {
        private readonly RadioButton[] _options = new RadioButton[CutProcessRules.All.Length];

        public CutProcess Process
        {
            get
            {
                for (int i = 0; i < _options.Length; i++) if (_options[i].Checked) return CutProcessRules.All[i];
                return CutProcess.Cnc;
            }
        }

        /// <param name="materialLabel">Material lido (null se não deu para ler).</param>
        /// <param name="thicknessMm">Espessura lida (0 se não deu para ler).</param>
        public CutProcessForm(string documentName, string materialLabel, double thicknessMm, CutProcess suggested)
        {
            Text = "AutoEDM — DXF de corte";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(470, 350);

            string read = thicknessMm > 0
                ? $"{materialLabel ?? "sem material"}, {thicknessMm:0.##} mm"
                : "material e espessura não lidos (selecione a peça na montagem)";
            Controls.Add(new Label
            {
                Left = 12, Top = 10, Width = 446, Height = 36,
                Text = "Documento: " + Path.GetFileName(documentName ?? "") + "  —  " + read + Environment.NewLine + "Processo de corte:",
            });

            int top = 52;
            for (int i = 0; i < _options.Length; i++)
            {
                CutProcess p = CutProcessRules.All[i];
                string label = CutProcessRules.Label(p) + (p == suggested && thicknessMm > 0 ? "  (sugerido)" : "");
                var rb = new RadioButton { Left = 24, Top = top, Width = 420, Text = label, Checked = p == suggested };
                Controls.Add(rb);
                _options[i] = rb;
                string warn = thicknessMm > 0 ? CutProcessRules.MaterialWarning(p, materialLabel) : null;
                Controls.Add(new Label
                {
                    Left = 42, Top = top + 22, Width = 410, Height = 32,
                    ForeColor = warn != null ? Color.DarkRed : SystemColors.GrayText,
                    Text = Help(p, thicknessMm) + (warn != null ? " — " + warn + "." : ""),
                });
                top += 62;
            }

            var ok = new Button { Text = "Gerar", Left = 282, Top = 312, Width = 85, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancelar", Left = 373, Top = 312, Width = 85, DialogResult = DialogResult.Cancel };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static string Help(CutProcess p, double t)
        {
            string folder = "Pasta \"" + CutProcessRules.FolderName(p) + "\".";
            if (p == CutProcess.Cnc)
                return "Contorno e passantes em CORTE, canais e rebaixos em CANAL_PROF_<d>MM. " + folder;
            string min = t > 0 ? $"Ø {CutProcessRules.MinHoleMm(p, t):0.#} mm" : "o mínimo do processo";
            return $"Furo abaixo de {min} vira marca em FURAR; canais ignorados. " + folder;
        }
    }
}
