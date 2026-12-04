using System.Drawing;
using System.Windows.Forms;

namespace AutoEDM.AddIn.UI
{
    /// <summary>
    /// Número de passadas do programa da CUT 20 (Carlos, 2026-12-04: "pergunto no botão"). É escolha por peça: 1 na 15335.211
    /// cut01, 2 nos furos 2D, 3 na 109 cônica.
    /// </summary>
    public static class PassCountDialog
    {
        /// <summary>O número escolhido, ou null se o usuário cancelou.</summary>
        public static int? Ask(int initial = 2)
        {
            using (var form = new Form
            {
                Text = "AutoEDM — Programa CUT 20",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false, MaximizeBox = false,
                ClientSize = new Size(300, 110),
                Font = new Font("Segoe UI", 9F),
            })
            {
                var label = new Label { Text = "Número de passadas:", Left = 14, Top = 20, AutoSize = true };
                var count = new NumericUpDown { Left = 160, Top = 17, Width = 60, Minimum = 1, Maximum = 9, Value = initial };
                var hint = new Label { Text = "1ª com ponte; perfil aberto vai e volta.", Left = 14, Top = 46, AutoSize = true, ForeColor = Color.DimGray };
                var ok = new Button { Text = "Gerar", DialogResult = DialogResult.OK, Left = 120, Top = 74, Width = 80 };
                var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Left = 206, Top = 74, Width = 80 };
                form.Controls.AddRange(new Control[] { label, count, hint, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog() == DialogResult.OK ? (int)count.Value : (int?)null;
            }
        }
    }
}
